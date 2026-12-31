// Offscreen. Never load the user's preferences, desktop or shell.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Prism {
 internal static class OpticsTest {
  static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
  static double Linear(byte c){
   double x=c/255d;
   return x<=.04045?x/12.92:Math.Pow((x+.055)/1.055,2.4);
  }
  static double Contrast(Color a,Color b){
   double Y(Color c)=>.2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B)+.05;
   return Math.Max(Y(a),Y(b))/Math.Min(Y(a),Y(b));
  }
  static int[] Render(FrameworkElement el,int w,int h){
   el.Measure(new Size(w,h));el.Arrange(new Rect(0,0,w,h));el.UpdateLayout();
   var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(el);
   var px=new int[w*h];bmp.CopyPixels(px,w*4,0);return px;
  }
  static void CheckSymbols(){
   foreach(double size in new[]{12d,14,18,20,26,34,54}){
    var icon=(Image)UI.Icon("overview",size,Theme.Text);
    var other=(Image)UI.Icon("overview",size,Theme.Text);
    Check(icon!=other && icon.Source.IsFrozen && icon.Source==other.Source,"sharing frozen glyph");
    Check(!icon.IsHitTestVisible&&icon.Width==size&&icon.Height==size,"registration box");
    Check(UI.Stroke(size)>=1 && UI.Stroke(size)<=1.9,"ink weight");
   }
   foreach(bool folder in new[]{true,false}){
    double last=0;
    foreach(int units in new[]{18,24,30,36,38,50,63,75,90,135}){
     var file=FileArt.Symbol("example.txt",folder,units);
     var geometry=((DrawingGroup)file.Drawing).Children.OfType<GeometryDrawing>().First(g=>g.Pen!=null);
     double line=geometry.Pen.Thickness*units/64;
     Check(file.IsFrozen && line>=last && line>=1.16 && line<=1.83,"file optical weight "+units);
     last=line;
    }
   }
   foreach(string name in new[]{"picture","video"}){
    Check(Art.Paths.ContainsKey(name)&&Render(UI.Icon(name,18,Theme.Text),18,18).Any(p=>p!=0),"media symbol "+name);
   }
   var live=new SolidColorBrush(Colors.White);
   UI.Icon("grid",24,live);
   Check(!live.IsFrozen,"caller can still update custom brush");
   var btn=UI.Symbol("files","Files",null);
   var second=UI.Symbol("search","Search",null);
   Check(btn.Template==second.Template && btn.Height==36 && btn.Width==36,"template reuse and hit target");
   Check(btn.Template!=UI.ButtonTemplate(11,typeof(RadioButton)),"different template roles");
   var before=((Image)UI.Icon("grid",26,Theme.Text)).Source;
   Theme.Duo=!Theme.Duo;
   Check(before!=((Image)UI.Icon("grid",26,Theme.Text)).Source,"no stale icon after two-tone switch");
  }
  [STAThread]public static int Main(){
   try{
    new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
    Theme.CanSave=false;Theme.Motion=false;
    foreach(double scale in new[]{1,1.25,1.5,1.75,2,2.5})
     Check(Math.Abs(scale*Glass.Hairline(scale)-1)<.0001,"window edge at "+scale);
    int n=0;double text=100,secondary=100,mark=100;
    for(int i=0;i<Art.Palettes.Length;i++)foreach(bool night in new[]{true,false}){
     Theme.Use(i);Theme.Dark=night;Theme.Duo=true;
     CheckSymbols();
     var ink=Theme.Ink;
     foreach(var stop in ((LinearGradientBrush)ink.Select).GradientStops){
      text=Math.Min(text,Contrast(((SolidColorBrush)ink.Text).Color,stop.Color));
      secondary=Math.Min(secondary,Contrast(((SolidColorBrush)ink.Muted).Color,stop.Color));
      mark=Math.Min(mark,Contrast(ink.Accent,stop.Color));
     }
     var rim=Render(new Glass("paper",0),128,86);
     var flat=Render(new Glass("paper",0){FlushEdges=true},128,86);
     Check(!rim.SequenceEqual(flat),"window outline");
     Check(flat.All(px=>(px>>24)==-1),"opaque fallback fills maximized corners");
     for(int y=2;y<84;y++)for(int x=2;x<126;x++)
      Check(rim[y*128+x]==flat[y*128+x],"no inner bevel in content");
     var off=Render(Glass.Switch(false,false),39,21);
     var on=Render(Glass.Switch(true,false),39,21);
     Check(!off.SequenceEqual(on),"switch states");
     n++;
    }
    Console.WriteLine("Selection stops: text {0:F2}, secondary {1:F2}, accent {2:F2}",text,secondary,mark);
    Check(text>=4.5&&secondary>=4.5&&mark>=3,"selection contrast");
    Console.WriteLine("PASS {0} palettes/modes, 6 DPI factors, maximized edge, 7 glyph sizes, 10 file sizes, palette invalidation and button targets",n);
    return 0;
   }catch(Exception e){Console.Error.WriteLine(e);return 1;}
  }
 }
}
