using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Prism {
 internal sealed partial class Shelf : Window {
  sealed class Entry {
    public string Key,Icon,Label;
    public Button Button;
    public TaskPin Pin;
    public TaskItem Task;
    public bool Recent,Resting,Open;
    public double X;
    public FrameworkElement Mark,Art;
  }
  readonly Host host;
  readonly List<Entry> items=new List<Entry>();
  bool cacheIcons=true;
  internal void SetIconCache(bool enabled){
   if(cacheIcons==enabled)return;
   cacheIcons=enabled;
   foreach(var it in items){
    if(!enabled)it.Art.CacheMode=null;
    else if(UsesAppArt(it.Pin,it.Task))it.Art.CacheMode=new BitmapCache(Math.Max(1,Platform.Dpi*sz));
   }
  }
  readonly DispatcherTimer preview=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(190)};
  readonly DispatcherTimer leave=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(215)};
  Window bubble;
  Entry hot,paintedHot,activeEntry;
  string layout="";
  bool deferredLayout;
  internal void FlushDeferredLayout(){if(deferredLayout&&!Busy&&!EdgeIdle)Update(false);}
  // The tucked, click-through Dock only displays its thin lip. Keep the
  // current task snapshot in Host and materialize the latest one on demand.
  void PrepareReveal(){
    if(deferredLayout&&EdgeIdle&&arranging==null)LayoutDock(false,true);
  }
  // Preserve every 68 x 72 pointer target. Only the glass is inset.
  const double DeckHeight=72, FilmHeight=68;
  const double Middle=DeckHeight*.5;
  Canvas deck;
  Glass face,thumb;
  TranslateTransform travel;
  bool ThumbMoving=>target>=0&&(Math.Abs(x-target)>.015||Math.Abs(velocity)>.2);
  public bool Moving=>sliding||ThumbMoving;
  public Rect IconRect(TaskItem item){
    PrepareReveal();
    var entry=items.Find(it=>Match(it,item));
    if(entry==null)return Rect.Empty;
    return new Rect(Left+(entry.X-16)*sz,Top+(Middle-16)*sz,32*sz,32*sz);
  }
  double x,target=-1,velocity,sz=1,clock,painted;
  bool extended;
  public bool Busy=>springVisible||IsMouseOver||bubble!=null||arranging!=null;
  public double TrayX=>(items.Find(it=>it.Key=="@tray")?.X??0)*sz;
  public bool Extended=>extended;
  internal static double IconScale=>Math.Max(80,Math.Min(125,Theme.DockIconSize))/100d;
  const double StatusWidth=280;
  TextBlock hour,day;
  Button net;
  NetworkState network=NetworkState.Resolve(0,false,false,null);
  public void SetNetwork(NetworkState next){
   if(next.Icon==network.Icon&&next.Description==network.Description)return;
   network=next;
   if(net!=null){net.Content=StatusGlyph(network.Icon);DescribeNetwork();}
  }
  void DescribeNetwork(){
   string help=network.Description+"\n单击查看可用网络，右键打开网络设置";
   net.ToolTip=help;AutomationProperties.SetHelpText(net,help);
  }
  public void SetTime(DateTime value){
   if(hour==null)return;
   string h=value.ToString("HH:mm"),date=value.ToString("MM'/'dd");
   if(hour.Text!=h)hour.Text=h;
   if(day.Text!=date)day.Text=date;
  }
  static FrameworkElement StatusGlyph(string key)=>UI.Icon(key,21*IconScale,Theme.Text);
  void AddStatus(double start){
   var sep=new Border{Width=1,Height=22,Background=Theme.Line};
   deck.Children.Add(sep);Canvas.SetLeft(sep,start+3);Canvas.SetTop(sep,Middle-11);
   var strip=UI.Row();
   strip.MouseEnter+=(s,e)=>Dismiss();
   Button add(string key,string label,Action run){
    var b=UI.Btn(StatusGlyph(key),label,()=>{Dismiss();run();},40,46,13);
    b.ToolTip=label;strip.Children.Add(b);return b;
   }
   add(Theme.Dark?"sun":"moon","切换明暗",host.ToggleLight);
   net=add(network.Icon,"可用网络",()=>host.Launch("connections"));
   DescribeNetwork();
   net.PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;Dismiss();host.Launch("net");};
   net.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Apps||e.Key==Key.F10&&Keyboard.Modifiers==ModifierKeys.Shift){e.Handled=true;host.Launch("net");}};
   add("sliders","Windows 快捷设置",()=>host.Launch("quick"));
   add("bell","通知中心",()=>host.Launch("notice"));
   hour=UI.T("",16.5,Theme.Text,true);
   day=UI.T("",13.5,Theme.Text);
   hour.TextAlignment=day.TextAlignment=TextAlignment.Center;
   SetTime(DateTime.Now);
   var stack=UI.Row(day,UI.Gap(hour,8));
   var calendar=UI.Btn(stack,"通知与日历",()=>{Dismiss();host.Launch("notice");},108,46,13);
   calendar.ToolTip="通知与日历";strip.Children.Add(calendar);
   deck.Children.Add(strip);Canvas.SetLeft(strip,start+12);Canvas.SetTop(strip,Middle-23);
  }
  internal static FrameworkElement DockGlyph(string icon,string key,string label,double size){
   // Resize just the artwork. Keeping the original drawing also scales its
   // stroke continuously as the control crosses a standard icon size.
   if(icon==null)return Sign(key,label,size*IconScale);
   var glyph=UI.Icon(icon,size,Theme.Text);
   glyph.Width=glyph.Height=size*IconScale;
   return glyph;
  }
  public Shelf(Host app){
   host=app;Title="Prism Dock";Platform.Floating(this);
   WireOrder();WireEdge();WireSpring();
   preview.Tick+=(s,e)=>{preview.Stop();if(hot!=null&&IsVisible)Fly(hot,false);};
   leave.Tick+=(s,e)=>{leave.Stop();if(bubble?.IsMouseOver!=true&&hot?.Button.IsMouseOver!=true)Dismiss();};
   MouseEnter+=(s,e)=>leave.Stop();
   MouseLeave+=(s,e)=>{preview.Stop();leave.Start();};
   IsVisibleChanged+=(s,e)=>{if(!IsVisible){ResetSpring();FinishOrder(false);Dismiss();}};
   Closed+=(s,e)=>Dismiss();
  }
  public void Dismiss(){
   preview.Stop();leave.Stop();hot=null;CloseBubble();SelectTarget();
  }
  void CloseBubble(){if(bubble!=null){var old=bubble;bubble=null;old.Close();}extended=false;}
  public void Place(){
    var work=Platform.Area;
    Left=Math.Round(work.Left+(work.Width-Width)*.5);
    Top=Theme.Edge?SystemParameters.PrimaryScreenHeight-Height:
        Math.Round((host.Replaced?SystemParameters.PrimaryScreenHeight:work.Bottom)-Height-(host.Replaced?9:12));
  }
  public static string Glyph(string key){
   switch(key){
    case "@files":return "files";case "explorer":return "project";
    case "notepad":case "winword":case "onenote":return "notes";
    case "msedge":case "chrome":case "firefox":case "brave":return "globe";
    case "powershell":case "pwsh":case "windowsterminal":case "cmd":case "code":return "terminal";
    case "applicationframehost":case "systemsettings":return "sliders";
    case "outlook":case "olk":return "mail";
    case "excel":case "et":return "cells";
    case "powerpnt":case "wpp":return "desktop";
    case "wps":case "acrobat":case "acrord32":return "papers";
    case "codex":case "devenv":return "brackets";
    case "spotify":case "cloudmusic":case "qqmusic":return "music";
    case "photos":case "photosapp":case "microsoft.photos":return "camera";
    case "wechat":case "weixin":case "qq":case "ms-teams":case "telegram":case "slack":return "chat";
    default:return null;
   }
  }
  public static FrameworkElement Sign(string key,string label,double size){
   string icon=Glyph(key);
   if(icon!=null)return UI.Icon(icon,size,Theme.Text);
   var text=String.IsNullOrWhiteSpace(label)?"·":System.Globalization.StringInfo.GetNextTextElement(label.Trim()).ToUpperInvariant();
   return new Border{Width=size*.81,Height=size*.81,CornerRadius=new CornerRadius(size*.22),BorderThickness=new Thickness(1.35),BorderBrush=Theme.Text,
     IsHitTestVisible=false,Child=new TextBlock{Text=text,FontFamily=UI.Font,FontSize=size*.48,Foreground=Theme.Text,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
  }
  internal static bool UsesAppArt(TaskPin pin,TaskItem task){
   if(pin==null&&task==null||pin!=null&&pin.FolderPin)return false;
   switch((pin?.ProcessKey??task?.Key??"").ToLowerInvariant()){
    case "@files":case "explorer":case "systemsettings":case "applicationframehost":return false;
    default:return true;
   }
  }
  internal static FrameworkElement TaskSign(TaskItem task,double size){
   var fallback=Sign(task.Key,task.App,size);
   return UsesAppArt(null,task)?DockArt.Create(null,task,fallback,size):fallback;
  }
  List<TaskItem> OutsideDock()=>host.Tasks.Where(t=>!items.Any(it=>Match(it,t))).ToList();
  public void Update(bool force)=>LayoutDock(force,false);
  void LayoutDock(bool force,bool revealing){
   // Still populate the initial pins so the whole intended edge is usable.
   // Explicit theme, size, pin order and monitor changes take effect at once.
   if(!force&&!revealing&&EdgeIdle&&(items.Count>8||host.Pins.Count==0)){
    deferredLayout=true;return;
   }
   // A task or pin can change during a drag or hover. Rebuild once after
   // the pointer leaves, even if every subsequent snapshot is identical.
   if(!force&&!revealing&&Busy){
    deferredLayout=true;
    if(arranging==null)UpdateIndicators();
    return;
   }
   deferredLayout=false;
   double scale=Theme.Scale/100d;
   double extra=Theme.DockStatus?StatusWidth:0;
   int space=Math.Max(0,Math.Min(9,(int)(((Platform.Area.Width-20)/scale-56-extra)/68)-8-host.Pins.Count));
   var running=host.Tasks.Where(t=>t.Key!="@files"&&!host.Pins.Any(p=>p.Matches(t))).GroupBy(t=>t.Key)
      .Select(g=>g.FirstOrDefault(t=>!t.Minimized)??g.First()).OrderBy(t=>t.Minimized)
      .ThenBy(t=>t.Key,StringComparer.OrdinalIgnoreCase).ToList();
   int extraApps=Math.Max(0,running.Count-space);
   var groups=running.Take(space).ToList();
   var recent=host.Order.Recent(host.Pins,host.Tasks,space-groups.Count).ToList();
   var sign=String.Join("|",host.Pins.Select(p=>p.Key).Concat(groups.Select(t=>t.Key+":"+t.Minimized+":"+t.Pid)).Concat(recent.Select(p=>p.Key)))+";"+host.Tasks.Any(t=>t.Key=="@files")+";"+extraApps;
   if(layout==sign&&!force){UpdateIndicators();return;}
   FinishOrder(false);Dismiss();layout=sign;items.Clear();
   void add(string key,string icon,string label)=>items.Add(new Entry{Key=key,Icon=icon,Label=label});
   add("@files","files","Prism 文件");add("@start","grid","开始菜单");add("@search","search","系统搜索");add("@overview","overview","窗口总览");
   foreach(var pin in host.Pins)items.Add(new Entry{Key=pin.Key,Icon=pin.Glyph,Label=pin.Title,Pin=pin});
   foreach(var t in groups)items.Add(new Entry{Key=t.Key,Icon=Glyph(t.Key),Label=t.App,Task=t,Resting=t.Minimized});
   foreach(var p in recent)items.Add(new Entry{Key=p.Key,Icon=p.Glyph,Label=p.Title,Pin=p,Recent=true});
   add("@appearance","prism","材质与外观");add("@tray","up","系统托盘");add("@desktop","desktop","显示桌面或恢复窗口");add("@trash","trash","回收站");
   var width=items.Count*68+56+extra;
   sz=Math.Min(scale,(Platform.Area.Width-20)/width);
   Width=width*sz;
   deck=new Canvas{Width=width,Height=DeckHeight,Background=Brushes.Transparent};
   face=new Glass("dock",FilmHeight*.5){Width=width,Height=FilmHeight};
   deck.Children.Add(face);Canvas.SetTop(face,Middle-FilmHeight*.5);
   double lens=46+Math.Max(0,IconScale-1)*16;
   travel=new TranslateTransform();thumb=new Glass("thumb",lens*.295){Width=lens,Height=lens,RenderTransform=travel};
   deck.Children.Add(thumb);Canvas.SetLeft(thumb,26-lens*.5);Canvas.SetTop(thumb,Middle-lens*.5);
   double pos=24;
   var dotEdge=Theme.B(Theme.Dark?Colors.Black:Colors.White,.66);
   var dotInk=Theme.B(Theme.Accent);
   bool divided=false;
   foreach(var it in items){
    if(!divided&&(it.Recent||it.Resting)){
      divided=true;
      var line=new Border{Width=1,Height=21,Background=Theme.Line,IsHitTestVisible=false};
      deck.Children.Add(line);Canvas.SetLeft(line,pos);Canvas.SetTop(line,Middle-10.5);
    }
    if(it.Key=="@tray"){
     var sep=new Border{Width=1,Height=22,Background=Theme.Line};
     deck.Children.Add(sep);Canvas.SetLeft(sep,pos+3);Canvas.SetTop(sep,Middle-11);pos+=8;
    }
    it.X=pos+34;
    var art=DockGlyph(it.Icon,it.Key,it.Label,29);
    bool app=UsesAppArt(it.Pin,it.Task);
    if(app)art=DockArt.Create(it.Pin,it.Task,art,34*IconScale);
    var inner=new Grid{Width=65,Height=62};
    it.Art=art;
    // System marks are frozen vectors. Effects and bitmap caching rasterize
    // them a second time and soften the small strokes on scaled desktops.
    if(cacheIcons&&app)art.CacheMode=new BitmapCache(Math.Max(1,Platform.Dpi*sz));
    inner.Children.Add(art);
    if(it.Key=="@overview"&&extraApps>0){
     var more=UI.T("+"+Math.Min(99,extraApps),11,Theme.B(Theme.Accent),true);
     more.HorizontalAlignment=HorizontalAlignment.Right;more.VerticalAlignment=VerticalAlignment.Top;
     more.Margin=new Thickness(0,6,1,0);more.IsHitTestVisible=false;
     inner.Children.Add(more);
    }
    // A subtle keyline keeps the four-unit centre legible over a moving ray.
    it.Mark=new Border{Width=5,Height=5,Background=dotInk,BorderBrush=dotEdge,BorderThickness=new Thickness(.55),
      CornerRadius=new CornerRadius(2.5),VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,.5),IsHitTestVisible=false};
    inner.Children.Add(it.Mark);
    var b=it.Button=UI.Btn(inner,it.Label,()=>Activate(it),68,72,16,false);
    if(it.Pin!=null&&!it.Recent)BindOrder(it);
    if(it.Recent)AutomationProperties.SetHelpText(b,"最近使用的应用，右键可固定到 Dock");
    deck.Children.Add(b);Canvas.SetLeft(b,pos);Canvas.SetTop(b,Middle-36);
    b.MouseEnter+=(s,e)=>{
      if(arranging!=null)return;
      if(hot!=it){CloseBubble();hot=it;}
      leave.Stop();preview.Stop();preview.Start();SelectTarget();
    };
    b.MouseLeave+=(s,e)=>{if(IsMouseOver)leave.Start();};
    b.PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;preview.Stop();hot=it;Fly(it,true);};
    b.PreviewMouseDown+=(s,e)=>{
      if(e.ChangedButton==MouseButton.Middle){
       e.Handled=true;var list=Windows(it);
       if(list.Count==1){Dismiss();host.Do(list[0],"close");}else if(list.Count>1)Fly(it,true);
      }
    };
    b.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Up){Fly(it,true);e.Handled=true;}};
    pos+=68;
   }
   net=null;hour=day=null;
   if(Theme.DockStatus)AddStatus(pos);
   InstallFace(DeckHeight*sz,revealing);UpdateIndicators();x=Math.Max(26,target);travel.X=x-26;face.SetTime(.54,-1);
  }
  bool Match(Entry it,TaskItem task)=>task!=null&&(it.Pin!=null?it.Pin.Matches(task):task.Key==it.Key);
  List<TaskItem> Windows(Entry it)=>host.Tasks.Where(t=>Match(it,t)).ToList();
  // Window groups only change with a refreshed snapshot or focus change.
  // A hover now updates paint only, without walking every window per icon.
  void UpdateIndicators(){
   activeEntry=null;
   foreach(var it in items){
    bool open=false,rest=true;
    foreach(var t in host.Tasks)if(Match(it,t)){
     open=true;rest&=t.Minimized;
     if(activeEntry==null&&t.Handle==host.Active&&host.Active!=IntPtr.Zero)activeEntry=it;
    }
    it.Open=open;
    double width=rest&&open?13:5;
    if(it.Mark.Width!=width)it.Mark.Width=width;
   }
   SelectTarget();
  }
  void SelectTarget(){
   if(thumb==null)return;
   var selected=hot??activeEntry;
   var n=selected?.X??-1;
   if(target<0||!Theme.Animate){x=n;velocity=0;travel.X=x-26;}
   bool changed=target!=n;
   target=n;var show=n<0?Visibility.Hidden:Visibility.Visible;
   if(thumb.Visibility!=show)thumb.Visibility=show;
   if(changed||paintedHot!=hot){paintedHot=hot;host.AnimateGlass();}
   foreach(var it in items){
    var visible=it!=selected&&it.Open?Visibility.Visible:Visibility.Hidden;
    if(it.Mark.Visibility!=visible)it.Mark.Visibility=visible;
    double opacity=it.Recent&&it!=selected?.83:it==selected||it.Pin!=null||it.Task!=null?1:.93;
    if(it.Button.Opacity!=opacity)it.Button.Opacity=opacity;
   }
  }
  public void Step(double dt,bool economy){
   AdvanceSlide();
   if(!IsVisible||EdgeIdle||!Theme.Animate)return;
   // The spring has a closed-form solution. Use real elapsed time even if
   // DWM skips frames, instead of replaying old positions after a stall.
   clock+=Math.Min(.18,dt);
   if(ThumbMoving){
    double a=x-target,c=Math.Exp(-19*dt),sn=Math.Sin(11*dt),cs=Math.Cos(11*dt);
    x=target+c*(a*cs+(velocity+19*a)*sn/11);
    velocity=c*(velocity*cs-(19*velocity+482*a)*sn/11);
    if(!ThumbMoving){x=target;velocity=0;}
    travel.X=x-26;
   }
   if(clock-painted>=(economy?.075:hot!=null?.030:.04)){
    painted=clock;face.SetTime(clock+.54,hot==null?-1:hot.X/deck.Width);
   }
  }
  void Activate(Entry it){
   var list=Windows(it);
   if(list.Count>1){
     Dismiss();
     if(list.Any(t=>t.Handle==host.Active))host.Overview(list,it.Label);
     else host.Do(list.FirstOrDefault(t=>!t.Minimized)??list[0],"switch");
     return;
   }
   if(list.Count==1){Dismiss();host.Do(list[0],"switch");return;}
   Dismiss();
   if(it.Pin!=null){
    if(it.Pin.FolderPin){host.OpenFolder(it.Pin.FolderPath);return;}
    if(!it.Pin.Open())host.Message("无法启动固定应用，请检查原有快捷方式。");
    return;
   }
   switch(it.Key){
    case "@files":host.Launch("explorer");break;
    case "@start":host.Launch("start");break;
    case "@search":host.Launch("search");break;
    case "@overview":host.Overview();break;
    case "@desktop":host.Launch("desktop");break;
    case "@appearance":host.OpenBoard(2);break;
    case "@tray":host.PeekTray();break;
    case "@trash":host.Launch("trash");break;
    default:host.OpenBoard(0);break;
   }
  }
  public FrameworkElement WindowRow(TaskItem item,bool tools,bool compact=false){
    string title=String.IsNullOrWhiteSpace(item.Title)?item.App:item.Title;
    bool files=item.Key=="@files";
    var grid=new Grid{Height=compact?40:46};
    grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
    grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
    grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
    void run(string verb){Dismiss();host.Do(item,verb);}
    var row=new DockPanel{LastChildFill=true};
    if(!compact)row.Children.Add(UI.Gap(TaskSign(item,22),8,0,9));
    if(item.Minimized){
      var min=UI.Gap(UI.T("已最小化",11,Theme.Muted),6,0,4);DockPanel.SetDock(min,Dock.Right);row.Children.Add(min);
    }
    row.Children.Add(UI.Gap(UI.T(title,compact?13.5:14),6,0,5));
    // Keep the safe action first in tab order. The title alone may shrink.
    var label=UI.Btn(row,"切换到 "+title,()=>run("switch"),double.NaN,36);
    label.HorizontalContentAlignment=HorizontalAlignment.Stretch;
    label.ToolTip=title;ToolTipService.SetInitialShowDelay(label,700);
    Grid.SetColumn(label,1);grid.Children.Add(label);

    var band=UI.Gap(UI.Row(),compact?2:3,0,compact?4:8);
    bool active()=>grid.IsMouseOver||grid.IsKeyboardFocusWithin||
      (!item.Minimized&&(item.Handle==host.Active||!host.Tasks.Any(t=>t.Handle==host.Active)));
    void signal(int index,string name,string verb,string glyph=null){
      var button=WindowSignals.Create(index,name,()=>run(verb),band,active,glyph);
      button.Width=compact?26:28;button.Height=34;
      button.ToolTip=name;
      ToolTipService.SetInitialShowDelay(button,500);
      band.Children.Add(button);
    }
    signal(0,"关闭 "+title,"close");
    if(item.Minimized)signal(1,"还原 "+title,"switch","restore");
    else signal(1,"最小化 "+title,"min");
    // A native maximization is not the same as an app-specific fullscreen mode.
    if(files)signal(2,"全屏切换 "+title,"full");
    else signal(2,"最大化或还原 "+title,"max","max");
    grid.Children.Add(band);
    grid.MouseEnter+=(s,e)=>WindowSignals.Refresh(band);
    grid.MouseLeave+=(s,e)=>WindowSignals.Refresh(band);
    grid.IsKeyboardFocusWithinChanged+=(s,e)=>WindowSignals.Refresh(band);

    if(tools){
      var actions=UI.Row();
      void opt(string key,string tip,string verb){
        var button=UI.Symbol(key,tip,()=>run(verb),34,34,19);
        AutomationProperties.SetHelpText(button,title);
        actions.Children.Add(button);
      }
      opt("snapleft","靠左平铺","left");opt("snapright","靠右平铺","right");
      if(files)opt("max","最大化或还原","max");
      Grid.SetColumn(actions,2);grid.Children.Add(actions);
    }
    return grid;
  }
  // A fractional pixel lost when WPF creates the popup can make Auto
  // show a full scrollbar even when all rows fit. Include the hover bridge.
  internal static double PopupHeight(double desired,double dpi)=>
     Math.Ceiling(desired*dpi)/dpi;
  void Fly(Entry it,bool more){
   if(!IsVisible||arranging!=null)return;
   CloseBubble();preview.Stop();leave.Stop();hot=it;extended=more;SelectTarget();
   var live=Windows(it);
   var content=UI.Col();double w;
   if(live.Count>0){
    double status=live.Any(t=>t.Minimized)?58:0;
    w=more?445:Math.Min(365,Math.Max(202,live.Max(i=>(i.Title??"").Length)*13.5+118)+status);
    w=Math.Min(w,Math.Max(204,Platform.Area.Width-12));
    foreach(var t in live.Take(6))content.Children.Add(WindowRow(t,more,true));
    if(live.Count>1)content.Children.Add(UI.Label("查看全部 "+live.Count+" 个窗口",()=>{Dismiss();host.Overview(live,it.Label);}));
    if(more&&it.Pin!=null)content.Children.Add(UI.Label("打开 "+it.Label,()=>{Dismiss();if(it.Pin.FolderPin)host.OpenFolder(it.Pin.FolderPath);else if(!it.Pin.Open())host.Message("无法打开此固定应用。");}));
    if(more&&it.Key=="@files"){
      content.Children.Add(UI.Label("快速访问",()=>host.OpenFolder(FileRoute.Access)));
      content.Children.Add(UI.Label("在新标签页打开此电脑",()=>host.OpenFolder(null)));
      content.Children.Add(UI.Label("打开原生资源管理器",()=>host.Launch("native-files")));
    }
   }else if(it.Key=="@overview"&&(more||host.Stages().Count>0||OutsideDock().Count>0)){
    var stages=host.Stages();w=328;
    var others=OutsideDock();
    if(others.Count>0){
     content.Children.Add(UI.Gap(UI.T("更多窗口",12,Theme.Muted,true),10,6,0,3));
     foreach(var task in others.Take(5))content.Children.Add(WindowRow(task,false,true));
     if(others.Count>5)content.Children.Add(UI.Label("查看其余 "+others.Count+" 个窗口",()=>host.Overview(others,"更多窗口")));
    }
    content.Children.Add(UI.Label("窗口总览",()=>host.Overview()));
    if(more)content.Children.Add(UI.Label("窗口列表",()=>host.OpenBoard(0)));
    if(more)AddOverviewActions(content);
    foreach(var group in stages){
      var title=String.Join(" · ",group.Select(t=>t.App).Distinct());
      var name=UI.T(title,13);name.MaxWidth=196;name.TextTrimming=TextTrimming.CharacterEllipsis;
      var button=UI.Btn(UI.Row(name,UI.Gap(UI.T("  "+group.Count,12,Theme.Muted),4)),"切换窗口组 "+title,()=>host.Group(group),254,35);
      button.ToolTip=String.Join("\n",group.Select(t=>t.Title));
      content.Children.Add(UI.Row(button,UI.Symbol("close","移除窗口组，不关闭窗口",()=>host.Forget(group),34,34,15)));
    }
   }else if(more&&it.Key=="@desktop"){
    w=226;
    content.Children.Add(UI.Label("显示桌面或恢复窗口",()=>Activate(it)));
    content.Children.Add(UI.Gap(UI.T("浏览个人桌面",12,Theme.Muted,true),10,8,0,3));
    var groups=new[]{"全部文件","文件夹","文档","图片","音视频","应用和快捷方式","压缩包","其他"};
    for(int i=0;i<groups.Length;i++){
     int group=i;
     content.Children.Add(UI.Label(groups[group],()=>{Dismiss();host.DesktopFiles(group);}));
    }
    if(Theme.ReplaceBar)content.Children.Add(UI.Label(Theme.DesktopOutline?"关闭桌面选中描边":"打开桌面选中描边",()=>{
     Theme.DesktopOutline=!Theme.DesktopOutline;Theme.Save();Dismiss();
    }));
   }else if(more&&it.Pin!=null){
    w=230;
    content.Children.Add(UI.Label("打开 "+it.Label,()=>Activate(it)));
   }else if(more){
    w=176;
    content.Children.Add(UI.Label(it.Label,()=>Activate(it)));
    if(it.Key=="@files"){
      content.Children.Add(UI.Label("快速访问",()=>host.OpenFolder(FileRoute.Access)));
      content.Children.Add(UI.Label("打开原生资源管理器",()=>host.Launch("native-files")));
    }
    if(it.Key=="@trash")content.Children.Add(UI.Label("打开系统回收站",()=>{Dismiss();FileRoute.Native(RecycleStore.Location);}));
    content.Children.Add(UI.Label("系统入口",()=>{Dismiss();host.OpenBoard(1);}));
    content.Children.Add(UI.Label("任务栏模式",()=>host.OpenBoard(4)));
    content.Children.Add(UI.Label("退出 Prism",()=>host.Quit()));
   }else{
    w=Math.Max(96,it.Label.Length*16+32);
    content.Children.Add(UI.Label(it.Label,()=>Activate(it),double.NaN,31));
   }
   if(more&&(it.Pin!=null||it.Task!=null))AddPinActions(content,it);
   w=Math.Min(w,Platform.Area.Width-12);
   var scroll=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
     HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=Math.Max(85,Top-Platform.Area.Top-44)};
   var top=UI.Surface(new Glass("panel",Math.Min(17,Theme.Radius)),UI.Gap(scroll,6,5,6,5));top.Width=w;
   top.Measure(new Size(w,double.PositiveInfinity));
   var height=PopupHeight(top.DesiredSize.Height+12,VisualTreeHelper.GetDpi(this).DpiScaleY);
   var bridge=new Border{Background=Theme.B(Color.FromArgb(1,8,12,18)),Padding=new Thickness(0,0,0,12),Child=top};
   var win=bubble=new Window{Title="Prism 窗口操作",Width=w,Height=height,Content=bridge};
   Platform.Floating(win);
   win.Left=Math.Round(Math.Max(Platform.Area.Left+6,Math.Min(Platform.Area.Right-w-6,Left+it.X*sz-w/2)));
   win.Top=Math.Round(Top-height+3);
   win.MouseEnter+=(s,e)=>leave.Stop();
   win.MouseLeave+=(s,e)=>leave.Start();
   win.Show();
  }
 }
}
