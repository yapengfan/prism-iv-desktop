using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Prism {
 internal sealed partial class Browser {
  sealed class Matches {
   public List<Entry> Entries=new List<Entry>();
   public RowOrder Order;
   public int Skipped;
   public bool Limit;
   public string Suffix=>Limit?" · 已达搜索上限":Skipped>0?" · 跳过 "+Skipped+" 个位置":"";
  }
  CancellationTokenSource deepRead;
  Matches matches;
  bool Deep=>DirectoryView&&tab.Subfolders&&tab.Query.Length!=0;
  static bool SkipBranch(FileAttributes flags)=>
    (flags&(FileAttributes.System|FileAttributes.ReparsePoint|FileAttributes.Offline))!=0;
  // Breadth first, names only. Don't descend into junctions, cloud placeholders
  // or OS directories. No content indexing and no persistent search history.
  static Matches ScanTree(string path,string term,bool show,CancellationToken token){
   var results=new Matches();
   var queue=new Queue<string>();queue.Enqueue(path);
   int inspected=0,dirs=0;
   var today=DateTime.Today;
   while(queue.Count!=0){
    token.ThrowIfCancellationRequested();
    if(++dirs>25000){results.Limit=true;break;}
    var dir=queue.Dequeue();
    try{
     foreach(var item in new DirectoryInfo(dir).EnumerateFileSystemInfos()){
      token.ThrowIfCancellationRequested();
      if(++inspected>350000){results.Limit=true;return results;}
      try{
       var flags=item.Attributes;
       if((flags&FileAttributes.System)!=0||(!show&&(flags&FileAttributes.Hidden)!=0))continue;
       bool folder=(flags&FileAttributes.Directory)!=0;
       if(folder){
        if(SkipBranch(flags))results.Skipped++;
        else if(queue.Count<25000)queue.Enqueue(item.FullName);
        else results.Limit=true;
       }
       if(item.Name.IndexOf(term,StringComparison.CurrentCultureIgnoreCase)<0)continue;
       var entry=DiskEntry(item,folder,today);
       entry.Source=dir.Length>path.Length?dir.Substring(path.Length).TrimStart('\\'):"当前位置";
       results.Entries.Add(entry);
       if(results.Entries.Count>=5000){results.Limit=true;return results;}
      }catch(Exception ex)when(Unreadable(ex)){results.Skipped++;}
     }
    }catch(Exception ex)when(Unreadable(ex)){results.Skipped++;}
   }
   return results;
  }
  static bool Unreadable(Exception e)=>e is IOException||e is UnauthorizedAccessException||
    e is System.Security.SecurityException||e is NotSupportedException;
  static Entry DiskEntry(FileSystemInfo e,bool folder,DateTime today){
   var stamp=e.LastWriteTime;
   return new Entry{Name=e.Name,Location=e.FullName,Folder=folder,Modified=stamp,
    Bytes=folder?0:((FileInfo)e).Length,FromDisk=true,Today=stamp.Date==today};
  }
  void CancelSearch(){
   if(ordering?.Search==true)CancelOrder();
   deepRead?.Cancel();deepRead?.Dispose();deepRead=null;matches=null;
  }
  void ToggleScope(){
   if(!DirectoryView)return;
   tab.Subfolders=!tab.Subfolders;
   tab.Offset=0;tab.Chosen.Clear();filterDelay.Stop();
   Edit(InputMode.Filter);if(input!=null)input.CaretIndex=input.Text.Length;
   ApplyQuery();
  }
  async void ApplyQuery(bool focusFirst=false){
   if(ended)return;
   CancelSearch();
   if(current==null&&!Home&&contents.Count==0&&!loading){Reload();return;}
   if(!Deep||loading||failure!=""){Populate();return;}
   string path=current,q=tab.Query;bool show=hidden;
   deepRead=new CancellationTokenSource();
   var token=deepRead.Token;
   Populate();
   Matches next;
   var order=new RowOrder(tab);
   try{next=await Task.Run(()=>{
     var found=ScanTree(path,q,show,token);
     order.Prepare(found.Entries,token);
     return found;
   },token);}
   catch(OperationCanceledException){return;}
   catch(Exception){next=new Matches{Skipped=1};}
   if(token.IsCancellationRequested||ended||!Deep||q!=tab.Query||path!=current)return;
   matches=next;next.Order=order;deepRead.Dispose();deepRead=null;
   Populate();if(focusFirst&&visible.Count>0){Choose(0,System.Windows.Input.ModifierKeys.None);Reveal();}
  }
  Button ScopeButton(){
   string label=tab.Subfolders?"含子文件夹":"当前文件夹";
   var b=UI.Label(label,ToggleScope,94,27,tab.Subfolders);
   b.ToolTip=tab.Subfolders?"切换为仅搜索当前文件夹":"搜索所有子文件夹";
   AutomationProperties.SetHelpText(b,(string)b.ToolTip);
   return b;
  }
  async void OpenAddress(string path){
   var source=tab;var edit=input;
   if(!Normalize(ref path))return;
   bool isFile=path!=null&&path!=FileRoute.Access&&path!=RecycleStore.Location&&await Task.Run(()=>File.Exists(path));
   if(ended||tab!=source||input!=edit)return;
   if(isFile)ShowParent(path);else NavigateTo(path);
  }
  internal void RevealFile(string path){
   if(!ended&&DirectoryView&&String.Equals(Path.GetDirectoryName(path),current,StringComparison.OrdinalIgnoreCase))
    SelectAfterLoad(path);
  }
  internal bool ShowsFile(string path)=>IsVisible&&!ended&&!loading&&failure==""&&cursor>=0&&cursor<visible.Count&&
    String.Equals(visible[cursor].Location,path,StringComparison.OrdinalIgnoreCase)&&tab.Chosen.Contains(visible[cursor].Location);
  void ShowParent(string path){
   if(string.IsNullOrEmpty(path))return;
   string folder=Path.GetDirectoryName(path);
   if(folder==null)return;
   NavigateTo(folder);SelectAfterLoad(path);
  }
  void ShowLocation(Entry item,Grid row){
   if(item.Source==null)return;
   var path=Label(item.Source,11,true);
   path.TextAlignment=TextAlignment.Center;path.ToolTip=item.Location;
   At(row,UI.Gap(path,5,0,5),0,2);
  }
 }
}