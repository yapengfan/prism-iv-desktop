using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Prism {
 // Limit our own GUI handles, not the load of an unrelated foreground app.
 // A sample is two user32 counters on the existing pulse. No new polling
 // thread, allocations, process enumeration or registry changes.
 internal readonly struct GuiSample {
  [DllImport("user32.dll")]static extern uint GetGuiResources(IntPtr process,uint flags);
  [DllImport("kernel32.dll")]static extern IntPtr GetCurrentProcess();
  internal readonly uint Gdi,User;
  internal GuiSample(uint gdi,uint user){Gdi=gdi;User=user;}
  internal static GuiSample Read(IntPtr process)=>new GuiSample(GetGuiResources(process,0),GetGuiResources(process,1));
  internal static GuiSample Current()=>Read(GetCurrentProcess());
  internal bool Warm=>Gdi>=384||User>=512;
  internal bool High=>Gdi>=768||User>=1024;
  internal bool Critical=>Gdi>=1536||User>=2048;
  // A failed probe returns zero. Never count that as a healthy WPF host.
  internal bool Cool=>Gdi>0&&User>0&&Gdi<=240&&User<=320;
 }
 internal enum GraphicsMode { Normal, Reduced, Parked }
 internal sealed class GraphicsPressure {
  internal const int GuardExit=14;
  int high,cool;
  internal GraphicsMode Mode{get;private set;}
  internal GraphicsMode Observe(GuiSample sample){
   if(Mode==GraphicsMode.Parked)return Mode; // a tray action is required
   high=sample.High?high+1:0;
   cool=sample.Cool?Math.Min(5,cool+1):0;
   if(sample.Critical||high>=3)Mode=GraphicsMode.Parked;
   else if(sample.Warm)Mode=GraphicsMode.Reduced;
   else if(cool>=5)Mode=GraphicsMode.Normal;
   return Mode;
  }
  internal void Park(){Mode=GraphicsMode.Parked;}
  internal bool Resume(GuiSample sample){
   if(Mode!=GraphicsMode.Parked)return true;
   if(!sample.Cool)return false;
   high=cool=0;Mode=GraphicsMode.Normal;return true;
  }
  // Record transitions only, off the UI thread. No titles, paths, process
  // lists, keystrokes, or network access. A read-only install is supported.
  static readonly object logLock=new object();
  internal static void Record(GraphicsMode mode,GuiSample sample){
   var when=DateTime.Now;
   ThreadPool.QueueUserWorkItem(_=>{
    try{
     using(var self=Process.GetCurrentProcess()){
      string line=String.Format("{0:yyyy-MM-dd HH:mm:ss} {1} GDI={2} USER={3} privateMiB={4}\r\n",
       when,mode,sample.Gdi,sample.User,self.PrivateMemorySize64/1048576L);
      var file=new FileInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Prism.resources.log"));
      lock(logLock){
       if(file.Exists&&(file.Attributes&FileAttributes.ReparsePoint)!=0)return;
       if(file.Exists&&file.Length>8192)File.WriteAllText(file.FullName,line);
       else File.AppendAllText(file.FullName,line);
      }
     }
    }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.ComponentModel.Win32Exception){}
    catch(InvalidOperationException){}catch(System.Security.SecurityException){}
   });
  }
 }

 internal sealed partial class Host {
  readonly GraphicsPressure graphics=new GraphicsPressure();
  long nextGraphicsCheck;
  void CheckGraphics(long now){
   if(smoke||paused||session?.Dormant==true||now<nextGraphicsCheck)return;
   nextGraphicsCheck=now+1200;
   ObserveGraphics(GuiSample.Current());
  }
  void ObserveGraphics(GuiSample sample){
   var was=graphics.Mode;
   var mode=graphics.Observe(sample);
   if(mode==was)return;
   if(mode==GraphicsMode.Parked){ParkForGraphics(sample);return;}
   if(!smoke)GraphicsPressure.Record(mode,sample);
   ApplyBudget(covered&&Theme.Adaptive||budget.Quiet||budget.Stalled(watch.ElapsedMilliseconds));
   Dock.SetIconCache(mode==GraphicsMode.Normal);
  }
  internal void ParkForGraphics(GuiSample sample){
   graphics.Park();
   if(!paused)Pause();
   ApplyBudget(true);
   Dock.SetIconCache(false);
   if(!smoke)GraphicsPressure.Record(GraphicsMode.Parked,sample);
  }
  bool CanResumeGraphics(){
   if(graphics.Mode!=GraphicsMode.Parked)return true;
   var sample=GuiSample.Current();
   if(!graphics.Resume(sample)){
    Message("图形资源仍偏高。请先保存文件，稍后再从托盘恢复 Prism。");return false;
   }
   Dock.SetIconCache(true);
   if(!smoke)GraphicsPressure.Record(GraphicsMode.Normal,sample);
   ApplyBudget(covered&&Theme.Adaptive||budget.Quiet||budget.Stalled(watch.ElapsedMilliseconds));
   nextGraphicsCheck=0;
   return true;
  }
 }
}
