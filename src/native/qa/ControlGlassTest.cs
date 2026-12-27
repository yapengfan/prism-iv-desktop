using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
namespace Prism {
 // Geometry, endpoint and state checks on the production vector paths.
 // All tests are offscreen. No changes to Windows, display DPI or local preferences.
 static class ControlGlassTest {
  static void Assert(bool ok,string what){if(!ok)throw new InvalidOperationException(what);}
  static byte[] Pixels(RenderTargetBitmap surface){
   int stride=surface.PixelWidth*4;
   byte[] data=new byte[stride*surface.PixelHeight];surface.CopyPixels(data,stride,0);
   return data;
  }
  static int Delta(byte[] before,byte[] after,int width,int height,int x,int y,int box){
   int diff=0;
   for(int i=Math.Max(0,y-box);i<Math.Min(y+box,height);i++)for(int j=Math.Max(0,x-box);j<Math.Min(x+box,width);j++){
    int idx=(width*i+j)*4;
    for(int k=0;k<4;k++)diff+=Math.Abs(after[idx+k]-before[idx+k]);
   }
   return diff;
  }
  static RenderTargetBitmap Render(double scale,double value,bool focus){
   var visual=new DrawingVisual();
   using(var dc=visual.RenderOpen()){
    dc.DrawRectangle(Theme.B(Theme.Base),null,new Rect(0,0,394,40));
    Glass.ControlRail(dc,new Size(290,40),value,true,focus,focus,focus);
   }
   var surface=new RenderTargetBitmap((int)Math.Ceiling(394*scale),(int)Math.Ceiling(40*scale),
     96*scale,96*scale,PixelFormats.Pbgra32);
   surface.Render(visual);
   var panel=new Canvas{Width=394,Height=40};
   foreach(bool on in new[]{false,true}){
    var g=Glass.Switch(on,false);panel.Children.Add(g);Canvas.SetLeft(g,on?350:302);Canvas.SetTop(g,9.5);
    Assert(!g.IsHitTestVisible,"switch surface must defer to button");
   }
   panel.Measure(new Size(394,40));panel.Arrange(new Rect(0,0,394,40));panel.UpdateLayout();
   surface.Render(panel);
   return surface;
  }
  [STAThread]public static void Main(){
   Theme.CanSave=false;Theme.Motion=true;int count=0;
   for(int i=0;i<Art.Palettes.Length;i++){
    Theme.Use(i);
    foreach(bool dark in new[]{false,true}){
     Theme.Dark=dark;
     foreach(double dpi in new[]{1.0,1.25,1.5,1.75,2.0}){
      var off=Render(dpi,0,false);var on=Render(dpi,1,false);var focus=Render(dpi,.5,true);
      var a=Pixels(off);var b=Pixels(on);var c=Pixels(focus);
      int DiffAt(double x,byte[] next)=>Delta(a,next,off.PixelWidth,off.PixelHeight,(int)(x*dpi),(int)(20*dpi),(int)(8*dpi));
      Assert(DiffAt(11,b)>2300&&DiffAt(279,b)>2300,"thumb position "+i+"/"+dark+"/"+dpi);
      Assert(DiffAt(145,c)>2200,"pressed thumb");
      int changes=0;
      for(int y=0;y<(int)(21*dpi);y++)for(int x=0;x<(int)(39*dpi);x++){
       int at=(((int)(9.5*dpi)+y)*off.PixelWidth+(int)(302*dpi)+x)*4;
       for(int k=0;k<3;k++)changes+=Math.Abs(a[at+k]-a[at+(int)(48*dpi)*4+k]);
      }
      Assert(changes>5200,"toggle states");
      Assert(DiffAt(323,b)==0&&DiffAt(373,c)==0,"rail escaped its area");
      count++;
     }
     foreach(bool quiet in new[]{false,true})foreach(bool motion in new[]{false,true}){
      Theme.Quiet=quiet;Theme.Motion=motion;
      foreach(bool on in new[]{false,true}){
       var toggle=(Grid)Glass.Switch(on,true);
       var bead=(Ellipse)toggle.Children[1];var transform=(TranslateTransform)bead.RenderTransform;
       Assert(transform.HasAnimatedProperties==Theme.Animate,"motion preference or pressure");
       if(!Theme.Animate)Assert(Math.Abs(transform.X-(on?9:-9))<.01,"stationary state");
      }
     }
     Theme.Quiet=false;Theme.Motion=true;
    }
   }
   Console.WriteLine("PASS "+count+" rail/button renders at 100 to 200 percent, both endpoints, pressed, focus, toggle separation, motion and pressure");
  }
 }
}
