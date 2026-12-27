// Compile with Mission.cs, Art.cs, UI.cs, Theme.cs, Glass.cs and this mock only.
// The test neither shows an HWND nor calls the DWM API.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Prism {
 static class Platform {public static Rect Area=new Rect(0,0,1280,695);}
 static class Shelf {public static FrameworkElement TaskSign(TaskItem task,double size)=>UI.Icon(task.Key,size,Theme.Text);}
 sealed class TaskItem {
  public IntPtr Handle;public uint Pid=1,OwnerThread=1;
  public string Key,Title,App;public bool Minimized;
 }
 sealed class Host {
  public string Last="";
  public void TileGroup(List<TaskItem> list){Last="tile"+list.Count;}
  public string SaveWorkspace(List<TaskItem> list){Last="save"+list.Count;return null;}
  public List<Tuple<string,string>> WorkspaceList()=>new List<Tuple<string,string>>{Tuple.Create("a","Word  ·  Excel  ·  Prism 文件"),Tuple.Create("b","记事本  ·  VS Code")};
  public string RemoveWorkspace(string id)=>null;
  public void RestoreWorkspace(string id){Last="restore"+id;}
  public void OpenBoard(int tab){Last="board"+tab;}
  public void Group(List<TaskItem> list){Last="group"+list.Count;}
  public void Do(TaskItem item,string verb){Last=verb+item.Handle;}
 }
 static class MissionTest {
  static void Assert(bool cond,[System.Runtime.CompilerServices.CallerLineNumber] int line=0){if(!cond)throw new Exception("Assertion failed line "+line);}
  [STAThread] static int Main(string[] args){
   try{
    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};Theme.Use(0);Theme.CanSave=false;Theme.Quiet=false;
    var host=new Host();
    var rows=new List<TaskItem>();
    string[] names={"季度汇报","周会纪要","工作计划","项目排期","需求清单与修订说明（归档试样）","年度采购"};
    string[] keys={"desktop","notes","files","calendar","list","cells"};
    string[] labels={"演示文稿","记事本","文件管理","日历","备忘录","电子表格"};
    for(int i=0;i<15;i++)rows.Add(new TaskItem{Handle=new IntPtr(i+1),Title=names[i%6],Key=keys[i%6],App=labels[i%6],Minimized=i==2});
    var m=new Mission(host,rows);var flags=BindingFlags.NonPublic|BindingFlags.Instance;
    foreach(double dpi in new[]{1,1.25,1.5,2}){
     var slot=new Rect(18.2*dpi,31.4*dpi,272*dpi,190*dpi);
     foreach(int w in new[]{400,960,1920,5120}){
      var r=Mission.Fit(slot,w,1080);
      Assert(!r.IsEmpty&&slot.Contains(r));
      Assert(Math.Abs(r.Width*1080-r.Height*w)<Math.Max(w,1080)+1);
      Assert(Math.Abs(r.X+r.Width/2-slot.X-slot.Width/2)<=.501);
     }
    }
    Assert(Mission.Fit(Rect.Empty,512,512).IsEmpty);
    object field(string n)=>typeof(Mission).GetField(n,flags).GetValue(m);
    void call(string name,params object[] a)=>typeof(Mission).GetMethod(name,flags).Invoke(m,a);
    void draw(string tag){
     var v=(FrameworkElement)m.Content;var box=new Size(m.Width,m.Height);
     v.Measure(box);v.Arrange(new Rect(box));v.UpdateLayout();
     var bmp=new RenderTargetBitmap((int)m.Width,(int)m.Height,96,96,PixelFormats.Pbgra32);bmp.Render(v);
     if(args.Length==1&&args[0]==tag){
      var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
      using(var ms=new MemoryStream()){enc.Save(ms);Console.WriteLine(Convert.ToBase64String(ms.ToArray()));}
     }
    }
    draw("dark");
    Assert(((System.Collections.IList)field("tiles")).Count==6);
    var cells=(System.Windows.Controls.Primitives.UniformGrid)field("cells");
    var first=(Grid)((Border)cells.Children[0]).Child;
    var open=(Button)first.Children[2];
    var hit=VisualTreeHelper.HitTest(first,new Point(first.ActualWidth/2,first.ActualHeight/2));
    Assert(hit!=null&&open.IsAncestorOf(hit.VisualHit));
    var actions=(StackPanel)first.Children[3];var close=(Button)actions.Children[1];
    var middle=close.TranslatePoint(new Point(close.ActualWidth/2,close.ActualHeight/2),first);
    hit=VisualTreeHelper.HitTest(first,middle);Assert(hit!=null&&close.IsAncestorOf(hit.VisualHit));
    call("ToggleGroup");call("Pick",0);call("Submit");Assert(host.Last=="");
    call("Pick",1);draw("select");
    call("Turn",1);call("Pick",0);
    ((TextBox)field("search")).Text="季度";
    Assert(((List<TaskItem>)field("results")).Count==3);draw("filter");
    void HiddenCount(int n){
     var note=(TextBlock)field("offPage");
     Assert(note.Visibility==(n==0?Visibility.Collapsed:Visibility.Visible));
     if(n==0){Assert(note.ToolTip==null);return;}
     Assert(note.Text.Contains(n.ToString())&&note.ToolTip.ToString().Split('\n').Length==n+1);
     var pager=(FrameworkElement)field("pagination");
     var submit=(Button)field("submit");
     Assert(note.TranslatePoint(new Point(note.ActualWidth,0),submit).X<0&&
      (pager.ActualWidth==0||note.TranslatePoint(new Point(),pager).X>=pager.ActualWidth));
     foreach(string name in new[]{"submit","tileGroup","save"})
       Assert(System.Windows.Automation.AutomationProperties.GetHelpText((Button)field(name))==note.ToolTip.ToString());
    }
    HiddenCount(1);Assert(((TextBlock)field("offPage")).ToolTip.ToString().Contains("周会纪要"));
    ((TextBox)field("search")).Clear();for(int i=0;i<6;i++)call("Pick",i);
    ((TextBox)field("search")).Text="不存在";draw("empty");((TextBox)field("search")).Clear();
    call("Turn",1);for(int i=1;i<6;i++)call("Pick",i);
    call("Submit");Assert(host.Last=="group6");
    Theme.Use(4);Platform.Area=new Rect(0,0,812,501);m=new Mission(host,rows);draw("small");call("ToggleGroup");call("Pick",0);call("Pick",1);draw("small-select");HiddenCount(0);call("Turn",1);draw("small-more");HiddenCount(2);
    call("Turn",-1);draw("small-again");HiddenCount(0);Assert((int)field("current")==0);call("Move",1);call("SaveSelected");Assert(host.Last=="save2");draw("small-layout"); call("WorkspacePage",false,null);
    Assert((int)field("current")==1);call("Move",-1);call("Pick",1);Assert(host.Last=="switch2");
    m=new Mission(host,rows.Take(2).ToList(),"演示文稿");draw("app");m.Close();
    foreach(int index in new[]{0,1}){
     m=new Mission(host,rows);draw("actions");
     cells=(System.Windows.Controls.Primitives.UniformGrid)field("cells");
     first=(Grid)((Border)cells.Children[0]).Child;actions=(StackPanel)first.Children[3];
     ((Button)actions.Children[index]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     Assert(host.Last==(index==0?"min1":"close1"));
    }
    foreach(string destination in new[]{"actions","outside","cancel","group","left","right","left-up","right-down"}){
      host.Last="";m=new Mission(host,rows.Take(2).ToList());draw("pair");
      cells=(System.Windows.Controls.Primitives.UniformGrid)field("cells");
      var target=(Grid)((Border)cells.Children[1]).Child;
      var preview=(Border)target.Children[0];
      var pt=preview.TranslatePoint(new Point(preview.ActualWidth/2,preview.ActualHeight/2),cells);
      if(destination=="actions")pt=target.Children[3].TranslatePoint(new Point(53,14),cells);
      if(destination=="outside")pt.Y=-5;
      if(destination=="left-up")pt=new Point(-10,18);
      if(destination=="right-down")pt=new Point(cells.ActualWidth+10,cells.ActualHeight-11);
      if(destination=="left")pt.X=-20;
      if(destination=="right")pt.X=cells.ActualWidth+10;
      typeof(Mission).GetField("dragging",flags).SetValue(m,0);
      call("TrackDrag",pt);
      if(destination=="cancel")call("StopDrag");
      draw("move-"+destination);call("CommitDrag");
      Assert(host.Last==(destination=="group"?"group2":destination.StartsWith("left")||destination.StartsWith("right")?destination+"1":""));
      if(host.Last=="")m.Close();
    }
    if(args.Length==0)Console.WriteLine("Mission paging, search, groups, actions, drag to pair and split, cancellation and exclusion zones passed");
    return 0;
   }catch(Exception e){Console.Error.WriteLine(e);return 1;}
  }
 }
}
