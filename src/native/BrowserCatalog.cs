using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace Prism {
 internal sealed partial class Browser {
  Action catalogBack;
  void OpenCatalog(Entry archive=null){
   if(ended)return;
   DismissPreview();
   if(detailRead!=null)ReleaseDetail();
   bool devices=archive==null;
   var shade=preview=new Grid{Background=Theme.B(Colors.Black,.37)};WatchVisibility();
   previewRead=new CancellationTokenSource();
   var token=previewRead.Token;
   var trail=new Stack<Catalog.Node>();Catalog.Node currentNode=null;
   int page=0;bool reading=false;
   var layout=Rows(54,-1,48);layout.Margin=new Thickness(14,0,14,0);
   var frame=UI.Surface(new Glass("surface",Math.Min(16,Theme.Radius)),layout);
   frame.Margin=new Thickness(24);frame.MaxWidth=704;frame.MaxHeight=528;
   shade.Children.Add(frame);root.Children.Add(shade);
   KeyboardNavigation.SetTabNavigation(frame,KeyboardNavigationMode.Cycle);
   var top=Columns(40,-1,40);
   var title=Label(archive?.Name??"便携设备",16,false,true);
   var back=Tool("上一级","left",()=>catalogBack?.Invoke());
   void CloseView(){DismissPreview();scroller?.Focus();}
   var close=Tool("关闭浏览  Esc","close",CloseView);
   At(top,back);At(top,UI.Gap(title,10,0,10),1);At(top,close,2);
   At(layout,top);
   var list=UI.Col();var scroll=new ScrollViewer{Content=list,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};
   At(layout,scroll,0,1);
   var bottom=Columns(-1,36,36,118);
   var note=Label("只读",12,true);At(bottom,UI.Gap(note,9,0,2));
   Button prev=null,next=null;
   prev=Tool("上一页","left",()=>{page--;Draw();});
   next=Tool("下一页","right",()=>{page++;Draw();});
   At(bottom,prev,1);At(bottom,next,2);
   At(bottom,UI.Label(devices?"系统传输":"用关联应用打开",()=>{
    CloseView();
    if(devices)FileRoute.Native(currentNode?.Id??null);
    else FileActions.Run(this,"open",current,new[]{archive.Location},Reload);
   },116,32),3);
   At(layout,bottom,0,2);
   shade.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==shade)CloseView();};
   catalogBack=()=>{
    if(reading)return;
    if(trail.Count==0){CloseView();return;}
    currentNode=trail.Pop();page=0;Draw();
   };
   void Draw(){
    if(token.IsCancellationRequested||preview!=shade||currentNode==null)return;
    list.Children.Clear();scroll.ScrollToTop();
    title.Text=currentNode.Name;title.ToolTip=title.Text;
    var rows=currentNode.Children.Values;
    int total=rows.Count;
    const int size=72;
    prev.IsEnabled=page>0;next.IsEnabled=(page+1)*size<total;back.IsEnabled=trail.Count>0;
    note.Text=total+" 项 · 只读"+(total>size?"  "+(page+1)+"/"+((total+size-1)/size):"");
    foreach(var item in rows.OrderByDescending(t=>t.Folder).ThenBy(t=>t.Name,StringComparer.CurrentCultureIgnoreCase).Skip(page*size).Take(size)){
     var row=Columns(38,-1,80);
     string icon=item.Folder?devices&&trail.Count==0?"mobile-device":"folder":"papers";
     At(row,UI.Icon(icon,20,item.Folder?Theme.B(Theme.Accent):Theme.Muted));
     At(row,Label(item.Name,14),1);
     if(item.Folder){var arrow=UI.Icon("right",15,Theme.Muted);arrow.HorizontalAlignment=HorizontalAlignment.Right;At(row,UI.Gap(arrow,0,0,12),2);}
     else if(item.Bytes>=0)At(row,Label(Bytes(item.Bytes),12,true),2);
     var button=ActionKey(item.Name,row,item.Folder?(Action)(()=>Load(item)):null,double.NaN,38);
     button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.ToolTip=item.Name;
     if(!item.Folder){button.Focusable=false;button.Cursor=Cursors.Arrow;}
     list.Children.Add(button);
    }
    if(total==0)list.Children.Add(UI.Gap(Label(devices&&trail.Count==0?"未找到便携设备，请连接并解锁手机":"此文件夹为空",14,true),14,32));
    if(back.IsEnabled)back.Focus();else close.Focus();
   }
   async void Load(Catalog.Node item){
    if(reading||ended)return;
    reading=true;list.Children.Clear();prev.IsEnabled=next.IsEnabled=back.IsEnabled=false;
    note.Text=devices?"正在读取设备…":"正在读取压缩包…";
    try{
     Catalog.Node value=devices?await Catalog.Devices(item,token):
       item??await Task.Run(()=>Catalog.Archive(archive.Location,token),token);
     if(ended||preview!=shade||token.IsCancellationRequested)return;
     if(currentNode!=null)trail.Push(currentNode);
     currentNode=value;page=0;Draw();
    }catch(Exception ex){
     if(!ended&&preview==shade){
      if(currentNode!=null)Draw();
      string message=ex is IOException?ex.Message:devices?"暂时无法连接设备，可用系统传输":"暂时无法读取压缩包";
      note.Text=message;note.ToolTip=message;
     }
    }finally{reading=false;}
   }
   close.Focus();Load(null);
  }
 }
}