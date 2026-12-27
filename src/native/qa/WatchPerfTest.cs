// A shallow watcher on one private folder. No user data or system association.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;

namespace Prism {
 internal sealed partial class Browser {
  internal async Task WatchScenarios(string[] files,string added,string renamed,Action<string> log){
   async Task Await(Func<bool> ok,string why){
    for(int i=0;i<130&&!ok();i++)await Task.Delay(15);
    if(!ok())throw new Exception(why);
   }
   await Await(()=>!loading&&contents.Count==files.Length&&watcher!=null,"initial directory");
   SetView(false);Choose(68,ModifierKeys.None);Reveal();await Task.Delay(60);
   var selection=tab.Chosen.Single();
   async Task Flush(){
    await Await(()=>dirty,"watch signal");
    await Task.Delay(42);refreshDelay.Stop();RefreshChanges();
    await Await(()=>!refreshing,"metadata refresh");UpdateLayout();
   }
   var ms=new List<double>();var bytes=new List<long>();
   int reused=0;
   for(int r=0;r<7;r++){
    var old=contents.ToDictionary(x=>x.Location);string p=files[files.Length-2];
    File.AppendAllText(p,"z");
    await Await(()=>dirty,"changed signal");await Task.Delay(40);
    refreshDelay.Stop();
    long alloc=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
    var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    System.Windows.Threading.DispatcherHookEventHandler check=(sender,e)=>{if(!refreshing)done.TrySetResult(true);};
    Dispatcher.Hooks.OperationCompleted+=check;
    var watch=Stopwatch.StartNew();RefreshChanges();
    if(refreshing)await Task.WhenAny(done.Task,Task.Delay(1900));
    Dispatcher.Hooks.OperationCompleted-=check;
    UpdateLayout();watch.Stop();
    long delta=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-alloc;
    if(refreshing||contents.Single(x=>x.Location==p).Bytes!=r+1||!tab.Chosen.Contains(selection))throw new Exception("Changed data stale");
    reused=contents.Count(x=>old.TryGetValue(x.Location,out var before)&&ReferenceEquals(x,before));
    if(r!=0){ms.Add(watch.Elapsed.TotalMilliseconds);bytes.Add(delta);}
   }
   ms.Sort();bytes.Sort();
   log(String.Format("last-write n={0} files={1} p50={2:F3}ms allocated-domain={3}B retained={4}",ms.Count,files.Length,ms[ms.Count/2],bytes[bytes.Count/2],reused));
   if(reused!=files.Length-1)throw new Exception("a single write replaced unrelated records");
   var y=scroller.VerticalOffset;
   File.WriteAllText(added,"addition");await Flush();await Task.Delay(90);
   if(visible.Count!=files.Length+1||!tab.Chosen.Contains(selection)||scroller.VerticalOffset<y)throw new Exception("add/anchor");
   File.Move(selection,renamed);await Flush();
   if(!tab.Chosen.Contains(renamed)||visible.Any(e=>e.Location==selection))throw new Exception("rename not followed");
   File.Move(renamed,selection);File.Delete(added);await Flush();
   if(!tab.Chosen.Contains(selection)||visible.Count!=files.Length)throw new Exception("coalesced rename/delete");
   SortBy(2);File.AppendAllText(files[4],"12345678");await Flush();
   if(visible.Last().Location!=files[4])throw new Exception("size sort stale");
   SortBy(2);File.AppendAllText(files[5],"123456789");await Flush();
   if(visible.First().Location!=files[5])throw new Exception("reverse sort stale");
   tab.Query="001";Populate();
   File.AppendAllText(files[1],"sample");await Flush();
   if(!visible.Any(e=>e.Location==files[1]&&e.Bytes==6))throw new Exception("filter stale");
   tab.Query="";Populate();
   for(int i=100;i<185;i++)File.AppendAllText(files[i],"abc");
   await Flush();
   if(visible.Count(e=>e.Bytes==3)!=85)throw new Exception("burst fallback missed records");
   foreach(var b in items)if(b.DataContext!=null&&!ReferenceEquals(b.DataContext,visible[(int)b.Tag]))throw new Exception("reused stale binding");
   log("PASS add, remove, two renames, sort in both directions, filter, scroll, 85 path burst");
   // A selected preview suspends refresh without losing the pending batch.
   Choose(visible.FindIndex(x=>x.Location==files[11]),ModifierKeys.None);QuickLook();
   if(preview==null)throw new Exception("preview did not open");
   File.AppendAllText(files[12],"deferred");
   await Await(()=>dirty,"preview pending");await Task.Delay(70);
   if(refreshDelay.IsEnabled||contents.Single(x=>x.Location==files[12]).Bytes!=0)throw new Exception("preview still polling");
   DismissPreview();if(!refreshDelay.IsEnabled)throw new Exception("refresh did not re-arm");
   await Flush();
   if(contents.Single(x=>x.Location==files[12]).Bytes!=8)throw new Exception("preview lost changes");
   log("PASS no refresh timer behind preview, batch replayed");
   File.SetAttributes(files[16],FileAttributes.Hidden);await Flush();
   if(visible.Any(x=>x.Location==files[16]))throw new Exception("hidden attr not removed");
   File.SetAttributes(files[16],FileAttributes.Normal);await Flush();
   if(!visible.Any(x=>x.Location==files[16]))throw new Exception("hidden attr not restored");
   string mixed=Path.ChangeExtension(files[18],".TXT");
   File.Move(files[18],mixed);await Flush();
   if(!visible.Any(x=>x.Location==mixed)||visible.Any(x=>x.Location==files[18]))throw new Exception("case only rename failed");
   File.Move(mixed,files[18]);await Flush();
   log("PASS hidden/visible attribute and case-only rename");
   // Deterministically inject a missed record with the watcher disconnected.
   // A subsequent rescan must repair it even though only file 20 is signalled.
   watcher.Source.EnableRaisingEvents=false;
   File.AppendAllText(files[19],"missed");watcher.NeedsScan=true;
   watcher.Source.EnableRaisingEvents=true;
   File.AppendAllText(files[20],"incoming");await Flush();
   if(watcher.NeedsScan||contents.Single(x=>x.Location==files[19]).Bytes!=6||
      contents.Single(x=>x.Location==files[20]).Bytes!=8)throw new Exception("lost batch not repaired");
   var baseOrder=sorted;
   tab.Query="001";tab.Subfolders=true;ApplyQuery();
   await Await(()=>deepRead==null&&matches!=null,"deep search");int hits=visible.Count;
   if(hits==0||hits>=contents.Count||matches.Order==null)throw new Exception("search not scoped");
   tab.Query="";tab.Subfolders=false;ApplyQuery();
   if(sorted!=baseOrder||visible.Count!=files.Length)throw new Exception("directory ordering discarded during search");
   log("PASS missed record rescan, independent ordering for "+hits+" deep matches");
   File.AppendAllText(files[7],"cancel");await Await(()=>dirty,"cancel pending");refreshDelay.Stop();RefreshChanges();
   NavigateTo(null);await Task.Delay(160);
   if(current!=null||watcher!=null||contents.Count!=0||refreshDelay.IsEnabled)throw new Exception("late results applied after navigation");
   log("PASS navigation during refresh");
  }
 }
 internal static class WatchPerfTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  [STAThread] public static int Main(string[] args){
   var name=new StringBuilder(320);
   if(!args.SequenceEqual(new[]{"--smoke"})||!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,640,out _)||
       !name.ToString().StartsWith("PrismQA")||!Guid.TryParseExact(name.ToString().Substring(7),"N",out _))return 20;
   AppDomain.MonitoringIsEnabled=true;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   string qa=AppDomain.CurrentDomain.BaseDirectory,log=Path.Combine(qa,"watch-perf.log");
   File.WriteAllText(log,"Watcher fixture · "+typeof(Browser).Assembly.GetName().Version+Environment.NewLine);
   Action<string> record=s=>File.AppendAllText(log,s+Environment.NewLine);
   app.Startup+=async(s,e)=>{
    Browser b=null;int result=1;
    string dir=Path.Combine(qa,"WatchPerf-"+Guid.NewGuid().ToString("N"));
    var files=Enumerable.Range(0,720).Select(i=>Path.Combine(dir,"测试-"+i.ToString("D4")+".txt")).ToArray();
    string added=Path.Combine(dir,"0000.txt"),renamed=Path.Combine(dir,"新名称.txt");
    try{
     Theme.CanSave=false;Theme.Use(2);Theme.FileSize=100;
     Directory.CreateDirectory(dir);
     foreach(string p in files)File.WriteAllBytes(p,Array.Empty<byte>());
     b=new Browser(dir,(w,go,menu,tab)=>new Grid(),()=>new string[0]){Width=1060,Height=656};b.Show();
     await b.WatchScenarios(files,added,renamed,record);result=0;
    }catch(Exception x){record(x.ToString());}
    finally{
     b?.Close();
     try{
      foreach(var path in files.Concat(new[]{added,renamed}))File.Delete(path);
      if(Directory.Exists(dir))Directory.Delete(dir,false);
     }catch(Exception x){record(x.ToString());result=1;}
     app.Shutdown(result);
    }
   };
   return app.Run();
  }
 }
}