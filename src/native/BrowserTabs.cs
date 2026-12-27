using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Prism {
 internal sealed partial class Browser {
  void MoveTab(Tab moving,int destination){
   int from=tabs.IndexOf(moving);
   if(from<0||destination<0||destination>=tabs.Count||from==destination)return;
   tabs.RemoveAt(from);tabs.Insert(destination,moving);
   // Keep identity, history, viewport and selection, including when moving an
   // inactive tab. Rebuild just the header, never reload an open directory.
   tabStrip.Content=TabsRow();
  }
  void BindTabMovement(Button b,Tab moving,Border tile,UniformGrid cells){
   bool pressed=false,dragging=false;
   Point origin=new Point();
   void Clear(){
    pressed=dragging=false;tile.RenderTransform=Transform.Identity;
    Panel.SetZIndex(tile,0);tile.Opacity=1;b.Cursor=Cursors.Hand;
   }
   b.PreviewMouseLeftButtonDown+=(s,e)=>{origin=e.GetPosition(cells);pressed=true;};
   b.PreviewMouseMove+=(s,e)=>{
    if(!pressed||!b.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed)return;
    var p=e.GetPosition(cells);double dx=p.X-origin.X;
    if(!dragging&&Math.Abs(dx)<Math.Max(6,SystemParameters.MinimumHorizontalDragDistance))return;
    dragging=true;Panel.SetZIndex(tile,2);b.Cursor=Cursors.SizeWE;
    tile.Opacity=p.Y< -16||p.Y>cells.ActualHeight+16?.38:.91;
    tile.RenderTransform=new TranslateTransform(Math.Max(-origin.X,Math.Min(cells.ActualWidth-origin.X,dx)),0);
    e.Handled=true;
   };
   b.PreviewMouseLeftButtonUp+=(s,e)=>{
    if(!dragging){pressed=false;return;}
    Point p=e.GetPosition(cells);e.Handled=true;
    Clear();if(b.IsMouseCaptured)b.ReleaseMouseCapture();
    if(p.Y< -16||p.Y>cells.ActualHeight+16||cells.ActualWidth<=0)return;
    double step=cells.ActualWidth/cells.Columns;
    int offset=(int)Math.Floor(p.X/step)-cells.Children.IndexOf(tile);
    MoveTab(moving,Math.Min(tabs.Count-1,Math.Max(0,tabs.IndexOf(moving)+offset)));
   };
   b.LostMouseCapture+=(s,e)=>Clear();
   b.PreviewMouseRightButtonUp+=(s,e)=>{
    e.Handled=true;
    Menu(b,add=>{
     int index=tabs.IndexOf(moving);
     if(index>0)add("标签页向左移",()=>MoveTab(moving,index-1));
     if(index<tabs.Count-1)add("标签页向右移",()=>MoveTab(moving,index+1));
     add("复制标签页",()=>OpenTab(moving.Path));
     add("关闭标签页",()=>CloseTab(moving));
    });
   };
  }
 }
}
