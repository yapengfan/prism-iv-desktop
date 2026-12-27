using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Prism {
 internal sealed class LinkPanel : Canvas {
  readonly ShellLink link;
  readonly TextBlock status,detail;
  readonly Ellipse indicator;
  readonly Button sync,pause,locate,restore,adjust,cancel,confirm;
  readonly Canvas footer,question;
  bool confirming;

  static T At<T>(Canvas frame,T element,double x,double y) where T:FrameworkElement {
   SetLeft(element,x);SetTop(element,y);frame.Children.Add(element);return element;
  }
  static FrameworkElement Line(double width,double height=1){
   return new Border{Width=width,Height=height,Background=Theme.Line,IsHitTestVisible=false};
  }
  static Button Command(string label,string icon,Action invoke,double width,bool primary=false){
   var row=UI.Row(UI.Gap(UI.Icon(icon,18,Theme.Text),0,0,7),UI.T(label,14,Theme.Text,primary));
   var b=UI.Btn(row,label,invoke,width,38,11,!primary);
   if(primary){
    b.Background=Theme.Select;b.BorderBrush=Theme.Rim;b.BorderThickness=new Thickness(1);
    b.MouseEnter+=(s,e)=>b.BorderBrush=Theme.B(Theme.Accent,.74);
    b.MouseLeave+=(s,e)=>b.BorderBrush=Theme.Rim;
   }
   return b;
  }
  static void Enable(Button button,bool available){
   button.IsEnabled=available;button.Opacity=available?1:.46;
   ToolTipService.SetShowOnDisabled(button,true);
  }

  public LinkPanel(ShellLink source,Action appearance){
   link=source;Width=790;Height=428;
   At(this,UI.T("Windhawk",21,Theme.Text,true),14,8);
   indicator=At(this,new Ellipse{Width=7,Height=7},146,21);
   status=At(this,UI.T("",15,Theme.Text,true),163,13);status.Width=349;
   detail=At(this,UI.T("",14,Theme.Muted),15,51);
   detail.Width=758;detail.MaxHeight=43;detail.TextWrapping=TextWrapping.Wrap;detail.LineHeight=21;
   pause=At(this,Command("暂停联动","pause",()=>{if(!confirming&&link.Mode!=1&&link.Enabled)link.Pause();},112),528,4);
   pause.ToolTip="停止自动同步，保留当前模组配置";
   sync=At(this,Command("连接并同步","refresh",()=>{if(!confirming&&link.Mode!=1)link.Enable();},128,true),648,4);
   At(this,Line(762),14,101);

   At(this,UI.T("Prism 配色预览",14,Theme.Muted,true),16,122);
   At(this,Sample(),14,153);
   var name=UI.T(Art.Palettes[Theme.Index][0],15,Theme.Text,true);name.MaxWidth=142;
   At(this,UI.Row(name,UI.Gap(UI.Icon(Theme.Dark?"moon":"sun",16,Theme.Muted),13,0,4),
                UI.T(Theme.Dark?"深色":"浅色",13,Theme.Muted)),17,320);
   adjust=At(this,UI.Btn(UI.Row(UI.T("调整",13,Theme.Muted),UI.Icon("right",15,Theme.Muted)),
    "调整材质与外观",appearance,61,34,10),236,313);
   At(this,Line(1,216),324,126);
   At(this,UI.T("联动范围",14,Theme.Muted,true),354,122);
   void item(int index,string icon,string label,string description){
    double y=155+index*33;
    At(this,UI.Icon(icon,20,Theme.Muted),354,y);
    At(this,UI.T(label,14.5),389,y-1);
    var info=UI.T(description,13,Theme.Muted);
    info.Width=217;info.TextAlignment=TextAlignment.Right;At(this,info,555,y);
    if(index<5)At(this,Line(382),390,y+26);
   }
   item(0,"layers","任务栏","系统托盘、按钮与窗口预览");
   item(1,"grid","开始菜单","面板与搜索框");
   item(2,"files","文件资源管理器","导航栏与现代右键菜单");
   item(3,"list","经典右键菜单","“显示更多选项”");
   item(4,"sliders","Windows 设置","侧栏、标题栏与设置项");

   item(5,"bell","通知与快捷设置","快捷操作、二级页、日历与通知");
   At(this,Line(762),14,362);
   footer=At(this,new Canvas{Width=790,Height=59},0,369);
   At(footer,UI.T("联动不会改变 Windows 全局明暗模式或其他应用的外观。",13,Theme.Muted),15,10);
   At(footer,UI.T("“已同步”表示配置读回一致，实际效果以系统界面为准。",13,Theme.Muted),15,32);
   locate=At(footer,Command("选择便携版目录","folder",()=>{if(link.Mode!=1)link.Locate();},157),494,11);
   locate.ToolTip="选择包含 windhawk-cli.exe 的 Windhawk 2.0 便携版目录";
   restore=At(footer,Command("还原备份","recovery",AskRestore,119),656,11);
   question=At(this,new Canvas{Width=790,Height=59,Visibility=Visibility.Collapsed},0,369);
   At(question,UI.T("将六个模组还原至首次备份？",15,Theme.Text,true),15,7);
   At(question,UI.T("这会覆盖之后对这六个模组所做的设置更改。",13,Theme.Muted),15,33);
   cancel=At(question,UI.Label("取消",()=>CancelRestore(),92,38),539,11);
   cancel.ToolTip="取消还原   Esc";
   confirm=At(question,Command("确认还原","recovery",ConfirmRestore,132,true),644,11);
   AutomationProperties.SetHelpText(confirm,"将六个模组恢复到首次备份，覆盖之后的设置更改");
   RefreshStatus();
  }

  void AskRestore(){
   if(!link.CanRestore||link.Mode==1||confirming)return;
   confirming=true;RefreshStatus();cancel.Focus();
  }
  public bool CancelRestore(){
   if(!confirming)return false;
   confirming=false;RefreshStatus();restore.Focus();return true;
  }
  void ConfirmRestore(){
   if(!confirming||!link.CanRestore||link.Mode==1)return;
   confirming=false;RefreshStatus();link.Restore();
  }
  public void RefreshStatus(){
   int state=link.Mode;
   bool busy=state==1;
   if(!link.CanRestore||busy)confirming=false;
   string[] labels={"等待连接","正在同步","已同步","已暂停","同步失败","尚未就绪","已还原"};
   status.Text=string.IsNullOrWhiteSpace(link.Status)?labels[Math.Max(0,Math.Min(6,state))]:link.Status;
   status.ToolTip=status.Text;
   indicator.Fill=state==2?Theme.B(Theme.Accent):state==4||state==5?
      Theme.B(Theme.Hex(Theme.Dark?"FFC383":"A04710")):state==1?Theme.B(Theme.Sky):Theme.Muted;
   detail.Text=string.IsNullOrWhiteSpace(link.Detail)?"连接后，更改 Prism 外观会同步到下列六个模组。":link.Detail;
   detail.ToolTip=detail.Text;
   AutomationProperties.SetName(detail,detail.Text);
   string label=busy?"处理中":!link.Configured?"选择目录":state==7?"备份后同步":state==3?"开始同步":state==4||state==5?"重试同步":state==2?"重新同步":"连接并同步";
   ((TextBlock)((StackPanel)sync.Content).Children[1]).Text=label;
   AutomationProperties.SetName(sync,label);
   sync.ToolTip=!link.Configured?"选择本机 Windhawk 便携版目录，选择后仍需确认":state==7?"备份当前设置，再覆盖单独调整的外观":"检测 Windhawk，并立即同步当前主题";
   pause.Visibility=link.Enabled&&state!=3?Visibility.Visible:Visibility.Collapsed;
   Enable(sync,!busy&&!confirming);Enable(pause,!busy&&!confirming);
   locate.Visibility=link.Configured?Visibility.Visible:Visibility.Collapsed;
   Enable(locate,!busy);Enable(restore,link.CanRestore&&!busy);Enable(adjust,!confirming);
   restore.ToolTip=link.CanRestore?"还原六个模组的首次备份":"尚无可还原的首次备份";
   footer.Visibility=confirming?Visibility.Collapsed:Visibility.Visible;
   question.Visibility=confirming?Visibility.Visible:Visibility.Collapsed;
  }

  // A local theme swatch, independent of the state of Windows and the modules.
  static Canvas Sample(){
   var c=new Canvas{Width=280,Height=150,IsHitTestVisible=false};
   var tone=Theme.Blend(Theme.Base,Theme.Dark?Colors.Black:Colors.White,.34);
   var wash=new LinearGradientBrush(Theme.Blend(tone,Theme.Sea,.34),Theme.Blend(tone,Theme.Sun,.28),28);
   wash.GradientStops.Add(new GradientStop(Theme.Blend(tone,Theme.Sky,.08),.49));
   At(c,new Border{Width=280,Height=150,CornerRadius=new CornerRadius(15),Background=wash,
     BorderBrush=Theme.Rim,BorderThickness=new Thickness(.8)},0,0);
   double r=Math.Min(12,Theme.Radius*.45);
   At(c,new Glass("surface",r){Width=176,Height=96},52,15);
   At(c,new Border{Width=43,Height=94,CornerRadius=new CornerRadius(r,0,0,r),Background=Theme.B(Theme.Sea,.135)},53,16);
   for(int i=0;i<3;i++)At(c,new Ellipse{Width=4,Height=4,Fill=Theme.Muted},61+i*7,24);
   for(int i=0;i<3;i++)At(c,new Border{Width=29-i*3,Height=4,CornerRadius=new CornerRadius(2),
      Background=i==0?Theme.Select:Theme.Line},60,45+i*12);
   At(c,UI.Icon("left",12,Theme.Muted),103,23);
   At(c,UI.Icon("search",13,Theme.Muted),205,22);
   At(c,Line(110),107,40);
   int j=0;
   foreach(var key in new[]{"folder","papers","archive"})At(c,UI.Icon(key,21,Theme.Text),115+36*j++,55);
   At(c,new Glass("dock",16){Width=144,Height=32},68,106);
   At(c,new Glass("thumb",7){Width=22,Height=22},76,111);
   j=0;
   foreach(var key in new[]{"files","grid","search","sliders","trash"})At(c,UI.Icon(key,15,Theme.Text),79.5+26*j++,114.5);
   return c;
  }
 }
}
