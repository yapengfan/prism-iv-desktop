using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Prism {
 // The preview and test harness can supply a complete in-memory plan. Nothing
 // in the constructor changes the user's desktop, even on the recovery route.
 internal sealed class RecoveryPlan {
  internal sealed class Step {
   public readonly string Icon,Title,Note;
   public readonly Func<Task> Apply;
   public Step(string icon,string title,string note,Func<Task> apply){
    Icon=icon;Title=title;Note=note;Apply=apply;
   }
  }
  internal readonly Step[] Steps;
  internal readonly Action Before;
  internal bool External,Keep;
  internal Action KeepInstead;
  readonly HashSet<int> done=new HashSet<int>();
  internal RecoveryPlan(Action before,params Step[] steps){Before=before;Steps=steps;}
  internal static RecoveryPlan ForUser(ShellLink link,Action pause){
   return Create(link,pause,LoginShortcut.Current(),()=>FolderDefault.Current.Owned,()=>FolderDefault.Change(false));
  }
  internal static RecoveryPlan Create(ShellLink link,Action pause,LoginShortcut startup,
      Func<bool> ownsFolders,Func<string> restoreFolders){
   var old=startup.Read();
   bool login=old.Plan!=null;
   bool? folders;
   try{folders=ownsFolders();}catch{folders=null;}
   bool external=link.NeedsRecovery;
   var result=new RecoveryPlan(pause,
     new Step("desktop","任务栏与窗口","交还任务栏和窗口边缘，停用 Win+E",()=>{
      Theme.ReplaceBar=false;Theme.WinE=false;Theme.DesktopOutline=false;
      Theme.OuterEdges=0;Theme.Configured=false;
      if(File.Exists(Theme.SettingsPath)){
       Theme.CanSave=true;Theme.Save();
       if(!Theme.CanSave)throw new IOException("无法保存设置，请检查目录写权限。");
      }
      return Task.CompletedTask;
     }),
     new Step("power","登录启动",login?"移除此版本的登录启动项":
       old.Mode==LoginShortcut.State.Conflict?"保留其他程序或目录的同名启动项":
       old.Mode==LoginShortcut.State.Unavailable?"启动目录不可用，将再次检查":"此版本未设置登录启动",()=>{
      startup.RemoveOwned(old);return Task.CompletedTask;
     }),
     new Step("files","文件夹入口",folders==null?"无法读取文件夹入口，将再次检查":folders.Value?"还原此副本接管的打开和浏览操作":"此副本未接管文件夹",()=>{
      if(folders==true){
       var message=restoreFolders();
       if(message!=null)throw new IOException(message);
      }
      if(ownsFolders())throw new IOException("文件夹入口已发生变化，请重新检查。");
      return Task.CompletedTask;
     }),
     new Step("layers","Windhawk",link.RecoveryNote,async ()=>{
      if(link.NeedsRecovery!=external)throw new IOException("联动状态已更改，请重新检查。");
      if(external)await link.Recover();
     }));
   result.External=external;
   if(link.CanKeep)result.KeepInstead=link.StopAndKeep;
   return result;
  }
  internal async Task<int> Execute(Action<int,string,string> report){
   Before?.Invoke();
   int failed=0;
   for(int i=0;i<Steps.Length;i++){
    if(done.Contains(i))continue;
    report(i,"正在处理",null);
    try{
     if(i==Steps.Length-1&&Keep&&KeepInstead!=null)KeepInstead();
     else await Steps[i].Apply();
     done.Add(i);report(i,"已完成",null);
    }
    catch(Exception e){failed++;report(i,"未完成",e.Message);}
   }
   return failed;
  }
 }

 internal sealed class RecoveryWindow : SetupSheet {
  readonly RecoveryPlan plan;
  readonly TextBlock[] values;
  readonly TextBlock summary;
  readonly Button cancel,commit;
  readonly TextBlock detail;
  Button keep,restore;
  internal bool Working {get;private set;}
  internal bool Completed {get;private set;}
  internal RecoveryWindow(RecoveryPlan operations):base("Prism IV Desktop · 恢复 Windows"){
   plan=operations;
   Header("恢复与退出");
   Text("恢复 Windows",36,72,25,Theme.Text,true);
   detail=Text(plan.External?"按首次备份还原六个模组，会覆盖之后对它们的手动更改。":
     "仅处理此副本启用的功能。个人文件、偏好与备份将保留。",36,112,14,Theme.Muted);
   AutomationProperties.SetLiveSetting(detail,AutomationLiveSetting.Polite);
   values=new TextBlock[plan.Steps.Length];
   for(int i=0;i<plan.Steps.Length;i++){
    var step=plan.Steps[i];
    double y=160+46*i;
    At(UI.Icon(step.Icon,19,Theme.Muted),39,y);
    Text(step.Title,72,y-1,14,Theme.Text,true);
    if(i==plan.Steps.Length-1&&plan.KeepInstead!=null){
     restore=At(UI.Btn(UI.T("还原首次备份"),"还原首次备份",()=>Choose(false),125,33,11,false),211,y-7);
     keep=At(UI.Btn(UI.T("保留当前效果"),"保留当前效果",()=>Choose(true),125,33,11,false),343,y-7);
     AutomationProperties.SetAutomationId(restore,"RevertModules");
     AutomationProperties.SetAutomationId(keep,"KeepModules");
     Choose(false);
    }else Text(step.Note,221,y,13,Theme.Muted);
    values[i]=Text("待确认",580,y,13,Theme.Muted);
    values[i].Width=78;values[i].TextAlignment=TextAlignment.Right;
    if(i>0)At(new Border{Height=1,Width=W-75,Background=Theme.Line},39,y-14);
   }
   Divider();
   summary=Text("完成后退出 Prism。",36,384,13,Theme.Muted);
   summary.Width=360;summary.MaxHeight=45;summary.TextWrapping=TextWrapping.Wrap;
   AutomationProperties.SetLiveSetting(summary,AutomationLiveSetting.Polite);
   cancel=ActionButton("CancelRecovery","取消",Close,412,81);
   commit=ActionButton("ConfirmRecovery","恢复并退出",Run,504,156,true);
   Loaded+=(s,e)=>cancel.Focus();
   Closing+=(s,e)=>{if(Working)e.Cancel=true;};
  }
  void Choose(bool keepChanges){
   if(Working)return;
   plan.Keep=keepChanges;
   detail.Text=keepChanges?"关闭自动联动，保留六个模组的当前配置和首次备份。":
     "按首次备份还原六个模组，会覆盖之后对它们的手动更改。";
   void Select(Button b,bool selected){
    b.Background=selected?Theme.Select:Brushes.Transparent;
    b.BorderBrush=selected?Theme.Rim:Brushes.Transparent;
    b.BorderThickness=new Thickness(selected?.85:0);
    AutomationProperties.SetItemStatus(b,selected?"已选中":"未选中");
   }
   Select(restore,!keepChanges);Select(keep,keepChanges);
  }
  async void Run(){
   if(Working)return;
   if(Completed){Close();return;}
   Working=true;
   if(restore!=null)restore.IsEnabled=keep.IsEnabled=false;
   cancel.IsEnabled=commit.IsEnabled=false;
   summary.Text="正在还原，请保留程序目录。";
   string first=null;
   try{
    var failures=await plan.Execute((i,state,error)=>{
     values[i].Text=state;values[i].ToolTip=error;
     values[i].Foreground=error==null?Theme.Text:Theme.B(Theme.Hex(Theme.Dark?"FFC383":"95440E"));
     if(error!=null&&first==null)first=error;
    });
    if(failures==0){
     Completed=true;summary.Text="已完成。";Working=false;Close();return;
    }
   }catch(Exception error){first=error.Message;}
   finally{Working=false;}
   summary.Text="请保留备份。"+first;
   summary.ToolTip=summary.Text;
   Canvas.SetTop(summary,370);
   commit.Content=UI.T("重新尝试",14,Theme.Text,true);
   AutomationProperties.SetName(commit,"重新尝试");
   cancel.Content=UI.T("关闭");
   AutomationProperties.SetName(cancel,"关闭");
   cancel.IsEnabled=commit.IsEnabled=true;
  }
 }
}
