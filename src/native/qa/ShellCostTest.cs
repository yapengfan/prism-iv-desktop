// Own process only. Measure a cold identity lookup (the hot path is cached).
using System;
using System.Diagnostics;
using System.Reflection;
using System.IO;
namespace Prism {
 static class ShellCostTest {
  public static int Main(){
   const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
   var name=(Func<uint,string>)Delegate.CreateDelegate(typeof(Func<uint,string>),typeof(InputFrames).GetMethod("Name",flags));
   uint id;string expected;
   using(var self=Process.GetCurrentProcess()){id=(uint)self.Id;expected=self.ProcessName;}
   if(!string.Equals(name(id),expected,StringComparison.OrdinalIgnoreCase)||!string.IsNullOrEmpty(name(uint.MaxValue)))return 1;
   var sw=new Stopwatch();var times=new double[19];var bytes=new long[times.Length];
   for(int i=0;i<times.Length;i++){
    var start=GC.GetAllocatedBytesForCurrentThread();sw.Restart();
    var value=name(id);
    sw.Stop();bytes[i]=GC.GetAllocatedBytesForCurrentThread()-start;times[i]=sw.Elapsed.TotalMilliseconds;
    if(value!=expected)return 2;
   }
   Array.Sort(times);Array.Sort(bytes);
   Console.WriteLine("PASS process identity, unavailable PID; cold lookup p50={0:F4}ms managed={1}B",times[9],bytes[9]);
   return 0;
  }
 }
}