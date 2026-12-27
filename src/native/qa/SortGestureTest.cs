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
  internal async Task PerfScenarios(Action<string> log){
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
   var original=rows.ToArray();
   async Task WaitForOrder(){
    int mode=tab.Sort;bool reverse=tab.Reverse;
    var text=StringComparer.CurrentCultureIgnoreCase;
    int Compare(Entry a,Entry b){
     if(a.Folder!=b.Folder)return a.Folder?-1:1;
     int value=mode==1?a.Modified.CompareTo(b.Modified):mode==2?a.Bytes.CompareTo(b.Bytes):mode==3?text.Compare(a.Kind,b.Kind):0;
     if(value==0)value=text.Compare(a.Name,b.Name);
     if(value==0)value=StringComparer.Ordinal.Compare(a.Location,b.Location);
     return reverse?-Math.Sign(value):value;
    }
    var expected=await Task.Run(()=>original.OrderBy(v=>v,Comparer<Entry>.Create(Compare)).ToArray());
    for(int i=0;i<100&&!visible.SequenceEqual(expected);i++)await Task.Delay(15);
    if(!visible.SequenceEqual(expected)||!tab.Chosen.Contains(key)||cursor<0||visible[cursor].Location!=key)
     throw new Exception("wrong sort or focus after "+mode+" / "+reverse);
    UpdateLayout();
   }
   var times=new List<double>();
   foreach(int mode in new[]{2,3,1,2,0,3,2,0,1}){
    var timer=Stopwatch.StartNew();SortBy(mode);timer.Stop();
    times.Add(timer.Elapsed.TotalMilliseconds);
    await WaitForOrder();
   }
   times.Sort();log("9 column clicks: synchronous work p50="+times[4].ToString("F3")+" ms");
   SortBy(0);SortBy(3);SortBy(2);SortBy(2);
   await WaitForOrder();
   log("PASS rapid changes and invert, last order wins, selected identity retained");
   tab.Chosen.Clear();scroller.ScrollToVerticalOffset(0);UpdateLayout();
   double rh=RowHeight;
   foreach(var mods in new[]{ModifierKeys.None,ModifierKeys.Control,ModifierKeys.Shift}){
    tab.Chosen.Clear();
    var before=new HashSet<string>(new[]{visible[2].Location,visible[5].Location,visible[9000].Location,visible[11802].Location});
    tab.Chosen.UnionWith(before);
    press=new Press{Start=new Point(0,11000*rh+.5*rh),Drawing=true,Mods=mods,Before=before};
    var cost=new List<double>();
    for(int i=0;i<29;i++){
     int firstRow=i<6?i:Math.Abs(i%10-5);
     press.Current=new Point(Math.Min(CellWidth-2,scroller.ViewportWidth-2),(firstRow+.25)*rh);
     var timer=Stopwatch.StartNew();RepaintBand();timer.Stop();
     if(i>1)cost.Add(timer.Elapsed.TotalMilliseconds);
     var expected=new HashSet<string>(visible.Skip(firstRow).Take(11001-firstRow).Select(x=>x.Location));
     if(mods==ModifierKeys.Control)expected.SymmetricExceptWith(before);
     if(mods==ModifierKeys.Shift)expected.UnionWith(before);
     if(!tab.Chosen.SetEquals(expected)||cursor!=11000||anchor!=firstRow+(mods==ModifierKeys.Control&&before.Contains(visible[firstRow].Location)?1:0))
       throw new Exception("marquee changed "+mods+" selection at "+firstRow+" count="+tab.Chosen.Count);
    }
    cost.Sort();log("11000-row marquee "+mods+" incremental median="+cost[cost.Count/2].ToString("F4")+" ms");
    EndPointer(true);if(!tab.Chosen.SetEquals(before))throw new Exception("cancelled marquee changed selection");
   }
   log("PASS marquee growth/shrink, shift/control and cancellation");
   tab.Chosen.Clear();tab.Chosen.Add(key);Populate();UpdateLayout();
   var priorRows=visible;
   SortBy(3);press=new Press{Index=4};
   for(int i=0;i<180&&ordering?.Result==null;i++)await Task.Delay(10);
   if(ordering?.Result==null||priorRows!=visible)throw new Exception("sort moved a pressed item");
   EndPointer(false);internalDrag=true;await Task.Delay(110);
   if(ordering?.Result==null||priorRows!=visible)throw new Exception("sort moved an OLE target");
   internalDrag=false;StopHold();await WaitForOrder();
   // A second click inverts within the folder/file sections.
   SortBy(3);await WaitForOrder();
   log("PASS ordering waits for mouse release and OLE completion; folders stay first");
   SetView(true);scroller.ScrollToVerticalOffset(0);UpdateLayout();
   int cols=tileColumns,lines=Math.Min(5,(int)(scroller.ViewportHeight/RowHeight));
   if(cols<3||lines<2)throw new Exception("grid too small for scenario");
   int sx=cols/2,sy=lines/2;
   Point PointAt(int x,int y)=>new Point(CellWidth*(x+.50),RowHeight*(y+.50));
   foreach(var mods in new[]{ModifierKeys.None,ModifierKeys.Control,ModifierKeys.Shift}){
    var before=new HashSet<string>(visible.Where((_,i)=>i<cols*lines&&i%3==1).Select(x=>x.Location));
    tab.Chosen.Clear();tab.Chosen.UnionWith(before);
    press=new Press{Start=PointAt(sx,sy),Drawing=true,Mods=mods,Before=before};
    for(int r=0;r<90;r++){
     int x=rng.Next(cols),y=rng.Next(lines);
     press.Current=PointAt(x,y);RepaintBand();
     var expected=new HashSet<string>();
     for(int ty=Math.Min(y,sy);ty<=Math.Max(y,sy);ty++)for(int tx=Math.Min(x,sx);tx<=Math.Max(x,sx);tx++)
       expected.Add(visible[ty*cols+tx].Location);
     if(mods==ModifierKeys.Control)expected.SymmetricExceptWith(before);
     if(mods==ModifierKeys.Shift)expected.UnionWith(before);
     if(!tab.Chosen.SetEquals(expected))throw new Exception("grid "+mods+" attempt "+r+" got "+tab.Chosen.Count+" expected "+expected.Count);
    }
    EndPointer(true);
    if(!tab.Chosen.SetEquals(before))throw new Exception("grid selection lost");
   }
   log("PASS 270 randomized grid changes including reversals and cancellation");
   // Scroll far enough to rebind every folder visible at the top. Hover
   // must resolve to the new path. A detached button must reject the drag.
   DragDropEffects Over(Button b){
    var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
    var probe=(DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs),flags,null,
      new object[]{new DataObject(DataFormats.FileDrop,new[]{Path.Combine(current,"no-transfer.txt")}),
        DragDropKeyStates.LeftMouseButton,DragDropEffects.Copy,b,new Point(12,12)},null);
    probe.RoutedEvent=DragDrop.DragOverEvent;b.RaiseEvent(probe);
    return probe.Effects;
   }
   foreach(bool tiles in new[]{true,false}){
    SetView(tiles);scroller.ScrollToVerticalOffset(0);UpdateLayout();
    var old=items.ToDictionary(x=>x,x=>new {Index=(int)x.Tag,Path=Resolve(x).Location});
    scroller.ScrollToVerticalOffset(18*RowHeight);UpdateLayout();PaintRows();UpdateLayout();
    int count=0;
    foreach(var button in items){
     if(!old.TryGetValue(button,out var previous))continue;
     var row=Resolve(button);
     if(row==null||!row.Folder||!button.AllowDrop||((int)button.Tag==previous.Index)!=(row.Location==previous.Path))throw new Exception("folder reuse "+tiles+" tag="+button.Tag+" was="+previous.Index+" drop="+button.AllowDrop);
     if(Over(button)!=DragDropEffects.Copy||hoverPath!=row.Location||hoverFolder!=button)
      throw new Exception("recycled drag target pointed to an old folder");
     StopHold();if((int)button.Tag!=previous.Index)count++;
    }
    if(count==0)throw new Exception("no folders reused");
    var detached=items.First();scroller.ScrollToVerticalOffset(0);SetView(!tiles);UpdateLayout();
    if(Over(detached)!=DragDropEffects.None||hoverFolder!=null)throw new Exception("removed destination accepted a drag");
    log("PASS "+count+" recycled folder hover targets, detached control refused, tiles="+tiles);
   }
   SortBy(1);CancelLoad();var retained=contents;
   await Task.Delay(140);if(ordering!=null||retained!=contents)throw new Exception("late sort committed after cancellation");
   log("PASS order discarded on reload");
  }
 }
 internal static class SortGestureTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  [STAThread] public static int Main(string[] args){
   var name=new StringBuilder(320);
   if(!args.SequenceEqual(new[]{"--smoke"})||!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,640,out _)||
       !name.ToString().StartsWith("PrismQA")||!Guid.TryParseExact(name.ToString().Substring(7),"N",out _))return 20;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sort-gesture.log");
   File.WriteAllText(file,"Fixture 12000 rows · "+typeof(Browser).Assembly.GetName().Version+Environment.NewLine);
   Action<string> log=s=>File.AppendAllText(file,s+Environment.NewLine);
   app.Startup+=async(s,e)=>{
    Browser b=null;
    try{
     Theme.CanSave=false;Theme.Use(2);Theme.FileSize=100;
     b=new Browser(null,(w,go,menu,tab)=>new Grid(),()=>new string[0]);
     b.Width=1060;b.Height=656;b.Show();await Task.Delay(260);await b.PerfScenarios(log);b.Close();
     app.Shutdown(0);
    }catch(Exception x){log(x.ToString());app.Shutdown(1);}
   };
   return app.Run();
  }
 }
}