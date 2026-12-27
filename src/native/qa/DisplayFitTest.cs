using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Forms;
using RectI=System.Drawing.Rectangle;

namespace Prism {
 internal static class DisplayFitTest {
  static void Require(bool value,string name){if(!value)throw new InvalidOperationException(name);}
  static void Fits(Rect work,Rect rect){
   Require(!rect.IsEmpty&&rect.Width>0&&rect.Height>0&&rect.Left>=work.Left-.01&&rect.Top>=work.Top-.01&&
    rect.Right<=work.Right+.01&&rect.Bottom<=work.Bottom+.01,"outside work area: "+rect+" / "+work);
  }
  [STAThread] public static int Main(){
   try{
    var window=new Window();
    var actual=DisplayFit.Work(window);var dpi=VisualTreeHelper.GetDpi(window);
    Console.WriteLine("Live environment: {0} screen(s), {1:F2} x {2:F2}, selected work area {3}",
     Screen.AllScreens.Length,dpi.DpiScaleX,dpi.DpiScaleY,actual);
    Require(!actual.IsEmpty,"live screen");
    Fits(actual,DisplayFit.Sheet(actual,696,444));Fits(actual,DisplayFit.Files(actual));
    var primary=new RectI(0,0,2560,1600);
    var work=new RectI(36,27,2488,1501);
    var rect=new RectI(0,1528,2560,72);
    Require(EdgeWorkArea.Plan(primary,work,rect,out var expanded)&&expanded==new RectI(36,27,2488,1573),
     "respect side/top insets");
    Require(!EdgeWorkArea.Plan(primary,work,new RectI(0,1490,2560,110),out _),"foreign bottom appbar");
    var monitors=new[]{primary,new RectI(-1920,0,1920,1080),new RectI(2560,-170,1080,1920),
     new RectI(223,-1200,1921,1200),new RectI(-366,1600,1366,768),
     new RectI(-3840,-760,3840,2160),new RectI(2560,0,1024,768)};
    int cases=0;
    foreach(double scale in new[]{1,1.25,1.5,1.75,2,2.25,2.5}){
     var main=DisplayFit.Logical(primary,scale,scale);
     foreach(var m in monitors){
      bool first=m==primary;
      // Fullscreen detection compares integer HWND rectangles before DPI conversion.
      var desktop=DisplayFit.Logical(m,1,1);
      var dockScreen=DisplayFit.Logical(primary,1,1);
      Require(WindowOps.CoversDockMonitor(first,desktop,desktop,dockScreen)==first,"fullscreen on primary only");
      Require(WindowOps.CoversDockMonitor(first,Rect.Union(desktop,dockScreen),desktop,dockScreen),"spanning fullscreen");
      if(!first)Require(!EdgeWorkArea.Plan(m,m,rect,out _),"no secondary work-area change");
      foreach(int side in new[]{0,1,2,3}){
       int pad=(int)Math.Round(scale*44);
       var area=RectI.FromLTRB(m.Left+(side==0?pad:0),m.Top+(side==1?pad:0),
        m.Right-(side==2?pad:0),m.Bottom-(side==3?pad:0));
       var logical=DisplayFit.Logical(area,scale,scale);
       Fits(logical,DisplayFit.Sheet(logical,696,444));Fits(logical,DisplayFit.Sheet(logical,846,548,38,42));
       var files=DisplayFit.Files(logical);Fits(logical,files);
       Require(DisplayFit.Reachable(files,new[]{logical},main)==files,"keep reachable file window");
       if(!first)Fits(main,DisplayFit.Reachable(files,new[]{main},main));
       var left=LayoutSlot.Split(area,"left");var right=LayoutSlot.Split(area,"right");
       Require(left.Right==right.Left&&RectI.Union(left,right)==area,"tiling seam");
       for(int count=2;count<=6;count++){
        int pixels=0;
        for(int i=0;i<count;i++){
         var box=LayoutSlot.Tile(area,count,i);
         Require(area.Contains(box),"tile escaped");
         pixels+=box.Width*box.Height;
         var slot=new LayoutSlot();
         Require(slot.Measure(box,area)&&slot.Bounds(area)==box,"workspace round trip");
         var moved=slot.Bounds(work);
         Require(work.Contains(moved),"workspace after unplug");
        }
        Require(pixels==area.Width*area.Height,"lost tile pixels");
       }
       foreach(var x in new[]{area.Left,area.Left+area.Width/2,area.Right}){
        int dock=area.Bottom-(int)Math.Round(72*scale);
        var popup=TrayPlacement.Compute(area,x,dock,(int)(206*scale),(int)(128*scale),scale);
        Require(!popup.IsEmpty&&area.Contains(popup)&&popup.Bottom<=dock,"tray anchor or bounds");
       }
       cases++;
      }
     }
    }
    Require(DisplayFit.Logical(primary,0,1).IsEmpty&&DisplayFit.Logical(primary,double.NaN,1).IsEmpty,
     "invalid DPI refused");
    Console.WriteLine("PASS {0} simulated work areas: 7 positions/sizes x 7 scale factors x 4 insets",cases);
    return 0;
   }catch(Exception e){Console.Error.WriteLine(e);return 1;}
  }
 }
}
