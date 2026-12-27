// Compare exactly the same WPF operations with an older source set or the candidate.
// Synthetic rows are never opened, persisted, enumerated or sent to the shell.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Threading.Tasks;

namespace Prism {
 internal sealed partial class Browser {
  internal void PerfScenarios(Action<string> log){
   const int n=12000;
   tab.Path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Synthetic");tab.Tiles=false;
   tab.Chosen.Clear();tab.Query="";
   string[] ext={"txt","XLSX","png","docx","pdf","MD","csv","zip"};
   var rng=new Random(728);
   var rows=new List<Entry>(n);
   for(int i=0;i<n;i++){
    bool folder=i%17==0;
    var suffix=ext[i%ext.Length];
    string name="资料 "+rng.Next(500000).ToString("D6")+"-"+i.ToString("D5")+(folder?"":"."+suffix);
    rows.Add(new Entry{Name=name,Location=Path.Combine(current,name),Folder=folder,Bytes=folder?0:rng.Next(100000),
      Modified=new DateTime(2026,12,1).AddMinutes(i%250),Kind=folder?"文件夹":suffix.ToUpperInvariant(),Detail="12:34"});
   }
   string key=rows[n/2].Location;
   contents=rows;RefreshTheme();UpdateLayout();
   if(visible.Count!=n||items.Count==0||items.Count>90||watcher!=null)throw new Exception("Fixture not virtualized");
   tab.Chosen.Add(key);
   void Check(){
    if(!tab.Chosen.Contains(key)||cursor<0||visible[cursor].Location!=key)throw new Exception("Lost selection");
   }
   void Measure(string name,int count,Action<int> work){
    work(0);work(1);
    var t=new Stopwatch();double[] ms=new double[count];long[] bytes=new long[count];
    for(int i=0;i<count;i++){
     long b=GC.GetAllocatedBytesForCurrentThread();
     t.Restart();work(i);t.Stop();
     bytes[i]=GC.GetAllocatedBytesForCurrentThread()-b;ms[i]=t.Elapsed.TotalMilliseconds;
    }
    Array.Sort(ms);Array.Sort(bytes);
    log(String.Format("{0,-20} n={1} median={2:F3} ms p95={3:F3} ms allocation={4} B",
     name,count,ms[count/2],ms[(int)Math.Ceiling(count*.95)-1],bytes[count/2]));
   }
   void Rebuild(){Populate();UpdateLayout();Check();}
   Measure("sort",10,i=>{tab.Sort=i%4;tab.Reverse=(i&4)!=0;Rebuild();});
   tab.Sort=0;tab.Reverse=false;Rebuild();
   Measure("repopulate",11,i=>Rebuild());
   Measure("filter",12,i=>{tab.Query=i%2==0?"资料":"资料 ";Rebuild();});
   tab.Chosen.Clear();
   Measure("partial-filter",12,i=>{tab.Query=i%2==0?".xLsX":".txT";Populate();UpdateLayout();
    if(visible.Count!=rows.Count(x=>x.Name.EndsWith(tab.Query,StringComparison.OrdinalIgnoreCase)))throw new Exception("Invalid match");});
   tab.Chosen.Add(key);tab.Query="";Rebuild();
   Measure("select-single",60,i=>{Choose(i%12,ModifierKeys.None);UpdateLayout();});
   Choose(0,ModifierKeys.None);
   Measure("select-extend",48,i=>{Choose(8+i%6,ModifierKeys.Shift);UpdateLayout();});
   Measure("scroll-row",50,i=>{scroller.ScrollToVerticalOffset((i+4)*RowHeight);UpdateLayout();PaintRows();UpdateLayout();});
   if(first<=0||items.Count>90)throw new Exception("Bad viewport");
   foreach(var b in items)if((int)b.Tag>=visible.Count||b.DataContext!=null&&!ReferenceEquals(b.DataContext,visible[(int)b.Tag]))throw new Exception("Stale item");
   foreach(int mode in new[]{3,0,2,1})foreach(bool descending in new[]{false,true}){
    tab.Sort=mode;tab.Reverse=descending;tab.Query=mode%2==0?".TxT":"0";Populate();
    Func<Entry,object> sort=x=>mode==3?(object)x.Kind:mode==1?(object)x.Modified:mode==2?(object)x.Bytes:x.Name;
    var comp=Comparer<object>.Create((x,y)=>(descending?-1:1)*(x is string?StringComparer.CurrentCultureIgnoreCase.Compare((string)x,(string)y):((IComparable)x).CompareTo(y)));
    var expected=rows.Where(x=>x.Name.IndexOf(tab.Query,StringComparison.CurrentCultureIgnoreCase)>=0).OrderByDescending(x=>x.Folder).ThenBy(sort,comp)
       .ThenBy(x=>x.Name,comp).ThenBy(x=>x.Location,Comparer<string>.Create((x,y)=>(descending?-1:1)*StringComparer.Ordinal.Compare(x,y)));
    if(!visible.SequenceEqual(expected))throw new Exception("Order mismatch "+mode);
    foreach(var b in items){
     int i=(int)b.Tag;
     if(i>=visible.Count||b.DataContext!=null&&!ReferenceEquals(b.DataContext,visible[i]))throw new Exception("Recycled wrong button");
    }
   }
   tab.Query="";Populate();UpdateLayout();
   foreach(bool tile in new[]{true,false}){
    SetView(tile);tab.Query=".txt";Populate();UpdateLayout();
    var prior=items.ToArray();var names=prior.Select(x=>x.ToolTip.ToString()).ToArray();
    tab.Query=".xlsx";Populate();UpdateLayout();
    int recycled=0;
    foreach(var cell in items){
     int priorIndex=Array.IndexOf(prior,cell);int i=(int)cell.Tag;
     if(priorIndex>=0){
      recycled++;
      if(names[priorIndex]==cell.ToolTip.ToString())throw new Exception("Old tooltip survived");
     }
     if(cell.ToolTip.ToString()!=visible[i].Name||System.Windows.Automation.AutomationProperties.GetName(cell)!=visible[i].Name)
      throw new Exception("Stale accessible name");
     cell.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,cell));
     if(!tab.Chosen.Contains(visible[i].Location)||cursor!=i)throw new Exception("Selection followed recycled path");
    }
    if(typeof(Browser).GetNestedType("FileCell",System.Reflection.BindingFlags.NonPublic)!=null&&recycled==0)throw new Exception("No reusable controls");
    log("PASS visible labels/activation tile="+tile+" retained="+recycled+"/"+items.Count);
   }
   tab.Query="";Populate();
   log("PASS synthetic WPF workload, first="+first+" controls="+items.Count+" rows="+visible.Count);
  }
 }
 internal static class BrowserPerfTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  [STAThread] public static int Main(string[] args){
   var name=new StringBuilder(320);
   if(!args.SequenceEqual(new[]{"--smoke"})||!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,640,out _)||
       !name.ToString().StartsWith("PrismQA")||!Guid.TryParseExact(name.ToString().Substring(7),"N",out _))return 20;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"browser-perf.log");
   File.WriteAllText(file,"Fixture 12000 rows · "+typeof(Browser).Assembly.GetName().Version+Environment.NewLine);
   Action<string> log=s=>File.AppendAllText(file,s+Environment.NewLine);
   app.Startup+=async(s,e)=>{
    Browser b=null;
    try{
     Theme.CanSave=false;Theme.Use(2);Theme.FileSize=100;
     b=new Browser(null,(w,go,menu,tab)=>new Grid(),()=>new string[0]);
     b.Width=1060;b.Height=656;b.Show();await Task.Delay(260);b.PerfScenarios(log);b.Close();
     app.Shutdown(0);
    }catch(Exception x){log(x.ToString());app.Shutdown(1);}
   };
   return app.Run();
  }
 }
}