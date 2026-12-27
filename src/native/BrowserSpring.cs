using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace Prism {
 internal sealed partial class Browser {
  readonly DispatcherTimer folderHold=new DispatcherTimer(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(650)};
  Button hoverFolder;
  string hoverPath,dragOrigin;
  string[] dragSelection;
  Point settled;
  Point? justOpened;
  void WireFolderHold(){
   folderHold.Tick+=(s,e)=>{
    string path=hoverPath;
    bool ready=hoverFolder?.IsVisible==true&&!ended&&!Working&&!loading&&path!=null&&
        System.Windows.Forms.Control.MouseButtons==System.Windows.Forms.MouseButtons.Left;
    StopHold();
    if(!ready)return;
    justOpened=settled;
    NavigateTo(path);
   };
   Closed+=(s,e)=>StopHold();
   PreviewDragLeave+=(s,e)=>{
    var p=e.GetPosition(this);
    if(p.X<0||p.Y<0||p.X>=ActualWidth||p.Y>=ActualHeight){justOpened=null;StopHold();}
   };
   PreviewDrop+=(s,e)=>StopHold();
  }
  void StopHold(){
   folderHold.Stop();ResumeOrder();
   var b=hoverFolder;hoverFolder=null;hoverPath=null;
   if(b!=null){
    b.ClearValue(Control.BorderBrushProperty);
    if(b.Tag is int index&&index>=0&&index<visible.Count&&items.Contains(b))Highlight(b);
   }
  }
  // After spring-loading, the next row under a stationary pointer is not
  // the user's chosen target. Require lateral movement before drilling again.
  bool StillHere(DragEventArgs e){
   if(justOpened==null)return false;
   if((e.GetPosition(this)-justOpened.Value).Length<=7)return true;
   justOpened=null;return false;
  }
  void HoverFolder(Button row,string folder,DragEventArgs e){
   if(StillHere(e)){DragOverFolder(e,current);return;}
   DragOverFolder(e,folder);
   if(e.Effects==DragDropEffects.None||folder==current||!Shelf.FileHover(e.Data)||loading||Working||
      (e.KeyStates&DragDropKeyStates.LeftMouseButton)==0){StopHold();return;}
   Point p=e.GetPosition(this);
   if(row==hoverFolder&&(settled-p).Length<=7)return;
   StopHold();settled=p;hoverFolder=row;hoverPath=folder;
   row.BorderBrush=Theme.B(Theme.Accent);
   folderHold.Start();
  }
  bool BlockDestination(string folder,bool copy){
   if(!internalDrag)return false;
   if(!copy&&String.Equals(dragOrigin??current,folder,StringComparison.OrdinalIgnoreCase))return true;
   if(folder==null)return false;
   foreach(var source in (IEnumerable<string>)dragSelection??tab.Chosen){
    if(String.Equals(folder,source,StringComparison.OrdinalIgnoreCase)||
       folder.StartsWith(source.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))return true;
   }
   return false;
  }
 }
}