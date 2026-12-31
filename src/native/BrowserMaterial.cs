using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
namespace Prism {
 internal sealed partial class Browser {
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int length);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int length);
  bool nativeGlass;
  public bool Immersive { get; private set; }
  Rect previousBounds;
  WindowState previousState;
  public void ToggleFullscreen(){
    if(!IsLoaded)return;
    DismissSignalMenu();
    var chrome=WindowChrome.GetWindowChrome(this);
    if(!Immersive){
      var handle=new WindowInteropHelper(this).Handle;
      var display=System.Windows.Forms.Screen.FromHandle(handle).Bounds;
      var scale=VisualTreeHelper.GetDpi(this);
      var full=DisplayFit.Logical(display,scale.DpiScaleX,scale.DpiScaleY);
      if(full.IsEmpty)return;
      previousState=WindowState;
      previousBounds=WindowState==WindowState.Normal?new Rect(Left,Top,ActualWidth,ActualHeight):RestoreBounds;
      Immersive=true;
      WindowState=WindowState.Normal;
      chrome.ResizeBorderThickness=new Thickness(0);
      ResizeMode=ResizeMode.NoResize;
      DisplayFit.Position(this,full);
    }else{
      Immersive=false;
      ResizeMode=ResizeMode.CanResize;
      chrome.ResizeBorderThickness=new Thickness(5);
      if(!previousBounds.IsEmpty){
        var dpi=VisualTreeHelper.GetDpi(this);
        var areas=System.Array.ConvertAll(System.Windows.Forms.Screen.AllScreens,
         s=>DisplayFit.Logical(LayoutSlot.Work(s),dpi.DpiScaleX,dpi.DpiScaleY));
        DisplayFit.Position(this,DisplayFit.Reachable(previousBounds,areas,DisplayFit.Work(this)));
      }
      if(previousState==WindowState.Maximized)WindowState=WindowState.Maximized;
    }
    FilePeer.Publish(this);ApplyMaterial();Recoat();UpdateBar();
  }
  // A non-layered HWND allows DWM to diffuse what is behind this window.
  // Never show raw, legible desktop pixels through the working surface.
  void PrepareMaterial(){
    AllowsTransparency=false;
    Background=Theme.B(Theme.Base);
    WindowChrome.SetWindowChrome(this,new WindowChrome{
      GlassFrameThickness=WindowChrome.GlassFrameCompleteThickness,
      ResizeBorderThickness=new Thickness(5),CornerRadius=new CornerRadius(0),
      CaptionHeight=0,UseAeroCaptionButtons=false
    });
    SourceInitialized+=(s,e)=>{ApplyMaterial();Recoat();};
    Loaded+=(s,e)=>{ApplyMaterial();Recoat();};
  }
  double FrameRadius=>Immersive||WindowState==WindowState.Maximized?0:Theme.Radius<=0?0:Theme.Radius<=6?4:8;
  Glass Coating()=>new Glass(nativeGlass?"finder":"paper",FrameRadius){FlushEdges=Immersive||WindowState==WindowState.Maximized};
  void Recoat(){
    if(root==null||root.Children.Count==0)return;
    root.Children.RemoveAt(0);root.Children.Insert(0,Coating());ClipSurface();
  }
  void ApplyMaterial(){
    var h=new WindowInteropHelper(this).Handle;
    if(h==IntPtr.Zero)return;
    nativeGlass=false;
    int dark=Theme.Dark?1:0,curve=Immersive||Theme.Radius<=0?1:Theme.Radius<=6?3:2,backdrop=SystemParameters.HighContrast?1:3;
    int edge=-2;
    var target=HwndSource.FromHwnd(h)?.CompositionTarget;
    if(target!=null){
      DwmSetWindowAttribute(h,20,ref dark,4);
      DwmSetWindowAttribute(h,33,ref curve,4);
      DwmSetWindowAttribute(h,34,ref edge,4);
      nativeGlass=backdrop==3&&DwmSetWindowAttribute(h,38,ref backdrop,4)==0&&
       DwmGetWindowAttribute(h,38,out int actual,4)==0&&actual==3;
      target.BackgroundColor=nativeGlass?Colors.Transparent:Theme.Base;
    }
    Background=nativeGlass?Brushes.Transparent:Theme.B(Theme.Base);
  }
 }
}
