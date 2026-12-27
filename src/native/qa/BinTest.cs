// Run on LiveSmoke's private desktop. No system Recycle Bin access.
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
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Item=Prism.RecycleStore.Entry;

namespace Prism {
 internal static class BinTest {
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int n,StringBuilder text,uint len,out uint count);
  static readonly string qa=AppDomain.CurrentDomain.BaseDirectory;
  static readonly string log=Path.Combine(qa,"bin-test.log");
  const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
  static T Field<T>(object o,string name)=>(T)o.GetType().GetField(name,flags).GetValue(o);
  static void Check(bool ok,string msg){
   File.AppendAllText(log,(ok?"PASS ":"FAIL ")+msg+Environment.NewLine);
   if(!ok)throw new Exception(msg);
  }
  static IEnumerable<DependencyObject> Elements(DependencyObject element){
   yield return element;
   for(int i=0;i<VisualTreeHelper.GetChildrenCount(element);i++)
    foreach(var child in Elements(VisualTreeHelper.GetChild(element,i)))yield return child;
  }
  static void Shot(Window w,string tag){
   w.UpdateLayout();var root=(FrameworkElement)w.Content;
   var pic=new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth),(int)Math.Ceiling(root.ActualHeight),96,96,PixelFormats.Pbgra32);
   pic.Render(root);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(pic));
   using(var stream=File.Create(Path.Combine(qa,"Bin-"+tag+".png")))encoder.Save(stream);
  }
  static void Reject(Action action,string text){
   bool blocked=false;try{action();}catch(InvalidOperationException){blocked=true;}Check(blocked,text);
  }
  static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  static Button Find(Window w,string label)=>Elements(w).OfType<Button>().Single(b=>AutomationProperties.GetName(b)==label);
  static void Dialog(Browser b,string title,string choice,string shot){
   Exception failure=null;bool inspected=false;
   b.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
    var w=b.OwnedWindows.Cast<Window>().SingleOrDefault(z=>z.IsVisible);
    try{
     if(w==null)throw new Exception("expected modal");
     var safe=Find(w,"取消");
     Check(safe.IsDefault&&safe.IsCancel&&w.Title==title,shot+" requires confirmation and cancel is default");
     if(title=="清空回收站"){
      Check(Elements(w).OfType<TextBlock>().Any(x=>x.Text.Contains("所有驱动器")&&x.Text.Contains("无法撤销")),
        "clear explicitly includes all drives and irreversible scope");
      Check(!Find(w,"永久清空").IsDefault,"permanent action never default");
     }
     Shot(w,shot);inspected=true;
     Click(Find(w,choice));
    }catch(Exception ex){failure=ex;if(w?.IsVisible==true)w.DialogResult=false;}
   }));
   Click(Find(b,title));
   if(failure!=null)throw failure;
   Check(inspected,"dialog inspected "+shot);
  }
  static async Task Exercise(Browser b,List<Item> sample){
   var tab=Field<object>(b,"tab");
   var chosen=Field<HashSet<string>>(tab,"Chosen");
   var scroll=Field<ScrollViewer>(b,"scroller");
   var h=(double)typeof(Browser).GetProperty("RowHeight",flags).GetValue(b);
   void Run(string method,params object[] args)=>typeof(Browser).GetMethod(method,flags).Invoke(b,args);
   void Start(Point p,ModifierKeys mods=ModifierKeys.None)=>Run("StartPointer",p,mods);
   void Move(Point p)=>Run("MovePointer",p);
   void End(Point p)=>Run("FinishPointer",p);
   void Tap(int n,ModifierKeys mods){var p=new Point(50,h*(n+.5));Start(p,mods);End(p);}
   void All(){
    var e=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(b),Environment.TickCount,Key.A){RoutedEvent=Keyboard.PreviewKeyDownEvent};
    Run("HandleBinKey",Key.A,ModifierKeys.Control,e);Check(e.Handled,"Ctrl+A handled by Recycle Bin");
   }
   void Filter(string query){tab.GetType().GetField("Query",flags).SetValue(tab,query);Run("Populate");b.UpdateLayout();}
   bool Same(params int[] values)=>chosen.SetEquals(values.Select(x=>"bin:"+x));
   Check(!Field<bool>(b,"loading")&&Field<IList>(b,"visible").Count==96,"96 sample rows");
   Check(!Find(b,"还原所选项目").IsEnabled&&Find(b,"清空回收站").IsEnabled,"header state on load");
   var ids=sample.Select(e=>e.Id).ToArray();
   RecycleStore.CheckSnapshot(ids,sample.AsEnumerable().Reverse().ToList(),true);
   Reject(()=>RecycleStore.CheckSnapshot(ids,sample.Concat(new[]{new Item{Id="new"}}).ToList(),true),"arriving item cancels clear");
   Reject(()=>RecycleStore.CheckSnapshot(ids,sample.Skip(1).Concat(new[]{new Item{Id="new"}}).ToList(),true),"replacement with same total cancels clear");
   Reject(()=>RecycleStore.CheckSnapshot(ids,sample.Skip(1).ToList(),true),"removed item cancels clear");
   Reject(()=>RecycleStore.CheckSnapshot(new[]{ids[0]},new List<Item>{sample[0],sample[0]},false),"ambiguous restore rejected");
   Reject(()=>RecycleStore.EmptyAsync(sample.ToArray(),IntPtr.Zero),"missing owner rejected");
   Reject(()=>RecycleStore.EmptyAsync(sample.ToArray(),(IntPtr)1).GetAwaiter().GetResult(),"fixture cannot use native empty command");
   Reject(()=>RecycleStore.RestoreAsync(new[]{sample[0]}).GetAwaiter().GetResult(),"fixture cannot use native restore command");
   int changes=0;
   RecycleStore.FixtureChange=(keys,clear)=>{
    changes++;
    if(clear)sample.Clear();else sample.RemoveAll(x=>keys.Contains(x.Id));
    return Task.FromResult(0);
   };
   Start(new Point(40,h*.43));var end=new Point(328,h*3.6);Move(end);Shot(b,"Marquee");End(end);
   Check(Same(0,1,2,3)&&Find(b,"还原所选项目").IsEnabled,"drag from text to row four");
   Start(new Point(255,h*4.42));Move(new Point(33,h*1.45));End(new Point(33,h*1.45));
   Check(Same(1,2,3,4),"reverse from row content");
   Tap(2,ModifierKeys.Control);Check(Same(1,3,4),"Ctrl click toggle");
   Tap(1,ModifierKeys.None);Tap(3,ModifierKeys.Shift);Check(Same(1,2,3),"Shift click range");
   Start(new Point(2,2),ModifierKeys.Control);Move(new Point(128,h*1.4));End(new Point(128,h*1.4));
   Check(Same(0,2,3),"Ctrl marquee toggles");
   Start(new Point(2,h*4),ModifierKeys.Shift);Move(new Point(128,h*5.35));End(new Point(128,h*5.35));
   Check(Same(0,2,3,4,5),"Shift marquee adds");
   Start(new Point(42,20));Move(end);Run("EndPointer",true);
   Check(Same(0,2,3,4,5),"cancel restores prior selection");
   Start(new Point(100,26));Move(new Point(120,scroll.ViewportHeight+38));await Task.Delay(320);
   Check(scroll.VerticalOffset>0&&chosen.Count>7,"virtualized edge scroll expands selection");
   Run("EndPointer",true);scroll.ScrollToTop();await Task.Delay(100);
   Check(Same(0,2,3,4,5),"cancel after scrolling");
   Tap(0,ModifierKeys.None);Tap(2,ModifierKeys.Shift);
   Dialog(b,"还原所选项目","取消","RestoreCancel");
   Check(changes==0&&Same(0,1,2),"cancel restore leaves data and selection");
   Dialog(b,"还原所选项目","还原","Restore");await Task.Delay(220);
   Check(changes==1&&sample.Count==93&&sample[0].Id=="3"&&chosen.Count==0,"mock restore removes exact group then reloads");
   Filter("专用");All();Check(chosen.Count==2&&!Find(b,"清空回收站").IsEnabled,"filtered select-all and disabled global clear");
   Run("EmptyBin");Check(changes==1,"filtered clear ignored");
   Filter("");All();Check(chosen.Count==93,"all virtualized rows selected");
   b.Width=496;b.Height=424;await Task.Delay(240);
   var clear=Find(b,"清空回收站");
   Check(clear.ActualWidth>102&&clear.TranslatePoint(new Point(clear.ActualWidth,0),b).X<=b.ActualWidth,"compact header within bounds");
   Shot(b,"Narrow");
   Start(new Point(2,5));End(new Point(2,5));Check(chosen.Count==0,"blank gutter clears selection");
   Theme.Use(4);b.RefreshTheme();await Task.Delay(200);Shot(b,"Day");
   Dialog(b,"清空回收站","取消","Confirm");
   Check(changes==1&&sample.Count==93,"cancel empty leaves entire fixture");
   Dialog(b,"清空回收站","永久清空","Simulated");await Task.Delay(230);
   Check(changes==2&&sample.Count==0&&!Find(b,"清空回收站").IsEnabled&&!Find(b,"还原所选项目").IsEnabled,"fixture only cleared once with prompt");
   Shot(b,"Empty");
  }
  // Exercise the actual confirmation, busy guard and async reload on the
  // same dispatcher as the stalled Glass sample. Never use the shell writer.
  static async Task LargeBin(Browser b,List<Item> sample){
   const int count=20000;
   Check(RecycleStore.Fixture!=null&&sample.Count==0,"isolated empty fixture");
   sample.AddRange(Enumerable.Range(0,count).Select(i=>new Item{
    Id="large-"+i,Name="示例 "+(i%100)+".txt",Original=@"D:\示例",Size="1 KB",Deleted="2026-12-27 10:00"}));
   void Run(string name)=>typeof(Browser).GetMethod(name,flags).Invoke(b,null);
   bool Loading()=>Field<bool>(b,"loading");
   Run("Reload");
   for(int i=0;i<100&&Loading();i++)await Task.Delay(20);
   Check(!Loading()&&Field<IList>(b,"visible").Count==count,"20000 rows including duplicate display names");
   var complete=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
   int calls=0;bool exact=false;
   RecycleStore.FixtureChange=(keys,empty)=>{
    ++calls;
    exact=empty&&keys.Length==count&&new HashSet<string>(keys).SetEquals(sample.Select(x=>x.Id));
    return complete.Task;
   };
   Dialog(b,"清空回收站","永久清空","Bulk");
   Check(b.Working&&exact&&calls==1&&!Find(b,"清空回收站").IsEnabled,"one confirmed snapshot, action disabled while pending");
   await GlassBusyTest.WithBusySurface(async draw=>{
    for(int i=0;i<8;i++){
     draw();Run("EmptyBin");await Task.Delay(24);
    }
    Check(b.Working&&calls==1,"repeated requests ignored while drawing");
    sample.Clear();
    await Task.Run(()=>complete.SetResult(true));
    for(int i=0;i<80&&(b.Working||Loading());i++){draw();await Task.Delay(20);}
    Check(b.Dispatcher.CheckAccess()&&!b.Working&&!Loading()&&calls==1&&
          Field<IList>(b,"visible").Count==0&&Field<string>(b,"failure")==""&&!Find(b,"清空回收站").IsEnabled,
          "one async completion and successful reload while the frame is still blocked");
   });
  }
  [STAThread]static int Main(string[] args){
   var n=new StringBuilder(120);
   if(!args.SequenceEqual(new[]{"--smoke"})||!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,n,240,out _)||
      !n.ToString().StartsWith("PrismQA")||!Guid.TryParseExact(n.ToString().Substring(7),"N",out _))return 4;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};int result=0;
   app.Startup+=async(s,e)=>{
    Host host=null;Browser b=null;File.WriteAllText(log,"Private Recycle Bin fixture only\r\n");
    try{
     Theme.CanSave=false;Theme.Use(2);
     var names=new[]{"季度汇报.pdf","产品规划","访谈记录.docx","项目预算.xlsx","工作简报.pdf","会议纪要.docx","项目归档"};
     var rows=Enumerable.Range(0,96).Select(i=>new Item{Id=i.ToString(),
       Name=i<names.Length?names[i]:(i==18||i==37?"专用":"页面记录 ")+i.ToString("D3")+".pdf",
       Original=@"D:\工作空间\"+(i%2==0?"财务与预算":"项目资料"),Size=i==1||i==6?"—":(38+i*17)+" KB",
       Deleted="2026-12-26  14:"+Math.Max(0,57-i).ToString("D2"),Folder=i==1||i==6}).ToList();
     RecycleStore.Fixture=()=>rows.ToList();
     host=new Host(true);host.Start();b=new Browser(RecycleStore.Location,FileArt.SampleComputer,()=>new[]{@"C:\",@"D:\"});b.Show();
     await Task.Delay(630);await Exercise(b,rows);await LargeBin(b,rows);await Task.Delay(1800);
    }catch(Exception ex){result=1;File.AppendAllText(log,ex.ToString());}
    finally{b?.Close();if(host==null)app.Shutdown();else host.Quit();}
   };
   app.Run();return result;
  }
 }
}
