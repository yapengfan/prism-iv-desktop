using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Prism {
 // Spring-loading changes focus only. Never ask for the payload, run a
 // dragged file, impersonate the destination or report a successful drop.
 internal sealed partial class Shelf {
  bool probeDrag,pressedAbove,springVisible;
  Entry springItem;
  readonly DispatcherTimer springTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(475)};
  internal static bool FileHover(IDataObject data) {
   try{return data!=null&&data.GetDataPresent(DataFormats.FileDrop,false);}
   catch(Exception){return false;}
  }
  void WireSpring(){
   AllowDrop=true;
   PreviewDragEnter+=HoverDrag;PreviewDragOver+=HoverDrag;
   PreviewDragLeave+=(s,e)=>{
    // Moving between children generates a leave too. Keep one dwell timer
    // while crossing artwork in the same cell.
    if(!new Rect(Left,Top,Width,Height).Contains(Platform.Cursor))ResetSpring();
   };
   PreviewDrop+=(s,e)=>{e.Handled=true;e.Effects=DragDropEffects.None;ResetSpring();};
   springTimer.Tick+=(s,e)=>CompleteSpring(Platform.Cursor,Forms.Control.MouseButtons==Forms.MouseButtons.Left);
  }
  internal void CompleteSpring(Point at,bool leftDown){
    springTimer.Stop();
    var it=springItem;
    if(!springVisible||it==null||!IsVisible||!leftDown||!items.Contains(it)||HoverTarget(at)!=it)return;
    var live=Windows(it);
    var target=live.FirstOrDefault(t=>!t.Minimized)??live.FirstOrDefault();
    if(target!=null)host.Do(target,"switch");
    else if(it.Key=="@files")host.Files();
    else if(it.Pin?.FolderPin==true)host.OpenFolder(it.Pin.FolderPath);
  }
  Entry HoverTarget(Point at){
   if(at.Y<Top||at.Y>=Top+Height||sz<=0)return null;
   return items.Find(entry=>Math.Abs(entry.X-(at.X-Left)/sz)<34);
  }
  void HoverDrag(object sender,DragEventArgs e){
   e.Handled=true;e.Effects=DragDropEffects.None;
   if((e.KeyStates&DragDropKeyStates.LeftMouseButton)==0||!FileHover(e.Data)){
    if(springVisible)ResetSpring();
    return;
   }
   TrackSpring(Platform.Cursor);
  }
  internal void ValidateSpring(){
   if(springVisible&&(Forms.Control.MouseButtons!=Forms.MouseButtons.Left||
      !new Rect(Left,Top,Width,Height).Contains(Platform.Cursor)))ResetSpring();
  }
  internal void TrackSpring(Point at){
   if(!springVisible){Dismiss();springVisible=true;if(rise!=null)SlideTo(true);}
   var it=HoverTarget(at);
   if(it==springItem)return;
   springTimer.Stop();
   springItem=it;hot=it;SelectTarget();
   if(it!=null&&(it.Key=="@files"||it.Pin?.FolderPin==true||Windows(it).Count>0))springTimer.Start();
  }
  void DetectSpring(Point point,Rect bounds,bool pressed){
   if(!pressed||Forms.Control.MouseButtons!=Forms.MouseButtons.Left){
    if(pressedAbove||springVisible||probeDrag)ResetSpring();return;
   }
   if(point.Y<bounds.Bottom-10&&!raised)pressedAbove=true;
   bool inside=bounds.Contains(point);
   if(!inside&&springVisible){ResetSpring();return;}
   if(inside&&host.DraggingFiles&&(springVisible||point.Y>=bounds.Bottom-EdgeSensor.Rim)){
    TrackSpring(point);return;
   }
   // Only the four-pixel visible lip is available to OLE, and only after
   // a drag approached from above. Ordinary hover/clicks pass through.
   bool hit=pressedAbove&&!raised&&inside&&point.Y>=bounds.Bottom-EdgeSensor.Rim;
   if(hit!=probeDrag){probeDrag=hit;Pose();}
  }
  void ResetSpring(){
   pressedAbove=false;
   if(springVisible){
    springVisible=false;springItem=null;springTimer.Stop();
    hot=null;if(deck!=null&&thumb!=null&&items.Count>0)SelectTarget();
   }
   if(probeDrag){probeDrag=false;if(rise!=null)Pose();}
  }
 }
}
