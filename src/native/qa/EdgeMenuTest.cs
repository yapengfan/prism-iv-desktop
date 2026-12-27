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
 internal static class EdgeMenuTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  [DllImport("user32.dll")]static extern int GetWindowLongW(IntPtr hwnd,int index);
  const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
  static readonly string dir=AppDomain.CurrentDomain.BaseDirectory;
  static readonly string log=Path.Combine(dir,"edge-menu.log");
  static void Test(bool ok,string text){
   File.AppendAllText(log,(ok?"PASS ":"FAIL ")+text+"\r\n");
   if(!ok)throw new Exception(text);
  }
  static T Field<T>(object obj,string name)=>(T)obj.GetType().GetField(name,flags).GetValue(obj);
  static void Picture(Window w,string name){
   w.UpdateLayout();var source=(FrameworkElement)w.Content;
   var bmp=new RenderTargetBitmap((int)Math.Ceiling(source.ActualWidth*1.5),(int)Math.Ceiling(source.ActualHeight*1.5),144,144,PixelFormats.Pbgra32);
   bmp.Render(source);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
   using(var stream=File.Create(Path.Combine(dir,"EdgeMenu-"+name+".png")))encoder.Save(stream);
  }
  [STAThread]static int Main(){
   var desk=new StringBuilder(280);
   if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,desk,560,out _)||!desk.ToString().StartsWith("PrismQA"))return 20;
   int result=0;var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   app.Startup+=async(s,e)=>{
    File.WriteAllText(log,"Private desktop and simulated work areas\r\n");Host host=null;
    try{
     Theme.CanSave=false;Theme.Use(2);Theme.Radius=10;Theme.Frost=4;Theme.Scale=90;
     Theme.Avoid=3;Theme.ReplaceBar=Theme.DockStatus=Theme.Motion=true;
     host=new Host(true);host.Start();
     await Task.Delay(900);var d=host.Dock;
     var proximity=Field<DispatcherTimer>(d,"proximity");proximity.Stop();

     d.SetEdgePinned(true);await Task.Delay(460);
     foreach(double scale in new[]{1d,1.25,1.5,1.75,2d}){
      foreach(double size in new[]{92d,225.83,231.5,398.96,427.468,522.08,709.51}){
       double px=Shelf.PopupHeight(size,scale)*scale;
       if(px+1e-7<size*scale||px-size*scale>=1.000001||Math.Abs(px-Math.Round(px))>.000001)
        throw new Exception("wrong popup size");
      }
      Test(true,"menu fits with less than one extra physical pixel x"+scale);
     }
     async Task Inspect(string key,string picture,bool tall){
      var item=Field<System.Collections.IEnumerable>(d,"items").Cast<object>().First(t=>Field<string>(t,"Key")==key);
      typeof(Shelf).GetMethod("Fly",flags).Invoke(d,new[]{item,(object)true});
      await Task.Delay(115);
      var w=Field<Window>(d,"bubble");var bridge=(Border)w.Content;
      var scroll=((Grid)bridge.Child).Children.OfType<ScrollViewer>().Single();
      var rows=(StackPanel)scroll.Content;
      w.UpdateLayout();
      var dpi=VisualTreeHelper.GetDpi(w).DpiScaleY;
      File.AppendAllText(log,$"{picture} dpi={dpi} h={w.Height:F3} actual={w.ActualHeight:F3} extent={scroll.ExtentHeight:F3} viewport={scroll.ViewportHeight:F3} overflow={scroll.ScrollableHeight:F4} visible={scroll.ComputedVerticalScrollBarVisibility} rows={rows.Children.Count}\r\n");
      if(scroll.ExtentHeight<=scroll.MaxHeight)Test(scroll.ScrollableHeight<=.0001&&scroll.ComputedVerticalScrollBarVisibility==Visibility.Collapsed,"no false overflow "+picture);
      Picture(w,picture);
      if(tall){
       scroll.MaxHeight=125;w.Height=150;w.UpdateLayout();await Task.Delay(100);
       scroll.ScrollToEnd();w.UpdateLayout();await Task.Delay(75);
       Test(scroll.ComputedVerticalScrollBarVisibility==Visibility.Visible&&scroll.VerticalOffset>10,"overflow remains scrollable");
      }
      d.Dismiss();
     }
     await Inspect("@desktop","Desktop",true);await Inspect("@files","Files",false);
     await Inspect("@overview","Overview",false);
     await Task.Delay(2600);
    }catch(Exception ex){File.AppendAllText(log,ex.ToString());result=2;}
    finally{if(host!=null)host.Quit();else app.Shutdown();}
   };
   app.Run();return result;
  }
 }
}
