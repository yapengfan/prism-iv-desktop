using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Prism {
 // A local, non-shell preview. Creating this window never creates a Host,
 // registers a hotkey, hides a taskbar or touches a user's shell settings.
 internal abstract class SetupSheet : Window {
  protected const double W=696,H=444;
  protected Canvas root;
  protected SetupSheet(string title){
   Title=title;
   WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
   AllowsTransparency=true;Background=Brushes.Transparent;
   WindowStartupLocation=WindowStartupLocation.CenterScreen;
   var area=SystemParameters.WorkArea;
   double scale=Math.Min(1,Math.Min((area.Width-32)/W,(area.Height-32)/H));
   Width=Math.Floor(W*scale);Height=Math.Floor(H*scale);
   PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};
  }
  protected T At<T>(T item,double x,double y) where T:UIElement{
   Canvas.SetLeft(item,x);Canvas.SetTop(item,y);root.Children.Add(item);return item;
  }
  protected TextBlock Text(string content,double x,double y,double size,Brush color,bool bold=false){
   return At(UI.T(content,size,color,bold),x,y);
  }
  protected Button ActionButton(string name,string label,Action click,double x,double width,bool primary=false){
   var button=UI.Label(label,click,width,42,primary);
   AutomationProperties.SetAutomationId(button,name);
   return At(button,x,374);
  }
  protected void Header(string section){
   root=new Canvas{Width=W,Height=H,Background=Brushes.Transparent};
   At(new Glass("surface",16){Width=W,Height=H},0,0);
   At(UI.Icon("prism",24,Theme.Text),34,27);
   Text("P R I S M",68,29,14,Theme.Text,true);
   Text(section,159,30,13,Theme.Muted);
   var close=At(UI.Symbol("close","关闭",Close,36,36,19),W-60,20);
   AutomationProperties.SetAutomationId(close,"CloseSheet");
   root.MouseLeftButtonDown+=(s,e)=>{
    if(e.GetPosition(root).Y<66&&!e.Handled&&e.LeftButton==MouseButtonState.Pressed){
     try{DragMove();}catch(InvalidOperationException){}
    }
   };
   Content=new Viewbox{Child=root,Stretch=Stretch.Uniform};
  }
  protected void Divider(){At(new Border{Height=1,Width=W-72,Background=Theme.Line},36,353);}
 }

 internal sealed class FirstRun : SetupSheet {
  readonly string block;
  readonly bool preview;
  readonly Func<bool,bool> save;
  readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background);
  readonly Stopwatch clock=Stopwatch.StartNew();
  int active=2;
  Glass rail;
  Border sample;
  TextBlock status;
  readonly bool[] tones=new bool[Art.Palettes.Length];
  internal bool Accepted {get;private set;}
  internal FirstRun(bool previewOnly=false,string unavailable=null,Func<bool,bool> commit=null)
    : base("Prism IV Desktop · 预览"){
   block=unavailable;preview=previewOnly||block!=null;save=commit??Choose;
   for(int i=0;i<tones.Length;i++)tones[i]=Art.Palettes[i][2]=="night";
   tones[Theme.Index]=Theme.Dark;
   timer.Interval=TimeSpan.FromMilliseconds(40);
   timer.Tick+=(s,e)=>{
    if(!IsActive||!Theme.Animate||WindowState==WindowState.Minimized){timer.Stop();return;}
    var p=Mouse.GetPosition(sample);
    rail.SetTime(clock.Elapsed.TotalSeconds,sample.IsMouseOver?Math.Max(0,p.X/sample.Width):-1);
   };
   Activated+=(s,e)=>StartLight();
   Deactivated+=(s,e)=>timer.Stop();
   Closed+=(s,e)=>timer.Stop();
   StateChanged+=(s,e)=>StartLight();
   PreviewKeyDown+=(s,e)=>{
    if(Keyboard.Modifiers!=ModifierKeys.None)return;
    if(e.Key==Key.Left||e.Key==Key.Right){e.Handled=true;Cycle(e.Key==Key.Left?-1:1);}
   };
   RenderPage();
  }
  void StartLight(){
   if(IsActive&&Theme.Animate&&WindowState!=WindowState.Minimized)timer.Start();
  }
  internal static bool Choose(bool dock){
   // No optional integrations on first launch. Users can enable each later.
   if(!Theme.PublicFolder(Theme.SettingsPath))return false;
   Theme.Configured=true;Theme.ReplaceBar=dock;Theme.Avoid=3;
   Theme.OuterEdges=0;Theme.DesktopOutline=false;Theme.WinE=false;
   Theme.CanSave=true;Theme.Save();
   if(Theme.CanSave)return true;
   Theme.Configured=false;return false;
  }
  void StartDesktop(bool dock){
   if(preview)return;
   if(!save(dock)){
    status.Text="无法保存。请把程序解压到可写的本地文件夹后重试。";
    status.Foreground=Theme.B(Theme.Hex(Theme.Dark?"FFC383":"95440E"));return;
   }
   Accepted=true;Close();
  }
  void Cycle(int delta){
   var focus=Keyboard.FocusedElement as FrameworkElement;
   string id=focus==null?"":AutomationProperties.GetAutomationId(focus);
   int pos=(Theme.Index+delta+Art.Palettes.Length)%Art.Palettes.Length;
   if(delta==0)tones[pos]=!Theme.Dark;
   Theme.Use(pos);Theme.Dark=tones[pos];RenderPage();
   foreach(UIElement el in root.Children)
    if(el is Button b&&id!=""&&AutomationProperties.GetAutomationId(b)==id){b.Focus();break;}
  }
  void RenderPage(){
   Header("2.3.0  /  BETA 1");
   Text(preview?"预览 Prism Dock":"选择你的桌面",36,76,26,Theme.Text,true);
   Text(preview?"试试不同配色和光带。预览不会改动系统设置。":
        "启用 Dock 后将隐藏主屏任务栏。退出 Prism 时，Windows 任务栏会恢复。",36,119,14,Theme.Muted);
   int i=Theme.Index;
   // Render the actual Dock material. Only the sample buttons are illustrative.
   var stage=new Canvas{Width=624,Height=116};
   var wash=new LinearGradientBrush(Theme.Blend(Theme.Base,Theme.Sea,.24),Theme.Blend(Theme.Base,Theme.Sun,.22),16);
   wash.GradientStops.Add(new GradientStop(Theme.Blend(Theme.Base,Theme.Sky,.15),.52));
   sample=At(new Border{Width=624,Height=116,CornerRadius=new CornerRadius(14),Background=wash,Child=stage},36,157);
   void Add(FrameworkElement item,double left,double top){
    item.IsHitTestVisible=false;Canvas.SetLeft(item,left);Canvas.SetTop(item,top);stage.Children.Add(item);
   }
   rail=new Glass("dock",32){Width=562,Height=64};
   Add(rail,31,26);Add(new Glass("thumb",14){Width=46,Height=46},31+48+52*active-23,35);
   string[] icons={"files","grid","search","overview","globe","notes","music","mail","sliders","trash"};
   for(int index=0;index<icons.Length;index++){
    double x=31+48+52*index;
    Add(UI.Icon(icons[index],23,Theme.Text),x-11.5,46.5);
   }
   void Select(double x){
    int key=(int)Math.Round((x-79)/52);
    if(key<0||key>=icons.Length||key==active)return;
    active=key;Canvas.SetLeft(stage.Children[1],56+active*52);
   }
   sample.MouseMove+=(s,e)=>Select(e.GetPosition(sample).X);
   sample.MouseLeftButtonDown+=(s,e)=>Select(e.GetPosition(sample).X);
   var back=At(UI.Symbol("left","上一套配色",()=>Cycle(-1),36,38,17),28,287);
   AutomationProperties.SetAutomationId(back,"PreviousPalette");
   var next=At(UI.Symbol("right","下一套配色",()=>Cycle(1),36,38,17),211,287);
   AutomationProperties.SetAutomationId(next,"NextPalette");
   At(UI.Orb(15),73,299);
   var title=Text(Art.Palettes[i][0],98,295,15,Theme.Text,true);title.Width=110;
   AutomationProperties.SetLiveSetting(title,AutomationLiveSetting.Polite);
   Text((i+1).ToString("D2")+"  /  "+Art.Palettes.Length,261,297,13,Theme.Muted);
   var night=At(UI.Btn(UI.Row(UI.Icon(Theme.Dark?"sun":"moon",18,Theme.Text),UI.Gap(UI.T(Theme.Dark?"切换浅色":"切换深色"),8)),
      "切换明暗",()=>Cycle(0),110,38),557,287);
   AutomationProperties.SetAutomationId(night,"SwitchTone");
   Divider();
   status=Text(block??(preview?"使用左右方向键切换配色，按 Esc 关闭。":"登录自启、文件关联与联动默认关闭。"),36,385,13,Theme.Muted);
   status.Width=preview?490:285;
   status.TextWrapping=TextWrapping.Wrap;
   status.MaxHeight=42;
   AutomationProperties.SetLiveSetting(status,AutomationLiveSetting.Polite);
   if(preview)ActionButton("DismissPreview","关闭预览",Close,540,120,true);
   else{
    ActionButton("UseNative","保留系统任务栏",()=>StartDesktop(false),344,146);
    ActionButton("UseDock","启用 Prism Dock",()=>StartDesktop(true),501,159,true);
   }
  }
 }
}
