using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Prism {
 internal sealed partial class Shelf {
  Entry armed,arranging;
  Point down;
  int from,to;
  bool inside;
  Entry[] pins;
  LineShift[] shifts;
  sealed class LineShift {
   readonly TranslateTransform translation=new TranslateTransform();
   readonly Transform original;
   readonly Button button;
   public LineShift(Button b){
    button=b;original=b.RenderTransform;
    button.RenderTransform=new TransformGroup{Children={original,translation}};
   }
   public void Set(double x,bool animate){
    if(animate&&Theme.Animate)
      translation.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(x,TimeSpan.FromMilliseconds(145)){
       EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
    else translation.X=x;
   }
   public void Clear(){button.RenderTransform=original;Panel.SetZIndex(button,0);}
  }
  void BindOrder(Entry it){
   var b=it.Button;
   AutomationProperties.SetHelpText(b,"拖动调整顺序，右键管理。聚焦时按 Alt 加方向键调整。");
   b.PreviewMouseLeftButtonDown+=(s,e)=>{
    if(arranging!=null)return;
    down=e.GetPosition(deck);armed=it;
   };
   b.PreviewKeyDown+=(s,e)=>{
    Key key=e.Key==Key.System?e.SystemKey:e.Key;
    if(Keyboard.Modifiers!=ModifierKeys.Alt||key!=Key.Left&&key!=Key.Right)return;
    int index=host.Pins.IndexOf(it.Pin)+(key==Key.Left?-1:1);e.Handled=true;
    if(index>=0&&index<host.Pins.Count)host.Arrange(host.Order.Arrange(it.Key,index));
   };
  }
  void WireOrder(){
   PreviewMouseMove+=(s,e)=>{
    if(e.LeftButton!=MouseButtonState.Pressed){if(armed!=null||arranging!=null)FinishOrder(false);return;}
    if(armed==null&&arranging==null)return;
    var p=e.GetPosition(deck);
    if(arranging==null){
     if(Math.Abs(p.X-down.X)<Math.Max(7,SystemParameters.MinimumHorizontalDragDistance))return;
     if(!armed.Button.IsMouseCaptured||!StartOrder(armed,true)){armed=null;return;}
    }
    e.Handled=true;MoveOrder(p);
   };
   PreviewMouseLeftButtonUp+=(s,e)=>{
    armed=null;if(arranging==null)return;
    e.Handled=true;MoveOrder(e.GetPosition(deck));FinishOrder(inside);
   };
   LostMouseCapture+=(s,e)=>{if(e.OriginalSource==deck&&arranging!=null&&!deck.IsMouseCaptured)FinishOrder(false);};
   PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape&&arranging!=null){e.Handled=true;FinishOrder(false);}};
  }
  bool StartOrder(Entry it,bool capture){
   pins=items.Where(x=>x.Pin!=null&&!x.Recent).ToArray();
   to=from=Array.IndexOf(pins,it);
   if(from<0||pins.Length<2||capture&&!deck.CaptureMouse())return false;
   preview.Stop();leave.Stop();CloseBubble();
   armed=null;arranging=it;hot=it;inside=true;
   shifts=pins.Select(p=>new LineShift(p.Button)).ToArray();
   Panel.SetZIndex(it.Button,2);thumb.Visibility=Visibility.Hidden;
   return true;
  }
  void MoveOrder(Point p){
   if(arranging==null)return;
   inside=p.Y>=-20&&p.Y<=deck.Height+20&&p.X>=pins[0].X-48&&p.X<=pins.Last().X+48;
   double x=Math.Max(pins[0].X,Math.Min(pins.Last().X,pins[from].X+p.X-down.X));
   shifts[from].Set(x-pins[from].X,false);
   arranging.Button.Opacity=inside?1:.48;
   int index=inside?(int)Math.Round((x-pins[0].X)/68):from;
   if(to==index)return;
   to=index;
   for(int i=0;i<pins.Length;i++)if(i!=from)
     shifts[i].Set(i>from&&i<=to?-68:i<from&&i>=to?68:0,true);
  }
  void FinishOrder(bool save){
   armed=null;var entry=arranging;if(entry==null)return;
   arranging=null;
   if(deck.IsMouseCaptured)deck.ReleaseMouseCapture();
   foreach(var shift in shifts)shift.Clear();
   entry.Button.Opacity=1;
   shifts=null;pins=null;Dismiss();
   if(save&&inside&&from!=to)host.Arrange(host.Order.Arrange(entry.Key,to));
  }
  void AddPinActions(StackPanel menu,Entry it){
   if(it.Pin!=null&&!it.Recent){
    int index=host.Pins.FindIndex(p=>p.Key==it.Key);
    if(host.Pins.Count>1){
     var row=UI.Row();
     row.HorizontalAlignment=HorizontalAlignment.Center;
     void direction(string text,int delta){
      int target=index+delta;
      var b=UI.Label(text,()=>host.Arrange(host.Order.Arrange(it.Key,target)),98,34);
      b.IsEnabled=target>=0&&target<host.Pins.Count;b.Opacity=b.IsEnabled?1:.4;row.Children.Add(b);
     }
     direction("向左移",-1);direction("向右移",1);menu.Children.Add(row);
    }
    menu.Children.Add(UI.Label("从 Dock 取消固定",()=>host.Arrange(host.Order.Change(it.Pin,false))));
   }else if(it.Recent){
    menu.Children.Add(UI.Label("固定到 Dock",()=>host.Arrange(host.Order.Change(it.Pin,true))));
   }else if(it.Task!=null&&it.Task.Key!="systemsettings"&&it.Task.Key!="applicationframehost"&&it.Task.Key!="explorer"){
    menu.Children.Add(UI.Label("固定到 Dock",()=>host.Keep(it.Task)));
   }
  }
  void AddOverviewActions(StackPanel menu){
   var minimized=host.Tasks.Where(t=>t.Minimized).ToList();
   if(minimized.Count!=0){
    menu.Children.Add(UI.Gap(UI.T("已最小化",12,Theme.Muted,true),10,8,0,3));
    foreach(var task in minimized.Take(6))menu.Children.Add(WindowRow(task,false,true));
    if(minimized.Count>6)menu.Children.Add(UI.Label("查看全部 "+minimized.Count+" 个",()=>host.Overview(minimized,"已最小化")));
   }
   var history=host.Order.Recent(host.Pins,host.Tasks,3).ToList();
   if(history.Count>0){
    menu.Children.Add(UI.Gap(UI.T("最近使用",12,Theme.Muted,true),10,8,0,3));
    foreach(var p in history)menu.Children.Add(UI.Label(p.Title,()=>{Dismiss();if(!p.Open())host.Message("暂时无法打开该应用。");}));
   }
  }
 }
}
