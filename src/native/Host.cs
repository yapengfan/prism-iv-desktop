using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using SysDraw=System.Drawing;

namespace Prism {
 internal sealed partial class Host {
  public readonly Shelf Dock;
  TaskbarSession session;
  public bool Replaced=>session?.Active==true;
  internal bool SeparateFiles;
  internal bool DraggingFiles=>SeparateFiles?FilePeer.Dragging(WindowOps.Foreground):browser?.DraggingFiles==true;
  internal bool KeepDockOpen=>overflow.Tracking||commandPending||acceptDismissal;
  internal bool LimitedSpace=>session?.Limited==true;
  public string BarError=>session?.Error;
  Mission mission;
  readonly List<List<TaskItem>> stages=new List<List<TaskItem>>();
  bool rendering,commandPending,acceptDismissal;
  TaskItem beforeQuick;
  WindowEdges edges;
  readonly TrayPlacement overflow=new TrayPlacement();
  readonly InputFrames inputs=new InputFrames();
  readonly DownloadBridge downloads=new DownloadBridge();
  readonly Func<string,Task<bool>> showDownload;
  readonly QuickPlacement quickPlacement=new QuickPlacement();
  FilesShortcut filesShortcut;
  long nextShortcutCheck;
  public void ReleaseBar(){inputs.Release();downloads.Clear();network?.Dispose();network=null;StopShortcut();overflow.Cancel();quickPlacement.Cancel();edges?.Reset();edges=null;session?.Dispose();session=null;}
  public void ChooseBar(bool dock)=>SwitchBar(dock,true);
  void SwitchBar(bool dock,bool save){
    if(exiting)return;
    inputs.Release();downloads.Clear();overflow.Cancel();quickPlacement.Cancel();Dock.Dismiss();Visible(Dock,false);
    Theme.ReplaceBar=dock;if(save&&!smoke)Theme.Save();
    if(session!=null){session.Set(false);if(dock&&!paused)session.Set(true);}
    if(dock){nextList=0;nextPinCheck=0;RefreshTasks();}
    Dock.Update(true);Reveal();if(dock&&!paused)Tick();if(board?.Tab==4)board.ShowTab(4);
  }
  public void PeekTray()=>Launch("tray");
  public readonly ShellLink Link;
  public readonly DockOrder Order;
  public List<TaskPin> Pins=new List<TaskPin>();
  byte[] pinOrder;long nextPinCheck;
  public List<TaskItem> Tasks=new List<TaskItem>();
  public IntPtr Active;
  Board board;
  RecoveryWindow recovery;
  FirstRun presets;
  Browser browser;
  WindowState lastBrowserState;
  Forms.NotifyIcon tray;
  Forms.ContextMenuStrip trayMenu;
  SysDraw.Icon trayArt;
  Forms.ToolStripMenuItem pauseItem;
  readonly bool smoke;
  internal bool IsPreview=>smoke;
  bool quietFirstSync;
  bool pending,exiting,paused,onBattery,covered;
  readonly DispatcherTimer pulse=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(150)};
  readonly DispatcherTimer draw=new DispatcherTimer(DispatcherPriority.Background);
  readonly Stopwatch watch=Stopwatch.StartNew();
  NetworkMonitor network;
  readonly RenderBudget budget=new RenderBudget();
  long nextIdentity,nextList,nextClock,grace,bottomUntil,lastQuick=-1000,illuminateUntil;
  long returnFocusUntil;
  double prev;
  Rect work;
  public Host(bool test=false,string dataDirectory=null){
   smoke=test;SeparateFiles=!test;Link=new ShellLink(test,dataDirectory);showDownload=OpenDownload;
   Order=new DockOrder(test?null:dataDirectory??AppDomain.CurrentDomain.BaseDirectory);
   Link.Changed+=()=>{
    if(quietFirstSync){if(Link.Mode!=1)quietFirstSync=false;return;}
    if(Link.Mode==4||Link.Mode==5||Link.Mode==7)Message(Link.Status+"。打开「系统联动」查看。");
   };
   Dock=new Shelf(this);
   Dock.SourceInitialized+=(s,e)=>{
    if(SeparateFiles)FilePeer.Bind(Dock,h=>{
     if(exiting||paused||!Dock.IsVisible||!Theme.Animate||!Theme.FunnelEnabled)return false;
     var target=Tasks.FirstOrDefault(t=>t.Handle==h&&t.Key=="@files"&&!t.Minimized);
     if(target==null||!WindowOps.Same(target))return false;
     Dock.Dispatcher.BeginInvoke(new Action(()=>{if(!exiting&&WindowOps.Same(target))Do(target,"min");}));
     return true;
    });
   };
  }
  public void Start(bool silentLogin=false){
   quietFirstSync=silentLogin&&Link.Enabled;
   if(!smoke){Tray();edges=new WindowEdges();network=new NetworkMonitor(Dock);}
   Platform.Dpi=Forms.Screen.PrimaryScreen.Bounds.Width/Math.Max(1,SystemParameters.PrimaryScreenWidth);
   Apply(false);
   if(!smoke){session=new TaskbarSession(this);session.Start();session.Set(Theme.ReplaceBar);}
   Link.Start();
   pulse.Tick+=(s,e)=>Tick();
   // Occluded desktops and a busy compositor can suspend Rendering callbacks.
   // Share the existing short-lived light timer and skip work on healthy frames.
   draw.Tick+=(s,e)=>{if(!rendering||watch.Elapsed.TotalSeconds-prev>=.033)Advance();};
   pulse.Start();Tick();
  }
  void Advance(){
   double t=watch.Elapsed.TotalSeconds,dt=t-prev;
   if(rendering&&dt<.006)return;
   prev=t;Dock.Step(Math.Min(.8,dt),onBattery&&Theme.PowerSave);
   if(Dock.EdgeIdle||!Theme.Animate||!Dock.Moving&&(rendering||watch.ElapsedMilliseconds>=illuminateUntil))ScheduleFrames();
  }
  void Frame(object sender,EventArgs args){
   if(!smoke&&rendering&&Theme.Adaptive&&budget.FrameLate(watch.ElapsedMilliseconds)){ApplyBudget(true);return;}
   Advance();
  }
  internal void ApplyBudget(bool hold){
   hold|=graphics.Mode!=GraphicsMode.Normal;
   if(Theme.Quiet==hold)return;
   Theme.Quiet=hold;
   System.Windows.Automation.AutomationProperties.SetItemStatus(Dock,hold?"忙时静止":"");
   if(tray!=null)tray.Text=hold?"Prism IV · 忙时静止":"Prism IV · 桌面与窗口";
   if(hold){StopFrames();illuminateUntil=0;Dock.Settle();Funnel.Finish();}
   mission?.BudgetChanged();
  }
  void StopFrames(){
   draw.Stop();
   if(rendering){CompositionTarget.Rendering-=Frame;rendering=false;}
  }
  public void AnimateGlass(){
    illuminateUntil=watch.ElapsedMilliseconds+(onBattery&&Theme.PowerSave?540:1250);
    ScheduleFrames();
  }
  public void ScheduleFrames(){
   if(!Theme.Animate&&Dock.Moving)Dock.Settle();
   if(exiting||paused||!Dock.IsVisible||Dock.EdgeIdle||!Theme.Animate){StopFrames();return;}
   if(Dock.Moving){
     if(!rendering){
       prev=watch.Elapsed.TotalSeconds;rendering=true;budget.BeginFrames();
       CompositionTarget.Rendering+=Frame;
       draw.Interval=TimeSpan.FromMilliseconds(36);draw.Start();
     }
   }else{
     if(rendering)StopFrames();
     if(watch.ElapsedMilliseconds>=illuminateUntil){draw.Stop();return;}
     var delay=TimeSpan.FromMilliseconds(onBattery&&Theme.PowerSave?100:Dock.IsMouseOver?32:48);
     if(draw.Interval!=delay)draw.Interval=delay;
     if(!draw.IsEnabled){prev=watch.Elapsed.TotalSeconds;draw.Start();}
   }
  }
  void Tray(){
   trayMenu=new Forms.ContextMenuStrip{ShowImageMargin=false};
   void add(string title,Action a){trayMenu.Items.Add(title,null,(s,e)=>a());}
   add("桌面预设",()=>{if(paused)Pause();if(!paused)OpenBoard(Board.PresetsTab);});
   add("任务栏模式",Resume);add("窗口总览",()=>Overview());add("系统入口",()=>OpenBoard(1));add("材质与外观",()=>OpenBoard(2));add("系统联动",()=>OpenBoard(3));add("文件资源管理器",()=>Launch("explorer"));
   trayMenu.Items.Add(new Forms.ToolStripSeparator());
   pauseItem=(Forms.ToolStripMenuItem)trayMenu.Items.Add("暂时隐藏 Prism",null,(s,e)=>Pause());
   add("恢复 Windows…",OpenRecovery);
   add("退出 Prism",Quit);
   trayArt=SysDraw.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location)??(SysDraw.Icon)SysDraw.SystemIcons.Application.Clone();
   tray=new Forms.NotifyIcon{Icon=trayArt,Text="Prism IV · 桌面与窗口",ContextMenuStrip=trayMenu,Visible=true};
   tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left){if(paused)Pause();else OpenBoard(2);}};
  }
  public void Message(string text){
   if(tray!=null)tray.ShowBalloonTip(2600,"Prism IV",text,Forms.ToolTipIcon.Info);
  }
  // The session HWND and tray menu stay alive when the UI is parked.
  // Wait for guard retirement first. Never sleep through an active lease.
  internal void ResumePolling(){
   if(exiting||paused||session?.Dormant==true)return;
   nextShortcutCheck=nextIdentity=nextClock=nextList=nextPinCheck=0;
   if(!pulse.IsEnabled)pulse.Start();
  }
  void ParkPolling(){
   if(session==null||session.CanPark)pulse.Stop();
  }
  public void Pause(){
   if(paused&&!CanResumeGraphics())return;
   paused=!paused;downloads.Clear();
   RefreshShortcut();
   if(pauseItem!=null)pauseItem.Text=paused?"恢复 Prism":"暂时隐藏 Prism";
   if(paused){
    session?.Set(false);
    inputs.Release();edges?.Reset();Funnel.Finish();mission?.Close();board?.Close();HideBars();ParkPolling();
    Message(graphics.Mode==GraphicsMode.Parked?
      "Prism 图形资源占用偏高，已暂停 Dock，切回 Windows 任务栏。稍后可从托盘恢复。":
      "浮栏已隐藏。单击托盘中的 Prism 图标即可恢复。");
   }
   else{ResumePolling();session?.Set(Theme.ReplaceBar);Reveal();Tick();}
  }
  public void Resume(){if(paused)Pause();if(paused)return;Dock.RequestEdgeReveal();Reveal();OpenBoard(4);}
  public void OpenRecovery(){
   if(presets!=null){presets.Activate();return;}
   if(smoke||exiting)return;
   if(recovery!=null){recovery.Activate();return;}
   if(Link.Busy||browser?.Working==true){Message("请先等待文件操作和主题同步完成。");return;}
   void Prepare(){
    if(Link.Busy||browser?.Working==true)throw new InvalidOperationException("请先等待文件操作和主题同步完成。");
    if(!paused)Pause();
   }
   var dialog=new RecoveryWindow(RecoveryPlan.ForUser(Link,Prepare));
   recovery=dialog;
   try{dialog.ShowDialog();}finally{recovery=null;}
   if(dialog.Completed)Quit();
  }
  public void Quit(){
   if(presets!=null){presets.Activate();return;}
   if(recovery!=null){recovery.Activate();return;}
   if(exiting)return;
   if(browser?.Working==true){Message("文件操作进行中，请完成后再退出 Prism。");return;}
   if(Link.Busy){Link.AfterWork=Quit;Message("等本次同步完成后退出。");return;}
   ReleaseBar();
   exiting=true;
   if(smoke){
    // Distinguish the explicit end of a private UI test from an unexpected
    // disappearance. There is no marker in normal interactive sessions.
    try{
     using(var self=Process.GetCurrentProcess())
     using(var end=System.Threading.EventWaitHandle.OpenExisting(@"Local\WindUI.Prism.QA.Stopping."+self.Id))end.Set();
    }catch(System.Threading.WaitHandleCannotBeOpenedException){}catch(UnauthorizedAccessException){}
   }
   pulse.Stop();StopFrames();Funnel.Finish();mission?.Close();Dock.Dismiss();
   if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
   trayMenu?.Dispose();trayArt?.Dispose();
   Application.Current.Shutdown();
  }
  public void Reveal(){bottomUntil=watch.ElapsedMilliseconds+3000;}
  public void Apply(bool save=true){
   if(save){bool writable=Theme.CanSave;Theme.Save();if(writable&&!Theme.CanSave)Message("当前目录不可写，本次调整仅在运行期间有效。");}
   work=Platform.Area;Dock.Update(true);
   if(!paused&&!exiting)edges?.Sync(Tasks);
   browser?.RefreshTheme();Reveal();if(save)Link.PaletteChanged();
   if(SeparateFiles&&Theme.CanSave)_=FilePeer.Send(null,FileRoute.Refresh);
  }
  public void ToggleLight(){Theme.Dark=!Theme.Dark;Apply();board?.ShowTab(board.Tab);}
  public void Overview(List<TaskItem> items=null,string app=null){
   if(paused||exiting)return;
   if(mission!=null){mission.Activate();return;}
   Dock.Dismiss();board?.Close();
   mission=new Mission(this,items??Tasks,app);
   mission.Closed+=(s,e)=>{mission=null;Reveal();if(!exiting)Tick();};
   mission.Show();if(mission!=null){HideBars();mission.Activate();}
  }
  bool Valid(TaskItem t)=>!SeparateFiles&&t.Key=="@files"?browser!=null&&t.Handle==new WindowInteropHelper(browser).Handle:WindowOps.Same(t);
  public List<List<TaskItem>> Stages(){
    foreach(var group in stages)group.RemoveAll(t=>!Valid(t));
    stages.RemoveAll(g=>g.Count<2);
    return stages.ToList();
  }
  public void Forget(List<TaskItem> group){stages.Remove(group);Dock.Dismiss();}
  public void Group(List<TaskItem> selected){
   var valid=selected.Where(Valid).GroupBy(t=>t.Handle).Select(g=>g.First()).Take(6).ToList();
   if(valid.Count<2){Message("可用的窗口不足两个，请重新选择。");return;}
   stages.RemoveAll(g=>g.Count==valid.Count&&g.All(a=>valid.Any(b=>a.Handle==b.Handle&&a.Pid==b.Pid)));
   stages.Insert(0,valid);if(stages.Count>4)stages.RemoveAt(4);
   // Restore only the chosen windows. The first selected is frontmost.
   foreach(var item in valid.AsEnumerable().Reverse())Do(item,"switch");
  }
  public void OpenBoard(int tab){
   if(presets!=null){presets.Activate();return;}
   if(recovery!=null){recovery.Activate();return;}
   mission?.Close();
   Dock.Dismiss();
   if(tab==0)RefreshTasks();
   if(board==null){
    board=new Board(this);
    board.SourceInitialized+=(s,e)=>ChooseRenderer((Board)s);
    board.Closed+=(s,e)=>{board=null;Reveal();};
    board.ShowTab(tab);board.Show();
   }else board.ShowTab(tab);
   if(board.WindowState==WindowState.Minimized)board.WindowState=WindowState.Normal;
   board.Activate();
  }
  public bool DefaultFiles=>!smoke&&FolderDefault.Active;
  public bool SomeFileLinks=>!smoke&&FolderDefault.Any;
  void StopShortcut(){filesShortcut?.Dispose();filesShortcut=null;}
  void RefreshShortcut(){
   nextShortcutCheck=watch.ElapsedMilliseconds+2500;
   if(smoke||paused||exiting||session?.Dormant==true||!Theme.WinE||!DefaultFiles){
    StopShortcut();
    return;
   }
   if(filesShortcut==null){
    filesShortcut=new FilesShortcut(()=>{
      if(exiting||paused||!Theme.WinE||!DefaultFiles||browser?.IsEnabled==false)return null;
      OpenFolder(null);
      return browser;
    });
   }
  }
  void RefreshFileControls(){
   if(board!=null&&(board.Tab==1||board.Tab==Board.PresetsTab))board.ShowTab(board.Tab);
  }
  public void ToggleShortcut(){
   if(!DefaultFiles||paused||exiting)return;
   Theme.WinE=!Theme.WinE;Theme.Save();RefreshShortcut();
   RefreshFileControls();
  }
  public void SetFiles(bool enabled){
   if(smoke||exiting)return;
   var msg=FolderDefault.Change(enabled);
   RefreshShortcut();
   if(msg!=null)Message(msg);
   RefreshFileControls();
  }
  public void Files()=>ShowFiles(null,false);
  internal void DesktopFiles(int group){
   string path=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
   if(String.IsNullOrEmpty(path)){Message("没有找到桌面目录。");return;}
   if(SeparateFiles){ShowFiles(path,true,group);return;}
   OpenFolder(path);
   browser?.DesktopGroup(group);
  }
  public void OpenFolder(string path)=>ShowFiles(path,true);
  async void ShowFiles(string path,bool openLocation,int group=-1){
   if(exiting)return;
   mission?.Close();Dock.Dismiss();board?.Close();
   if(SeparateFiles){
    int op=group>=0?FileRoute.Group+group:openLocation?0:FileRoute.Show;
    if(!await FilePeer.Send(path,op)&&!exiting&&!smoke)Message("文件窗口没有响应。可从 Dock 的文件菜单打开系统资源管理器。");
    nextList=0;return;
   }
   if(browser==null){
    browser=new Browser(path);
    browser.MinimizeRequested=()=>{var item=OwnFile();if(item!=null)Do(item,"min");};
    browser.LocationChanged+=UpdateOwn;
    browser.Closed+=(s,e)=>{browser=null;UpdateOwn();};
    lastBrowserState=WindowState.Normal;
    browser.StateChanged+=(s,e)=>{
      if(browser!=null&&browser.WindowState!=WindowState.Minimized)lastBrowserState=browser.WindowState;
      UpdateOwn();
    };
    browser.Show();
   }else if(openLocation)browser.OpenTab(path);
   if(browser.WindowState==WindowState.Minimized)browser.WindowState=lastBrowserState;
   browser.Activate();UpdateOwn();
  }
  TaskItem OwnFile(){
   if(browser==null)return null;
    string title=browser.CurrentFolder==FileRoute.Access?"快速访问":browser.CurrentFolder??"此电脑";
   try{var part=System.IO.Path.GetFileName(title.TrimEnd('\\'));if(!String.IsNullOrEmpty(part))title=part;}catch(ArgumentException){}
   if(browser.CurrentFolder==RecycleStore.Location)title="回收站";
   return new TaskItem{Handle=new WindowInteropHelper(browser).Handle,Pid=Platform.Self,Key="@files",Title=title,App="Prism 文件管理",Minimized=browser.WindowState==WindowState.Minimized};
  }
  void UpdateOwn(){
    if(exiting)return;
    Tasks.RemoveAll(t=>t.Key=="@files");var item=OwnFile();if(item!=null)Tasks.Insert(0,item);
    Dock.Update(false);board?.RefreshTasks();
  }
  public void Do(TaskItem item,string verb){
   Dock.Dismiss();
   if(verb=="switch")board?.Close();
   if(verb=="min"&&!smoke&&Theme.FunnelEnabled&&Theme.Animate&&Valid(item)&&!item.Minimized&&Dock.IsVisible){
     var dest=Dock.IconRect(item);
     if(!dest.IsEmpty&&Funnel.TryMinimize(item,dest,()=>Commit(item,verb)))return;
   }
   Commit(item,verb);
  }
  void Commit(TaskItem item,string verb){
   if(SeparateFiles&&item.Key=="@files"&&(verb=="full"||verb=="max"&&FilePeer.IsFull(item.Handle))){
     FilePeer.Command(item,false);
   }else if(!SeparateFiles&&item.Key=="@files"){
     if(browser==null||item.Handle!=new WindowInteropHelper(browser).Handle)return;
     if(verb=="close")browser.Close();
     else if(verb=="min")browser.WindowState=WindowState.Minimized;
     else if(verb=="full"){
       bool resume=browser.WindowState==WindowState.Minimized&&browser.Immersive;
       if(browser.WindowState==WindowState.Minimized)browser.WindowState=lastBrowserState;
       browser.Activate();
       if(!resume)browser.ToggleFullscreen();
     }
     else if(verb=="max"&&browser.Immersive)browser.ToggleFullscreen();
     else if(verb=="max")browser.WindowState=browser.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
     else if(LayoutSlot.IsSplit(verb)){
       var rect=LayoutSlot.Split(LayoutSlot.Work(Forms.Screen.FromHandle(item.Handle)),verb);
       if(!PlaceBrowser(rect,false))Message("屏幕工作区太小，无法平铺此窗口。");
     }else Files();
   }else if(!WindowOps.Act(item,verb))Message("该窗口已变化，或应用不允许此次操作。可使用 Windows 原生任务栏。");
   nextList=0;
  }
  public async void Launch(string command){
   if(command=="explorer"){Files();return;}
   if(command=="trash"){OpenFolder(RecycleStore.Location);return;}
   if(command=="native-files"){
     if(!SeparateFiles||!FilePeer.Command(Tasks.FirstOrDefault(t=>t.Key=="@files"),true))FileRoute.Native(browser?.CurrentFolder);
     return;
   }
   if(paused||smoke||exiting)return;
   // On a second arrow click, hand the actual input directly back to the
   // previous document. Toggling the hidden native button first can strand
   // focus on Shell_TrayWnd, which is unable to receive desktop typing.
   if(command=="tray"&&Replaced&&Dock.IsVisible&&overflow.DismissToOwner())return;
   // The XAML provider may not return from Invoke until its panel closes.
   // Let an outside click dismiss it even while that call is outstanding.
   bool opensQuick=command=="quick"||command=="connections";
   if(command=="quick"&&watch.ElapsedMilliseconds-lastQuick<420){
     lastQuick=-1000;
     await Task.Delay(100);
     if(paused||exiting)return;
     ShellState.ShouldSuppress(out bool stillOpen);
     if(!stillOpen&&!Dock.IsActive)return;
     returnFocusUntil=watch.ElapsedMilliseconds+125;
     if(beforeQuick?.Key=="@files"&&browser!=null&&browser.IsVisible&&browser.IsEnabled&&
        browser.WindowState!=WindowState.Minimized&&new WindowInteropHelper(browser).Handle==beforeQuick.Handle){
       browser.Activate();return;
     }
     if(WindowOps.ReturnFromFlyout(beforeQuick))return;
     if(stillOpen&&Dock.IsVisible)Dock.Activate();
     return;
   }
   if(commandPending)return;
   Dock.Dismiss();board?.Close();
   // Only the launchers need a head start over our topmost Dock. Opening a
   // settings URI or a flyout above the work area must not blank the Dock.
   if(command=="start"||command=="search"||command=="task"||command=="widgets"){
    grace=watch.ElapsedMilliseconds+520;bottomUntil=0;HideBars();
   }else{grace=0;Reveal();}
   commandPending=true;
   try{
    if(command=="tray"&&Replaced&&Dock.IsVisible){
     var initial=WindowOps.Foreground;
     var prior=Tasks.FirstOrDefault(t=>t.Handle==initial&&!t.Minimized);
     var files=browser!=null&&new WindowInteropHelper(browser).Handle==initial?browser:null;
     overflow.Begin(TrayPlacement.BeforeOpen(),Dock,()=>{
      if(paused||exiting||!Replaced)return false;
      returnFocusUntil=watch.ElapsedMilliseconds+125;
      if(files!=null&&files==browser&&files.IsVisible&&files.IsEnabled&&files.WindowState!=WindowState.Minimized)
       return files.Activate();
      return WindowOps.ReturnFromFlyout(prior);
     });
    }
    if(opensQuick){
     // Explorer's transient input site can become foreground for one tick
     // before ShellHost. Remember the document before dispatching to UIA.
     var initial=WindowOps.Foreground;
     var initialTask=Tasks.FirstOrDefault(t=>t.Handle==initial&&!t.Minimized);
     if(initialTask!=null||!Platform.Own(initial))beforeQuick=initialTask;
     if(Replaced&&Dock.IsVisible)quickPlacement.Begin(Dock);
    }
    bool ok=await Task.Run(()=>Platform.Open(command));
    if(opensQuick&&!ok)quickPlacement.Cancel();
    if(command=="tray"){
     if(!ok||paused||exiting||!Replaced)overflow.Cancel();
     else if(overflow.Tracking)overflow.Poll(Dock);
    }
    if(!ok&&!exiting)Message("此入口当前不可用。可在任务栏模式中手动切回原生任务栏。");
    if(command=="desktop")nextList=0;
   }finally{commandPending=false;}
  }
  static void Visible(Window w,bool show){
    if(show){
     if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
     if(!w.IsVisible)w.Show();
    }else if(w.IsVisible)w.Hide();
  }
  void HideBars(bool preserveBlend=false){
   if(acceptDismissal){Platform.ClickToDismiss(Dock,false);acceptDismissal=false;}
   StopFrames();overflow.Cancel();quickPlacement.Cancel();if(!preserveBlend)session?.ClearBlend();
   Visible(Dock,false);
  }
  static Rect Zone(Window w)=>new Rect(w.Left,w.Top,w.Width,w.Height);
  public void Arrange(bool saved){
   Dock.Dismiss();
   if(!saved){Message("无法保存 Dock 排列，已保留原来的固定项。");return;}
   Pins=Order.Pins();DockArt.Warm(Pins);Dock.Update(true);
   if(board?.Tab==4)board.ShowTab(4);
  }
  public async void Keep(TaskItem item){
   Dock.Dismiss();if(smoke||item==null||exiting)return;
   var pin=await Task.Run(()=>DockOrder.FromWindow(item));
   if(exiting)return;
   if(pin==null){Message("该窗口没有可安全重开的应用入口。");return;}
   Arrange(Order.Change(pin,true));
  }
  IntPtr remembered;
  int recentTicket;
  async void RememberActive(){
   if(smoke||!Order.ShowRecent||remembered==Active)return;
   var item=Tasks.FirstOrDefault(t=>t.Handle==Active&&!t.Minimized);
   if(item==null||Pins.Any(p=>p.Matches(item)))return;
   int ticket=++recentTicket;remembered=Active;
   var pin=await Task.Run(()=>DockOrder.FromWindow(item));
   if(!exiting&&ticket==recentTicket)Order.Remember(pin);
  }
  Task<bool> OpenDownload(string path){
   if(!SeparateFiles||!Replaced||SkipTasks||!DefaultFiles)return Task.FromResult(false);
   return FilePeer.Send(path,FileRoute.Select);
  }
  bool SkipTasks=>exiting||covered||paused||session?.Dormant==true;
  async void RefreshTasks(){
   if(pending||SkipTasks)return;
   pending=true;
   try{
    var now=watch.ElapsedMilliseconds;
    var cached=now>=nextIdentity?null:Tasks.ToArray();
    if(cached==null)nextIdentity=now+45000;
    var tasks=await Task.Run(()=>WindowOps.Sample(cached));bool pinsChanged=false;
    if(SkipTasks)return;
    if(!smoke&&watch.ElapsedMilliseconds>=nextPinCheck){
      nextPinCheck=watch.ElapsedMilliseconds+5500;
      var data=TaskPins.Data();
      if(pinOrder==null||data==null||!data.SequenceEqual(pinOrder)){
        var pins=await Task.Run(()=>TaskPins.Read(data));
        if(!SkipTasks){
          pinsChanged=true;Order.ReadPins(pins);Pins=Order.Pins();pinOrder=data;DockArt.Warm(Pins);
        }
      }
    }
    if(SkipTasks)return;
    edges?.Sync(tasks);
    var mine=OwnFile();if(mine!=null)tasks.Insert(0,mine);
    bool same=Tasks.Count==tasks.Count&&Tasks.Zip(tasks,(a,b)=>a.Handle==b.Handle&&a.Pid==b.Pid&&a.Title==b.Title&&a.Minimized==b.Minimized&&a.Key==b.Key&&a.AppPid==b.AppPid&&a.ModelId==b.ModelId).All(x=>x);
    Tasks=tasks;if(!same)board?.RefreshTasks();RememberActive();if(!same||pinsChanged)Dock.Update(false);
   }catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
   finally{pending=false;}
  }
  // A fullscreen client already owns the entire Dock monitor. Do not open
  // its process for metering, enumerate tasks, inspect pins or rebuild art.
  // Only the normal session/shortcut safety checks and window bounds remain.
  internal bool YieldFullscreen(bool full){
   if(full==covered)return full;
   covered=full;
   if(full){
    inputs.Release();downloads.Clear();bottomUntil=fullscreenReveal=0;
    HideBars();
    if(Theme.Adaptive)ApplyBudget(true);
    budget.SuspendSamples();
   }else{
    nextIdentity=nextClock=nextList=nextPinCheck=0;
    ApplyBudget(budget.Quiet);
   }
   return full;
  }
  void Tick(){
   if(exiting)return;
   long now=watch.ElapsedMilliseconds;
   CheckGraphics(now);
   if(!paused&&session?.Dormant!=true)Dock.RecoverEdge();
   bool was=Replaced;session?.Poll();
   if(!smoke&&Theme.WinE&&(now>=nextShortcutCheck||session?.Dormant==true&&filesShortcut!=null)){
     var before=filesShortcut;
     RefreshShortcut();
     if(before!=null&&before==filesShortcut&&!before.Ready){
      StopShortcut();Theme.WinE=false;Theme.Save();
      Message("Win+E 暂时无法接入，已交还 Windows。文件夹关联不受影响。");
     }
     if(before!=filesShortcut)RefreshFileControls();
   }
   Dock.ValidateSpring();
   if(overflow.Tracking)overflow.Poll(Dock);
   if(was!=Replaced)Dock.Place();
   if(was!=Replaced||lastLimited!=LimitedSpace){
     lastLimited=LimitedSpace;if(board?.Tab==4)board.ShowTab(4);
   }
   if(paused||session?.Dormant==true){downloads.Clear();inputs.Release();HideBars();ParkPolling();return;}
   // A fullscreen file window on a second display does not cover this Dock.
   bool coversDock=!smoke&&mission==null&&WindowOps.Fullscreen;
   bool filesFull=SeparateFiles?coversDock&&FilePeer.IsFull(WindowOps.Foreground):browser?.Immersive==true&&browser.IsActive;
   if(YieldFullscreen(coversDock&&!filesFull))return;
   if(!smoke&&!paused){
    bool hold=budget.Poll(now,WindowOps.Foreground,Theme.Adaptive);
    ApplyBudget(hold);
   }
   if(!paused&&edges!=null&&Theme.OuterEdges!=0&&now>=nextList){
     nextList=now+RefreshInterval;RefreshTasks();
   }
   if(mission!=null||now<grace){HideBars();return;}
   Dock.FlushDeferredLayout();
   if(!smoke&&filesFull){
     session?.ClearBlend();
     if(Theme.Edge)Dock.SetEdgePinned(false);
     var cursor=Platform.Cursor;
     if(Dock.Busy||overflow.Tracking||cursor.Y>=SystemParameters.PrimaryScreenHeight-2&&
        cursor.Y<=SystemParameters.PrimaryScreenHeight&&cursor.X>=Dock.Left&&cursor.X<Dock.Left+Dock.Width)
       fullscreenReveal=now+680;
     Visible(Dock,Replaced&&now<fullscreenReveal);ScheduleFrames();return;
   }
   fullscreenReveal=0;
   if(!smoke&&!Replaced){
     HideBars();
     if(board?.Tab==0&&now>=nextList){nextList=now+1000;RefreshTasks();}
     return;
   }
   if(work!=Platform.Area){work=Platform.Area;Dock.Update(true);}
   // Returning focus from Explorer may briefly leave no foreground HWND
   // on this very tick. Keep the last frame only during our own hand-off.
   // Session suspension, pause, switching the taskbar and lock win above.
   if(!smoke&&Dock.IsVisible&&(overflow.OpeningFromBar||
       now<returnFocusUntil&&WindowOps.Foreground==IntPtr.Zero))return;
   bool quick=false;
   if(!smoke&&Replaced&&Theme.Edge)quickPlacement.Observe(Dock);
   var placing=smoke?IntPtr.Zero:quickPlacement.Poll(Dock);
   bool typing=!smoke&&inputs.Poll(now,Zone(Dock),Platform.Dpi,Dock.IsVisible&&!Dock.EdgeIdle);
   if(!smoke&&(typing||(ShellState.ShouldSuppress(out quick,Zone(Dock),Platform.Dpi)&&!overflow.IsForeground)||ShellState.ShouldYield(Rect.Empty,Rect.Empty,Zone(Dock),Platform.Dpi,placing))){
     downloads.Clear();HideBars(WindowOps.Foreground!=IntPtr.Zero);bottomUntil=0;
     if(board?.Tab==0&&now>=nextList){nextList=now+1000;RefreshTasks();}
     return;
   }
   if(quick)lastQuick=now;
   // Windows dismisses Quick Settings on an activating outside click.
   // The Dock remains non-activating everywhere else.
   if(quick!=acceptDismissal){Platform.ClickToDismiss(Dock,quick);acceptDismissal=quick;}
   IntPtr front=WindowOps.ForegroundWindow,fg=WindowOps.ForegroundOwner(front);
   bool desk=Platform.Desktop(fg);
   // Restore/maximize may leave the same HWND in front. Ignore a single
   // focus gap and keep the current pose across native menu hand-offs.
   if(!smoke&&Theme.Edge&&!quick&&!overflow.Tracking&&!commandPending&&
      (front!=IntPtr.Zero||Active==IntPtr.Zero))
     Dock.SetEdgePinned(desk||!WindowOps.MaximizedOnDock(front));
   if(!quick&&!commandPending){
     if(desk){if(now-lastQuick>500)beforeQuick=null;}
     else if(!overflow.Tracking){
      foreach(var task in Tasks)if(task.Handle==fg&&!task.Minimized){beforeQuick=task;break;}
     }
   }
   if(!smoke&&Replaced)downloads.Observe(fg,showDownload);
   if(fg!=Active){
     bool external=!desk&&!Platform.Own(fg);
     if(Active!=IntPtr.Zero&&external)bottomUntil=0;
     Active=fg;RememberActive();Dock.Update(false);
     if(!quick&&external)nextList=Math.Min(nextList,now+180);
   }
   if(now>=nextList){nextList=now+RefreshInterval;RefreshTasks();}
   network?.Refresh(now);
   if(now>=nextClock){
    Dock.SetTime(DateTime.Now);onBattery=Platform.Battery;nextClock=now+4000;
   }
   var p=Platform.Cursor;
   bool always=Theme.Avoid==2||smoke;
   bool normal=Theme.Avoid==0;
   // The Dock owns the lower screen edge. Full-screen surfaces take priority.
   if(p.Y<=SystemParameters.PrimaryScreenHeight&&p.Y>=SystemParameters.PrimaryScreenHeight-12&&p.X>Dock.Left&&p.X<Dock.Left+Dock.Width)bottomUntil=now+1600;
   if(Dock.Busy||overflow.Tracking)bottomUntil=now+580;
   bool showDock=smoke||Replaced&&(Theme.Edge||always||desk||quick||now<bottomUntil||normal&&!Platform.Bounds(fg).IntersectsWith(Zone(Dock)));
   Visible(Dock,showDock);
   // Flyouts own a transparent native host all the way down to the
   // work-area edge. Keep the last application fill during their animation.
   if(!showDock||(!quick&&!overflow.Tracking&&now-lastQuick>380))session?.Blend(fg,showDock);
   ScheduleFrames();
  }
  bool lastLimited;
  int RefreshInterval=>Dock.Busy||board?.Tab==0?820:Theme.Quiet?5400:onBattery&&Theme.PowerSave?3700:2650;
  public void ScreenChanged(){
   if(exiting)return;
   var primary=Forms.Screen.PrimaryScreen;
   if(primary!=null&&SystemParameters.PrimaryScreenWidth>1)Platform.Dpi=primary.Bounds.Width/SystemParameters.PrimaryScreenWidth;
   work=Platform.Area;nextList=nextPinCheck=nextClock=0;
   overflow.Cancel();Dock.Dismiss();Dock.Update(true);
  }
  long fullscreenReveal;
 }
}
