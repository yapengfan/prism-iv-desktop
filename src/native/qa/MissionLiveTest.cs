// On LiveSmoke's private desktop, use a second disposable instance for DWM sources.
using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace Prism {
 static class MissionLiveTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  static readonly string log=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"mission-live.log");
  static T Field<T>(object obj,string name)=>(T)obj.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).GetValue(obj);
  static void Assert(bool ok,string title){
    File.AppendAllText(log,title+" "+(ok?"pass":"fail")+Environment.NewLine);
    if(!ok)throw new Exception(title);
  }
  [STAThread]static int Main(string[] args){
   var name=new StringBuilder(320);
   if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,640,out _)||!name.ToString().StartsWith("PrismQA"))return 20;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   if(args.Length==1&&args[0]=="fixture"){
     app.Startup+=async (s,e)=>{
       for(int i=0;i<2;i++)new Window{Width=410,Height=310,Title="Prism Test "+i,Content=new TextBlock{Text="Prism QA "+i}}.Show();
       await Task.Delay(11000);app.Shutdown();
     };app.Run();return 0;
   }
   int result=3;
   File.WriteAllText(log,"");
   app.Startup+=async (s,e)=>{
     var h=new Host(true);Theme.CanSave=false;Theme.DockStatus=true;h.Start();
     try{
       using(var child=Process.Start(new ProcessStartInfo{FileName=Assembly.GetExecutingAssembly().Location,UseShellExecute=false,CreateNoWindow=true,Arguments="fixture",WindowStyle=ProcessWindowStyle.Hidden})){
         List<TaskItem> test()=>WindowOps.List().Where(x=>x.Pid==(uint)child.Id&&x.Title.StartsWith("Prism Test ")).ToList();
         for(int i=0;i<60&&test().Count<2;i++)await Task.Delay(60);
         var tasks=test();
         Assert(tasks.Count==2,"private fixtures");
         var old=tasks.Select(t=>new TaskItem{Handle=t.Handle,Pid=t.Pid,OwnerThread=t.OwnerThread,WindowClass=t.WindowClass,
           AppPid=t.AppPid,Key=t.Key,App="Cached",Title="obsolete",Minimized=!t.Minimized}).ToArray();
         Assert(WindowOps.Sample(old).Count(t=>t.Pid==child.Id&&t.App=="Cached"&&t.Title!="obsolete"&&!t.Minimized)==2,"reuse identity but refresh window state");
         old[0].OwnerThread++;old[1].AppPid++;
         Assert(!WindowOps.Sample(old).Any(t=>t.App=="Cached"),"stale thread and hosted process rechecked");
         var prior=tasks.ToArray();
         var timing=Stopwatch.StartNew();
         for(int j=0;j<24;j++)WindowOps.List();
         double uncached=timing.Elapsed.TotalMilliseconds/24;
         timing.Restart();
         for(int j=0;j<24;j++)WindowOps.Sample(prior);
         File.AppendAllText(log,String.Format("Uncached mean {0:F4}ms vs steady {1:F4}ms, two windows, 24 iterations each\r\n",uncached,timing.Elapsed.TotalMilliseconds/24));
         h.Overview(tasks);
         await Task.Delay(290);
         var m=Field<Mission>(h,"mission");
         var tiles=Field<IList>(m,"tiles").Cast<object>().ToArray();
         Assert(tiles.Length==2&&tiles.All(x=>Field<IntPtr>(x,"Token")!=IntPtr.Zero&&Field<Border>(x,"Preview").Child.Visibility==Visibility.Hidden),"two live DWM thumbnails registered and updated");
         Assert(tasks.All(x=>String.Equals(x.Key,Path.GetFileNameWithoutExtension(Assembly.GetExecutingAssembly().Location),StringComparison.OrdinalIgnoreCase)),"display name is only the executable base name");
         var search=Field<TextBox>(m,"search");
         var ids=tiles.Select(x=>Field<IntPtr>(x,"Token")).ToArray();
         search.Text="Prism Test";await Task.Delay(80);
         Assert(Field<IList>(m,"tiles").Cast<object>().SequenceEqual(tiles)&&tiles.Select(x=>Field<IntPtr>(x,"Token")).SequenceEqual(ids),"same page retains both DWM registrations");
         search.Text=tasks[1].Title;await Task.Delay(110);
         Assert(Field<IList>(m,"tiles").Count==1&&Field<IList>(m,"tiles")[0]==tiles[1]&&Field<IntPtr>(tiles[1],"Token")==ids[1]&&Field<IntPtr>(tiles[0],"Token")==IntPtr.Zero,"only hidden thumbnail released");
         search.Clear();await Task.Delay(150);
         tiles=Field<IList>(m,"tiles").Cast<object>().ToArray();
         Assert(tiles.Length==2&&Field<IntPtr>(tiles[1],"Token")==ids[1]&&Field<IntPtr>(tiles[0],"Token")!=IntPtr.Zero,"restored filtered card without double registration");
         Theme.Quiet=true;m.BudgetChanged();
         Assert(tiles.All(x=>Field<IntPtr>(x,"Token")==IntPtr.Zero&&Field<Border>(x,"Preview").Child.Visibility==Visibility.Visible),"busy state releases thumbnails");
         Theme.Quiet=false;m.BudgetChanged();await Task.Delay(150);
         Assert(tiles.All(x=>Field<IntPtr>(x,"Token")!=IntPtr.Zero),"thumbnails resume");
         void call(string n,params object[] a)=>typeof(Mission).GetMethod(n,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(m,a);
         var cell=Field<FrameworkElement>(m,"cells");
         var other=Field<Border>(tiles[1],"Preview");
         typeof(Mission).GetField("dragging",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(m,0);
         call("TrackDrag",other.TranslatePoint(new Point(other.ActualWidth*.5,other.ActualHeight*.5),cell));
         Assert(Field<int>(m,"dropTarget")==1,"hover target in live preview");
         call("CommitDrag");
         Assert(tiles.All(x=>Field<IntPtr>(x,"Token")==IntPtr.Zero),"DWM released after transition");
         await Task.Delay(235);
         Assert(h.Stages().Count==1&&h.Stages()[0].Count==2&&!m.IsVisible,"group created");
         Assert(WindowOps.Act(tasks[0],"min"),"minimize fixture");
         await Task.Delay(400);
         Assert(test().Any(x=>x.Minimized),"one minimized");
         h.Group(h.Stages()[0]);await Task.Delay(480);
         Assert(!test().Any(x=>x.Minimized)&&h.Stages().Count==1,"group restored, no duplicate");
         var bounds=LayoutSlot.Work(System.Windows.Forms.Screen.FromHandle(tasks[0].Handle));
         h.TileGroup(tasks);await Task.Delay(400);
         bool near(System.Drawing.Rectangle a,System.Drawing.Rectangle b)=>Math.Abs(a.Left-b.Left)<=4&&Math.Abs(a.Right-b.Right)<=4&&Math.Abs(a.Top-b.Top)<=4&&Math.Abs(a.Bottom-b.Bottom)<=4;
         var original=new List<System.Drawing.Rectangle>();
         for(int i=0;i<tasks.Count;i++){
          Assert(WindowOps.ReadFrame(tasks[i],out var r,out _)&&near(r,LayoutSlot.Tile(bounds,2,i)),"tile "+i+" "+r+" "+LayoutSlot.Tile(bounds,2,i));
          original.Add(r);
         }
         h.layouts.FileName=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N")+".qa.json");
         try{
          string problem=h.layouts.Add(tasks,test());Assert(problem==null,"persist workspace "+problem);
          var saved=h.layouts.Load().Single();
          Assert(!File.ReadAllText(h.layouts.FileName).Contains("Prism Test"),"no document titles in file");
          Assert(saved.Resolve(tasks.Take(1).ToList(),null)==null,"missing window refuses full restore");
          Assert(saved.Resolve(tasks.AsEnumerable().Reverse().ToList(),null).First().Handle==tasks.First().Handle,"same-app windows stable across activation");
          Assert(WindowOps.Act(tasks[1],"left-up"),"send top left split");await Task.Delay(300);
          Assert(WindowOps.ReadFrame(tasks[1],out var testRect,out _)&&near(testRect,LayoutSlot.Split(bounds,"left-up")),"quarter split "+testRect);
          h.RestoreWorkspace(saved.Id);await Task.Delay(425);
          Assert(WindowOps.ReadFrame(tasks[1],out var actual,out _)&&near(actual,original[1]),"position restored "+actual);
          h.layouts.Forget(saved.Id);Assert(h.layouts.Load().Count==0,"remove saved layout");
         }finally{if(File.Exists(h.layouts.FileName))File.Delete(h.layouts.FileName);}
         h.Forget(h.Stages()[0]);Assert(h.Stages().Count==0&&test().Count==2,"remove group keeps both open");
         foreach(var t in tasks)WindowOps.Act(t,"close");
         await Task.Delay(1400);result=0;
       }
     }catch(Exception ex){File.AppendAllText(log,ex.ToString());}
     finally{h.Quit();}
   };
   app.Run();return result;
  }
 }
}
