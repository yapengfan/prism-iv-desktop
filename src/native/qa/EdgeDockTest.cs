using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using R=System.Drawing.Rectangle;
namespace Prism {
 internal static class EdgeDockTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  [DllImport("user32.dll")]static extern int GetWindowLongW(IntPtr hwnd,int index);
  const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
  static readonly string dir=AppDomain.CurrentDomain.BaseDirectory;
  static readonly string log=Path.Combine(dir,"edge-dock.log");
  static void Test(bool ok,string text){
   File.AppendAllText(log,(ok?"PASS ":"FAIL ")+text+"\r\n");
   if(!ok)throw new Exception(text);
  }
  static T Field<T>(object obj,string name)=>(T)obj.GetType().GetField(name,flags).GetValue(obj);
  static void Picture(Window w,string name){
   w.UpdateLayout();var source=(FrameworkElement)w.Content;
   var bmp=new RenderTargetBitmap((int)Math.Ceiling(source.ActualWidth*1.5),(int)Math.Ceiling(source.ActualHeight*1.5),144,144,PixelFormats.Pbgra32);
   bmp.Render(source);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
   using(var stream=File.Create(Path.Combine(dir,"EdgeDock-"+name+".png")))encoder.Save(stream);
   if(name=="Lip"){
    var bytes=new byte[bmp.PixelHeight*bmp.PixelWidth*4];bmp.CopyPixels(bytes,bmp.PixelWidth*4,0);
    int first=Enumerable.Range(0,bmp.PixelHeight).First(y=>bytes[(y*bmp.PixelWidth+bmp.PixelWidth/2)*4+3]>10);
    int visible=bmp.PixelHeight-first;
    Test(visible>=5&&visible<=8,"thin edge only at 150%, exposed height="+visible);
   }
  }
  static void Plan(){
   // All changes run on local variables. No real SPI calls in private tests.
   var pressure=new RenderBudget();
   const ulong available=8UL*1024*1024*1024;
   bool Busy(double cores)=>pressure.Evaluate(.25,cores,54,available,0);
   Test(!Busy(.2)&&!Busy(2)&&Busy(2),"busy mode requires two consecutive samples");
   Test(Busy(0)&&Busy(0)&&Busy(0)&&Busy(0)&&!Busy(0),"hysteresis before restoring graphics");
   Test(pressure.Evaluate(.2,.1,95,available,0)&&!pressure.Poll(10,IntPtr.Zero,false),"memory pressure and opt-out");
   Test(NetworkState.Resolve(6,false,false,null).Icon=="ethernet"&&
    NetworkState.Resolve(71,true,false,4).Icon=="wifi"&&NetworkState.Resolve(71,true,false,2).Icon=="wifi-mid"&&
    NetworkState.Resolve(71,true,false,1).Icon=="wifi-low"&&NetworkState.Resolve(0,false,false,null).Icon=="globe"&&
    NetworkState.Resolve(243,false,true,null).Icon=="mobile","adapter type, offline and wireless strength");
   Test(Shelf.FileHover(new DataObject(DataFormats.FileDrop,new[]{"X:\\demo.txt"}))&&
      !Shelf.FileHover(new DataObject(DataFormats.Text,"sample"))&&!Shelf.FileHover(null),"spring only on file drag");
   var screen=new R(0,0,2560,1600);
   var bar=new R(0,1528,2560,72);
   var dock=new R(218,1481,2124,119);var popup=new R(1960,840,576,744);
   var to=QuickPlacement.Destination(screen,dock,popup,1.5);
   Test(to.X==popup.X&&to.Size==popup.Size&&to.Bottom==dock.Top-14,"quick settings above dock, native size and X");
   var tall=new R(1984,0,576,1528);
   Test(QuickPlacement.Destination(screen,dock,new R(1984,0,576,1598),1.5,new R(0,987,576,611))==new R(1984,-131,576,1598),
     "25H2 tall host keeps its natural size");
   Test(QuickPlacement.Destination(screen,dock,tall,1.5,new R(0,917,576,611))==new R(1984,-61,576,1528),
     "25H2 visible region clears the Dock without clipping the first or last row");
   Test(QuickPlacement.Destination(screen,dock,tall,1.5).IsEmpty&&
     QuickPlacement.Destination(screen,dock,tall,1.5,new R(0,16,576,1512)).IsEmpty&&
     QuickPlacement.Destination(screen,dock,tall,1.5,new R(0,917,576,683)).IsEmpty,
     "wait for a valid transparent margin and never crop interactive content");
   Test(QuickPlacement.Destination(screen,dock,new R(1984,0,576,1467),1.5).IsEmpty,
     "no second move when native host already fits");
   Test(QuickPlacement.Destination(screen,dock,to,1.5).IsEmpty&&
     QuickPlacement.Destination(screen,dock,new R(3000,1200,576,400),1.5).IsEmpty&&
     QuickPlacement.Destination(screen,dock,screen,1.5).IsEmpty,"leave unrelated panels unchanged");
   var before=R.FromLTRB(18,22,2510,1528);var now=before;
   int writes=0;
   var session=new EdgeWorkArea(()=>now,()=>screen,r=>{writes++;now=r;return true;});
   for(int i=0;i<180;i++)if(!session.Expand(bar))throw new Exception("area lease");
   Test(writes==1&&now==R.FromLTRB(18,22,2510,1600),"one change to last pixel, side and top reservations preserved");
   Test(WindowOps.MaximizedFrame(true,0x15070000,true)&&WindowOps.MaximizedFrame(true,0x15CF0000,false)&&
      !WindowOps.MaximizedFrame(false,0x90000000,true)&&!WindowOps.MaximizedFrame(true,0x91000000,true)&&
      !WindowOps.MaximizedFrame(true,0x15070000,false),"frameless maximized workspace vs fullscreen");
   var interim=before;int count=0;
   var lease=new EdgeWorkArea(()=>interim,()=>screen,r=>{interim=r;count++;return true;});
   for(int i=0;i<3;i++){interim=before;Test(lease.Expand(bar)&&interim.Bottom==1600,"recover verified shell inset "+i);}
   interim=before;Test(!lease.Expand(bar)&&!lease.Expand(bar)&&count==3&&lease.Release(),"bound contested shell writes");
   int pending=0;interim=before;
   var delayed=new EdgeWorkArea(()=>interim,()=>screen,r=>{
      pending++;if(pending==1)return false;
      if(pending==2)return true;
      interim=r;return true;
   });
   Test(!delayed.Expand(bar)&&!delayed.Expand(bar)&&delayed.Expand(bar)&&interim.Bottom==1600&&
        delayed.Release()&&interim==before,"reacquire only known AppBar area when shell resets during write");
   Test(session.Release()&&writes==2&&now==before,"guard restores previous area");
   session.Expand(bar);var other=R.FromLTRB(0,0,2560,1440);now=other;
   Test(!session.Expand(bar)&&session.Release()&&now==other&&writes==3,"no conflict with another bottom appbar");
   Test(!session.Expand(bar)&&now==other,"leave third party area untouched");
   now=screen;Test(session.Expand(bar)&&session.Release()&&now==screen&&writes==3,"already expanded shell unchanged");
   now=before;session.Expand(bar);screen=new R(0,0,1920,1080);now=screen;
   Test(session.Release()&&now==screen&&writes==4,"do not apply stale pixels after resolution change");
   foreach(double dpi in new[]{1.0,1.25,1.5,1.75,2.0}){
    var r=new Rect(155/dpi,1481/dpi,2250/dpi,119/dpi);
    var sensor=new EdgeSensor();bool S(double x,double y,int ms,bool hold=false,bool pressed=false)=>
       sensor.Sample(new Point(x/dpi,y/dpi),r,ms,hold,pressed);
    Test(!S(35,1599,0)&&!S(920,1602,0)&&!S(920,1550,0)&&!S(920,1599,0,false,true)&&!S(920,1599,1)&&
       !S(920,1599,380)&&!S(920,1582,425), "a release after a drag cannot wake the Dock "+dpi);
    sensor.Reset();
    for(int j=0;j<10;j++)if(S(350+j*45,1599,10+j*33))throw new Exception("horizontal sweep");
    Test(!S(760,1592,375)&&!S(760,1592,590),"bottom controls stay accessible "+dpi);
    sensor.Reset();
    Test(!S(801,1300,5)&&!S(805,1599,40)&&!S(805,1599,82)&&S(805,1599,110),
       "deliberate push needs two stable samples "+dpi);
    sensor.Reset();
    Test(!S(920,1599,450)&&!S(921,1599,525)&&!S(919,1599,620)&&S(920,1599,630),
       "stationary dwell of 180 ms "+dpi);
    Test(S(920,1490,900)&&S(900,1150,1150)&&!S(900,1150,1350)&&S(900,1100,2000,true)&&
       S(900,1000,2200)&&!S(900,1000,2420),"inside, grace, popup hold and withdraw "+dpi);
    sensor.Reset();
    Test(!S(920,1599,0)&&!S(920,1599,150)&&S(920,1599,300),"dwell survives slow dispatcher samples "+dpi);
    sensor.Reset();
    Test(!S(920,1599,0)&&!S(920,1599,800)&&!S(920,1599,900)&&S(920,1599,980),
       "long interruption requires a fresh dwell "+dpi);
   }
  }
  [STAThread]static int Main(){
   var desk=new StringBuilder(280);
   if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,desk,560,out _)||!desk.ToString().StartsWith("PrismQA"))return 20;
   int result=0;var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   app.Startup+=async(s,e)=>{
    File.WriteAllText(log,"Private desktop and simulated work areas\r\n");Host host=null;
    try{
     Plan();Theme.CanSave=false;Theme.Use(2);Theme.Radius=10;Theme.Frost=4;Theme.Scale=90;
     Theme.Avoid=3;Theme.ReplaceBar=Theme.DockStatus=Theme.Motion=true;
     host=new Host(true);host.Start();
     await Task.Delay(900);var d=host.Dock;
     var proximity=Field<DispatcherTimer>(d,"proximity");proximity.Stop();
     d.SlideTo(false);await Task.Delay(390);
     var h=new WindowInteropHelper(d).Handle;
     bool Pass()=>(GetWindowLongW(h,-20)&0x20)!=0;
     Test(d.IsVisible&&d.EdgeIdle&&Pass(),"hidden Dock click-through");
     Picture(d,"Lip");
     var bounds=new Rect(d.Left,d.Top,d.Width,d.Height);
     var times=new System.Collections.Generic.List<double>();
     var time=Stopwatch.StartNew();var t=Field<TranslateTransform>(d,"rise");
     t.Changed+=(sender,args)=>times.Add(time.Elapsed.TotalMilliseconds);
     d.SlideTo(true);await Task.Delay(380);
     Test(d.EdgeShown&&!Pass()&&d.Opening==1,"open and interactive, steps="+times.Count);
     Picture(d,"Open");
     Theme.Quiet=true;d.Settle();d.SlideTo(false);
     Test(d.EdgeIdle&&Pass(),"no frames required for quiet hide");
     d.SlideTo(true);host.ScheduleFrames();
     Test(d.EdgeShown&&!Pass()&&!Field<DispatcherTimer>(host,"draw").IsEnabled&&!Field<bool>(host,"rendering"),
       "quiet Dock stays usable without a render timer or composition subscription");
     Theme.Quiet=false;
     d.SlideTo(false);await Task.Delay(95);d.SlideTo(true);await Task.Delay(345);
     Test(d.EdgeShown&&bounds.Equals(new Rect(d.Left,d.Top,d.Width,d.Height)),"reverse smoothly without moving host");
     d.SlideTo(false);await Task.Delay(450);Test(d.EdgeIdle&&Pass(),"retract and return clicks");
     using(var demo=new System.Windows.Forms.Form{Text="PrismQA",Width=525,Height=370,Left=70,Top=80,
         StartPosition=System.Windows.Forms.FormStartPosition.Manual}){
       demo.Show();await Task.Delay(100);var front=demo.Handle;
       Test(!WindowOps.MaximizedOnDock(IntPtr.Zero)&&!WindowOps.MaximizedOnDock(front),"desktop or ordinary window pins Dock");
       d.SetEdgePinned(true);await Task.Delay(1490);
       Test(d.EdgeShown&&!Pass()&&!proximity.IsEnabled&&!Field<DispatcherTimer>(host,"draw").IsEnabled&&
         !Field<bool>(host,"rendering"),"desktop stays open and interactive without idle polling or frames");
       Picture(d,"Desktop");
       demo.WindowState=System.Windows.Forms.FormWindowState.Maximized;await Task.Delay(140);
       Test(front==demo.Handle&&WindowOps.MaximizedOnDock(front),"maximize in place activates sensor");
       d.SetEdgePinned(false);await Task.Delay(450);
       Test(proximity.IsEnabled&&d.EdgeIdle&&Pass(),"maximize returns clicks on a tucked Dock");
       demo.WindowState=System.Windows.Forms.FormWindowState.Normal;await Task.Delay(110);
       Test(!WindowOps.MaximizedOnDock(front)&&front==demo.Handle,"restore same window pins Dock again");
       d.SetEdgePinned(true);await Task.Delay(350);
       Test(d.EdgeShown&&!Pass()&&!proximity.IsEnabled,"restore without touching bottom edge");
       d.SetEdgePinned(false);await Task.Delay(76);d.SetEdgePinned(true);await Task.Delay(370);
       Test(d.EdgeShown&&!Pass()&&!proximity.IsEnabled&&bounds.Equals(new Rect(d.Left,d.Top,d.Width,d.Height)),
         "rapid switching ends open without resizing Dock");
       d.SetEdgePinned(false);await Task.Delay(390);proximity.Stop();
     }
     d.SetEdgePinned(true);
     Theme.Motion=false;host.ScheduleFrames();
     Test(d.EdgeShown&&!Pass()&&d.Opening==1&&!proximity.IsEnabled,
       "disabling motion mid-reveal settles the pinned Dock before stopping frames");
     d.SlideTo(false);d.SetEdgePinned(true);
     Test(d.EdgeShown&&!Pass(),"same desktop pin repairs a stale hidden target");
     d.SetEdgePinned(false);proximity.Stop();d.SlideTo(false);
     Theme.Motion=true;d.SetEdgePinned(true);
     typeof(Host).GetMethod("StopFrames",flags).Invoke(host,null);
     typeof(Shelf).GetField("startSlide",flags).SetValue(d,-1000L);
     typeof(Host).GetMethod("Tick",flags).Invoke(host,null);
     Test(d.EdgeShown&&!Pass()&&d.Opening==1&&!proximity.IsEnabled,
       "host pulse finishes an overdue pinned reveal after frames stop");
     Theme.Motion=false;d.SetEdgePinned(false);proximity.Stop();d.SlideTo(false);
     d.SlideTo(true);Test(d.EdgeShown&&!Pass(),"respect reduced motion");
     d.SlideTo(false);Test(d.EdgeIdle&&Pass(),"instant close");
     Theme.Motion=true;host.Resume();
     Test(d.EdgeShown&&!Pass()&&proximity.IsEnabled,"manual resume immediately restores a clickable Dock and edge polling");
     await Task.Delay(540);var board=Field<Board>(host,"board");
     Test(d.EdgeShown&&!Pass(),"manual resume holds the Dock open beyond normal grace");
     Theme.Motion=false;
     Picture(board,"Settings");board.ShowTab(2);await Task.Delay(160);Picture(board,"Appearance");
     Theme.Avoid=2;host.Apply(false);await Task.Delay(150);
     Test(!Pass()&&!proximity.IsEnabled&&d.IsVisible&&d.Opening==0,"fixed mode stops edge sensor");
     Theme.Motion=true;await Task.Delay(680);
    }catch(Exception ex){File.AppendAllText(log,ex.ToString());result=2;}
    finally{if(host!=null)host.Quit();else app.Shutdown();}
   };
   app.Run();return result;
  }
 }
}
