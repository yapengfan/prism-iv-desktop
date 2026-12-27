using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Prism {
 internal sealed partial class Browser {
  // Directory lists and search results are private snapshots. On first load
  // order them on their producer thread, before publishing to the dispatcher.
  // Afterwards only the dispatcher owns them. No per-tab or global row cache.
  sealed class RowOrder : IComparer<Entry> {
   readonly int mode;
   readonly bool reverse;
   readonly CultureInfo culture=CultureInfo.CurrentCulture;
   readonly StringComparer text=StringComparer.CurrentCultureIgnoreCase;
   List<Entry> source;
   CancellationToken pending;
   int comparisons;
   public RowOrder(Tab tab){mode=tab.Sort;reverse=tab.Reverse;}
   public bool Applies(List<Entry> rows,Tab tab)=>ReferenceEquals(source,rows)&&
     mode==tab.Sort&&reverse==tab.Reverse&&culture.Equals(CultureInfo.CurrentCulture);
   public bool Opposite(List<Entry> rows,RowOrder other)=>ReferenceEquals(source,rows)&&
     mode==other.mode&&reverse!=other.reverse&&culture.Equals(other.culture);
   public void Flip(List<Entry> rows,CancellationToken token){
    token.ThrowIfCancellationRequested();
    int firstFile=rows.FindIndex(row=>!row.Folder);
    if(firstFile<0)firstFile=rows.Count;
    rows.Reverse(0,firstFile);rows.Reverse(firstFile,rows.Count-firstFile);
    source=rows;
   }
   public int Compare(Entry a,Entry b){
    if((++comparisons&2047)==0)pending.ThrowIfCancellationRequested();
    if(a.Folder!=b.Folder)return a.Folder?-1:1;
    int diff=mode==1?a.Modified.CompareTo(b.Modified):mode==2?a.Bytes.CompareTo(b.Bytes):
      mode==3?text.Compare(a.Kind,b.Kind):0;
    if(diff==0)diff=text.Compare(a.Name,b.Name);
    if(diff==0)diff=StringComparer.Ordinal.Compare(a.Location,b.Location);
    return reverse?-Math.Sign(diff):diff;
   }
   public List<Entry> Prepare(List<Entry> rows,CancellationToken token=default){
    token.ThrowIfCancellationRequested();
    pending=token;
    try{rows.Sort(this);}
    catch(InvalidOperationException ex)when(ex.InnerException is OperationCanceledException&&token.IsCancellationRequested){
     throw new OperationCanceledException(token);
    }finally{pending=default;}
    token.ThrowIfCancellationRequested();
    source=rows;
    return rows;
   }
  }
  RowOrder sorted;
  sealed class OrderJob {
   public bool Search;
   public List<Entry> Source,Result;
   public RowOrder Order;
   public CancellationTokenSource Cancel;
  }
  OrderJob ordering;
  void CancelOrder(){
   var job=ordering;ordering=null;
   job?.Cancel?.Cancel();
  }
  async void ApplyOrder(){
   CancelOrder();
   var rows=Deep?matches?.Entries:contents;
   if(!DirectoryView||rows==null||rows.Count<2048||InBin){Populate();return;}
   // Never sort a published snapshot on the worker. A newer request, tab
   // or reload cancels this one, while pointer events keep their old targets.
   var job=ordering=new OrderJob{Source=rows,Search=Deep,Order=new RowOrder(tab),Cancel=new CancellationTokenSource()};
   var copy=new List<Entry>(rows);
   var previous=job.Search?matches.Order:sorted;
   bool flip=previous!=null&&previous.Opposite(rows,job.Order);
   var token=job.Cancel.Token;
   try{
    await Task.Run(()=>{
     if(flip)job.Order.Flip(copy,token);else job.Order.Prepare(copy,token);
    },token);
   }catch(OperationCanceledException)when(token.IsCancellationRequested){return;}
   catch(InvalidOperationException){
    if(ordering==job){ordering=null;status.Text="排序未完成，按 F5 刷新";}
    return;
   }finally{job.Cancel.Dispose();job.Cancel=null;}
   if(ended||ordering!=job)return;
   job.Result=copy;FinishOrder();
  }
  void ResumeOrder(){
   // EndPointer can be in the middle of handing the same press to OLE.
   // Commit after that handler returns, and recheck the active gesture.
   if(!ended&&ordering?.Result!=null&&!Dispatcher.HasShutdownStarted)
    Dispatcher.BeginInvoke(new Action(FinishOrder),DispatcherPriority.Background);
  }
  void FinishOrder(){
   var job=ordering;
   if(ended||job?.Result==null||press!=null||internalDrag||hoverFolder!=null||preview!=null)return;
   ordering=null;
   if(job.Source!=(job.Search?matches?.Entries:contents))return;
   if(job.Search){matches.Entries=job.Result;matches.Order=job.Order;}
   else{contents=job.Result;sorted=job.Order;}
   if(Deep==job.Search){tab.Offset=0;Populate();}
  }
  List<Entry> ViewRows(){
   bool searching=Deep;
   var rows=searching?matches?.Entries:contents;
   if(rows==null||rows.Count==0)return rows??new List<Entry>();
   if(!InBin){
    // Home, drives and favourites keep their insertion order for their
    // dedicated layouts. A text search can sort a small independent copy.
    if(!DirectoryView)rows=new RowOrder(tab).Prepare(new List<Entry>(rows));
    else{
     // A deep search owns a second snapshot. Keep the ordinary directory's
     // ordering valid while results arrive, change scope or are dismissed.
     var order=searching?matches.Order:sorted;
     if(rows!=ordering?.Source&&(order==null||!order.Applies(rows,tab))){
      order=new RowOrder(tab);order.Prepare(rows);
      if(searching)matches.Order=order;else sorted=order;
     }
    }
   }
   int group=tab.Group;
   string query=tab.Query;
   if(group==0&&query.Length==0)return rows;
   List<Entry> result=null;
   var text=CultureInfo.CurrentCulture.CompareInfo;
   for(int i=0;i<rows.Count;i++){
    var p=rows[i];
    if((group!=0&&GroupFor(p)!=group)||
        (query.Length!=0&&text.IndexOf(p.Name,query,CompareOptions.IgnoreCase)<0)){
      if(result==null)result=rows.GetRange(0,i);
    }else result?.Add(p);
   }
   return result??rows;
  }
 }
}