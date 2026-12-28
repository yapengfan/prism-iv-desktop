// Run only inside LiveSmoke's private desktop. All footage and images are
// synthetic. Capture just the file cells, never real paths, drives or users.
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Prism {
 internal sealed partial class Browser {
  internal async Task CheckMediaCells(Action<bool,string> check){
   foreach(bool grid in new[]{true,false}){
    string mode=grid?"tiles":"details";
    if(!grid){
     Width=620;Theme.Dark=false;RefreshTheme();SetFileSize(125);
    }
    SetView(grid);
    for(int i=0;i<160;i++){
     await Task.Delay(35);UpdateLayout();
     if(!loading&&items.Count==5&&fileIcons.Pending==0)break;
    }
    check(!loading&&items.Count==5&&fileIcons.Pending==0,mode+" five cells settled");
    foreach(var row in items.Cast<FileCell>()){
     var entry=(Entry)row.DataContext;
     var icon=row.Symbol;
     string name=entry.Name;
     if(Resolve(row)!=entry||icon.Tag!=null)throw new Exception("Stale media binding "+name);
     if(name=="Notes.pdf"){
      check(icon.Source==FileArt.Symbol(entry.Location,false,icon.Width),mode+" document artwork unchanged");
      continue;
     }
     var bitmap=icon.Source as BitmapSource;
     check(bitmap!=null&&bitmap.IsFrozen&&icon.Stretch==Stretch.Uniform&&icon.Clip==null&&
       icon.OpacityMask==null&&icon.Effect==null&&icon.Opacity==1,mode+" unstyled native bitmap "+name);
     if(name=="Broken.png")continue;
     bool tall=name=="Portrait.png",movie=name=="Motion.avi";
     check(MediaThumbnailTest.HasBands(bitmap,tall),mode+" original content of "+name+" "+bitmap.PixelWidth+"x"+bitmap.PixelHeight);
     if(!movie){
      double ratio=(double)bitmap.PixelWidth/bitmap.PixelHeight;
      check(Math.Abs(ratio-(tall ? .5 : 2))<.06,mode+" uncropped aspect of "+name);
     }
    }
    MediaThumbnailTest.Capture(canvas,mode);
   }
  }
 }
 internal static class MediaThumbnailTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder text,uint len,out uint needed);
  static readonly string root=AppDomain.CurrentDomain.BaseDirectory;
  static readonly string log=Path.Combine(root,"media-thumbnail.log");
  static void Check(bool ok,string label){
   File.AppendAllText(log,(ok?"PASS ":"FAIL ")+label+Environment.NewLine);
   if(!ok)throw new Exception(label);
  }
  static byte[] Bands(int w,int h,bool tall){
   var bytes=new byte[w*h*3];
   for(int y=0;y<h;y++)for(int x=0;x<w;x++){
    int band=tall?y*3/h:x*3/w;
    int i=(y*w+x)*3;
    bytes[i]=bytes[i+1]=bytes[i+2]=44;bytes[i+2-band]=222;
   }
   return bytes;
  }
  static void Photo(string path,bool tall){
   int w=tall?120:240,h=tall?240:120;
   var bitmap=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr24,null,Bands(w,h,tall),w*3);
   var encoder=new PngBitmapEncoder();
   encoder.Frames.Add(BitmapFrame.Create(bitmap));
   using(var stream=File.Create(path))encoder.Save(stream);
  }
  // Small indexed, uncompressed 24-bit DIB AVI. No network, external
  // encoder, third-party codecs, application installation or playback.
  static void Movie(string path){
   const int w=160,h=88,frames=24,fps=10;
   var pixels=Bands(w,h,false);
   using(var f=File.Create(path))
   using(var b=new BinaryWriter(f)){
    void Tag(string tag)=>b.Write(Encoding.ASCII.GetBytes(tag));
    void Values(params int[] numbers){foreach(int n in numbers)b.Write(n);}
    void Block(string tag,Action content){
     Tag(tag);b.Write(0);
     long start=f.Position;
     content();
     long end=f.Position;
     f.Position=start-4;b.Write((int)(end-start));f.Position=end;
    }
    Block("RIFF",()=>{
     Tag("AVI ");
     Block("LIST",()=>{
      Tag("hdrl");
      Block("avih",()=>Values(1000000/fps,pixels.Length*fps,0,16,frames,0,1,pixels.Length,w,h,0,0,0,0));
      Block("LIST",()=>{
       Tag("strl");
       Block("strh",()=>{
        Tag("vids");Tag("DIB ");
        Values(0,0,0,1,fps,0,frames,pixels.Length,-1,0,0,w|(h<<16));
       });
       Block("strf",()=>Values(40,w,h,1|(24<<16),0,pixels.Length,0,0,0,0));
      });
     });
     Block("LIST",()=>{
      Tag("movi");
      for(int i=0;i<frames;i++)Block("00db",()=>b.Write(pixels));
     });
     Block("idx1",()=>{
      for(int i=0;i<frames;i++){Tag("00db");Values(16,4+i*(8+pixels.Length),pixels.Length);}
     });
    });
   }
  }
  internal static bool HasBands(BitmapSource image,bool tall){
   var pixels=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
   var color=new byte[4];
   for(int band=0;band<3;band++){
    int x=pixels.PixelWidth*(tall?2:band+1)/4,y=pixels.PixelHeight*(tall?band+1:2)/4;
    pixels.CopyPixels(new Int32Rect(x,y,1,1),color,4,0);
    if(color[3]<200||color[2-band]<156||color[(3-band)%3]>120||color[(4-band)%3]>120)return false;
   }
   return true;
  }
  internal static void Capture(FrameworkElement area,string mode){
   var target=new RenderTargetBitmap((int)Math.Ceiling(area.ActualWidth*1.5),(int)Math.Ceiling(area.ActualHeight*1.5),144,144,PixelFormats.Pbgra32);
   var background=new DrawingVisual();
   using(var dc=background.RenderOpen())
    dc.DrawRectangle(Theme.B(Theme.Base),null,new Rect(0,0,area.ActualWidth,area.ActualHeight));
   target.Render(background);target.Render(area);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(target));
   using(var stream=File.Create(Path.Combine(root,"Media-"+mode+".png")))png.Save(stream);
  }
  static readonly string[] names={"Landscape.PNG","Portrait.png","Motion.avi","Broken.png","Notes.pdf"};
  static async Task Exercise(string dir){
   string P(string name)=>Path.Combine(dir,name);
   string wide=P(names[0]),tall=P(names[1]);
   Photo(wide,false);Photo(tall,true);Movie(P(names[2]));
   File.WriteAllBytes(P(names[3]),new byte[]{1,2,3});File.WriteAllText(P(names[4]),"");
   Check(new[]{"photo.PNG","clip.Mp4","file.jpg","movie.avi","clip.mov"}.All(n=>NativeMedia.IsMedia(P(n))&&FileIcons.Key(P(n))==P(n))
    &&!NativeMedia.IsMedia(P("clip.avi.pdf")),"case-insensitive media keys use file identity");
   Check(FileIcons.Key(@"\\server\share\clip.avi")==null&&FileIcons.Key("https://example.invalid/photo.png")==null,
    "remote media and URLs rejected");
   using(var icons=new FileIcons()){
    var a=new Image();var b=new Image();var reused=new Image();
    icons.Bind(a,wide,1,42);icons.Bind(b,wide,1,42);icons.Bind(reused,wide,1,42);
    Check(icons.Pending==1,"duplicate requests coalesce");
    icons.Bind(reused,tall,1,42);
    for(int i=0;i<120&&icons.Pending>0;i++)await Task.Delay(20);
    Check(icons.Pending==0&&a.Source==b.Source&&a.Source is BitmapSource first&&HasBands(first,false)&&
      reused.Source is BitmapSource last&&HasBands(last,true),"stale frame ignored when the same cell displays another file");
    var hit=new Image();icons.Bind(hit,tall,1,42);
    Check(hit.Source==reused.Source&&icons.Pending==0,"frozen thumbnail reused without another decode");
   }
   using(var icons=new FileIcons()){
    // Neither a large display nor a slow provider should leave empty cells.
    // This dispatcher hasn't yielded: at most 8 completions can be posted.
    var busy=Enumerable.Range(0,525).Select(_=>new Image()).ToArray();
    for(int i=0;i<busy.Length;i++)icons.Bind(busy[i],P("missing-"+i+".lnk"),1,1);
    var remaining=new Image();var reused=new Image();
    icons.Bind(remaining,wide,3,42);icons.Bind(reused,wide,3,42);
    Check(FileIcons.Delayed(remaining)&&icons.Pending<=520,"saturation retains no additional requests");
    icons.Refill=()=>{
     if(FileIcons.Delayed(remaining))icons.Bind(remaining,wide,3,42);
     if(FileIcons.Delayed(reused))throw new Exception("obsolete retry");
    };
    icons.Bind(reused,null,0,0);
    foreach(var image in busy)icons.Bind(image,null,0,0);
    for(int i=0;i<160&&remaining.Source==null;i++)await Task.Delay(20);
    Check(remaining.Source is BitmapSource picture&&HasBands(picture,false)&&reused.Source==null,"retry only current cells when queue drains");
   }
   var window=new Browser(dir,FileArt.SampleComputer,()=>new[]{@"C:\"}){Width=940,Height=580};
   try{window.Show();await window.CheckMediaCells(Check);}
   finally{window.Close();}
  }
  [STAThread]public static int Main(string[] args){
   var desk=new StringBuilder(320);
   if(!args.SequenceEqual(new[]{"--smoke"})||!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,desk,640,out _)||
     !desk.ToString().StartsWith("PrismQA",StringComparison.Ordinal)||!Guid.TryParseExact(desk.ToString().Substring(7),"N",out _)||
     !String.Equals(new DirectoryInfo(root).Name,"qa",StringComparison.OrdinalIgnoreCase))return 20;
   string dir=Path.Combine(root,"media-test-"+Guid.NewGuid().ToString("N"));
   File.WriteAllText(log,"Private desktop, synthetic fixtures.\r\n");
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};int code=1;
   app.Startup+=async(s,e)=>{
    Theme.CanSave=false;Theme.Use(2);Theme.FileSize=100;
    var host=new Host(true);
    try{
     host.Start();Directory.CreateDirectory(dir);
     await Exercise(dir);await Task.Delay(2600);code=0;
    }catch(Exception ex){File.AppendAllText(log,ex.ToString());}
    finally{host.Quit();}
   };
   try{app.Run();return code;}
   finally{
    foreach(string name in names)File.Delete(Path.Combine(dir,name));
    if(Directory.Exists(dir))Directory.Delete(dir);
   }
  }
 }
}
