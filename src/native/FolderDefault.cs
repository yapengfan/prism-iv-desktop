using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
namespace Prism {
 // Bind only normal folder verbs. The optional Win+E accelerator has
 // a separate, session-bound lifetime and never changes Explorer classes.
 internal static class FolderDefault {
  const string Prefix=@"Software\Classes\";
  static readonly string[] Names={"","DelegateExecute"};
  static readonly string Owner=typeof(FolderDefault).Assembly.Location;
  static bool Equal(string a,string b)=>String.Equals(a,b,StringComparison.OrdinalIgnoreCase);
  [DllImport("shell32.dll")]static extern void SHChangeNotify(int what,uint flags,IntPtr a,IntPtr b);
  sealed class Binding {
   readonly string backup,description,command,root;
   readonly string[] paths,verbs;
   public Binding(){
    root="Folder";
    verbs=new[]{"open","explore"};
    command="\""+Owner+"\" --folder \"%1\"";
    backup=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Backup","FileManager.before.txt");
    description="HKCU Folder open/explore command and DelegateExecute were absent.";
    paths=new[]{Prefix+root,Prefix+root+@"\shell"}.Concat(verbs.SelectMany(v=>
       new[]{Prefix+root+@"\shell\"+v,Prefix+Key(v)})).ToArray();
   }
   string Key(string verb)=>root+@"\shell\"+verb+@"\command";
   bool Here(string verb,bool merged=false){
    using(var k=merged?Registry.ClassesRoot.OpenSubKey(Key(verb)):Registry.CurrentUser.OpenSubKey(Prefix+Key(verb))){
     return Equal(k?.GetValue("") as string,command)&&k?.GetValue("DelegateExecute") as string=="";
    }
   }
   public bool Active=>verbs.All(v=>Here(v)&&Here(v,true));
   public bool Owned=>verbs.Any(v=>Here(v));
   void Free(string verb){
    using(var k=Registry.CurrentUser.OpenSubKey(Prefix+Key(verb))){
     if(k!=null&&k.GetValueNames().Any(n=>Names.Any(a=>Equal(n,a))))
        throw new IOException("检测到已有的文件管理器关联，已保留。");
    }
   }
   static bool Exists(string path){using(var k=Registry.CurrentUser.OpenSubKey(path))return k!=null;}
   public void Prepare(){
    foreach(var v in verbs)Free(v);
    Directory.CreateDirectory(Path.GetDirectoryName(backup));
    var rows=new[]{Owner,description}.Concat(paths.Select(x=>Exists(x)?"1":"0")).ToArray();
    if(File.Exists(backup)){
      if(!File.ReadAllLines(backup).SequenceEqual(rows))throw new IOException("入口与备份不一致，已保留现状。");
      return;
    }
    using(var f=new FileStream(backup,FileMode.CreateNew,FileAccess.Write,FileShare.None))
    using(var w=new StreamWriter(f,Encoding.UTF8)){foreach(var line in rows)w.WriteLine(line);w.Flush();f.Flush(true);}
    if(!File.ReadAllLines(backup).SequenceEqual(rows))throw new IOException("入口备份校验失败。");
   }
   public void Set(){
    foreach(var v in verbs){
      Free(v);
      using(var k=Registry.CurrentUser.CreateSubKey(Prefix+Key(v))){
        if(k.GetValueNames().Any(n=>Names.Any(a=>Equal(n,a))))throw new IOException("已有其他关联，已停止修改。");
        k.SetValue("",command,RegistryValueKind.String);
        try{
          k.SetValue("DelegateExecute","",RegistryValueKind.String);
          k.Flush();
        }catch{
          if(Equal(k.GetValue("") as string,command)&&k.GetValue("DelegateExecute")==null)k.DeleteValue("",false);
          throw;
        }
      }
    }
   }
   public void Restore(){
    bool removed=false;
    foreach(var verb in verbs){
     if(!Here(verb))continue;
     using(var k=Registry.CurrentUser.OpenSubKey(Prefix+Key(verb),true)){
      if(k==null||!Equal(k.GetValue("") as string,command)||k.GetValue("DelegateExecute") as string!="")continue;
      k.DeleteValue("DelegateExecute",false);
      k.DeleteValue("",false);removed=true;
     }
    }
    // Delete only empty keys we created. Never execute backup contents.
    if(!removed||!File.Exists(backup))return;
    var rows=File.ReadAllLines(backup);
    if(rows.Length!=paths.Length+2||!Equal(rows[0],Owner)||rows[1]!=description)return;
    for(int i=paths.Length-1;i>=0;i--){
     if(rows[i+2]!="0")continue;
     using(var k=Registry.CurrentUser.OpenSubKey(paths[i])){
      if(k==null||k.SubKeyCount!=0||k.ValueCount!=0)continue;
     }
     Registry.CurrentUser.DeleteSubKey(paths[i],false);
    }
   }
  }
  static readonly Binding folders=new Binding();
  public static bool Active {get{try{return folders.Active;}catch{return false;}}}
  public static bool Any {get{try{return folders.Owned;}catch{return false;}}}
  public static string Change(bool enable){
   try{
    if(enable){
     if(Active)return null;
     if(!File.Exists(Owner)||!Equal(Path.GetFileName(Owner),"Prism.exe")||Owner.StartsWith(@"\\")||Owner.Contains("%"))
       return "请在本机固定目录中运行 Prism.exe。";
     folders.Prepare();
     try{
      folders.Set();
      if(!Active)throw new IOException("Windows 未采用新入口。");
     }catch{
      folders.Restore();
      throw;
     }
    }else{
     folders.Restore();
     if(Any)throw new IOException("请检查文件夹关联权限。");
    }
    return null;
   }catch(Exception e){return "无法更改默认文件管理器。"+e.Message;}
   finally{SHChangeNotify(0x08000000,0x2000,IntPtr.Zero,IntPtr.Zero);}
  }
 }
}
