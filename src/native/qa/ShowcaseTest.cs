using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading;

namespace Prism {
 // Render only offscreen product views. No screen captures, shell access,
 // application icons or user-file contents belong in the public gallery.
 internal static class ShowcaseTest {
  const int W=1536,H=808;
  static readonly string root=AppDomain.CurrentDomain.BaseDirectory;
  static IEnumerable<DependencyObject> Tree(DependencyObject parent){
   yield return parent;
   for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
    foreach(var item in Tree(VisualTreeHelper.GetChild(parent,i)))yield return item;
  }
  static BitmapSource Capture(FrameworkElement element,double w,double h,double scale=1){
   element.Measure(new Size(w,h));element.Arrange(new Rect(0,0,w,h));element.UpdateLayout();
   var output=new RenderTargetBitmap((int)Math.Ceiling(w*scale),(int)Math.Ceiling(h*scale),96*scale,96*scale,PixelFormats.Pbgra32);
   output.Render(element);output.Freeze();return output;
  }
  static void Save(Visual frame,int w,int h,string name){
   var output=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);output.Render(frame);
   var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(output));
   using(var stream=File.Create(Path.Combine(root,name+".png")))encoder.Save(stream);
   Console.WriteLine("PASS "+name+" "+w+" x "+h);
  }
  static void Shadow(DrawingContext dc,Rect bounds,double radius,double depth=.50){
   for(int i=28;i>=1;i--){
    var r=bounds;double v=i/28d;r.Inflate(39*v,39*v);r.Offset(0,26*v+6);
    dc.DrawRoundedRectangle(Theme.B(Theme.Hex("050719"),depth*(1-v)/14),null,r,radius+v*42,radius+v*42);
   }
  }
  static void Label(DrawingContext dc,string content,int size,double x,double y,Brush brush,FontWeight weight,string face=null){
   var t=UI.T(content,size,brush);
   if(face!=null)t.FontFamily=new FontFamily(face);
   t.FontWeight=weight;t.Measure(new Size(W,H));
   var w=Math.Ceiling(t.DesiredSize.Width)+3;var h=Math.Ceiling(t.DesiredSize.Height)+2;
   var label=Capture(t,w,h,1.5);
   dc.DrawImage(label,new Rect(x,y,w,h));
  }
  static void Brand(DrawingContext dc,bool night){
   var metal=new LinearGradientBrush(Theme.Hex(night?"fcfdff":"161b31"),Theme.Hex(night?"a9bbe7":"455787"),70);
   var mark=UI.Icon("prism",68,metal);
   dc.DrawImage(Capture(mark,68,68,2),new Rect(90,97,68,68));
   Label(dc,"2.3.0  /  BETA 2",20,183,118,Theme.Text,FontWeights.SemiBold,"Consolas");
   Label(dc,"Prism IV",100,88,198,Theme.Text,FontWeights.SemiBold);
   Label(dc,"Desktop",102,88,294,metal,FontWeights.Light);
   Label(dc,"玻璃 Dock、窗口总览与文件管理",26,96,470,Theme.Text,FontWeights.Medium);
   Label(dc,"W I N D O W S    1 1     /     X 6 4",17,98,548,Theme.Text,FontWeights.Medium);
  }
  static void Hero(Host host,Board board,bool night){
   new DesktopPreset(dark:night).Apply();
   host.Apply(false);host.Dock.SetTime(new DateTime(2026,12,27,10,24,0));
   board.ShowTab(2);
   var control=Capture((FrameworkElement)board.Content,846,548,1.5);
   var content=(FrameworkElement)host.Dock.Content;
   content.Measure(new Size(host.Dock.Width,host.Dock.Height));
   content.Arrange(new Rect(0,0,host.Dock.Width,host.Dock.Height));content.UpdateLayout();
   var surface=Tree(content).OfType<Viewbox>().First();
   var deck=Capture(surface,host.Dock.Width,surface.Height,2);
   if(surface.Height<40||host.Dock.Width<550)throw new Exception("Dock surface is too small");
   if(night)Compact(control,deck,surface.Height/host.Dock.Width);
   var image=new DrawingVisual();
   using(var dc=image.RenderOpen()){
    var rect=new Rect(0,0,W,H);
    dc.DrawRectangle(FirstRun.Studio(Theme.Ink,W,H),null,rect);
    var veil=new LinearGradientBrush{StartPoint=new Point(0,.35),EndPoint=new Point(.84,1)};
    var baseColor=Theme.Base;
    veil.GradientStops.Add(new GradientStop(baseColor,0));
    baseColor.A=night?(byte)168:(byte)141;veil.GradientStops.Add(new GradientStop(baseColor,.3));
    baseColor.A=0;veil.GradientStops.Add(new GradientStop(baseColor,.63));
    dc.DrawRectangle(veil,null,rect);
    Brand(dc,night);
    var pane=new Rect(604,69,846,548);
    Shadow(dc,pane,10,night?.50:.135);dc.DrawImage(control,pane);
    double w=1140,h=w*surface.Height/host.Dock.Width;
    var bar=new Rect((W-w)*.5,709-h*.5,w,h);
    Shadow(dc,bar,h*.5,night?.54:.16);dc.DrawImage(deck,bar);
   }
   Save(image,W,H,night?"Showcase-night":"Showcase-day");
  }
  static void Compact(BitmapSource control,BitmapSource deck,double ratio){
   const int width=984,height=1020;
   var frame=new DrawingVisual();
   using(var dc=frame.RenderOpen()){
    var rect=new Rect(0,0,width,height);
    dc.DrawRectangle(FirstRun.Studio(Theme.Ink,width,height),null,rect);
    dc.DrawRectangle(new LinearGradientBrush(Theme.Base,Color.FromArgb(0,3,4,7),90),null,rect);
    dc.DrawImage(Capture(UI.Icon("prism",72,Theme.Text),72,72,2),new Rect(72,69,72,72));
    Label(dc,"Prism IV Desktop",82,170,47,Theme.Text,FontWeights.SemiBold);
    Label(dc,"Windows 11    /    2.3.0  Beta 2",26,78,184,Theme.Muted,FontWeights.Medium);
    var pane=new Rect(69,272,846,548);
    Shadow(dc,pane,10,.47);dc.DrawImage(control,pane);
    var dock=new Rect(44,903,896,896*ratio);
    Shadow(dc,dock,dock.Height/2,.51);dc.DrawImage(deck,dock);
   }
   Save(frame,width,height,"Showcase-compact");
  }
  static BitmapSource Mini(Theme.Paint ink){
   var row=new Canvas{Width=370,Height=74};
   var glass=new Glass("dock",37,ink){Width=370,Height=74};
   row.Children.Add(glass);
   var thumb=new Glass("thumb",15,ink){Width=51,Height=51};
   Canvas.SetLeft(thumb,104-25.5);Canvas.SetTop(thumb,11.5);row.Children.Add(thumb);
   int x=50;
   foreach(string icon in new[]{"files","search","grid","overview","music","sliders"}){
    var art=UI.Icon(icon,26,ink.Text,ink);
    Canvas.SetLeft(art,x-13);Canvas.SetTop(art,24);row.Children.Add(art);x+=54;
   }
   return Capture(row,370,74,1.5);
  }
  static void Collection(){
   const int width=1452,height=1030;
   var frame=new DrawingVisual();
   using(var dc=frame.RenderOpen()){
    dc.DrawRectangle(new LinearGradientBrush(Theme.Hex("111522"),Theme.Hex("06080c"),48),null,new Rect(0,0,width,height));
    var foreground=Theme.B(Theme.Hex("f5f7ff"));var secondary=Theme.B(Theme.Hex("a4adbf"));
    for(int i=0;i<Art.Palettes.Length;i++){
     var p=Art.Palettes[i];
     var paint=new Theme.Paint(i,p[2]=="night",4,true);
     int x=73+468*(i%3),y=78+186*(i/3);
     Label(dc,p[0],26,x+4,y,foreground,FontWeights.SemiBold);
     Label(dc,p[1],19,x+147,y+6,secondary,FontWeights.Normal);
     var plate=new Rect(x,y+53,370,74);
     dc.DrawImage(Mini(paint),plate);
    }
   }
   Save(frame,width,height,"Showcase-palettes");
  }
  [STAThread]static int Main(){
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
   Theme.CanSave=false;
   var host=new Host(true);var board=new Board(host);
   foreach(string key in new[]{"@files","notepad","outlook","cmd","photos","spotify","msedge"})
    host.Tasks.Add(new TaskItem{Key=key,Handle=new IntPtr(host.Tasks.Count+1),Title="示例",App="示例"});
   host.Active=host.Tasks[0].Handle;
   Hero(host,board,true);Hero(host,board,false);Collection();
   app.Shutdown();return 0;
  }
 }
}
