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
  internal async Task ExercisePressure(Action<bool,string> check,Action<Shelf,string> picture){
   pulse.Stop();Dock.ExerciseDeferred(check);
   OpenFolder(Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","bin")));
   var files=browser;
   await Task.Delay(420);
   Dock.SetEdgePinned(true);Dock.Settle();
   var initial=GuiSample.Current();
   check(initial.Cool&&Dock.CachedArt>0&&files.IsVisible,"healthy real WPF counters "+initial.Gdi+"/"+initial.User);
   var low=new GuiSample(100,50);
   var policy=new GraphicsPressure();
   check(policy.Observe(new GuiSample(120,2048))==GraphicsMode.Parked&&
      policy.Observe(low)==GraphicsMode.Parked&&!policy.Resume(default)&&policy.Resume(low),"USER emergency latches until safe manual recovery");
   check(policy.Observe(new GuiSample(1536,50))==GraphicsMode.Parked&&policy.Resume(low),"sudden GDI jump parks immediately");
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
    ObserveGraphics(warm);
    ApplyBudget(false);AnimateGlass();
    check(warm.Gdi>=initial.Gdi+395&&graphics.Mode==GraphicsMode.Reduced&&Theme.Quiet&&
      Dock.CachedArt==0&&!rendering&&!draw.IsEnabled&&Dock.IsVisible,
      "real GDI pressure "+warm.Gdi+" drops icon caches and rendering, even with adaptive disabled");
    Dock.Update(true);Dock.Settle();
    check(Dock.CachedArt==0&&Dock.EdgeShown,"a rebuild cannot recreate caches during pressure");
    picture(Dock,"Reduced");
    for(int i=0;i<4;i++)ObserveGraphics(low);
    ObserveGraphics(default);ObserveGraphics(low);
    check(Theme.Quiet&&Dock.CachedArt==0,"failed probe breaks recovery streak");
    for(int i=0;i<4;i++)ObserveGraphics(low);
    check(!Theme.Quiet&&Dock.CachedArt>0,"five healthy samples restore animation and caches");
    var high=new GuiSample(850,50);
    ObserveGraphics(high);ObserveGraphics(high);ObserveGraphics(warm);
    ObserveGraphics(high);ObserveGraphics(high);
    check(!paused&&Dock.IsVisible&&Theme.Quiet,"short spike keeps controls usable");
    ObserveGraphics(high);
    check(paused&&!Dock.IsVisible&&!rendering&&!draw.IsEnabled&&!pulse.IsEnabled&&files==browser&&files.IsVisible,
      "sustained pressure parks the Dock and preserves the same file window");
    Pause();
    check(paused&&!Dock.IsVisible,"still elevated counters prevent re-entry");
   }finally{
    foreach(var brush in brushes)DeleteObject(brush);
    Theme.Adaptive=wasAdaptive;
   }
   Pause();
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
   Pause();Dock.SetEdgePinned(true);Dock.Settle();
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
