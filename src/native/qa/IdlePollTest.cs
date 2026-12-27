// Private-desktop fixture, no real HwndSource, WTS registration or taskbar lease.
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Windows;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
namespace Prism {
 internal sealed partial class Host {
  internal async Task CheckIdle(Action<string> log){
   int fired=0;
   pulse.Tick+=(s,e)=>fired++;
   if(!pulse.IsEnabled||!Dock.IsVisible)throw new Exception("host did not start");
   IntPtr handle=new System.Windows.Interop.WindowInteropHelper(Dock).Handle;
   if(handle==IntPtr.Zero||Platform.Desktop(handle)||!Platform.Desktop(IntPtr.Zero))throw new Exception("class detection");
   long allocated=GC.GetAllocatedBytesForCurrentThread();
   for(int i=0;i<1000;i++)if(Platform.Desktop(handle))throw new Exception("wrong desktop classification");
   log("1000 WPF window class checks allocated="+(GC.GetAllocatedBytesForCurrentThread()-allocated)+" B");
   Pause();int initial=fired;
   await Task.Delay(350);
   if(Dock.IsVisible||draw.IsEnabled||rendering)throw new Exception("pause leaked Dock");
   bool pausedStopped=!pulse.IsEnabled;
   log("pause 350ms ticks="+(fired-initial)+" polling="+pulse.IsEnabled);
   Pause();if(!pulse.IsEnabled||!Dock.IsVisible)throw new Exception("did not resume");
   // Do not call session.Start or Set. Only feed lock/sleep transitions.
   session=new TaskbarSession(this);
   try{
    session.OnSessionMessage(0x02b1,7);Tick();
    initial=fired;await Task.Delay(350);
    log("lock 350ms ticks="+(fired-initial)+" polling="+pulse.IsEnabled);
    bool lockedStopped=!pulse.IsEnabled;
    if(Dock.IsVisible||draw.IsEnabled||rendering)throw new Exception("lock leaked Dock");
    session.OnSessionMessage(0x0218,4);
    session.OnSessionMessage(0x0218,18);
    if(!session.Dormant||lockedStopped&&pulse.IsEnabled)throw new Exception("resume before unlocking");
    session.OnSessionMessage(0x02b1,8);
    if(session.Dormant||!pulse.IsEnabled)throw new Exception("unlock failed");
    Tick();
    session.OnSessionMessage(0x0218,4);Tick();
    bool suspendedStopped=!pulse.IsEnabled;
    session.OnSessionMessage(0x0218,7);
    if(!pulse.IsEnabled||session.Dormant)throw new Exception("resume failed");
    log("parked pause="+pausedStopped+" lock="+lockedStopped+" suspend="+suspendedStopped+"; unlock + resume were signalled");
    if(!pausedStopped||!lockedStopped||!suspendedStopped)throw new Exception("missed park");
   }finally{session.Dispose();session=null;}
   int prior=fired;await Task.Delay(2950);
   if(!Dock.IsVisible||fired-prior<5)throw new Exception("normal polling failed to restart");
   log("PASS restored visible Dock and pulse, ticks="+(fired-prior));
  }
 }
 internal static class IdlePollTest {
  [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint t);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint bytes,out uint needed);
  [STAThread]public static int Main(string[] args){
   var name=new StringBuilder(320);
   if(!args.SequenceEqual(new[]{"--smoke"})||!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,640,out _)||
       !name.ToString().StartsWith("PrismQA")||!Guid.TryParseExact(name.ToString().Substring(7),"N",out _))return 20;
   int code=1;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"idle-poll.log");
   File.WriteAllText(path,"Idle poll "+typeof(Host).Assembly.GetName().Version+Environment.NewLine);
   Action<string> log=t=>File.AppendAllText(path,t+Environment.NewLine);
   app.Startup+=async(s,e)=>{
    Theme.CanSave=false;Theme.Use(2);Theme.Avoid=2;
    var h=new Host(true);
    try{h.Start();await h.CheckIdle(log);code=0;}
    catch(Exception ex){log(ex.ToString());}
    finally{h.Quit();}
   };
   app.Run();return code;
  }
 }
}