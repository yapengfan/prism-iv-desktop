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
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Prism {
 // Only run under LiveSmoke on a non-interactive desktop. No shell session or
 // live restore operation is created by this fixture.
 internal static class SetupTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]
  static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  static readonly string root=AppDomain.CurrentDomain.BaseDirectory;
  static readonly string log=Path.Combine(root,"setup.log");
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
   var view=(FrameworkElement)w;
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
   foreach(var b in Walk(view).OfType<ButtonBase>().Where(b=>b.IsVisible)){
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
   var first=new FirstRun(false,null,choice=>{calls++;return false;});
   first.Show();await Task.Delay(90);
   RadioButton Option(Window w,PresetMode mode)=>Walk((UIElement)w.Content).OfType<RadioButton>()
     .Single(b=>AutomationProperties.GetAutomationId(b)=="Mode"+mode);
   void Pick(FirstRun w,PresetMode mode){
    Option(w,mode).IsChecked=true;
    w.UpdateLayout();
    if(!Option(w,mode).IsChecked.Value||w.Choice.Mode!=mode)throw new Exception("Mode "+mode);
   }
   void KeyPress(Window w,Key key){
    var source=PresentationSource.FromVisual(w);
    var input=new KeyEventArgs(Keyboard.PrimaryDevice,source,Environment.TickCount,key){RoutedEvent=Keyboard.PreviewKeyDownEvent};
    (Keyboard.FocusedElement as UIElement??w).RaiseEvent(input);
    if(!input.Handled)throw new Exception("Key not handled "+key);
    if(w.IsVisible)w.UpdateLayout();
   }
   Check(first.Choice.Mode==PresetMode.Recommended&&first.Choice.Ink.Palette==2&&first.Choice.Ink.Night&&
         Option(first,PresetMode.Recommended).IsChecked==true,"recommended Obsidian Satin dark selected on first launch");
   var seen=new HashSet<string>();
   for(int i=0;i<Art.Palettes.Length;i++){
    for(int tone=0;tone<2;tone++){
     var ink=first.Choice.Ink;
     string id=ink.Palette.ToString("D2")+(ink.Night?"D":"L");
     seen.Add(id);Layout(first);Render(first,"Welcome-"+id);
     foreach(var mode in new[]{PresetMode.Light,PresetMode.Complete,PresetMode.Recommended}){
      Pick(first,mode);Layout(first);
      if(ink.Palette!=first.Choice.Ink.Palette||ink.Night!=first.Choice.Ink.Night)throw new Exception("lost palette "+id);
      if(ink.Palette==2&&mode!=PresetMode.Recommended)Render(first,"Welcome-"+mode+(ink.Night?"D":"L"));
     }
     Click(first,"SwitchTone");
    }
    Click(first,"NextPalette");
   }
   Check(seen.Count==30&&first.Choice.Ink.Palette==2&&first.Choice.Ink.Night,
     "three presets across fifteen themes, day and night; palette retained");
   for(int i=0;i<3;i++)Click(first,"PreviousPalette");
   Check(first.Choice.Ink.Palette==14,"reverse wrap-around");
   for(int i=0;i<3;i++)Click(first,"NextPalette");
   Check(Theme.Index==0&&Theme.Dark&&Theme.Radius==16&&!File.Exists(Theme.SettingsPath),"previews never recolour or save the live theme");
   Check(Option(first,PresetMode.Recommended).Focus(),"keyboard can enter the mode group");KeyPress(first,Key.Right);
   Check(first.Choice.Mode==PresetMode.Complete&&Option(first,PresetMode.Complete).IsKeyboardFocused,"radio navigation and focus");
   KeyPress(first,Key.Right);
   Check(first.Choice.Mode==PresetMode.Light&&!first.Playing,"keyboard wrap, light mode has no render timer");
   KeyPress(first,Key.Right);
   Find(first,"NextPalette").Focus();KeyPress(first,Key.Left);
   Check(first.Choice.Ink.Palette==1&&Find(first,"NextPalette").IsKeyboardFocused,"palette keyboard navigation and focus");
   KeyPress(first,Key.Right);
   Theme.Motion=false;Click(first,"SwitchTone");
   Check(!first.Playing,"honour reduced animation");Theme.Motion=true;Click(first,"SwitchTone");
   foreach(double scale in new[]{1,1.25,1.50,1.75,2}){
    Layout(first);Render(first,"Welcome-scale-"+(int)(scale*100),scale);
   }
   first.Width=520;first.Height=365;Layout(first);Render(first,"Welcome-compact",1.25);
   Click(first,"ApplyPreset");Layout(first);Render(first,"Welcome-error",1);
   Check(calls==1&&!first.Accepted&&first.IsVisible,"failed save cannot activate shell");
   KeyPress(first,Key.Escape);Check(!first.IsVisible,"Escape cancels");
   foreach(bool preview in new[]{true,false}){
    var sample=new FirstRun(preview,preview?null:"另一个 Prism 桌面正在运行。退出后再启用此版本。",choice=>{calls++;return true;});
    sample.Show();Layout(sample);Render(sample,preview?"Welcome-preview":"Welcome-occupied",2);
    foreach(var mode in new[]{PresetMode.Light,PresetMode.Recommended,PresetMode.Complete}){
     Pick(sample,mode);Layout(sample);
     Check(Find(sample,"ApplyPreset")==null,"no activation in preview, "+mode);
    }
    Click(sample,"NextPalette");Click(sample,"DismissPreview");
    Check(calls==1&&!sample.Accepted&&!File.Exists(Theme.SettingsPath),"dismiss preview without writes");
   }
   File.WriteAllText(Theme.SettingsPath,"palette=3\ndockmode=1");
   Check(!new DesktopPreset().Save(false)&&File.ReadAllText(Theme.SettingsPath)=="palette=3\ndockmode=1","unrecognized previous settings protected");
   File.Delete(Theme.SettingsPath);
   var config=Path.Combine(dir,"Prism.link.json");File.WriteAllText(config,"{}");
   Check(!new DesktopPreset(PresetMode.Light).Save(false)&&!File.Exists(Theme.SettingsPath),"do not inherit orphaned external settings");
   File.Delete(config);
   foreach(var mode in new[]{PresetMode.Light,PresetMode.Recommended,PresetMode.Complete}){
    Theme.Configured=false;
    var sheet=new FirstRun();sheet.Show();
    if(mode!=PresetMode.Recommended)Pick(sheet,mode);
    Click(sheet,"ApplyPreset");
    var disk=File.ReadAllLines(Theme.SettingsPath);
    bool dock=mode!=PresetMode.Light;
    Theme.Configured=false;Theme.ReplaceBar=!dock;Theme.Motion=!dock;Theme.Load();
    Check(sheet.Accepted&&sheet.Choice.Mode==mode&&Theme.Configured&&Theme.ReplaceBar==dock&&Theme.OuterEdges==(dock?1:0)&&
      Theme.DesktopOutline==dock&&Theme.Motion==dock&&Theme.FunnelEnabled==dock&&Theme.Avoid==3&&
      Theme.Frost==(dock?4:2)&&!link.Enabled&&Directory.GetFiles(dir).Length==1,"explicit "+mode+" only saves local preferences");
    if(dock){
     var expected=new[]{"palette=2","dark=1","radius=10","frost=4","blenddock=1","motion=1","funnel=1","filesize=100",
       "dockicons=100","outeredges=1","duo=1","dockstatus=1","size=90","dockmode=1","avoid=3","battery=1","desktopoutline=1","adaptive=1"};
     Check(expected.All(disk.Contains),"all 18 recommended appearance and behaviour settings "+mode);
    }
    File.Delete(Theme.SettingsPath);
   }
   string older="publicsetup=230\npalette=6\ndark=0\ndockmode=0\nradius=32\nwine=1\nloginquiet=0\nlogindelay=30";
   File.WriteAllText(Theme.SettingsPath,older);Theme.Load();
   Check(Theme.Configured&&Theme.Index==6&&Theme.Radius==32&&!Theme.ReplaceBar,"previous beta keeps its settings");
   var change=new FirstRun(existing:true,linked:true);change.Show();
   Pick(change,PresetMode.Light);Click(change,"NextPalette");Layout(change);Render(change,"Welcome-reapply",1);
   Click(change,"CloseSheet");
   Check(Theme.Index==6&&!Theme.Dark&&Theme.Radius==32&&!Theme.ReplaceBar&&File.ReadAllText(Theme.SettingsPath)==older,
         "cancel reapply keeps old appearance and file intact");
   using(File.Open(Theme.SettingsPath,FileMode.Open,FileAccess.Read,FileShare.Read)){
    Check(!new DesktopPreset().Save(true)&&Theme.Index==6&&Theme.Radius==32&&Theme.Configured&&!Theme.ReplaceBar,
      "locked settings roll back appearance");
   }
   var custom=new FirstRun(existing:true);custom.Show();Click(custom,"NextPalette");Click(custom,"SwitchTone");
   Pick(custom,PresetMode.Complete);Click(custom,"ApplyPreset");Theme.Load();
   Check(custom.Accepted&&Theme.Index==3&&!Theme.Dark&&!Theme.LoginQuiet&&Theme.LoginDelay==30,
         "reapply preserves chosen tone and startup settings");
   File.Delete(Theme.SettingsPath);
   Theme.CanSave=false;Theme.LoginDelay=5;Theme.LoginQuiet=true;new DesktopPreset().Apply();
   var host=new Host(true,dir);
   var guide=new Board(host);guide.ShowTab(Board.PresetsTab);guide.Show();Layout(guide);
   Render(guide,"Guide-dark");
   Check(Find(guide,"ChangePreset")!=null&&Find(guide,"GuideFiles")!=null&&Find(guide,"GuideShortcut")==null&&
     Walk(guide).OfType<ToggleButton>().Any(b=>AutomationProperties.GetAutomationId(b)=="LoginAuto"&&b.IsChecked==false),
     "complete guide has actual file, startup and sync controls with no opt-in");
   Click(guide,"GuideSync");Check(guide.Tab==3&&!host.Link.Configured,"guide opens optional native integration settings");
   Theme.Dark=false;guide.ShowTab(Board.PresetsTab);Layout(guide);Render(guide,"Guide-light");
   guide.ShowTab(1);Layout(guide);Render(guide,"System-light");guide.ShowTab(Board.PresetsTab);
   guide.Width=490;guide.Height=340;Layout(guide);Render(guide,"Guide-compact",1.25);
   Click(guide,"GuideFiles");
   var files=Application.Current.Windows.OfType<Browser>().Single();
   Check(files.IsVisible&&!host.Link.Configured,"guide opens Prism Files without activating integrations");
   files.Close();
   guide.Close();
   Check(!Directory.EnumerateFileSystemEntries(dir).Any(),"guide browsing does not write");
   // Exercise the actual control-center command and modal return paths. Never
   // call Host.Start: no session, tray, hotkeys or window decoration are created.
   // All writes are confined to the disposable settings and data directory.
   Theme.Configured=false;Theme.CanSave=true;
   Check(new DesktopPreset().Save(false),"prepare portable copy for reopening");
   var local=new Host(false,dir);
   local.OpenBoard(Board.PresetsTab);
   var center=Application.Current.Windows.OfType<Board>().Single(w=>w.IsVisible);
   void Reopen(PresetMode mode,bool accept){
    center.ShowTab(Board.PresetsTab);center.UpdateLayout();
    string before=File.ReadAllText(Theme.SettingsPath);
    Exception failure=null;bool reached=false;
    center.Dispatcher.BeginInvoke(new Action(()=>{
     FirstRun modal=null;
     try{
      modal=Application.Current.Windows.OfType<FirstRun>().Single(w=>w.IsVisible);
      if(modal.Owner!=center)throw new Exception("Preset owner");
      Pick(modal,mode);
      if(!accept)Click(modal,"NextPalette");
      if(File.ReadAllText(Theme.SettingsPath)!=before)throw new Exception("Premature write");
      if(accept)Click(modal,"ApplyPreset");
      else Click(modal,"CloseSheet");
      reached=modal.Accepted==accept&&!modal.IsVisible;
     }catch(Exception ex){failure=ex;}
     finally{if(modal?.IsVisible==true)modal.Close();}
    }));
    Click(center,"ChangePreset");
    if(failure!=null)throw failure;
    Check(reached&&center.IsVisible&&center.IsEnabled&&
      (accept?center.Tab==(mode==PresetMode.Complete?Board.PresetsTab:4)&&Theme.ReplaceBar==(mode!=PresetMode.Light):
        File.ReadAllText(Theme.SettingsPath)==before&&Theme.Index==2&&center.Tab==Board.PresetsTab),
        "control center modal "+mode+" confirmed="+accept);
   }
   Reopen(PresetMode.Light,false);
   Reopen(PresetMode.Complete,true);
   Reopen(PresetMode.Recommended,true);
   Reopen(PresetMode.Light,true);
   Check(!local.Replaced&&!local.Link.Configured&&!local.Dock.IsVisible&&Directory.GetFiles(dir).Length==1,
     "no live shell or integration during modal checks");
   center.Close();File.Delete(Theme.SettingsPath);Theme.CanSave=false;
   int[] attempts=new int[4];
   var pause=new TaskCompletionSource<bool>();
   var plan=new RecoveryPlan(null,
    new RecoveryPlan.Step("desktop","任务栏与窗口","交还任务栏和窗口边缘",()=>{attempts[0]++;return pause.Task;}),
    new RecoveryPlan.Step("power","登录启动","移除此版本的登录启动项",()=>{
      if(++attempts[1]==1)throw new IOException("启动目录暂时不可用。");
      return Task.CompletedTask;
    }),
    new RecoveryPlan.Step("files","文件夹入口","移除此副本旧版的文件夹关联",()=>{attempts[2]++;return Task.CompletedTask;}),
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
   var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"PrismSetup-"+Guid.NewGuid().ToString("N"))).FullName;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   app.Startup+=async(s,e)=>{
    File.WriteAllText(log,"Prism setup, private desktop"+Environment.NewLine);
    try{await Scenarios(dir);Directory.Delete(dir);app.Shutdown(0);}
    catch(Exception error){File.AppendAllText(log,error.ToString());app.Shutdown(1);}
   };
   return app.Run();
  }
 }
}
