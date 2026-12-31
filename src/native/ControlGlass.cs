using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Prism {
 // The same palette and edge paints as the Dock. The rail is retained
 // vector content. It needs no render callback, timer or sampled backdrop.
 internal sealed partial class Glass {
  static Pen Fine(Brush ink,double thickness){
   var pen=new Pen(ink,thickness);pen.Freeze();return pen;
  }
  static StreamGeometry Ribbon(Rect r,double value,bool reverse){
   var g=new StreamGeometry();
   double y=r.Top+r.Height*.76;
   double slope=r.Height*(reverse?-.16:.19);
   using(var p=g.Open()){
    p.BeginFigure(new Point(r.Left,y-slope*.58),false,false);
    p.BezierTo(new Point(r.Left+r.Width*(.13+.41*value),y-slope*1.34),
      new Point(r.Left+r.Width*(.47+.42*value),y+slope*2.12),new Point(r.Right,y-slope*.12),true,false);
   }
   g.Freeze();return g;
  }
  internal static void ControlRail(DrawingContext dc,Size size,double value,bool steps,bool hot,bool held,bool focus){
   if(size.Width<24||size.Height<20)return;
   double mid=size.Height*.5;
   double width=size.Width-22;
   double cx=11+width*value;
   var pos=new Point(cx,mid);
   dc.DrawRectangle(Brushes.Transparent,null,new Rect(size));
   bool dark=Theme.Dark;
   bool contrast=SystemParameters.HighContrast;
   double h=contrast?16:held?14:hot?12:10;
   var r=new Rect(1,mid-h*.5,size.Width-2,h);
   if(contrast){
    dc.DrawRoundedRectangle(SystemColors.WindowBrush,Fine(SystemColors.WindowTextBrush,1.3),r,9,9);
    dc.DrawLine(Fine(SystemColors.HighlightBrush,5),new Point(10,mid),pos);
    dc.DrawEllipse(SystemColors.HighlightBrush,Fine(SystemColors.WindowTextBrush,1.6),pos,7,7);
    if(focus)dc.DrawEllipse(null,Fine(SystemColors.WindowTextBrush,2),pos,10,10);
    return;
   }
   var ice=Mix(Theme.Sea,White,.16);
   var gold=Mix(Theme.Sun,Theme.Tint,.18);
   var ink=dark?White:Black;
   var left=dark?Mix(Black,ice,.16):Mix(White,ice,.20);
   var right=dark?Mix(Black,gold,.12):Mix(White,gold,.28);
   dc.DrawRoundedRectangle(Ramp(0,.48,1,.52,Stop(0,left),Stop(.53,dark?Mix(Black,Theme.Base,.45):White,.85),Stop(1,right)),null,r,h*.5,h*.5);
   var clip=new RectangleGeometry(r,h*.5,h*.5);clip.Freeze();dc.PushClip(clip);
   var tint=Ramp(0,.5,1,.5,Stop(0,Theme.Sea,dark?.30:.45),Stop(.57,Theme.Sky,.19),Stop(1,Theme.Sun,.27));
   dc.DrawRectangle(tint,null,new Rect(1,r.Top,cx-1,h));
   dc.DrawRectangle(Ramp(0,0,0,1,Stop(0,ink,.07),Stop(.45,ink,.0),Stop(1,ink,.04)),null,r);
   // A moving pool follows the actual thumb position. The second beam is
   // intentionally much fainter so three adjacent controls remain quiet.
   double power=held?.54:hot?.34:.12;
   dc.DrawRectangle(Pool(Mix(ice,gold,value),power,value,.64,.20,.70),null,r);
   var ray=Ribbon(r,value,false);
   var glow=Ramp(0,.5,1,.5,Stop(0,ice,.32),Stop(.51,Theme.Sky,.09),Stop(.83,gold,.2),Stop(1,Theme.Tint,.44));
   var line=Ramp(0,.5,1,.5,Stop(0,ice,.93),Stop(.32,Theme.Sky,.38),Stop(.55,ink,.11),Stop(.82,gold,.54),Stop(1,Theme.Tint,.88));
   dc.DrawGeometry(null,Fine(glow,held?3.1:2.25),ray);
   dc.DrawGeometry(null,Fine(line,.92),ray);
   if(hot||held)dc.DrawGeometry(null,Fine(glow,.8),Ribbon(r,value,true));
   dc.Pop();
   Edge(dc,r,h*.5,dark?Ramp(0,.36,1,.64,Stop(0,ice,.52),Stop(.32,ink,.14),Stop(.69,ink,.092),Stop(1,gold,.56)):Fill(Theme.Accent,.32),.74);
   if(steps){
    for(int i=0;i<=4;i++){
     double px=11+width*i*.25;
     if(Math.Abs(px-cx)>9)dc.DrawEllipse(Fill(ink,px<cx?.73:.43),null,new Point(px,mid),1.55,1.55);
    }
   }
   double rad=held?8.35:hot?7.55:6.9;
   var sphere=new Rect(cx-rad,mid-rad,2*rad,2*rad);
   // A single luminous bead stands proud of the quieter track. The
   // reflective centre travels with the actual value, also from the keyboard.
   var bead=Ramp(0,.36,1,.64,Stop(0,Mix(ice,White,.39)),Stop(.48,White),Stop(1,Mix(gold,White,.38)));
   Brush edge=dark?Ramp(0,.32,1,.68,Stop(0,ice),Stop(.55,White),Stop(1,gold)):Fill(Theme.Accent,.87);
   dc.DrawEllipse(Fill(Black,dark?.37:.18),null,new Point(cx,mid+.85),rad+.72,rad+.72);
   dc.DrawEllipse(bead,null,pos,rad,rad);
   Edge(dc,sphere,rad,edge,dark?.85:1.12);
   if(focus)dc.DrawEllipse(null,Fine(Fill(Theme.Accent,.95),1.2),pos,10.15,10.15);
  }

  sealed class SwitchFilm : FrameworkElement {
   internal bool On;
   protected override void OnRender(DrawingContext dc){
    var r=new Rect(RenderSize);var ink=Theme.Dark?White:Black;
    if(SystemParameters.HighContrast){
     dc.DrawRoundedRectangle(On?SystemColors.HighlightBrush:SystemColors.WindowBrush,
       Fine(SystemColors.WindowTextBrush,1.3),r,11,11);return;
    }
    r.Inflate(-1.5,-1.5);
    if(On){
     var baseInk=Theme.Dark?Black:Theme.Accent;
     var left=Mix(baseInk,Theme.Sea,Theme.Dark?.68:.51);
     var right=Mix(baseInk,Theme.Sun,Theme.Dark?.60:.34);
     dc.DrawRoundedRectangle(Ramp(0,.4,1,.60,Stop(0,left),Stop(.44,Mix(baseInk,Theme.Sky,Theme.Dark?.55:.35)),Stop(1,right)),null,r,9,9);
     Edge(dc,r,9,Theme.Dark?Ramp(0,.35,1,.65,Stop(0,Theme.Sea,.91),Stop(.53,White,.28),Stop(1,Theme.Tint,.68)):Fill(Theme.Accent,.54),.82);
    }else{
     dc.DrawRoundedRectangle(Fill(ink,.059),null,r,9,9);
     Edge(dc,r,9,Fill(ink,.27),.8);
    }
   }
  }
  internal static FrameworkElement Switch(bool on,bool changed){
   var g=new Grid{Width=39,Height=21,IsHitTestVisible=false};
   g.Children.Add(new SwitchFilm{On=on});
   var mover=new TranslateTransform(on?9:-9,0);
   var bead=new Ellipse{Width=13,Height=13,RenderTransform=mover};
   if(SystemParameters.HighContrast)bead.Fill=on?SystemColors.HighlightTextBrush:SystemColors.WindowTextBrush;
   else{
    bead.Fill=on?Ramp(.4,0,.6,1,Stop(0,White),Stop(1,Mix(White,Theme.Tint,.32))):
      Fill(Theme.Dark?White:Black,Theme.Dark?.52:.44);
    if(on){bead.Stroke=Fill(Black,.14);bead.StrokeThickness=.65;}
   }
   g.Children.Add(bead);
   if(changed&&Theme.Animate){
    var animation=new DoubleAnimation(on?-9:9,on?9:-9,TimeSpan.FromMilliseconds(165)){
     EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
    mover.BeginAnimation(TranslateTransform.XProperty,animation);
   }
   return g;
  }
 }
}
