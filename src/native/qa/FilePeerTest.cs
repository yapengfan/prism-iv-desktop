// LiveSmoke only. No desktop switch, synthetic input, private file operations
// or taskbar claim. An actual --folder helper runs on this same QA desktop.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Prism {
 internal static class FilePeerTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("kernel32.dll")]static extern bool GetExitCodeProcess(IntPtr process,out uint code);
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint thread);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder s,uint size,out uint needed);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowTextW(IntPtr h,StringBuilder title,int size);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")]static extern bool PostMessageW(IntPtr h,uint message,IntPtr w,IntPtr l);
  delegate bool WindowCallback(IntPtr h,IntPtr data);
  [DllImport("user32.dll")]static extern bool EnumDesktopWindows(IntPtr desk,WindowCallback cb,IntPtr data);
  static readonly string root=AppDomain.CurrentDomain.BaseDirectory;
  static readonly string exe=typeof(FilePeerTest).Assembly.Location;
  static readonly string log=Path.Combine(root,"file-peer.log");
  static string testScope;
  static bool PrivateDesktop(){
   var name=new StringBuilder(320);
   if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,640,out _) ||
      !name.ToString().StartsWith("PrismQA",StringComparison.Ordinal)||
      !Guid.TryParseExact(name.ToString().Substring(7),"N",out _))return false;
   testScope=@"Local\WindUI.Prism.QA."+name+".Files.";
   return true;
  }
  [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
  static string Settings=>Path.Combine(root,Path.GetFileName(testScope.TrimEnd('.'))+"-peer.ini");
  static string Signal(uint pid,string phase)=>testScope+pid+"."+phase;
  static int RunPeer(string[] args){
   // Count even short-lived forwarding processes without inspecting the user's processes.
   using(var launches=Semaphore.OpenExisting(testScope+"launches"))launches.Release();
   var ui=Dispatcher.CurrentDispatcher;
   Theme.SettingsPath=Settings;
   using(var yellow=new EventWaitHandle(false,EventResetMode.AutoReset,Signal(Platform.Self,"yellow")))
   using(var palette=new EventWaitHandle(false,EventResetMode.ManualReset,Signal(Platform.Self,"palette")))
   using(var begin=new EventWaitHandle(false,EventResetMode.AutoReset,Signal(Platform.Self,"begin")))
   using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Signal(Platform.Self,"ready")))
   using(var done=new EventWaitHandle(false,EventResetMode.ManualReset,Signal(Platform.Self,"done"))){
    var wait=ThreadPool.RegisterWaitForSingleObject(begin,(state,timeout)=>{
     if(timeout||ui.HasShutdownStarted)return;
     ui.BeginInvoke(DispatcherPriority.Send,new Action(()=>{
      ready.Set();
      Thread.Sleep(1900); // Only this fixture's isolated file dispatcher.
      done.Set();
     }));
    },null,12000,true);
    var change=ThreadPool.RegisterWaitForSingleObject(yellow,(state,timeout)=>{
     if(!timeout&&!ui.HasShutdownStarted)ui.BeginInvoke(new Action(()=>{
      if(Theme.Index==4&&Theme.FileSize==125)palette.Set();
      if(Application.Current.MainWindow is Browser b)b.MinimizeRequested?.Invoke();
     }));
    },null,12000,true);
    try{return Program.Main(args);}
    finally{wait.Unregister(null);change.Unregister(null);}
   }
  }
  static async Task<bool> Arrived(WaitHandle signal,int timeout){
   var timer=Stopwatch.StartNew();
   while(!signal.WaitOne(0)){
    if(timer.ElapsedMilliseconds>=timeout)return false;
    await Task.Delay(16);
   }
   return true;
  }
  static string Title(IntPtr h){
   var name=new StringBuilder(256);GetWindowTextW(h,name,name.Capacity);return name.ToString();
  }
  static bool Ours(IntPtr h,uint owner){
   if(owner==0||owner==Platform.Self||GetWindowThreadProcessId(h,out var pid)==0||pid!=owner)return false;
   try{
    using(var p=Process.GetProcessById((int)pid))
     return string.Equals(p.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase);
   }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
   return false;
  }
  static void CloseTestWindows(){
   // Also clean up a child that failed recognition as @files. Never send
   // WM_CLOSE to an unrelated browser, another desktop, or the parent.
   if(!PrivateDesktop())return;
   EnumDesktopWindows(GetThreadDesktop(GetCurrentThreadId()),(h,_)=>{
    if(IsWindowVisible(h)&&Title(h).EndsWith(" · Prism",StringComparison.Ordinal)&&
       GetWindowThreadProcessId(h,out var pid)!=0&&Ours(h,pid))
      PostMessageW(h,0x10,IntPtr.Zero,IntPtr.Zero);
    return true;
   },IntPtr.Zero);
  }
  static TaskItem[] Peers()=>WindowOps.Sample(null).Where(t=>t.Key=="@files").ToArray();
  static async Task<TaskItem> WaitFor(string heading,int timeout){
   var time=Stopwatch.StartNew();
   do {
    await Task.Delay(70);
    var matches=Peers();
    if(matches.Length>1)throw new Exception("duplicate peer windows");
    if(matches.Length==1&&Title(matches[0].Handle)==heading+" · Prism"&&Ours(matches[0].Handle,matches[0].Pid))
     return matches[0];
   }while(time.ElapsedMilliseconds<timeout);
   throw new TimeoutException("file window "+heading);
  }
  static void Check(bool ok,string message){
   File.AppendAllText(log,(ok?"PASS ":"FAIL ")+message+Environment.NewLine);
   if(!ok)throw new Exception(message);
  }
  static void CheckPreferences(){
   var before=Theme.SettingsPath;
   bool configured=Theme.Configured,save=Theme.CanSave;
   int size=Theme.FileSize;
   if(File.Exists(Settings))throw new IOException("fixture already exists");
   try{
    Theme.SettingsPath=Settings;Theme.CanSave=true;Theme.Configured=false;
    Theme.FileSize=125;Theme.SaveFileSize();
    Check(Theme.PublicFolder(Settings)&&File.ReadAllLines(Settings).SequenceEqual(new[]{"publicsetup=0","filesize=125"}),
     "cold file scale does not bypass first-run setup");
    File.WriteAllLines(Settings,new[]{"publicsetup=230","palette=4","wine=0","filesize=100"});
    Theme.FileSize=150;Theme.SaveFileSize();
    Check(File.ReadAllLines(Settings).SequenceEqual(new[]{"publicsetup=230","palette=4","wine=0","filesize=150"}),
     "file scale preserves active setup and palette");
    Theme.Configured=true;Theme.FileSize=75;Theme.Save();
    Check(Theme.FileSize==150&&File.ReadAllLines(Settings).Contains("filesize=150"),"Dock preserves peer changes");
    Theme.FileSize=100;Theme.SavePreset();
    Check(File.ReadAllLines(Settings).Contains("filesize=100"),"intentional preset reset wins");
    File.WriteAllText(Settings,"palette=4");
    Theme.SaveFileSize();
    Check(!Theme.CanSave&&File.ReadAllText(Settings)=="palette=4","unrecognized settings protected");
   }finally{
    Theme.SettingsPath=before;Theme.CanSave=save;Theme.Configured=configured;Theme.FileSize=size;
    if(File.Exists(Settings))File.Delete(Settings);
   }
  }
  static string LoginStamp(){
   var folder=Environment.GetFolderPath(Environment.SpecialFolder.Startup,Environment.SpecialFolderOption.DoNotVerify);
   if(string.IsNullOrEmpty(folder))throw new InvalidOperationException("startup directory unavailable");
   var file=new FileInfo(Path.Combine(folder,LoginShortcut.Name));
   return file.Exists?file.Length+"-"+file.LastWriteTimeUtc.Ticks:"absent";
  }
  [STAThread] public static int Main(string[] args){
   if(!PrivateDesktop()||!string.Equals(new DirectoryInfo(root).Name,"qa",StringComparison.OrdinalIgnoreCase))return 20;
   Theme.CanSave=false;
   if(args.Length>0&&new[]{"--folder","--folder-group","--select","--files-show"}.Contains(args[0]))
    return RunPeer(args);
   if(!args.SequenceEqual(new[]{"--smoke"}))return 21;
   using(var launches=new Semaphore(0,32,testScope+"launches",out var created))
    return created?RunDock(launches):22;
  }
  static int RunDock(Semaphore launches){
   File.WriteAllText(log,"Private desktop, file process isolation.\r\n");
   int result=1;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   app.Startup+=async(s,e)=>{
    Theme.Use(2);Theme.ReplaceBar=true;Theme.DockStatus=true;Theme.Avoid=3;
    var host=new Host(true);
    host.SeparateFiles=true;
    int pulses=0;
    var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(50)};
    timer.Tick+=(sender,eventArgs)=>pulses++;
    try{
     var stamp=LoginStamp();CheckPreferences();
     Theme.FunnelEnabled=true;
     var folder=new DirectoryInfo(Path.Combine(root,"..","..","shell-theme"));
     Check(folder.Exists&&Peers().Length==0,"isolated fixture ready");
     host.Start();timer.Start();
     var dock=new WindowInteropHelper(host.Dock).Handle;
     for(int i=0;i<50&&!IsWindowVisible(dock);i++)await Task.Delay(16);
     Check(IsWindowVisible(dock),"Dock visible before cold open");
     var visible=Stopwatch.StartNew();
     host.OpenFolder(null);
     var first=await WaitFor("此电脑",4300);
     Check(first.Pid!=Platform.Self&&first.Handle!=IntPtr.Zero,"This PC in a separate process");
     using(var peer=Process.GetProcessById((int)first.Pid)){
      var processHandle=peer.Handle;
      await Task.Delay(380);
      Check(!peer.HasExited&&pulses>0&&host.Dock.IsVisible,"cold drive window remains alive and Dock dispatcher advances");
      host.OpenFolder(folder.FullName);
      var second=await WaitFor(folder.Name,2500);
      Check(first.Handle==second.Handle&&first.Pid==second.Pid,"second folder reused PID and HWND");
      await Task.Delay(320);
      var current=Peers();
      Check(current.Length==1&&current[0].Handle==first.Handle&&Ours(first.Handle,first.Pid),
       "single file window after handoff");
      Check(launches.WaitOne(0)&&!launches.WaitOne(0),"one helper launch for two requests");
      Check(!FilePeer.IsFull(second.Handle),"initial normal window");
      foreach(bool full in new[]{true,false}){
       host.Do(second,"full");
       for(int i=0;i<60&&FilePeer.IsFull(second.Handle)!=full;i++)await Task.Delay(16);
       Check(IsWindowVisible(second.Handle)&&FilePeer.IsFull(second.Handle)==full,
        full?"Dock entered file fullscreen":"Dock restored file window");
      }
      using(var begin=EventWaitHandle.OpenExisting(Signal(first.Pid,"begin")))
      using(var ready=EventWaitHandle.OpenExisting(Signal(first.Pid,"ready")))
      using(var done=EventWaitHandle.OpenExisting(Signal(first.Pid,"done"))){
       begin.Set();
       Check(await Arrived(ready,1200),"file dispatcher intentionally blocked");
       int before=pulses;
       var duration=Stopwatch.StartNew();
       var request=FilePeer.Send(null,FileRoute.Show);
       var winner=await Task.WhenAny(request,Task.Delay(1400));
       var ms=duration.ElapsedMilliseconds;
       Check(winner==request&&!await request&&ms<=1400&&!done.WaitOne(0),
        "Show bounded failure during stall ("+ms+" ms)");
       Check(pulses>=before+5&&IsWindowVisible(dock)&&new WindowInteropHelper(host.Dock).Handle==dock,
        "Dock dispatcher advanced during blocked Show ("+(pulses-before)+" ticks)");
       Check(await Arrived(done,2100),"file dispatcher resumed");
       await Task.Delay(150);
       current=Peers();
       Check(!launches.WaitOne(0)&&current.Length==1&&current[0].Handle==first.Handle&&
        current[0].Pid==first.Pid&&!peer.HasExited,"no duplicate file process or window after timeout");
      }
      host.Tasks=Peers().ToList();
      using(var yellow=EventWaitHandle.OpenExisting(Signal(first.Pid,"yellow")))
      using(var palette=EventWaitHandle.OpenExisting(Signal(first.Pid,"palette"))){
       File.WriteAllLines(Settings,new[]{"publicsetup=230","palette=4","filesize=125","funnel=1"});
       Check(await FilePeer.Send(null,FileRoute.Refresh),"theme refresh accepted");
       await Task.Delay(140);yellow.Set();
       Check(await Arrived(palette,1200),"palette and scale reached independent window");
       for(int i=0;i<50&&!IsIconic(second.Handle);i++)await Task.Delay(25);
       Check(IsIconic(second.Handle),"file yellow control still minimizes");
       Check(await FilePeer.Send(null,FileRoute.Show),"show accepted");
       for(int i=0;i<50&&IsIconic(second.Handle);i++)await Task.Delay(25);
       Check(!IsIconic(second.Handle)&&Title(second.Handle)==folder.Name+" · Prism","same tab restored");
      }
      int ticks=pulses;
      host.Do(second,"close");
      for(int i=0;i<32&&!peer.HasExited;i++)await Task.Delay(55);
      Check(peer.HasExited&&GetExitCodeProcess(processHandle,out var code)&&code==0,"normal child shutdown via Dock");
      await Task.Delay(190);
      Check(Peers().Length==0&&pulses>ticks&&host.Dock.IsVisible&&dock!=IntPtr.Zero&&
       new WindowInteropHelper(host.Dock).Handle==dock&&IsWindowVisible(dock),
       "original Dock still visible and responsive");
     }
     Check(LoginStamp()==stamp,"Windows login item unchanged");
     // LiveSmoke requires a complete sequence of single-Dock observations.
     await Task.Delay(Math.Max(0,5300-(int)visible.ElapsedMilliseconds));
     Check(IsWindowVisible(dock)&&!launches.WaitOne(0),"single Dock survived 5s without relaunch");
     result=0;
    }catch(Exception ex){File.AppendAllText(log,ex.ToString());}
    finally{timer.Stop();if(result!=0)CloseTestWindows();if(File.Exists(Settings))File.Delete(Settings);host.Quit();}
   };
   app.Run();return result;
  }
 }
}
