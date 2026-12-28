using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Linq;
using System.Windows.Automation;
using System.Reflection;

namespace Prism {
 static class ProductTest {
 static string dir=AppDomain.CurrentDomain.BaseDirectory;
 static byte[] Encode(BitmapSource src){
    var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(src));
    using(var ms=new MemoryStream()){enc.Save(ms);return ms.ToArray();}
 }
 static RenderTargetBitmap Capture(Visual visual,double w,double h,double d=1){
    var bmp=new RenderTargetBitmap((int)Math.Ceiling(w*d),(int)Math.Ceiling(h*d),96*d,96*d,PixelFormats.Pbgra32);
    bmp.Render(visual);return bmp;
 }
 static BitmapSource Paint(Window win,double d){
    var el=(FrameworkElement)win.Content;
    el.Measure(new Size(win.Width,win.Height));
    el.Arrange(new Rect(0,0,win.Width,win.Height));el.UpdateLayout();
    return Capture(el,win.Width,win.Height,d);
 }
 static void Icon(){
    int[] sizes={16,20,24,32,40,48,64,96,128,256};
    var frames=new List<byte[]>();
    foreach(var size in sizes){
      var v=new DrawingVisual();
      using(var c=v.RenderOpen()){
        var bg=new LinearGradientBrush(Theme.Hex("243b40"),Theme.Hex("13151c"),75);
        bg.GradientStops.Add(new GradientStop(Theme.Hex("0d1319"),.54));
        var pen=new Pen(new LinearGradientBrush(Theme.Sea,Theme.Sun,36),1.1);
        c.DrawRoundedRectangle(bg,pen,new Rect(1.6,1.6,28.8,28.8),7,7);
        c.PushTransform(new ScaleTransform(.793,.793,16,15));
        int j=0;
        foreach(var path in Art.Paths["prism"]){
          Brush brush=j++==0?Brushes.White:(Brush)new LinearGradientBrush(Theme.Sea,Theme.Sun,18);
          var ink=new Pen(brush,size<=20?2.35:1.94){LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
          c.DrawGeometry(null,ink,Geometry.Parse(path));
        }
        c.Pop();
      }
      frames.Add(Encode(Capture(v,32,32,size/32.0)));
    }
    using(var b=new BinaryWriter(File.Create(Path.Combine(dir,"prism-rendered.ico")))){
      b.Write((short)0);b.Write((short)1);b.Write((short)sizes.Length);int offset=6+16*sizes.Length;
      for(int i=0;i<sizes.Length;i++){
        b.Write((byte)sizes[i]);b.Write((byte)sizes[i]);b.Write((short)0);
        b.Write((short)1);b.Write((short)32);b.Write(frames[i].Length);b.Write(offset);offset+=frames[i].Length;
      }
      foreach(var f in frames)b.Write(f);
    }
 }
 static void Composite(Host h,Window b,string tag,double scale=1.0){
    var visual=new DrawingVisual();
    double w=Math.Max(1320,Math.Ceiling(h.Dock.Width+24)),ht=825;
    using(var dc=visual.RenderOpen()){
      dc.DrawRectangle(Theme.B(Theme.Hex(Theme.Dark?"0c1014":"dce1e6")),null,new Rect(0,0,w,ht));
      void Draw(Window win,double x,double y){dc.DrawImage(Paint(win,scale),new Rect(x,y,win.Width,win.Height));}
      Draw(b,(w-b.Width)/2,Math.Round((ht-40-b.Height)/2));
      Draw(h.Dock,Math.Round((w-h.Dock.Width)/2),ht-12-h.Dock.Height);
    }
    File.WriteAllBytes(Path.Combine(dir,tag+".png"),Encode(Capture(visual,w,ht,scale)));
 }
 static IEnumerable<DependencyObject> Walk(DependencyObject element){
   yield return element;
   for(int i=0;i<VisualTreeHelper.GetChildrenCount(element);i++)
     foreach(var z in Walk(VisualTreeHelper.GetChild(element,i)))yield return z;
 }
 static void Assert(bool b,string s){if(!b)throw new Exception(s);}
 [STAThread] static int Main(){
  try{
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
   Assert(Theme.BlendDock && Theme.DockStatus,"1.5 defaults: Dock blend and status");
   Theme.CanSave=false;Theme.Use(0);Icon();
   foreach(string key in Art.Paths.Keys){Theme.Duo=true;UI.Icon(key,26,Theme.Text);}Theme.Duo=false;
   var host=new Host(true);
   void add(string key,string name,string title,bool min=false){
     host.Tasks.Add(new TaskItem{Key=key,Title=title,Handle=new IntPtr(host.Tasks.Count+1),App=name,Minimized=min});
   }
   add("@files","Prism 文件管理","文件管理");
   add("msedge","Edge","项目计划 · Microsoft Edge");
   add("notepad","记事本","周会纪要.txt — 记事本",true);
   add("outlook","Outlook","收件箱 — Outlook");
   add("windowsterminal","终端","Windows PowerShell");
   host.Active=host.Tasks[0].Handle;
   host.Apply(false);
   var board=new Board(host);
   void tab(int t,string name,double scale=1){board.ShowTab(t);Composite(host,board,name,scale);}
   tab(0,"Board-tasks");
   var search=Walk((FrameworkElement)board.Content).OfType<TextBox>().First();
   search.Text="周会";
   var rows=(StackPanel)typeof(Board).GetField("rows",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(board);
   Assert(rows.Children.Count==1,"Filtering");
   search.Text=""; Assert(rows.Children.Count==5,"Reset");
   tab(1,"Board-system",1.5);
   Assert(Walk((FrameworkElement)board.Content).OfType<Button>().Count()>=26,"System buttons");
   tab(2,"Board-appearance",1.5);tab(3,"Board-link",1.5);tab(4,"Board-dock",1);
   Theme.Use(4);Theme.Duo=true;Theme.Scale=125;Theme.Radius=0;
   host.Apply(false);tab(1,"Board-silver");Theme.ReplaceBar=false;tab(4,"Board-windows");Theme.ReplaceBar=true;tab(2,"Board-pearls");
   Theme.Use(1);Theme.Scale=75;Theme.Radius=40;host.Apply(false);tab(0,"Board-cobalt");
   Theme.SettingsPath=Path.Combine(dir,"test-settings.ini");Theme.CanSave=true;
   try{
     Theme.OuterEdges=2;Theme.Save();Theme.Use(7);Theme.Scale=100;Theme.OuterEdges=0;Theme.Load();
     Assert(Theme.OuterEdges==2,"frame preference");
     Theme.Avoid=3;Theme.ReplaceBar=true;Theme.WinE=true;Theme.Save();Theme.Avoid=0;Theme.WinE=false;Theme.Load();
     Assert(Theme.WinE,"explicit Win+E opt-in");Theme.WinE=false;
     Assert(Theme.Edge,"edge preference");Theme.Avoid=2;
     Assert(Theme.Index==1&&Theme.Scale==75&&Theme.Radius==40,"Load");
     Theme.Use(3);Theme.FileSize=150;Theme.SaveFileSize();Theme.Load();
     Assert(Theme.Index==1&&Theme.FileSize==150,"file peer only writes scale");
     Theme.FileSize=100;Theme.Use(2);Theme.Save();Theme.Load();
     Assert(Theme.Index==2&&Theme.FileSize==150,"Dock preserves file scale");
     Theme.Use(1);Theme.FileSize=100;Theme.SaveFileSize();
     foreach(bool blend in new[]{false,true})
     foreach(bool status in new[]{false,true}){
       Theme.BlendDock=blend;Theme.DockStatus=status;
       Theme.Save();
       Theme.BlendDock=!blend;Theme.DockStatus=!status;
       Theme.Load();
       Assert(Theme.BlendDock==blend&&Theme.DockStatus==status,"Dock preference round trip blend="+blend+" status="+status);
     }
     File.WriteAllLines(Theme.SettingsPath,new[]{"radius=-12","palette=9999999","size=0","frost=25","avoid=invalid","malformed"});
     Theme.Load();Assert(Theme.Index==14&&Theme.Scale==75&&Theme.Radius==0&&Theme.Frost==4,"bounds");
   }finally{File.Delete(Theme.SettingsPath);}
   Console.WriteLine("Glyphs, window filter, settings save/load, invalid settings, rendering and scaling passed.");
   return 0;
  }catch(Exception e){Console.WriteLine(e);return 1;}
 }
 }
}
