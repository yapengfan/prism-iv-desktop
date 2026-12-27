using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.IO;
using System.Threading;
using System.Windows.Threading;
using System.Reflection;
using System.Collections;

namespace Prism {
 internal static class FileTest {
 [STAThread] static void Main(){
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
  var qa=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"FileCheck-"+Guid.NewGuid().ToString("N"));
  Console.WriteLine(Path.GetFileName(qa));
  var data=Path.Combine(qa,"工作空间");
  Directory.CreateDirectory(data);
  foreach(var s in new[]{"工作计划","会议纪要","备忘笔记","设计交付"})Directory.CreateDirectory(Path.Combine(data,s));
  foreach(var s in new[]{"预算表.xlsx","季度报告.docx","2026 项目提案与附录修订版本.pdf","需求变更记录.txt","界面设计.png","品牌视觉.pptx","档案.zip","素材列表.csv"})
    File.WriteAllText(Path.Combine(data,s),"项目简报\n\n下一步工作\n01   确认字体大小\n02   输出设计清单");
  Theme.Use(0);Theme.CanSave=false;
  var browser=new Browser(data,FileArt.SampleComputer,()=>new[]{@"C:\",@"D:\"});
  var flags=BindingFlags.NonPublic|BindingFlags.Instance;
  object field(string name)=>typeof(Browser).GetField(name,flags).GetValue(browser);
  object call(string name,params object[] args)=>typeof(Browser).GetMethod(name,flags).Invoke(browser,args);
  void check(bool ok,string name){if(!ok)throw new Exception(name);}
  void wait(){
   var sw=System.Diagnostics.Stopwatch.StartNew();
   while(((bool)field("loading")||sw.ElapsedMilliseconds<135)&&sw.ElapsedMilliseconds<3000){
    var frame=new DispatcherFrame();
    browser.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
    Dispatcher.PushFrame(frame);Thread.Sleep(8);
   }
   check(!(bool)field("loading"),"Directory loading timed out");
  }
  void shot(string tag,int width=1120,int height=708,double scale=1){
   var grid=(Grid)browser.Content;
   for(int i=0;i<3;i++){
    grid.Measure(new Size(width,height));grid.Arrange(new Rect(0,0,width,height));grid.UpdateLayout();
    if(i==0)wait();
   }
   check(((Grid)field("toolbar")).ActualWidth>313,"Toolbar width");
   check(((Grid)field("body")).ActualWidth<=width,"Body width");
   var target=new RenderTargetBitmap((int)(width*scale),(int)(height*scale),96*scale,96*scale,PixelFormats.Pbgra32);
   target.Render(grid);
   var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(target));
   using(var s=File.Create(Path.Combine(qa,tag+".png")))enc.Save(s);
  }
  wait();
  int count()=>((IList)field("visible")).Count;
  check(count()==12,"file count");
  check(browser.MinWidth<=496,"minimum width");
  call("Choose",0,ModifierKeys.None);call("Choose",3,ModifierKeys.Shift);
  check(((TextBlock)field("status")).Text.Contains("已选 4"),"range");
  call("Choose",1,ModifierKeys.Control);
  check(((TextBlock)field("status")).Text.Contains("已选 3"),"multi");
  shot("grid");
  var first=field("tab");
  browser.OpenTab(Path.Combine(data,"会议纪要"));wait();
  check(count()==0,"new tab");
  call("Switch",first);wait();check(count()==12&&browser.CurrentFolder==data,"switch");
  call("MoveTab",first,1);
  check(((IList)field("tabs"))[1]==first&&field("tab")==first&&count()==12,"moving tab preserves active identity");
  call("MoveTab",first,0);
  call("Bookmark",Path.Combine(data,"会议纪要"));
  browser.NavigateTo(FileRoute.Access);wait();
  check(browser.CurrentFolder==FileRoute.Access&&((IList)field("favorites")).Count==1,"distinct Quick Access");
  shot("access",1120,708);shot("access-narrow",496,424);
  browser.NavigateTo(data);wait();call("SetColumns");
  int indexOf(string filename){
    int i=0;
    foreach(var ent in (IList)field("visible")){
      if((string)ent.GetType().GetField("Name").GetValue(ent)==filename)return i;
      i++;
    }
    return -1;
  }
  call("Choose",indexOf("需求变更记录.txt"),ModifierKeys.None);wait();
  shot("columns",1120,708);check((double)field("nearWidth")>0&&(double)field("farWidth")>0,"three columns");
  shot("two-columns",820,580);check((double)field("nearWidth")==0&&(double)field("farWidth")>0,"two columns");
  shot("one-column",496,424);check((double)field("farWidth")==0,"single column fallback");
  shot("columns-wide",1130,660);call("Choose",indexOf("会议纪要"),ModifierKeys.None);wait();
  shot("columns-empty",1130,660);
  browser.NavigateTo(Path.Combine(data,"会议纪要"));wait();call("GoUp");wait();
  check(browser.CurrentFolder==data&&(int)field("cursor")==indexOf("会议纪要"),"select as returning from folder");
  call("ClearSelection");
  call("SetView",false);call("SortBy",1);
  shot("list",855,630);shot("compact",496,424);
  var mode=typeof(Browser).GetNestedType("InputMode",BindingFlags.NonPublic);
  call("Edit",Enum.Parse(mode,"Filter"));
  var filter=(TextBox)field("input");
  filter.Text="需求";wait();
  shot("filter",512,520);shot("expanded",962,574);
  check(field("input")==filter&&filter.Text=="需求"&&count()==1,"filter");
  call("Choose",0,ModifierKeys.None);call("QuickLook");wait();shot("preview",940,570);call("DismissPreview");
  call("Edit",Enum.Parse(mode,"None"));
  browser.NavigateTo(Path.Combine(data,"未创建"));wait();
  check(field("failure").ToString()!="","error");
  call("GoBack");wait();check(count()==12,"back");
  call("GoForward");wait();check(count()==0,"next");
  browser.NavigateTo(null);wait();shot("tabs-home");
  call("CloseTab",((IList)field("tabs"))[1]);shot("home");shot("home-150",1120,708,1.5);shot("narrow",496,424);
  for(int i=0;i<Art.Palettes.Length;i++){
   Theme.Use(i);
   foreach(var dark in new[]{true,false}){
    Theme.Dark=dark;browser.RefreshTheme();var root=(Grid)browser.Content;
    root.Measure(new Size(1120,708));root.Arrange(new Rect(0,0,1120,708));root.UpdateLayout();
    var proof=new RenderTargetBitmap(1120,708,96,96,PixelFormats.Pbgra32);proof.Render(root);
   }
  }
  Theme.Use(4);browser.RefreshTheme();shot("light");
  File.Copy(Path.Combine(qa,"home.png"),Path.Combine(data,"界面设计.png"),true);
  browser.NavigateTo(data);wait();shot("day-list",944,560);
  call("Edit",Enum.Parse(mode,"Filter"));((TextBox)field("input")).Text=".png";wait();
  call("Choose",0,ModifierKeys.None);call("QuickLook");wait();shot("picture",944,560);call("DismissPreview");
  call("Edit",Enum.Parse(mode,"None"));
  for(int i=0;i<120;i++)File.WriteAllText(Path.Combine(data,"批量样本"+i+".txt"),"");
  call("Reload");wait();shot("many",860,570);
  check(count()==132&&((IList)field("items")).Count<50,"viewport");
  call("Choose",131,ModifierKeys.None);call("Reveal");wait();shot("bottom",860,570);
  browser.Close();
  // Only remove this test's own named fixtures. Leave unexpected files intact.
  for(int i=0;i<120;i++)File.Delete(Path.Combine(data,"批量样本"+i+".txt"));
  foreach(var s in new[]{"预算表.xlsx","季度报告.docx","2026 项目提案与附录修订版本.pdf","需求变更记录.txt","界面设计.png","品牌视觉.pptx","档案.zip","素材列表.csv"})File.Delete(Path.Combine(data,s));
  foreach(var s in new[]{"工作计划","会议纪要","备忘笔记","设计交付"})Directory.Delete(Path.Combine(data,s),false);
  Directory.Delete(data,false);
  Console.WriteLine("PASS");
 }
 }
}
