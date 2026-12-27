using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;

namespace Prism {
 // Only the geometry of a visible, compact input surface is relevant.
 // No hooks, keys, UI Automation, selected text, clipboard, or title lookup.
 // Never move an IME panel. Keep the native edge where the client draws it.
 internal sealed class InputFrames {
  [StructLayout(LayoutKind.Sequential)]struct Box{public int L,T,R,B;}
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowExW(IntPtr parent,IntPtr last,string cls,string name);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll")]static extern uint GetWindowLongW(IntPtr h,int attr);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Box r);
  [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int bytes);
  [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int bytes);
  static readonly string[] classes={"ApplicationFrameWindow","Windows.UI.Core.CoreWindow",
   "WindowsInternal.ComposableShell.Experiences.TextInput.InputApp","CandidateWindow","IME_Candidate_Window","IMEUI"};
  sealed class State{
   public uint Pid,Thread;
   public int Corner=-1,Applied=-1,Generation;
   public bool Compatible,Input;
   public bool Same(IntPtr h)=>GetWindowThreadProcessId(h,out var pid)==Thread&&pid==Pid;
   public void Release(IntPtr h){
    if(Corner>=0&&Applied!=Corner&&Same(h)&&DwmGetWindowAttribute(h,33,out int now,4)==0&&now==Applied)
     DwmSetWindowAttribute(h,33,ref Corner,4);
   }
  }
  readonly Dictionary<IntPtr,State> entries=new Dictionary<IntPtr,State>();
  readonly List<IntPtr> stale=new List<IntPtr>();
  int generation;
  long next;
  bool overlap;
  public void Release(){
   foreach(var pair in entries)pair.Value.Release(pair.Key);
   entries.Clear();next=0;overlap=false;
  }
  internal static bool Compact(Rect r,double width,double height)=>
   !r.IsEmpty&&r.Width>=40&&r.Height>=12&&r.Width<width*.97&&r.Height<height*.92;
  static string Name(uint pid)=>DockArt.ProcessBaseName(pid);
  bool Check(IntPtr h,string cls,Rect dock,double dpi){
   const uint transparent=0x20,layered=0x80000,top=8,popup=0x08000000;
   uint ex=GetWindowLongW(h,-20);
   if((ex&transparent)!=0||(ex&(top|popup))==0||!IsWindowVisible(h)||IsIconic(h))return false;
   if(!GetWindowRect(h,out var r)||r.R<=r.L||r.B<=r.T)return false;
   var region=new Rect(r.L/dpi,r.T/dpi,(r.R-r.L)/dpi,(r.B-r.T)/dpi);
   if(!Compact(region,SystemParameters.PrimaryScreenWidth,SystemParameters.PrimaryScreenHeight)||
      DwmGetWindowAttribute(h,14,out int cloak,4)!=0||cloak!=0)return false;
   uint tid=GetWindowThreadProcessId(h,out uint pid);
   if(tid==0||pid==Platform.Self)return false;
   if(!entries.TryGetValue(h,out var state)||state.Pid!=pid||state.Thread!=tid){
    var process=Name(pid);
    bool input=DockBlend.InputSurface(cls,ex,()=>process);
    // Only an OS-owned frame with enabled nonclient drawing is eligible.
    // A layered/transparent client could otherwise grow a rectangular box.
    bool windows=input&&(String.Equals(process,"TextInputHost",StringComparison.OrdinalIgnoreCase)||
        String.Equals(process,"explorer",StringComparison.OrdinalIgnoreCase));
    entries[h]=state=new State{Pid=pid,Thread=tid,Input=input,Compatible=windows&&
     (ex&layered)==0&&DwmGetWindowAttribute(h,1,out int nc,4)==0&&nc!=0};
   }
   state.Generation=generation;
   if(!state.Input)return false;
   if(state.Compatible){
    if(Theme.OuterEdges==0||SystemParameters.HighContrast){
     state.Release(h);state.Corner=state.Applied=-1;
    }else if(DwmGetWindowAttribute(h,33,out int cur,4)==0&&cur>=0&&cur<=3){
     if(state.Corner<0){state.Corner=state.Applied=cur;if(cur==1)state.Compatible=false;}
     if(cur!=state.Applied){state.Corner=state.Applied=-1;state.Compatible=false;}
     int desired=Theme.Radius<=0?1:Theme.Radius<=6?3:2;
     if(state.Compatible&&cur!=desired&&state.Same(h)){
      if(DwmSetWindowAttribute(h,33,ref desired,4)==0)state.Applied=desired;else state.Compatible=false;
     }
    }else state.Compatible=false;
   }
   return !dock.IsEmpty&&region.IntersectsWith(dock);
  }
  internal bool Poll(long now,Rect dock,double dpi,bool responsive){
   if(now<next&&!responsive)return overlap;
   if(dpi<=0||dock.IsEmpty)return false;
   overlap=false;generation++;
   foreach(var kind in classes){
    IntPtr h=IntPtr.Zero;
    for(int i=0;i<12;i++){
     h=FindWindowExW(IntPtr.Zero,h,kind,null);
     if(h==IntPtr.Zero)break;
     if(Check(h,kind,dock,dpi))overlap=true;
    }
   }
   stale.Clear();
   foreach(var entry in entries)if(entry.Value.Generation!=generation){
    entry.Value.Release(entry.Key);stale.Add(entry.Key);
   }
   foreach(var h in stale)entries.Remove(h);
   next=now+(overlap||entries.Count!=0?145:Theme.Quiet?760:460);return overlap;
  }
 }
}
