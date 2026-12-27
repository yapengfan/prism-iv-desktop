// Run only via qa/LiveSmoke.exe on a fresh, non-interactive desktop.
// Move the hover target via the same private handler used by the real Dock.
// No OS input or other applications involved.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
namespace Prism {
 static class DockMotionTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  [STAThread]static int Main(){
   var name=new StringBuilder(320);
   if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,640,out _)||!name.ToString().StartsWith("PrismQA"))return 20;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   string log=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"motion.log");
   var result=3;
   app.Startup+=async(s,e)=>{
     var h=new Host(true);Theme.CanSave=false;Theme.DockStatus=Theme.Motion=true;
     for(int i=0;i<11;i++)h.Pins.Add(new TaskPin{Key="mock"+i,Title="应用"+i,Glyph=new[]{"notes","chat","desktop","cells","music","camera"}[i%6]});
     h.Start();await Task.Delay(1250);
     try{
       var t=typeof(Shelf);var flags=BindingFlags.NonPublic|BindingFlags.Instance;
       var items=(IList)t.GetField("items",flags).GetValue(h.Dock);var select=t.GetMethod("SelectTarget",flags);
       var field=t.GetField("hot",flags);
       void Pick(int i){field.SetValue(h.Dock,items[i]);select.Invoke(h.Dock,null);}
       var transform=(TranslateTransform)t.GetField("travel",flags).GetValue(h.Dock);
       var times=new List<double>();var gap=new List<double>();
       var timer=new Stopwatch();double last=0;bool measure=false;
       transform.Changed+=(o,args)=>{if(!measure)return;var ts=timer.Elapsed.TotalMilliseconds;if(last>0)gap.Add(ts-last);last=ts;};
       Pick(0);await Task.Delay(300);timer.Start();measure=true;
       if(items.Count<2)throw new Exception("Not enough Dock targets");
       int end=items.Count-1;
       for(int i=1;i<=34;i++){Pick((int)Math.Round((i<18?i:34-i)*end/17.0));await Task.Delay(86);}
       var elapsed=timer.Elapsed.TotalMilliseconds;measure=false;
       await Task.Delay(1480);
       var draw=(System.Windows.Threading.DispatcherTimer)typeof(Host).GetField("draw",flags).GetValue(h);
       var rendering=(bool)typeof(Host).GetField("rendering",flags).GetValue(h);
       var until=(long)typeof(Host).GetField("illuminateUntil",flags).GetValue(h);
       var now=((Stopwatch)typeof(Host).GetField("watch",flags).GetValue(h)).ElapsedMilliseconds;
       if(draw.IsEnabled||rendering)throw new Exception("idle render loop is still active. draw="+draw.IsEnabled+
         " render="+rendering+" light remaining="+(until-now)+" moving="+h.Dock.Moving+" x="+t.GetField("x",flags).GetValue(h.Dock)+
         " target="+t.GetField("target",flags).GetValue(h.Dock)+" steps="+gap.Count+" lag="+(timer.Elapsed.TotalMilliseconds-last));
       if(h.Dock.Moving||gap.Count<15||!h.Dock.IsVisible)throw new Exception("motion failed to settle");
       gap.Sort();File.WriteAllText(log,String.Format("items={0} UI travel changes={1} elapsed={2:F1}ms median={3:F2}ms p95={4:F2}ms worst={5:F2}ms settled={6}",items.Count,gap.Count+1,elapsed,gap[gap.Count/2],gap[(int)(gap.Count*.95)],gap.Last(),!h.Dock.Moving));
       // Simulate a fully occluded composition target without changing the
       // interactive desktop. One final movement must still reach its endpoint.
       Pick(end);
       var handler=(EventHandler)Delegate.CreateDelegate(typeof(EventHandler),h,typeof(Host).GetMethod("Frame",flags));
       CompositionTarget.Rendering-=handler;
       await Task.Delay(1480);
       if(draw.IsEnabled||(bool)typeof(Host).GetField("rendering",flags).GetValue(h)||h.Dock.Moving||
          Math.Abs(transform.X+26-(double)t.GetField("target",flags).GetValue(h.Dock))>0.01)
         throw new Exception("starved DWM fallback failed to stop");
       File.AppendAllText(log,"\r\nPASS missing compositor callbacks, settled at exact position and stopped");
       Pick(0);await Task.Delay(85);h.ApplyBudget(true);
       double frozen=(double)t.GetField("clock",flags).GetValue(h.Dock);
       for(int i=0;i<21;i++){
        Pick(i%items.Count);await Task.Delay(48);
        if(!h.Dock.IsVisible||h.Dock.Moving||draw.IsEnabled||(bool)typeof(Host).GetField("rendering",flags).GetValue(h)||
         frozen!=(double)t.GetField("clock",flags).GetValue(h.Dock)||Math.Abs(transform.X+26-(double)t.GetField("target",flags).GetValue(h.Dock))>.01)
         throw new Exception("quiet should remain responsive without scheduling frames");
       }
       h.ApplyBudget(false);Pick(0);await Task.Delay(550);
       if((double)t.GetField("clock",flags).GetValue(h.Dock)<=frozen)throw new Exception("missed resume");
       File.AppendAllText(log,"\r\nPASS 21 busy hover actions, animation clock frozen, final selected position exact, resume pass");
       var oldCount=items.Count;
       t.GetField("springVisible",flags).SetValue(h.Dock,true);
       h.Pins.Add(new TaskPin{Key="mock-late",Title="稍后出现",Glyph="files"});
       h.Dock.Update(false);h.Dock.FlushDeferredLayout();
       if(items.Count!=oldCount)throw new Exception("reflow under mouse");
       t.GetField("springVisible",flags).SetValue(h.Dock,false);
       h.Dock.FlushDeferredLayout();
       if(items.Count!=oldCount+1)throw new Exception("lost deferred update");
       var current=t.GetField("travel",flags).GetValue(h.Dock);
       h.Dock.FlushDeferredLayout();
       if(!ReferenceEquals(current,t.GetField("travel",flags).GetValue(h.Dock)))throw new Exception("duplicate reflow");
       File.AppendAllText(log,"\r\nPASS one deferred reflow after a drag, no idle rebuild");result=0;
     }catch(Exception ex){File.WriteAllText(log,ex.ToString());}
     finally{h.Quit();}
   };
   app.Run();return result;
  }
 }
}
