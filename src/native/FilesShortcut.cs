using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Prism {
 // One explicit accelerator. No text translation, key logging, or re-sending input.
 internal sealed class FilesShortcut : IDisposable {
  internal enum Route { Pass, Consume, Open }
  internal static Route Decide(ref bool held,bool up,bool win,bool other,bool repeat){
   if(up){held=false;return Route.Pass;}
   if(held)return Route.Consume;
   if(!win||other||repeat)return Route.Pass;
   held=true;
   return Route.Open;
  }
  delegate IntPtr Proc(int code,IntPtr message,IntPtr data);
  [DllImport("user32.dll")]static extern IntPtr SetWindowsHookExW(int id,Proc callback,IntPtr module,uint thread);
  [DllImport("user32.dll")]static extern bool UnhookWindowsHookEx(IntPtr hook);
  [DllImport("user32.dll")]static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetModuleHandleW(string name);
  [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")]static extern bool IsWindowEnabled(IntPtr h);
  [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref InputStamp info);
  [StructLayout(LayoutKind.Sequential)]struct InputStamp{public int Size,Tick;}
  static bool Down(int key)=>GetAsyncKeyState(key)<0;
  readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
  readonly Func<Window> open;
  readonly Proc callback;
  volatile Dispatcher pump;
  volatile bool stopped,installed;
  bool held;
  public bool Ready=>installed&&!stopped;
  public FilesShortcut(Func<Window> target){
   open=target;
   callback=Filter;
   new Thread(Run){IsBackground=true,Name="Prism · Win+E"}.Start();
  }
  void Run(){
   var loop=Dispatcher.CurrentDispatcher;
   pump=loop;
   if(stopped)return;
   IntPtr hook;
   try{hook=SetWindowsHookExW(13,callback,GetModuleHandleW(null),0);}
   catch(System.ComponentModel.Win32Exception){return;}
   if(hook==IntPtr.Zero)return;
   try{
    installed=true;
    if(!stopped)Dispatcher.Run();
   }finally{installed=false;UnhookWindowsHookEx(hook);GC.KeepAlive(callback);}
  }
  IntPtr Filter(int code,IntPtr message,IntPtr data){
   // Only E can match. Windows has already processed the earlier modifier events.
   if(code==0&&!stopped&&data!=IntPtr.Zero&&Marshal.ReadInt32(data)==0x45){
    int flags=Marshal.ReadInt32(data,8);
    if((flags&2)==0){
     bool up=(flags&128)!=0;
     bool win=!up&&(Down(91)||Down(92));
     bool other=win&&((flags&32)!=0||Down(16)||Down(17)||Down(18));
     var result=Decide(ref held,up,win,other,win&&Down(69));
     if(result==Route.Open){
      if(ui.HasShutdownStarted){held=false;return CallNextHookEx(IntPtr.Zero,code,message,data);}
      var source=GetForegroundWindow();int start=Environment.TickCount;
      try{ui.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
       if(!Ready||!Current(source,start))return;
       var window=open();
       if(window!=null&&window.IsVisible&&window.IsEnabled)
        RequestFocus(new WindowInteropHelper(window).Handle,source,start,()=>Ready);
      }));}
      catch(InvalidOperationException){held=false;return CallNextHookEx(IntPtr.Zero,code,message,data);}
     }
     if(result!=Route.Pass)return new IntPtr(1);
    }
   }
   return CallNextHookEx(IntPtr.Zero,code,message,data);
  }
  static bool Current(IntPtr source,int start)=>source!=IntPtr.Zero&&
   unchecked((uint)(Environment.TickCount-start))<900&&GetForegroundWindow()==source;
  // Cold start on 25H2: a visible WPF window can be active on our own
  // thread while the shortcut's original client is still in front.
  // Ask for focus once, on our own window only. Never retry over a user switch.
  internal static void RequestFocus(IntPtr target,IntPtr source,int start,Func<bool> enabled){
   if(target==IntPtr.Zero||source==target||!Current(source,start)||!Platform.Own(target))return;
   var stamp=new InputStamp{Size=8};
   if(!GetLastInputInfo(ref stamp))return;
   Task.Run(()=>{
    bool Valid()=>enabled()&&Current(source,start)&&Platform.Own(target)&&IsWindowVisible(target)&&IsWindowEnabled(target);
    try{
     if(!Valid())return;
     var element=AutomationElement.FromHandle(target);
     var now=new InputStamp{Size=8};
     if(element!=null&&Valid()&&GetLastInputInfo(ref now)&&now.Tick==stamp.Tick)element.SetFocus();
    }catch(ElementNotAvailableException){}catch(ElementNotEnabledException){}
     catch(InvalidOperationException){}catch(COMException){}catch(ArgumentException){}catch(UnauthorizedAccessException){}
   });
  }
  public void Dispose(){
   stopped=true;
   var loop=pump;
   if(loop!=null&&!loop.HasShutdownStarted){
    try{loop.BeginInvokeShutdown(DispatcherPriority.Send);}catch(InvalidOperationException){}
   }
  }
 }
}
