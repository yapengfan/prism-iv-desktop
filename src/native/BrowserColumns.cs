using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace Prism {
 internal sealed partial class Browser {
  bool Cascading=>tab.Cascade&&DirectoryView;
  double nearWidth,farWidth;
  Border parents,inspector;
  TextBlock childTitle;
  string parentFolder,inspected;
  CancellationTokenSource parentRead,detailRead;
  void CancelColumns(){
   parentRead?.Cancel();parentRead?.Dispose();parentRead=null;
   detailRead?.Cancel();detailRead?.Dispose();detailRead=null;
   inspected=parentFolder=null;nearWidth=farWidth=0;
  }
  void SetColumns(){
   if(!DirectoryView||Cascading)return;
   tab.Tiles=false;tab.Cascade=true;tab.Offset=0;
   RefreshTheme();Reveal();
  }
  void SelectAfterLoad(string path){
   tab.RevealAfterLoad=true;tab.Chosen.Clear();tab.Chosen.Add(path);
   if(!loading){Populate();Reveal();}
  }
  void CreateColumns(){
   parents=new Border{HorizontalAlignment=HorizontalAlignment.Left,BorderBrush=Theme.Line,
    BorderThickness=new Thickness(0,0,1,0),ClipToBounds=true,Padding=new Thickness(0,0,6,0)};
   inspector=new Border{HorizontalAlignment=HorizontalAlignment.Right,BorderBrush=Theme.Line,
    BorderThickness=new Thickness(1,0,0,0),ClipToBounds=true,Padding=new Thickness(7,0,0,0)};
   At(body,parents,0,4);At(body,inspector,0,4);
  }
  void ArrangeColumns(double pad){
   string path=Cascading?Directory.GetParent(current)?.FullName:null;
   nearWidth=path!=null&&contentWidth>=725?Math.Floor(contentWidth*.265):0;
   farWidth=Cascading&&contentWidth>=485?Math.Floor(contentWidth*(nearWidth==0?.46:.34)):0;
   parents.Visibility=nearWidth==0?Visibility.Collapsed:Visibility.Visible;
   inspector.Visibility=farWidth==0?Visibility.Collapsed:Visibility.Visible;
   parents.Width=nearWidth;inspector.Width=farWidth;
   parents.Margin=new Thickness(pad,0,0,0);inspector.Margin=new Thickness(0,0,pad,0);
   selectionLayer.Margin=scroller.Margin=new Thickness(pad+nearWidth+(nearWidth>0?6:0),0,pad+farWidth,0);
   if(nearWidth==0&&parentFolder!=null){
    parentRead?.Cancel();parentRead?.Dispose();parentRead=null;parentFolder=null;parents.Child=null;
   }
   if(farWidth==0&&inspected!=null)ReleaseDetail();
   if(nearWidth>0&&parentFolder!=path){
    parentFolder=path;parentRead?.Cancel();parentRead?.Dispose();parentRead=new CancellationTokenSource();
    LoadSide(parents,path,true,parentRead.Token);
   }
   RefreshPreviewColumn();
  }
  void ColumnHeaders(){
   var row=Columns(nearWidth,-1,farWidth);
   body.RowDefinitions[3].Height=new GridLength(33);
   if(nearWidth>0){
    var upper=Label("同级文件夹",12,true);upper.ToolTip=parentFolder;
    At(row,UI.Gap(upper,8,0,8));
   }
   Button sort=null;
   sort=ActionKey("排序方式",UI.Gap(Label(sortNames[tab.Sort]+(tab.Reverse?"   ↓":"   ↑"),12,true),
      nearWidth>0?14:8,0,8),()=>Menu(sort,add=>{
       for(int i=0;i<sortNames.Length;i++){int key=i;add(sortNames[i]+(tab.Sort==key?tab.Reverse?"   ↓":"   ↑":""),()=>SortBy(key));}
      }),double.NaN,29);
   sort.HorizontalContentAlignment=HorizontalAlignment.Left;At(row,sort,1);
   childTitle=Label(cursor>=0&&cursor<visible.Count&&tab.Chosen.Count==1&&visible[cursor].Folder?visible[cursor].Name:"预览",12,true);
   if(farWidth>0)At(row,UI.Gap(childTitle,15,0,6),2);
   head.Content=row;
  }
  Grid ColumnRow(Entry f,double size){
   var row=Columns(size+10,-1,20);
   At(row,FileArt.Icon(f.Location,f.Folder,size));
   At(row,Label(f.Name,14),1);
   if(f.Folder)At(row,UI.Icon("right",13,Theme.Muted),2);
   return row;
  }
  // Only realized rows in the side lists construct visuals. The main column
  // retains the same virtual canvas, marquee, selection and shell drop logic.
  sealed class SideButton:IValueConverter {
   public Func<object,object> Build;
   public object Convert(object value,Type t,object param,CultureInfo ci)=>Build(value);
   public object ConvertBack(object value,Type t,object param,CultureInfo ci)=>Binding.DoNothing;
  }
  Button SideItem(Entry item,bool parent,string path){
   var b=ActionKey(item.Name,ColumnRow(item,Math.Min(25,ListIconSize)),()=>{
     if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)&&item.Folder){OpenTab(item.Location);return;}
     if(parent||item.Folder)NavigateTo(item.Location);
     else{NavigateTo(path);SelectAfterLoad(item.Location);}
   },double.NaN,Math.Max(34,RowHeight-2));
   b.ToolTip=item.Name;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
   if(String.Equals(current,item.Location,StringComparison.OrdinalIgnoreCase))b.Background=Theme.Select;
   if(item.Folder){
    BindDestination(b,item.Location);
    b.MouseRightButtonUp+=(s,e)=>{e.Handled=true;FolderMenu(b,item.Location);};
    b.PreviewMouseUp+=(s,e)=>{if(e.ChangedButton==MouseButton.Middle){e.Handled=true;OpenTab(item.Location);}};
   }
   return b;
  }
  static FrameworkElement CenterNote(string text){
   var note=Label(text,13,true);note.TextAlignment=TextAlignment.Center;note.TextWrapping=TextWrapping.Wrap;
   return UI.Gap(note,12,0,12);
  }
  // Never enumerate network shares or hydrate placeholders just because a
  // row received focus. A deliberate Open/Space still uses the chosen path.
  internal static bool LocalPreview(string path){
   if(string.IsNullOrEmpty(path)||path.StartsWith(@"\\",StringComparison.Ordinal)||!Path.IsPathRooted(path))return false;
   try{
    return new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Fixed&&
      ((int)File.GetAttributes(path)&0x441400)==0;
   }catch(Exception){return false;}
  }
  async void LoadSide(Border pane,string path,bool parent,CancellationToken token){
   pane.Child=CenterNote("正在读取…");
   bool show=hidden;
   try{
    if(!parent)await Task.Delay(105,token);
    var entries=await Task.Run(()=>!LocalPreview(path)?null:ReadDirectory(path,token,show,513,parent)
       .OrderByDescending(e=>e.Folder).ThenBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ToList(),token);
    if(ended||token.IsCancellationRequested)return;
    if(entries==null||entries.Count>512){
     var go=UI.Label(parent?"打开上一级":"打开此文件夹",()=>NavigateTo(path),138,34,true);
     var hint=UI.Col(CenterNote(entries==null?"按需读取此位置":"项目较多，请打开后查看"),UI.Gap(go,0,12));
     hint.VerticalAlignment=VerticalAlignment.Center;pane.Child=hint;return;
    }
    if(entries.Count==0){pane.Child=CenterNote("此文件夹为空");return;}
    var factory=new FrameworkElementFactory(typeof(ContentPresenter));
    factory.SetBinding(ContentPresenter.ContentProperty,new Binding("."){
      Mode=BindingMode.OneWay,Converter=new SideButton{Build=x=>x is Entry?SideItem((Entry)x,parent,path):null}});
    var style=new Style(typeof(ListBoxItem));
    style.Setters.Add(new Setter(PaddingProperty,new Thickness(0)));
    style.Setters.Add(new Setter(HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));
    style.Setters.Add(new Setter(FocusableProperty,false));
    var holder=new FrameworkElementFactory(typeof(ContentPresenter));
    var template=new ControlTemplate(typeof(ListBoxItem)){VisualTree=holder};
    style.Setters.Add(new Setter(TemplateProperty,template));
    var list=new ListBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),
     ItemTemplate=new DataTemplate{VisualTree=factory},ItemContainerStyle=style,ItemsSource=entries};
    AutomationProperties.SetName(list,parent?"同级文件夹":"子项");
    VirtualizingStackPanel.SetIsVirtualizing(list,true);
    VirtualizingStackPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
    ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
    ScrollViewer.SetVerticalScrollBarVisibility(list,ScrollBarVisibility.Auto);
    pane.Child=list;
    if(parent){
      var here=entries.FirstOrDefault(f=>String.Equals(f.Location,current,StringComparison.OrdinalIgnoreCase));
      if(here!=null)list.ScrollIntoView(here);
    }
   }catch(OperationCanceledException){}
    catch(Exception){if(!token.IsCancellationRequested&&!ended)pane.Child=CenterNote("暂时无法读取");}
  }
  void ReleaseDetail(){
   detailRead?.Cancel();detailRead?.Dispose();detailRead=null;inspected=null;
   if(inspector!=null)inspector.Child=null;
  }
  void RefreshPreviewColumn(){
   if(ended||!Cascading||farWidth==0||inspector==null||WindowState==WindowState.Minimized)return;
   if(preview!=null){ReleaseDetail();return;}
   var entry=cursor>=0&&cursor<visible.Count&&tab.Chosen.Count==1&&tab.Chosen.Contains(visible[cursor].Location)?visible[cursor]:null;
   if(childTitle!=null)childTitle.Text=entry?.Folder==true?entry.Name:"预览";
   string id=entry?.Location??"#"+tab.Chosen.Count;
   if(inspected==id)return;
   inspected=id;detailRead?.Cancel();detailRead?.Dispose();detailRead=null;
   if(entry==null){
    inspector.Child=CenterNote(tab.Chosen.Count>1?"已选 "+tab.Chosen.Count+" 项":"选择项目查看内容");return;
   }
   detailRead=new CancellationTokenSource();
   if(entry.Folder)LoadSide(inspector,entry.Location,false,detailRead.Token);
   else Detail(entry,detailRead.Token);
  }
  async void Detail(Entry entry,CancellationToken token){
   var card=Rows(-1,34,27,48);
   var art=new Border{Padding=new Thickness(13),Child=FileArt.Icon(entry.Location,false,68)};
   At(card,art);At(card,UI.Gap(Label(entry.Name,14,false,true),12,0,10),0,1);
   At(card,UI.Gap(Label(Bytes(entry.Bytes)+"    "+entry.Detail,12,true),12,0,8),0,2);
   At(card,UI.Label("快速预览    空格",PreviewSelection,152,32),0,3);
   inspector.Child=card;
   try{
    await Task.Delay(145,token);
    // Match the actual physical viewport, including fractional DPI. The
    // 1024px quick-look path stays independent of this automatic excerpt.
    double dpi=Platform.Dpi;
    int width=(int)Math.Ceiling(Math.Max(160,farWidth-20)*dpi);
    int height=(int)Math.Ceiling(Math.Max(180,inspector.ActualHeight-120)*dpi);
    var result=await Decode(()=>ReadColumnPreview(entry,width,height,token),token);
    if(ended||token.IsCancellationRequested)return;
    if(result is ImageSource img)art.Child=new Image{Source=img,Stretch=Stretch.Uniform};
    else if(result is string text)art.Child=new TextBlock{Text=text,
      FontSize=13,Foreground=Theme.Text,TextTrimming=TextTrimming.CharacterEllipsis,
      TextWrapping=TextWrapping.Wrap,LineHeight=21};
   }catch(Exception){/* Keep the file icon and metadata if unavailable. */}
  }
 }
}
