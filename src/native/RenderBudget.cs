using System;
using System.Runtime.InteropServices;
namespace Prism {
 // Small fixed-size native counters only. No WMI queries, handle cache,
 // process tree walk, image/title lookup, GPU polling or extra timer.
 internal sealed class RenderBudget {
  [StructLayout(LayoutKind.Sequential)]struct Memory{
   public uint Size,Used;public ulong Physical,Available,Page,FreePage,Virtual,FreeVirtual,Extended;
  }
  [StructLayout(LayoutKind.Sequential)]struct Usage{
   public uint Size,Faults;
   public UIntPtr Peak,Resident,PeakPaged,Paged,PeakNonpaged,Nonpaged,Pagefile,PeakPagefile;
  }
  [DllImport("kernel32.dll")]static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
  [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref Memory info);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
  [DllImport("kernel32.dll")]static extern IntPtr OpenProcess(uint access,bool inherit,uint id);
  [DllImport("kernel32.dll")]static extern bool GetProcessTimes(IntPtr h,out long created,out long exited,out long kernel,out long user);
  [DllImport("kernel32.dll")]static extern bool K32GetProcessMemoryInfo(IntPtr h,ref Usage data,uint size);
  [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
  long previousTotal,previousIdle,last=-1,previousApp,createdAt,next;
  uint previousPid;
  int heavy,clear,late;
  long previousFrame=-1,burstStart=-1,pressureUntil;
  public void BeginFrames(){previousFrame=-1;}
  public bool FrameLate(long now){
   long elapsed=previousFrame<0?0:now-previousFrame;previousFrame=now;
   if(elapsed<64||elapsed>600)return false;
   if(burstStart<0||now-burstStart>1050){burstStart=now;late=0;}
   if(++late<3)return false;
   pressureUntil=now+6000;burstStart=-1;late=0;return true;
  }
  internal bool Stalled(long now)=>now<pressureUntil;
  public bool Quiet{get;private set;}
  internal bool Evaluate(double cpu,double cores,uint used,ulong free,ulong resident){
   // Require two hot samples and five cool ones. A single bad sample
   // while opening a window should never cause mode oscillation.
   bool critical=used>=94||free<512UL*1024*1024||cpu>=.94;
   bool busy=critical||cpu>=.72||cores>=1.50||used>=86||
     resident>=3UL*1024*1024*1024&&cores>=.35;
   if(busy){heavy=Math.Min(2,heavy+1);clear=0;if(critical||heavy==2)Quiet=true;}
   else{
    heavy=0;
    if(cpu<.60&&cores<1.05&&used<83){clear=Math.Min(5,clear+1);if(clear==5)Quiet=false;}
    else clear=0;
   }
   return Quiet;
  }
  internal void SuspendSamples(){
   heavy=clear=late=0;last=previousFrame=burstStart=-1;next=pressureUntil=0;
   previousApp=previousTotal=previousIdle=createdAt=0;previousPid=0;
  }
  public bool Poll(long now,IntPtr foreground,bool enabled){
   if(!enabled){SuspendSamples();return Quiet=false;}
   if(now<next)return Quiet||Stalled(now);
   next=now+1200;
   var mem=new Memory{Size=(uint)Marshal.SizeOf(typeof(Memory))};
   if(!GlobalMemoryStatusEx(ref mem)||!GetSystemTimes(out var idle,out var k,out var u))return Quiet||Stalled(now);
   long total=k+u,app=0,start=0;
   double cores=0,cpu=0;ulong resident=0;
   GetWindowThreadProcessId(foreground,out uint pid);
   if(pid!=0&&pid!=Platform.Self){
    var handle=OpenProcess(0x1000,false,pid);
    if(handle!=IntPtr.Zero)try{
     if(GetProcessTimes(handle,out start,out _,out long pk,out long pu)){
      app=pk+pu;
      if(last>=0&&now>last&&pid==previousPid&&createdAt==start)
       cores=Math.Max(0,app-previousApp)/((now-last)*10000d);
     }
     var stats=new Usage{Size=(uint)Marshal.SizeOf(typeof(Usage))};
     if(K32GetProcessMemoryInfo(handle,ref stats,stats.Size))resident=stats.Resident.ToUInt64();
    }finally{CloseHandle(handle);}
   }
   if(last>=0&&total>previousTotal)cpu=1-(idle-previousIdle)/(double)(total-previousTotal);
   previousPid=pid;previousApp=app;createdAt=start;last=now;previousTotal=total;previousIdle=idle;
   return Evaluate(cpu,cores,mem.Used,mem.Available,resident)||Stalled(now);
  }
 }
}