// Isolate the cost of turning OS enumeration results into rows. Reuse
// cached metadata on QA files only. Does not time the disk or the UI.
using System;
using System.IO;
using System.Diagnostics;
namespace Prism {
 internal sealed partial class Browser {
  internal static int CheckMetadata(){
   string exe=typeof(Browser).Assembly.Location;
   var names=new FileSystemInfo[]{new FileInfo(exe),new FileInfo(typeof(Browser).Assembly.Location),
     new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory),new FileInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MetadataCostTest.cs"))};
   var today=DateTime.Today;
   foreach(var file in names){
    file.Refresh();
    if(!file.Exists)return 2;
    foreach(var day in new[]{today,today.AddDays(-10),file.LastWriteTime.Date}){
     bool folder=file is DirectoryInfo;
     string expected=folder?"文件夹":file.Extension.Length>1?file.Extension.Substring(1).ToUpperInvariant():"文件";
     string label=file.LastWriteTime.Date==day?"今天  "+file.LastWriteTime.ToString("HH:mm"):file.LastWriteTime.ToString("yyyy-MM-dd  HH:mm");
     var row=DiskEntry(file,folder,day);
     if(row.Name!=file.Name||row.Kind!=expected||row.Detail!=label||row.Location!=file.FullName||row.Folder!=folder||
        row.Bytes!=(folder?0:((FileInfo)file).Length)||row.Modified!=file.LastWriteTime)return 3;
    }
   }
   var rows=new Entry[12000];
   var times=new double[11];var alloc=new long[11];
   var sw=new Stopwatch();
   for(int sample=-1;sample<times.Length;sample++){
    long start=GC.GetAllocatedBytesForCurrentThread();sw.Restart();
    for(int i=0;i<rows.Length;i++){
     var file=names[i%names.Length];rows[i]=DiskEntry(file,file is DirectoryInfo,today);
    }
    int total=0;
    for(int i=0;i<60;i++)total+=rows[i].Kind.Length+rows[i].Detail.Length;
    sw.Stop();if(total<300)return 4;
    if(sample>=0){alloc[sample]=GC.GetAllocatedBytesForCurrentThread()-start;times[sample]=sw.Elapsed.TotalMilliseconds;}
   }
   Array.Sort(times);Array.Sort(alloc);
   Console.WriteLine("PASS 12000 cached entries / 60 visible: projection p50={0:F3}ms managed={1}B",times[5],alloc[5]);
   return 0;
  }
 }
 internal static class MetadataCostTest {
  public static int Main()=>Browser.CheckMetadata();
 }
}