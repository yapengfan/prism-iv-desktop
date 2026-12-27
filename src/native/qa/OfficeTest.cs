// Run only through LiveSmoke on a fresh, non-interactive test desktop.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Prism {
 internal static class OfficeTest {
  [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder n,uint len,out uint count);
  static readonly string qa=AppDomain.CurrentDomain.BaseDirectory;
  static readonly string log=Path.Combine(qa,"office.log");
  const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
  static T Field<T>(object o,string name)=>(T)o.GetType().GetField(name,flags).GetValue(o);
  static void Log(string text)=>File.AppendAllText(log,text+Environment.NewLine);
  static void Require(bool ok,string name){Log((ok?"PASS ":"FAIL ")+name);if(!ok)throw new Exception(name);}
  static void Render(Browser b,string tag){
   var grid=(Grid)b.Content;
   grid.UpdateLayout();
   var bitmap=new RenderTargetBitmap((int)grid.ActualWidth,(int)grid.ActualHeight,96,96,PixelFormats.Pbgra32);
   bitmap.Render(grid);
   var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bitmap));
   using(var s=File.Create(Path.Combine(qa,"Office-"+tag+".png")))enc.Save(s);
  }
  [STAThread]public static int Main(string[] args){
   var n=new StringBuilder(100);
   if(!args.SequenceEqual(new[]{"--smoke"})||!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,n,200,out _)||
      !n.ToString().StartsWith("PrismQA",StringComparison.Ordinal)||!Guid.TryParseExact(n.ToString().Substring(7),"N",out _))return 2;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   int result=0;
   app.Startup+=async(s,e)=>{
    string token=Guid.NewGuid().ToString("N"),temp=Path.Combine(qa,"OfficeCheck-"+token);
    var dir=Path.Combine(temp,"工作空间");var dest=Path.Combine(dir,"收件");
    string[] documents=Enumerable.Range(1,104).Select(i=>Path.Combine(dir,"项目记录"+i.ToString("D3")+".txt")).ToArray();
    Host host=null;Browser b=null;
    File.WriteAllText(log,"Private desktop, viewport handler and WPF Drop tests.\r\n");
    try{
     Theme.CanSave=false;Theme.Use(3);
     Directory.CreateDirectory(dest);
     foreach(string file in documents)File.WriteAllText(file,token);
     host=new Host(true);host.Start();
     b=new Browser(dir,FileArt.SampleComputer,()=>new[]{@"C:\",@"D:\"});b.Show();
     await Task.Delay(560);
     Require(!Field<bool>(b,"loading")&&Field<System.Collections.IList>(b,"visible").Count==105,"loaded 105 sample items");
     void Call(string name,params object[] a)=>typeof(Browser).GetMethod(name,flags).Invoke(b,a);
     object tab=Field<object>(b,"tab");
     HashSet<string> Selected()=>Field<HashSet<string>>(tab,"Chosen");
     System.Collections.IList Rows()=>Field<System.Collections.IList>(b,"visible");
     async Task Until(Func<bool> condition,string text){
      for(int i=0;i<50&&!condition();i++)await Task.Delay(40);
      Require(condition(),text);
     }
     Call("SetView",false);
     await Task.Delay(60);
     Call("Choose",54,ModifierKeys.None);
     Call("Reveal");await Task.Delay(110);
     var chosen=Selected().Single();
     var scroll=Field<ScrollViewer>(b,"scroller");
     double offset=scroll.VerticalOffset;
     string incoming=Path.Combine(dir,"000新增.txt");
     File.WriteAllText(incoming,token);
     await Until(()=>Rows().Count==106,"external file automatically appears");
     await Task.Delay(95);
     Require(offset>0&&scroll.VerticalOffset>=offset&&Selected().Contains(chosen),"scroll anchor and selection survive external file");
     string renamed=Path.Combine(dir,"已重命名.txt");
     File.Move(chosen,renamed);
     await Until(()=>Selected().Contains(renamed),"selected item follows rename");
     b.WindowState=WindowState.Minimized;await Task.Delay(100);
     File.Move(renamed,chosen);
     await Task.Delay(520);
     Require(Selected().Contains(renamed)&&!Field<System.Windows.Threading.DispatcherTimer>(b,"refreshDelay").IsEnabled,"minimized view did not poll or repaint");
     b.WindowState=WindowState.Normal;await Task.Delay(80);
     File.Delete(incoming);
     File.Copy(documents[0],Path.Combine(dest,Path.GetFileName(documents[0])));
     await Until(()=>Rows().Count==105&&Selected().Contains(chosen),"merged watcher notifications");
     var mode=typeof(Browser).GetNestedType("InputMode",BindingFlags.NonPublic);
     Call("Edit",Enum.Parse(mode,"Filter"));
     var input=Field<TextBox>(b,"input");
     input.Text="001";await Task.Delay(220);
     Require(Rows().Count==1,"default search stays local");
     Call("ToggleScope");
     await Until(()=>Rows().Count==2,"nested search includes both names");
     Render(b,"Search");
     b.Width=496;b.Height=450;await Task.Delay(200);
     Render(b,"SearchNarrow");
     input=Field<TextBox>(b,"input");
     input.Text="记录";input.Text="099";await Task.Delay(415);
     Require(Rows().Count==1&&Field<string>(Rows()[0],"Location")==documents[98],"last query wins");
     Call("Edit",Enum.Parse(mode,"None"));await Task.Delay(70);
     Require(Rows().Count==105,"escape restores directory");
     Call("OpenAddress",documents[92]);
     await Until(()=>Selected().Contains(documents[92])&&!Field<bool>(b,"loading"),"file path reveals without executing");
     string copy=Path.Combine(dest,Path.GetFileName(documents[0]));
     Require(File.ReadAllText(copy)==token,"fixture untouched");File.Delete(copy);
     // Exercise a recently vacated destination name too.
     Require(FileUndo.Plan("rename",new[]{documents[0]},dir,"独立名称.txt")!=null,"unique undo plan");
     var job=new FileProgress("重命名");
     FileActions.Operate(IntPtr.Zero,"rename",dir,new[]{documents[0]},"已重命名.txt",job);
     Require(job.Reversal?.Ready()==true&&File.ReadAllText(renamed)==token,"identity checked after rename");
     Log("Shell progress="+job.Percent);
     File.WriteAllText(documents[0],token);
     bool stopped=false;try{job.Reversal.Revert();}catch(IOException){stopped=true;}
     Require(stopped&&File.ReadAllText(documents[0])==token&&File.ReadAllText(renamed)==token,"undo refuses occupied destination");
     File.Delete(documents[0]);job.Reversal.Revert();
     Require(File.ReadAllText(documents[0])==token&&!File.Exists(renamed),"undo restores original name");
     job=new FileProgress("移动");
     FileActions.Operate(IntPtr.Zero,"move",dest,new[]{documents[0]},null,job);
     Require(job.Reversal?.Ready()==true,"move provides verified reversal");
     job.Reversal.Revert();
     Require(File.ReadAllText(documents[0])==token&&!File.Exists(copy),"undo restores original location");
     job=new FileProgress("重命名");
     FileActions.Operate(IntPtr.Zero,"rename",dir,new[]{documents[0]},"已重命名.txt",job);
     File.WriteAllText(renamed,token+token);
     Require(!job.Reversal.Ready(),"changed item invalidates undo");
     File.WriteAllText(renamed,token);File.Move(renamed,documents[0]);
     string zip=Path.Combine(dir,"项目资料.zip");
     try{
      using(var stream=File.Create(zip))
      using(var archive=new System.IO.Compression.ZipArchive(stream,System.IO.Compression.ZipArchiveMode.Create)){
        archive.CreateEntry("资料/草稿.txt");archive.CreateEntry("说明.txt");archive.CreateEntry("../不可提取.txt");
      }
      var tree=Catalog.Archive(zip,default);
      Require(tree.Children.Count==2&&tree.Children["资料"].Children.ContainsKey("草稿.txt")&&
        !File.Exists(Path.Combine(temp,"不可提取.txt")),"read-only ZIP folders, invalid path rejected");
      await Until(()=>Rows().Count==106,"live ZIP visible");
      var item=Rows().Cast<object>().First(i=>Field<string>(i,"Name")=="项目资料.zip");
      Call("ActivateEntry",item);await Task.Delay(280);Render(b,"Zip");
      Require(Field<Grid>(b,"preview")!=null&&Field<Action>(b,"catalogBack")!=null,"ZIP viewer displayed in file window");
      Call("DismissPreview");
     }finally{if(File.Exists(zip))File.Delete(zip);}
     Require(Catalog.DeviceId(@"::{20D04FE0-3AEA-1069-A2D8-08002B30309D}\USB#sample")&&!Catalog.DeviceId(@"C:\Windows"),"portable device namespace only");
     await Task.Delay(380);
    }catch(Exception ex){Log(ex.ToString());result=1;}
    finally{
     b?.Close();
     try{
      foreach(var f in documents.Concat(new[]{Path.Combine(dir,"000新增.txt"),Path.Combine(dir,"独立名称.txt"),Path.Combine(dir,"已重命名.txt")}).Concat(documents.Take(2).Select(d=>Path.Combine(dest,Path.GetFileName(d)))))
       if(File.Exists(f)&&File.ReadAllText(f)==token)File.Delete(f);
      foreach(var path in new[]{dest,dir,temp})if(Directory.Exists(path))Directory.Delete(path,false);
     }catch(Exception ex){Log(ex.Message);result=1;}
     if(host!=null)host.Quit();else app.Shutdown();
    }
   };
   app.Run();return result;
  }
 }
}
