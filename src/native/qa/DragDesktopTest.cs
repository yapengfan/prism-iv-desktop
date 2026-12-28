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
 internal static class DragDesktopTest {
  [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder n,uint len,out uint count);
  static readonly string qa=AppDomain.CurrentDomain.BaseDirectory;
  static readonly string log=Path.Combine(qa,"drag-desktop.log");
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
   using(var s=File.Create(Path.Combine(qa,"Drag-"+tag+".png")))enc.Save(s);
  }
  // A hidden desktop has no physical pointer. Feed actual viewport coordinates
  // into Browser's production gesture handlers rather than moving the cursor.
  static async Task Ready(Browser b){
   // Dropping a file completes on the Shell worker. The file may already
   // exist while the original directory is still reloading. Wait for the
   // real viewport before taking a snapshot for gesture assertions.
   for(int i=0;i<150;i++){
    await Task.Delay(30);
    if(b.Working||Field<bool>(b,"loading")||Field<System.Collections.IList>(b,"visible").Count!=105)continue;
    b.UpdateLayout();
    if(Field<List<Button>>(b,"items").Count>=4&&Field<int>(b,"tileColumns")>0)return;
   }
   throw new TimeoutException("The source viewport did not return to 105 visible entries");
  }
  static async Task Box(Browser b,bool tiles){
   string name=tiles?"grid":"list";
   void Call(string method,params object[] args)=>typeof(Browser).GetMethod(method,flags).Invoke(b,args);
   Call("ClearSelection");
   Call("SetView",tiles);
   await Ready(b);
   var scroll=Field<ScrollViewer>(b,"scroller");
   HashSet<string> Chosen()=>Field<HashSet<string>>(Field<object>(b,"tab"),"Chosen");
   string Location(int i)=>Field<string>(Field<System.Collections.IList>(b,"visible")[i],"Location");
   int cols=Field<int>(b,"tileColumns");
   double w=(Field<double>(b,"contentWidth")-19)/cols;
   double h=(double)typeof(Browser).GetProperty("RowHeight",flags).GetValue(b);
   var origin=new Point(2,2);
   var end=new Point(tiles?w*1.8:100,h*(tiles?1.8:2.7));
   int[] expected=tiles?new[]{0,1,cols,cols+1}:new[]{0,1,2};
   bool Matches(IEnumerable<int> rows)=>Chosen().SetEquals(rows.Select(Location));
   void Begin(Point p,ModifierKeys mods=ModifierKeys.None)=>Call("StartPointer",p,mods);
   void Move(Point p)=>Call("MovePointer",p);
   void End(Point p)=>Call("FinishPointer",p);
   scroll.ScrollToVerticalOffset(0);await Task.Delay(80);
   Point Item(int i)=>new Point(tiles?(i%cols+.5)*w:18,(i/cols+.36)*h);
   void TestDrag(int i,ModifierKeys keys){
    var flag=typeof(Browser).GetField("internalDrag",flags);
    flag.SetValue(b,true);
    try{Begin(Item(i),keys);Move(Item(i)+new Vector(20,20));}
    finally{flag.SetValue(b,false);}
   }
   foreach(var keys in new[]{ModifierKeys.Shift,ModifierKeys.Control,ModifierKeys.Shift|ModifierKeys.Control}){
    Begin(Item(0));End(Item(0));TestDrag(3,keys);
    Require(Matches(new[]{3}),name+" "+keys+" drag excludes previously selected items");
    Begin(Item(1),ModifierKeys.Control);End(Item(1));TestDrag(3,keys);
    Require(Matches(new[]{1,3}),name+" "+keys+" drag preserves selected group");
   }
   Begin(Item(0));End(Item(0));Begin(Item(3),ModifierKeys.Shift);End(Item(3));
   Require(Matches(new[]{0,1,2,3}),name+" Shift click still extends the selection");
   Call("ClearSelection");
   Begin(origin);Move(end);
   Render(b,name);
   Log(name+" in progress="+Chosen().Count);
   End(end);
   Require(Matches(expected),name+" marquee commit ("+expected.Length+" items)");
   Begin(new Point(tiles?.5*w:18,.45*h));
   Require(Field<int>(Field<object>(b,"press"),"Index")==0&&Matches(expected),name+" pressing selected item keeps group");
   Call("EndPointer",true);
   if(!tiles){
    Begin(new Point(.45*w,.45*h));
    Require(Field<int>(Field<object>(b,"press"),"Index")==-1,"list name-column whitespace starts marquee");
    Call("EndPointer",true);
   }
   int extra=tiles?2:3;
   var extraEnd=new Point(.75*w,(extra+.75)*h);
   Begin(new Point(2,extra*h+2),ModifierKeys.Control);Move(extraEnd);End(extraEnd);
   var combined=expected.Concat(new[]{extra*cols}).ToArray();
   Require(Matches(combined),name+" Ctrl adds one");
   Begin(origin);Move(new Point(.74*w,.7*h));Call("EndPointer",true);
   Require(Matches(combined),name+" cancellation restores selection");
   Begin(new Point(2,extra*h+2),ModifierKeys.Control);Move(extraEnd);End(extraEnd);
   Require(Matches(expected),name+" Ctrl removes one");
   Begin(origin);End(origin);
   Require(Chosen().Count==0,name+" blank click clears");
   Begin(new Point((tiles?2*w:w)-2,extra*h-2));Move(origin);End(origin);
   Require(Matches(expected),name+" reverse marquee");
   Begin(origin);Move(new Point(.75*w,scroll.ViewportHeight+36));
   for(int i=0;i<20&&scroll.VerticalOffset<30;i++)await Task.Delay(30);
   Require(scroll.VerticalOffset>=30&&Chosen().Count>expected.Length,name+" edge scroll extends selection");
   Call("EndPointer",true);
   Require(Matches(expected),name+" cancelled edge scroll preserves prior selection");
   scroll.ScrollToVerticalOffset(4*h);await Task.Delay(120);
   Require(Math.Abs(scroll.VerticalOffset-4*h)<1,name+" scrolled four rows");
   Begin(origin);Move(end);End(end);
   Require(Matches(expected.Select(i=>i+4*cols)),name+" scrolled marquee");
  }
  // Exercise the WPF drop target and Shell transfer without an OLE mouse loop.
  static async Task Copy(Browser b,string src,string dest,string token){
   var target=Field<List<Button>>(b,"items").First(x=>(int)x.Tag==0);
   Require(target.AllowDrop&&target.ToolTip.ToString()==Path.GetFileName(dest),"own target folder");
   var internalDrag=typeof(Browser).GetField("internalDrag",flags);
   internalDrag.SetValue(b,true);
   try{
    DragDropEffects Effect(UIElement el,DragDropKeyStates keys){
     var probe=(DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs),flags,null,
       new object[]{new DataObject(DataFormats.FileDrop,new[]{src}),keys,DragDropEffects.Copy|DragDropEffects.Move,el,new Point(12,12)},null);
     probe.RoutedEvent=DragDrop.DragOverEvent;
     el.RaiseEvent(probe);
     return probe.Effects;
    }
    var scroll=Field<ScrollViewer>(b,"scroller");
    Require(Effect(scroll,DragDropKeyStates.None)==DragDropEffects.None,"reject accidental duplicate");
    Require(Effect(scroll,DragDropKeyStates.ControlKey)==DragDropEffects.Copy,"intentional Ctrl copy");
    Require(Effect(target,DragDropKeyStates.ShiftKey)==DragDropEffects.Move,"Shift to another folder offers move");
   }finally{internalDrag.SetValue(b,false);}
   var args=(DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs),flags,null,
      new object[]{new DataObject(DataFormats.FileDrop,new[]{src}),DragDropKeyStates.None,
      DragDropEffects.Copy|DragDropEffects.Move,target,new Point(12,12)},null);
   args.RoutedEvent=DragDrop.DropEvent;
   target.RaiseEvent(args);
   Require(args.Handled&&args.Effects==DragDropEffects.Copy,"folder drop accepts copy");
   string copy=Path.Combine(dest,Path.GetFileName(src));
   for(int i=0;i<60&&!File.Exists(copy);i++)await Task.Delay(50);
   await Task.Delay(150);
   Require(File.ReadAllText(src)==token&&File.ReadAllText(copy)==token,"original and copy match");
  }
  static async Task ShiftMove(Browser b,string src,string dest,string token){
   var scope=typeof(Browser).GetField("internalDrag",flags);
   var target=Field<ScrollViewer>(b,"scroller");
   string moved=Path.Combine(dest,Path.GetFileName(src));
   Require(File.Exists(src)&&File.ReadAllText(src)==token&&!File.Exists(moved),"isolated Shift sample");
   var args=(DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs),flags,null,
    new object[]{new DataObject(DataFormats.FileDrop,new[]{src}),DragDropKeyStates.ShiftKey,
      DragDropEffects.Copy|DragDropEffects.Move,target,new Point(12,12)},null);
   args.RoutedEvent=DragDrop.DropEvent;
   try{
    scope.SetValue(b,true);
    typeof(Browser).GetMethod("DropOn",flags).Invoke(b,new object[]{args,dest});
   }finally{scope.SetValue(b,false);}
   Require(args.Handled&&args.Effects==DragDropEffects.Move,"Shift accepted");
   for(int i=0;i<80&&(!File.Exists(moved)||File.Exists(src));i++)await Task.Delay(50);
   await Task.Delay(150);
   Require(!File.Exists(src)&&File.ReadAllText(moved)==token,"Shift moved one fixture with exact contents");
  }
  [STAThread]public static int Main(string[] args){
   var n=new StringBuilder(100);
   if(!args.SequenceEqual(new[]{"--smoke"})||!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,n,200,out _)||
      !n.ToString().StartsWith("PrismQA",StringComparison.Ordinal)||!Guid.TryParseExact(n.ToString().Substring(7),"N",out _))return 2;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   int result=0;
   app.Startup+=async(s,e)=>{
    string token=Guid.NewGuid().ToString("N"),temp=Path.Combine(qa,"DragCheck-"+token);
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
     await Ready(b);
     Require(!Field<bool>(b,"loading")&&Field<System.Collections.IList>(b,"visible").Count==105,"loaded 105 sample items");
     await Copy(b,documents[0],dest,token);
     await Ready(b);
     await Box(b,true);await Box(b,false);
     await ShiftMove(b,documents[1],dest,token);
     await Task.Delay(2200);
    }catch(Exception ex){Log(ex.ToString());result=1;}
    finally{
     b?.Close();
     try{
      foreach(var f in documents.Concat(documents.Take(2).Select(d=>Path.Combine(dest,Path.GetFileName(d)))))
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
