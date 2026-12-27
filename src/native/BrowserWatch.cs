using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Prism {
 internal sealed partial class Browser {
  // Buffer identities, not an unbounded stream of individual writes. A
  // watcher error, ambiguous path or large burst forces a full enumeration.
  sealed class ChangeSet {
   public readonly HashSet<string> Paths=new HashSet<string>(StringComparer.Ordinal);
   public readonly List<KeyValuePair<string,string>> Renames=new List<KeyValuePair<string,string>>();
   public bool Full;
   public void Add(string path){
    if(Full)return;
    if(string.IsNullOrEmpty(path)||Paths.Add(path)&&Paths.Count>64){Full=true;Paths.Clear();}
   }
   public void Rename(string from,string to){
    Add(from);Add(to);
    if(Renames.Count<512&&!string.IsNullOrEmpty(from)&&!string.IsNullOrEmpty(to))
      Renames.Add(new KeyValuePair<string,string>(from,to));
   }
   public void Prepend(ChangeSet earlier){
    Full|=earlier.Full;
    foreach(var p in earlier.Paths)Add(p);
    Renames.InsertRange(0,earlier.Renames);
    if(Renames.Count>512)Renames.RemoveRange(512,Renames.Count-512);
   }
  }
  // Only watch one local, foreground directory. The signal and the batch
  // handoff share a lock, so a write during refresh cannot be lost.
  sealed class ViewWatch:IDisposable {
   internal readonly FileSystemWatcher Source;
   readonly Action<ViewWatch> onChange;
   readonly object gate=new object();
   readonly CancellationTokenSource life=new CancellationTokenSource();
   public CancellationToken Token=>life.Token;
   ChangeSet pending;
   bool disposed;
   // Dispatcher-only. A slow result for a previous tab cannot block this one.
   public bool Busy,NeedsScan;
   public ViewWatch(string path,Action<ViewWatch> change){
    onChange=change;Source=new FileSystemWatcher(path){
     NotifyFilter=NotifyFilters.DirectoryName|NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size|NotifyFilters.Attributes,
     IncludeSubdirectories=false
    };
    Source.Created+=Changed;Source.Deleted+=Changed;Source.Changed+=Changed;
    Source.Renamed+=Changed;
    Source.Error+=(s,e)=>Changed(s,null);
    try{Source.EnableRaisingEvents=true;}catch{Dispose();throw;}
   }
   public ChangeSet Take(){
    lock(gate){var batch=pending;pending=null;return batch??new ChangeSet{Full=true};}
   }
   public void Return(ChangeSet batch){
    lock(gate){
     if(pending==null)pending=batch;
     else pending.Prepend(batch);
    }
   }
   void Changed(object sender,FileSystemEventArgs e){
    bool notify;
    lock(gate){
     if(disposed)return;
     notify=pending==null;
     if(notify)pending=new ChangeSet();
     if(e==null)pending.Full=true;
     else if(e is RenamedEventArgs r)pending.Rename(r.OldFullPath,r.FullPath);
     else pending.Add(e.FullPath);
    }
    if(notify)onChange(this);
   }
   public void Dispose(){
    lock(gate){if(disposed)return;disposed=true;pending=null;}
    life.Cancel();life.Dispose();Source.Dispose();
   }
  }
  readonly DispatcherTimer refreshDelay=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(325)};
  ViewWatch watcher;
  bool dirty;
  bool refreshing=>watcher!=null&&watcher.Busy;
  void WatchVisibility(){
   if(WindowState==WindowState.Minimized||preview!=null){refreshDelay.Stop();return;}
   if(!ended&&watcher!=null&&dirty){
    int interval=Theme.Quiet||Deep||contents.Count>3000?1150:325;
    refreshDelay.Interval=TimeSpan.FromMilliseconds(interval);refreshDelay.Start();
   }
  }
  void StopWatch(){
   dirty=false;refreshDelay.Stop();watcher?.Dispose();watcher=null;
  }
  void ListenForChanges(){
   if(!DirectoryView||ended||current.StartsWith(@"\\")||watcher!=null)return;
   try{
    if(new DriveInfo(Path.GetPathRoot(current)).DriveType!=DriveType.Fixed)return;
    watcher=new ViewWatch(current,source=>{
     if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(()=>{
      if(!ended&&watcher==source){dirty=true;WatchVisibility();}
     }),DispatcherPriority.Background);
    });
   }catch(Exception){/* F5 always remains available for unsupported volumes. */}
  }
  // A literal, single-leaf enumeration supplies the same metadata as F5,
  // without opening file contents, inspecting links or resolving a shortcut.
  static Dictionary<string,Entry> ReadDelta(string dir,ChangeSet batch,bool show,CancellationToken token){
   var entries=new Dictionary<string,Entry>(StringComparer.Ordinal);
   var root=new DirectoryInfo(dir);
   string parent=root.FullName.TrimEnd('\\');
   var today=DateTime.Today;
   foreach(string path in batch.Paths){
    token.ThrowIfCancellationRequested();
    string name=Path.GetFileName(path);
    if(string.IsNullOrEmpty(name)||name=="."||name==".."||name.IndexOf('~')>=0||
       name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.EndsWith(".")||name.EndsWith(" ")||
       !string.Equals(Path.GetDirectoryName(path)?.TrimEnd('\\'),parent,StringComparison.Ordinal))return null;
    Entry next=null;
    foreach(var info in root.EnumerateFileSystemInfos(name,SearchOption.TopDirectoryOnly)){
     if(info.FullName!=path||info.Name!=name)return null; // e.g. case-only rename or alternate name
     var flags=info.Attributes;
     if((flags&FileAttributes.System)==0&&(show||(flags&FileAttributes.Hidden)==0))
       next=DiskEntry(info,(flags&FileAttributes.Directory)!=0,today);
    }
    entries.Add(path,next);
   }
   return entries;
  }
  void MergeDelta(Dictionary<string,Entry> changed){
   // All WPF handlers retain immutable Entry references. Replace only entries
   // which changed, keeping the rest in the exact displayed sort order.
   contents.RemoveAll(e=>changed.ContainsKey(e.Location));
   if(sorted==null||!sorted.Applies(contents,tab)){
    sorted=new RowOrder(tab);
    contents.AddRange(changed.Values.Where(x=>x!=null));sorted.Prepare(contents);
   }else{
    foreach(var row in changed.Values){
     if(row==null)continue;
     int index=contents.BinarySearch(row,sorted);
     if(index<0)contents.Insert(~index,row);
     else contents[index]=row;
    }
   }
  }
  bool WatchBlocked=>loading||ordering!=null||press!=null||hoverFolder!=null||internalDrag||preview!=null||Working||
    WindowState==WindowState.Minimized||filterDelay.IsEnabled||deepRead!=null||!IsEnabled;
  async void RefreshChanges(){
   if(ended||watcher==null){refreshDelay.Stop();return;}
   if(refreshing||WatchBlocked){
    if(WindowState==WindowState.Minimized||preview!=null)refreshDelay.Stop();
    else refreshDelay.Interval=TimeSpan.FromMilliseconds(850);
    return;
   }
   refreshDelay.Stop();dirty=false;
   var source=watcher;source.Busy=true;
   var batch=source.Take();string dir=current;bool show=hidden;
   var token=source.Token;
   bool partial=!source.NeedsScan&&!Deep&&!batch.Full&&failure==""&&batch.Paths.Count>0&&batch.Paths.Count<=Math.Max(4,contents.Count/16);
   var order=new RowOrder(tab);
   try{
    Dictionary<string,Entry> delta=null;
    var data=await Task.Run(()=>{
     if(partial){
      try{delta=ReadDelta(dir,batch,show,token);}
      catch(Exception ex)when(Unreadable(ex)||ex is ArgumentException){delta=null;}
      if(delta!=null)return null;
     }
     return order.Prepare(ReadDirectory(dir,token,show),token);
    },token);
    if(ended||token.IsCancellationRequested||source!=watcher||dir!=current)return;
    if(WatchBlocked){
     source.Return(batch);dirty=true;WatchVisibility();return;
    }
    int firstVisible=(int)(scroller.VerticalOffset/RowHeight)*tileColumns;
    string top=firstVisible>=0&&firstVisible<visible.Count?visible[firstVisible].Location:null;
    double y=scroller.VerticalOffset;
    foreach(var pair in batch.Renames){
     if(tab.Chosen.Remove(pair.Key))tab.Chosen.Add(pair.Value);
     if(top==pair.Key)top=pair.Value;
    }
    if(delta==null||inspected!=null&&delta.ContainsKey(inspected))inspected=null;
    tab.Offset=y;failure="";
    if(delta!=null)MergeDelta(delta);
    else{contents=data;sorted=order;source.NeedsScan=false;}
    if(Deep){ApplyQuery();return;}
    Populate();
    int index=top==null?-1:visible.FindIndex(e=>e.Location==top);
    if(firstVisible>0&&index>=0){
     tab.Offset=Math.Max(0,(index/tileColumns)*RowHeight+y%RowHeight);
     scroller.ScrollToVerticalOffset(tab.Offset);
    }
   }catch(OperationCanceledException)when(token.IsCancellationRequested){}
    catch(Exception ex){
     if(ended||watcher!=source)return;
     // Never apply a delta to a snapshot which missed an earlier event.
     // A transient I/O failure can retry once. A persistent failure waits
     // for a new file signal or F5, avoiding a loop on a disconnected drive.
     bool retry=!source.NeedsScan&&Unreadable(ex);
     source.NeedsScan=true;
     if(retry){
      batch.Full=true;source.Return(batch);dirty=true;WatchVisibility();
     }else status.Text="此位置暂时不可用，按 F5 刷新";
    }finally{source.Busy=false;}
  }
 }
}