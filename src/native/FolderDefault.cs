using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
namespace Prism {
 // Recovery only. Never register a handler or touch another copy.
 internal static class FolderDefault {
  const string Prefix=@"Software\Classes\";
  static readonly string Owner=typeof(FolderDefault).Assembly.Location;
  static bool Equal(string a,string b)=>String.Equals(a,b,StringComparison.OrdinalIgnoreCase);
  [DllImport("shell32.dll")]static extern void SHChangeNotify(int what,uint flags,IntPtr a,IntPtr b);
  internal sealed class Binding {
   readonly RegistryKey user;
   readonly string owner;
   readonly string backup,description,command,root;
   readonly string[] paths,verbs;
   internal Binding(RegistryKey user,string owner){
    this.user=user;this.owner=owner;
    root="Folder";
    verbs=new[]{"open","explore"};
    command="\""+owner+"\" --folder \"%1\"";
    backup=Path.Combine(Path.GetDirectoryName(owner),"Backup","FileManager.before.txt");
    description="HKCU Folder open/explore command and DelegateExecute were absent.";
    paths=new[]{Prefix+root,Prefix+root+@"\shell"}.Concat(verbs.SelectMany(v=>
       new[]{Prefix+root+@"\shell\"+v,Prefix+Key(v)})).ToArray();
   }
   string Key(string verb)=>root+@"\shell\"+verb+@"\command";
   bool ReferencesUs(string verb){
    using(var k=user.OpenSubKey(Prefix+Key(verb)))return Equal(k?.GetValue("") as string,command);
   }
   public bool Owned=>verbs.Any(ReferencesUs);
   void Restore(){
    bool removed=false;
    foreach(var verb in verbs){
     if(!ReferencesUs(verb))continue;
     using(var k=user.OpenSubKey(Prefix+Key(verb),true)){
      if(k==null||!Equal(k.GetValue("") as string,command))continue;
      object handler=k.GetValue("DelegateExecute");
      if(handler!=null&&!Equals(handler,""))continue;
      k.DeleteValue("DelegateExecute",false);
      k.DeleteValue("",false);removed=true;
     }
    }
    // Delete only empty keys we created. Never execute backup contents.
    if(!removed||!File.Exists(backup))return;
    var rows=File.ReadAllLines(backup);
    if(rows.Length!=paths.Length+2||!Equal(rows[0],owner)||rows[1]!=description)return;
    for(int i=paths.Length-1;i>=0;i--){
     if(rows[i+2]!="0")continue;
     using(var k=user.OpenSubKey(paths[i])){
      if(k==null||k.SubKeyCount!=0||k.ValueCount!=0)continue;
     }
     user.DeleteSubKey(paths[i],false);
    }
   }
   internal string RestoreLegacy(){
    try{
     if(!Owned)return null;
     Restore();
     return Owned?"系统入口已被修改，请检查旧版文件夹关联。":null;
    }catch(Exception e){return "无法恢复旧版文件夹关联。"+e.Message;}
   }
  }
  internal static readonly Binding Current=new Binding(Registry.CurrentUser,Owner);
  public static bool Any {get{try{return Current.Owned;}catch{return false;}}}
  public static string RestoreLegacy(){
   try{
    if(!Current.Owned)return null;
    try{return Current.RestoreLegacy();}
    finally{SHChangeNotify(0x08000000,0x2000,IntPtr.Zero,IntPtr.Zero);}
   }catch(Exception e){return "无法检查旧版文件夹关联。"+e.Message;}
  }
 }
}
