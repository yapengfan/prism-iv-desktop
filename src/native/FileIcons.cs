using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Prism {
 // One lazy STA per open file window, independent of the Dock icon worker.
 // Only realized cells submit work. Rebinding cancels queued work and
 // invalidates late completions before displaying another file in the cell.
 internal sealed class FileIcons : IDisposable {
  const int MaxImages=160,MaxWaiting=512,MaxPosted=8;
  sealed class Job {
   public string Key;
   public long Stamp,Length,Expiry;
   public BitmapSource Source;
   public readonly HashSet<Image> Targets=new HashSet<Image>();
   public LinkedListNode<Job> Node;
  }
  readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
  readonly Dictionary<string,Job> lookup=new Dictionary<string,Job>(StringComparer.Ordinal);
  readonly LinkedList<Job> cache=new LinkedList<Job>(),waiting=new LinkedList<Job>();
  // Defer saturation to the viewport itself: a marker on the recycled cell,
  // not another queue retaining offscreen file names and controls.
  static readonly object delayed=new object();
  internal static bool Delayed(Image image)=>image?.Tag==delayed;
  internal Action Refill;
  bool started;
  int posted;
  volatile bool closed;
  internal int Cached=>cache.Count;
  internal int Pending=>lookup.Count-cache.Count;

  internal static string Key(string path){
   if(string.IsNullOrEmpty(path))return null;
   if(NativeMedia.IsMedia(path))
    return path.Length>=4&&path[1]==':'&&path[2]=='\\'&&char.IsLetter(path[0])&&path.IndexOf(':',2)<0?path:null;
   if(!FileArt.Placeholder(path))return null;
   string ext;
   try{ext=Path.GetExtension(path).ToLowerInvariant();}catch(ArgumentException){return null;}
   switch(ext){
    case ".url":case ".lnk":case ".exe":
     // Do not ask the shell to resolve a remote or virtual shortcut.
     return path.Length>=4&&path[1]==':'&&path[2]=='\\'&&char.IsLetter(path[0])?path:null;
    default:
     if(ext.Length<2||ext.Length>32)return null;
     for(int i=1;i<ext.Length;i++)if(!char.IsLetterOrDigit(ext[i])&&ext[i]!='-'&&ext[i]!='_')return null;
     return ext; // unknown type: query the association, never open the document
   }
  }
  internal void Bind(Image image,string path,long stamp,long length,bool associationOnly=false){
   Detach(image);
   if(Delayed(image))image.Tag=null;
   bool media=NativeMedia.IsMedia(path);
   var key=associationOnly?null:Key(path);
   if(media){
    image.Source=null;
    if(key==null)key=Path.GetExtension(path).ToLowerInvariant();
   }
   if(closed||key==null)return;
   if(key[0]=='.')stamp=length=0;
   if(lookup.TryGetValue(key,out var entry)){
    if(entry.Stamp==stamp&&entry.Length==length){
     if(entry.Expiry==0){Attach(image,entry);return;}
     if(Stopwatch.GetTimestamp()<entry.Expiry){
      cache.Remove(entry.Node);cache.AddLast(entry.Node);
      if(entry.Source!=null)Apply(image,entry.Source);
      return;
     }
    }
    // An external edit or rename can invalidate an in-flight request.
    if(entry.Expiry!=0)cache.Remove(entry.Node);
    lookup.Remove(key);
   }
   var job=new Job{Key=key,Stamp=stamp,Length=length};
   lock(waiting){
    if(waiting.Count>=MaxWaiting){if(media)image.Tag=delayed;return;}
    if(!started){
     var thread=new Thread(Worker){Name="Prism file icons",IsBackground=true,Priority=ThreadPriority.BelowNormal};
     thread.SetApartmentState(ApartmentState.STA);
     thread.Start();started=true;
    }
    lookup[key]=job;Attach(image,job);
    job.Node=waiting.AddLast(job);
    Monitor.Pulse(waiting);
   }
  }
  static void Apply(Image image,BitmapSource source){
   RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
   image.Source=source;
  }
  void Attach(Image image,Job job){
   job.Targets.Add(image);image.Tag=job;image.Unloaded+=Unloaded;
  }
  void Unloaded(object sender,RoutedEventArgs e)=>Detach((Image)sender);
  void Detach(Image image){
   if(!(image.Tag is Job job))return;
   image.Tag=null;image.Unloaded-=Unloaded;job.Targets.Remove(image);
   if(job.Targets.Count!=0)return;
   lock(waiting){
    if(job.Node?.List!=waiting)return; // already being decoded
    waiting.Remove(job.Node);
    // All prior work may be cancelled by a single scroll before the worker
    // even starts. In that case there will be no completion to trigger refill.
    if(!closed&&Refill!=null&&posted==0&&waiting.Count==0&&!ui.HasShutdownStarted){
     var retry=Refill;Refill=null;
     ui.BeginInvoke(DispatcherPriority.Background,new Action(()=>{if(!closed)retry();}));
    }
   }
   if(lookup.TryGetValue(job.Key,out var current)&&current==job)lookup.Remove(job.Key);
  }
  void Complete(Job job,BitmapSource source){
   bool refill;
   lock(waiting){posted--;refill=Refill!=null&&waiting.Count<=MaxWaiting/2;Monitor.Pulse(waiting);}
   if(closed)return;
   bool current=lookup.TryGetValue(job.Key,out var active)&&active==job;
   if(current){
    job.Source=source;
    job.Expiry=Stopwatch.GetTimestamp()+(source==null?10:180)*Stopwatch.Frequency;
    job.Node=cache.AddLast(job);
    if(cache.Count>MaxImages){
     var victim=cache.First.Value;
     cache.RemoveFirst();lookup.Remove(victim.Key);
    }
   }
   foreach(var image in job.Targets){
    if(image.Tag!=job)continue;
    image.Tag=null;image.Unloaded-=Unloaded;
    if(current&&source!=null)Apply(image,source);
   }
   job.Targets.Clear();
   if(refill){var retry=Refill;Refill=null;retry?.Invoke();}
  }
  void Worker(){
   while(true){
    Job job;
    lock(waiting){
     // If rendering is busy, bound decoded frames waiting for the UI too.
     while(!closed&&(waiting.Count==0||posted>=MaxPosted))Monitor.Wait(waiting);
     if(closed)return;
     job=waiting.First.Value;waiting.RemoveFirst();posted++;
    }
    BitmapSource source=null;
    try{source=Read(job.Key);}catch(Exception){ /* Keep the Prism fallback. */ }
    if(closed||ui.HasShutdownStarted)return;
    try{ui.BeginInvoke(DispatcherPriority.Background,new Action(()=>Complete(job,source)));}
    catch(InvalidOperationException){return;}
   }
  }
  public void Dispose(){
   lock(waiting){closed=true;waiting.Clear();Monitor.PulseAll(waiting);}
   Refill=null;lookup.Clear();cache.Clear();
  }

  internal static BitmapSource Read(string key){
   if(key[0]=='.')return Association(key,NativeMedia.IsExtension(key));
   if(NativeMedia.IsMedia(key)){
    BitmapSource thumbnail=null;
    try{thumbnail=DockArt.NativeThumbnail(key);}catch(Exception){/* provider unavailable */}
    return thumbnail??Association(Path.GetExtension(key),true);
   }
   if(!key.EndsWith(".url",StringComparison.OrdinalIgnoreCase))return DockArt.ReadLocal(key,true);
   if(!DockArt.Local(key))return null;
   // A Steam shortcut is an INI file. Never navigate the URL, launch a
   // command, request a favicon, or pass the shortcut to the shell.
   byte[] bytes;
   using(var stream=new FileStream(key,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
    if(stream.Length<4||stream.Length>65536)return null;
    bytes=new byte[(int)stream.Length];
    for(int offset=0;offset<bytes.Length;){
     int n=stream.Read(bytes,offset,bytes.Length-offset);
     if(n==0)return null;
     offset+=n;
    }
   }
   string text;
   if(bytes[0]==255&&bytes[1]==254)text=Encoding.Unicode.GetString(bytes);
   else if(bytes[0]==254&&bytes[1]==255)text=Encoding.BigEndianUnicode.GetString(bytes);
   else{
    try{text=new UTF8Encoding(false,true).GetString(bytes);}
    catch(DecoderFallbackException){text=Encoding.Default.GetString(bytes);}
   }
   bool inside=false;string resource=null;int index=0;
   using(var reader=new StringReader(text.TrimStart('\uFEFF'))){
    string line;
    while((line=reader.ReadLine())!=null){
     line=line.Trim();
     if(line.StartsWith("[",StringComparison.Ordinal)){
      inside=line.Equals("[InternetShortcut]",StringComparison.OrdinalIgnoreCase);continue;
     }
     if(!inside)continue;
     int eq=line.IndexOf('=');
     if(eq<1)continue;
     var field=line.Substring(0,eq).Trim();
     if(field.Equals("IconFile",StringComparison.OrdinalIgnoreCase))resource=line.Substring(eq+1).Trim().Trim('"');
     if(field.Equals("IconIndex",StringComparison.OrdinalIgnoreCase))
      int.TryParse(line.Substring(eq+1),NumberStyles.Integer,CultureInfo.InvariantCulture,out index);
    }
   }
   if(string.IsNullOrEmpty(resource)||resource.IndexOf('\0')>=0||resource.Length>2048)return null;
   return DockArt.IconResource(Environment.ExpandEnvironmentVariables(resource),index);
  }
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
  struct FileInfoW {
   public IntPtr Icon;
   public int Index;
   public uint Flags;
   [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string Name;
   [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string Type;
  }
  [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
  static extern IntPtr SHGetFileInfoW(string name,uint attributes,out FileInfoW info,uint size,uint flags);
  [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
  static BitmapSource Association(string extension,bool original=false){
   const uint useAttributes=0x10,icon=0x100,systemIndex=0x4000,normal=0x80;
   uint size=(uint)Marshal.SizeOf(typeof(FileInfoW));
   FileInfoW unknown=default;
   if(!original&&SHGetFileInfoW(".prism-no-association-29d4",normal,out unknown,size,useAttributes|systemIndex)==IntPtr.Zero)return null;
   var result=SHGetFileInfoW(extension,normal,out var info,size,useAttributes|systemIndex|icon);
   if(info.Icon==IntPtr.Zero)return null;
   if(result==IntPtr.Zero||!original&&info.Index==unknown.Index){DestroyIcon(info.Icon);return null;}
   if(original){
    try{
     var raw=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(info.Icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
     raw.Freeze();return raw;
    }finally{DestroyIcon(info.Icon);}
   }
   return DockArt.TakeIcon(info.Icon,true);
  }
 }
}
