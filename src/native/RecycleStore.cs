using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Prism {
 internal static class RecycleStore {
  public const string Location="shell:RecycleBinFolder";
  public sealed class Entry {
   public string Name,Original,Deleted,Size,Id;
   public bool Folder;
  }
  internal static Func<List<Entry>> Fixture {get;set;}
  // If a fixture is installed no operation, including a failed one, can
  // fall through to the real shell. Only tests provide a simulated writer.
  internal static Func<string[],bool,Task> FixtureChange {get;set;}
  [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
  static extern int SHEmptyRecycleBinW(IntPtr owner,string root,uint options);

  public static Task<List<Entry>> ReadAsync(){
   var sample=Fixture;
   if(sample!=null){
    try{return Task.FromResult(sample());}
    catch(Exception ex){return Task.FromException<List<Entry>>(new IOException("无法读取回收站示例。",ex));}
   }
   return Run(null,false,IntPtr.Zero);
  }
  internal static Task RestoreAsync(Entry[] items)=>Change(items,false,IntPtr.Zero);
  internal static Task EmptyAsync(Entry[] snapshot,IntPtr owner)=>Change(snapshot,true,owner);
  static Task Change(Entry[] entries,bool empty,IntPtr owner){
   string[] keys=entries?.Select(e=>e?.Id).ToArray();
   if(keys==null||keys.Length==0||keys.Any(String.IsNullOrEmpty)||keys.Distinct(StringComparer.Ordinal).Count()!=keys.Length||
      empty&&owner==IntPtr.Zero)
    throw new InvalidOperationException("无法唯一识别项目，请刷新回收站再试。");
   var sample=Fixture;
   if(sample!=null){
    CheckSnapshot(keys,sample(),empty);
    return FixtureChange?.Invoke(keys,empty)??Task.FromException(new InvalidOperationException("演示数据无法写入系统回收站。"));
   }
   return Run(keys,empty,owner);
  }
  // Recheck the exact shell identities immediately before a mutation. A
  // second deletion of a file with the same displayed name is a new item.
  internal static void CheckSnapshot(string[] keys,List<Entry> live,bool empty){
   var wanted=new HashSet<string>(keys,StringComparer.Ordinal);
   if(keys.Length==0||wanted.Count!=keys.Length||wanted.Any(String.IsNullOrEmpty)||
      (empty&&live.Count!=wanted.Count))throw new InvalidOperationException("回收站内容已变化，已取消操作。请刷新后重试。");
   var found=new HashSet<string>(StringComparer.Ordinal);
   foreach(var item in live){
    if(item?.Id==null||!wanted.Contains(item.Id))continue;
    if(!found.Add(item.Id))throw new InvalidOperationException("无法唯一识别项目，已取消操作。");
   }
   if(found.Count!=wanted.Count)throw new InvalidOperationException("回收站内容已变化，已取消操作。请刷新后重试。");
  }

  // Shell objects never leave their STA. The UI receives detached metadata only.
  static Task<List<Entry>> Run(string[] keys,bool empty,IntPtr owner){
   var done=new TaskCompletionSource<List<Entry>>(TaskCreationOptions.RunContinuationsAsynchronously);
   void Fail(Exception ex){
    string why=keys==null?"无法读取回收站，请稍后刷新。":empty?"Windows 未能清空回收站，请刷新后检查。":"Windows 未能还原所选项目，请刷新回收站。";
    done.TrySetException(ex is InvalidOperationException?ex:new IOException(why,ex));
   }
   try{
    var thread=new Thread(()=>{
     object app=null,bin=null;
     try{
      if(Fixture!=null)throw new InvalidOperationException("预览模式不访问系统回收站。");
      app=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application",true));
      bin=Call(app,"NameSpace",10); // CSIDL_BITBUCKET
      if(bin==null)throw new InvalidOperationException("Windows 回收站不可用。");
      done.SetResult(Scan(bin,keys,empty,owner));
     }catch(Exception ex){Fail(ex);}
     finally{Release(bin);Release(app);}
    }){IsBackground=true,Name="Prism Recycle Bin"};
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
   }catch(Exception ex){Fail(ex);}
   return done.Task;
  }

  static object Call(object obj,string method,params object[] args)=>
   obj.GetType().InvokeMember(method,BindingFlags.InvokeMethod,null,obj,args);
  static object Get(object obj,string key)=>
   obj.GetType().InvokeMember(key,BindingFlags.GetProperty,null,obj,null);
  static object Prop(object item,string name){
   try{return Call(item,"ExtendedProperty",name);}
   catch(TargetInvocationException){return null;}
   catch(COMException){return null;}
  }
  static void Release(object o){
   if(o!=null&&Marshal.IsComObject(o)){
    try{Marshal.ReleaseComObject(o);}catch(InvalidComObjectException){}
   }
  }
  static string Text(object value)=>Convert.ToString(value,CultureInfo.InvariantCulture)??"";
  static string DisplaySize(string raw){
   if(!long.TryParse(raw,NumberStyles.Integer,CultureInfo.InvariantCulture,out long n)||n<0)return "—";
   string[] units={"B","KB","MB","GB","TB","PB"};
   double value=n;int i=0;
   while(value>=1024&&i<units.Length-1){value/=1024;i++;}
   return value.ToString("0.#",CultureInfo.CurrentCulture)+" "+units[i];
  }
  static Entry Describe(object item){
   string name=Text(Get(item,"Name"));
   bool folder=Convert.ToBoolean(Get(item,"IsFolder"),CultureInfo.InvariantCulture);
   // File extensions may be suppressed by the user's Explorer view.
   string ext=Text(Prop(item,"System.FileExtension"));
   if(ext.StartsWith(".",StringComparison.Ordinal)&&!name.EndsWith(ext,StringComparison.OrdinalIgnoreCase))
    name+=ext;
   string origin=Text(Prop(item,"System.Recycle.DeletedFrom"));
   object date=Prop(item,"System.Recycle.DateDeleted");
   string rawSize=Text(Prop(item,"System.Size"));
   string deleted=date is DateTime dt?dt.ToString("yyyy-MM-dd HH:mm"):Text(date);
   // The Shell parsing path distinguishes repeated deletions of the same name.
   // Never enumerate, open or move the underlying recycle storage directly.
   string shellKey=Text(Get(item,"Path"));
   string stamp=date is DateTime exact?exact.ToString("O",CultureInfo.InvariantCulture):Text(date);
   string id=String.IsNullOrEmpty(shellKey)?null:Convert.ToBase64String(Encoding.Unicode.GetBytes(
    String.Join("\0",shellKey,origin,name,stamp,rawSize,folder?"D":"F")));
   return new Entry{Id=id,Name=name,Original=origin,Folder=folder,Size=DisplaySize(rawSize),
    Deleted=String.IsNullOrEmpty(deleted)?"—":deleted};
  }
  static string Destination(Entry entry){
   string name=entry.Name,parent=entry.Original;
   if(String.IsNullOrWhiteSpace(name)||String.IsNullOrWhiteSpace(parent)||!Path.IsPathRooted(parent)||
      parent.Length<3||parent[1]!=':'||parent[2]!='\\'||!Char.IsLetter(parent[0])||
      name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.EndsWith(".")||name.EndsWith(" "))
    throw new InvalidOperationException("原始位置不完整，请在 Windows 回收站中处理。");
   if(!Directory.Exists(parent))throw new InvalidOperationException("原始目录不存在或无法访问，请在 Windows 回收站中处理。");
   string path=Path.Combine(parent,name);
   // A failed permission check must not be interpreted as a missing file.
   try{File.GetAttributes(path);}
   catch(FileNotFoundException){return path;}
   throw new InvalidOperationException("原位置已有同名项目，未还原或覆盖。");
  }
  static List<Entry> Scan(object bin,string[] keys,bool empty,IntPtr owner){
   var list=new List<Entry>();object items=null;
   var wanted=keys==null||empty?null:new HashSet<string>(keys,StringComparer.Ordinal);
   var matches=new Dictionary<string,object>(StringComparer.Ordinal);
   try{
    items=Call(bin,"Items");
    int count=Convert.ToInt32(Get(items,"Count"),CultureInfo.InvariantCulture);
    for(int i=0;i<count;i++){
     object item=null;
     try{
      item=Call(items,"Item",i);
      if(item==null)throw new InvalidOperationException("回收站正在变化，请刷新后重试。");
      var entry=Describe(item);
      list.Add(entry);
      if(wanted!=null&&wanted.Contains(entry.Id)){
       if(matches.ContainsKey(entry.Id))throw new InvalidOperationException("无法唯一识别该项目，请刷新后重试。");
       matches.Add(entry.Id,item);item=null;
      }
     }finally{Release(item);}
    }
    if(keys==null)return list;
    CheckSnapshot(keys,list,empty);
    if(empty){
     Release(items);items=null;
     if(Fixture!=null||owner==IntPtr.Zero)throw new InvalidOperationException("已取消清空。");
     // The Prism confirmation already explicitly covered ALL drives.
     // Retain native progress/error UI. No direct recycle storage access.
     const uint confirmed=1;
     int hr=SHEmptyRecycleBinW(owner,null,confirmed);
     if(hr!=0)throw new InvalidOperationException(hr==unchecked((int)0x800704C7)?"已取消清空回收站。":
        "Windows 未能完成清空，请刷新后检查剩余项目。");
     return list;
    }
    // Validate every destination before the first restore, including duplicate
    // names in the same original location. Never replace an existing file.
    var targets=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach(var item in list)
     if(wanted.Contains(item.Id)&&!targets.Add(Destination(item)))
      throw new InvalidOperationException("多个项目的还原位置相同。请分别还原，避免覆盖。");
    int complete=0;
    try{
     foreach(string key in keys){
      var match=matches[key];
      var current=Describe(match);
      if(current.Id!=key||Fixture!=null)throw new InvalidOperationException("项目状态已变化，已停止还原。");
      string path=Destination(current);
      Call(match,"InvokeVerb","undelete");
      for(int i=0;i<25&&!File.Exists(path)&&!Directory.Exists(path);i++)Thread.Sleep(100);
      if(!File.Exists(path)&&!Directory.Exists(path))
       throw new InvalidOperationException("尚未确认还原完成，请检查 Windows 提示并刷新回收站。");
      complete++;
     }
    }catch(Exception ex){
     string msg=ex is InvalidOperationException?ex.Message:"Windows 未能完成还原，请刷新后检查。";
     throw new InvalidOperationException((complete>0?"已还原 "+complete+" 项。":"")+msg,ex);
    }
    return list;
   }finally{foreach(var o in matches.Values)Release(o);Release(items);}
  }
 }
}
