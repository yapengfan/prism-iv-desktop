using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Prism {
 // Only run under LiveSmoke on a non-interactive desktop. No shell host or
 // live restore operation is created by this fixture.
 internal static class BetaSetupTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]
  static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  static readonly string root=AppDomain.CurrentDomain.BaseDirectory;
  static readonly string log=Path.Combine(root,"beta-setup.log");
  static void Check(bool ok,string msg){
   if(!ok)throw new Exception(msg);
   File.AppendAllText(log,"PASS "+msg+Environment.NewLine);
  }
  static IEnumerable<DependencyObject> Walk(DependencyObject item){
   yield return item;
   for(int i=0;i<VisualTreeHelper.GetChildrenCount(item);i++)
    foreach(var current in Walk(VisualTreeHelper.GetChild(item,i)))yield return current;
  }
  static Button Find(Window w,string id)=>Walk((UIElement)w.Content).OfType<Button>()
    .SingleOrDefault(b=>AutomationProperties.GetAutomationId(b)==id);
  static void Click(Window w,string id){
   var button=Find(w,id);
   if(button==null||!button.IsEnabled)throw new Exception("Button not available "+id);
   button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
   if(w.IsVisible)w.UpdateLayout();
  }
  static void Render(Window w,string name,double scale=1.5){
   w.UpdateLayout();
   var view=(FrameworkElement)w.Content;
   var image=new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth*scale),
     (int)Math.Ceiling(view.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);
   image.Render(view);
   var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
   using(var stream=File.Create(Path.Combine(root,name+".png")))encoder.Save(stream);
  }
  static void Layout(Window w){
   w.UpdateLayout();
   var view=(FrameworkElement)w.Content;
   var frames=new List<Rect>();
   foreach(var b in Walk(view).OfType<Button>().Where(b=>b.IsVisible)){
    var name=AutomationProperties.GetName(b);
    var box=b.TransformToAncestor(view).TransformBounds(new Rect(b.RenderSize));
    if(!b.Focusable||name==""||box.Left<0||box.Top<0||box.Width<18||box.Height<18||
       box.Right>view.ActualWidth+.1||box.Bottom>view.ActualHeight+.1)
       throw new Exception("button "+name+" "+box);
    foreach(var other in frames)if(Rect.Intersect(box,other).Width>.5&&Rect.Intersect(box,other).Height>.5)
     throw new Exception("button overlap "+name);
    frames.Add(box);
   }
   if(frames.Count<3)throw new Exception("missing buttons");
   foreach(var t in Walk(view).OfType<TextBlock>().Where(t=>t.IsVisible&&t.Text.Length>0)){
    var sample=new TextBlock{FontFamily=t.FontFamily,FontSize=t.FontSize,FontWeight=t.FontWeight,Text=t.Text,TextWrapping=t.TextWrapping};
    sample.Measure(new Size(t.TextWrapping==TextWrapping.Wrap?t.ActualWidth:double.PositiveInfinity,double.PositiveInfinity));
    var box=t.TransformToAncestor(view).TransformBounds(new Rect(t.RenderSize));
    if(t.ActualWidth+2<sample.DesiredSize.Width||t.ActualHeight+1<sample.DesiredSize.Height||
        box.Right>view.ActualWidth+.1||box.Bottom>view.ActualHeight+.1)
     throw new Exception("label clipped "+t.Text+" "+box+" expected "+sample.DesiredSize);
   }
  }
  static async Task Scenarios(string dir){
   Theme.SettingsPath=Path.Combine(dir,"Prism.ini");
   Theme.Use(0);Theme.Dark=true;
   var link=new ShellLink(false,dir);link.Start();link.PaletteChanged();
   Check(!link.Configured&&!link.Enabled&&!link.Busy&&!link.NeedsRecovery&&!Directory.EnumerateFileSystemEntries(dir).Any(),
         "clean start without Windhawk or settings is inert");
   int calls=0;
   var first=new FirstRun(false,null,dock=>{calls++;return false;});
   first.Show();await Task.Delay(90);
   var seen=new HashSet<string>();
   for(int i=0;i<Art.Palettes.Length;i++){
    for(int tone=0;tone<2;tone++){
     string id=Theme.Index.ToString("D2")+(Theme.Dark?"D":"L");
     seen.Add(id);Layout(first);Render(first,"Welcome-"+id);
     Click(first,"SwitchTone");
    }
    Click(first,"NextPalette");
   }
   Check(seen.Count==30&&Theme.Index==0&&Theme.Dark,"all fifteen themes, light and dark, wrap-around");
   Click(first,"PreviousPalette");Check(Theme.Index==14,"reverse wrap-around");
   Click(first,"NextPalette");
   first.Width=520;first.Height=340;Layout(first);Render(first,"Welcome-compact",1.25);
   Click(first,"UseDock");Layout(first);Render(first,"Welcome-error",1);
   Check(calls==1&&!first.Accepted&&first.IsVisible,"failed save cannot activate shell");
   Click(first,"CloseSheet");
   foreach(bool preview in new[]{true,false}){
    var sample=new FirstRun(preview,preview?null:"另一个 Prism 桌面正在运行。退出后再启用此版本。",dock=>{calls++;return true;});
    sample.Show();Layout(sample);Render(sample,preview?"Welcome-preview":"Welcome-occupied",2);
    Check(Find(sample,"UseNative")==null&&Find(sample,"UseDock")==null,"explicit or occupied preview has no activation action");
    Click(sample,"NextPalette");Click(sample,"DismissPreview");
    Check(calls==1&&!sample.Accepted&&!File.Exists(Theme.SettingsPath),"dismiss preview without writes");
   }
   File.WriteAllText(Theme.SettingsPath,"palette=3\ndockmode=1");
   Check(!FirstRun.Choose(true)&&File.ReadAllText(Theme.SettingsPath)=="palette=3\ndockmode=1","unrecognized previous settings protected");
   File.Delete(Theme.SettingsPath);
   var config=Path.Combine(dir,"Prism.link.json");File.WriteAllText(config,"{}");
   Check(!FirstRun.Choose(false)&&!File.Exists(Theme.SettingsPath),"do not inherit orphaned external settings");
   File.Delete(config);
   foreach(bool dock in new[]{false,true}){
    var sheet=new FirstRun();sheet.Show();Click(sheet,dock?"UseDock":"UseNative");
    Theme.Configured=false;Theme.ReplaceBar=!dock;Theme.Load();
    Check(sheet.Accepted&&Theme.Configured&&Theme.ReplaceBar==dock&&Theme.OuterEdges==0&&
        !Theme.WinE&&!Theme.DesktopOutline&&Theme.Avoid==3,"opt-in persists, other integrations off, dock="+dock);
   }
   File.Delete(Theme.SettingsPath);
   int[] attempts=new int[4];
   var pause=new TaskCompletionSource<bool>();
   var plan=new RecoveryPlan(null,
    new RecoveryPlan.Step("desktop","任务栏与窗口","交还任务栏和窗口边缘，停用 Win+E",()=>{attempts[0]++;return pause.Task;}),
    new RecoveryPlan.Step("power","登录启动","移除此版本的登录启动项",()=>{
      if(++attempts[1]==1)throw new IOException("启动目录暂时不可用。");
      return Task.CompletedTask;
    }),
    new RecoveryPlan.Step("files","文件夹入口","还原此副本接管的打开和浏览操作",()=>{attempts[2]++;return Task.CompletedTask;}),
    new RecoveryPlan.Step("layers","Windhawk","将覆盖此后对六个模组的更改",()=>{attempts[3]++;return Task.CompletedTask;}));
   int preserved=0;
   plan.External=true;plan.KeepInstead=()=>preserved++;
   var quit=new RecoveryWindow(plan);quit.Show();Layout(quit);
   Render(quit,"Restore-confirm");Click(quit,"CancelRecovery");
   Check(!quit.Completed&&attempts.Sum()==0,"cancel is inert");
   var leave=new RecoveryPlan(null,plan.Steps[0],plan.Steps[2],plan.Steps[3]){
    External=true,KeepInstead=()=>preserved++};
   var preserve=new RecoveryWindow(leave);preserve.Show();Click(preserve,"KeepModules");
   Layout(preserve);Render(preserve,"Restore-keep");Check(leave.Keep,"explicit keep action changes restore choice");
   Click(preserve,"RevertModules");Check(!leave.Keep,"switch back to restoring modules before confirming");
   Click(preserve,"KeepModules");Click(preserve,"CancelRecovery");
   Check(attempts.Sum()==0&&preserved==0,"choosing keep alone never changes settings");
   var testKeep=new RecoveryPlan(null,plan.Steps[2],plan.Steps[3]){External=true,KeepInstead=()=>preserved++};
   var optedOut=new RecoveryWindow(testKeep);optedOut.Show();Click(optedOut,"KeepModules");Click(optedOut,"ConfirmRecovery");
   Check(optedOut.Completed&&preserved==1&&attempts[3]==0&&attempts[2]==1,"pause sync instead of overwriting user changes");
   attempts[2]=0;
   Theme.Use(0);Theme.Dark=true;
   var recover=new RecoveryWindow(plan);recover.Show();
   Click(recover,"ConfirmRecovery");recover.Close();
   Check(recover.Working&&recover.IsVisible&&!Find(recover,"ConfirmRecovery").IsEnabled,"busy state prevents dismissal and duplicate restore");
   pause.SetResult(true);await Task.Delay(60);
   Check(!recover.Working&&!recover.Completed&&recover.IsVisible&&attempts.All(x=>x==1),"continue after one restore failure");
   Layout(recover);Render(recover,"Restore-failure");
   Click(recover,"ConfirmRecovery");
   Check(recover.Completed&&!recover.IsVisible&&attempts.SequenceEqual(new[]{1,2,1,1}),"retry only failed step");
   Check(Program.SessionKey(@"C:\Private\Prism.exe")!=Program.SessionKey(@"C:\Preview\Prism.exe")&&
     Program.SessionKey(@"C:\Preview\Prism.exe")==Program.SessionKey(@"c:\PREVIEW\prism.exe"),"per-directory activation key");
  }
  [STAThread]static int Main(){
   var desk=new StringBuilder(280);
   if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,desk,560,out _)||!desk.ToString().StartsWith("PrismQA"))return 20;
   var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"PrismBeta-"+Guid.NewGuid().ToString("N"))).FullName;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   app.Startup+=async(s,e)=>{
    File.WriteAllText(log,"Prism beta setup, private desktop"+Environment.NewLine);
    try{await Scenarios(dir);Directory.Delete(dir);app.Shutdown(0);}
    catch(Exception error){File.AppendAllText(log,error.ToString());app.Shutdown(1);}
   };
   return app.Run();
  }
 }
}
