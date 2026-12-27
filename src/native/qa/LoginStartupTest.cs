// Never writes the user's Startup folder. All test shortcuts are transient fixtures.
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Prism {
 internal static class LoginStartupTest {
  static void Test(bool ok,string name){if(!ok)throw new Exception("FAIL "+name);Console.WriteLine("PASS "+name);}
  static void Shortcut(string path,string exe,string args="",string description=LoginShortcut.Description){
   var t=Type.GetTypeFromProgID("WScript.Shell");object shell=Activator.CreateInstance(t),link=null;
   try{
    link=t.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
    void Set(string prop,string value){link.GetType().InvokeMember(prop,BindingFlags.SetProperty,null,link,new object[]{value});}
    Set("TargetPath",exe);Set("Arguments",args);Set("Description",description);
    Set("WorkingDirectory",Path.GetDirectoryName(exe));Set("IconLocation",exe+",0");
    link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
   }finally{if(link!=null)Marshal.FinalReleaseComObject(link);Marshal.FinalReleaseComObject(shell);}
  }
  static bool Reject(Action act){
   try{act();return false;}catch(IOException){return true;}
  }
  static void Storage(string temp){
   var dir=Directory.CreateDirectory(Path.Combine(temp,"模拟登录")).FullName;
   var exe=typeof(LoginStartupTest).Assembly.Location;
   bool blocked=false;
   var link=new LoginShortcut(dir,exe,()=>blocked);
   var initial=link.Read();
   Test(initial.Mode==LoginShortcut.State.Off,"empty folder stays opted out");
   var on=link.Save(initial,new LoginPlan(5,true));
   Test(on.Mode==LoginShortcut.State.On&&on.Plan.Seconds==5&&on.Plan.Silent,"create, re-open, exact match");
   Test(link.Save(on,on.Plan).Same(on),"no rewrite when unchanged");
   var first=on;
   foreach(int wait in LoginPlan.Delays)foreach(bool quiet in new[]{true,false}){
    var next=new LoginPlan(wait,quiet);
    on=link.Save(on,next);
    var read=new LoginShortcut(dir,exe,()=>blocked).Read();
    Test(on.Same(read)&&read.Plan.Arguments==next.Arguments&&Directory.GetFiles(dir).Length==1,
         "one link for "+next.Arguments);
   }
   Test(Reject(()=>link.Save(first,null))&&link.Read().Same(on),"refuse stale state before remove");
   blocked=true;Test(link.Read().Mode==LoginShortcut.State.Disabled&&Reject(()=>link.Save(on,null)),"respect Windows opt-out");
   blocked=false;Test(link.Save(on,null).Mode==LoginShortcut.State.Off&&!File.Exists(link.Entry),"opt out removes only owned shortcut");
   var active=link.Save(link.Read(),new LoginPlan(10,false));
   blocked=true;
   Test(Reject(()=>link.RemoveOwned(active))&&File.Exists(link.Entry),"recovery checks changed shortcut state");
   Test(link.RemoveOwned(link.Read())&&!File.Exists(link.Entry),"recovery removes disabled owned link");
   blocked=false;
   Shortcut(link.Entry,exe);
   var old=link.Read();
   Test(old.Plan!=null&&old.Plan.Seconds==0&&!old.Plan.Silent,"detect previous plain WSH entry");
   var upgrade=link.Save(old,new LoginPlan(5,true));
   Test(upgrade.Plan.Silent&&upgrade.Plan.Seconds==5,"upgrade previous entry");
   foreach(int kind in new[]{0,1,2}){
    if(kind==0)Shortcut(link.Entry,Path.Combine(Environment.SystemDirectory,"notepad.exe"));
    if(kind==1)Shortcut(link.Entry,exe,"--folder");
    if(kind==2)Shortcut(link.Entry,exe,"","User-created shortcut");
    var copy=File.ReadAllBytes(link.Entry);
    Test(link.Read().Mode==LoginShortcut.State.Conflict&&!link.RemoveOwned(link.Read())&&Reject(()=>link.Save(upgrade,null))&&
         Reject(()=>link.Save(link.Read(),new LoginPlan(10,true)))&&copy.SequenceEqual(File.ReadAllBytes(link.Entry)),"foreign entry preserved "+kind);
   }
   File.WriteAllText(link.Entry,"invalid fixture");
   Test(!link.Read().Writable&&File.ReadAllText(link.Entry)=="invalid fixture","malformed entry preserved");
   File.Delete(link.Entry);
   var missing=new LoginShortcut(Path.Combine(dir,"missing"),exe,()=>false);
   Test(missing.Read().Mode==LoginShortcut.State.Unavailable,"unavailable folder");
   var gone=new LoginShortcut(dir,Path.Combine(dir,"missing.exe"),()=>false);
   Test(Reject(()=>gone.Save(gone.Read(),new LoginPlan(10,true)))&&!File.Exists(gone.Entry),"no invalid shortcut");
   Test(!Directory.GetFiles(temp,"*.lnk",SearchOption.AllDirectories).Any(),"no shortcut residue");
   Theme.SettingsPath=Path.Combine(temp,"preferences.ini");Theme.CanSave=true;
   Theme.LoginDelay=30;Theme.LoginQuiet=false;Theme.Save();Theme.LoginDelay=0;Theme.LoginQuiet=true;Theme.Load();
   Test(Theme.LoginDelay==30&&!Theme.LoginQuiet,"off-state preferences roundtrip");
   File.WriteAllLines(Theme.SettingsPath,new[]{"loginquiet=2","logindelay=-700"});
   Theme.Load();Test(Theme.LoginDelay==30&&!Theme.LoginQuiet,"invalid preferences ignored");
   File.Delete(Theme.SettingsPath);
   Directory.Delete(dir);
  }
  static string Key()=>@"Local\Prism.IV.QA."+Guid.NewGuid().ToString("N");
  static void Timing(){
   foreach(var invalid in new[]{"--login","--login --delay=-5","--login --delay=60","--login --delay=5 --invalid","--login --delay=5 --silent --folder"})
     Test(LoginPlan.Parse(invalid.Split(' '))==null,"reject "+invalid);
   int runs=0;
   var timer=Stopwatch.StartNew();
   var pid=Process.GetCurrentProcess();
   var cpu=pid.TotalProcessorTime;
   int rc=DesktopLaunch.Start(Key(),new LoginPlan(5,true),(show,silent)=>{
     timer.Stop();
     Test(silent&&!show.WaitOne(0)&&timer.ElapsedMilliseconds>=4930&&timer.ElapsedMilliseconds<8300,"five second silent delay");
     Console.WriteLine("wait wall="+timer.ElapsedMilliseconds+" ms, process cpu="+(pid.TotalProcessorTime-cpu).TotalMilliseconds.ToString("F2")+" ms");
     return ++runs;
   });
   Test(rc==1&&runs==1,"startup once");
   string name=Key();
   var start=Stopwatch.StartNew();
   var work=Task.Run(()=>DesktopLaunch.Start(name,new LoginPlan(30,true),(show,quiet)=>{
    Test(show.WaitOne(0)&&!show.WaitOne(0),"manual request wakes wait and is delivered once");
    return ++runs;
   }));
   EventWaitHandle other=null;
   while(start.ElapsedMilliseconds<4000&&!EventWaitHandle.TryOpenExisting(name+".Board",out other))Thread.Sleep(5);
   if(other==null)throw new Exception("pending gate never appeared");
   using(other){
    Test(DesktopLaunch.Start(name,new LoginPlan(0,false),(show,s)=>99)==0&&!work.Wait(170),
         "duplicate automatic launch cannot wake pending launch");
    Test(DesktopLaunch.Start(name,null,(show,s)=>98)==0&&work.Wait(3000)&&work.Result==2&&runs==2,"manual launch interrupts 30s delay");
   }
   var active=Key();
   DesktopLaunch.Start(active,null,(show,silent)=>{
    Test(!silent,"manual launch keeps ordinary behavior");
    Test(DesktopLaunch.Start(active,new LoginPlan(30,true),(a,b)=>99)==0&&!show.WaitOne(0),"running session ignores redundant login launch");
    Test(DesktopLaunch.Start(active,null,(a,b)=>99)==0&&show.WaitOne(0),"second manual launch opens control center");
    return 0;
   });
   var recovery=Key();
   using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,recovery+".Recover")){
    var pending=Task.Run(()=>DesktopLaunch.Start(recovery,new LoginPlan(30,true),(show,silent)=>{
      Test(silent&&!show.WaitOne(0)&&signal.WaitOne(0)&&!signal.WaitOne(0),"receive only the recovery request");
      return 13;
    },signal));
    var wait=Stopwatch.StartNew();
    EventWaitHandle board=null;
    while(wait.ElapsedMilliseconds<4000&&!EventWaitHandle.TryOpenExisting(recovery+".Board",out board))Thread.Sleep(5);
    if(board==null)throw new Exception("pending recovery gate never appeared");
    using(board)Test(DesktopLaunch.Start(recovery,null,(show,quiet)=>99,signal,true)==0&&pending.Wait(3000)&&pending.Result==13,
       "recovery interrupts delayed login without starting desktop");
   }
   timer.Restart();
   DesktopLaunch.Start(Key(),new LoginPlan(0,false),(show,silent)=>{
    Test(!silent&&timer.ElapsedMilliseconds<900,"immediate option has no explicit wait");return 0;
   });
  }
  [STAThread]static int Main(){
   var dir=Path.Combine(Path.GetTempPath(),"PrismLoginTest-"+Guid.NewGuid().ToString("N"));
   try{
    Directory.CreateDirectory(dir);
    Storage(dir);Directory.Delete(dir);
    Timing();return 0;
   }catch(Exception err){Console.Error.WriteLine(err);return 1;}
  }
 }
}
