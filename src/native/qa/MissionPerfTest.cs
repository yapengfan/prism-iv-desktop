// Compile with the same mock platform, shelf and host as MissionTest.cs.
// No native windows, thumbnail registration or title collection.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
namespace Prism {
 static class MissionPerfTest {
  [STAThread]static int Main(){
   try{
    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
    Theme.Use(2);Theme.CanSave=false;Theme.Quiet=false;
    Platform.Area=new Rect(0,0,1650,1030);
    var host=new Host();
    var samples=Enumerable.Range(1,75).Select(i=>new TaskItem{Handle=new IntPtr(i),Title="项目复核 "+(i%3==0?"合同":"财务")+" "+i,
      Key=i%2==0?"list":"notes",App="文档"}).ToList();
    var m=new Mission(host,samples);
    object field(string n)=>typeof(Mission).GetField(n,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(m);
    void call(string name,params object[] a)=>typeof(Mission).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(m,a);
    var search=(TextBox)field("search");var cells=(UniformGrid)field("cells");
    var v=(FrameworkElement)m.Content;var box=new Size(m.Width,m.Height);
    void Draw(){v.Measure(box);v.Arrange(new Rect(box));v.UpdateLayout();}
    Draw();
    void Measure(string label,int count,Action<int> action){
     var times=new double[count];var allocated=new long[count];var sw=new Stopwatch();
     action(0);action(1);
     for(int i=0;i<count;i++){
      long start=GC.GetAllocatedBytesForCurrentThread();sw.Restart();
      action(i);sw.Stop();
      allocated[i]=GC.GetAllocatedBytesForCurrentThread()-start;times[i]=sw.Elapsed.TotalMilliseconds;
     }
     Array.Sort(times);Array.Sort(allocated);
     Console.WriteLine("{0} p50={1:F3}ms n={2} alloc={3}B",label,times[count/2],count,allocated[count/2]);
    }
    var first=cells.Children[0];
    Measure("same-results",12,i=>{search.Text=i%2==0?"项目":"项目复核";Draw();});
    Console.WriteLine("same first frame retained="+ReferenceEquals(first,cells.Children[0]));
    Measure("subset",10,i=>{search.Text=i%2==0?"财务":"项目";Draw();});
    Measure("navigation",30,i=>{call("Move",i%2==0?1:-1);Draw();});
    search.Text="财务";Draw();
    if(((IList)field("results")).Count!=50||cells.Children.Count!=12)throw new Exception("wrong filtered subset");
    int idx=5;
    var button=(Button)((Grid)((Border)cells.Children[idx]).Child).Children[2];
    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    int handle=samples.Where(x=>x.Title.Contains("财务")).ElementAt(idx).Handle.ToInt32();
    if(host.Last!="switch"+handle)throw new Exception("stale activation "+host.Last);
    Console.WriteLine("PASS filtered actions map to new positions");
    return 0;
   }catch(Exception ex){Console.WriteLine(ex);return 1;}
  }
 }
}