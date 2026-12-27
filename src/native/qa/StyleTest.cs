using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Automation;
using System.IO;
namespace Prism {
 static class StyleTest{
  static IEnumerable<T> Children<T>(DependencyObject d) where T:DependencyObject{
    if(d is T item)yield return item;
    for(int j=0;j<VisualTreeHelper.GetChildrenCount(d);j++)foreach(var child in Children<T>(VisualTreeHelper.GetChild(d,j)))yield return child;
  }
  [STAThread] static void Main(){
   foreach(int i in new[]{0,11,14}){
    Theme.Use(i);
    Theme.Scale=i==0?100:125; Theme.Frost=i==0?2:0; Theme.Radius=i==0?16:40;Theme.Duo=i!=0;
    var can=new Grid{Width=832,Height=474,Background=Theme.B(Theme.Base)};
    can.Children.Add(new Glass("surface",Theme.Radius));
    int changed=0;
    can.Children.Add(Appearance.Build(()=>changed++));
    can.Measure(new Size(832,474));can.Arrange(new Rect(0,0,832,474));can.UpdateLayout();
    var rt=new RenderTargetBitmap(1248,711,144,144,PixelFormats.Pbgra32);
    rt.Render(can);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(rt));
    using(var s=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"StyleTest-"+i+".png")))enc.Save(s);
    if(i==14){
      foreach(var b in Children<Button>(can)){
        var buttonName=AutomationProperties.GetName(b);
        if(buttonName=="下一页配色" || buttonName=="上一页配色") continue;
        Theme.Use(14);int expected=buttonName.EndsWith("已选中") ? 0:1;
        int before=changed;
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(changed!=before+expected)throw new Exception(buttonName+" expected "+expected+" was "+(changed-before));
      }
      Console.WriteLine("All button callbacks OK: "+changed);
      foreach(var s in Children<Slider>(can)){
        int before=changed;
        var command=s.Value==s.Maximum?Slider.DecreaseSmall:Slider.IncreaseSmall;
        command.Execute(null,s);
        if(changed!=before+1) throw new Exception("Change command: "+AutomationProperties.GetName(s));
      }
      Console.WriteLine("Slider small step commands passed");
      changed=0; Theme.Duo=true;
      foreach(var b in Children<Button>(can)){

       var name=AutomationProperties.GetName(b);
       if(name.StartsWith("双") || name.StartsWith("香港") || name.StartsWith("Dock 显示，常驻")){
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Console.WriteLine(name+": "+changed);
       }
      }
      foreach(var s in Children<Slider>(can)){
       s.Value=s.Minimum;
       Console.WriteLine(AutomationProperties.GetName(s)+": "+changed);
      }
      if(Theme.Index!=3 || Theme.Duo || Theme.Radius!=0 || Theme.Scale!=75 || Theme.Avoid!=2)throw new Exception("Final test settings mismatch");
      Console.WriteLine("Theme: "+Theme.Index+" duo "+Theme.Duo+" radius "+Theme.Radius+" scale "+Theme.Scale+" avoid "+Theme.Avoid);
    }
   }
  }
 }
}
