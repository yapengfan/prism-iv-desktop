using System;
using System.IO;
using System.Linq;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Threading;

namespace Prism {
 // Sample our own GUI handles and committed private memory on the existing
 // pulse. No extra polling thread, process enumeration or per-sample objects.
 internal readonly struct GuiSample {
  [StructLayout(LayoutKind.Sequential)]struct PROCESS_MEMORY_COUNTERS_EX {
   public uint cb,PageFaultCount;
   public UIntPtr PeakWorkingSetSize,WorkingSetSize,QuotaPeakPagedPoolUsage,QuotaPagedPoolUsage,
     QuotaPeakNonPagedPoolUsage,QuotaNonPagedPoolUsage,PagefileUsage,PeakPagefileUsage,PrivateUsage;
  }
  static readonly uint size=(uint)Marshal.SizeOf(typeof(PROCESS_MEMORY_COUNTERS_EX));
  [DllImport("kernel32.dll")]static extern bool K32GetProcessMemoryInfo(IntPtr process,ref PROCESS_MEMORY_COUNTERS_EX stats,uint bytes);
  [DllImport("user32.dll")]static extern uint GetGuiResources(IntPtr process,uint flags);
  [DllImport("kernel32.dll")]static extern IntPtr GetCurrentProcess();
  internal readonly uint Gdi,User;
  internal readonly ulong PrivateMiB;
  internal GuiSample(uint gdi,uint user,ulong privateMiB){Gdi=gdi;User=user;PrivateMiB=privateMiB;}
  internal static GuiSample Read(IntPtr process){
   var stats=new PROCESS_MEMORY_COUNTERS_EX{cb=size};
   ulong mib=K32GetProcessMemoryInfo(process,ref stats,size)?stats.PrivateUsage.ToUInt64()>>20:0;
   return new GuiSample(GetGuiResources(process,0),GetGuiResources(process,1),mib);
  }
  internal static GuiSample Current()=>Read(GetCurrentProcess());
  // Zero denotes an unavailable reading. Reduce conservatively but never
  // park just because a counter failed. Valid emergency readings still win.
  internal bool Available=>Gdi>0&&User>0&&PrivateMiB>0;
  internal bool Warm=>!Available||Gdi>=384||User>=512||PrivateMiB>=640;
  internal bool High=>Gdi>=768||User>=1024||PrivateMiB>=1024;
  internal bool Critical=>Gdi>=1536||User>=2048||PrivateMiB>=1536;
  internal bool Cool=>Available&&Gdi<=240&&User<=320&&PrivateMiB<512;
 }
 internal enum GraphicsMode { Normal, Reduced, Parked }
 internal sealed class GraphicsPressure {
  internal const int GuardExit=14,Cooldown=6000;
  int high,backoff;
  long coolSince=-1,last=-1,rearmed=-1,parkedAt;
  internal GraphicsMode Mode{get;private set;}
  internal static bool Unsafe(GuiSample sample,ref int high){
   high=sample.High?high+1:0;
   return sample.Critical||high>=3;
  }
  internal GraphicsMode Observe(GuiSample sample,long now){
   if(Mode==GraphicsMode.Parked)return Mode; // a tray action is required
   if(Unsafe(sample,ref high)){Park(now);return Mode;}
   // A clock jump, a sleep interval, or an incomplete probe can't be
   // counted towards recovery. Repeated rebounds require 12 then 24 s.
   if(!sample.Cool||now<last||now-last>2000)coolSince=-1;
   last=now;
   if(Mode==GraphicsMode.Normal&&sample.Warm){
    backoff=rearmed>=0&&now>=rearmed&&now-rearmed<60000?Math.Min(2,backoff+1):0;
    Mode=GraphicsMode.Reduced;
   }else if(Mode==GraphicsMode.Reduced&&sample.Cool){
    if(coolSince<0)coolSince=now;
    if(now-coolSince>=(Cooldown<<backoff)){Mode=GraphicsMode.Normal;rearmed=now;}
   }
   return Mode;
  }
  internal void Park(long now){
   if(Mode==GraphicsMode.Parked)return;
   parkedAt=now;Mode=GraphicsMode.Parked;
  }
  internal bool Resume(GuiSample sample,long now){
   if(Mode!=GraphicsMode.Parked)return true;
   // With the native taskbar restored there is no periodic polling.
   // Require a fresh healthy sample on explicit resume and a minimum
   // delay since parking or the most recent unsafe attempt.
   if(!sample.Cool||now<parkedAt){parkedAt=now;return false;}
   if(now-parkedAt<Cooldown)return false;
   high=0;last=rearmed=now;coolSince=-1;Mode=GraphicsMode.Normal;return true;
  }
  // Record transitions only, off the UI thread. No titles, paths, process
  // lists, keystrokes, or network access. A read-only install is supported.
  static readonly object logLock=new object();
  internal static void Record(GraphicsMode mode,GuiSample sample){
   var when=DateTime.Now;
   long managed=GC.GetTotalMemory(false)>>20;
   bool board=System.Windows.Application.Current?.Windows.OfType<Board>().Any(b=>b.IsVisible)==true;
   ThreadPool.QueueUserWorkItem(_=>Write(when,mode.ToString(),sample," managedMiB="+managed+" board="+(board?1:0)));
  }
  // The guard exits immediately after releasing the native shell, so its
  // final observation must be written by that process before it returns.
  internal static void RecordGuard(GuiSample sample)=>Write(DateTime.Now,"Guard",sample);
  static void Write(DateTime when,string state,GuiSample sample,string extra=""){
   try{
    string line=String.Format("{0:yyyy-MM-dd HH:mm:ss} {1} GDI={2} USER={3} privateMiB={4}{5}\r\n",
     when,state,sample.Gdi,sample.User,sample.PrivateMiB,extra);
    var file=new FileInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Prism.resources.log"));
    lock(logLock){
     if(file.Exists&&(file.Attributes&FileAttributes.ReparsePoint)!=0)return;
     if(file.Exists&&file.Length>8192)File.WriteAllText(file.FullName,line);
     else File.AppendAllText(file.FullName,line);
    }
   }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.ComponentModel.Win32Exception){}
   catch(InvalidOperationException){}catch(System.Security.SecurityException){}
  }
 }

 internal sealed partial class Host {
  readonly GraphicsPressure graphics=new GraphicsPressure();
  bool conservative;
  // Don't keep recreating the same accelerated surfaces on every recovery.
  // Only change these layered windows, after load falls, once per session.
  internal void ChooseRenderer(System.Windows.Window w){
   if(!conservative||w==null)return;
   var target=(System.Windows.PresentationSource.FromVisual(w) as HwndSource)?.CompositionTarget;
   if(target!=null&&target.RenderMode!=RenderMode.SoftwareOnly)target.RenderMode=RenderMode.SoftwareOnly;
  }
  void RecoverRenderer(){
   if(conservative){ChooseRenderer(Dock);ChooseRenderer(board);}
  }
  void CheckGraphics(long now){
   if(smoke||paused||session?.Dormant==true)return;
   ObserveGraphics(GuiSample.Current(),now);
  }
  void ObserveGraphics(GuiSample sample,long now){
   var was=graphics.Mode;
   var mode=graphics.Observe(sample,now);
   if(sample.Available&&sample.Warm)conservative=true;
   if(mode==was)return;
   if(mode==GraphicsMode.Normal)RecoverRenderer();
   if(mode==GraphicsMode.Parked){ParkForGraphics(sample);return;}
   if(!smoke)GraphicsPressure.Record(mode,sample);
   ApplyBudget(covered&&Theme.Adaptive||budget.Quiet||budget.Stalled(watch.ElapsedMilliseconds));
   Dock.SetIconCache(mode==GraphicsMode.Normal);
  }
  internal void ParkForGraphics(GuiSample sample){
   conservative=true;
   graphics.Park(watch.ElapsedMilliseconds);
   if(!paused)Pause();
   ApplyBudget(true);
   Dock.SetIconCache(false);
   if(!smoke)GraphicsPressure.Record(GraphicsMode.Parked,sample);
  }
  bool CanResumeGraphics(){
   if(graphics.Mode!=GraphicsMode.Parked)return true;
   var sample=GuiSample.Current();
   if(!graphics.Resume(sample,watch.ElapsedMilliseconds)){
    Message("资源占用仍偏高或正在冷却。请至少等待 6 秒，再从托盘恢复 Prism。");return false;
   }
   RecoverRenderer();Dock.SetIconCache(true);
   if(!smoke)GraphicsPressure.Record(GraphicsMode.Normal,sample);
   ApplyBudget(covered&&Theme.Adaptive||budget.Quiet||budget.Stalled(watch.ElapsedMilliseconds));
   return true;
  }
 }
}
