using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Prism {
 internal static class OrderTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
  static readonly string dir=AppDomain.CurrentDomain.BaseDirectory;
  static readonly string log=Path.Combine(dir,"order.log");
  static void Check(bool ok,string name){
   File.AppendAllText(log,(ok?"PASS ":"FAIL ")+name+Environment.NewLine);
   if(!ok)throw new Exception(name);
  }
  static T Field<T>(object obj,string name)=>(T)obj.GetType().GetField(name,flags).GetValue(obj);
  static object Call(Shelf dock,string name,params object[] args)=>typeof(Shelf).GetMethod(name,flags).Invoke(dock,args);
  static void Render(Window w,string name){
   w.UpdateLayout();
   var grid=(FrameworkElement)w.Content;
   var image=new RenderTargetBitmap((int)Math.Ceiling(grid.ActualWidth*1.5),(int)Math.Ceiling(grid.ActualHeight*1.5),144,144,PixelFormats.Pbgra32);
   image.Render(grid);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(image));
   using(var s=File.Create(Path.Combine(dir,"Order-"+name+".png")))enc.Save(s);
  }
  [STAThread]static int Main(){
   var name=new StringBuilder(320);
   if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,640,out _)||!name.ToString().StartsWith("PrismQA"))return 20;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   int result=0;
   app.Startup+=async(s,e)=>{
    string folder=Path.Combine(dir,"DockOrder-"+Guid.NewGuid().ToString("N"));
    File.WriteAllText(log,"Isolated layout, no input or shell writes\r\n");
    Host host=null;
    try{
     Theme.CanSave=false;Theme.Use(3);Theme.Radius=7;
     var native=new[]{"notes","palette","globe","chat"}.Select(key=>new TaskPin{
      Title=key=="palette"?"设计工作室":key,Key=key,Glyph=key,ProcessKey=key}).ToList();
     var order=new DockOrder(folder);order.ReadPins(native);
     Check(order.Arrange("palette",3)&&order.Pins().Last().Key=="palette","drag to end");
     Check(order.Change(native[2],false)&&native.Count==4,"hide only in Prism");
     var valid=new DockOrder.App{Title="Sample",Target="SampleApp_000!App",ProcessKey="qa"}.Resolve();
     Check(valid!=null&&order.Change(valid,true),"keep application");
     var loaded=new DockOrder(folder);loaded.ReadPins(native);
     Check(loaded.Pins().Select(p=>p.Key).SequenceEqual(new[]{"notes","chat","palette",valid.Key}),"persisted order");
     Check(loaded.FollowWindows(true)&&loaded.Pins().SequenceEqual(native),"return to Windows");
     Check(loaded.FollowWindows(false)&&loaded.Pins().Last().Local,"custom layout retained");
     foreach(var target in new[]{@"\\server\test\qa.exe","qa.exe","https://example.org",@"C:\qa.exe /arg",@"C:\abc\..\qa.exe","qa!app -x"})
      Check(new DockOrder.App{Target=target,ProcessKey="qa"}.Resolve()==null,"invalid target "+target);
     Check(order.ToggleRecent(),"enable recent");
     order.Remember(valid);
     Check(!order.Recent(order.Pins(),new List<TaskItem>(),3).Any()&&order.Recent(native,new List<TaskItem>(),3).Count()==1,"deduplicated history");
     Check(!new DockOrder(folder).Recent(native,new List<TaskItem>(),3).Any(),"no history persisted");
     var variants=new DockOrder(null);
     var pair=new[]{new TaskPin{Key="personal",ProcessKey="browser"},new TaskPin{Key="office",ProcessKey="browser"}};
     variants.ReadPins(pair.ToList());
     Check(variants.Change(pair[1],false)&&variants.Pins().Single()==pair[0],"remove exact shortcut with shared executable");
     Check(variants.Change(pair[1],true)&&variants.Pins().Count==2,"restore exact shortcut");
     Check(!Shelf.UsesAppArt(new TaskPin{FolderPin=true},null)&&!Shelf.UsesAppArt(null,new TaskItem{Key="@files"})&&
       Shelf.UsesAppArt(pair[0],null),"folders use system glyph and applications use native art");
     host=new Host(true);host.Order.ReadPins(native);host.Pins=host.Order.Pins();host.Start();
     await Task.Delay(750);
     var dock=host.Dock;
     object Item(string key)=>Field<IEnumerable>(dock,"items").Cast<object>().Single(x=>Field<string>(x,"Key")==key);
     void Drag(bool cancel){
      var item=Item("palette");var x=Field<double>(item,"X");
      typeof(Shelf).GetField("down",flags).SetValue(dock,new Point(x,36));
      Check((bool)Call(dock,"StartOrder",item,false),"start reorder");
      Call(dock,"MoveOrder",new Point(x+140,cancel?-55:36));
      Call(dock,"FinishOrder",true);
     }
     Drag(true);Check(host.Pins.SequenceEqual(native),"withdraw outside strip");
     Drag(false);Check(host.Pins.Last().Key=="palette","commit gesture");
     Call(dock,"Fly",Item("palette"),true);await Task.Delay(200);
     Render(Field<Window>(dock,"bubble"),"Menu");dock.Dismiss();
     host.OpenBoard(4);await Task.Delay(300);Render(Field<Board>(host,"board"),"Panel");
     await Task.Delay(2200);
    }catch(Exception ex){File.AppendAllText(log,ex.ToString());result=1;}
    finally{
     var path=Path.Combine(folder,"Prism.dock.json");if(File.Exists(path))File.Delete(path);
     if(Directory.Exists(folder))Directory.Delete(folder,false);
     if(host!=null)host.Quit();else app.Shutdown();
    }
   };
   app.Run();return result;
  }
 }
}
