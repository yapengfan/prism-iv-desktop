// Private desktop only. Read and write disposable fixtures in qa, never open a link.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Prism {
 internal sealed partial class Browser {
  internal async Task CheckFileCells(Action<bool,string> check){
   async Task Ready(){
    for(int i=0;i<100;i++){
     await Task.Delay(35);
     UpdateLayout();
     if(!loading&&items.Count==5&&fileIcons.Pending==0)return;
    }
    throw new Exception("five fixture cells did not settle");
   }
   foreach(bool tiles in new[]{true,false}){
    SetView(tiles);await Ready();
    foreach(var row in items.Cast<FileCell>()){
     var entry=(Entry)row.DataContext;
     bool loaded=entry.Name=="one.url"||entry.Name=="two.url";
     bool correct=loaded?row.Symbol.Source is BitmapSource b&&b.IsFrozen:
       row.Symbol.Source==FileArt.Symbol(entry.Location,entry.Folder,row.Symbol.Width);
     if(!correct||Resolve(row)!=entry||row.Symbol.Tag!=null)throw new Exception("incorrect binding "+entry.Name);
    }
    check(true,(tiles?"tiles":"details")+" local resources, fallback, real folder, category artwork");
   }
   tab.Query="one.url";Populate();UpdateLayout();
   tab.Query=".pdf";Populate();UpdateLayout();
   await Task.Delay(130);
   check(items.Count==1&&((FileCell)items[0]).Symbol.Source is DrawingImage,"recycled image respects filter");
  }
 }
 internal static class FileIconsTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder text,uint len,out uint needed);
  static readonly string root=AppDomain.CurrentDomain.BaseDirectory;
  static readonly string file=Path.Combine(root,"file-icons.log");
  static void Check(bool ok,string label){
   File.AppendAllText(file,(ok?"PASS ":"FAIL ")+label+Environment.NewLine);
   if(!ok)throw new Exception(label);
  }
  static async Task Exercise(string dir){
   string P(string name)=>Path.Combine(dir,name);
   string ico=Path.GetFullPath(Path.Combine(root,"..","prism.ico"));
   string ini="[InternetShortcut]\r\nURL=about:blank\r\nIconIndex=0\r\nIconFile=\""+ico+"\"\r\n";
   string a=P("one.url"),b=P("two.url"),invalid=P("broken.url");
   File.WriteAllText(a,ini,Encoding.UTF8);
   File.WriteAllText(b,ini,Encoding.Unicode);
   File.WriteAllText(invalid,"[Other]\r\nIconFile="+ico+"\r\n[InternetShortcut]\r\nIconFile=relative.ico");
   File.WriteAllText(P("demo.pdf"),"");
   Directory.CreateDirectory(P("folder.exe"));
   Check(new[]{"txt","zip","rar","docx","xlsx","pdf","cs"}.All(ext=>FileIcons.Key(P("old."+ext))==null)
     &&FileIcons.Key(P("old.jpg"))==P("old.jpg")&&FileIcons.Key(P("old.mov"))==P("old.mov")
     &&FileIcons.Key(a)==a&&FileIcons.Key(P("demo.lnk"))==P("demo.lnk")&&FileIcons.Key(P("x.OTHER"))==".other",
     "preserve category artwork and separate shortcuts from type associations");
   Check(FileIcons.Key(@"\\server\folder\sample.url")==null&&!DockArt.Local(@"\\server\bad.ico")&&
     !DockArt.Local("https://example.invalid/x.ico")&&!DockArt.Local("relative.ico"),
     "remote, URI and relative paths rejected before extraction");
   var window=new Browser(dir,FileArt.SampleComputer,()=>new[]{@"C:\"}){Width=880,Height=574};
   try{window.Show();await window.CheckFileCells(Check);}
   finally{window.Close();}
   using(var icons=new FileIcons()){
    async Task Ready(){
     for(int n=0;n<140&&icons.Pending>0;n++)await Task.Delay(20);
     Check(icons.Pending==0,"all visible requests drained");
    }
    var original=FileArt.Symbol(a,false,32);
    Image Slot()=>new Image{Width=32,Height=32,Source=original};
    var first=Slot();var second=Slot();var abandoned=Slot();
    icons.Bind(first,a,1,1);icons.Bind(second,a,1,1);icons.Bind(abandoned,a,1,1);
    Check(icons.Pending==1,"same file coalesces into one request");
    icons.Bind(abandoned,P("demo.pdf"),0,0);
    await Ready();
    Check(first.Source is BitmapSource img&&img.IsFrozen&&first.Source==second.Source&&
      abandoned.Source==original&&abandoned.Tag==null,"late results cannot overwrite a reused cell");
    var hit=Slot();icons.Bind(hit,a,1,1);
    Check(hit.Source==first.Source&&icons.Pending==0,"same identity reuses the frozen bitmap");
    File.WriteAllText(a,"[InternetShortcut]\r\nIconFile=missing.ico");
    var changed=Slot();icons.Bind(changed,a,2,3);await Ready();
    Check(changed.Source==original,"edited shortcut invalidates its cached image");
    for(int k=0;k<175;k++)icons.Bind(Slot(),P(k+".lnk"),3,1);
    await Ready();
    Check(icons.Cached==160,"negative entries stay bounded");
    for(int k=0;k<100;k++)icons.Bind(Slot(),P("x"+k+".lnk"),4,1);
   }
   await Task.Delay(180);
   Check(true,"disposing a busy reader allows pending callbacks to retire");
  }
  [STAThread]public static int Main(string[] args){
   var desk=new StringBuilder(320);
   if(!args.SequenceEqual(new[]{"--smoke"})||!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,desk,640,out _)||
    !desk.ToString().StartsWith("PrismQA")||!Guid.TryParseExact(desk.ToString().Substring(7),"N",out _)||
    !String.Equals(new DirectoryInfo(root).Name,"qa",StringComparison.OrdinalIgnoreCase))return 20;
   var dir=Path.Combine(root,"icon-test-"+Guid.NewGuid().ToString("N"));
   File.WriteAllText(file,"Disposable fixtures in the test workspace.\r\n");
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};int code=1;
   app.Startup+=async(s,e)=>{
    Theme.CanSave=false;Theme.Use(2);Theme.FileSize=100;
    var host=new Host(true);
    try{
     host.Start();Directory.CreateDirectory(dir);
     await Exercise(dir);await Task.Delay(2600);code=0;
    }catch(Exception ex){File.AppendAllText(file,ex.ToString());}
    finally{host.Quit();}
   };
   try{app.Run();return code;}
   finally{
    foreach(string name in new[]{"one.url","two.url","broken.url","demo.pdf"})File.Delete(Path.Combine(dir,name));
    var sub=Path.Combine(dir,"folder.exe");
    if(Directory.Exists(sub))Directory.Delete(sub);
    if(Directory.Exists(dir))Directory.Delete(dir);
   }
  }
 }
}
