using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

namespace Prism {
 // The file window owns its own WPF dispatcher, render channel, shell calls and
 // heap. Never synchronously send a message to it from the Dock dispatcher.
 internal static class FilePeer {
  const string mark="Prism.IV.Desktop.Files.23";
  const int Visible=1,Full=2,Drag=4,Toggle=0x8000+0x4e1,Native=Toggle+1;
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool SetPropW(IntPtr h,string name,IntPtr value);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetPropW(IntPtr h,string name);
  [DllImport("user32.dll")]static extern bool PostMessageW(IntPtr h,int msg,IntPtr w,IntPtr l);
  [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(uint pid);
  [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr h);
  const int Minimize=Toggle+2;
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowW(string cls,string caption);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessageTimeoutW(IntPtr h,int msg,IntPtr w,IntPtr l,uint flags,uint ms,out IntPtr result);
  static Browser peer;
  // Preserve the yellow button's funnel animation if the Dock is available.
  // A paused, missing or busy Dock never prevents the file window minimizing.
  static bool MinimizeWithDock(IntPtr files){
   var h=FindWindowW(null,"Prism Dock");
   return h!=IntPtr.Zero&&GetWindowThreadProcessId(h,out uint pid)!=0&&FileRoute.SameImage(pid)&&
     SendMessageTimeoutW(h,Minimize,files,IntPtr.Zero,2,160,out var reply)!=IntPtr.Zero&&reply==new IntPtr(1);
  }
  internal static void Bind(Shelf dock,Func<IntPtr,bool> minimize){
   HwndSource.FromHwnd(new WindowInteropHelper(dock).Handle).AddHook(
    (IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled)=>{
     if(msg!=Minimize)return IntPtr.Zero;
     handled=true;return minimize(w)?new IntPtr(1):IntPtr.Zero;
    });
  }
  internal static void Publish(Browser b){
    if(peer!=b)return;
    var h=new WindowInteropHelper(b).Handle;
    if(h!=IntPtr.Zero)SetPropW(h,mark,new IntPtr(Visible|(b.Immersive?Full:0)|(b.DraggingFiles?Drag:0)));
  }
  internal static void Attach(Browser b,Func<WindowState> prior){
    peer=b;Publish(b);
    b.MinimizeRequested=async ()=>{
     var h=new WindowInteropHelper(b).Handle;
     if(Theme.FunnelEnabled&&Theme.Animate&&await Task.Run(()=>MinimizeWithDock(h)))return;
     if(peer==b&&b.IsEnabled)b.WindowState=WindowState.Minimized;
    };
    b.Closed+=(s,e)=>peer=null;
    HwndSource.FromHwnd(new WindowInteropHelper(b).Handle).AddHook(
     (IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled)=>{
      if(msg!=Toggle&&msg!=Native)return IntPtr.Zero;
      handled=true;
      b.Dispatcher.BeginInvoke(new Action(()=>{
       if(peer!=b||!b.IsEnabled)return;
       if(msg==Native){FileRoute.Native(b.CurrentFolder);return;}
       bool resume=b.WindowState==WindowState.Minimized&&b.Immersive;
       if(b.WindowState==WindowState.Minimized)b.WindowState=prior();
       b.Activate();if(!resume)b.ToggleFullscreen();
      }));
      return IntPtr.Zero;
     });
  }
  static bool Flag(IntPtr h,int flag)=>h!=IntPtr.Zero&&(GetPropW(h,mark).ToInt64()&flag)!=0;
  internal static bool Recognize(IntPtr h,uint pid)=>Flag(h,Visible)&&FileRoute.SameImage(pid);
  internal static bool IsFull(IntPtr h)=>Flag(h,Full);
  internal static bool Dragging(IntPtr h)=>Flag(h,Drag);
  internal static bool Fits(IntPtr h,int width,int height){
   double scale=Math.Max(96u,GetDpiForWindow(h))/96d;
   return width>=496*scale&&height>=424*scale;
  }
  internal static bool Command(TaskItem t,bool native){
   if(t==null||t.Key!="@files"||!WindowOps.Same(t)||!Flag(t.Handle,Visible))return false;
   AllowSetForegroundWindow(t.Pid);
   return PostMessageW(t.Handle,native?Native:Toggle,IntPtr.Zero,IntPtr.Zero);
  }
  static readonly SemaphoreSlim gate=new SemaphoreSlim(1);
  static int waiting;
  internal static async Task<bool> Send(string path,int op=0){
   // Bound both queued shell requests and cold launch attempts. A hung file
   // window must not make a second Dock or an unbounded queue of processes.
   if(Interlocked.Increment(ref waiting)>8){Interlocked.Decrement(ref waiting);return false;}
   try{
    if(!await gate.WaitAsync(1800).ConfigureAwait(false))return false;
    try{return await Task.Run(()=>Deliver(path,op)).ConfigureAwait(false);}
    finally{gate.Release();}
   }finally{Interlocked.Decrement(ref waiting);}
  }
  static bool Deliver(string path,int op){
   try{
    if(!FileRoute.Location(path,out var full,out _))return false;
    bool? delivered=FileRoute.Forward("window",full,op);
    if(delivered.HasValue)return delivered.Value;
    if(op==FileRoute.Refresh||op==FileRoute.Check)return false;
    var exe=typeof(FilePeer).Assembly.Location;
    string args;
    if(op==FileRoute.Show)args="--files-show";
    else if(op>=FileRoute.Group)args="--folder-group "+(op-FileRoute.Group);
    else{
     args=op==FileRoute.Select?"--select":"--folder";
     if(full!=null){
      string trimmed=full.TrimEnd('\\');
      args+=" \""+trimmed+new string('\\',2*(full.Length-trimmed.Length))+"\"";
     }
    }
    using(var p=Process.Start(new ProcessStartInfo(exe,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(exe)})){
     if(p==null)return false;
     AllowSetForegroundWindow((uint)p.Id);
     // The listener is installed before the first input idle. Keep subsequent
     // calls queued here, never on the UI thread. Cold-start races are also
     // serialized by the standalone mutex in FileRoute.
     try{p.WaitForInputIdle(1100);}catch(InvalidOperationException){}
     return !p.HasExited||p.ExitCode==0;
    }
   }catch(Exception){return false;}
  }
 }
}
