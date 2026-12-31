using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Prism {
 // Geometry is in primary-screen DIPs. The enter strip is narrow, the exit
 // boundary is farther away, and there is a short grace period between them.
 internal sealed class EdgeSensor {
  internal const double Rim=4;
  internal const long Grace=410;
  internal const int Dwell=180, Push=65;
  // A busy dispatcher can take longer than the dwell itself between samples.
  // Still discard stale observations after suspension or a long stall.
  const int MaxSampleGap=450;
  // Stay entirely transparent until the user settles on the last two DIPs.
  // A large, predominantly vertical approach may shorten the wait. One
  // point at the edge (or a transient spike) is never sufficient.
  long until,since=-1,last=-1;
  Point prior;
  double anchor;
  int wait;
  bool requireExit;
  public bool Up{get;private set;}
  public bool Sample(Point point,Rect dock,long now,bool hold,bool pressed){
   bool along=point.X>=dock.Left&&point.X<dock.Right&&point.Y<dock.Bottom;
   double gap=dock.Bottom-point.Y;
   bool aim=along&&gap<=2, inside=Up&&gap>0&&gap<=dock.Height+7&&point.X>=dock.Left-6&&point.X<dock.Right+6;
   if(!along||gap>7)requireExit=false;
   if(pressed&&!Up&&aim)requireExit=true;
   bool intent=false;
   if(!aim||pressed||requireExit||Up||hold)since=-1;
   else if(since<0||Math.Abs(point.X-anchor)>5||now-last>MaxSampleGap||now<last){
    double dy=point.Y-prior.Y,dx=Math.Abs(point.X-prior.X);
    bool push=last>=0&&now>last&&now-last<=85&&dy>=32&&dy>=1.8*dx&&
      dy>=.65*(now-last)&&prior.X>=dock.Left&&prior.X<dock.Right;
    since=now;anchor=point.X;wait=push?Push:Dwell;
   }else intent=now-since>=wait;
   prior=point;last=now;
   if(hold||inside||intent){
    until=now+Grace;Up=true;since=-1;
   }else if(now>=until)Up=false;
   return Up;
  }
  public void Reset(){Up=requireExit=false;until=0;last=since=-1;}
 }
 internal sealed partial class Shelf {
  readonly EdgeSensor edge=new EdgeSensor();
  readonly DispatcherTimer proximity=new DispatcherTimer(DispatcherPriority.Input);
  readonly Stopwatch edgeClock=Stopwatch.StartNew();
  TranslateTransform rise;
  Border glint;
  double openness,startLift,duration;
  long startSlide,revealUntil;
  bool raised,sliding,passing,edgePinned;
  internal bool EdgeShown=>rise!=null&&raised&&!sliding;
  internal bool EdgeIdle=>rise!=null&&!raised&&!sliding;
  internal double Opening=>openness;
  void WireEdge(){
   proximity.Tick+=(s,e)=>ScanEdge();
   SourceInitialized+=(s,e)=>{if(rise!=null)Pose();};
   IsVisibleChanged+=(s,e)=>EdgeVisibility();
   Closed+=(s,e)=>proximity.Stop();
  }
  void EdgeVisibility(){
   proximity.Stop();ResetSpring();
   if(rise==null){edgePinned=false;revealUntil=0;PassEdge(false);return;}
   if(!IsVisible){
    edge.Reset();raised=sliding=false;openness=0;
    Pose();return;
   }
   StartEdge();
  }
  internal void SetEdgePinned(bool open){
   if(edgePinned==open){
    if(rise!=null&&IsVisible&&Theme.Edge&&((open&&!raised)||(!open&&!proximity.IsEnabled)))StartEdge();
    return;
   }
   edgePinned=open;proximity.Stop();edge.Reset();
   pressedAbove=probeDrag=false;
   if(rise!=null&&IsVisible)StartEdge();
  }
  // Run on the existing host pulse. A missing render callback must never
  // strand a pinned Dock with the HWND still set to click-through.
  internal void RecoverEdge(){
   if(rise==null||!Theme.Edge||!IsVisible)return;
   long now=edgeClock.ElapsedMilliseconds;
   if(sliding&&(!Theme.Animate||now-startSlide>=duration+80))AdvanceSlide();
   if(!raised&&(edgePinned||now<revealUntil))SlideTo(true);
  }
  // Explicit user recovery bypasses animation. Host still owns visibility
  // during pause, fullscreen and session changes.
  internal void RequestEdgeReveal(){
   if(rise==null||!Theme.Edge)return;
   revealUntil=edgeClock.ElapsedMilliseconds+2500;
   if(!IsVisible)return;
   if(!edgePinned&&!proximity.IsEnabled)StartEdge();
   SlideTo(true);Settle();Pose();
   if(!probeDrag)Platform.PassThrough(this,false);
  }
  void StartEdge(){
   // Desktop and restored windows need no edge polling. Keep the fixed
   // host and its normal drag targets, only animate the existing glass.
   if(edgePinned){SlideTo(true);Pose();return;}
   // GetCursorPos is local, cheap and does not hook, inject or capture input.
   proximity.Interval=TimeSpan.FromMilliseconds(35);
   proximity.Start();Pose();ScanEdge();
  }
  // Sensor and glint are anchored to the painted edge, not the larger hit area.
  double FilmInset=>(DeckHeight-FilmHeight)*.5*sz;
  void InstallFace(double glassHeight,bool revealing){
   var surface=new Viewbox{Child=deck,Stretch=Stretch.Fill};
   if(!Theme.Edge){
    edge.Reset();rise=null;glint=null;raised=sliding=false;openness=0;
    Height=glassHeight;Content=surface;Place();EdgeVisibility();return;
   }
   // A fixed transparent host clips the translating surface at the primary
   // monitor boundary. No window can spill onto a monitor arranged below it.
   Height=glassHeight+9;surface.Height=glassHeight;surface.VerticalAlignment=VerticalAlignment.Top;
   var clip=new Grid{ClipToBounds=true,Background=Brushes.Transparent};var film=new Grid();
   film.RenderTransform=rise=new TranslateTransform();film.Children.Add(surface);
   var line=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};
   line.GradientStops.Add(new GradientStop(Colors.Transparent,0));
   line.GradientStops.Add(new GradientStop(Theme.Sea,.23));
   line.GradientStops.Add(new GradientStop(Theme.Tint,.52));
   line.GradientStops.Add(new GradientStop(Theme.Sun,.79));
   line.GradientStops.Add(new GradientStop(Colors.Transparent,1));line.Freeze();
   glint=new Border{Height=1.6,Width=Math.Min(328,Width*.72),Margin=new Thickness(0,FilmInset+1.5,0,0),
      Background=line,VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false};
   film.Children.Add(glint);clip.Children.Add(film);Content=clip;Place();
   // A reveal can start inside ScanEdge or a file drag. Keep its dwell,
   // probe and spring target intact and don't enter the sensor recursively.
   if(revealing)Pose();else EdgeVisibility();
  }
  void PassEdge(bool value){
   if(new System.Windows.Interop.WindowInteropHelper(this).Handle==IntPtr.Zero)return;
   if(passing!=value){Platform.PassThrough(this,value);passing=value;}
  }
  void Pose(){
   if(rise==null)return;
   rise.Y=(Height-EdgeSensor.Rim-FilmInset)*(1-openness);
   glint.Opacity=.80*Math.Max(0,1-openness*4);
   // No inert, invisible band over application controls while tucked away.
   bool block=!raised||openness<.88;
   if(deck.IsHitTestVisible==block)deck.IsHitTestVisible=!block;
   PassEdge(block&&!probeDrag);
  }
  void ScanEdge(){
   if(rise==null||edgePinned||!Theme.Edge||!IsVisible){proximity.Stop();return;}
   bool pressed=Forms.Control.MouseButtons!=Forms.MouseButtons.None;
   var point=Platform.Cursor;
   var bounds=new Rect(Left,Top,Width,Height);
   // Stay responsive while approaching the edge. When far from the Dock,
   // cut timer wakeups without extending the dwell threshold near controls.
   bool nearby=point.Y>=bounds.Bottom-150&&point.Y<=bounds.Bottom+1&&
      point.X>=bounds.Left-105&&point.X<=bounds.Right+105;
   int interval=nearby||pressed||raised?32:Theme.Quiet?108:74;
   if((int)proximity.Interval.TotalMilliseconds!=interval)proximity.Interval=TimeSpan.FromMilliseconds(interval);
   DetectSpring(point,bounds,pressed);
   long now=edgeClock.ElapsedMilliseconds;
   bool keep=now<revealUntil||(raised&&IsMouseOver)||springVisible||arranging!=null||armed!=null||bubble!=null||host.KeepDockOpen;
   bool want=edge.Sample(point,bounds,now,keep,pressed);
   SlideTo(want);
  }
  internal void Settle(){
   if(sliding){duration=0;AdvanceSlide();}
   if(travel!=null){velocity=0;x=target;travel.X=x-26;}
  }
  internal void SlideTo(bool up){
   if(rise==null||raised==up)return;
   if(up)PrepareReveal();
   AdvanceSlide();raised=up;startLift=openness;startSlide=edgeClock.ElapsedMilliseconds;
   if(!up)Dismiss();
   bool animate=Theme.Animate;
   duration=animate?(up?205:240)*Math.Sqrt(Math.Abs((up?1:0)-openness)):0;
   sliding=true;AdvanceSlide();host.AnimateGlass();
  }
  void AdvanceSlide(){
   if(!sliding||rise==null)return;
   double u=duration<=0||!Theme.Animate?1:
      Math.Min(1,Math.Max(0,(edgeClock.ElapsedMilliseconds-startSlide)/duration));
   double k=raised?1-Math.Pow(1-u,3):u*u*(3-2*u);
   openness=startLift+((raised?1:0)-startLift)*k;
   if(u>=1){sliding=false;openness=raised?1:0;}
   Pose();
  }
 }
}
