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
  protected const double W=696;
  protected readonly double H;
  protected Theme.Paint ink;
  protected Canvas root;
  protected SetupSheet(string title,double height=444){
   H=height;ink=Theme.Ink;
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
   var button=UI.Label(label,click,width,42,primary,ink);
   AutomationProperties.SetAutomationId(button,name);
   return At(button,x,H-70);
  }
  protected void Header(string section,double radius=16){
   root=new Canvas{Width=W,Height=H,Background=Brushes.Transparent};
   At(new Glass("surface",radius,ink){Width=W,Height=H},0,0);
   At(UI.Icon("prism",24,ink.Text,ink),34,27);
   Text("P R I S M",68,29,14,ink.Text,true);
   Text(section,159,30,13,ink.Muted);
   var close=At(UI.Symbol("close","关闭",Close,36,36,19,ink),W-60,20);
   AutomationProperties.SetAutomationId(close,"CloseSheet");
   root.MouseLeftButtonDown+=(s,e)=>{
    if(e.GetPosition(root).Y<66&&!e.Handled&&e.LeftButton==MouseButtonState.Pressed){
     try{DragMove();}catch(InvalidOperationException){}
    }
   };
   Content=new Viewbox{Child=root,Stretch=Stretch.Uniform};
  }
  protected void Divider(){At(new Border{Height=1,Width=W-72,Background=ink.Line},36,H-91);}
 }

 internal sealed class FirstRun : SetupSheet {
  readonly string block;
  readonly bool preview,reapply,sync;
  readonly Func<DesktopPreset,bool> save;
  readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background);
  readonly Stopwatch clock=Stopwatch.StartNew();
  readonly bool[] tones=new bool[Art.Palettes.Length];
  readonly string[] titles={"轻量模式","Prism 推荐","完整桌面"};
  int active=2;
  Glass rail;
  Border sample;
  Brush backdrop;
  TextBlock status;
  internal DesktopPreset Choice {get;private set;}
  internal bool Accepted {get;private set;}
  internal bool Playing=>timer.IsEnabled;

  internal FirstRun(bool previewOnly=false,string unavailable=null,Func<DesktopPreset,bool> commit=null,
                      bool existing=false,bool linked=false)
    : base("Prism IV Desktop · 预览",536){
   block=unavailable;preview=previewOnly||block!=null;
   reapply=existing;sync=linked;
   save=commit??(preset=>preset.Save(reapply));
   Choice=new DesktopPreset();
   for(int i=0;i<tones.Length;i++)tones[i]=Art.Palettes[i][2]=="night";
   tones[Choice.Ink.Palette]=Choice.Ink.Night;
   timer.Interval=TimeSpan.FromMilliseconds(40);
   timer.Tick+=(s,e)=>{
    if(!CanPlay){timer.Stop();return;}
    var x=Mouse.GetPosition(rail).X;
    rail.SetTime(clock.Elapsed.TotalSeconds,sample.IsMouseOver?Math.Max(0,x/rail.Width):-1);
   };
   Activated+=(s,e)=>UpdateLight();
   Deactivated+=(s,e)=>timer.Stop();
   Closed+=(s,e)=>timer.Stop();
   StateChanged+=(s,e)=>UpdateLight();
   PreviewKeyDown+=(s,e)=>{
    if(Keyboard.Modifiers!=ModifierKeys.None)return;
    int step=e.Key==Key.Left?-1:e.Key==Key.Right?1:0;
    if(Keyboard.FocusedElement is RadioButton){
     if(e.Key==Key.Up)step=-1;
     if(e.Key==Key.Down)step=1;
     if(step!=0){e.Handled=true;SelectMode((PresetMode)(((int)Choice.Mode+step+titles.Length)%titles.Length));}
    }else if(step!=0){e.Handled=true;Cycle(step);}
   };
   RenderPage();
  }
  bool CanPlay=>rail!=null&&IsActive&&Theme.Animate&&WindowState!=WindowState.Minimized;
  void UpdateLight(){
   if(CanPlay)timer.Start();else timer.Stop();
  }
  void StartDesktop(){
   if(preview||Accepted)return;
   if(!save(Choice)){
    status.Text="无法保存。请检查目录是否可写，或换到空目录后重试。";
    status.Foreground=Theme.B(Theme.Hex(ink.Night?"FFC383":"95440E"));return;
   }
   Accepted=true;Close();
  }
  internal void SelectMode(PresetMode mode){
   if(Choice.Mode==mode)return;
   Choice=new DesktopPreset(mode,ink.Palette,ink.Night);
   RenderPage("Mode"+mode);
  }
  void Cycle(int delta){
   var focus=Keyboard.FocusedElement as FrameworkElement;
   string id=focus==null?"":AutomationProperties.GetAutomationId(focus);
   int pos=(ink.Palette+delta+tones.Length)%tones.Length;
   if(delta==0)tones[pos]=!ink.Night;
   Choice=new DesktopPreset(Choice.Mode,pos,tones[pos]);RenderPage(id);
  }
  void Modes(){
   At(new Border{Background=ink.Hover,CornerRadius=new CornerRadius(15),Width=624,Height=48},36,122);
   for(int i=0;i<titles.Length;i++){
    var mode=(PresetMode)i;
    bool selected=Choice.Mode==mode;
    var text=UI.T(titles[i],15,ink.Text,selected);
    var button=new RadioButton{
     Width=205,Height=40,IsChecked=selected,IsTabStop=selected,Cursor=Cursors.Hand,
     Background=selected?ink.Select:Brushes.Transparent,BorderBrush=selected?ink.Rim:Brushes.Transparent,
     BorderThickness=new Thickness(selected?.9:0),Template=UI.ButtonTemplate(11,typeof(RadioButton),ink),
     HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
     Content=selected?(UIElement)UI.Row(UI.Icon("check",16,ink.Text,ink),UI.Gap(text,7)):text
    };
    AutomationProperties.SetName(button,titles[i]);
    AutomationProperties.SetAutomationId(button,"Mode"+mode);
    AutomationProperties.SetHelpText(button,"用方向键选择预设，确认前不会应用。");
    button.MouseEnter+=(s,e)=>{if(!selected)button.Background=ink.Hover;};
    button.MouseLeave+=(s,e)=>{if(!selected)button.Background=Brushes.Transparent;};
    button.Checked+=(s,e)=>SelectMode(mode);
    button.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;SelectMode(mode);}};
    At(button,40+205.5*i,126);
   }
  }
  void Palette(){
   const int y=332;
   var back=At(UI.Symbol("left","上一套配色",()=>Cycle(-1),36,38,17,ink),28,y);
   AutomationProperties.SetAutomationId(back,"PreviousPalette");
   var next=At(UI.Symbol("right","下一套配色",()=>Cycle(1),36,38,17,ink),199,y);
   AutomationProperties.SetAutomationId(next,"NextPalette");
   At(new System.Windows.Shapes.Ellipse{Width=15,Height=15,Fill=new LinearGradientBrush(ink.Sea,ink.Sun,28),
       Stroke=Theme.B(Colors.White,.7),StrokeThickness=1},73,y+12);
   var title=Text(Art.Palettes[ink.Palette][0],98,y+8,15,ink.Text,true);title.Width=99;
   AutomationProperties.SetLiveSetting(title,AutomationLiveSetting.Polite);
   Text((ink.Palette+1).ToString("D2")+"  /  "+tones.Length,244,y+10,13,ink.Muted);
   var values=Text(Choice.Dock?"90% Dock   ·   10 px   ·   浓雾":"10 px   ·   均衡   ·   静态",317,y+10,13,ink.Muted);
   values.Width=216;values.TextAlignment=TextAlignment.Right;
   var night=At(UI.Btn(UI.Row(UI.Icon(ink.Night?"sun":"moon",18,ink.Text,ink),
       UI.Gap(UI.T(ink.Night?"切换浅色":"切换深色",14,ink.Text),8)),
       "切换明暗",()=>Cycle(0),110,38,palette:ink),557,y);
   AutomationProperties.SetAutomationId(night,"SwitchTone");
   AutomationProperties.SetHelpText(night,ink.Night?"切换浅色":"切换深色");
  }
  void RenderPage(string focus=null){
   timer.Stop();
   if(backdrop==null||ink.Palette!=Choice.Ink.Palette||ink.Night!=Choice.Ink.Night)backdrop=Studio(Choice.Ink);
   ink=Choice.Ink;
   Header("2.3.0  /  BETA 2",Choice.Radius);
   Text(preview?"预览桌面效果":reapply?"切换桌面预设":"选择桌面预设",36,67,26,ink.Text,true);
   Modes();PreviewStage();Palette();
   bool light=!Choice.Dock,full=Choice.Mode==PresetMode.Complete;
   string lead=light?"保留 Windows 任务栏与窗口外沿，使用 Prism 控制中心和文件管理器。":
     "Dock 替换主屏任务栏，窗口最大化时贴边隐藏。退出 Prism 即恢复任务栏。";
   var line=Text(lead,36,385,14,ink.Text);
   AutomationProperties.SetLiveSetting(line,AutomationLiveSetting.Polite);
   Text(light?"暂停装饰动效，不绘制桌面选中描边。":
        full?"沿用推荐外观，接着逐项设置文件管理器、登录启动与系统联动。":
        "使用双色图标和漏斗动效，为桌面选中项描边，兼容窗口跟随圆角。",36,411,14,ink.Muted);
   Divider();
   string note=preview?"仅预览，不会更改设置。按 Esc 退出。":
     reapply?(sync?"重设外观与 Dock，并同步已连接的面板。\n文件关联和登录项保持不变。":
        "重设外观与 Dock，保留文件关联、登录项和联动设置。"):
     "文件关联、Win+E、登录启动和系统联动需单独开启。";
   status=Text(block??note,36,H-70,13,ink.Muted);
   status.Width=preview?485:417;status.MaxHeight=42;
   status.TextWrapping=TextWrapping.Wrap;
   status.Measure(new Size(status.Width,double.PositiveInfinity));
   Canvas.SetTop(status,H-49-Math.Max(20,status.DesiredSize.Height)*.5);
   AutomationProperties.SetLiveSetting(status,AutomationLiveSetting.Polite);
   if(preview)ActionButton("DismissPreview","关闭预览",Close,540,120,true);
   else ActionButton("ApplyPreset",light?(reapply?"应用轻量模式":"保留系统任务栏"):
        full?(reapply?"应用并继续设置":"启用并继续设置"):(reapply?"应用推荐预设":"启用 Prism Dock"),
        StartDesktop,476,184,true);
   UpdateLight();
   if(string.IsNullOrEmpty(focus))return;
   UpdateLayout();
   foreach(UIElement el in root.Children)
    if(el is Control b&&AutomationProperties.GetAutomationId(b)==focus){b.Focus();break;}
  }
  // A small, local light field behind the sample only. It is static between
  // palette changes. Neither the real wallpaper nor an application is sampled.
  internal static Brush Studio(Theme.Paint ink,int width=1024,int height=220){
   var pixels=new int[width*height];
   double Glow(double d)=>1/(1+d*d);
   int Channel(double v)=>v<0?0:v>255?255:(int)(v+.5);
   double shade=ink.Night?1:-1;
   for(int x=0;x<width;x++){
    double u=x/(double)width;
    double a=.52-.46*Math.Sin(4.75*u-1.07)-.29*u;
    double b=.84+.25*Math.Sin(4.48*u+.19)-.21*u;
    double c=.62+.39*Math.Sin(3.71*u+2.8);
    var dye=Theme.Blend(ink.Sea,ink.Sun,u*u*(3-2*u));
    var body=Theme.Blend(ink.Base,dye,ink.Night?.105:.23);
    var peak=Theme.Blend(dye,ink.Night?Colors.White:Theme.Hex("222b44"),ink.Night?.23:.47);
    for(int y=0;y<height;y++){
     double v=y/(double)height;
     double p=v-a,q=v-b,r=v-c;
     double l=.13*Glow((p-.33)*3.8)
       +(.48-.20*u)*Glow(p*(p<0?5:17))+.20*Glow(p*108)
       +(.10+.39*u)*Glow(q*(q>0?4:16))+.22*Glow((q+.012)*70)
       +.15*Glow(r*(r<0?6:33))+.07*Glow(r*122);
     double mix=l*(ink.Night?1:.80);
     double spark=shade*(27*Glow((p+.008)*185)+16*Glow((q+.016)*150));
     int red=Channel(body.R+(peak.R-body.R)*mix+spark);
     int green=Channel(body.G+(peak.G-body.G)*mix+spark);
     int blue=Channel(body.B+(peak.B-body.B)*mix+spark);
     pixels[y*width+x]=unchecked((int)0xff000000)|(red<<16)|(green<<8)|blue;
    }
   }
   var texture=System.Windows.Media.Imaging.BitmapSource.Create(width,height,96,96,
     PixelFormats.Pbgra32,null,pixels,4*width);
   texture.Freeze();var brush=new ImageBrush(texture);brush.Freeze();return brush;
  }
  void PreviewStage(){
   rail=null;
   var stage=new Canvas{Width=624,Height=134,Clip=new RectangleGeometry(new Rect(0,0,624,134),12,12)};
   sample=At(new Border{Width=624,Height=134,CornerRadius=new CornerRadius(12),Background=backdrop,Child=stage},36,188);
   AutomationProperties.SetName(sample,Choice.Dock?"Prism Dock 材质预览":"原生任务栏示意");
   void Add(FrameworkElement item,double left,double top){
    item.IsHitTestVisible=false;Canvas.SetLeft(item,left);Canvas.SetTop(item,top);stage.Children.Add(item);
   }
   if(!Choice.Dock){
    Add(new Border{Width=624,Height=48,Background=Theme.B(ink.Night?Theme.Hex("202126"):Theme.Hex("eef1f7"),.96)},0,86);
    string[] system={"grid","search","overview","files","globe","notes","mail"};
    for(int i=0;i<system.Length;i++)Add(UI.Icon(system[i],21,ink.Text,ink),175+i*42,99);
    Add(UI.Icon("wifi",16,ink.Text,ink),516,102);
    Add(UI.Icon("sound",16,ink.Text,ink),538,102);
    Add(UI.T("10:24",13,ink.Text,true),564,100);
    return;
   }
   // Same drawing code as the working Dock, with a fixed set of original icons.
   double height=72*Choice.Scale/100d;
   rail=new Glass("dock",height/2,ink){Width=570,Height=height};
   Add(rail,27,67-height/2);
   var lens=new Glass("thumb",13,ink){Width=44,Height=44};
   string[] icons={"files","grid","search","overview","globe","notes","music","prism","up","desktop","trash"};
   const int first=67,pitch=40;
   Add(lens,first+active*pitch-22,45);
   for(int i=0;i<icons.Length;i++)Add(UI.Icon(icons[i],22,ink.Text,ink),first+pitch*i-11,56);
   Add(new Border{Width=1,Height=21,Background=ink.Line},493,56.5);
   Add(UI.Icon("wifi",17,ink.Text,ink),511,58.5);Add(UI.Icon("sliders",17,ink.Text,ink),536,58.5);
   Add(UI.Icon("bell",17,ink.Text,ink),561,58.5);
   void Select(double x){
    int key=(int)Math.Round((x-first)/pitch);
    if(key<0||key>=icons.Length||key==active)return;
    active=key;Canvas.SetLeft(lens,first+active*pitch-22);
   }
   sample.MouseMove+=(s,e)=>Select(e.GetPosition(sample).X);
   sample.MouseLeftButtonDown+=(s,e)=>Select(e.GetPosition(sample).X);
  }
 }
}
