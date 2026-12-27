using System;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Imaging;
using WX=Windows.UI.Xaml;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Markup;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.Foundation;
namespace Prism {
 static class QuickRailTest{
  [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("3CBCF1BF-2F76-4E9C-96AB-E84B37972554")]
  interface Island {void AttachToWindow(IntPtr window);IntPtr WindowHandle{get;}}
  [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
  const string log="quick-rail.log";
  static void Say(string s)=>File.AppendAllText(log,s+"\r\n");
  static string Template(string key,bool compact=false){
   var values=Windhawk.Profile(key)[compact?"windows-11-taskbar-styler":"windows-11-notification-center-styler"].Values.OfType<string>();
   const string type="Slider";
   var start="<ControlTemplate TargetType=\""+type+"\"";
   var template=values.Single(s=>s.StartsWith("Template:="+start)).Substring(10);
   return template.Replace(start,
    "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\""+type+"\"");
  }
  static Windows.UI.Xaml.Media.Brush Paint(string key,string role,bool half=false){
   var values=Windhawk.Profile(key)["windows-11-notification-center-styler"].Values.OfType<string>();
   var xml=values.Single(s=>s.StartsWith(role+"=")).Substring(role.Length+1)
      .Replace("{{KeyWidth > 68 ? 1 : 2}}",half?"2":"1");
   var x=xml.Insert(xml.IndexOf(' ')," xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"");
   return (Windows.UI.Xaml.Media.Brush)XamlReader.Load(x);
  }
  // Exercise stock ToggleButton controls on the private QA island. Only
  // ShellHost runs the styler. Here apply its named brushes to the same
  // presenter states after each change and check that they are loadable.
  static void Style(ToggleButton b,int i,bool down=false){
   var p=(ContentPresenter)VisualTreeHelper.GetChild(b,0);
   bool on=b.IsChecked==true;
   p.CornerRadius=i==0?new WX.CornerRadius(22,0,0,22):i==1?new WX.CornerRadius(0,22,22,0):new WX.CornerRadius(22);
   p.Background=Paint("0D",(on?"QuickOn"+(down?"Down":""):down?"QuickDown":"QuickKey")+(i==1?"Tail":""),i==0);
   p.Foreground=on?Paint("0D","QuickInk"):new SolidColorBrush(Windows.UI.Colors.White);
   p.BorderBrush=Paint("0D",(down?"QuickRimIn":on?"QuickRim":"QuickHair")+(i==1?"Tail":""),i==0);
   p.BorderThickness=new WX.Thickness(i==1?0:1,1,i==0?0:1,1);
   p.RenderTransformOrigin=new Windows.Foundation.Point(i==0?1:i==1?0:.5,.5);
   if(down)p.RenderTransform=new ScaleTransform{ScaleX=.972,ScaleY=.938};
  }
  static async Task Image(WX.FrameworkElement el,string tag){
   var b=new RenderTargetBitmap();
   await b.RenderAsync(el,(int)(el.ActualWidth*2),(int)(el.ActualHeight*2));
   var bytes=(await b.GetPixelsAsync()).ToArray();
   var info=GCHandle.Alloc(bytes,GCHandleType.Pinned);
   try{
    using(var pixels=new Bitmap(b.PixelWidth,b.PixelHeight,b.PixelWidth*4,PixelFormat.Format32bppPArgb,info.AddrOfPinnedObject()))
     pixels.Save("QuickGlass-"+tag+".png",ImageFormat.Png);
   }finally{info.Free();}
  }
  static async Task Check(DesktopWindowXamlSource source){
   var root=new StackPanel{Padding=new WX.Thickness(14),Width=280,VerticalAlignment=WX.VerticalAlignment.Top,Background=new SolidColorBrush(Windows.UI.Color.FromArgb(255,19,21,24))};
   root.HorizontalAlignment=WX.HorizontalAlignment.Left;
   root.Clip=new RectangleGeometry{Rect=new Windows.Foundation.Rect(0,0,280,450)};
   var keys=new[]{"0D","2D","1D","7L"};
   var tray=new StackPanel{Orientation=Windows.UI.Xaml.Controls.Orientation.Horizontal,Height=68};
   var buttons=new[]{0,1,2}.Select((i)=>new ToggleButton{IsChecked=i<2,Width=i==2?96:48,Height=48,
     Content=new FontIcon{Glyph=i==0?"\uE701":i==1?"\uE76C":"\uE709",FontSize=16},
     Margin=new WX.Thickness(i==2?12:0,0,0,0)}).ToList();
   foreach(var b in buttons)tray.Children.Add(b);
   root.Children.Add(tray);
   var sliders=keys.Select((key,n)=>new Slider{Minimum=0,Maximum=100,Value=20+n*20,Height=58,
     Template=(ControlTemplate)XamlReader.Load(Template(key))}).ToList();
   sliders.Add(new Slider{Minimum=0,Maximum=100,Value=48,Height=40,Template=(ControlTemplate)XamlReader.Load(Template("2D",true))});
   foreach(var s in sliders)root.Children.Add(s);
   source.Content=root;await Task.Delay(420);
   root.UpdateLayout();
   for(int i=0;i<buttons.Count;i++)Style(buttons[i],i);
   await Task.Delay(210);
   await Image(root,"Normal");
   await Task.Delay(995);await Image(root,"Glide");
   if(File.ReadAllBytes("QuickGlass-Glide.png").SequenceEqual(File.ReadAllBytes("QuickGlass-Normal.png")))throw new Exception("No wave motion");
   Say("PASS changing light while all five slider values are fixed");
   foreach(var s in sliders){
    var thumb=(Thumb)s.FindName("HorizontalThumb");
    if(thumb==null)thumb=FindThumb(s);
    if(thumb==null)throw new Exception("Missing Thumb");
    var sw=s.ActualWidth;double prev=-1;var saved=s.Value;
    foreach(int level in new[]{0,1,10,40,60,99,100}){
     s.Value=level;s.UpdateLayout();var x=thumb.TransformToVisual(s).TransformPoint(new Windows.Foundation.Point()).X;
     if(level==0&&Math.Abs(x)>1||level==100&&Math.Abs(x+thumb.ActualWidth-sw)>1||Math.Abs(x-(sw-thumb.ActualWidth)*level/100)>1.1||x<=prev-0.001)throw new Exception("Bad geometry "+level+" "+x+" w="+sw+" thumb="+thumb.ActualWidth);
     prev=x;
    }
    s.Value=saved;
    if(!WX.VisualStateManager.GoToState(s,"Pressed",true))throw new Exception("Missing Pressed");
    Say("PASS "+sw+"x"+s.ActualHeight+" native thumb="+thumb.ActualWidth+", 0..100");
   }
   await Task.Delay(220);await Image(root,"Drag");
   foreach(var b in buttons)b.IsChecked=!b.IsChecked;
   await Task.Delay(115);
   for(int i=0;i<buttons.Count;i++)Style(buttons[i],i);
   await Task.Delay(180);await Image(root,"Toggle");
   if(buttons[0].IsChecked!=false||buttons[2].IsChecked!=true||!WX.VisualStateManager.GoToState(buttons[2],"CheckedPressed",true))
    throw new Exception("Native toggle states");
   Style(buttons[2],2,true);
   await Task.Delay(210);await Image(root,"Pressed");
   sliders[2].IsEnabled=false;await Task.Delay(240);await Image(root,"Disabled");
   foreach(string key in Enumerable.Range(0,15).SelectMany(i=>new[]{i+"D",i+"L"})){
    var ctrl=(ControlTemplate)XamlReader.Load(Template(key));
    foreach(string role in new[]{"QuickKey","QuickKeyTail","QuickOn","QuickOnTail","QuickOnDown","QuickOnHover","QuickRim","QuickRimTail","QuickHairTail","QuickInk"})
     if(Paint(key,role)==null||Paint(key,role,true)==null)throw new Exception("Switch "+key);
    var rules=Windhawk.Profile(key+"/10/4/still")["windows-11-notification-center-styler"].Values.OfType<string>();
    if(rules.Any(s=>s.StartsWith("Template:=<ControlTemplate TargetType=\"ToggleButton\"")||s.StartsWith("RenderTransform@")||
       s.StartsWith("OpacityTransition:=")||s.StartsWith("BackgroundTransition:=")))throw new Exception("Switch motion "+key);
    string still=Template(key+"/10/4/still");
    if(still.Contains("RepeatBehavior")||still.Contains("VisualTransition")||XamlReader.Load(still)==null)throw new Exception("Reduced motion "+key);
    string compact=Template(key,true);
    if(ctrl==null||XamlReader.Load(compact)==null||compact.Contains("RepeatBehavior"))throw new Exception("Load "+key);
   }
   Say("PASS stock toggle states, WinRT rail templates and split-button brushes, 30 palettes with reduced motion variants");
  }
  static Thumb FindThumb(WX.DependencyObject node){
   if(node is Thumb t)return t;
   for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){
    var value=FindThumb(VisualTreeHelper.GetChild(node,i));if(value!=null)return value;
   }
   return null;
  }
  [STAThread]static int Main(){
   var result=1;File.WriteAllText(log,"Local XAML test, no system sliders\r\n");
   try{
    using(var manager=WindowsXamlManager.InitializeForCurrentThread())
    using(var frame=new Form{Text="Quick Settings · XAML QA",ClientSize=new System.Drawing.Size(430,460),ShowInTaskbar=false})
    using(var source=new DesktopWindowXamlSource()){
     var native=(Island)(object)source;native.AttachToWindow(frame.Handle);
     SetWindowPos(native.WindowHandle,IntPtr.Zero,0,0,430,460,0x54);
     frame.Shown+=async(sender,args)=>{
      try{await Check(source);result=0;}
      catch(Exception e){Say(e.ToString());}
      finally{frame.Close();}
     };
     System.Windows.Forms.Application.Run(frame);
    }
   }catch(Exception e){Say(e.ToString());return 2;}
   return result;
  }
 }
}
