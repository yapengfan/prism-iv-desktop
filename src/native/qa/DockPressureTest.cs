// Run with LiveSmoke only. No simulated global input, appbar registration,
// shell guard launch, real window control or file operations.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Prism {
 internal sealed partial class Shelf {
  internal int CachedArt=>items.Count(i=>i.Art.CacheMode!=null);
  internal void ExerciseDeferred(Action<bool,string> check){
   var normalSize=Theme.DockIconSize;
   foreach(int pct in new[]{80,100,115,125}){
    Theme.DockIconSize=pct;Update(true);
    var mark=items.First().Mark;
    double gap=((FrameworkElement)mark.Parent).Height/2-mark.Margin.Bottom-mark.Height-thumb.Height/2;
    check(gap>=.5&&items.All(i=>i.Button.Width==68&&i.Button.Height==72),"indicator and lens clearance at "+pct+"%");
    check(items.All(i=>UsesAppArt(i.Pin,i.Task)||(i.Art.Effect==null&&i.Art.CacheMode==null)),
     "system marks stay vector at "+pct+"%");
   }
   Theme.DockIconSize=normalSize;Update(true);
   SetEdgePinned(false);proximity.Stop();SlideTo(false);Settle();
   var before=face;
   var item=new TaskItem{Handle=new IntPtr(14),Key="mock-launch",App="QA",Title="QA"};
   for(int n=0;n<400;n++){
    if(n==200)host.ApplyBudget(true);
    host.Tasks.Clear();if(n%3!=2)host.Tasks.Add(item);
    item.Minimized=n%3==1;
    Update(false);FlushDeferredLayout();
    if(face!=before||!EdgeIdle)throw new Exception("tucked surface rebuilt");
   }
   check(deferredLayout,"400 hidden changes coalesced, including 200 quiet changes");
   SetEdgePinned(true);
   check(!deferredLayout&&face!=before&&EdgeShown&&items.Count(i=>i.Key==item.Key&&i.Open)==1,
     "first reveal sees the final running app in quiet mode");
   before=face;
   FlushDeferredLayout();check(ReferenceEquals(face,before),"no duplicate rebuild after reveal");
   SetEdgePinned(false);proximity.Stop();SlideTo(false);Settle();
   host.Tasks.Clear();Update(false);
   var oldCell=new Point(Left+58*sz,Top+24*sz);
   TrackSpring(oldCell);
   check(EdgeShown&&springVisible&&springItem==HoverTarget(oldCell)&&!deferredLayout&&items.All(i=>i.Key!=item.Key),
     "revelation by drag uses the new bounds and never targets a vanished cell");
   TrackSpring(new Point(Left+items[0].X*sz,Top+24*sz));
   check(springItem==items[0]&&springItem.Key=="@files"&&springTimer.IsEnabled,
     "file drag can arm the first real target after the new Dock has recentered");
   ResetSpring();SetEdgePinned(true);host.ApplyBudget(false);
  }
 }
 internal sealed partial class Host {
  [DllImport("gdi32.dll")]static extern IntPtr CreateSolidBrush(uint color);
  [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr brush);
  static void ExerciseMemory(Action<bool,string> check){
   GuiSample At(ulong mib)=>new GuiSample(99,50,mib);
   var low=At(128);
   check(At(511).Cool&&!At(512).Cool&&!At(639).Warm&&At(640).Warm&&
      !At(1023).High&&At(1024).High&&!At(1535).Critical&&At(1536).Critical,
      "private MiB thresholds for restore, reduction, sustained pressure and emergency");
   var policy=new GraphicsPressure();
   check(policy.Observe(new GuiSample(120,2048,128),0)==GraphicsMode.Parked&&
      policy.Observe(low,6000)==GraphicsMode.Parked&&!policy.Resume(default,6000)&&
      !policy.Resume(low,11999)&&policy.Resume(low,12000),"USER emergency latches until a safe manual retry");
   check(policy.Observe(new GuiSample(1536,50,128),12010)==GraphicsMode.Parked&&
      !policy.Resume(low,12011)&&policy.Resume(low,18010),"sudden GDI jump parks and prevents immediate re-entry");
   check(policy.Observe(new GuiSample(1345,50,5328),18100)==GraphicsMode.Parked&&
      policy.Resume(low,24100)&&policy.Observe(At(3150),24110)==GraphicsMode.Parked,
      "both recorded private memory spikes park immediately even with only 99 GDI");
   check(!policy.Resume(At(512),30110)&&!policy.Resume(low,36109)&&policy.Resume(low,36110),
      "manual recovery needs a fresh healthy sample after the last rejected reading");
   policy=new GraphicsPressure();
   check(policy.Observe(At(640),0)==GraphicsMode.Reduced,"memory alone reduces motion and caches");
   for(int t=150;t<=6000;t+=150)policy.Observe(low,t);
   check(policy.Mode==GraphicsMode.Reduced&&policy.Observe(low,6150)==GraphicsMode.Normal,
      "faster host pulse does not shorten the six-second cooling period");
   policy.Observe(At(650),6300);
   for(int t=6450;t<=18300;t+=150)policy.Observe(low,t);
   check(policy.Mode==GraphicsMode.Reduced&&policy.Observe(low,18450)==GraphicsMode.Normal,
      "rapid rebound doubles the cooling period");
   policy.Observe(At(650),18600);
   for(int t=18750;t<=42600;t+=150)policy.Observe(low,t);
   check(policy.Mode==GraphicsMode.Reduced&&policy.Observe(low,42750)==GraphicsMode.Normal,
      "repeated rebounds extend cooling to 24 seconds");
   policy=new GraphicsPressure();
   check(policy.Observe(At(0),0)==GraphicsMode.Reduced&&policy.Observe(low,150)==GraphicsMode.Reduced&&
      policy.Observe(low,8000)==GraphicsMode.Reduced&&!At(0).Cool&&!new GuiSample(0,50,128).Cool,
      "missing probes and long sampling gaps cannot re-enable rendering");
   check(policy.Observe(At(1024),8150)==GraphicsMode.Reduced&&policy.Observe(At(1024),8300)==GraphicsMode.Reduced&&
      policy.Observe(At(1024),8450)==GraphicsMode.Parked,"three high private readings park the Dock");
   int high=0;
   check(!GraphicsPressure.Unsafe(At(1024),ref high)&&!GraphicsPressure.Unsafe(low,ref high)&&
      !GraphicsPressure.Unsafe(At(1024),ref high)&&!GraphicsPressure.Unsafe(At(1024),ref high)&&
      GraphicsPressure.Unsafe(At(1024),ref high),"guard pressure streak resets on an ordinary reading");
  }
  internal async Task ExercisePressure(Action<bool,string> check,Action<Shelf,string> picture){
   pulse.Stop();Dock.ExerciseDeferred(check);
   ExerciseMemory(check);
   OpenFolder(Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","bin")));
   var files=browser;
   await Task.Delay(420);
   Dock.SetEdgePinned(true);Dock.Settle();
   var initial=GuiSample.Current();
   using(var self=System.Diagnostics.Process.GetCurrentProcess()){
    var external=GuiSample.Read(self.Handle);
    check(initial.Cool&&external.Cool&&Math.Abs((long)external.PrivateMiB-(self.PrivateMemorySize64>>20))<32&&
       Dock.CachedArt>0&&files.IsVisible,"real WPF counters "+initial.Gdi+"/"+initial.User+", private MiB="+initial.PrivateMiB);
   }
   var low=new GuiSample(100,50,128);
   long now=watch.ElapsedMilliseconds;
   void Feed(GuiSample sample,int step=150)=>ObserveGraphics(sample,now+=step);
   // Simulate time only inside this child. Keep the live clock and the
   // production manual recovery path unchanged and avoid a real 12 s wait.
   void ElapseCooldown()=>typeof(GraphicsPressure).GetField("parkedAt",BindingFlags.NonPublic|BindingFlags.Instance)
      .SetValue(graphics,watch.ElapsedMilliseconds-GraphicsPressure.Cooldown);
   // Bounded, short-lived solid brushes in this child only. Never stress a
   // real application or approach the OS handle limit. Higher values are synthetic.
   var brushes=new List<IntPtr>(400);
   bool wasAdaptive=Theme.Adaptive;
   Theme.Adaptive=false;
   try{
    for(int i=0;i<400;i++){
     var brush=CreateSolidBrush((uint)i);
     if(brush==IntPtr.Zero)throw new Exception("test brush");
     brushes.Add(brush);
    }
    var warm=GuiSample.Current();
    Feed(warm);
    ApplyBudget(false);AnimateGlass();
    check(warm.Gdi>=initial.Gdi+395&&graphics.Mode==GraphicsMode.Reduced&&Theme.Quiet&&
      Dock.CachedArt==0&&!rendering&&!draw.IsEnabled&&Dock.IsVisible,
      "real GDI pressure "+warm.Gdi+" drops icon caches and rendering, even with adaptive disabled");
    Dock.Update(true);Dock.Settle();
    check(Dock.CachedArt==0&&Dock.EdgeShown,"a rebuild cannot recreate caches during pressure");
    picture(Dock,"Reduced");
    for(int i=0;i<5;i++)Feed(low,1200);
    Feed(default);Feed(low);
    check(Theme.Quiet&&Dock.CachedArt==0,"failed probe breaks recovery streak");
    for(int i=0;i<5;i++)Feed(low,1200);
    check(!Theme.Quiet&&Dock.CachedArt>0,"six healthy seconds restore animation and caches");
    check(((System.Windows.Interop.HwndSource)System.Windows.PresentationSource.FromVisual(Dock)).CompositionTarget.RenderMode==
      System.Windows.Interop.RenderMode.SoftwareOnly,"after a spike use a session-local software surface on this Dock only");
    var high=new GuiSample(850,50,128);
    Feed(new GuiSample(99,50,640));
    check(Theme.Quiet&&Dock.CachedArt==0&&Dock.IsVisible,"private memory pressure alone stops animation without hiding controls");
    Feed(high);Feed(high);Feed(warm);
    Feed(high);Feed(high);
    check(!paused&&Dock.IsVisible&&Theme.Quiet,"short spike keeps controls usable");
    Feed(high);
    check(paused&&!Dock.IsVisible&&!rendering&&!draw.IsEnabled&&!pulse.IsEnabled&&files==browser&&files.IsVisible,
      "sustained pressure parks the Dock and preserves the same file window");
    Pause();
    check(paused&&!Dock.IsVisible,"still elevated counters prevent re-entry");
   }finally{
    foreach(var brush in brushes)DeleteObject(brush);
    Theme.Adaptive=wasAdaptive;
   }
   ElapseCooldown();Pause();
   check(!paused&&Dock.IsVisible&&pulse.IsEnabled&&!Theme.Quiet&&files==browser&&files.IsVisible,
    "manual resume after real pressure release");
   // Exercise the helper exit path without starting a helper or setting a
   // real appbar. This instance has no slot, native handles, or shell lease.
   session=new TaskbarSession(this);
   try{
    const BindingFlags f=BindingFlags.Instance|BindingFlags.NonPublic;
    typeof(TaskbarSession).GetField("requested",f).SetValue(session,true);
    typeof(TaskbarSession).GetMethod("Lost",f).Invoke(session,new object[]{GraphicsPressure.GuardExit});
    check(paused&&session.CanPark&&!Dock.IsVisible&&files==browser&&files.IsVisible&&
       !(bool)typeof(TaskbarSession).GetField("requested",f).GetValue(session),
       "guard pressure exit does not reacquire the taskbar");
   }finally{session.Dispose();session=null;}
   ElapseCooldown();Pause();Dock.SetEdgePinned(true);Dock.Settle();
   await Task.Delay(580);
   check(Dock.IsVisible&&Dock.CachedArt>0&&Theme.Motion&&Theme.ReplaceBar&&Theme.Avoid==3&&Theme.Adaptive==wasAdaptive,
    "same preferences and visible Dock after recovery");
   picture(Dock,"Recovered");
  }
 }
 internal static class DockPressureTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder text,uint len,out uint needed);
  static readonly string root=AppDomain.CurrentDomain.BaseDirectory;
  static void Picture(Shelf dock,string name){
   dock.UpdateLayout();
   var target=new RenderTargetBitmap((int)Math.Ceiling(dock.ActualWidth*1.5),(int)Math.Ceiling(dock.ActualHeight*1.5),144,144,PixelFormats.Pbgra32);
   target.Render(dock);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(target));
   using(var file=File.Create(Path.Combine(root,"Pressure-"+name+".png")))png.Save(file);
  }
  [STAThread]public static int Main(string[] args){
   var desk=new StringBuilder(320);
   if(!args.SequenceEqual(new[]{"--smoke"})||!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,desk,640,out _)||
    !desk.ToString().StartsWith("PrismQA")||!Guid.TryParseExact(desk.ToString().Substring(7),"N",out _))return 20;
   var log=Path.Combine(root,"dock-pressure.log");
   File.WriteAllText(log,"Private desktop. Own GUI counters and synthetic safety thresholds.\r\n");
   void Check(bool ok,string label){
    File.AppendAllText(log,(ok?"PASS ":"FAIL ")+label+Environment.NewLine);
    if(!ok)throw new Exception(label);
   }
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};int code=1;
   app.Startup+=async(s,e)=>{
    Theme.CanSave=false;Theme.Use(2);Theme.Avoid=3;Theme.Scale=90;Theme.Frost=4;
    Theme.ReplaceBar=Theme.Motion=Theme.DockStatus=Theme.Duo=true;
    var h=new Host(true);
    for(int i=0;i<8;i++)h.Pins.Add(new TaskPin{Key="qa"+i,Title="Test "+i,Glyph=new[]{"notes","chat","cells","music"}[i%4]});
    try{
     h.Start();await Task.Delay(680);await h.ExercisePressure(Check,Picture);
     await Task.Delay(1800);code=0;
    }catch(Exception ex){File.AppendAllText(log,ex.ToString());}
    finally{h.Quit();}
   };
   app.Run();return code;
  }
 }
}
