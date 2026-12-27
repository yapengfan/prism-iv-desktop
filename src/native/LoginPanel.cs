using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Prism {
 internal sealed class LoginPanel : Canvas {
  readonly LoginShortcut startup;
  readonly ToggleButton auto,quiet;
  readonly RadioButton[] delays=new RadioButton[LoginPlan.Delays.Length];
  readonly TextBlock detail,delayLabel;
  readonly Border options;
  LoginShortcut.Snapshot current;
  LoginPlan plan;
  bool refreshing;
  internal LoginPanel(LoginShortcut source){
   startup=source;
   Width=792;Height=68;
   void place(UIElement c,int x,int y){SetLeft(c,x);SetTop(c,y);Children.Add(c);}
   auto=Toggle("登录时自动启动","LoginAuto",128,"仅影响当前 Windows 账户。关闭后，本次运行不受影响。");
   quiet=Toggle("静默启动","LoginSilent",83,"登录时不显示启动提示，也不打开控制中心。");
   place(auto,6,0);place(quiet,227,0);
   delayLabel=UI.T("延迟加载",14,Theme.Text,true);place(new Border{Height=40,Child=delayLabel},454,0);
   var segments=UI.Row();
   for(int i=0;i<delays.Length;i++){
    int seconds=LoginPlan.Delays[i];
    string text=seconds==0?"立即":seconds+" 秒";
    string label=seconds==0?"立即加载":"延迟 "+seconds+" 秒加载";
    var b=delays[i]=new RadioButton{GroupName="LoginDelay",Width=56,Height=32,
     Template=UI.ButtonTemplate(10,typeof(RadioButton)),ToolTip=label,
     HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
     Content=UI.T(text,14),Cursor=Cursors.Hand};
    AutomationProperties.SetName(b,label);AutomationProperties.SetAutomationId(b,"LoginDelay"+seconds);
    b.Checked+=(o,e)=>{if(!refreshing&&current.Mode==LoginShortcut.State.On)Apply(new LoginPlan(seconds,plan.Silent));};
    b.MouseEnter+=(o,e)=>{if(b.IsChecked!=true)b.Background=Theme.Hover;};
    b.MouseLeave+=(o,e)=>{if(b.IsChecked!=true)b.Background=Brushes.Transparent;};
    b.PreviewKeyDown+=(o,e)=>{
     int step=e.Key==Key.Right||e.Key==Key.Down?1:e.Key==Key.Left||e.Key==Key.Up?-1:0;
     if(step==0)return;
     e.Handled=true;
     var next=delays[(Array.IndexOf(delays,b)+step+delays.Length)%delays.Length];
     next.Focus();next.IsChecked=true;
    };
    segments.Children.Add(b);
   }
   options=new Border{CornerRadius=new CornerRadius(13),Padding=new Thickness(3),Background=Theme.Hover,Child=segments};
   place(options,546,1);
   detail=UI.T("",13,Theme.Muted);detail.Width=760;
   AutomationProperties.SetLiveSetting(detail,AutomationLiveSetting.Polite);
   place(detail,16,43);
   Reload();
  }
  ToggleButton Toggle(string label,string id,double labelWidth,string help){
   var b=new ToggleButton{Width=labelWidth+59,Height=40,Background=Brushes.Transparent,
     BorderThickness=new Thickness(0),BorderBrush=Brushes.Transparent,Template=UI.ButtonTemplate(11,typeof(ToggleButton)),
     HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
     Tag=label,Cursor=Cursors.Hand,ToolTip=help};
   AutomationProperties.SetName(b,label);AutomationProperties.SetAutomationId(b,id);AutomationProperties.SetHelpText(b,help);
   ToolTipService.SetShowOnDisabled(b,true);
   b.MouseEnter+=(o,e)=>b.Background=Theme.Hover;
   b.MouseLeave+=(o,e)=>b.Background=Brushes.Transparent;
   b.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Enter){e.Handled=true;if(!e.IsRepeat)b.IsChecked=b.IsChecked!=true;}};
   b.Checked+=Changed;b.Unchecked+=Changed;
   return b;
  }
  void Changed(object sender,RoutedEventArgs args){
   if(refreshing||current==null)return;
   if(sender==auto)Apply(auto.IsChecked==true?plan:null);
   else if(current.Mode==LoginShortcut.State.On)Apply(new LoginPlan(plan.Seconds,quiet.IsChecked==true));
  }
  internal void Reload(){
   var observed=startup?.Read()??current??new LoginShortcut.Snapshot(LoginShortcut.State.Off);
   if(current!=null&&current.Same(observed))return;
   current=observed;plan=current.Plan??new LoginPlan(Theme.LoginDelay,Theme.LoginQuiet);
   Paint(false,false);
  }
  void Apply(LoginPlan desired){
   var old=current;
   var previous=plan;
   bool failed=false,changedOutside=false;
   try{
    current=startup==null?new LoginShortcut.Snapshot(desired==null?LoginShortcut.State.Off:LoginShortcut.State.On,desired)
                         :startup.Save(current,desired);
    plan=current.Plan??previous;
    if(startup!=null&&(Theme.LoginDelay!=plan.Seconds||Theme.LoginQuiet!=plan.Silent)){
     Theme.LoginDelay=plan.Seconds;Theme.LoginQuiet=plan.Silent;
     Theme.Save();
    }
   }catch(Exception){
    failed=true;
    current=startup?.Read()??old;changedOutside=!current.Same(old);plan=current.Plan??previous;
   }
   Paint(!failed&&old.Mode!=current.Mode,!failed&&previous.Silent!=plan.Silent,failed,changedOutside);
  }
  void Paint(bool slide,bool slideQuiet,bool failed=false,bool changedOutside=false){
   refreshing=true;
   try{
    bool enabled=current.Mode==LoginShortcut.State.On;
    void show(ToggleButton button,bool on,bool active,bool animate){
     button.IsEnabled=active;button.Opacity=active?1:.54;
     button.IsChecked=on;
     var name=UI.T((string)button.Tag,14,Theme.Text,true);name.Width=button.Width-59;
     button.Content=UI.Row(name,Glass.Switch(on,animate));
    }
    show(auto,enabled,current.Writable,slide);show(quiet,plan.Silent,enabled,slideQuiet);
    options.Opacity=delayLabel.Opacity=enabled?1:.54;
    for(int i=0;i<delays.Length;i++){
     bool chosen=LoginPlan.Delays[i]==plan.Seconds;
     var b=delays[i];b.IsEnabled=enabled;b.IsChecked=chosen;b.IsTabStop=chosen;
     b.BorderThickness=new Thickness(chosen?.85:0);
     b.BorderBrush=chosen?Theme.Rim:Brushes.Transparent;
     b.Background=chosen?Theme.Select:Brushes.Transparent;
     ((TextBlock)b.Content).FontWeight=chosen?FontWeights.SemiBold:FontWeights.Normal;
    }
    string timing=plan.Seconds==0?"立即加载":"等待 "+plan.Seconds+" 秒";
    var message=enabled?"自动启动时"+timing+(plan.Silent?"，不显示启动提示。":"，显示启动提示。")+"手动打开无需等待。"
                       :"登录后不会自动打开 Prism。此设置仅对当前账户生效。";
    switch(current.Mode){
     case LoginShortcut.State.Disabled: message="Windows 已禁用此启动项。请在「设置 → 应用 → 启动」中启用 Prism IV Desktop。";break;
     case LoginShortcut.State.Conflict: message="已有同名启动项，已保留原文件。请检查启动文件夹中的 Prism IV Desktop 快捷方式。";break;
     case LoginShortcut.State.Unavailable: message="无法读取当前账户的启动文件夹。请检查访问权限。";break;
     default:
      if(failed)message=changedOutside?"启动项已在别处更改。已显示最新设置，请重新选择。":
                                      "未能保存更改。请检查启动文件夹的权限后重试。";
      break;
    }
    detail.Text=message;detail.ToolTip=message;
    detail.Foreground=current.Writable&&!failed?Theme.Muted:Theme.B(Theme.Hex(Theme.Dark?"FFC383":"95440E"));
   }finally{refreshing=false;}
  }
 }
}
