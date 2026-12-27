using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Prism {
 internal static class PreviewTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  static string dir=AppDomain.CurrentDomain.BaseDirectory;
  static string log=Path.Combine(dir,"preview.log");
  const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
  static void Check(bool ok,string message){
   File.AppendAllText(log,(ok?"PASS ":"FAIL ")+message+Environment.NewLine);
   if(!ok)throw new Exception(message);
  }
  static IEnumerable<DependencyObject> All(DependencyObject root){
   yield return root;
   for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
     foreach(var child in All(VisualTreeHelper.GetChild(root,i)))yield return child;
  }
  static void Shot(Window w,string tag){
   w.UpdateLayout();var root=(FrameworkElement)w.Content;
   var bmp=new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth),(int)Math.Ceiling(root.ActualHeight),96,96,PixelFormats.Pbgra32);
   bmp.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
   using(var f=File.Create(Path.Combine(dir,"Preview-"+tag+".png")))png.Save(f);
  }
  static void MakePdf(string path){
   var raw=new StringBuilder("%PDF-1.4\n");
   var table=new List<int>();
   void Write(string text){table.Add(raw.Length);raw.Append(table.Count+" 0 obj\n"+text+"\nendobj\n");}
   Write("<< /Type /Catalog /Pages 2 0 R >>");
   Write("<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] >>");
   foreach(int index in new[]{5,6})
    Write("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 410 260] /Contents "+index+" 0 R /Resources << /Font << /F1 7 0 R >> >> >>");
   foreach(string title in new[]{"Quarterly review","Release schedule"}){
    string draw="0.08 0.26 0.32 rg 0 0 410 260 re f 0.6 0.9 0.9 rg 27 95 85 2 re f BT /F1 28 Tf 27 125 Td ("+title+") Tj ET\n";
    Write("<< /Length "+draw.Length+" >>\nstream\n"+draw+"endstream");
   }
   Write("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
   int offset=raw.Length;raw.Append("xref\n0 8\n0000000000 65535 f \n");
   foreach(int p in table)raw.Append(p.ToString("D10")+" 00000 n \n");
   raw.Append("trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n"+offset+"\n%%EOF\n");
   File.WriteAllText(path,raw.ToString(),Encoding.ASCII);
  }
  [STAThread]static int Main(){
   var n=new StringBuilder(320);
   if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,n,640,out _)||!n.ToString().StartsWith("PrismQA"))return 20;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   int result=0;
   app.Startup+=async(s,e)=>{
    string data=Path.Combine(dir,"PreviewCheck-"+Guid.NewGuid().ToString("N"));
    string paths(string name)=>Path.Combine(data,name);
    var generated=new List<string>();
    void Package(string name,params string[] files){
     generated.Add(paths(name));
     using(var stream=File.Create(paths(name)))using(var zip=new ZipArchive(stream,ZipArchiveMode.Create)){
      for(int i=0;i<files.Length;i+=2)using(var writer=new StreamWriter(zip.CreateEntry(files[i]).Open()))writer.Write(files[i+1]);
     }
    }
    Host host=null;Browser b=null;
    File.WriteAllText(log,"Read-only preview in private desktop\r\n");
    try{
     Theme.CanSave=false;Theme.Use(3);Theme.Radius=7;
     host=new Host(true);host.Start();
     Directory.CreateDirectory(paths("收件"));
     generated.Add(paths("办公简报.pdf"));MakePdf(generated[0]);
     generated.Add(paths(@"收件\会议记录.txt"));File.WriteAllText(generated[1],"会议记录");
     Package("策划.docx","word/document.xml","<doc><p><t>策划正文</t></p></doc>");
     Package("预算.xlsx","xl/worksheets/sheet1.xml","<worksheet><row><c t='s'><v>0</v></c><c><v>123.00</v></c></row></worksheet>",
       "xl/sharedStrings.xml","<sst><si><t>预算</t></si></sst>");
     Package("分享.pptx","ppt/slides/slide1.xml","<doc><p><t>产品分享</t></p></doc>");
     Package("交付.zip","方案/总结.txt","example");
     Check(DocumentPreview.Contents(paths("策划.docx"),".docx")=="策划正文","Word text");
     Check(DocumentPreview.Contents(paths("预算.xlsx"),".xlsx")=="预算    123.00","Excel text");
     Check(DocumentPreview.Contents(paths("分享.pptx"),".pptx").Contains("产品分享"),"PowerPoint text");
     Check(DocumentPreview.Contents(paths("交付.zip"),".zip").Contains("总结.txt")&&!Directory.Exists(paths("方案")),"zip names only");
     Check(Browser.LocalPreview(data)&&!Browser.LocalPreview(@"\\server\not-contacted\file")&&!Browser.LocalPreview("relative"),"no automatic network preview");
     var page=await DocumentPreview.Pdf(generated[0],0,CancellationToken.None);
     Check(page.Count==2&&page.Image.IsFrozen&&page.Image.PixelWidth>500,"two-page PDF");
     b=new Browser(data,FileArt.SampleComputer,()=>new[]{@"C:\",@"D:\"});b.Show();
     await Task.Delay(420);
     object Call(string method,params object[] args)=>typeof(Browser).GetMethod(method,flags).Invoke(b,args);
     object Field(string key)=>typeof(Browser).GetField(key,flags).GetValue(b);
     int Index(string target)=>((IList)Field("visible")).Cast<object>().ToList().FindIndex(o=>(string)o.GetType().GetField("Name").GetValue(o)==target);
     async Task Preview(string file){
       Call("Choose",Index(file),ModifierKeys.None);Call("QuickLook");await Task.Delay(280);b.UpdateLayout();
     }
     await Preview("办公简报.pdf");
     var panel=(Grid)Field("preview");
     var next=All(panel).OfType<Button>().Single(t=>AutomationProperties.GetName(t)=="下一页");
     next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(350);b.UpdateLayout();
     Check(All(panel).OfType<TextBlock>().Any(t=>t.Text=="2 / 2 页"),"next PDF page");
     Shot(b,"Pdf");
     var zoom=All(panel).OfType<Button>().Single(t=>AutomationProperties.GetName(t)=="放大或适应窗口");
     zoom.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(110);b.UpdateLayout();
     var sc=All(panel).OfType<ScrollViewer>().Single(x=>x.Content is Image);
     Check(sc.ScrollableWidth>0&&sc.ScrollableHeight>0,"PDF zoom scroll range");
     var bar=All(sc).OfType<System.Windows.Controls.Primitives.ScrollBar>().Single(x=>x.Orientation==Orientation.Horizontal);
     Check(bar.ActualWidth>140&&All(bar).OfType<System.Windows.Controls.Primitives.Track>().Any(x=>x.Orientation==Orientation.Horizontal),"horizontal thumb");
     sc.ScrollToHorizontalOffset(90);b.UpdateLayout();Check(sc.HorizontalOffset>4,"pan with zoom");
     zoom.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));b.UpdateLayout();
     Check(!All(panel).OfType<ScrollViewer>().Any(x=>x.Content is Image),"fit restored");
     ((Action<int>)Field("previewPage"))(-1);await Task.Delay(350);b.UpdateLayout();
     Check(All(panel).OfType<TextBlock>().Any(t=>t.Text=="1 / 2 页"),"PDF PageUp handler");
     Call("DismissPreview");await Preview("收件");Shot(b,"Folder");
     Check(All((Grid)Field("preview")).OfType<TextBlock>().Any(t=>t.Text=="会议记录.txt"),"folder contents");
     Call("DismissPreview");Call("SetColumns");Call("Choose",Index("收件"),ModifierKeys.None);
     async Task CheckChild(string reason){
      var timer=System.Diagnostics.Stopwatch.StartNew();
      bool Ready()=>All((Border)Field("inspector")).OfType<Button>().Any(t=>AutomationProperties.GetName(t)=="会议记录.txt");
      while(!Ready()&&timer.ElapsedMilliseconds<1800){await Task.Delay(30);b.UpdateLayout();}
      var detail=(Border)Field("inspector");
      File.AppendAllText(log,reason+" ready after "+timer.ElapsedMilliseconds+"ms, width="+detail.ActualWidth+
        " active="+(Field("detailRead")!=null)+" content="+detail.Child?.GetType().Name+" cursor="+Field("cursor")+Environment.NewLine);
      if(!Ready())Shot(b,"ChildFailure");
      Check(Ready(),reason);
     }
     await CheckChild("child column");
     Shot(b,"Columns");
     b.WindowState=WindowState.Minimized;await Task.Delay(65);
     Check(Field("detailRead")==null&&((Border)Field("inspector")).Child==null,"minimize releases automatic side preview");
     b.WindowState=WindowState.Normal;await CheckChild("side preview restored once");
     for(int k=0;k<10;k++){
      Call("Choose",Index(k%2==0?"预算.xlsx":"策划.docx"),ModifierKeys.None);
      Call("QuickLook");Call("DismissPreview");
     }
     await Preview("分享.pptx");
     Check(All((Grid)Field("preview")).OfType<TextBox>().Any(t=>t.Text.Contains("产品分享")),"quick switch applies final preview");
     Check(Field("detailRead")==null,"no duplicate automatic preview behind quick look");
     Call("DismissPreview");await Task.Delay(230);
     Check(Field("previewRead")==null&&Field("preview")==null,"preview state released");
     var prompt=FilePrompt.Create(b,"还原所选项目","将“会议记录.txt”还原到原位置？\n\nD:\\工作空间\\收件","还原");
     prompt.ContentRendered+=(sender,args)=>{
       try{
        var cancel=All(prompt).OfType<Button>().Single(t=>AutomationProperties.GetName(t)=="取消");
        Check(cancel.IsDefault&&cancel.IsCancel,"safe keyboard default");Shot(prompt,"Confirm");
       }finally{prompt.DialogResult=false;}
     };
     Check(prompt.ShowDialog()==false,"cancelled without file action");
     var active=typeof(FileActions).GetField("busy",BindingFlags.Static|BindingFlags.NonPublic);active.SetValue(null,1);
     try{b.Close();Check(b.IsVisible&&b.Working,"defer window close during file transfer");}
     finally{active.SetValue(null,0);}
     await Task.Delay(1100);
    }catch(Exception ex){result=1;File.AppendAllText(log,ex.ToString());}
    finally{
     b?.Close();
     try{
      foreach(string file in generated)if(File.Exists(file))File.Delete(file);
      if(Directory.Exists(paths("收件")))Directory.Delete(paths("收件"),false);
      Directory.Delete(data,false);
     }catch(Exception ex){result=1;File.AppendAllText(log,ex.ToString());}
     if(host!=null)host.Quit();else app.Shutdown();
    }
   };
   app.Run();return result;
  }
 }
}
