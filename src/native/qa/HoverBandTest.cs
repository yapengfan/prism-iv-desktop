using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Box=System.Drawing.Rectangle;

namespace Prism {
 // Only run through LiveSmoke on a private desktop. Never read screen pixels.
 internal static class HoverBandTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr d,int index,StringBuilder n,uint size,out uint needed);
  [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(System.Drawing.Point p);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern ushort RegisterClassW(ref WindowClass c);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowExW(uint ex,string kind,string title,uint style,
    int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr data);
  [DllImport("user32.dll")]static extern bool DestroyWindow(IntPtr hwnd);
  [DllImport("user32.dll")]static extern IntPtr DefWindowProcW(IntPtr hwnd,uint msg,IntPtr w,IntPtr l);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetModuleHandleW(string name);
  delegate IntPtr Procedure(IntPtr hwnd,uint msg,IntPtr w,IntPtr l);
  static readonly Procedure proc=DefWindowProcW;
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
  struct WindowClass {
   public uint Style;public Procedure Proc;public int Extra,Bytes;
   public IntPtr Instance,Icon,Cursor,Brush;public string Menu,Kind;
  }
  // A separate process is essential. Prism's own no-activate tool windows
  // are already ignored and would give this regression a false positive.
  static int Fixture(string token){
   var module=GetModuleHandleW(null);
   IntPtr Make(string kind,int x,int width,uint flags){
    var c=new WindowClass{Proc=proc,Instance=module,Kind=kind};
    if(RegisterClassW(ref c)==0)return IntPtr.Zero;
    return CreateWindowExW(flags,kind,"",0x90000000u,x,319,width,79,IntPtr.Zero,IntPtr.Zero,module,IntPtr.Zero);
   }
   using(var ready=EventWaitHandle.OpenExisting(token+".ready"))
   using(var done=EventWaitHandle.OpenExisting(token+".done")){
    var shadow=Make("SysShadow",135,590,0x08000088);
    var ime=Make("MSCTFIME UI",151,558,0x08000088);
    if(shadow==IntPtr.Zero||ime==IntPtr.Zero)return 21;
    ready.Set();done.WaitOne(5500);
    DestroyWindow(ime);DestroyWindow(shadow);
   }
   return 0;
  }
  static async Task Candidate(Box area,IntPtr app){
   string token="PrismQAIME"+Guid.NewGuid().ToString("N");
   using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,token+".ready"))
   using(var done=new EventWaitHandle(false,EventResetMode.ManualReset,token+".done"))
   using(var child=Process.Start(new ProcessStartInfo{
    FileName=System.Reflection.Assembly.GetExecutingAssembly().Location,Arguments=token,
    UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden})){
    try{
     Check(ready.WaitOne(2500),"external candidate fixture");
     await Task.Delay(60);
     var tip=WindowFromPoint(new System.Drawing.Point(300,382));
     var halo=WindowFromPoint(new System.Drawing.Point(140,382));
     Check(tip!=IntPtr.Zero&&halo!=IntPtr.Zero&&tip!=halo&&!Platform.Own(tip)&&!Platform.Own(halo),"foreign IME and shadow cross row");
     foreach(double dpi in new[]{1,1.25,1.5,1.75,2}){
      var row=DockBlend.Scan(area,dpi);
      Log("owner spans: "+String.Join(" ",row.ConvertAll(s=>s.Left+".."+s.Right)));
      Check(row.Count==1&&row[0].Owner==app&&row[0].Left==40&&row[0].Right==840,"continuous under candidate + shadow "+dpi);
     }
     using(var other=Layer("Second owner",441,90,399,300)){
      await Task.Delay(60);
      var row=DockBlend.Scan(area,1.5);
      Check(row.Count==2&&row[0].Owner==app&&row[1].Owner==other.Handle&&row[0].Right==441&&row[1].Left==441,"two owners beneath candidate");
     }
     using(var dialog=Layer("Actual dialog",330,72,217,356)){
      await Task.Delay(60);
      var row=DockBlend.Scan(area,1.5);
      Check(row.Count==2&&row[0].Right==330&&row[1].Left==547,"candidate does not erase a real dialog");
     }
    }finally{done.Set();child.WaitForExit(1800);}
    Check(child.HasExited&&child.ExitCode==0,"fixture closed");
   }
  }
  static readonly string dir=AppDomain.CurrentDomain.BaseDirectory;
  static void Log(string text)=>File.AppendAllText(Path.Combine(dir,"hover-band.log"),text+Environment.NewLine);
  static HwndSource Layer(string name,int x,int y,int width,int height,bool tool=false){
   return new HwndSource(new HwndSourceParameters(name){
    WindowStyle=unchecked((int)0x90000000),ExtendedWindowStyle=tool?0x08000080:0,
    PositionX=x,PositionY=y,Width=width,Height=height
   });
  }
  static void Check(bool ok,string what){
   if(!ok)throw new Exception(what);
   Log("PASS "+what);
  }
  static void Snapshot(System.Collections.Generic.List<DockBlend.Region> spans){
   Theme.Use(3);
   var v=new DrawingVisual();
   using(var dc=v.RenderOpen()){
    dc.DrawRectangle(Brushes.Coral,null,new Rect(0,0,800,219));
    dc.DrawRectangle(Theme.B(Theme.Hex("282828")),null,new Rect(0,0,800,100));
    foreach(var span in spans)dc.DrawRectangle(DockBlend.BrushFor(Theme.Hex("282828")),null,new Rect(span.Left-40,100,span.Right-span.Left,119));
    void Draw(Glass g,Rect r){
     g.Measure(r.Size);g.Arrange(new Rect(r.Size));g.UpdateLayout();
     dc.DrawRectangle(new VisualBrush(g),null,r);
    }
    Draw(new Glass("panel",18),new Rect(240,25,320,75));
    Draw(new Glass("dock",52),new Rect(20,114,760,105));
   }
   var bitmap=new RenderTargetBitmap(800,219,96,96,PixelFormats.Pbgra32);
   bitmap.Render(v);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
   using(var f=File.Create(Path.Combine(dir,"HoverBand.png")))png.Save(f);
  }
  static async Task Exercise(){
   Check(DockBlend.InputSurface("Windows.UI.Core.CoreWindow",0x00200000,()=>"TextInputHost"),"modern input host without tool flag");
   Check(DockBlend.InputSurface("ApplicationFrameWindow",0x08200008,()=>"explorer"),"25H2 Microsoft Pinyin frame and its translucent margins");
   Check(!DockBlend.InputSurface("ApplicationFrameWindow",0x00200008,()=>"explorer")&&
         !DockBlend.InputSurface("ApplicationFrameWindow",0x08200008,()=>"ApplicationFrameHost")&&
         !DockBlend.InputSurface("CabinetWClass",0x08200008,()=>"explorer"),"regular windows not misidentified as Pinyin");
   Check(!DockBlend.InputSurface("Windows.UI.Core.CoreWindow",0x00200000,()=>"Photos"),"ordinary XAML window remains an owner");
   Check(!DockBlend.InputSurface("#32770",0x08000080,()=>"OtherApp"),"unknown tool dialog remains a blocker");
   Check(DockBlend.InputSurface("Popup",0x08000080,()=>"WeType")&&!DockBlend.InputSurface("Main",0,()=>"WeType"),"distinguish third-party input tools from normal windows");
   Check(!DockBlend.InputSurface("Chrome_WidgetWin_1",0,()=>{throw new Exception("unnecessary process access");}),"normal browser bypasses process lookup");
   var area=new Box(40,90,800,300);
   var dark=Theme.Hex("28292b");var frame=Theme.Hex("3e3e3e");
   var picture=Theme.Hex("dac3b2");
   int reads=0;
   var edge=DockBlend.SampleEdge(area,1.5,Colors.Black,(x,y)=>{reads++;return y>=384?frame:picture;});
   Check(edge==frame&&reads==9,"thin Edge frame takes priority over photograph");
   var grid=DockBlend.SampleEdge(area,1.5,Colors.Black,(x,y)=>
      y<350||x<90||x>790?dark:Color.FromRgb((byte)(x/4),(byte)(x/6),(byte)y));
   Check(grid==dark,"grid thumbnail colors excluded");
   Check(DockBlend.SampleEdge(area,1.5,dark,(x,y)=>null)==dark,"preserve previous color under obstruction");
   Check(DockBlend.SampleEdge(area,1.5,dark,(x,y)=>Colors.White)==Colors.White,"page change under same owner");
   using(var dock=Layer("Prism Dock",40,404,800,105,true))
   using(var app=Layer("Regular window",40,90,800,300)){
    await Task.Delay(120);
    var plain=DockBlend.Scan(area,1.5);
    Check(plain.Count==1&&plain[0].Owner==app.Handle&&plain[0].Left==40&&plain[0].Right==840,"base");
    Check(DockBlend.Scan(area,1.5,true).Count==1,"fallback if bottom reveals only desktop");
    using(var low=Layer("Adjacent real window",441,390,399,110)){
     await Task.Delay(85);
     var gap=DockBlend.Scan(area,1.5,true);
     Check(gap.Count==1&&gap[0].Owner==app.Handle&&gap[0].Right==441,"never blend across another app below a stale window");
    }
    using(var bubble=Layer("Prism 窗口操作",280,315,320,93,true)){
     await Task.Delay(90);
     Check(WindowFromPoint(new System.Drawing.Point(400,382))==bubble.Handle,"preview is above probe row");
     foreach(double dpi in new[]{1,1.25,1.5,1.75,2}){
      var row=DockBlend.Scan(area,dpi);
      Check(row.Count==1&&row[0].Owner==app.Handle&&row[0].Left==40&&row[0].Right==840,"continuous under preview "+dpi);
      if(dpi==1.5)Snapshot(row);
     }
    }
    using(var other=Layer("Second regular window",441,90,399,300))
    using(var bubble=Layer("Prism 窗口操作",275,311,320,91,true))
    using(var tip=Layer("Prism tool",398,315,85,102,true)){
     await Task.Delay(90);
     var row=DockBlend.Scan(area,1.5);
     Check(row.Count==2&&row[0].Owner==app.Handle&&row[1].Owner==other.Handle&&row[0].Right==441&&row[1].Left==441,"split maintained under stacked tools");
    }
    using(var blocker=Layer("Unaligned foreground",330,72,217,356))
    using(var bubble=Layer("Prism 窗口操作",275,311,320,91,true)){
     await Task.Delay(90);
     var row=DockBlend.Scan(area,1.5);
     Check(row.Count==2&&row[0].Right==330&&row[1].Left==547,"ordinary occluder masks only its own width");
    }
    await Candidate(area,app.Handle);
    await Task.Delay(2550);
   }
  }
  [STAThread]static int Main(string[] args){
   var n=new StringBuilder(320);
   if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,n,640,out _)||!n.ToString().StartsWith("PrismQA"))return 20;
   if(args.Length==1&&args[0].StartsWith("PrismQAIME"))return Fixture(args[0]);
   Theme.CanSave=false;
   File.WriteAllText(Path.Combine(dir,"hover-band.log"),"");
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   app.Startup+=async (s,e)=>{
    try{await Exercise();app.Shutdown(0);}
    catch(Exception ex){Log(ex.ToString());app.Shutdown(1);}
   };
   return app.Run();
  }
 }
}
