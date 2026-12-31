// No native shell pins. Uses the QA binary's embedded icon and mock window records.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
namespace Prism {
 static class DockCostTest {
  const BindingFlags flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
  static T Read<T>(object o,string f)=>(T)o.GetType().GetField(f,flags).GetValue(o);
  [STAThread]public static int Main(){
   try{
    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
    Theme.CanSave=false;Theme.Use(2);Theme.Quiet=true;Theme.DockStatus=true;
    var host=new Host(true);
    for(int i=0;i<11;i++)host.Pins.Add(new TaskPin{Key="app-"+i,Title="app "+i,Glyph="cells",AppId="qa-"+i,ProcessKey="systemsettings"});
    for(int i=0;i<110;i++)host.Tasks.Add(new TaskItem{Handle=new IntPtr(i+1),ModelId="qa-"+(i%11),App="test",Key="mock",Title="doc",Minimized=i%11==5});
    host.Active=host.Tasks[1].Handle;var dock=host.Dock;dock.Update(true);
    var items=Read<IList>(dock,"items");
    var hot=typeof(Shelf).GetField("hot",flags);
    var apply=(Action)Delegate.CreateDelegate(typeof(Action),dock,typeof(Shelf).GetMethod("SelectTarget",flags));
    void Pick(int i){hot.SetValue(dock,items[i%items.Count]);apply();}
    for(int i=0;i<50;i++)Pick(i);
    var sw=new Stopwatch();var samples=new double[11];var bytes=new long[11];
    for(int k=0;k<11;k++){
     long start=GC.GetAllocatedBytesForCurrentThread();
     sw.Restart();for(int i=0;i<160;i++)Pick(i);
     sw.Stop();bytes[k]=GC.GetAllocatedBytesForCurrentThread()-start;samples[k]=sw.Elapsed.TotalMilliseconds;
    }
    Array.Sort(bytes);Array.Sort(samples);
    Console.WriteLine("19 entries x 110 windows x 160 picks p50={0:F3}ms managed={1}B",samples[5],bytes[5]);
    void Check(bool allMin){
     for(int j=0;j<items.Count;j++){
      var it=items[j];var pin=Read<TaskPin>(it,"Pin");if(pin==null)continue;
      var mark=Read<FrameworkElement>(it,"Mark");var running=host.Tasks.Where(pin.Matches).ToArray();
      bool on=running.Length!=0&&hot.GetValue(dock)!=it&&(hot.GetValue(dock)!=null||!running.Any(x=>x.Handle==host.Active));
      // Include the one-unit keyline around the 4/12 unit centre.
      if((mark.Visibility==Visibility.Visible)!=on||mark.Height!=5||
         mark.Width!=(running.Length>0&&running.All(x=>x.Minimized)?13:5))
       throw new Exception("stale marker "+j+" allMin="+allMin);
     }
    }
    Pick(9);Check(false);hot.SetValue(dock,null);apply();Check(false);
    host.Tasks.RemoveAll(t=>t.ModelId=="qa-2");foreach(var t in host.Tasks)t.Minimized=true;
    host.Active=IntPtr.Zero;dock.Update(false);Check(true);
    Console.WriteLine("PASS active, hover, group minimized and removed marks");
    var root=AppDomain.CurrentDomain.BaseDirectory;
    var sample=new TaskPin{Target=Assembly.GetExecutingAssembly().Location};
    var icon=DockArt.Load(sample,null);
    if(!icon.Wait(4000)||icon.Result==null||!icon.Result.IsFrozen)throw new Exception("fixture icon");
    var work=new List<Task<BitmapSource>>();
    for(int r=0;r<360;r++){
     work.Add(DockArt.Load(new TaskPin{Target=Path.Combine(root,"not-an-app-"+r+".lnk")},null));
     if(r%4==0)DockArt.Load(sample,null);
    }
    if(!Task.WaitAll(work.ToArray(),4500)||work.Any(t=>t.Result!=null))throw new Exception("invalid art");
    int count=((IDictionary)typeof(DockArt).GetField("cache",flags).GetValue(null)).Count;
    bool hotSaved=ReferenceEquals(icon,DockArt.Load(sample,null));
    Console.WriteLine("cached after 360 obsolete paths="+count+" hot icon retained="+hotSaved);
    if(count>96||!hotSaved)throw new Exception("cache capacity or hot eviction");
    return 0;
   }catch(Exception ex){Console.WriteLine(ex);return 1;}
  }
 }
}