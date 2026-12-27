using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Prism {
 internal sealed class TaskPin {
  public string Key,Title,Glyph,Target,AppId,ProcessKey;
  public bool FolderPin,Local;
  public string FolderPath;
  public bool Matches(TaskItem item){
   if(FolderPin)return false;
   if(AppId!=null&&!String.IsNullOrEmpty(item.ModelId))
     return String.Equals(AppId,item.ModelId,StringComparison.OrdinalIgnoreCase);
   return !String.IsNullOrEmpty(ProcessKey)&&ProcessKey==item.Key;
  }
  public bool Open(){
   if(FolderPin)return false; // Files are routed by the host, never shell-executed.
   try{
    if(AppId==null&&!File.Exists(Target))return false;
    var info=AppId==null?new ProcessStartInfo(Target):
      new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),@"shell:AppsFolder\"+AppId);
    // A local pin is a measured executable or an AppsFolder identity.
    // Do not parse it as a command line or use any saved arguments.
    info.UseShellExecute=!Local||AppId!=null;
    using(var run=Process.Start(info))return true;
   }catch{return false;}
  }
 }
 internal static class TaskPins {
  [DllImport("shell32.dll")]static extern int SHGetNameFromIDList(byte[] data,uint flags,out IntPtr result);
  [DllImport("kernel32.dll")]static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int GetApplicationUserModelId(IntPtr process,ref uint size,StringBuilder value);
  [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
  public static string Model(uint pid,out string label){
   label=null;
   var proc=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
   if(proc==IntPtr.Zero)return null;
   try{
    var path=DockArt.ImageFile(proc);
    if(!string.IsNullOrEmpty(path)){
     label=Path.GetFileName(path);
     if(label.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))label=label.Substring(0,label.Length-4);
    }
    uint count=256;var buf=new StringBuilder((int)count);
    return GetApplicationUserModelId(proc,ref count,buf)==0?buf.ToString():null;
   }
   catch{return null;}finally{CloseHandle(proc);}
  }
  const string Folder=@"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar";
  static readonly string DirectoryName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),Folder);
  static string Value(byte[] id,uint mode){
   if(SHGetNameFromIDList(id,mode,out var str)!=0||str==IntPtr.Zero)return "";
   try{return Marshal.PtrToStringUni(str)??"";}finally{Marshal.FreeCoTaskMem(str);}
  }
  static string TargetName(string shortcut){
    object obj=null,link=null;
    try{
      var type=Type.GetTypeFromProgID("WScript.Shell");
      obj=Activator.CreateInstance(type);
      link=type.InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,obj,new object[]{shortcut});
      var file=link.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.GetProperty,null,link,null) as string;
      if(String.IsNullOrEmpty(file))return null;
      return Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
    }catch{return null;}finally{
      if(link!=null&&Marshal.IsComObject(link))Marshal.ReleaseComObject(link);
      if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);
    }
  }
  // Read the native order without editing Taskband. Validate lengths, item list
  // termination and permitted destinations before adding any launcher.
  internal static IEnumerable<byte[]> Items(byte[] data){
    if(data==null||data.Length>1048576)yield break;
    int i=0;
    while(i<data.Length-4&&data[i++]==0){
      int len=BitConverter.ToInt32(data,i);i+=4;
      if(len<4||len>65536||len>data.Length-i)yield break;
      int end=i+len, at=i;
      while(at+2<end){
        int cb=BitConverter.ToUInt16(data,at);
        if(cb<2||cb>end-at-2)yield break;
        at+=cb;
      }
      if(at!=end-2||BitConverter.ToUInt16(data,at)!=0)yield break;
      var pidl=new byte[len];Buffer.BlockCopy(data,i,pidl,0,len);yield return pidl;i=end;
    }
  }
  static TaskPin Create(string title,string path){
    if(String.IsNullOrWhiteSpace(title)||String.IsNullOrEmpty(path))return null;
    string model=null,proc=null;
    if(Regex.IsMatch(path,@"^[a-zA-Z0-9._-]+![a-zA-Z0-9._-]+$")){
      model=path;
      if(path.StartsWith("OpenAI.Codex_",StringComparison.OrdinalIgnoreCase))proc="codex";
    }else{
      if(!path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)||
         !String.Equals(Path.GetDirectoryName(Path.GetFullPath(path)),DirectoryName,StringComparison.OrdinalIgnoreCase)||!File.Exists(path))return null;
      if(FolderLinks.TryFolder(path,out var location)){
        if(location==null)return null;
        return new TaskPin{Key="@pin:"+path.ToLowerInvariant(),Title=title,Target=path,
          FolderPin=true,FolderPath=location,Glyph=location==RecycleStore.Location?"trash":"files"};
      }
      proc=TargetName(path);
    }
    return new TaskPin{Key="@pin:"+path.ToLowerInvariant(),Title=title,Target=path,AppId=model,ProcessKey=proc,
      Glyph=Shelf.Glyph((proc??model??title).ToLowerInvariant())??"pin-generic"};
  }
  internal static byte[] Data(){
    try{using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband",false))return key?.GetValue("Favorites") as byte[];}
    catch{return null;}
  }
  public static List<TaskPin> Read(byte[] data){
    var result=new List<TaskPin>();
    try{
      foreach(var id in Items(data)){
        try{
          var pin=Create(Value(id,0),Value(id,0x80028000));
          if(pin!=null&&result.All(x=>x.Key!=pin.Key))result.Add(pin);
        }catch{}
      }
      if(result.Count==0&&data==null&&Directory.Exists(DirectoryName)){
        foreach(var file in Directory.EnumerateFiles(DirectoryName,"*.lnk")){
          var pin=Create(Path.GetFileNameWithoutExtension(file),file);if(pin!=null)result.Add(pin);
        }
      }
    }catch{}
    return result;
  }
 }
}
