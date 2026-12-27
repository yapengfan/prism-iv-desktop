using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;

namespace Prism {
 internal sealed partial class Board : Window {
  readonly Host host;
  public int Tab {get;private set;}
  TextBox filter;
  TextBlock count;
  StackPanel rows;
  TaskItem first;
  LinkPanel links;
  LoginPanel login;
  readonly LoginShortcut loginSource;
  internal const int PresetsTab=5;
  static readonly string[] Sections={"窗口总览","系统入口","材质与外观","系统联动","任务栏模式","桌面预设"};
  public Board(Host app,LoginShortcut startup=null){
   loginSource=startup;
   Activated+=(o,e)=>login?.Reload();
   host=app;WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
   Title="Prism · 控制中心";ResizeMode=ResizeMode.NoResize;
   WindowStartupLocation=WindowStartupLocation.CenterScreen;
   double s=Math.Min(1,Math.Min((Platform.Area.Width-38)/846,(Platform.Area.Height-42)/548));
   Width=Math.Round(846*s);Height=Math.Round(548*s);
   host.Link.Changed+=LinkChanged;
   Closed+=(o,e)=>{host.Link.Changed-=LinkChanged;links=null;login=null;};
   PreviewKeyDown+=(o,e)=>{
     if(e.Key==Key.Escape){if(links?.CancelRestore()!=true)Close();e.Handled=true;}
     else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.F){ShowTab(0);e.Handled=true;}
     else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key>=Key.D1&&e.Key<=Key.D6){ShowTab((int)e.Key-(int)Key.D1);e.Handled=true;}
   };
  }
  void LinkChanged(){
   if(Dispatcher.HasShutdownStarted)return;
   if(!Dispatcher.CheckAccess()){Dispatcher.BeginInvoke(new Action(LinkChanged));return;}
   links?.RefreshStatus();RefreshGuideStatus();
  }
  public void ShowTab(int t){
   Tab=t;
   var root=new Canvas{Width=846,Height=548,Background=Brushes.Transparent};
   void at(UIElement el,double x,double y){Canvas.SetLeft(el,x);Canvas.SetTop(el,y);root.Children.Add(el);}
   at(new Glass("surface",Theme.Radius){Width=846,Height=548},0,0);
   var head=UI.Row(UI.Icon("prism",25,Theme.Text),UI.Gap(UI.T("P R I S M",14,null,true),10));
   at(head,30,30);

   var seg=UI.Row();
   for(int i=0;i<Sections.Length;i++){
    int code=i;var choice=UI.Label(Sections[i],()=>ShowTab(code),82,36,i==t);
    choice.ToolTip=Sections[i]+"   Ctrl + "+(i+1);
    seg.Children.Add(choice);
   }
   at(new Border{Background=Theme.Hover,CornerRadius=new CornerRadius(16),Padding=new Thickness(4),Child=seg},174,19);
   at(UI.Symbol("recovery","恢复 Windows",host.OpenRecovery,38,38,19),686,22);
   at(UI.Symbol("quit","退出 Prism",()=>host.Quit(),38,38,20),731,22);
   at(UI.Symbol("close","关闭控制中心",Close,38,38,20),781,22);
   root.MouseLeftButtonDown+=(s,e)=>{if(e.GetPosition(root).Y<76&&!e.Handled&&e.LeftButton==MouseButtonState.Pressed){try{DragMove();}catch(InvalidOperationException){}}};
   rows=null;filter=null;count=null;first=null;links=null;login=null;guideStatus=null;
   FrameworkElement body;
   if(t==PresetsTab)body=PresetPanel();
   else if(t==4)body=TaskbarPanel();
   else if(t==3)body=links=new LinkPanel(host.Link,()=>ShowTab(2));
   else if(t==2){
    var appearance=(Grid)Appearance.Build(()=>{host.Apply();ShowTab(2);});
    AddMotionOptions(appearance);body=appearance;
   }
   else if(t==1)body=SystemPanel();
   else body=WindowPanel();
   at(body,t==1?27:28,88);
   Content=new Viewbox{Child=root,Stretch=Stretch.Uniform};
   if(filter!=null)Dispatcher.BeginInvoke(new Action(()=>{if(IsVisible&&filter!=null)filter.Focus();}));
  }
  void AddMotionOptions(Grid appearance){
   // Keep the two switch columns and the preview clear at 125% Dock scale.
   void Place(Button b,double x,int row){
    b.HorizontalAlignment=HorizontalAlignment.Left;b.VerticalAlignment=VerticalAlignment.Top;
    b.Width=214;b.Height=38;b.Margin=new Thickness(x,314+row*38,0,0);
   }
   foreach(var b in appearance.Children.OfType<Button>().Where(b=>b.Margin.Top>=301))
    Place(b,b.Margin.Left,b.Margin.Top<340?0:b.Margin.Top>380?2:1);

   const string title="窗口回收动效";
   var funnel=UI.Btn(null,title,null,214,38,10);
   void Refresh(bool changed=false){
    bool on=Theme.FunnelEnabled;
    var track=Glass.Switch(on,changed);
    var label=UI.Gap(UI.T(title,14),9);label.Width=124;
    funnel.Content=UI.Row(UI.Icon("download",21,Theme.Muted),label,track);
    AutomationProperties.SetName(funnel,title+(on?"，已开启":"，已关闭"));
   }
   string help=Theme.Motion?"从 Dock 最小化时，窗口沿曲线收进图标。部分窗口会使用系统默认动画。":"请先开启流光动效。";
   AutomationProperties.SetHelpText(funnel,help);funnel.ToolTip=help;
   ToolTipService.SetShowOnDisabled(funnel,true);
   funnel.IsEnabled=Theme.Motion;funnel.Opacity=Theme.Motion?1:.50;
   funnel.Click+=(o,e)=>{
     Theme.FunnelEnabled=!Theme.FunnelEnabled;
     Refresh(true);
     bool writable=Theme.CanSave;Theme.Save();
     if(writable&&!Theme.CanSave)host.Message("当前目录不可写，本次调整仅在运行期间有效。");
   };
   Refresh();Place(funnel,304,2);appearance.Children.Add(funnel);
   var link=UI.Symbol("layers","打开系统联动",()=>ShowTab(3),36,36,19);
   link.ToolTip="系统联动   Ctrl + 4";link.VerticalAlignment=VerticalAlignment.Top;
   link.HorizontalAlignment=HorizontalAlignment.Left;link.Margin=new Thickness(742,25,0,0);appearance.Children.Add(link);
  }
  public void RefreshTasks(){
   if(rows==null)return;
   var text=filter.Text.Trim();
   var match=host.Tasks.Where(i=>i.Title.IndexOf(text,StringComparison.CurrentCultureIgnoreCase)>=0||i.App.IndexOf(text,StringComparison.CurrentCultureIgnoreCase)>=0||i.Key.IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0).ToList();
   first=match.FirstOrDefault();
   rows.Children.Clear();count.Text=match.Count+" 个窗口";
   foreach(var item in match)rows.Children.Add(host.Dock.WindowRow(item,true));
   if(first==null)rows.Children.Add(UI.Gap(UI.T(text.Length==0?"没有可切换的窗口":"没有匹配的窗口",15,Theme.Muted),14,32));
  }
  FrameworkElement WindowPanel(){
   var root=new Grid{Width=790,Height=428};
   filter=new TextBox{Background=Brushes.Transparent,Foreground=Theme.Text,CaretBrush=Theme.Text,BorderThickness=new Thickness(0),
    FontFamily=UI.Font,FontSize=16,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(3,0,3,0)};
   System.Windows.Automation.AutomationProperties.SetName(filter,"搜索已打开的窗口");
   count=UI.T("",13,Theme.Muted);
   var holder=new Grid();
   var hint=UI.Gap(UI.T("搜索已打开的窗口",15,Theme.Muted),6);hint.IsHitTestVisible=false;
   holder.Children.Add(hint);holder.Children.Add(filter);
   var line=new DockPanel();
   var mark=UI.Gap(UI.Icon("search",22,Theme.Muted),15,0,7);DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);
   DockPanel.SetDock(count,Dock.Right);line.Children.Add(UI.Gap(count,12,0,16));line.Children.Add(holder);
   root.Children.Add(new Border{Height=48,VerticalAlignment=VerticalAlignment.Top,Child=line,Background=Theme.Hover,CornerRadius=new CornerRadius(16)});
   rows=UI.Col();
   var scroll=new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,57,0,40)};
   root.Children.Add(scroll);
   var bottom=new DockPanel{VerticalAlignment=VerticalAlignment.Bottom};
   var win=UI.Label("Windows 任务视图",()=>host.Launch("task"),154);
   win.Background=Theme.Hover;DockPanel.SetDock(win,Dock.Right);bottom.Children.Add(win);
   bottom.Children.Add(UI.Gap(UI.T("Enter 切换到首个结果　　Esc 关闭总览",13,Theme.Muted),12));root.Children.Add(bottom);
   filter.TextChanged+=(o,e)=>{hint.Visibility=filter.Text.Length>0?Visibility.Collapsed:Visibility.Visible;RefreshTasks();scroll.ScrollToHome();};
   filter.KeyDown+=(o,e)=>{if(e.Key==Key.Enter&&first!=null){host.Do(first,"switch");e.Handled=true;}};
   RefreshTasks();return root;
  }
  FrameworkElement TaskbarPanel(){
   var c=new Canvas{Width=790,Height=428};
   void at(UIElement el,double x,double y){Canvas.SetLeft(el,x);Canvas.SetTop(el,y);c.Children.Add(el);}
   at(UI.T("主屏幕任务栏",21,Theme.Text,true),15,9);
   string state=host.BarError??(host.Replaced?"Prism Dock 已接管主屏幕下缘":Theme.ReplaceBar?"等待接管主屏幕下缘":host.Link.Enabled?"原生任务栏 · 保留 Windows 固定项与窗口菜单":"正在使用 Windows 任务栏");
   at(UI.T(state,14,Theme.Muted),16,49);
   if(Theme.ReplaceBar){
     var recent=UI.Label(host.Order.ShowRecent?"最近使用 · 开":"最近使用 · 关",
       ()=>host.Arrange(host.Order.ToggleRecent()),112,36,host.Order.ShowRecent);
     recent.ToolTip="只记住本次运行中切换过的应用。关闭后清空，最多显示三个。";at(recent,422,10);
     if(host.Order.Customized){
       var order=UI.Label(host.Order.Follow?"用自定排列":"跟随 Windows",()=>host.Arrange(host.Order.FollowWindows(!host.Order.Follow)),127,36);
       order.ToolTip="切换排列方式，不改动 Windows 固定项";at(order,286,10);
     }
   }
   var group=UI.Row(UI.Label("Prism Dock",()=>host.ChooseBar(true),113,36,Theme.ReplaceBar),
       UI.Label("原生任务栏",()=>host.ChooseBar(false),103,36,!Theme.ReplaceBar));
   at(new Border{Background=Theme.Hover,CornerRadius=new CornerRadius(14),Child=group,Padding=new Thickness(4)},547,6);
   var sample=new Canvas{Width=760,Height=134,Clip=new RectangleGeometry(new Rect(0,0,760,134),13,13)};
   var wash=new LinearGradientBrush(Theme.Blend(Theme.Base,Theme.Sea,.21),Theme.Blend(Theme.Base,Theme.Sun,.21),23);
   wash.GradientStops.Add(new GradientStop(Theme.Blend(Theme.Base,Theme.Sky,.045),.54));
   sample.Background=wash;at(sample,15,82);
   void draw(FrameworkElement obj,double x,double y){Canvas.SetLeft(obj,x);Canvas.SetTop(obj,y);sample.Children.Add(obj);}
   var preview=new Canvas{Width=760,Height=134,IsHitTestVisible=false};
   void PreviewIcons(){
      preview.Children.Clear();
      string[] icons={"files","grid","search","overview","globe","notes","prism","up","desktop","trash"};
      for(int i=0;i<icons.Length;i++){
       var pin=i>=4&&i<=5?host.Pins.ElementAtOrDefault(i-4):null;
       var art=Shelf.DockGlyph(pin==null?icons[i]:pin.Glyph,pin?.Key,pin?.Title,25.5);
       if(Shelf.UsesAppArt(pin,null))art=DockArt.Create(pin,null,art,30*Shelf.IconScale);
       Canvas.SetLeft(art,(Theme.DockStatus?71+46*i:134+54*i)-art.Width/2);
       Canvas.SetTop(art,67-art.Height/2);
       preview.Children.Add(art);
      }
      if(Theme.DockStatus){
       var row=UI.Row(new Border{Width=1,Height=22,Background=Theme.Line});
       foreach(var id in new[]{Theme.Dark?"sun":"moon","wifi","sliders","bell"})
         row.Children.Add(UI.Gap(UI.Icon(id,17*Shelf.IconScale,Theme.Text),13));
       row.Children.Add(UI.Gap(UI.T(DateTime.Now.ToString("HH:mm"),14,Theme.Text,true),13));
       row.Height=42;Canvas.SetLeft(row,511);Canvas.SetTop(row,46);preview.Children.Add(row);
      }
   }
   if(Theme.ReplaceBar){
      draw(new Glass("dock",34){Width=Theme.DockStatus?706:577,Height=68},Theme.DockStatus?27:91,33);
      draw(new Glass("thumb",14){Width=46,Height=46},Theme.DockStatus?48:111,44);
      draw(preview,0,0);PreviewIcons();
   }else{
      draw(new Glass("bar",23){Width=438,Height=46},161,66);
      draw(new Glass("bar",20){Width=121,Height=46},624,66);
      string[] icons={"grid","search","overview","files","globe","terminal","music","mail","camera"};
      for(int i=0;i<icons.Length;i++)draw(UI.Icon(icons[i],21,Theme.Text),185+46*i,78);
      draw(UI.Icon("wifi",19,Theme.Text),637,79);draw(UI.Icon("sound",19,Theme.Text),663,79);draw(UI.T(DateTime.Now.ToString("HH:mm"),13),696,80);
   }
   at(UI.T("Dock 图标大小",15,Theme.Text,true),16,232);
   at(UI.T(Theme.ReplaceBar?"拖动固定图标调整顺序，右键可固定或移除应用。":"切换到 Prism Dock 后可调整图标大小。",13,Theme.Muted),16,257);
   var value=UI.T("",14,Theme.Text,true);
   value.Width=64;value.TextAlignment=TextAlignment.Center;
   Button less=null,more=null,reset=null;
   Button step(string symbol,string label,int amount){
     var b=UI.Btn(UI.T(symbol,20),label,()=>Change(Theme.DockIconSize+amount),37,34,9);
     b.ToolTip=label;return b;
   }
   less=step("−","缩小 Dock 图标 5%",-5);
   more=step("+","放大 Dock 图标 5%",5);
   reset=UI.Label("重置",()=>Change(100),58,36);
   reset.ToolTip="重置为 100%";AutomationProperties.SetName(reset,"重置 Dock 图标为 100%");
   void UpdateSize(){
     value.Text=Theme.DockIconSize+"%";
     AutomationProperties.SetName(value,"Dock 图标大小 "+value.Text);
     void enable(Button b,bool allowed){b.IsEnabled=Theme.ReplaceBar&&allowed;b.Opacity=b.IsEnabled?1:.45;}
     enable(less,Theme.DockIconSize>80);enable(more,Theme.DockIconSize<125);enable(reset,Theme.DockIconSize!=100);
   }
   void Change(int percent){
     if(!Theme.ReplaceBar)return;
     Theme.DockIconSize=Math.Max(80,Math.Min(125,percent));
     UpdateSize();PreviewIcons();host.Dock.Update(true);
     if(Theme.CanSave){
       Theme.Save();
       if(!Theme.CanSave)host.Message("当前目录不可写，本次调整仅在运行期间有效。");
     }
   }
   UpdateSize();
   at(new Border{Background=Theme.Hover,CornerRadius=new CornerRadius(12),Padding=new Thickness(3),Child=UI.Row(less,value,more)},563,233);
   at(reset,716,235);
   at(new Border{Background=Theme.Line,Width=760,Height=1},15,285);
   at(UI.T("系统托盘",15,Theme.Text,true),16,300);
   at(UI.T(Theme.ReplaceBar?"点击 Dock 上箭头即可展开原生托盘，任务栏模式保持不变。":"系统托盘仍在屏幕右下角，点击箭头可展开隐藏的图标。",13,Theme.Muted),16,325);
   at(UI.Label("查看系统托盘",host.PeekTray,136,38),638,303);
   at(new Border{Background=Theme.Line,Width=760,Height=1},15,354);
   if(Theme.ReplaceBar){
     at(UI.T(Theme.Edge?"贴边隐藏":"所有应用的底部衔接",15,Theme.Text,true),16,369);
     at(UI.T(Theme.Edge?(host.LimitedSpace?"系统保留了部分工作区，Dock 仍可贴边唤出。":"桌面和普通窗口常显，前台窗口最大化时收起。"):
        "窗口贴到底边时，底色延伸到 Dock 下方。分屏时分别取色。",13,Theme.Muted),16,394);
     var mode=UI.Row();
     void choice(bool? enabled,string label){
       bool current=enabled.HasValue?!Theme.Edge&&Theme.BlendDock==enabled.Value:Theme.Edge;
       var b=UI.Label(label,()=>{
         if(current)return;
         if(!enabled.HasValue)Theme.Avoid=3;
         else{if(Theme.Edge)Theme.Avoid=2;Theme.BlendDock=enabled.Value;}
         host.Apply();ShowTab(4);
       },94,34,current);
       AutomationProperties.SetName(b,label+(current?"，已选中":""));
       b.ToolTip=!enabled.HasValue?"仅在前台窗口最大化时收起。在底边稍停或下推即可唤出。":
         enabled.Value?"保留 Dock 空间，按可见区段延伸底色。":"保留 Dock 空间，显示桌面壁纸。";
       mode.Children.Add(b);
     }
     choice(true,"延续底色");choice(false,"显示壁纸");choice(null,"贴边隐藏");
     at(new Border{Background=Theme.Hover,CornerRadius=new CornerRadius(13),Padding=new Thickness(4),Child=mode},484,372);
   }else{
     at(UI.T("用 Windows 任务栏固定和排序应用",15,Theme.Text,true),16,369);
     at(UI.T("Prism Dock 读取本机的固定顺序。切换模式不更改原有固定项。",13,Theme.Muted),16,394);
     at(UI.Label("暂时隐藏 Prism",host.Pause,145,38),625,372);
   }
   return c;
  }
  FrameworkElement SystemPanel(){
   var c=new Canvas{Width=792,Height=428};
   void at(UIElement e,double x,double y){Canvas.SetLeft(e,x);Canvas.SetTop(e,y);c.Children.Add(e);}
   login=new LoginPanel(loginSource??(host.IsPreview?null:LoginShortcut.Current()));
   at(login,0,0);
   const int pitch=46,heading=28;
   void group(int top,string label,string[][] data){
    at(UI.T(label,14,Theme.Muted,true),16,top);
    int rows=data.Length/4;
    var neutral=Theme.Dark?Colors.White:Theme.Hex("132039");
    at(new Border{Width=792,Height=rows*pitch,Background=Theme.B(neutral,Theme.Dark?.055:.05),CornerRadius=new CornerRadius(16)},0,top+heading);
    for(int j=1;j<rows;j++)at(new Border{Width=760,Height=1,Background=Theme.B(neutral,.075),IsHitTestVisible=false},16,top+heading+pitch*j);
    for(int i=0;i<data.Length;i++){
     string[] item=data[i];
     var icon=UI.Icon(item[1],20,Theme.Text);icon.Opacity=.78;
     var row=UI.Row(UI.Gap(icon,12,0,12),UI.T(item[0],14.5));
     var b=UI.Btn(row,item[0],()=>host.Launch(item[2]),190,pitch-4,12);
     b.MouseEnter+=(o,e)=>icon.Opacity=1;b.MouseLeave+=(o,e)=>icon.Opacity=.78;
     b.HorizontalContentAlignment=HorizontalAlignment.Left;
     at(b,4+198*(i%4),top+heading+2+(i/4)*pitch);
    }
   }
   group(75,"桌面与系统面板",new[]{
     new[]{"开始菜单","grid","start"},new[]{"系统搜索","search","search"},new[]{"任务视图","overview","task"},new[]{"显示桌面","desktop","desktop"},
     new[]{"快捷设置","sliders","quick"},new[]{"通知与日历","bell","notice"},new[]{"剪贴板设置","papers","clipboard"},new[]{"Prism 文件","files","explorer"}
   });
   group(211,"Windows 设置",new[]{
     new[]{"显示与缩放","desktop","display"},new[]{"声音","sound","sound"},new[]{"网络","wifi","net"},new[]{"蓝牙","link","bluetooth"},
     new[]{"个性化","palette","personal"},new[]{"任务栏","layers","taskbar"},new[]{"电源","power","power"},new[]{"多任务处理","overview","multitask"},
     new[]{"锁屏界面","moon","lock"},new[]{"辅助功能","star","access"},new[]{"存储","archive","storage"},new[]{"全部设置","sliders","settings"}
   });
   bool assigned=host.DefaultFiles;
   bool partial=!assigned&&host.SomeFileLinks;
   var note=UI.T(assigned?"此电脑与文件夹由 Prism 打开":partial?"部分入口已关联，恢复后可重新接入":"文件入口使用系统当前的默认设置",13,Theme.Muted);
   at(note,16,397);
   if(assigned){
    var key=UI.Label(Theme.WinE?"Win+E  开":"Win+E  关",host.ToggleShortcut,108,36,Theme.WinE);
    key.ToolTip="仅在 Prism 运行并设为默认时接管 Win+E。关闭后将快捷键交还 Windows，仍保留文件夹关联。";
    at(key,210,388);
   }
   at(UI.Label(assigned||partial?"恢复 Windows 默认":"设为默认文件管理器",()=>host.SetFiles(!assigned&&!partial),161,36),323,388);
   at(UI.Label("打开原生资源管理器",()=>host.Launch("native-files"),156,36),488,388);
   at(UI.Label("暂时隐藏 Prism",host.Pause,142),650,388);
   return c;
  }
 }
}
