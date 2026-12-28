using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Rectangle=System.Drawing.Rectangle;
using Forms=System.Windows.Forms;

namespace Prism {
 internal sealed partial class Host {
  internal readonly WorkspaceStore layouts=new WorkspaceStore();
  internal List<Tuple<string,string>> WorkspaceList(){
   try{return layouts.Load().Select(d=>Tuple.Create(d.Id,d.Title)).ToList();}
   catch{return null;}
  }
  internal string RemoveWorkspace(string id){
   if(!Theme.CanSave)return "当前目录不可写";
   try{layouts.Forget(id);return null;}catch{return "无法更新工作区，原文件已保留";}
  }
  List<TaskItem> OpenWindows(){
   var all=WindowOps.List();
   var own=OwnFile();if(own!=null)all.Add(own);
   return all;
  }
  internal string SaveWorkspace(List<TaskItem> selected){
   if(!Theme.CanSave)return "当前目录不可写，无法保存布局";
   if(!selected.All(Valid))return "所选窗口已经变化，请重新选择";
   try{return layouts.Add(selected,OpenWindows());}
   catch{return "未能保存工作区，原文件已保留";}
  }
  bool FitsBrowser(Rectangle box){
   if(browser==null)return false;
   var d=VisualTreeHelper.GetDpi(browser);
   return box.Width/d.DpiScaleX>=browser.MinWidth&&box.Height/d.DpiScaleY>=browser.MinHeight;
  }
  bool PlaceBrowser(Rectangle box,bool maximize){
   if(!FitsBrowser(box))return false;
   var d=VisualTreeHelper.GetDpi(browser);
   if(browser.Immersive)browser.ToggleFullscreen();
   browser.WindowState=WindowState.Normal;
   browser.Left=box.X/d.DpiScaleX;browser.Top=box.Y/d.DpiScaleY;
   browser.Width=box.Width/d.DpiScaleX;browser.Height=box.Height/d.DpiScaleY;
   if(maximize)browser.WindowState=WindowState.Maximized;
   return true;
  }
  internal void RestoreWorkspace(string id){
   try{
    var saved=layouts.Load().FirstOrDefault(d=>d.Id==id);
    if(saved==null){Message("该工作区已移除。");return;}
    layouts.Remembered.TryGetValue(id,out var old);
    var targets=saved.Resolve(OpenWindows(),old);
    if(targets==null){Message("窗口数量与保存时不同。请先打开对应应用和窗口，再恢复工作区。");return;}
    ApplyGroup(targets,saved.Slots);
   }catch{Message("未能读取该工作区，请检查文件或显示器状态。");}
  }
  internal void TileGroup(List<TaskItem> group)=>ApplyGroup(group,null);
  void ApplyGroup(List<TaskItem> group,LayoutSlot[] slots){
   if(exiting||paused||group.Count<2||group.Count>6)return;
   if(group.Select(t=>t.Handle).Distinct().Count()!=group.Count||group.Any(t=>!Valid(t)||!WindowOps.AllowLayout(t))){
    Message("所选窗口中有窗口已关闭、被对话框锁定或不允许调整大小。");return;
   }
   var start=Forms.Screen.FromHandle(group[0].Handle);
   var boxes=new List<Rectangle>();
   var displays=Forms.Screen.AllScreens;
   for(int i=0;i<group.Count;i++){
    var slot=slots?[i];
    var monitor=slot==null?start:displays.FirstOrDefault(s=>s.DeviceName==slot.Monitor)??Forms.Screen.PrimaryScreen;
    var area=LayoutSlot.Work(monitor);
    var rect=slot==null?LayoutSlot.Tile(area,group.Count,i):slot.Bounds(area);
    if(!area.Contains(rect)||rect.Width<120||rect.Height<96||group[i].Key=="@files"&&!(SeparateFiles?FilePeer.Fits(group[i].Handle,rect.Width,rect.Height):FitsBrowser(rect))){
      Message("当前工作区放不下这个布局，请减少平铺窗口数或在较大的屏幕上重试。");return;
    }
    boxes.Add(rect);
   }
   // Validate all targets before moving the first one. Switch together so
   // a subsequent switch or layout command cancels any delayed placements.
   Group(group);
   int request=WindowOps.StartLayout();bool ok=true;
   for(int i=group.Count-1;i>=0;i--){
    var t=group[i];bool max=slots?[i].Maximized==true;
    ok&=Valid(t)&&(!SeparateFiles&&t.Key=="@files"?PlaceBrowser(boxes[i],max):WindowOps.Place(t,boxes[i],max,request));
   }
   if(!ok)Message("个别应用未接受位置调整，其他窗口已排列。");
   nextList=0;
  }
 }
}
