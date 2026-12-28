using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Prism {
 internal static class LoginPanelTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  static readonly string dir=AppDomain.CurrentDomain.BaseDirectory;
  static readonly string log=Path.Combine(dir,"login-panel.log");
  static void Check(bool ok,string text){
   if(!ok)throw new Exception(text);
   File.AppendAllText(log,"PASS "+text+Environment.NewLine);
  }
  static IEnumerable<DependencyObject> Walk(DependencyObject n){
   yield return n;
   for(int j=0;j<VisualTreeHelper.GetChildrenCount(n);j++)
    foreach(var child in Walk(VisualTreeHelper.GetChild(n,j)))yield return child;
  }
  static void Shot(Board b,string name,double scale=1.5){
   var view=(FrameworkElement)b.Content;b.UpdateLayout();
   var bmp=new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth*scale),(int)Math.Ceiling(view.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);
   bmp.Render(view);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
   using(var stream=File.Create(Path.Combine(dir,"Login223-"+name+".png")))encoder.Save(stream);
  }
  static void Geometry(Board b){
   b.UpdateLayout();
   var view=(FrameworkElement)b.Content;
   var controls=Walk(view).OfType<ButtonBase>().Where(t=>t.IsVisible).ToArray();
   var rects=new List<Rect>();
   foreach(var t in controls){
    string title=AutomationProperties.GetName(t);
    var r=t.TransformToAncestor(view).TransformBounds(new Rect(t.RenderSize));
    if(string.IsNullOrEmpty(title)||r.Left<0||r.Top<0||r.Right>view.ActualWidth+.01||r.Bottom>view.ActualHeight+.01)
      throw new Exception("bounds or accessible name "+title+" "+r);
    foreach(var c in rects)if(c.IntersectsWith(r)&&Rect.Intersect(c,r).Width>.5&&Rect.Intersect(c,r).Height>.5)
      throw new Exception("overlap "+title+" "+c+" "+r);
    rects.Add(r);
   }
   if(controls.Length<(b.Tab==Board.PresetsTab?18:36))throw new Exception("missing controls "+controls.Length);
   var names=controls.Select(t=>AutomationProperties.GetName(t)).ToArray();
   if(names.Any(n=>n.Contains("设为默认文件管理器")||n.StartsWith("Win+E"))||
      (b.Tab==1&&(!names.Contains("Prism 文件")||!names.Contains("打开原生资源管理器"))))
     throw new Exception("standalone and native file actions must stay separate");
   var labels=Walk(view).OfType<TextBlock>().Where(t=>new[]{"登录时自动启动","静默启动","延迟加载","5 秒"}.Contains(t.Text))
      .Select(t=>t.TransformToAncestor(view).Transform(new Point(0,t.ActualHeight*.5)).Y).ToArray();
   if(labels.Length!=4||labels.Max()-labels.Min()>1.5)throw new Exception("misaligned login labels");
   foreach(var t in Walk(view).OfType<TextBlock>().Where(t=>t.IsVisible&&t.Text.Length>0)){
    var clone=UI.T(t.Text,t.FontSize,t.Foreground,t.FontWeight==FontWeights.SemiBold);
    clone.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
    if(t.ActualWidth+2<clone.DesiredSize.Width||t.ActualHeight+1<clone.DesiredSize.Height)
     throw new Exception("clipped "+t.Text+" at "+t.ActualWidth+" need "+clone.DesiredSize.Width);
   }
  }
  [STAThread]static int Main(){
   var desk=new StringBuilder(280);
   if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,desk,560,out _)||!desk.ToString().StartsWith("PrismQA"))return 20;
   int result=0;var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   app.Startup+=async(s,e)=>{
    File.WriteAllText(log,"Per-user login UI, private desktop, disposable shortcuts"+Environment.NewLine);
    Host host=null;Board board=null;
    var temp=Path.Combine(Path.GetTempPath(),"PrismLoginUI-"+Guid.NewGuid().ToString("N"));
    var sub=Directory.CreateDirectory(Path.Combine(temp,"Startup")).FullName;
    bool blocked=false;
    var source=new LoginShortcut(sub,typeof(LoginPanelTest).Assembly.Location,()=>blocked);
    try{
     Theme.CanSave=false;Theme.Use(2);Theme.Radius=10;Theme.Frost=4;Theme.Scale=90;
     Theme.Avoid=3;Theme.ReplaceBar=Theme.DockStatus=true;
     host=new Host(true);host.Start();board=new Board(host,source);
     board.ShowTab(1);board.Show();
     await Task.Delay(350);
     IEnumerable<DependencyObject> All()=>Walk((FrameworkElement)board.Content);
     ToggleButton By(string id)=>All().OfType<ToggleButton>().Single(w=>AutomationProperties.GetAutomationId(w)==id);
     void Toggle(string id)=>((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(By(id)).GetPattern(PatternInterface.Toggle)).Toggle();
     void Select(int seconds)=>((ISelectionItemProvider)UIElementAutomationPeer.CreatePeerForElement(By("LoginDelay"+seconds)).GetPattern(PatternInterface.SelectionItem)).Select();
     LoginPanel Panel()=>All().OfType<LoginPanel>().Single();
     bool Active()=>By("LoginAuto").IsChecked==true;
     Geometry(board);Shot(board,"Off");Check(!Active()&&!By("LoginSilent").IsEnabled&&!By("LoginDelay5").IsEnabled,"disabled children while off");
     Toggle("LoginAuto");await Task.Delay(320);
     Check(Active()&&By("LoginSilent").IsChecked==true&&By("LoginDelay5").IsChecked==true&&source.Read().Plan.Arguments=="--login --delay=5 --silent","toggle creates one silent shortcut");
     Geometry(board);Shot(board,"Obsidian");
     Toggle("LoginSilent");Select(10);await Task.Delay(290);
     Check(Active()&&!source.Read().Plan.Silent&&source.Read().Plan.Seconds==10&&By("LoginDelay10").IsChecked==true,"non-silent ten seconds");
     board.ShowTab(Board.PresetsTab);Geometry(board);
     Check(Active()&&By("LoginSilent").IsChecked==false&&By("LoginDelay10").IsChecked==true,
           "preset guide sees real startup preferences from system tab");
     Select(5);Toggle("LoginSilent");
     Check(source.Read().Plan.Silent&&source.Read().Plan.Seconds==5,"guide edits same disposable shortcut");
     board.ShowTab(1);Geometry(board);
     Check(Active()&&By("LoginSilent").IsChecked==true&&By("LoginDelay5").IsChecked==true,
           "guide changes read back on system tab");
     Toggle("LoginSilent");Select(10);
     board.ShowTab(2);board.ShowTab(1);Geometry(board);
     Check(Active()&&By("LoginSilent").IsChecked==false&&By("LoginDelay10").IsChecked==true,"switch tabs and read back");
     var sourceKey=PresentationSource.FromVisual(board);
     var arrow=new KeyEventArgs(Keyboard.PrimaryDevice,sourceKey,Environment.TickCount,Key.Right){RoutedEvent=Keyboard.PreviewKeyDownEvent};
     By("LoginDelay10").RaiseEvent(arrow);
     Check(arrow.Handled&&source.Read().Plan.Seconds==30&&By("LoginDelay30").IsChecked==true,"right arrow changes delay");
     var enter=new KeyEventArgs(Keyboard.PrimaryDevice,sourceKey,Environment.TickCount,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent};
     By("LoginSilent").RaiseEvent(enter);
     Check(enter.Handled&&source.Read().Plan.Silent,"Enter switches silence");
     Select(0);Toggle("LoginAuto");Check(!Active()&&!File.Exists(source.Entry),"switch off removes only the shortcut");
     Toggle("LoginAuto");Check(Active()&&source.Read().Plan.Seconds==0,"re-enable remembers immediate");
     Select(5);
     Theme.Motion=false;Theme.Use(4);board.ShowTab(1);Geometry(board);Shot(board,"Light",1);
     blocked=true;Panel().Reload();Geometry(board);Shot(board,"Blocked",1);
     Check(!By("LoginAuto").IsEnabled&&!Active()&&File.Exists(source.Entry),"Windows disabled, no override");
     blocked=false;Panel().Reload();var current=source.Read();source.Save(current,new LoginPlan(30,false));
     Toggle("LoginSilent");Geometry(board);Shot(board,"Changed",1);
     Check(source.Read().Plan.Seconds==30&&!source.Read().Plan.Silent&&By("LoginDelay30").IsChecked==true,"external change wins and state refreshed");
     source.Save(source.Read(),null);Panel().Reload();Check(!Active(),"external removal refresh");
     source.Save(source.Read(),new LoginPlan(5,true));Panel().Reload();
     foreach(int i in Enumerable.Range(0,15)){
      Theme.Use(i);
      foreach(bool dark in new[]{false,true}){
       Theme.Dark=dark;board.ShowTab(Board.PresetsTab);Geometry(board);board.ShowTab(1);Geometry(board);
       if(!Active()||By("LoginDelay5").IsChecked!=true||By("LoginSilent").IsChecked!=true)throw new Exception("theme reset");
      }
     }
     Check(true,"30 palette variants, controls in bounds, text and shortcut intact");
     Theme.Use(0);board.ShowTab(1);Geometry(board);Shot(board,"Midnight",1.25);
     board.Width=677;board.Height=438;Geometry(board);Shot(board,"Small",1);
     Check(true,"constrained 677x438 content and native 846x548");
     await Task.Delay(2300);
    }catch(Exception ex){File.AppendAllText(log,ex.ToString());result=1;}
    finally{
     board?.Close();
     if(File.Exists(source.Entry))File.Delete(source.Entry);
     Directory.Delete(sub);Directory.Delete(temp);
     if(host!=null)host.Quit();else app.Shutdown();
    }
   };
   app.Run();return result;
  }
 }
}
