using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace Prism {
 static class ResourceTest{
  [DllImport("user32.dll")]static extern IntPtr SendMessageW(IntPtr h,int m,IntPtr w,IntPtr l);
  static void Assert(bool value,string name){if(!value)throw new Exception(name);}
  [STAThread]static int Main(){
   try{
    Application.EnableVisualStyles();
    using(var source=new Form())
    using(var list=new ListView()){
     var hwnd=list.Handle;uint pid=Platform.Self;
     var lease=new DesktopAccent(x=>x==pid?hwnd:IntPtr.Zero);
     int M(int msg,int w=0,int l=0)=>unchecked((int)SendMessageW(hwnd,msg,new IntPtr(w),new IntPtr(l)).ToInt64());
     int old=M(0x10b0),style=M(0x1037);
     try{
      DesktopAccent.Publish(source.Handle,0x121212+1);
      lease.Check(pid,(int)pid,source.Handle);
      Assert(M(0x10b0)==0x121212&&M(0x1037)==(style|DesktopAccent.Mask),"outline readback");
      DesktopAccent.Publish(source.Handle,0x0099ff+1);
      lease.Check(pid,(int)pid,source.Handle);
      Assert(M(0x10b0)==0x0099ff,"recolor");
      lease.Check(pid,(int)pid+1,source.Handle);
      Assert(M(0x10b0)==old&&M(0x1037)==style,"owner loss restores original");
      lease.Check(pid,(int)pid,source.Handle);
      M(0x10b1,0,0x006633);
      lease.Release();
      Assert(M(0x10b0)==0x006633&&M(0x1037)==style,"do not overwrite later changes");
      DesktopAccent.Publish(source.Handle,0);
      lease.Check(pid,(int)pid,source.Handle);
      Assert(M(0x10b0)==0x006633&&M(0x1037)==style,"off");
      Console.WriteLine("ListView selection outline borrowed, recolored, released, external changes preserved");
     }finally{lease.Release();}
    }
    Assert(InputFrames.Compact(new System.Windows.Rect(80,980,599,50),1706,1066)&&
       !InputFrames.Compact(new System.Windows.Rect(0,0,1706,1066),1706,1066),"exclude fullscreen transparent hosts");
    var budget=new RenderBudget();
    Assert(!budget.FrameLate(1)&&!budget.FrameLate(78)&&!budget.FrameLate(156)&&budget.FrameLate(247),"composition drop trigger");
    Assert(budget.Stalled(6200)&&!budget.Stalled(6247),"bounded pause");
    budget.BeginFrames();
    for(int i=0;i<300;i++)Assert(!budget.FrameLate(8300+i*33),"healthy frames");
    for(int i=0;i<8;i++){
      budget.BeginFrames();Assert(!budget.FrameLate(20000+i*900),"normal idle frame gap");
    }
    const ulong gib=1024UL*1024*1024;
    Assert(!budget.Evaluate(.20,.42,58,gib*8,gib*4)&&budget.Evaluate(.20,.42,58,gib*8,gib*4),"working set plus cores");
    Assert(!budget.Poll(1,IntPtr.Zero,false)&&!budget.Quiet,"manual override");
    Assert(!budget.Evaluate(.75,0,45,gib*8,0)&&budget.Evaluate(.72,0,45,gib*8,0),"system cpu");
    budget.Poll(10,IntPtr.Zero,false);
    Assert(budget.Evaluate(.15,0,80,320UL*1024*1024,0),"low available memory");
    Console.WriteLine("Budget tests passed, system CPU, foreground CPU and memory, composition stalls, cooldown, override");
    int cases=0;
    foreach(var area in new[]{new Rectangle(-1920,-239,1919,1079),new Rectangle(0,0,2560,1600),new Rectangle(2577,-280,1081,1921)}){
     for(int count=2;count<=6;count++){
      int pixels=0;
      for(int i=0;i<count;i++){
       var r=LayoutSlot.Tile(area,count,i);
       Assert(area.Contains(r)&&!r.IsEmpty,"contained tile");
       for(int n=0;n<i;n++)Assert(!r.IntersectsWith(LayoutSlot.Tile(area,count,n)),"no overlap");
       pixels+=r.Width*r.Height;
       var spec=new LayoutSlot{Key="qa",Count=1,Index=0,Monitor="mock",Model=""};
       Assert(spec.Measure(r,area)&&spec.IsValid&&spec.Bounds(area)==r,"ratio roundtrip");
       cases++;
      }
      Assert(pixels==area.Width*area.Height,"no gaps");
     }
    }
    Console.WriteLine(cases+" layout round trips passed on portrait, negative origin and odd monitor geometry");
    return 0;
   }catch(Exception e){Console.WriteLine(e);return 1;}
  }
 }
}
