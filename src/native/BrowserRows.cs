using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Prism {
 internal sealed partial class Browser {
  // Keep folder and file controls separate. Recycled folder destinations
  // resolve their current item at event time. Special views, hover targets
  // and controls with focus/capture always retain their original identity.
  sealed class FileCell : Button {
   public TextBlock Title,Stamp,Length,Kind;
   public Image Symbol;
   public bool Reusable=>Title!=null&&!IsMouseOver&&!IsPressed&&!IsKeyboardFocusWithin&&!IsMouseCaptureWithin;
  }
  readonly Stack<FileCell> recycleRows=new Stack<FileCell>();
  readonly Stack<FileCell> recycleFolders=new Stack<FileCell>();
  readonly FileIcons fileIcons=new FileIcons();
  Image EntryIcon(Entry row,double size){
   var image=!row.Folder&&NativeMedia.IsMedia(row.Location)?
     new Image{Width=size,Height=size,Stretch=Stretch.Uniform,IsHitTestVisible=false}:
     (Image)FileArt.Icon(row.Location,row.Folder,size);
   BindIcon(image,row);
   return image;
  }
  void BindIcon(Image image,Entry row){
   fileIcons.Bind(image,row.Folder?null:row.Location,row.Modified.Ticks,row.Bytes,!row.FromDisk);
   if(FileIcons.Delayed(image))fileIcons.Refill=RefillMedia;
  }
  void RefillMedia(){
   if(ended)return;
   foreach(var control in items){
    if(control is FileCell cell&&FileIcons.Delayed(cell.Symbol)&&cell.DataContext is Entry row)
     BindIcon(cell.Symbol,row);
   }
  }
  bool Recyclable(Entry item)=>DirectoryView&&item.Source==null&&!Cascading;
  void PaintRows()=>SyncRows(false);
  void SyncRows(bool changed){
   if(canvas==null||ended)return;
   double h=RowHeight;
   int start=Math.Min(visible.Count,Math.Max(0,(int)(scroller.VerticalOffset/h)-2)*tileColumns);
   int end=Math.Min(visible.Count,start+((int)Math.Ceiling(Math.Max(420,scroller.ViewportHeight)/h)+5)*tileColumns);
   if(!changed&&start==first&&items.Count==end-start)return;
   double w=CellWidth;
   var old=items;
   // Keep the same row in its existing slot, and only borrow controls from
   // rows leaving this viewport. Nothing survives a theme or layout reset.
   for(int k=0;k<old.Count;k++){
    var b=old[k];int i=first+k;
    if(i>=start&&i<end&&ReferenceEquals(b.DataContext,visible[i]))continue;
    if(b is FileCell cell&&cell.Reusable&&cell!=hoverFolder&&!internalDrag&&cell.DataContext is Entry prior)
     (prior.Folder?recycleFolders:recycleRows).Push(cell);
    else canvas.Children.Remove(b);
    old[k]=null;
   }
   for(int i=start;i<end;i++){
    int prev=i-first;
    var row=visible[i];
    Button b=prev>=0&&prev<old.Count?old[prev]:null;
    if(b!=null){
     if(changed)Highlight(b);
    }else{
     var available=row.Folder?recycleFolders:recycleRows;
     if(available.Count!=0&&Recyclable(row)){
      var cell=available.Pop();
      UpdateCell(cell,row,i);
      b=cell;
     }else{
      b=EntryButton(row,i);
      b.DataContext=row;
      b.Width=w-2;
      canvas.Children.Add(b);
     }
     Canvas.SetLeft(b,i%tileColumns*w);
     Canvas.SetTop(b,i/tileColumns*h);
    }
    spareRows.Add(b);
   }
   while(recycleRows.Count!=0)canvas.Children.Remove(recycleRows.Pop());
   while(recycleFolders.Count!=0)canvas.Children.Remove(recycleFolders.Pop());
   items=spareRows;spareRows=old;spareRows.Clear();
   first=start;
  }
  void UpdateCell(FileCell cell,Entry row,int index){
   cell.DataContext=row;cell.Tag=index;cell.ToolTip=row.Name;
   AutomationProperties.SetName(cell,row.Name);
   cell.Title.Text=row.Name;
   if(cell.Stamp!=null)cell.Stamp.Text=row.Detail;
   if(cell.Length!=null)cell.Length.Text=row.Folder?"—":Bytes(row.Bytes);
   if(cell.Kind!=null)cell.Kind.Text=row.Kind;
   if(row.Folder||!NativeMedia.IsMedia(row.Location))cell.Symbol.Source=FileArt.Symbol(row.Location,row.Folder,cell.Symbol.Width);
   BindIcon(cell.Symbol,row);
   Highlight(cell);
  }
  Button EntryButton(Entry f,int index){
   if(InBin)return BinButton(f,index);
   var b=new FileCell{Template=keyTemplate,Background=Brushes.Transparent,BorderBrush=Brushes.Transparent,
    BorderThickness=new Thickness(1),Height=tab.Tiles?RowHeight-2:RowHeight,Foreground=Theme.Text,
    HorizontalContentAlignment=HorizontalAlignment.Stretch,Cursor=Cursors.Hand,Tag=index,
    ToolTip=f.Source==null?f.Name:f.Location};
   AutomationProperties.SetName(b,f.Name);
   Grid row;
   if(tab.Tiles){
    row=f.Source!=null?Rows(TileIconSize+15,22,19):Rows(TileIconSize+18,28);
    b.Symbol=EntryIcon(f,TileIconSize);
    At(row,UI.Gap(b.Symbol,0,6));
    var title=Label(f.Name,14);title.TextAlignment=TextAlignment.Center;
    if(Recyclable(f))b.Title=title;
    At(row,UI.Gap(title,6,0,6),0,1);ShowLocation(f,row);
   }else if(Cascading){
    row=ColumnRow(f,ListIconSize);
   }else{
    row=DetailsGrid();
    b.Symbol=EntryIcon(f,ListIconSize);
    At(row,b.Symbol);
    if(f.Source==null){
     var title=Label(f.Name,14);
     if(Recyclable(f))b.Title=title;
     At(row,UI.Gap(title,0,0,8),1);
    }else{
     var name=Rows(-1,16);
     At(name,Label(f.Name,13));At(name,Label(f.Source,11,true),0,1);
     At(row,UI.Gap(name,0,0,6),1);
    }
    if(contentWidth>=435)At(row,b.Stamp=Label(f.Detail,12,true),2);
    At(row,b.Length=Label(f.Folder?"—":Bytes(f.Bytes),12,true),3);
    if(contentWidth>=610)At(row,b.Kind=Label(f.Kind,12,true),4);
   }
   b.Content=row;
   b.Click+=CellClick;
   b.PreviewMouseDoubleClick+=CellDouble;
   b.MouseRightButtonUp+=CellMenu;
   b.PreviewMouseUp+=CellMiddle;
   if(f.Folder){
    if(Recyclable(f)){
     b.AllowDrop=true;b.DragOver+=CellDestination;b.Drop+=CellDestination;
     b.DragLeave+=(s,e)=>{if(hoverFolder==s)StopHold();};
    }else BindDestination(b,f.Location);
   }
   Highlight(b);return b;
  }
  Entry Resolve(Button b){
   if(canvas==null||b.Parent!=canvas||!(b.Tag is int i)||i<0||i>=visible.Count||!ReferenceEquals(b.DataContext,visible[i]))return null;
   return visible[i];
  }
  void CellDestination(object sender,DragEventArgs e){
   var button=(Button)sender;
   var row=Resolve(button);
   if(row==null||!DirectoryView||!row.Folder||string.IsNullOrEmpty(row.Location)){
    e.Effects=DragDropEffects.None;e.Handled=true;return;
   }
   if(e.RoutedEvent==DragDrop.DropEvent)DropOn(e,row.Location);
   else HoverFolder(button,row.Location,e);
  }
  void CellClick(object sender,RoutedEventArgs e){
   var b=(Button)sender;
   if(Resolve(b)!=null)Choose((int)b.Tag,Keyboard.Modifiers);
  }
  void CellDouble(object sender,MouseButtonEventArgs e){
   if(e.ChangedButton!=MouseButton.Left)return;
   var f=Resolve((Button)sender);e.Handled=true;
   if(f!=null)ActivateEntry(f);
  }
  void CellMenu(object sender,MouseButtonEventArgs e){
   var b=(Button)sender;
   var f=Resolve(b);e.Handled=true;
   if(f==null)return;
   if(current==null||InAccess){FolderMenu(b,f.Location);return;}
   if(!tab.Chosen.Contains(f.Location))Choose((int)b.Tag,ModifierKeys.None);
   Context(b);
  }
  void CellMiddle(object sender,MouseButtonEventArgs e){
   if(e.ChangedButton!=MouseButton.Middle)return;
   var f=Resolve((Button)sender);
   if(f?.Folder==true){e.Handled=true;OpenTab(f.Location);}
  }
 }
}
