// A fixed number of identical hover changes in A-B-B-A order. Private
// desktop, throwaway host, no real application windows or synthetic OS input.
using System;
using System.IO;
using System.Text;
using System.Collections;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Threading.Tasks;
using System.Windows.Threading;
namespace Prism {
 internal static class AnimationBudgetTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  [STAThread]public static int Main(){
   var name=new StringBuilder(320);
   if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,640,out _)||!name.ToString().StartsWith("PrismQA"))return 20;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   var log=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"animation-budget.log");
   File.WriteAllText(log,"Prism "+typeof(Host).Assembly.GetName().Version+" / isolated WPF Dock / 19 items / synthetic target changes\r\n");
   int code=1;
   app.Startup+=async (s,e)=>{
    Theme.CanSave=false;Theme.Use(2);Theme.DockStatus=Theme.Motion=Theme.Duo=true;Theme.Scale=90;Theme.Frost=4;Theme.Avoid=2;
    var h=new Host(true);
    for(int i=0;i<11;i++)h.Pins.Add(new TaskPin{Key="demo"+i,Title="Sample "+i,Glyph=new[]{"notes","chat","desktop","cells","music","camera"}[i%6]});
    h.Start();
    try{
     await Task.Delay(1000);
     const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
     var type=typeof(Shelf);var select=type.GetMethod("SelectTarget",flags);var field=type.GetField("hot",flags);
     var items=(IList)type.GetField("items",flags).GetValue(h.Dock);var clock=type.GetField("clock",flags);
     var draw=(DispatcherTimer)typeof(Host).GetField("draw",flags).GetValue(h);
     var render=typeof(Host).GetField("rendering",flags);
     void Pick(int i){field.SetValue(h.Dock,items[i]);select.Invoke(h.Dock,null);}
     if(items.Count!=19||!Theme.Animate||!h.Dock.IsVisible)throw new Exception("unexpected fixture");
     using(var process=Process.GetCurrentProcess()){
      Pick(1);await Task.Delay(300);
      double[] cpu=new double[2],ms=new double[2];
      foreach(int mode in new[]{0,1,1,0}){
       h.ApplyBudget(mode==1);Pick(0);await Task.Delay(160);
       process.Refresh();
       var start=process.TotalProcessorTime;double before=(double)clock.GetValue(h.Dock);
       var timer=Stopwatch.StartNew();
       for(int i=1;i<=24;i++){
        Pick((int)Math.Round((i<=12?i:24-i)*(items.Count-1)/12.0));
        await Task.Delay(72);
        if(!h.Dock.IsVisible||mode==1&&(draw.IsEnabled||(bool)render.GetValue(h)||h.Dock.Moving))
           throw new Exception("hidden UI or active animation when busy");
       }
       var elapsed=timer.Elapsed.TotalMilliseconds;
       process.Refresh();var used=(process.TotalProcessorTime-start).TotalMilliseconds;
       double phase=(double)clock.GetValue(h.Dock)-before;
       if(mode==1?phase!=0:phase<=0)throw new Exception("unexpected motion state");
       cpu[mode]+=used;ms[mode]+=elapsed;
       File.AppendAllText(log,String.Format("quiet={0} wall={1:F1}ms processCPU={2:F2}ms phaseDelta={3:F3}\r\n",mode,elapsed,used,phase));
      }
      File.AppendAllText(log,String.Format("48 hover targets per mode, normal={0:F2}ms / {1:F1}ms quiet={2:F2}ms / {3:F1}ms\r\n",cpu[0],ms[0],cpu[1],ms[1]));
     }
     code=0;
    }catch(Exception x){File.AppendAllText(log,x.ToString());}finally{h.Quit();}
   };
   app.Run();return code;
  }
 }
}