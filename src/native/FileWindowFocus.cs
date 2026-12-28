using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace Prism {
 internal static class FileWindowFocus {
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")]static extern bool IsWindowEnabled(IntPtr h);
  [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref InputStamp info);
  [StructLayout(LayoutKind.Sequential)]struct InputStamp{public int Size,Tick;}
  static bool Current(IntPtr source,int start)=>source!=IntPtr.Zero&&
   unchecked((uint)(Environment.TickCount-start))<900&&GetForegroundWindow()==source;
  // Cold start on 25H2: a visible WPF window can be active on our own
  // thread while the launching client is still in front.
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
 }
}
