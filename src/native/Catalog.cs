using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Prism {
 internal static class ShellDispatch {
  public static object Read(object obj,string name,params object[] args)=>obj.GetType().InvokeMember(name,
    BindingFlags.GetProperty|BindingFlags.InvokeMethod|BindingFlags.OptionalParamBinding,null,obj,args);
  public static void Release(object obj){if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
  public static Task<T> Sta<T>(Func<T> read){
   var t=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
   var thread=new Thread(()=>{try{t.TrySetResult(read());}catch(Exception ex){t.TrySetException(ex);}})
     {IsBackground=true,Name="Prism shell folders"};
   thread.SetApartmentState(ApartmentState.STA);thread.Start();return t.Task;
  }
 }
 // Read-only catalogs never become filesystem paths for rename, drop or
 // deletion. Limit both navigation depth and the amount of retained metadata.
 internal sealed class Catalog {
  internal sealed class Node {
   internal string Name,Id;
   internal long Bytes=-1;
   internal bool Folder;
   internal Dictionary<string,Node> Children;
   public static Node Dir(string title)=>new Node{Name=title,Folder=true,Children=new Dictionary<string,Node>(StringComparer.Ordinal)};
  }
  internal static Node Archive(string path,CancellationToken cancel){
   var root=Node.Dir(Path.GetFileName(path));int nodes=0;
   using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
    if(input.Length>256L*1024*1024)throw new IOException("压缩包较大，请用关联应用打开");
    using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
     if(zip.Entries.Count>10000)throw new IOException("条目过多，请用关联应用打开");
     foreach(var e in zip.Entries){
      cancel.ThrowIfCancellationRequested();
      string key=e.FullName.Replace('\\','/');
      if(key.Length>2048||key.StartsWith("/")||key.Any(Char.IsControl))continue;
      var names=key.Split(new[]{'/'},StringSplitOptions.RemoveEmptyEntries);
      if(names.Length>48||names.Any(n=>n=="."||n==".."||n.Contains(":")))continue;
      var cursor=root;
      for(int i=0;i<names.Length;i++){
       string name=names[i];
       bool dir=i+1<names.Length||key.EndsWith("/");
       if(!cursor.Children.TryGetValue(name,out var next)){
        if(++nodes>20000)throw new IOException("目录过大，请用关联应用打开");
        cursor.Children.Add(name,next=dir?Node.Dir(name):new Node{Name=name,Bytes=e.Length});
       }
       if(!next.Folder)break;
       cursor=next;
      }
     }
    }
   }
   return root;
  }
  static int deviceReading;
  public static Task<Node> Devices(Node selected,CancellationToken token){
   return ShellDispatch.Sta(()=>{
    if(Interlocked.Exchange(ref deviceReading,1)!=0)throw new IOException("正在等待设备响应");
    object app=null,folder=null,items=null;
    try{
     app=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
     folder=ShellDispatch.Read(app,"NameSpace",selected==null?(object)17:selected.Id);
     if(folder==null)throw new IOException("请先解锁设备并允许文件传输");
     items=ShellDispatch.Read(folder,"Items");
     int count=Convert.ToInt32(ShellDispatch.Read(items,"Count"));
     var root=Node.Dir(selected?.Name??"便携设备");root.Id=selected?.Id;
     if(count>3000)throw new IOException("目录较大，请用资源管理器浏览");
     for(int i=0;i<count;i++){
      token.ThrowIfCancellationRequested();object entry=null;
      try{
       entry=ShellDispatch.Read(items,"Item",i);
       string id=Convert.ToString(ShellDispatch.Read(entry,"Path"));
       if(!DeviceId(id)||selected!=null&&!id.StartsWith(selected.Id.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))continue;
       var name=Convert.ToString(ShellDispatch.Read(entry,"Name"));
       bool isFolder=Convert.ToBoolean(ShellDispatch.Read(entry,"IsFolder"));
       if(selected==null&&!isFolder)continue;
       root.Children[id]=new Node{Name=name,Id=id,Folder=isFolder};
      }catch(COMException){}catch(TargetInvocationException){}
      finally{ShellDispatch.Release(entry);}
     }
     return root;
    }finally{ShellDispatch.Release(items);ShellDispatch.Release(folder);ShellDispatch.Release(app);Interlocked.Exchange(ref deviceReading,0);}
   });
  }
  internal static bool DeviceId(string s){
   if(String.IsNullOrEmpty(s)||s.Length>12000||!s.StartsWith(@"::{20D04FE0-3AEA-1069-A2D8-08002B30309D}\",StringComparison.OrdinalIgnoreCase))return false;
   return s.IndexOf("USB#",StringComparison.OrdinalIgnoreCase)>=0||s.IndexOf("WPDBUSENUM",StringComparison.OrdinalIgnoreCase)>=0||
    s.IndexOf("{6AC27878-A6FA-4155-BA85-F98F491D4F33}",StringComparison.OrdinalIgnoreCase)>=0;
  }
 }
}