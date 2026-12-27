using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Net.NetworkInformation;
using System.IO;
using Forms=System.Windows.Forms;

namespace Prism {
 internal static class Platform {
  [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h,int i);
  [DllImport("user32.dll")] static extern int SetWindowLongW(IntPtr h,int i,int v);
  [DllImport("user32.dll")] static extern bool GetCursorPos(out PT p);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Box r);
  [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassNameW(IntPtr h,System.Text.StringBuilder s,int n);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint process);
  [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
  [StructLayout(LayoutKind.Sequential)] struct PT {public int X,Y;}
  [StructLayout(LayoutKind.Sequential)] struct Box {public int X,Y,R,B;}
  public static readonly uint Self=GetCurrentProcessId();
  public static double Dpi=1;
  public static Rect Area{get{
    // WPF caches WorkArea until a global settings broadcast. Edge mode only
    // notifies affected clients and the UI can be one of the other windows.
    if(Theme.Edge&&Dpi>0){
      var area=EdgeWorkArea.Current();
      if(!area.IsEmpty)return new Rect(area.X/Dpi,area.Y/Dpi,area.Width/Dpi,area.Height/Dpi);
    }
    return SystemParameters.WorkArea;
  }}
  public static Point Cursor {get{GetCursorPos(out var p);return new Point(p.X/Dpi,p.Y/Dpi);}}
  public static bool Own(IntPtr hwnd){
    GetWindowThreadProcessId(hwnd,out var pid);return pid==Self;
  }
  [ThreadStatic]static System.Text.StringBuilder classBuffer;
  public static bool Desktop(IntPtr h){
    if(h==IntPtr.Zero||h==GetDesktopWindow())return true;
    var name=classBuffer??(classBuffer=new System.Text.StringBuilder(90));
    int n=GetClassNameW(h,name,name.Capacity);
    if(n!="WorkerW".Length&&n!="Shell_TrayWnd".Length&&n!="Shell_SecondaryTrayWnd".Length)return false;
    switch(name.ToString()){case "Progman":case "WorkerW":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":return true;}
    return false;
  }
  public static Rect Bounds(IntPtr h){
    if(!GetWindowRect(h,out var b)||b.R<b.X||b.B<b.Y)return Rect.Empty;
    return new Rect(b.X/Dpi,b.Y/Dpi,(b.R-b.X)/Dpi,(b.B-b.Y)/Dpi);
  }
  public static bool Battery { get{try{return Forms.SystemInformation.PowerStatus.PowerLineStatus==Forms.PowerLineStatus.Offline;}catch{return false;}}}
  public static bool Network {get{try{return NetworkInterface.GetIsNetworkAvailable();}catch{return false;}}}
  internal static void PassThrough(Window w,bool enabled){
    var h=new WindowInteropHelper(w).Handle;
    if(h==IntPtr.Zero)return;
    const int transparent=0x20;
    int style=GetWindowLongW(h,-20);
    int next=enabled?style|transparent:style&~transparent;
    if(next!=style)SetWindowLongW(h,-20,next);
  }
  internal static void ClickToDismiss(Window w,bool enabled){
    var h=new WindowInteropHelper(w).Handle;
    if(h==IntPtr.Zero)return;
    const int noActivate=0x08000000;
    var style=GetWindowLongW(h,-20);
    var next=enabled?style&~noActivate:style|noActivate;
    if(next!=style)SetWindowLongW(h,-20,next);
  }
  public static void Floating(Window w){
    w.WindowStyle=WindowStyle.None;w.AllowsTransparency=true;w.Background=Brushes.Transparent;
    w.ResizeMode=ResizeMode.NoResize;w.ShowActivated=false;w.Focusable=false;
    w.ShowInTaskbar=false;w.Topmost=true;w.WindowStartupLocation=WindowStartupLocation.Manual;
    w.SourceInitialized+=(o,e)=>{
     var h=new WindowInteropHelper(w).Handle;
     SetWindowLongW(h,-20,GetWindowLongW(h,-20)|0x08000000|0x80);
     Dpi=VisualTreeHelper.GetDpi(w).DpiScaleX;
    };
  }
  static readonly Dictionary<string,string> pages=new Dictionary<string,string>{
    {"settings",""},{"display","display"},{"sound","sound"},{"net","network-status"},{"bluetooth","bluetooth"},
    {"personal","personalization"},{"power","powersleep"},{"storage","storagesense"},{"access","easeofaccess"},
    {"taskbar","taskbar"},{"alerts","notifications"},{"multitask","multitasking"},{"windowsupdate","windowsupdate"},
    {"lock","lockscreen"},{"devices","printers"},{"privacy","privacy"},{"clipboard","clipboard"}
  };
  public static bool IsAction(string s)=>s=="start"||s=="search"||s=="task"||s=="quick"||s=="notice"||s=="tray"||s=="desktop"||s=="widgets";
  public static bool Open(string verb){
    if(IsAction(verb))return NativeActions.TryOpen(verb);
    ProcessStartInfo request;
    if(verb=="connections")request=new ProcessStartInfo("ms-availablenetworks:");
    else if(pages.TryGetValue(verb,out var uri))request=new ProcessStartInfo("ms-settings:"+uri);
    else return false;
    request.UseShellExecute=true;
    try{using(var started=Process.Start(request))return true;}catch{return verb=="connections"&&Open("net");}
  }
 }
}
