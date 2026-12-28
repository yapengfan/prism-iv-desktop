using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Forms=System.Windows.Forms;

namespace Prism {
 // The bar is lent to Prism only while the main dispatcher is alive. The helper
 // owns the visibility change. It is not a service and stores no Windows setting.
 internal sealed class TaskbarSession:IDisposable {
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowW(string name,string title);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int RegisterWindowMessageW(string name);
  [DllImport("wtsapi32.dll")] static extern bool WTSRegisterSessionNotification(IntPtr hwnd,uint flags);
  [DllImport("wtsapi32.dll")] static extern bool WTSUnRegisterSessionNotification(IntPtr hwnd);
  [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int command);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint id);
  [StructLayout(LayoutKind.Sequential)]struct Edges{public int L,T,R,B;}
  [StructLayout(LayoutKind.Sequential)]struct BarData{public int Size; public IntPtr Window;public uint Callback,Edge;public Edges Rect;public IntPtr Parameter;}
  [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint message,ref BarData data);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x,int y,int w,int h,uint flags);
  const int BarMessage=0x8000+614;
  readonly Host owner;
  HwndSource slot;
  DockBlend blend;
  Process guard;
  EventWaitHandle stop,pulse,hidden,compact,regular,limited;
  bool reserved,updating,requested,retiring,disposed;
  bool locked,suspended,listening,shellRestart,screenChanged;
  int taskbarCreated;
  public bool Dormant=>locked||suspended;
  internal bool CanPark=>guard==null&&!retiring&&!Active;
  readonly Stopwatch clock=Stopwatch.StartNew();
  static readonly int[] Backoff={1000,3000,8000};
  long touch,started,activeSince,retireSince,nextStart,lastCheck;
  int retries,waiting,published=-1;
  long nextAccent;
  IntPtr leasedBar,candidate;
  uint leasedPid,candidatePid;
  internal int LastErrorCode{get;private set;}
  string layout;
  public bool Active{get;private set;}
  public bool Limited=>Theme.Edge&&Active&&limited?.WaitOne(0)==true;
  public string Error{get;private set;}
  public TaskbarSession(Host host){owner=host;}
  static string Name(Guid key)=>@"Local\WindUI.Prism.Dock."+key.ToString("N");
  static IntPtr Native(){
   var h=FindWindowW("Shell_TrayWnd",null);
   if(h==IntPtr.Zero||GetWindowThreadProcessId(h,out uint pid)==0)return IntPtr.Zero;
   try{using(var p=Process.GetProcessById((int)pid))
     return String.Equals(p.ProcessName,"explorer",StringComparison.OrdinalIgnoreCase)?h:IntPtr.Zero;
   }catch{return IntPtr.Zero;}
  }
  static bool SameBar(IntPtr h,uint pid)=>h!=IntPtr.Zero&&pid!=0&&
    FindWindowW("Shell_TrayWnd",null)==h&&GetWindowThreadProcessId(h,out uint current)!=0&&current==pid;
  static void ShowOriginal(IntPtr h,uint pid,bool pendingHide=false){
   // When Explorer is busy a queued hide may not have taken effect yet.
   // Queue its matching show after it even if the bar is still visible.
   if(!SameBar(h,pid)||Native()!=h||(!pendingHide&&IsWindowVisible(h)))return;
   ShowWindowAsync(h,4); // SW_SHOWNOACTIVATE
   for(int i=0;i<10&&!IsWindowVisible(h);i++)Thread.Sleep(20);
   if(!IsWindowVisible(h)&&SameBar(h,pid))ShowWindowAsync(h,8);
  }
  internal static int Guard(string[] args){
   if((args.Length!=3&&args.Length!=4)||!int.TryParse(args[1],out int pid)||!Guid.TryParseExact(args[2],"N",out Guid id))return 1;
   var key=Name(id);
   IntPtr source=args.Length==4&&long.TryParse(args[3],out long handle)?new IntPtr(handle):IntPtr.Zero;
   try{
    using(var main=Process.GetProcessById(pid))
    using(var self=Process.GetCurrentProcess())
    using(var halt=EventWaitHandle.OpenExisting(key+".quit"))
    using(var heartbeat=EventWaitHandle.OpenExisting(key+".beat"))
    using(var ready=EventWaitHandle.OpenExisting(key+".hidden"))
    using(var peek=EventWaitHandle.OpenExisting(key+".edge"))
    using(var normal=EventWaitHandle.OpenExisting(key+".standard"))
    using(var conflict=EventWaitHandle.OpenExisting(key+".limited")){
      if(main.SessionId!=self.SessionId||!String.Equals(main.MainModule.FileName,self.MainModule.FileName,StringComparison.OrdinalIgnoreCase))return 2;
      var h=Native();if(h==IntPtr.Zero||!IsWindowVisible(h)||GetWindowThreadProcessId(h,out uint shell)==0)return 3;
      var work=new EdgeWorkArea();
      var tint=new DesktopAccent();var accentWatch=Stopwatch.StartNew();long updateAt=2500;
      var alive=Stopwatch.StartNew();var retry=Stopwatch.StartNew();int attempts=0,failures=0;
      int high=0;
      GuiSample? emergency=null;
      bool touched=false,peeking=false,hadReservation=false;
      var waitEdge=new WaitHandle[]{halt,peek};
      var front=IntPtr.Zero;
      try{
       do{
         if(main.HasExited||halt.WaitOne(0))break;
         if(heartbeat.WaitOne(0)){alive.Restart();high=0;}
         // A blocked dispatcher may no longer run its own safety check.
         // Only probe this verified parent on a missed heartbeat.
         long missed=alive.ElapsedMilliseconds;
         if(missed>=1800){
           var sample=GuiSample.Read(main.Handle);
           if(GraphicsPressure.Unsafe(sample,ref high)||missed>9000&&!sample.Available){
             emergency=sample;return GraphicsPressure.GuardExit;
           }
           if(missed>9000)return 8;
         }
         if(!SameBar(h,shell))return 4;
         if(IsWindowVisible(h)){
            if(retry.ElapsedMilliseconds>5000){retry.Restart();attempts=0;}
            // Native flyouts can reveal the bar briefly. Distinguish repeated
            // successful hides from an unresponsive or contested taskbar.
            if(++attempts>12||Native()!=h)return 5;
            if(!ShowWindowAsync(h,0))return 6;
            touched=true;
            for(int i=0;i<14&&IsWindowVisible(h);i++)Thread.Sleep(20);
            if(!SameBar(h,shell))return 4;
            if(!IsWindowVisible(h)){ready.Set();failures=0;}
            else if(++failures>=4)return 5;
         }else{
           if(touched&&!ready.WaitOne(0))ready.Set();
           failures=0;
         }
         if(!IsWindowVisible(h)&&SameBar(h,shell)){
           bool entering=!peeking&&peek.WaitOne(0);
           if(entering&&hadReservation){
             // Let Explorer complete the pending AppBar removal before the
             // first claim. The active/hidden handles are checked again.
             if(halt.WaitOne(85))break;
             if(!SameBar(h,shell)||IsWindowVisible(h))continue;
           }
           peeking=peek.WaitOne(0);
           if(peeking){
             hadReservation=false;
             normal.Reset();
             var native=EdgeWorkArea.Taskbar(h);
             var current=GetForegroundWindow();
             if(work.Expand(native)){
               conflict.Reset();
               if(current!=front&&current!=IntPtr.Zero&&EdgeWorkArea.Current().Bottom>native.Top)
                 WindowOps.CheckAreaOnActivation(current,native.Top);
             }else conflict.Set();
             front=current;
           }else if(work.Release()){normal.Set();conflict.Reset();front=IntPtr.Zero;hadReservation=true;}
           // Let the initial Explorer layout settle before leasing outline
           // styles. Keep the existing hands-off rule for external edits.
           if(source!=IntPtr.Zero&&accentWatch.ElapsedMilliseconds>=updateAt){
             updateAt=accentWatch.ElapsedMilliseconds+1200;
             try{tint.Check(shell,pid,source);}catch{}
           }
         }
       }while(peeking? !halt.WaitOne(275) : WaitHandle.WaitAny(waitEdge,275)!=0);
      }finally{
       try{tint.Release();}catch{}
       work.Release();
       if(touched)ShowOriginal(h,shell,failures!=0);
       if(!touched||!SameBar(h,shell)||IsWindowVisible(h))ready.Reset();
       if(emergency.HasValue)GraphicsPressure.RecordGuard(emergency.Value);
      }
    }
    return 0;
   }catch{return 7;}
  }
  public void Start(){
    if(slot!=null||disposed)return;
    // The noninteractive reservation is separate from the shaped, centered Dock.
    var cfg=new HwndSourceParameters("Prism Work Area"){WindowStyle=unchecked((int)0x80000000),ExtendedWindowStyle=0x08000000|0x80|0x20,UsesPerPixelOpacity=true,Width=1,Height=1};
    slot=new HwndSource(cfg);slot.AddHook(Hook);blend=new DockBlend(slot);
    taskbarCreated=RegisterWindowMessageW("TaskbarCreated");
    listening=WTSRegisterSessionNotification(slot.Handle,0);
  }
  public void ClearBlend()=>blend?.Clear();
  public void Blend(IntPtr fg,bool visible){
    if(!visible||!Active||(!Theme.Edge&&(!Theme.BlendDock||!reserved))){ClearBlend();return;}
    var screen=Forms.Screen.PrimaryScreen.Bounds;
    var work=Platform.Area;double d=Platform.Dpi;
    var area=System.Drawing.Rectangle.FromLTRB((int)Math.Round(work.Left*d),(int)Math.Round(work.Top*d),
       (int)Math.Round(work.Right*d),(int)Math.Round(work.Bottom*d));
    bool gapOnly=Theme.Edge&&area.Bottom>=screen.Bottom-2;
    if(Theme.Edge){
      var native=EdgeWorkArea.Taskbar(leasedBar);
      if(IsWindowVisible(leasedBar)||native.IsEmpty){ClearBlend();return;}
      // Some clients react to the workspace change a frame later or keep
      // the original shell inset. Paint just the exposed wallpaper until
      // their frame reaches the new work area. Never cover another app.
      if(gapOnly){
        if(WindowOps.CoversWorkspace(fg,area)){ClearBlend();return;}
        area=System.Drawing.Rectangle.FromLTRB(area.Left,area.Top,area.Right,native.Top);
      }
      if(!EdgeWorkArea.Plan(screen,area,native,out _)){ClearBlend();return;}
    }
    var maxHeight=(int)Math.Ceiling((owner.Dock.Height+22)*d);
    blend?.Update(fg,screen,area,d,screen.Bottom-area.Bottom<=maxHeight,gapOnly);
  }
  IntPtr Hook(IntPtr h,int m,IntPtr w,IntPtr l,ref bool handled){
   if(m==BarMessage&&w.ToInt32()==1&&!updating&&reserved)layout=null;
   // Defer all work to the normal poll. A shell callback may itself be sent
   // synchronously by SHAppBarMessage. Never recurse into the shell here.
   if(m==taskbarCreated&&m!=0){shellRestart=screenChanged=true;}
   if(m==0x007e||m==0x02e0)screenChanged=true; // display or DPI changed
   if(m==0x02b1||m==0x0218)OnSessionMessage(m,w.ToInt32());
   return IntPtr.Zero;
  }
  internal void OnSessionMessage(int m,int reason){
   bool sleeping=Dormant;
   if(m==0x02b1){
    if(reason==7)locked=true;
    if(reason==8){locked=suspended=false;screenChanged=true;}
   }
   if(m==0x0218){
    if(reason==4)suspended=true;
    if(reason==6||reason==7||reason==18){suspended=false;screenChanged=true;}
   }
   // Restart the Dispatcher timer only. Do not call the shell from its hook.
   if(sleeping&&!Dormant)owner?.ResumePolling();
  }
  BarData Data()=>new BarData{Size=Marshal.SizeOf(typeof(BarData)),Window=slot.Handle,Callback=BarMessage,Edge=3};
  bool Reserve(){
    var main=Forms.Screen.PrimaryScreen;if(main==null||slot==null)return false;
    // Enter once when the mode changes, never on hover. The guard temporarily
    // releases the native bottom inset, and acknowledges a return to normal
    // before we register the regular Dock reservation again.
    if(Theme.Edge){
     if(reserved){ClearBlend();reserved=false;var old=Data();SHAppBarMessage(1,ref old);layout=null;}
     if(!compact.WaitOne(0)){regular.Reset();compact.Set();}
     return true;
    }
    if(compact.WaitOne(0))compact.Reset();
    if(!regular.WaitOne(0))return true;
    var screen=main.Bounds;
    var d=Platform.Dpi;
    var height=(int)Math.Ceiling((owner.Dock.Height+18)*d);
    var spec=screen.ToString()+":"+height;
    if(layout==spec||updating)return reserved;
    updating=true;
    try{
     var a=Data();
     if(!reserved)reserved=SHAppBarMessage(0,ref a)!=UIntPtr.Zero;
     if(!reserved)return false;
     a.Rect=new Edges{L=screen.Left,R=screen.Right,T=screen.Bottom-height,B=screen.Bottom};
     if(SHAppBarMessage(2,ref a)==UIntPtr.Zero)return false;
     // Explorer may still reserve the original bar after it has been hidden.
     // Reserve only the shortfall between that inset and the height of our Dock.
     a.Rect.T=Math.Min(a.Rect.B-1,screen.Bottom-height);
     if(SHAppBarMessage(3,ref a)==UIntPtr.Zero||a.Rect.R<=a.Rect.L||a.Rect.B<=a.Rect.T)return false;
     if(blend?.Visible!=true)
       SetWindowPos(slot.Handle,IntPtr.Zero,a.Rect.L,a.Rect.T,Math.Max(1,a.Rect.R-a.Rect.L),Math.Max(1,a.Rect.B-a.Rect.T),0x14);
     layout=spec;return true;
    }finally{updating=false;}
  }
  void ReleaseArea(){
   ClearBlend();
   bool wasActive=Active;
   Active=false;
   if(reserved&&slot!=null){reserved=false;var a=Data();SHAppBarMessage(1,ref a);}
   layout=null;
   if(wasActive)owner.Dock.Place();
  }
  // Keep the old guard and its named events until exit has been confirmed.
  // In particular, Set(false); Set(true) must never overlap two guards.
  void Reap(){
   if(guard!=null&&!guard.HasExited)return;
   if(hidden!=null&&hidden.WaitOne(0))ShowOriginal(leasedBar,leasedPid);
   guard?.Dispose();guard=null;retiring=false;leasedBar=IntPtr.Zero;leasedPid=0;
   pulse?.Dispose();hidden?.Dispose();stop?.Dispose();pulse=hidden=stop=null;
   compact?.Dispose();regular?.Dispose();limited?.Dispose();compact=regular=limited=null;
  }
  void StandDown(){
   if(guard!=null&&!retiring){
    retiring=true;retireSince=clock.ElapsedMilliseconds;stop.Set();
   }
   ReleaseArea();Reap();
  }
  void StopRetry(int code){
   if(!requested)return;
   requested=false;LastErrorCode=code;
   Error="任务栏接管已停止（"+code+"），请在任务栏模式中重试。";
   owner.Message(Error);
  }
  void Lost(int code){
   StandDown();
   if(!requested)return;
   LastErrorCode=code;
   if(code==GraphicsPressure.GuardExit){
    requested=false;owner.ParkForGraphics(GuiSample.Current());return;
   }
   if(code==1||code==2||retries>=Backoff.Length){StopRetry(code);return;}
   Error="正在恢复 Dock（"+code+"）";
   candidate=IntPtr.Zero;waiting=0;
   nextStart=lastCheck=clock.ElapsedMilliseconds+Backoff[retries++];
  }
  public void Set(bool enable){
    if(disposed)return;
    if(!enable){requested=false;Error=null;StandDown();return;}
    if(slot==null||requested)return;
    requested=true;retries=waiting=LastErrorCode=0;Error=null;
    candidate=IntPtr.Zero;nextStart=lastCheck=clock.ElapsedMilliseconds;
    if(guard==null)TryStart(lastCheck);
  }
  void TryStart(long now){
    if(!requested||Dormant||guard!=null||slot==null||now<nextStart)return;
    int elapsed=(int)Math.Min(450,Math.Max(0,now-lastCheck));lastCheck=now;
    // Locked desktops and sleep never burn launch attempts. Allow Explorer
    // to recreate its window. After 30 s retry at most once every five seconds.
    if(GetForegroundWindow()==IntPtr.Zero){candidate=IntPtr.Zero;return;}
    waiting+=elapsed;
    var h=FindWindowW("Shell_TrayWnd",null);
    if(h==IntPtr.Zero||!IsWindowVisible(h)||GetWindowThreadProcessId(h,out uint pid)==0){
     if(waiting>=30000){nextStart=now+5000;Error="正在等待 Windows 任务栏恢复。";}
     candidate=IntPtr.Zero;return;
    }
    if(h!=candidate||candidatePid!=pid){candidate=h;candidatePid=pid;return;}
    if(Native()!=h||!SameBar(h,pid))return;
    leasedBar=h;leasedPid=pid;
    try{
      var token=Guid.NewGuid();string key=Name(token);
      stop=new EventWaitHandle(false,EventResetMode.ManualReset,key+".quit");
      pulse=new EventWaitHandle(true,EventResetMode.AutoReset,key+".beat");
      hidden=new EventWaitHandle(false,EventResetMode.ManualReset,key+".hidden");
      compact=new EventWaitHandle(Theme.Edge,EventResetMode.ManualReset,key+".edge");
      regular=new EventWaitHandle(!Theme.Edge,EventResetMode.ManualReset,key+".standard");
      limited=new EventWaitHandle(false,EventResetMode.ManualReset,key+".limited");
      using(var main=Process.GetCurrentProcess()){
       started=touch=clock.ElapsedMilliseconds;
       published=-1;PublishAccent();
       guard=Process.Start(new ProcessStartInfo(main.MainModule.FileName,"--bar-guard "+main.Id+" "+token.ToString("N")+" "+slot.Handle.ToInt64()){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden});
       if(guard==null)throw new InvalidOperationException();
      }
    }catch{Lost(10);}
  }
  public void PublishAccent(){
    if(slot==null)return;
    var color=DesktopAccent.ColorValue();
    if(color!=published){DesktopAccent.Publish(slot.Handle,color);published=color;}
  }
  public void Poll(){
    if(disposed)return;
    long now=clock.ElapsedMilliseconds;
    if(Dormant){
     if(guard!=null&&!retiring)StandDown();else if(retiring)Reap();
     waiting=0;lastCheck=now;return;
    }
    if(now>=nextAccent&&requested){PublishAccent();nextAccent=now+1100;}
    if(screenChanged){
     screenChanged=false;layout=null;ClearBlend();
     if(shellRestart){
      shellRestart=false;
      if(guard!=null&&!SameBar(leasedBar,leasedPid))StandDown();
      retries=0;
     }
     nextStart=lastCheck=now;waiting=0;candidate=IntPtr.Zero;
     owner.ScreenChanged();
    }
    if(retiring){
     Reap();
     if(retiring){if(now-retireSince>6500)StopRetry(11);return;}
    }
    if(!requested)return;
    if(guard==null){TryStart(now);return;}
    if(guard.HasExited){int code=guard.ExitCode;Lost(code==0?12:code);return;}
    if(!SameBar(leasedBar,leasedPid)){Lost(4);return;}
    if(now-touch>=650){pulse.Set();touch=now;}
    if(!Active){
     if(hidden.WaitOne(0)&&!IsWindowVisible(leasedBar)){
      if(!Reserve()){Lost(13);return;}
      Active=true;activeSince=now;Error=null;owner.Dock.Place();
     }else if(now-started>6500){Lost(9);return;}
    }
    if(Active){
     if(now-activeSince>=60000)retries=0;
     if(!Reserve())Lost(13);
    }
  }
  public void Dispose(){
    if(disposed)return;
    disposed=true;requested=false;
    StandDown();
    if(guard!=null){
     try{guard.WaitForExit(780);}catch{}
     Reap();
     // A delayed helper retains its own signalled stop handle. This disposed
     // session cannot start a successor; the helper also monitors parent exit.
     if(guard!=null){guard.Dispose();guard=null;pulse.Dispose();hidden.Dispose();stop.Dispose();compact.Dispose();regular.Dispose();limited.Dispose();}
    }
    if(slot==null)return;
    if(listening)WTSUnRegisterSessionNotification(slot.Handle);
    slot.RemoveHook(Hook);slot.Dispose();slot=null;blend=null;
  }
 }
}
