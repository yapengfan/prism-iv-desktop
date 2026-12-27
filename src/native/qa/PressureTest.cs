// Each CPU worker is bounded to 3.3 seconds and BelowNormal priority.
// Never create this fixture on the user's desktop.
using System;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using System.Windows;

namespace Prism {
 static class PressureTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  static readonly string log=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"pressure.log");
  static void Log(string s)=>File.AppendAllText(log,s+Environment.NewLine);
  static void Check(bool v,string s){if(!v)throw new Exception(s);Log("PASS "+s);}
  static T Field<T>(object instance,string name)=>(T)instance.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(instance);
  [STAThread]static int Main(string[] args){
   var name=new StringBuilder(160);
   if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,320,out _)||!name.ToString().StartsWith("PrismQA")||
    !Guid.TryParseExact(name.ToString().Substring(7),"N",out _))return 20;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   if(args.Length==2&&args[0]=="--worker"&&Guid.TryParseExact(args[1],"N",out _)){
    using(var run=EventWaitHandle.OpenExisting(@"Local\PrismQA.Pressure."+args[1])){
     app.Startup+=async(s,e)=>{
       var w=new Window{Title="Prism QA Render Load",Width=540,Height=330};w.Show();
       w.Closed+=(a,b)=>app.Shutdown();
       if(await Task.Run(()=>run.WaitOne(3500))){
         var wall=Stopwatch.StartNew();
         for(int i=0;i<3;i++){
          var thread=new Thread(()=>{while(wall.ElapsedMilliseconds<3300)Thread.SpinWait(12000);});
          thread.IsBackground=true;thread.Priority=ThreadPriority.BelowNormal;thread.Start();
         }
       }
       await Task.Delay(14200);app.Shutdown();
     };
     app.Run();return 0;
    }
   }
   int result=1;
   app.Startup+=async(s,e)=>{
    File.WriteAllText(log,"Isolated desktop, process samples, bounded load.\r\n");
    Theme.CanSave=false;Theme.Motion=true;Theme.Avoid=2;Theme.Adaptive=true;
    var h=new Host(true);h.Start();
    try{
     h.AnimateGlass();
     Check(h.YieldFullscreen(true)&&!h.Dock.IsVisible&&Theme.Quiet,"fullscreen yields the Dock monitor");
     Check(h.YieldFullscreen(true)&&!Field<bool>(h,"rendering")&&
       !Field<System.Windows.Threading.DispatcherTimer>(h,"draw").IsEnabled,"covered monitor stays idle");
     Check(!h.YieldFullscreen(false)&&!Theme.Quiet&&Field<long>(h,"nextList")==0,"refresh due immediately on return");
     if(Environment.ProcessorCount<8){
      Log("Small machine, real CPU fixture skipped");await Task.Delay(3200);result=0;return;
     }
     var token=Guid.NewGuid().ToString("N");
     using(var run=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\PrismQA.Pressure."+token))
     using(var child=Process.Start(new ProcessStartInfo{FileName=Assembly.GetExecutingAssembly().Location,UseShellExecute=false,CreateNoWindow=true,Arguments="--worker "+token,WindowStyle=ProcessWindowStyle.Hidden})){
      TaskItem Find()=>WindowOps.List().FirstOrDefault(t=>t.Pid==child.Id&&t.Title=="Prism QA Render Load");
      for(int i=0;i<28&&Find()==null;i++)await Task.Delay(80);
      var task=Find();
      Check(task!=null,"separate foreground-window fixture ready");
      try{
       var clock=Stopwatch.StartNew();
       var budget=Field<RenderBudget>(h,"budget");
       bool fresh=budget.Poll(0,task.Handle,true);
       Check(!fresh,"initially active");
       double baseline=child.TotalProcessorTime.TotalMilliseconds;
       run.Set();bool paused=false,resumed=false;long at=0;
       for(int i=0;i<10;i++){
        await Task.Delay(1230);
        long now=clock.ElapsedMilliseconds;
        bool hold=budget.Poll(now,task.Handle,true);
        h.ApplyBudget(hold);
        child.Refresh();
        Log(now+"ms fixture cpu="+Math.Round(child.TotalProcessorTime.TotalMilliseconds-baseline)+"ms quiet="+hold);
        if(hold&&!paused){at=now;paused=true;}
        if(hold){
         h.AnimateGlass();
         if(System.Windows.Automation.AutomationProperties.GetItemStatus(h.Dock)!="忙时静止")throw new Exception("status not exposed");
         if(Field<bool>(h,"rendering")||Field<System.Windows.Threading.DispatcherTimer>(h,"draw").IsEnabled)throw new Exception("decorative timer");
        }
        if(!hold&&paused){resumed=true;Log("resumed after "+(now-at)+"ms in reduced mode");break;}
       }
       Check(System.Windows.Automation.AutomationProperties.GetItemStatus(h.Dock)=="","idle accessible status restored");
       Check(paused&&resumed,"real GetProcessTimes thresholds suspended and resumed without an app change");
       Check(WindowOps.Act(task,"min"),"minimize target");await Task.Delay(390);
       Check(Find()?.Minimized==true,"target minimized");
       h.Tasks=WindowOps.List();h.Dock.Update(true);await Task.Delay(130);
       var r=h.Dock.IconRect(task);Check(!r.IsEmpty,"running app has a reachable target");
       var pt=new Point(r.Left+r.Width/2,r.Top+r.Height/2);
       h.Dock.TrackSpring(pt);h.Dock.CompleteSpring(pt,false);Check(Find()?.Minimized==true,"a released drag cannot switch windows");
       h.Dock.TrackSpring(pt);h.Dock.CompleteSpring(pt,true);await Task.Delay(450);
       Check(Find()?.Minimized==false,"file hover activates the matching real target");
       result=0;
      }finally{WindowOps.Act(task,"close");}
     }
    }catch(Exception error){Log(error.ToString());}
    finally{h.Quit();}
   };
   app.Run();return result;
  }
 }
}
