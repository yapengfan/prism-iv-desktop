using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Box=System.Drawing.Rectangle;

namespace Prism {
 static class InteractionTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  static string log=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"interaction.log");
  static void Check(bool ok,string name){
     File.AppendAllText(log,name+(ok?" PASS":" FAIL")+"\r\n");
     if(!ok)throw new Exception(name);
  }
  static T Field<T>(object obj,string name)=>(T)obj.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).GetValue(obj);
  static IEnumerable<DependencyObject> Walk(DependencyObject el){
    yield return el;
    for(int i=0;i<VisualTreeHelper.GetChildrenCount(el);i++)
       foreach(var e in Walk(VisualTreeHelper.GetChild(el,i)))yield return e;
  }
  static void Click(Window w,string label) {
    w.UpdateLayout();
    var btn=Walk(w).OfType<Button>().First(b=>AutomationProperties.GetName(b)==label);
    Check(btn.IsEnabled&&btn.ActualHeight>0,label);
    btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  }
  [StructLayout(LayoutKind.Sequential)]struct Edges { public int l,t,r,b; }
  [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Edges r);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")]static extern IntPtr GetActiveWindow();
  static Box Bounds(IntPtr h)=>GetWindowRect(h,out var r)?Box.FromLTRB(r.l,r.t,r.r,r.b):Box.Empty;
  static async Task CheckSurfaces(){
    var screen=new Box(0,0,2560,1600);
    var tray=TrayPlacement.Compute(screen,1882,1481,312,192,1.5);
    Check(tray==new Box(1726,1275,312,192),"tray gap 14 px at 150 percent");
    bool ok=true;
    foreach(var b in new[]{screen,new Box(-1920,-240,1920,1080)})
    foreach(double d in new[]{1,1.25,1.5,1.75,2})
    foreach(int x in new[]{b.Left,b.Left+b.Width/2,b.Right})
    foreach(int height in new[]{80,192,276}){
       var r=TrayPlacement.Compute(b,x,b.Bottom-100,312,height,d);
       ok&=b.Contains(r)&&r.Bottom==b.Bottom-100-(int)Math.Ceiling(9*d)
        &&(x==b.Left||x==b.Right||r.X+156==x);
    }
    Check(ok&&TrayPlacement.Compute(screen,100,500,312,900,1.25).IsEmpty,"tray edges, scales and secondary origins");
    var work=new Box(0,0,2560,1467);
    Check(DockBlend.MeetsEdge(work,work,4)&&!DockBlend.MeetsEdge(screen,work,4)&&
      DockBlend.MeetsEdge(new Box(0,0,1280,1467),work,4)&&DockBlend.MeetsEdge(new Box(620,579,800,888),work,4)&&
      !DockBlend.MeetsEdge(new Box(620,579,800,700),work,4),"maximized, tiled and bottom-aligned windows only");
    foreach(double d in new[]{1,1.25,1.5,1.75,2}){
      IntPtr a=new IntPtr(1),b=new IntPtr(2);
      var split=DockBlend.Split(work,d,x=>x<1255?a:b);
      Check(split.Count==2&&split[0].Left==0&&split[0].Right==1255&&split[1].Left==1255&&split[1].Right==2560,"two applications "+d);
      var overlap=DockBlend.Split(work,d,x=>x>=402&&x<2010?b:a);
      Check(overlap.Count==3&&overlap[0].Right==402&&overlap[2].Left==2010,"occlusion "+d);
      var partial=DockBlend.Split(work,d,x=>x>=418&&x<1802?a:IntPtr.Zero);
      Check(partial.Count==1&&partial[0].Left==418&&partial[0].Right==1802,"wallpaper on both sides "+d);
      var gap=DockBlend.Split(work,d,x=>x<1255?a:x>=1261?b:IntPtr.Zero);
      Check(gap.Count==2&&gap[0].Right==1255&&gap[1].Left==1261,"split gap "+d);
    }
    var tone=Theme.Hex("282828");
    Check(DockBlend.Median(new List<Color>{Colors.White,tone,tone,Colors.Black,tone},Colors.Gray)==tone
       &&DockBlend.Median(new List<Color>(),Colors.Gray)==Colors.Gray
       &&((LinearGradientBrush)DockBlend.BrushFor(tone)).GradientStops[0].Color==tone,"continuous bottom color and fallback");
    var cfg=new HwndSourceParameters("QA only"){WindowStyle=unchecked((int)0x80000000),ExtendedWindowStyle=0x08000000|0x80|0x20,UsesPerPixelOpacity=true,Width=1,Height=1};
    using(var src=new HwndSource(cfg)){
      var layer=new DockBlend(src);
      var band=new Box(0,520,870,96);
      var owner=GetActiveWindow();
      var halves=new List<DockBlend.Region>{new DockBlend.Region{Left=0,Right=435,Tone=tone},new DockBlend.Region{Left=435,Right=870,Tone=Colors.White}};
      layer.Present(band,1.5,halves);await Task.Delay(60);
      Check(layer.Visible&&Bounds(src.Handle)==band&&IsWindowVisible(src.Handle)&&owner==GetActiveWindow(),"passive strip bounds");
      layer.Clear();Check(!IsWindowVisible(src.Handle),"passive strip dismissed");
      layer.Present(new Box(400,400,312,192),1.5,halves);
      Check(TrayPlacement.Move(src.Handle,tray),"move private simulated tray");
      await Task.Delay(60);
      Check(Bounds(src.Handle)==tray&&owner==GetActiveWindow(),"tray moved without resizing or taking focus");
      layer.Clear();
    }
    // Use two independent HWNDs on this private desktop. Only resolve their
    // identities and layout, never call the screen-color sampler here.
    var frame=new HwndSourceParameters("Mock office window"){WindowStyle=unchecked((int)0x90000000),PositionX=40,PositionY=90,Width=400,Height=300};
    using(var left=new HwndSource(frame)){
      frame.PositionX+=400;
      using(var right=new HwndSource(frame)){
       await Task.Delay(70);
       var regions=DockBlend.Scan(new Box(40,90,800,300),1);
       Check(regions.Count==2&&regions[0].Owner==left.Handle&&regions[1].Owner==right.Handle&&regions[0].Right==440&&regions[1].Left==440,"private frameless HWND pair joins at pixel 440");
      }
    }
  }
  static async Task SignalAction(Browser files,string action){
    files.ShowSignalMenu(true);await Task.Delay(120);
    var menu=Field<System.Windows.Controls.Primitives.Popup>(files,"signalMenu");
    var button=Walk(menu.Child).OfType<Button>().Single(b=>AutomationProperties.GetName(b)==action);
    Check(menu.IsOpen&&button.IsVisible&&button.IsEnabled,"green menu "+action);
    if(files.WindowState==WindowState.Normal){
      var root=(FrameworkElement)files.Content;
      var owner=(Button)menu.PlacementTarget;
      var at=owner.TranslatePoint(new Point(menu.HorizontalOffset,owner.ActualHeight),root);
      var dv=new DrawingVisual();
      using(var dc=dv.RenderOpen()){
       dc.DrawRectangle(Theme.B(Theme.Hex(Theme.Dark?"242831":"DFE5ED")),null,new Rect(0,0,460,236));
       dc.DrawRectangle(new VisualBrush(root),null,new Rect(root.RenderSize));
       dc.DrawRectangle(new VisualBrush(menu.Child),null,new Rect(at,menu.Child.RenderSize));
      }
      var bitmap=new RenderTargetBitmap(690,354,144,144,PixelFormats.Pbgra32);bitmap.Render(dv);
      var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
      using(var stream=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"GreenMenu.png")))png.Save(stream);
    }
    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(!menu.IsOpen,"green menu dismissed");
  }
  static async Task FullscreenFromMenu(Window files,string action){
    Check(!Walk(Field<Grid>(files,"toolbar")).OfType<Button>().Any(b=>AutomationProperties.GetName(b).Contains("全屏")),"no duplicate fullscreen button on toolbar");
    Click(files,"更多操作");await Task.Delay(130);
    var button=PresentationSource.CurrentSources.Cast<PresentationSource>()
        .Where(p=>p.RootVisual!=null&&p.RootVisual!=files)
        .SelectMany(p=>Walk(p.RootVisual)).OfType<Button>()
        .Single(b=>AutomationProperties.GetName(b).StartsWith(action,StringComparison.Ordinal));
    Check(button.IsVisible&&button.IsEnabled&&button.ActualWidth>0,action+" from menu");
    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  }
  static Window Fly(Shelf shelf,string key,bool extended){
    object target=Field<IEnumerable>(shelf,"items").Cast<object>().First(i=>Field<string>(i,"Key")==key);
    typeof(Shelf).GetMethod("Fly",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(shelf,new object[]{target,extended});
    return Field<Window>(shelf,"bubble");
  }
  [STAThread]static int Main(){
    var name=new StringBuilder(320);
    if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,640,out _)||!name.ToString().StartsWith("PrismQA"))return 20;
    File.WriteAllText(log,"Private desktop interactive controls\r\n");
    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};int code=0;
    Theme.CanSave=false;Theme.DockStatus=true;
    RecycleStore.Fixture=()=>new List<RecycleStore.Entry>{
     new RecycleStore.Entry{Id="1",Name="会议提纲.docx",Original=@"D:\工作空间\会议",Deleted="12 月 26 日  10:12",Size="42 KB"},
     new RecycleStore.Entry{Id="2",Name="初稿",Original=@"D:\工作空间\设计",Deleted="12 月 24 日  15:03",Size="—",Folder=true},
     new RecycleStore.Entry{Id="3",Name="预算表.xlsx",Original=@"D:\工作空间",Deleted="12 月 22 日  13:49",Size="156 KB"}};
    Host host=null;
    app.DispatcherUnhandledException+=(s,e)=>{code=6;e.Handled=true;File.AppendAllText(log,e.Exception.ToString());app.Shutdown();};
    app.Startup+=async (s,e)=>{
     try {
       host=new Host(true);host.Start();
       await Task.Delay(650);
       Check(host.Dock.IsVisible&&host.Dock.Width<=SystemParameters.WorkArea.Width,"only bottom Dock");
       foreach(var label in new[]{"切换明暗","可用网络","Windows 快捷设置","通知中心","通知与日历","材质与外观"})
         Check(Walk(host.Dock).OfType<Button>().Count(b=>AutomationProperties.GetName(b)==label)==1,"single Dock entry "+label);
       bool dark=Theme.Dark;
       Click(host.Dock,"切换明暗");Check(Theme.Dark!=dark,"toggle light on Dock");Click(host.Dock,"切换明暗");
       Click(host.Dock,"Windows 快捷设置");Click(host.Dock,"通知与日历");
       await CheckSurfaces();
       host.Files();await Task.Delay(370);
       var files=Field<Browser>(host,"browser");Check(files!=null&&files.IsVisible,"browser opened");
       double original=files.ActualWidth;
       await SignalAction(files,"最大化或还原");await Task.Delay(220);
       Check(files.WindowState==WindowState.Maximized,"top left maximize");
       await SignalAction(files,"最大化或还原");await Task.Delay(220);
       Check(files.WindowState==WindowState.Normal,"top left restore");
       Click(files,"全屏切换");await Task.Delay(140);Check(files.Immersive,"green enters full screen");
       Click(files,"全屏切换");await Task.Delay(140);Check(!files.Immersive,"green restores");
       await FullscreenFromMenu(files,"进入全屏");await Task.Delay(250);
       Check(files.Immersive&&Math.Abs(files.ActualHeight-SystemParameters.PrimaryScreenHeight)<2.1&&Math.Abs(files.ActualWidth-SystemParameters.PrimaryScreenWidth)<2.1,"fullscreen bounds");
       await FullscreenFromMenu(files,"退出全屏");await Task.Delay(220);
       Check(!files.Immersive&&Math.Abs(files.ActualWidth-original)<2.1,"fullscreen restore");
       Click(files,"放大图标");Check(Theme.FileSize==125,"file icon size");
       Click(files,"缩小图标");Check(Theme.FileSize==100,"restore file icon size");
       var task=host.Tasks.First(t=>t.Key=="@files");
       var fly=Fly(host.Dock,"@files",true);Check(fly.IsVisible&&fly.ActualHeight>50,"expanded menu");
       Click(fly,"最大化或还原");await Task.Delay(290);
       Check(files.WindowState==WindowState.Maximized,"maximized");
       Click(files,"最小化");await Task.Delay(220);
       Check(files.WindowState==WindowState.Minimized,"minimized");
       host.Do(task,"switch");await Task.Delay(280);
       Check(files.WindowState==WindowState.Maximized,"restored to max");
       host.Do(task,"left");await Task.Delay(150);
       Check(files.WindowState==WindowState.Normal&&Math.Abs(files.ActualWidth-SystemParameters.WorkArea.Width/2)<2.1,"tile left");
       host.Do(task,"right");await Task.Delay(140);
       Check(Math.Abs(files.Left-SystemParameters.WorkArea.Width/2)<2.1,"tile right");
       fly=Fly(host.Dock,"@files",false);
       Check(fly.IsVisible&&fly.ActualHeight>=50&&fly.ActualWidth>=140,"hover window");
       Click(fly,"关闭 此电脑");await Task.Delay(200);
       Check(!files.IsVisible&&!fly.IsVisible&&host.Tasks.All(t=>t.Key!="@files"),"hover close");
       Click(host.Dock,"回收站");await Task.Delay(320);
       files=Field<Browser>(host,"browser");Check(files.CurrentFolder==RecycleStore.Location&&files.Title=="回收站 · Prism","Dock opens Prism Recycle Bin");
       var restore=Walk(files).OfType<Button>().Single(b=>AutomationProperties.GetName(b)=="还原所选项目");
       Check(!restore.IsEnabled,"no restore on empty selection");
       Click(files,"会议提纲.docx");Check(restore.IsEnabled,"select one bin item");
       files.UpdateLayout();await Task.Delay(50);
       var panel=(FrameworkElement)files.Content;
       var png=new PngBitmapEncoder();
       var shot=new RenderTargetBitmap((int)Math.Ceiling(panel.ActualWidth),(int)Math.Ceiling(panel.ActualHeight),96,96,PixelFormats.Pbgra32);
       shot.Render(panel);png.Frames.Add(BitmapFrame.Create(shot));
       using(var output=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"RecycleBin.png")))png.Save(output);
       files.NavigateTo(null);await Task.Delay(120);
       Click(files,"回收站");await Task.Delay(160);
       Check(files.CurrentFolder==RecycleStore.Location,"sidebar opens Prism Recycle Bin");
       RecycleStore.Fixture=()=>new List<RecycleStore.Entry>();
       Click(files,"刷新  F5");await Task.Delay(110);
       Check(Walk(files).OfType<TextBlock>().Any(t=>t.Text=="回收站为空"),"empty recycle bin");
       RecycleStore.Fixture=()=>throw new IOException();
       Click(files,"刷新  F5");await Task.Delay(120);
       Check(Walk(files).OfType<TextBlock>().Any(t=>t.Text.StartsWith("无法读取回收站")),"recycle bin read error");
       files.Close();await Task.Delay(100);
       Click(host.Dock,"窗口总览");await Task.Delay(150);
       var m=Field<Mission>(host,"mission");
       Check(m!=null&&m.IsVisible&&!host.Dock.IsVisible,"overview and bars");
       Click(m,"窗口列表");await Task.Delay(160);
       Check(!m.IsVisible&&host.Dock.IsVisible,"exit overview");
       Click(host.Dock,"显示桌面或恢复窗口");Click(host.Dock,"系统托盘");
       Check(host.Dock.IsVisible,"utility actions keep Dock");
       var b=Field<Board>(host,"board");
       Check(b.IsVisible&&b.Tab==0,"board");
       Click(b,"系统入口");await Task.Delay(70);
       Check(b.Tab==1&&Walk(b).OfType<Button>().Count()>=26,"system");
       Click(b,"任务栏模式");await Task.Delay(100);
       Click(b,"显示壁纸");Check(!Theme.BlendDock,"wallpaper mode");
       Click(b,"延续底色");Check(Theme.BlendDock,"blend mode");
       Click(b,"贴边隐藏");Check(Theme.Edge,"edge mode");
       Click(b,"延续底色");Check(!Theme.Edge&&Theme.BlendDock&&Theme.Avoid==2,"return to fixed mode");
       Click(b,"原生任务栏");Check(!Theme.ReplaceBar,"native mode choice");
       Click(b,"Prism Dock");Check(Theme.ReplaceBar&&host.Dock.IsVisible,"restore Dock choice immediately");
       double shelfWidth=host.Dock.Width;
       Click(b,"放大 Dock 图标 5%");Check(Theme.DockIconSize==105&&host.Dock.Width==shelfWidth,"dock icon size only");
       Click(b,"重置 Dock 图标为 100%");Check(Theme.DockIconSize==100,"dock icon size reset");
       Click(b,"材质与外观");await Task.Delay(110);
       Click(b,"Dock 状态区，已开启");await Task.Delay(100);
       Check(!Theme.DockStatus&&host.Dock.Width<shelfWidth,"hide integrated status");
       Click(b,"Dock 状态区，已关闭");await Task.Delay(100);
       Check(Theme.DockStatus&&host.Dock.Width==shelfWidth,"show integrated status");
       Click(b,"其他窗口外沿，圆角和细边");await Task.Delay(80);Check(Theme.OuterEdges==2,"theme border");
       Click(b,"其他窗口外沿，保持原样");await Task.Delay(80);Check(Theme.OuterEdges==0,"disable border");
       Click(b,"其他窗口外沿，跟随圆角");await Task.Delay(80);Check(Theme.OuterEdges==1,"corners only");
       Click(b,"深空钴蓝");await Task.Delay(120);
       Check(Theme.Index==1,"palette updated");
       Click(b,"流光动效，已开启");await Task.Delay(85);
       Check(!Theme.Motion,"motion off");
       Click(b,"关闭控制中心");await Task.Delay(140);
       Check(!b.IsVisible&&host.Dock.IsVisible,"close board only");
       host.Pause();Check(!host.Dock.IsVisible,"pause");
       host.Resume();await Task.Delay(180);
       Check(host.Dock.IsVisible&&Field<Board>(host,"board").IsVisible,"resume and relaunch");
       await Task.Delay(700);
     }catch(Exception err){File.AppendAllText(log,err.ToString());code=5;}
     finally{if(host!=null)host.Quit();else app.Shutdown();}
    };
    app.Run();return code;
  }
 }
}
