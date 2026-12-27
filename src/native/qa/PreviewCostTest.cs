// Decode only deterministic synthetic fixtures in a throwaway QA directory.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Prism {
 internal sealed partial class Browser {
  internal static void MeasurePreviewCost(string dir){
   string photo=Path.Combine(dir,"test.jpg"),doc=Path.Combine(dir,"large.txt"),office=Path.Combine(dir,"draft.docx");
   string sample=new string('文',36000);
   var image=new Entry{Name="test.jpg",Location=photo};
   var text=new Entry{Name="large.txt",Location=doc};
   var col=typeof(Browser).GetMethod("ReadColumnPreview",BindingFlags.NonPublic|BindingFlags.Static);
   object Read(Entry row,CancellationToken token){
    if(col==null){
     object value=ReadPreview(row);
     return value is string s?s.Substring(0,Math.Min(1800,s.Length)):value;
    }
    return col.Invoke(null,new object[]{row,384,528,token});
   }
   void Measure(string name,int count,Action action){
    action();action();
    var ms=new double[count];var bytes=new long[count];
    var sw=new Stopwatch();
    for(int i=0;i<count;i++){
     long before=GC.GetAllocatedBytesForCurrentThread();
     sw.Restart();action();sw.Stop();
     ms[i]=sw.Elapsed.TotalMilliseconds;bytes[i]=GC.GetAllocatedBytesForCurrentThread()-before;
    }
    Array.Sort(bytes);Array.Sort(ms);
    Console.WriteLine("{0} n={1} p50={2:F3}ms managed={3}B",name,count,ms[count/2],bytes[count/2]);
   }
   try{
    Directory.CreateDirectory(dir);
    const int w=3072,h=2048;
    byte[] pixels=new byte[w*h];
    for(int i=0;i<pixels.Length;i++)pixels[i]=(byte)((i%w)/22+((i/w)/20));
    var encoder=new JpegBitmapEncoder{QualityLevel=92};
    encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w,h,96,96,PixelFormats.Gray8,null,pixels,w)));
    using(var output=File.Create(photo))encoder.Save(output);
    File.WriteAllText(doc,sample,Encoding.Unicode);
    using(var output=File.Create(office))using(var zip=new ZipArchive(output,ZipArchiveMode.Create))
     using(var writer=new StreamWriter(zip.CreateEntry("word/document.xml").Open())){
      writer.Write("<doc><p><t>");writer.Write(new string('字',350000));writer.Write("</t></p></doc>");
     }
    var full=(BitmapSource)ReadPreview(image);
    if(full.PixelWidth!=1024||!full.IsFrozen)throw new Exception("unexpected quick look decode");
    var thumb=(BitmapSource)Read(image,default);
    Console.WriteLine("column="+thumb.PixelWidth+"x"+thumb.PixelHeight+" quick="+full.PixelWidth+"x"+full.PixelHeight);
    if(!thumb.IsFrozen||col!=null&&thumb.PixelWidth!=384)throw new Exception("unexpected column resolution");
    Measure("jpeg-column",9,()=>Read(image,default));
    Measure("text-column",21,()=>Read(text,default));
    Measure("text-quicklook",21,()=>ReadPreview(text));
    Measure("office-quicklook",7,()=>DocumentPreview.Contents(office,".docx"));
    string truncated=(string)Read(text,default),normal=(string)ReadPreview(text);
    if(truncated!=sample.Substring(0,1800)||!normal.StartsWith(sample.Substring(0,32768))||!normal.EndsWith("个字符"))throw new Exception("changed excerpt");
    if(DocumentPreview.Contents(office,".docx").Length>30003)throw new Exception("changed Office limit");
    if(col!=null){
     foreach(var row in new[]{text,image}){
      bool cancelled=false;
      try{Read(row,new CancellationToken(true));}
      catch(TargetInvocationException e)when(e.InnerException is OperationCanceledException){cancelled=true;}
      if(!cancelled)throw new Exception("preview ignored cancel");
     }
    }
    foreach(var path in new[]{photo,doc,office})using(var file=File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}
    Console.WriteLine("PASS text lengths, image bounds and immediate exclusive reopen");
   }finally{
    foreach(string path in new[]{photo,doc,office})File.Delete(path);
    if(Directory.Exists(dir))Directory.Delete(dir,false);
   }
  }
 }
 internal static class PreviewCostTest {
  [STAThread]public static int Main(){
   try{
    Browser.MeasurePreviewCost(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ReadTest-"+Guid.NewGuid().ToString("N")));
    return 0;
   }catch(Exception e){Console.WriteLine(e);return 1;}
  }
 }
}