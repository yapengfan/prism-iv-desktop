using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Prism {
 internal sealed partial class Host {
  internal void ShowPresets(Board owner){
   if(exiting||recovery!=null||owner==null||!owner.IsVisible)return;
   if(presets!=null){presets.Activate();return;}
   bool Commit(DesktopPreset choice){
    if(smoke||exiting||recovery!=null||Link.Busy||browser?.Working==true)return false;
    return choice.Save(true);
   }
   if(Link.Busy||browser?.Working==true){Message("请等待文件操作和主题同步完成。");return;}
   bool previous=Theme.ReplaceBar;
   var dialog=new FirstRun(smoke,null,Commit,true,Link.Enabled){
    Owner=owner,WindowStartupLocation=WindowStartupLocation.CenterOwner
   };
   presets=dialog;
   try{dialog.ShowDialog();}finally{presets=null;}
   if(!dialog.Accepted||exiting)return;
   if(previous!=Theme.ReplaceBar)SwitchBar(Theme.ReplaceBar,false);
   if(paused)Pause();
   Apply(false);
   if(Link.Enabled)Link.PaletteChanged();
   OpenBoard(dialog.Choice.Mode==PresetMode.Complete?Board.PresetsTab:4);
  }
 }

 internal sealed partial class Board {
  TextBlock guideStatus;
  void RefreshGuideStatus(){
   if(guideStatus==null)return;
   guideStatus.Text=host.Link.Configured||host.Link.NeedsRecovery
    ?host.Link.Status+"。在「系统联动」中管理同步和备份。"
    :"需要单独准备 Windhawk 和六个模组。确认同步前不会修改系统面板。";
  }

  // These are the real controls. Merely showing this page never writes a
  // startup shortcut, switches a file association or requests a sync.
  FrameworkElement PresetPanel(){
   var c=new Canvas{Width=790,Height=428};
   void Put(UIElement el,double x,double y){Canvas.SetLeft(el,x);Canvas.SetTop(el,y);c.Children.Add(el);}
   void Rule(double y){Put(new Border{Height=1,Width=760,Background=Theme.Line},15,y);}
   void Heading(double y,string icon,string title){
    Put(UI.Icon(icon,21,Theme.B(Theme.Accent)),16,y);
    Put(UI.T(title,16,Theme.Text,true),49,y-1);
   }
   Button Action(string id,string label,Action click,int x,int y,int width,bool selected=false){
    var b=UI.Label(label,click,width,38,selected);
    AutomationProperties.SetAutomationId(b,id);Put(b,x,y);return b;
   }

   Put(UI.T("完整桌面设置",21,Theme.Text,true),15,6);
   string palette=Art.Palettes[Theme.Index][0]+(Theme.Dark?"深色":"浅色");
   string bar=Theme.ReplaceBar?"Prism Dock "+Theme.Scale+"%":"Windows 任务栏";
   Put(UI.T(palette+"   ·   "+bar+"     以下设置均可跳过，随时回来调整。",14,Theme.Muted),16,44);
   Action("ChangePreset","切换预设",()=>host.ShowPresets(this),640,12,134,true);
   Rule(81);

   Heading(103,"files","文件管理器");
   bool legacy=host.LegacyFiles;
   string note=legacy?"检测到此副本的旧版文件夹关联。":"Prism 文件独立运行。双击文件夹和 Win+E 沿用系统设置。";
   Put(UI.T(note,13,Theme.Muted),49,139);
   if(legacy)Action("RestoreLegacyFiles","恢复系统入口",host.RestoreFiles,445,111,150);
   Action("GuideFiles","打开 Prism 文件",host.Files,610,111,164);
   Rule(181);

   Heading(201,"power","登录启动");
   login=new LoginPanel(loginSource??(host.IsPreview?null:LoginShortcut.Current()));
   Put(login,-1,235);
   Rule(319);

   Heading(343,"layers","系统联动");
   guideStatus=UI.T("",13,Theme.Muted);guideStatus.Width=553;
   guideStatus.TextWrapping=TextWrapping.Wrap;guideStatus.MaxHeight=42;
   AutomationProperties.SetLiveSetting(guideStatus,AutomationLiveSetting.Polite);
   Put(guideStatus,49,379);RefreshGuideStatus();
   Action("GuideSync","设置系统联动",()=>ShowTab(3),622,353,152);
   return c;
  }
 }
}
