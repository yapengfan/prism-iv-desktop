// Real Windows registry and .lnk operations, with no registration in the
// user's shell. The two registry views both point into a private app hive.
using System;
using System.IO;
using System.Linq;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Prism {
 internal static class LifecycleTest {
  [DllImport("offreg.dll",ExactSpelling=true)]
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  static extern int ORCreateHive(out IntPtr key);
  [DllImport("offreg.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  static extern int ORSaveHive(IntPtr key,string file,int major,int minor);
  [DllImport("offreg.dll",ExactSpelling=true)]
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  static extern int ORSetKeySecurity(IntPtr key,int flags,byte[] descriptor);
  [DllImport("offreg.dll",ExactSpelling=true)]
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  static extern int ORCloseHive(IntPtr key);
  [DllImport("advapi32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
  static extern int RegLoadAppKeyW(string path,out SafeRegistryHandle key,int access,int options,int reserved);

  static void Check(bool ok,string step){
   if(!ok)throw new InvalidDataException(step);
   Console.WriteLine("PASS lifecycle "+step);
  }
  static void Win32(string label,int status){if(status!=0)throw new Win32Exception(status,label+" failed: "+status);}
  static RegistryKey Fresh(string file){
   Win32("ORCreateHive",ORCreateHive(out var h));
   try{
    // Give just the current account access to this newly created test hive.
    using(var me=System.Security.Principal.WindowsIdentity.GetCurrent()){
     var acl=new System.Security.AccessControl.RegistrySecurity();
     acl.SetOwner(me.User);acl.SetGroup(me.User);
     acl.AddAccessRule(new System.Security.AccessControl.RegistryAccessRule(me.User,
      System.Security.AccessControl.RegistryRights.FullControl,System.Security.AccessControl.InheritanceFlags.ContainerInherit,
      System.Security.AccessControl.PropagationFlags.None,System.Security.AccessControl.AccessControlType.Allow));
     Win32("ORSetKeySecurity",ORSetKeySecurity(h,7,acl.GetSecurityDescriptorBinaryForm()));
    }
    Win32("ORSaveHive",ORSaveHive(h,file,6,1));
   }finally{Win32("ORCloseHive",ORCloseHive(h));}
   Win32("RegLoadAppKeyW",RegLoadAppKeyW(file,out var key,0x2001f,1,0)); // Read/write; REG_PROCESS_APPKEY.
   try{return RegistryKey.FromHandle(key);}catch{key.Dispose();throw;}
  }

  static void CheckLifecycle(string dir,string exe,RegistryKey user,RegistryKey classes){
   Theme.SettingsPath=Path.Combine(dir,"Prism.ini");
   var startup=new LoginShortcut(Directory.CreateDirectory(Path.Combine(dir,"Startup")).FullName,exe,()=>false);
   var folders=new FolderDefault.Binding(user,exe);
   var link=new ShellLink(false,dir);
   Check(Theme.PublicFolder(Theme.SettingsPath)&&!Theme.Configured&&!folders.Owned&&
    startup.Read().Mode==LoginShortcut.State.Off&&!link.NeedsRecovery,"fresh portable copy with no Windhawk");
   Check(new DesktopPreset().Save(false)&&Theme.Configured,"first-run consent");
   var login=startup.Save(startup.Read(),new LoginPlan(10,true));
   Check(login.Plan.Arguments=="--login --delay=10 --silent","temporary login shortcut");
   // Seed only the private test hive with the exact 2.3.3 registration.
   void SeedLegacy(){
    foreach(string v in new[]{"open","explore"})
     using(var key=classes.CreateSubKey(@"Folder\shell\"+v+@"\command")){
      key.SetValue("","\""+exe+"\" --folder \"%1\"");
      key.SetValue("DelegateExecute","");
     }
   }
   Directory.CreateDirectory(Path.Combine(dir,"Backup"));
   File.WriteAllLines(Path.Combine(dir,@"Backup\FileManager.before.txt"),new[]{
    exe,"HKCU Folder open/explore command and DelegateExecute were absent.","0","0","0","0","0","0"});
   SeedLegacy();
   Check(folders.Owned,"recognize previous registration");
   string backupFile=Path.Combine(dir,@"Backup\FileManager.before.txt");
   string backup=File.ReadAllText(backupFile);
   Theme.LoginDelay=10;Theme.Radius=17;Theme.Save();
   Theme.Configured=false;Theme.Radius=1;Theme.Load();
   Check(Theme.Configured&&Theme.Radius==17&&Theme.LoginDelay==10&&folders.Owned&&
    startup.Read().Same(login),"in-place preference and ownership reload");
   Check(new DesktopPreset(PresetMode.Complete,8,false).Save(true)&&startup.Read().Same(login)&&
    folders.Owned&&File.ReadAllText(backupFile)==backup,"preset change preserves integrations");

   var calls=new int[4];
   var plan=RecoveryPlan.Create(link,null,startup,()=>folders.Owned,()=>folders.RestoreLegacy());
   int Recover()=>plan.Execute((i,state,error)=>{if(state=="正在处理")calls[i]++;}).GetAwaiter().GetResult();
   using(File.Open(Theme.SettingsPath,FileMode.Open,FileAccess.Read,FileShare.Read)){
    Check(Recover()==1&&!Theme.CanSave&&!File.Exists(startup.Entry)&&!folders.Owned&&
     classes.SubKeyCount==0,"locked preferences still restore the other integrations");
   }
   Check(Recover()==0&&Recover()==0&&calls.SequenceEqual(new[]{2,1,1,1}),"retry only failed step, repeat safely");
   Theme.Configured=Theme.ReplaceBar=true;Theme.Load();
   Check(!Theme.Configured&&!Theme.ReplaceBar&&Theme.OuterEdges==0&&!Theme.DesktopOutline&&
    Theme.Index==8&&!Theme.Dark&&File.ReadAllText(backupFile)==backup&&Theme.PublicFolder(Theme.SettingsPath),
    "restore requires new consent and retains chosen palette and backup");

   const string open=@"Folder\shell\open\command";
   const string browse=@"Folder\shell\explore\command";
   SeedLegacy();
   using(var key=classes.OpenSubKey(open,true))key.DeleteValue("DelegateExecute");
   Check(folders.Owned&&folders.RestoreLegacy()==null&&classes.SubKeyCount==0,
    "interrupted registration is recoverable");
   SeedLegacy();
   using(var key=classes.OpenSubKey(open,true))key.SetValue("DelegateExecute","another-handler");
   Check(folders.RestoreLegacy()!=null&&folders.Owned,"changed handler is preserved and reported");
   using(var key=classes.OpenSubKey(open,true)){
    Check((string)key.GetValue("DelegateExecute")=="another-handler","external handler untouched");
    key.SetValue("DelegateExecute","");
   }
   Check(folders.RestoreLegacy()==null&&classes.SubKeyCount==0,"recovery works after conflict resolution");
   using(var key=classes.CreateSubKey(browse))key.SetValue("","another-file-manager");
   Check(!folders.Owned&&folders.RestoreLegacy()==null,"existing third-party file association wins");
   using(var key=classes.OpenSubKey(browse))
    Check((string)key.GetValue("")=="another-file-manager"&&classes.OpenSubKey(open)==null,
      "no partial takeover of either folder verb");
  }
  [STAThread]public static int Main(string[] args){
   if(args.Length!=1||Path.GetFileName(args[0])!="Prism.exe"||!File.Exists(args[0]))return 2;
   string dir=Path.Combine(Path.GetTempPath(),"Prism 测试 (安装与恢复) "+Guid.NewGuid().ToString("N"));
   if(Directory.Exists(dir)||File.Exists(dir))return 3;
   Directory.CreateDirectory(dir);
   try{
    string exe=Path.Combine(dir,"Prism.exe");
    File.Copy(args[0],exe);
    using(var user=Fresh(Path.Combine(dir,"Private.dat")))
    using(var classes=user.CreateSubKey(@"Software\Classes"))CheckLifecycle(dir,exe,user,classes);
    return 0;
   }catch(Exception e){Console.Error.WriteLine(e);return 1;}
   finally{
    if(Directory.GetParent(dir).FullName==Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\')&&
       (File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0)Directory.Delete(dir,true);
   }
  }
 }
}
