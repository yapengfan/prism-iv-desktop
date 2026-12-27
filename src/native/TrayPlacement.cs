using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Drawing=System.Drawing;
using Forms=System.Windows.Forms;

namespace Prism {
 // Use the same validated window for Dock and Win+A. Keep the native
 // control centre, horizontal anchor, keyboard focus and input.
 internal sealed class QuickPlacement {
  [StructLayout(LayoutKind.Sequential)]struct Box { public int l,t,r,b; }
  [DllImport("user32.dll")]static extern int GetWindowRgnBox(IntPtr window,out Box box);
  readonly Stopwatch watch=new Stopwatch();
  readonly DispatcherTimer opening=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(16)};
  Shelf source;
  IntPtr panel,observed;
  // One positioning budget per appearance, regardless of how it opened.
  public void Observe(Shelf shelf){
   var current=ShellState.QuickWindow(out _);
   if(current==IntPtr.Zero){observed=IntPtr.Zero;return;}
   if(observed==current)return;
   observed=current;
   if(watch.IsRunning||!shelf.IsVisible||!Theme.Edge)return;
   source=shelf;watch.Restart();opening.Start();
  }
  int attempts;
  long next;
  internal QuickPlacement(){
   opening.Tick+=(s,e)=>{
    if(watch.ElapsedMilliseconds>=410)opening.Stop();
    if(source!=null)Poll(source);
   };
  }
  public void Begin(Shelf shelf){
   Cancel();
   if(Theme.Edge&&shelf.IsVisible&&ShellState.QuickWindow(out _)==IntPtr.Zero){
    source=shelf;watch.Start();opening.Start();
   }
  }
  public void Cancel(){opening.Stop();source=null;watch.Reset();attempts=0;next=0;panel=IntPtr.Zero;}
  internal static Drawing.Rectangle Destination(Drawing.Rectangle area,Drawing.Rectangle dock,Drawing.Rectangle fly,double scale,
                                             Drawing.Rectangle clip=default){
   if(scale<=0||fly.Width<96||fly.Height<96||fly.Width>area.Width*.8||fly.Height>area.Height||
      fly.Left<area.Left||fly.Right>area.Right||fly.Right<=dock.Left||fly.Left>=dock.Right||
      fly.Bottom<=dock.Top||fly.Top>=dock.Bottom)return Drawing.Rectangle.Empty;
   int y=dock.Top-(int)Math.Ceiling(9*scale)-fly.Height;
   if(y>=area.Top)return new Drawing.Rectangle(fly.X,y,fly.Width,fly.Height);
   // The shell keeps the visible region in host-relative pixels even when
   // the host is resized. Move only its empty top margin offscreen. Wait
   // for the region to settle rather than guessing which controls will fit.
   if(fly.Top<area.Top||fly.Height<area.Height*.88||clip.Width<=0||clip.Height<=0||
      clip.Left<0||clip.Right>fly.Width||clip.Bottom>fly.Height||clip.Top+y<area.Top)
      return Drawing.Rectangle.Empty;
   return new Drawing.Rectangle(fly.X,y,fly.Width,fly.Height);
  }
  public IntPtr Poll(Shelf shelf){
   if(!watch.IsRunning)return IntPtr.Zero;
   if(!shelf.IsVisible||!Theme.Edge||watch.ElapsedMilliseconds>2400){Cancel();return IntPtr.Zero;}
   var h=ShellState.QuickWindow(out var rect);
   if(panel!=IntPtr.Zero&&h!=panel){Cancel();return IntPtr.Zero;}
   if(h==IntPtr.Zero)return IntPtr.Zero;
   panel=h;
   var d=VisualTreeHelper.GetDpi(shelf).DpiScaleX;
   var pos=shelf.PointToScreen(new Point(0,0));
   var dock=new Drawing.Rectangle((int)Math.Round(pos.X),(int)Math.Round(pos.Y),
     (int)Math.Round(shelf.Width*d),(int)Math.Round(shelf.Height*d));
   var area=Forms.Screen.PrimaryScreen.Bounds;
   if(rect.Bottom<=dock.Top){
    if(attempts>0)opening.Stop();
    return IntPtr.Zero;
   }
   var clip=GetWindowRgnBox(h,out var b)>1
       ?Drawing.Rectangle.FromLTRB(b.l,b.t,b.r,b.b):Drawing.Rectangle.Empty;
   var to=Destination(area,dock,rect,d,clip);
   if(to.IsEmpty)return watch.ElapsedMilliseconds<650?h:IntPtr.Zero;
   if(watch.ElapsedMilliseconds<next)return h;
   next=watch.ElapsedMilliseconds+105;
   if(++attempts>4||ShellState.QuickWindow(out var check)!=h||!check.Equals(rect)||!TrayPlacement.Move(h,to)){
    Cancel();return IntPtr.Zero;
   }
   return h;
  }
 }
 // Only the overflow opened by this Dock may be moved. Keep Explorer's own
 // icons, menu ownership, focus, dimensions, hit targets and dismissal logic.
 internal sealed class TrayPlacement {
  [DllImport("user32.dll", CharSet=CharSet.Unicode)]static extern IntPtr FindWindowW(string cls,string title);
  [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Box r);
  [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int hgt,uint flags);
  [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int a,out int v,int n);
  [StructLayout(LayoutKind.Sequential)]struct Box { public int l,t,r,b; }
  static readonly string[] Classes={"TopLevelWindowForOverflowXamlIsland","NotifyIconOverflowWindow"};
  readonly Stopwatch wait=new Stopwatch();
  readonly DispatcherTimer opening=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(18)};
  Shelf dock;
  Func<bool> returnFocus;
  long nextMove;
  long pollUntil;
  IntPtr current;
  uint source;
  int tries;
  internal TrayPlacement(){
   opening.Tick+=(s,e)=>{
    if(wait.ElapsedMilliseconds>=pollUntil)opening.Stop();
    if(Tracking)Poll(dock);
   };
  }
  internal bool IsForeground=>current!=IntPtr.Zero&&current==GetForegroundWindow()&&Overflow(source)==current;
  // During an explicit request Explorer moves focus to its hidden taskbar
  // before the XAML overflow is visible. Do not cancel positioning here.
  internal bool OpeningFromBar {
   get{
    if(!Tracking||current!=IntPtr.Zero||wait.ElapsedMilliseconds>480)return false;
    var active=GetForegroundWindow();
    if(active==IntPtr.Zero)return true;
    if(GetWindowThreadProcessId(active,out uint pid)==0||pid!=source)return false;
    return active==FindWindowW("Shell_TrayWnd",null)&&!IsWindowVisible(active)||
           active==Overflow(source);
   }
  }
  internal bool DismissToOwner(){
   if(!IsForeground||returnFocus==null||!returnFocus())return false;
   // Explorer closes the flyout on focus loss. Do not toggle it open again.
   pollUntil=wait.ElapsedMilliseconds+380;opening.Start();
   return true;
  }
  internal static Drawing.Rectangle Compute(Drawing.Rectangle bounds,int anchorX,int dockTop,int popupWidth,int popupHeight,double dpi){
   if(dpi<=0||popupWidth<=0||popupHeight<=0||popupWidth>bounds.Width||popupHeight>bounds.Height)
    return Drawing.Rectangle.Empty;
   int gap=(int)Math.Ceiling(9*dpi);
   int inset=Math.Min(gap,(bounds.Width-popupWidth)/2);
   int x=Math.Max(bounds.Left+inset,Math.Min(anchorX-popupWidth/2,bounds.Right-inset-popupWidth));
   int y=Math.Min(bounds.Bottom,dockTop)-gap-popupHeight;
   if(y<bounds.Top)y=Math.Min(dockTop-popupHeight,bounds.Top);
   return y<bounds.Top?Drawing.Rectangle.Empty:new Drawing.Rectangle(x,y,popupWidth,popupHeight);
  }
  static uint ShellPid(){
   var bar=FindWindowW("Shell_TrayWnd",null);var desktop=GetShellWindow();
   if(bar==IntPtr.Zero||desktop==IntPtr.Zero)return 0;
   GetWindowThreadProcessId(bar,out uint a);GetWindowThreadProcessId(desktop,out uint b);
   return a==b?a:0;
  }
  static IntPtr Overflow(uint pid){
   if(pid==0)return IntPtr.Zero;
   foreach(string name in Classes){
    var h=FindWindowW(name,null);
    if(h!=IntPtr.Zero&&IsWindowVisible(h)&&GetWindowThreadProcessId(h,out uint owner)!=0&&owner==pid&&
       (DwmGetWindowAttribute(h,14,out int cloak,4)!=0||cloak==0))return h;
   }
   return IntPtr.Zero;
  }
  internal static uint BeforeOpen(){
   uint pid=ShellPid();
   return Overflow(pid)==IntPtr.Zero?pid:0;
  }
  internal void Begin(uint pid,Shelf shelf,Func<bool> restore){
   // The second press closes the existing overflow. Keep its original
   // focus target until Explorer has actually removed the flyout.
   if(pid==0){
    if(Tracking&&current!=IntPtr.Zero){pollUntil=wait.ElapsedMilliseconds+380;opening.Start();}
    return;
   }
   Cancel();
   source=pid;dock=shelf;returnFocus=restore;wait.Restart();pollUntil=400;opening.Start();Poll(shelf);
  }
  internal void Cancel(){opening.Stop();dock=null;returnFocus=null;source=0;current=IntPtr.Zero;wait.Reset();tries=0;nextMove=0;}
  internal bool Tracking=>source!=0;
  internal void Poll(Shelf shelf){
   if(source==0)return;
   if(!shelf.IsVisible||source!=ShellPid()){Cancel();return;}
   IntPtr h=Overflow(source);
   if(current!=IntPtr.Zero&&h!=current){
    var restore=returnFocus;
    var bar=FindWindowW("Shell_TrayWnd",null);
    Cancel();
    // Clicking another window, a notification or the desktop must win.
    // Repair only the hidden Shell_TrayWnd left active after dismissal.
    if(h==IntPtr.Zero&&bar!=IntPtr.Zero&&!IsWindowVisible(bar)&&GetForegroundWindow()==bar)
     restore?.Invoke();
    return;
   }
   if(current==IntPtr.Zero&&wait.ElapsedMilliseconds>1250){Cancel();return;}
   if(h==IntPtr.Zero||!GetWindowRect(h,out var rect)||rect.r-rect.l<24||rect.b-rect.t<24)return;
   current=h;
   Point a=shelf.PointToScreen(new Point(shelf.TrayX,0));
   var anchor=new Drawing.Point((int)Math.Round(a.X),(int)Math.Round(a.Y));
   var bounds=Forms.Screen.FromPoint(anchor).Bounds;
   var to=Compute(bounds,anchor.X,anchor.Y,rect.r-rect.l,rect.b-rect.t,VisualTreeHelper.GetDpi(shelf).DpiScaleX);
   if(to.IsEmpty||Math.Abs(to.X-rect.l)<=1&&Math.Abs(to.Y-rect.t)<=1)return;
   // Explorer may re-position after its opening animation or a row count
   // change. Never fight another layout manager indefinitely.
   if(wait.ElapsedMilliseconds<nextMove)return;
   nextMove=wait.ElapsedMilliseconds+85;
   if(++tries>6||Overflow(source)!=h||!Move(h,to))Cancel();
  }
  internal static bool Move(IntPtr h,Drawing.Rectangle target){
   const uint noSize=1,noZOrder=4,noActivate=16,noOwnerOrder=512,asyncMove=0x4000;
   return !target.IsEmpty&&SetWindowPos(h,IntPtr.Zero,target.X,target.Y,target.Width,target.Height,
      noSize|noZOrder|noActivate|noOwnerOrder|asyncMove);
  }
 }
}
