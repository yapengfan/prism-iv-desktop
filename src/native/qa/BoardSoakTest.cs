// Run via LiveSmoke.exe BoardSoakTest.exe --smoke only. No appbar, global
// input, user settings, native taskbar changes, forced GC or artificial load.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

namespace Prism {
 internal sealed partial class Shelf {
  internal void SoakHover(int i){hot=items[i%items.Count];SelectTarget();}
 }
 internal sealed partial class Host {
  internal Board SoakBoard=>board;
  internal bool SoakFrames=>draw.IsEnabled||rendering;
 }
 static class BoardSoakTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  [DllImport("kernel32.dll")]static extern IntPtr GetCurrentProcess();
  [DllImport("user32.dll")]static extern uint GetGuiResources(IntPtr process,uint flags);
  [DllImport("kernel32.dll")]static extern bool K32GetProcessMemoryInfo(IntPtr process,ref Counters data,uint size);
  [DllImport("kernel32.dll")]static extern bool GetProcessTimes(IntPtr process,out long start,out long end,out long kernel,out long user);
  [StructLayout(LayoutKind.Sequential)]struct Counters {
   public uint Size,Faults;
   public UIntPtr PeakWS,WS,PeakPaged,Paged,PeakNP,NP,Commit,PeakCommit,Private;
  }
  static readonly string log=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"board-soak.log");
  static readonly Stopwatch clock=new Stopwatch();
  static readonly object gate=new object();
  static readonly ManualResetEventSlim stop=new ManualResetEventSlim();
  // Keep the normal fixture well below LiveSmoke's 13.5 s timeout. The
  // longer diagnostic mode is given a 75 second limit by LiveSmoke.
  static readonly int cycles=Environment.GetEnvironmentVariable("PRISM_QA_BOARD_LONG")=="1"?40:8;
  static readonly WeakReference[] closed=new WeakReference[cycles];
  static long prevWall,prevCpu;
  static int samples;
  static uint peakGdi,peakUser;
  static double peakMiB;
  static void Sample(string phase=null){
   lock(gate){
    var p=GetCurrentProcess();var m=new Counters{Size=(uint)Marshal.SizeOf(typeof(Counters))};
    if(!K32GetProcessMemoryInfo(p,ref m,m.Size)||!GetProcessTimes(p,out _,out _,out long k,out long u))
     throw new Exception("Cannot read process counters");
    uint g=GetGuiResources(p,0),user=GetGuiResources(p,1);
    peakGdi=Math.Max(peakGdi,Math.Max(g,GetGuiResources(p,2)));
    peakUser=Math.Max(peakUser,Math.Max(user,GetGuiResources(p,4)));
    double mb=m.Private.ToUInt64()/1048576.0;
    peakMiB=Math.Max(peakMiB,Math.Max(mb,m.PeakCommit.ToUInt64()/1048576.0));
    samples++;
    bool over=peakGdi>=384||peakUser>=512||peakMiB>=768;
    if(phase==null&&!over)return;
    long now=clock.ElapsedMilliseconds,cpu=k+u;
    double ms=(cpu-prevCpu)/10000.0;
    File.AppendAllText(log,String.Format("{0,5}ms {1}: GDI={2} USER={3} private={4:F1}MiB WS={5:F1}MiB | peaks GDI={6} USER={7} commit={8:F1}MiB | interval CPU={9:F1}ms ({10:F1}% of one logical CPU) samples={11} gen2={12} closed-alive={13}\r\n",
     now,over?"FAIL cutoff":phase,g,user,mb,m.WS.ToUInt64()/1048576.0,peakGdi,peakUser,peakMiB,ms,100*ms/Math.Max(1,now-prevWall),samples,GC.CollectionCount(2),closed.Count(r=>r!=null&&r.IsAlive)));
    prevWall=now;prevCpu=cpu;
    if(over)Environment.Exit(31); // Only this self-contained QA process.
    if(phase!=null&&(g==0||user==0||mb<=0))throw new Exception("Incomplete counters");
   }
  }
  // Native counters on a separate, sleeping thread still catch a blocked UI.
  static void Monitor(){
   try{while(!stop.Wait(50))Sample();}
   catch(Exception ex){File.AppendAllText(log,"FAIL sampler "+ex);Environment.Exit(32);}
  }
  static string Surface(Window w){
   var target=((HwndSource)PresentationSource.FromVisual(w)).CompositionTarget;
   return String.Format("{0:F0}x{1:F0} {2}",w.ActualWidth*target.TransformToDevice.M11,w.ActualHeight*target.TransformToDevice.M22,target.RenderMode);
  }
  static async Task Exercise(Host h){
   var dock=h.Dock;
   h.Start();dock.SetEdgePinned(true);
   await Task.Delay(720);
   if(!dock.EdgeShown)throw new Exception("Dock not fully raised");
   Sample("ready Dock "+Surface(dock)+" animate="+Theme.Animate);
   // Open and destroy actual layered HWNDs. Rebuild tabs and the Dock visual
   // tree at two scales, reverse the slide and move the real selection spring.
   for(int i=0;i<cycles;i++){
    h.OpenBoard(2);var board=h.SoakBoard;
    dock.SlideTo(false);
    await Task.Delay(105);
    if(board==null||!board.IsVisible||board.Tab!=2)throw new Exception("Missing Board");
    if(i==0)Sample("first Board "+Surface(board));
    board.ShowTab(4);dock.SlideTo(true);dock.SoakHover(i);
    await Task.Delay(114);
    if(board.Tab!=4||!board.IsVisible)throw new Exception("Missing taskbar tab");
    // Change the real low-power state without manufacturing memory pressure.
    if(i%4==2)h.ApplyBudget(true);
    Theme.Scale=(i%2==0?95:90);h.Apply(false);dock.SoakHover(i+7);
    await Task.Delay(95);
    board.Close();closed[i]=new WeakReference(board);board=null;
    if(h.SoakBoard!=null)throw new Exception("Board was retained by Host");
    h.ApplyBudget(false);dock.SoakHover(i+12);
    await Task.Delay(160);
    if(!dock.IsVisible||!dock.EdgeShown)throw new Exception("Dock failed to recover");
    if(i%4==3)Sample("cycle "+(i+1));
   }
   dock.Dismiss();
   await Task.Delay(1530);
   if(h.SoakFrames||dock.Moving||!dock.EdgeShown)throw new Exception("Dock did not settle");
   Sample("settled");await Task.Delay(900);Sample("idle");
   if(h.SoakFrames||!dock.IsVisible||!dock.EdgeShown)throw new Exception("Idle Dock regression");
  }
  [STAThread]static int Main(string[] args){
   var name=new StringBuilder(320);
   if(!args.SequenceEqual(new[]{"--smoke"})||!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,640,out _)||
      !name.ToString().StartsWith("PrismQA",StringComparison.Ordinal)||!Guid.TryParseExact(name.ToString().Substring(7),"N",out _))return 20;
   File.WriteAllText(log,"Private desktop, Host(true). Cutoffs GDI 384 / USER 512 / private commit 768 MiB.\r\n");
   clock.Start();
   var sampler=new Thread(Monitor){IsBackground=true};sampler.Start();
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   int result=1;
   app.Startup+=async(s,e)=>{
    Theme.CanSave=false;Theme.Use(2);Theme.Avoid=3;Theme.Scale=90;Theme.Frost=4;
    Theme.ReplaceBar=Theme.Motion=Theme.Duo=Theme.DockStatus=true;
    var host=new Host(true);
    for(int i=0;i<10;i++)host.Pins.Add(new TaskPin{Key="qa"+i,Title="Test "+i,Glyph=new[]{"notes","chat","cells","music"}[i%4]});
    try{await Exercise(host);result=0;}
    catch(Exception ex){File.AppendAllText(log,"FAIL "+ex+Environment.NewLine);}
    finally{host.Quit();}
   };
   app.Run();stop.Set();sampler.Join();
   if(result==0)File.AppendAllText(log,$"PASS {cycles} Board lifetimes, {cycles*2} tab layouts, {cycles} scale changes, {cycles/4} quiet/resume cycles; rendering idle.\r\n");
   return result;
  }
 }
}
