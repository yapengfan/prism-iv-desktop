using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using Drawing=System.Drawing;
using Forms=System.Windows.Forms;

namespace Prism {
 // The process is system-DPI aware. Keep one coordinate system, including
 // negative monitor origins. Pick a work area before sizing a new window.
 internal static class DisplayFit {
  [DllImport("user32.dll")] static extern bool GetCursorPos(out Drawing.Point point);
  internal static Rect Logical(Drawing.Rectangle rect,double dx,double dy){
   if(rect.Width<=0||rect.Height<=0||!(dx>0&&dy>0)||double.IsInfinity(dx)||double.IsInfinity(dy))return Rect.Empty;
   return new Rect(rect.X/dx,rect.Y/dy,rect.Width/dx,rect.Height/dy);
  }
  internal static Rect Work(Window window){
   var screen=GetCursorPos(out var cursor)?Forms.Screen.FromPoint(cursor):Forms.Screen.PrimaryScreen;
   if(screen!=null){
    var dpi=VisualTreeHelper.GetDpi(window);
    var rect=Logical(LayoutSlot.Work(screen),dpi.DpiScaleX,dpi.DpiScaleY);
    if(!rect.IsEmpty)return rect;
   }
   return SystemParameters.WorkArea;
  }
  static Rect Center(Rect work,double width,double height){
   width=Math.Min(work.Width,Math.Max(1,Math.Floor(width)));
   height=Math.Min(work.Height,Math.Max(1,Math.Floor(height)));
   return new Rect(work.Left+(work.Width-width)/2,work.Top+(work.Height-height)/2,width,height);
  }
  internal static Rect Sheet(Rect work,double width,double height,double horizontal=32,double vertical=32){
   double scale=Math.Min(1,Math.Min((work.Width-horizontal)/width,(work.Height-vertical)/height));
   return Center(work,width*scale,height*scale);
  }
  internal static Rect Files(Rect work){
   return Center(work,Math.Min(1120,Math.Max(496,work.Width-24)),Math.Min(708,Math.Max(424,work.Height-136)));
  }
  internal static Rect Reachable(Rect saved,Rect[] displays,Rect fallback){
   if(saved.IsEmpty)return Files(fallback);
   // Keep the user's position, including windows deliberately spanning two
   // screens. Re-center only if the title bar left with a detached display.
   var title=new Rect(saved.Left,saved.Top,saved.Width,Math.Min(46,saved.Height));
   foreach(var area in displays){
    var hit=Rect.Intersect(title,area);
    if(hit.Width>=Math.Min(96,saved.Width)&&hit.Height>=Math.Min(20,title.Height))return saved;
   }
   return Center(fallback,saved.Width,saved.Height);
  }
  internal static void Position(Window window,Rect bounds){
   if(!window.IsLoaded)window.WindowStartupLocation=WindowStartupLocation.Manual;
   window.Left=bounds.Left;window.Top=bounds.Top;
   window.Width=bounds.Width;window.Height=bounds.Height;
  }
 }
}
