using System;
using System.Runtime.InteropServices;
using System.Drawing;

namespace Prism {
 // Only the existing taskbar guard holds this temporary work-area change.
 // It outlives a crashed UI and restores only a value that it still owns.
 // Never set Explorer's persistent auto-hide flag or update a user profile.
 internal sealed class EdgeWorkArea {
  [StructLayout(LayoutKind.Sequential)]struct Bounds{
   internal int Left,Top,Right,Bottom;
   public Rectangle Rect=>Rectangle.FromLTRB(Left,Top,Right,Bottom);
  }
  [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Bounds r);
  [DllImport("user32.dll")]static extern int GetSystemMetrics(int metric);
  [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern bool SystemParametersInfoW(uint action,uint param,ref Bounds data,uint flags);
  internal static Rectangle Current(){
   Bounds rect=default;
   return SystemParametersInfoW(0x30,0,ref rect,0)?rect.Rect:Rectangle.Empty;
  }
  static bool Apply(Rectangle rect){
   var b=new Bounds{Left=rect.Left,Right=rect.Right,Top=rect.Top,Bottom=rect.Bottom};
   // Broadcasting to Explorer makes the hidden Windows 11 taskbar reclaim
   // its inset immediately. Notify the affected app windows directly, once.
   var old=Current();
   if(old.IsEmpty||!SystemParametersInfoW(0x2f,0,ref b,0))return false;
   if(Current()!=rect)return false;
   WindowOps.NotifyWorkArea(old.Bottom);
   return true;
  }
  internal static Rectangle Screen()=>new Rectangle(0,0,GetSystemMetrics(0),GetSystemMetrics(1));
  internal static Rectangle Taskbar(IntPtr hwnd)=>GetWindowRect(hwnd,out var b)?b.Rect:Rectangle.Empty;
  readonly Func<Rectangle> read,screen;
  readonly Func<Rectangle,bool> write;
  Rectangle prior,expanded,display;
  bool owns,contested,awaitingRetry;
  readonly System.Diagnostics.Stopwatch retryWindow=new System.Diagnostics.Stopwatch();
  int reclaims;
  public EdgeWorkArea():this(Current,Screen,Apply){}
  internal EdgeWorkArea(Func<Rectangle> read,Func<Rectangle> screen,Func<Rectangle,bool> write){
   this.read=read;this.screen=screen;this.write=write;
  }
  internal static bool Plan(Rectangle monitor,Rectangle area,Rectangle native,out Rectangle next){
   next=area;
   if(area.Width<120||area.Height<120||!monitor.Contains(area)||monitor.Left!=0||monitor.Top!=0)return false;
   // Leave side/top reservations alone. Never take a strip reserved by a
   // different bottom appbar. An already hidden native bar needs no change.
   if(area.Bottom>=monitor.Bottom-2)return true;
   if(native.Width<monitor.Width*.85||native.Height<=0||native.Height>monitor.Height*.25||
      Math.Abs(native.Bottom-monitor.Bottom)>3||Math.Abs(native.Top-area.Bottom)>3)return false;
   // The glint is click-through. Normal maximized clients can use every pixel.
   next=Rectangle.FromLTRB(area.Left,area.Top,area.Right,monitor.Bottom);
   return true;
  }
  public bool Expand(Rectangle taskbar){
   var actual=read();var monitor=screen();
   if(owns||awaitingRetry){
    if(actual==expanded&&display==monitor&&owns)return true;
    // Explorer can reassert its own exact reservation when a flyout closes.
    // Reacquire only that known inset, and back off on repeated contention.
    owns=awaitingRetry=false;
    if(!retryWindow.IsRunning||retryWindow.ElapsedMilliseconds>5000){retryWindow.Restart();reclaims=0;}
    contested=monitor!=display||actual!=prior||++reclaims>2;
   }
   if(contested)return false;
   if(!Plan(monitor,actual,taskbar,out var planned))return false;
   if(planned==actual)return true;
   prior=actual;expanded=planned;display=monitor;
   // An outstanding AppBar notification can restore the old inset even
   // before SPI returns. Apply the same bounded retry budget on that path.
   bool applied=write(expanded);
   var check=read();
   owns=applied&&check==expanded;
   awaitingRetry=!owns&&check==prior;
   contested=!owns&&!awaitingRetry;
   return owns;
  }
  public bool Release(){
   contested=awaitingRetry=false;retryWindow.Reset();reclaims=0;
   if(!owns)return true;
   if(screen()==display&&read()==expanded&&!write(prior))return false;
   owns=false;return true;
  }
 }
}
