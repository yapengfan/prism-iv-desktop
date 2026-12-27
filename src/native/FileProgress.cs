using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Prism {
 // The Shell reports work units, not byte counts. It retains its own cancel,
 // conflict and permission UI. No item names are extracted from COM callbacks.
 [ComVisible(true),Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 public interface IPrismProgress {
  void StartOperations();void FinishOperations(int result);
  void PreRenameItem(uint flags,IntPtr item,IntPtr name);
  void PostRenameItem(uint flags,IntPtr item,IntPtr name,int result,IntPtr after);
  void PreMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name);
  void PostMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int result,IntPtr after);
  void PreCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name);
  void PostCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int result,IntPtr after);
  void PreDeleteItem(uint flags,IntPtr item);
  void PostDeleteItem(uint flags,IntPtr item,int result,IntPtr after);
  void PreNewItem(uint flags,IntPtr folder,IntPtr name);
  void PostNewItem(uint flags,IntPtr folder,IntPtr name,IntPtr template,uint attr,int result,IntPtr after);
  void UpdateProgress(uint total,uint done);
  void ResetTimer();void PauseTimer();void ResumeTimer();
 }
 [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
 public sealed class FileProgress:IPrismProgress {
  internal FileUndo Reversal;
  internal readonly string Verb;
  internal volatile int Percent=-1;
  internal volatile bool Paused;
  internal FileProgress(string verb){Verb=verb;}
  public void StartOperations(){}public void FinishOperations(int result){}
  public void PreRenameItem(uint flags,IntPtr item,IntPtr name){}
  public void PostRenameItem(uint flags,IntPtr item,IntPtr name,int result,IntPtr after){}
  public void PreMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name){}
  public void PostMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int result,IntPtr after){}
  public void PreCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name){}
  public void PostCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int result,IntPtr after){}
  public void PreDeleteItem(uint flags,IntPtr item){}
  public void PostDeleteItem(uint flags,IntPtr item,int result,IntPtr after){}
  public void PreNewItem(uint flags,IntPtr folder,IntPtr name){}
  public void PostNewItem(uint flags,IntPtr folder,IntPtr name,IntPtr template,uint attr,int result,IntPtr after){}
  public void UpdateProgress(uint total,uint done){if(total>0)Percent=(int)Math.Min(99,100d*done/total);}
  public void ResetTimer(){Paused=false;}public void PauseTimer(){Paused=true;}public void ResumeTimer(){Paused=false;}
 }
 internal sealed partial class Browser {
  FileProgress workProgress;
  FileUndo undo;
  Button undoButton;
  readonly DispatcherTimer progressPulse=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(160)};
  string outcome;
  long outcomeUntil;
  void ShowProgress(){
   if(ended||status==null)return;
   if(workProgress!=null){
    var p=workProgress;var percent=p.Percent;
    status.Text=(p.Paused?"已暂停 · ":"正在")+p.Verb+(percent>=0?"  "+percent+"%":"…");
   }else if(outcome!=null){
    if(DateTime.UtcNow.Ticks<outcomeUntil)status.Text=outcome;
    else{outcome=null;progressPulse.Stop();Status();}
   }
   if(undoButton!=null)undoButton.Visibility=undo!=null&&workProgress==null&&DirectoryView?Visibility.Visible:Visibility.Collapsed;
  }
  internal void BeginWork(FileProgress job){
   outcome=null;undo=null;workProgress=job;ShowProgress();progressPulse.Start();
  }
  internal void EndWork(FileProgress job,bool complete,bool failed){
   if(ended||job!=workProgress)return;
   workProgress=null;undo=complete?job.Reversal:null;
   outcome=failed?"未全部完成":!complete?"操作已取消":job.Verb+"已结束";
   outcomeUntil=DateTime.UtcNow.AddSeconds(2.8).Ticks;
   ShowProgress();
  }
  void RevertLast(){
   var plan=undo;if(plan==null||Working||!DirectoryView)return;
   if(!FilePrompt.Show(this,"撤销"+plan.Verb,"将以下项目恢复到原位置？\n\n"+plan.To+"\n\n"+plan.From+
    "\n\n若项目已变化或原位置被占用，将保留现状。","撤销"+plan.Verb))return;
   if(undo==plan&&!Working)FileActions.Revert(this,plan,Reload);
  }
 }
}