using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace Prism {
 // Use only the compositor frame. Never subclass, move or clip another app.
 internal sealed class WindowEdges {
  const int Corner=33, Border=34, DefaultColor=-1;
  [StructLayout(LayoutKind.Sequential)]struct Box {public int Left,Top,Right,Bottom;}
  [StructLayout(LayoutKind.Sequential)]struct Monitor {public int Size;public Box Screen,Area;public int Flags;}
  [DllImport("user32.dll")]static extern bool GetMonitorInfoW(IntPtr m,ref Monitor info);
  [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr h,int flags);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  delegate bool VisitChild(IntPtr h,IntPtr context);
  [DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr parent,VisitChild visit,IntPtr context);
  [DllImport("user32.dll")]static extern bool IsZoomed(IntPtr h);
  [DllImport("user32.dll")]static extern bool IsWindowArranged(IntPtr h);
  [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")]static extern uint GetWindowLongW(IntPtr h,int index);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassNameW(IntPtr h,StringBuilder b,int n);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowExW(IntPtr parent,IntPtr after,string kind,string text);
  [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
  [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out Box value,int size);
  [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
  static string Class(IntPtr h){
   var b=new StringBuilder(256);GetClassNameW(h,b,b.Capacity);return b.ToString();
  }
  static bool Read(IntPtr h,int attr,out int v)=>DwmGetWindowAttribute(h,attr,out v,4)==0;
  static bool Write(IntPtr h,int attr,int v)=>DwmSetWindowAttribute(h,attr,ref v,4)==0;
  static bool Same(TaskItem t){
   if(t==null||t.OwnerThread==0||t.Pid==Platform.Self||
     GetWindowThreadProcessId(t.Handle,out var pid)!=t.OwnerThread||pid!=t.Pid||Class(t.Handle)!=t.WindowClass)return false;
   // A single ApplicationFrameHost may be reused for a different packaged app.
   // Unresolved hosts are left alone. Keep checking ordinary HWNDs on minimize
   // and hide, so that they can still be restored without requiring visibility.
   if(t.WindowClass=="ApplicationFrameWindow"){
    if(t.AppPid==0||t.AppPid==pid)return false;
    uint content=0;
    EnumChildWindows(t.Handle,(child,_)=>{
     GetWindowThreadProcessId(child,out uint childPid);
     if(childPid==0||childPid==pid||Class(child)!="Windows.UI.Core.CoreWindow")return true;
     content=childPid;return false;
    },IntPtr.Zero);
    return content==t.AppPid;
   }
   return t.AppPid==0||t.AppPid==pid;
  }
  static bool FileDialog(IntPtr h)=>FindWindowExW(h,IntPtr.Zero,"DUIViewWndClassName",null)!=IntPtr.Zero;
  static bool Floating(TaskItem t){
   IntPtr h=t.Handle;
   if(!IsWindowVisible(h)||IsIconic(h)||IsZoomed(h)||IsWindowArranged(h)||!Same(t))return false;
   uint style=GetWindowLongW(h,-16),ex=GetWindowLongW(h,-20);
   // Standard, resizable title bar only. Exclude tool windows, layered
   // surfaces, non-activating popups and windowless fullscreen content.
   if((style&0x40c40000)!=0x00c40000||(ex&0x080800A0)!=0)return false;
   if(t.WindowClass=="#32770"&&!FileDialog(h))return false;
   if(!Read(h,14,out int cloaked)||cloaked!=0||!Read(h,1,out int nc)||nc==0)return false;
   if(DwmGetWindowAttribute(h,9,out Box r,16)!=0||r.Right-r.Left<280||r.Bottom-r.Top<125)return false;
   var m=new Monitor{Size=Marshal.SizeOf(typeof(Monitor))};
   if(!GetMonitorInfoW(MonitorFromWindow(h,2),ref m))return false;
   // Include custom tiled layouts which Windows doesn't mark as arranged.
   int sides=(r.Left<=m.Area.Left+3?1:0)+(r.Right>=m.Area.Right-3?1:0)
            +(r.Top<=m.Area.Top+3?1:0)+(r.Bottom>=m.Area.Bottom-3?1:0);
   return sides<2;
  }
  sealed class Record {
   public TaskItem Owner;
   public int Initial,Applied,Color=DefaultColor;
   public bool Released,BorderUnavailable;
   public void ResetColor(){
    // DWMWA_BORDER_COLOR is set-only. Never change it in corners-only mode.
    if(Color!=DefaultColor&&Same(Owner)&&Write(Owner.Handle,Border,DefaultColor))Color=DefaultColor;
   }
   public void Restore(){
    if(!Same(Owner))return;
    var h=Owner.Handle;
    if(Initial!=Applied&&Read(h,Corner,out int now)&&now==Applied)Write(h,Corner,Initial);
    ResetColor();
   }
  }
  readonly Dictionary<IntPtr,Record> frames=new Dictionary<IntPtr,Record>();
  public void Reset(){
   foreach(var item in frames.Values)item.Restore();
   frames.Clear();
  }
  internal static Color BorderTint(bool active){
   // DWM takes an opaque COLORREF. Pre-mix a small reflection into the hairline.
   var neutral=Theme.Dark
     ?(active?Color.FromRgb(69,69,71):Color.FromRgb(51,51,53))
     :(active?Color.FromRgb(187,188,190):Color.FromRgb(215,216,218));
   var spectrum=Theme.Blend(Theme.Blend(Theme.Sea,Theme.Sky,.55),Theme.Sun,.22);
   return Theme.Blend(neutral,spectrum,active?.075:.025);
  }
  static int ColorRef(Color c)=>c.R|(c.G<<8)|(c.B<<16);
  public void Sync(IEnumerable<TaskItem> tasks,IntPtr foreground){
   bool border=Theme.OuterEdges==2;
   if((!border&&Theme.OuterEdges!=1)||SystemParameters.HighContrast){Reset();return;}
   var seen=new HashSet<IntPtr>();
   int front=border?ColorRef(BorderTint(true)):DefaultColor;
   int back=border?ColorRef(BorderTint(false)):DefaultColor;
   int wanted=Theme.Radius<=0?1:Theme.Radius<=6?3:2;
   void Visit(TaskItem t){
    var h=t.Handle;
    if(seen.Contains(h)||t.Pid==Platform.Self||t.Key=="@files"||!Floating(t))return;
    if(!Read(h,Corner,out int cur)||cur<0||cur>3)return;
    seen.Add(h);
    if(!frames.TryGetValue(h,out Record r)||r.Owner.Pid!=t.Pid||r.Owner.AppPid!=t.AppPid||
       r.Owner.OwnerThread!=t.OwnerThread||r.Owner.WindowClass!=t.WindowClass){
     frames.Remove(h);
     // Store only identity, never titles, paths or file names.
     // A client that explicitly opts out of rounding may draw a custom frame.
     if(cur==1)return;
     var id=new TaskItem{Handle=h,Pid=t.Pid,AppPid=t.AppPid,OwnerThread=t.OwnerThread,WindowClass=t.WindowClass};
     frames[h]=r=new Record{Owner=id,Initial=cur,Applied=cur};
    }
    if(r.Released){r.ResetColor();return;}
    if(cur!=r.Applied){r.Applied=r.Initial;r.Released=true;r.ResetColor();return;}
    if(cur!=wanted){
     if(!Same(r.Owner)||!Write(h,Corner,wanted)){r.Released=true;r.ResetColor();return;}
     r.Applied=wanted;
    }
    if(!border)r.ResetColor();
    else if(!r.BorderUnavailable){
     int color=h==foreground?front:back;
     if(color!=r.Color&&Same(r.Owner)){
      if(Write(h,Border,color))r.Color=color;
      else {r.BorderUnavailable=true;r.ResetColor();}
     }
    }
   }
   foreach(var t in tasks)if(t!=null)Visit(t);
   // Common file dialogs are often owned, so not present in the Dock list.
   if(foreground!=IntPtr.Zero&&!seen.Contains(foreground)&&Class(foreground)=="#32770"&&FileDialog(foreground)){
    uint thread=GetWindowThreadProcessId(foreground,out var pid);
    Visit(new TaskItem{Handle=foreground,Pid=pid,OwnerThread=thread,WindowClass="#32770"});
   }
   foreach(var h in frames.Keys.Where(k=>!seen.Contains(k)).ToArray()){
    frames[h].Restore();frames.Remove(h);
   }
  }
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  public void Sync(IEnumerable<TaskItem> tasks)=>Sync(tasks,GetForegroundWindow());
 }
}
