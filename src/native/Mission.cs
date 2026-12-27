using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Prism {
 internal sealed class Mission : Window {
  [StructLayout(LayoutKind.Sequential)] struct Box {public int Left,Top,Right,Bottom;}
  [StructLayout(LayoutKind.Sequential)] struct Pixels {public int Width,Height;}
  [StructLayout(LayoutKind.Sequential)] struct Properties {
   public uint Flags;public Box Destination,Source;public byte Opacity;public int Visible,ClientOnly;
  }
  [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr to,IntPtr from,out IntPtr token);
  [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr token);
  [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr token,out Pixels size);
  [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr token,ref Properties properties);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);

  sealed class Tile {
   public TaskItem Item;
   public int Index;
   public Border Frame,Preview;
   public Button Open;
   public FrameworkElement Tick,Actions,Join;
   public IntPtr Token;
  }
  readonly Host host;
  readonly Brush idleFill=Theme.B(Theme.Dark?Colors.White:Theme.Hex("15263C"),.05);
  readonly Brush focusRim=Theme.B(Theme.Accent);
  readonly List<TaskItem> snapshot,group=new List<TaskItem>();
  readonly List<Tile> tiles=new List<Tile>();
  readonly TextBox search;
  readonly TextBlock hint,count,tip,pages,empty,groupLabel,submitText,offPage;
  readonly Button clear,previous,next,submit,groupMode;
  readonly UniformGrid cells;
  readonly Border edgeCue;
  readonly Button tileGroup,save,workspaces;
  readonly TextBlock workLabel;
  readonly StackPanel groupActions;
  readonly Grid workPanel,searchBox;
  readonly FrameworkElement pagination;
  bool inWorkspaces;
  Point start;
  int dragging=-1,dropTarget=-1;
  string split;
  readonly int columnLimit,rowLimit;
  List<TaskItem> results;
  int page,current,columns;
  bool selecting,ended,scheduled,dragPainted;
  int Capacity=>columnLimit*rowLimit;
  int PageCount=>Math.Max(1,(results.Count+Capacity-1)/Capacity);

  public Mission(Host host,List<TaskItem> items,string app=null){
   this.host=host;
   snapshot=items.Where(t=>t!=null&&t.Handle!=IntPtr.Zero).GroupBy(t=>t.Handle).Select(g=>g.First()).ToList();
   string title=string.IsNullOrWhiteSpace(app)?"窗口总览":app;
   if(snapshot.Count>0&&title==snapshot[0].Key)title=snapshot[0].App;
   Title="Prism · "+title;
   // A regular top-level HWND is required for compositor-owned thumbnails.
   WindowStyle=WindowStyle.None;AllowsTransparency=false;ShowInTaskbar=false;
   ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.Manual;
   Background=Theme.B(Theme.Dark?Theme.Hex("10171D"):Theme.Hex("F2F4F6"));
   var area=Platform.Area;
   Width=Math.Floor(area.Width*.94);Height=Math.Floor(area.Height*.90);
   Left=Math.Round(area.Left+(area.Width-Width)*.5);Top=Math.Round(area.Top+(area.Height-Height)*.5);
   double scale=Math.Min(1,Math.Min(Width/760,Height/430));
   double w=Width/scale,h=Height/scale;
   columnLimit=w>=1440?4:w>=933?3:2;
   rowLimit=h>=842?3:h>=515?2:1;
   var surface=new Grid{Width=w,Height=h,Background=Brushes.Transparent};
   surface.Children.Add(new Glass("surface",Theme.Radius));
   var main=new Grid{Margin=new Thickness(22,12,22,10)};
   main.RowDefinitions.Add(new RowDefinition{Height=new GridLength(67)});
   main.RowDefinitions.Add(new RowDefinition());
   main.RowDefinitions.Add(new RowDefinition{Height=new GridLength(54)});
   surface.Children.Add(main);
   var header=new Grid{Margin=new Thickness(10,0,10,0)};
   main.Children.Add(header);
   var text=UI.T(title,18,Theme.Text,true);text.MaxWidth=Math.Min(162,(w-540)*.52);text.ToolTip=title;
   count=UI.T("",14,Theme.Muted);
   var name=UI.Row(UI.Gap(UI.Icon("overview",22,Theme.Text),0,0,11),text,UI.Gap(count,11));
   name.HorizontalAlignment=HorizontalAlignment.Left;header.Children.Add(name);
   var box=searchBox=new Grid{Width=Math.Min(384,w-525),Height=41,Margin=new Thickness(0,0,34,0)};
   box.Children.Add(new Border{Background=Theme.B(Theme.Dark?Colors.White:Theme.Hex("16253A"),.067),
    BorderThickness=new Thickness(1),BorderBrush=Theme.Rim,CornerRadius=new CornerRadius(12)});
   var icon=UI.Gap(UI.Icon("search",18,Theme.Muted),14);icon.HorizontalAlignment=HorizontalAlignment.Left;box.Children.Add(icon);
   hint=UI.Gap(UI.T("搜索窗口或应用",14,Theme.Muted),43);hint.IsHitTestVisible=false;box.Children.Add(hint);
   search=new TextBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),CaretBrush=Theme.Text,
    Foreground=Theme.Text,FontFamily=UI.Font,FontSize=15,VerticalContentAlignment=VerticalAlignment.Center,
    Margin=new Thickness(40,2,36,2)};
   AutomationProperties.SetName(search,"搜索窗口或应用");
   clear=UI.Symbol("close","清空搜索",()=>{search.Clear();search.Focus();},31,31,15);
   clear.HorizontalAlignment=HorizontalAlignment.Right;box.Children.Add(search);box.Children.Add(UI.Gap(clear,0,0,4));
   box.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;search.Focus();};header.Children.Add(box);
   groupLabel=UI.T("选择成组",14);
   groupMode=UI.Btn(UI.Row(UI.Gap(UI.Icon("layers",18,Theme.Text),0,0,6),groupLabel),"选择成组",ToggleGroup,112,37);
   groupMode.IsEnabled=snapshot.Count>=2;groupMode.Opacity=groupMode.IsEnabled?1:.42;
   var commands=UI.Row(groupMode,UI.Gap(UI.Symbol("list","窗口列表",()=>Exit(()=>host.OpenBoard(0)),38,37),8),
    UI.Gap(UI.Symbol("close","关闭总览",Close,38,37),6));
   commands.HorizontalAlignment=HorizontalAlignment.Right;header.Children.Add(commands);

   cells=new UniformGrid();Grid.SetRow(cells,1);main.Children.Add(cells);
   edgeCue=new Border{Width=4,Background=Theme.B(Theme.Accent),CornerRadius=new CornerRadius(2),
    Margin=new Thickness(0,18,0,18),IsHitTestVisible=false,Visibility=Visibility.Collapsed};
   Grid.SetRow(edgeCue,1);main.Children.Add(edgeCue);
   cells.PreviewMouseMove+=(s,e)=>{
     if(dragging<0)return;
     if(e.LeftButton!=MouseButtonState.Pressed){StopDrag();return;}
     TrackDrag(e.GetPosition(cells));e.Handled=true;
   };
   cells.PreviewMouseLeftButtonUp+=(s,e)=>{
     if(dragging<0)return;
     e.Handled=true;TrackDrag(e.GetPosition(cells));CommitDrag();
   };
   cells.LostMouseCapture+=(s,e)=>{if(e.OriginalSource==cells&&dragging>=0)StopDrag();};
   empty=UI.T("",16,Theme.Muted);empty.HorizontalAlignment=HorizontalAlignment.Center;Grid.SetRow(empty,1);main.Children.Add(empty);
   var footer=new Grid{Margin=new Thickness(10,5,10,0)};Grid.SetRow(footer,2);main.Children.Add(footer);
   tip=UI.T("",13,Theme.Muted);tip.HorizontalAlignment=HorizontalAlignment.Left;footer.Children.Add(tip);
   pages=UI.T("",14);pages.Width=78;pages.TextAlignment=TextAlignment.Center;
   previous=UI.Symbol("left","上一页   PgUp",()=>Turn(-1),36,34);
   next=UI.Symbol("right","下一页   PgDn",()=>Turn(1),36,34);
   var pager=pagination=UI.Row(previous,pages,next);pager.HorizontalAlignment=HorizontalAlignment.Center;footer.Children.Add(pager);
   offPage=UI.T("",13,Theme.Muted);
   offPage.HorizontalAlignment=HorizontalAlignment.Right;
   offPage.Margin=new Thickness(0,0,159,0);offPage.MaxWidth=108;
   footer.Children.Add(offPage);
   submitText=UI.T("创建窗口组",14,Theme.Text,true);
   submit=UI.Btn(submitText,"创建窗口组",Submit,147,37,11,false);
   submit.HorizontalAlignment=HorizontalAlignment.Right;submit.Background=Theme.Select;
   submit.BorderThickness=new Thickness(1);submit.BorderBrush=Theme.Rim;footer.Children.Add(submit);
   tileGroup=UI.Btn(UI.Row(UI.Icon("grid",17,Theme.Text),UI.Gap(UI.T("平铺",14),7)),"平铺所选窗口",TileSelected,83,37);
   tileGroup.ToolTip="在首个所选窗口所在的屏幕上平铺";
   save=UI.Btn(UI.Row(UI.Icon("layers",17,Theme.Text),UI.Gap(UI.T("保存布局",14),7)),"保存工作区布局",SaveSelected,111,37);
   save.ToolTip="保留应用与位置，恢复时应用需已打开";
   groupActions=UI.Row(tileGroup,UI.Gap(save,6));groupActions.HorizontalAlignment=HorizontalAlignment.Left;
   footer.Children.Add(groupActions);
   workLabel=UI.T("工作区",14);
   workspaces=UI.Btn(UI.Row(UI.Icon("layers",17,Theme.Text),UI.Gap(workLabel,7)),"工作区",()=>WorkspacePage(!inWorkspaces),122,37);
   workspaces.HorizontalAlignment=HorizontalAlignment.Right;workspaces.Background=Theme.B(Theme.Accent,.09);
   footer.Children.Add(workspaces);
   workPanel=new Grid{Visibility=Visibility.Collapsed,Margin=new Thickness(12,0,12,0)};Grid.SetRow(workPanel,1);
   main.Children.Add(workPanel);
   Content=new Viewbox{Child=surface};
   surface.MouseLeftButtonDown+=(s,e)=>{if(!e.Handled&&(e.OriginalSource==surface||e.OriginalSource==empty)){e.Handled=true;Close();}};
   search.TextChanged+=(s,e)=>Filter();
   PreviewKeyDown+=Keys;
   PreviewMouseWheel+=(s,e)=>{if(!inWorkspaces&&e.Delta!=0){if(dragging<0)Turn(e.Delta<0?1:-1);e.Handled=true;}};
   Loaded+=(s,e)=>{search.Focus();Highlight();QueueThumbnails();};
   SizeChanged+=(s,e)=>QueueThumbnails();
   Deactivated+=(s,e)=>{if(!ended&&IsVisible)Close();};
   Closing+=(s,e)=>{ended=true;StopDrag();Release();};
   Filter();
  }

  void Exit(Action action){
   if(ended)return;
   Close();action();
  }
  void Filter(){
   string q=search.Text.Trim();
   hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
   clear.Visibility=search.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
   bool Match(string value)=>(value??"").IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0;
   results=snapshot.Where(t=>Match(t.Title)||Match(t.App)||Match(t.Key)).ToList();
   count.Text=results.Count.ToString();page=0;current=0;
   DrawPage();
  }
  void DrawPage(){
   StopDrag();
   var batch=results.Skip(page*Capacity).Take(Capacity).ToList();
   columns=Math.Min(columnLimit,Math.Max(1,(int)Math.Ceiling(Math.Sqrt(batch.Count*1.18))));
   if(batch.Count<=2)columns=Math.Max(1,batch.Count);
   if(batch.Count==4&&rowLimit>=2)columns=2;
   columns=Math.Max(columns,(batch.Count+rowLimit-1)/rowLimit);
   cells.Columns=columns;cells.Rows=Math.Max(1,(batch.Count+columns-1)/columns);
   empty.Text=snapshot.Count==0?"没有可切换的窗口":"没有匹配的窗口";
   empty.Visibility=batch.Count==0?Visibility.Visible:Visibility.Collapsed;
   pages.Text=(page+1)+" / "+PageCount;
   previous.Visibility=next.Visibility=pages.Visibility=PageCount==1?Visibility.Collapsed:Visibility.Visible;
   previous.IsEnabled=page>0;next.IsEnabled=page<PageCount-1;
   previous.Opacity=previous.IsEnabled?1:.3;next.Opacity=next.IsEnabled?1:.3;
   // Filtering preserves snapshot order. Retain every still-visible HWND
   // and its DWM token, including cards that have shifted to an earlier slot.
   // Never carry the action buttons into selection mode or vice versa.
   bool changed=false;
   for(int i=tiles.Count-1;i>=0;i--){
    var tile=tiles[i];
    if((tile.Tick!=null)==selecting&&batch.Contains(tile.Item))continue;
    tile.Index=-1;ReleaseTile(tile);tiles.RemoveAt(i);cells.Children.RemoveAt(i);changed=true;
   }
   for(int i=0;i<batch.Count;i++){
    if(i==tiles.Count||tiles[i].Item!=batch[i]){Card(batch[i],i);changed=true;}
    tiles[i].Index=i;
   }
   Highlight();
   if(changed||tiles.Any(x=>x.Token==IntPtr.Zero))QueueThumbnails();
  }
  void Card(TaskItem item,int n){
   string title=string.IsNullOrWhiteSpace(item.Title)?item.App:item.Title;
   var grid=new Grid();
   var frame=new Border{Margin=new Thickness(8),BorderThickness=new Thickness(1.35),
    Padding=new Thickness(9,9,9,0),CornerRadius=new CornerRadius(15),Child=grid};
   cells.Children.Insert(n,frame);
   var fallback=Shelf.TaskSign(item,34);fallback.Opacity=.52;
   var view=new Border{Margin=new Thickness(0,0,0,51),Background=Theme.B(Theme.Dark?Colors.Black:Colors.White,.29),
    CornerRadius=new CornerRadius(8),Child=fallback};
   grid.Children.Add(view);
   var caption=new Grid{Height=49,Margin=new Thickness(5,0,74,1),VerticalAlignment=VerticalAlignment.Bottom};
   var mark=Shelf.TaskSign(item,23);mark.HorizontalAlignment=HorizontalAlignment.Left;caption.Children.Add(mark);
   var subtitle=UI.T((item.Minimized?"已最小化  ·  ":"")+item.App,12,Theme.Muted);
   var labels=UI.Gap(UI.Col(UI.T(title,14,Theme.Text,true),subtitle),31);labels.VerticalAlignment=VerticalAlignment.Center;
   caption.Children.Add(labels);grid.Children.Add(caption);
   var tile=new Tile{Item=item,Frame=frame,Preview=view,Index=n};
   var open=UI.Btn(null,(selecting?"选择 ":"切换到 ")+title,()=>Pick(tile.Index),double.NaN,double.NaN,12,false);
   open.ToolTip=title;ToolTipService.SetInitialShowDelay(open,850);grid.Children.Add(open);
   tile.Open=open;tiles.Insert(n,tile);
   open.GotKeyboardFocus+=(s,e)=>{if(tile.Index>=0&&current!=tile.Index){int old=current;current=tile.Index;Paint(old);Paint(current);}};
   open.PreviewMouseLeftButtonDown+=(s,e)=>start=e.GetPosition(cells);
   open.PreviewMouseMove+=(s,e)=>{
    if(ended||tile.Index<0||selecting||!open.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed)return;
    var p=e.GetPosition(cells);
    if(Math.Abs(start.X-p.X)<Math.Max(6,SystemParameters.MinimumHorizontalDragDistance)&&
       Math.Abs(start.Y-p.Y)<Math.Max(6,SystemParameters.MinimumVerticalDragDistance))return;
    // Capturing on the grid cancels the press on the source button. Moving
    // over a close/minimize button can never send that button a click.
    if(cells.CaptureMouse()){dragging=tile.Index;cells.Cursor=Cursors.Hand;TrackDrag(p);e.Handled=true;}
   };
   frame.MouseEnter+=(s,e)=>Paint(tile.Index);frame.MouseLeave+=(s,e)=>Paint(tile.Index);
   if(selecting){
    tile.Tick=new Border{Child=UI.Icon("check",18,Theme.Text),Width=26,Height=26,BorderBrush=Theme.Rim,
     BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Background=Theme.Select,IsHitTestVisible=false};
    tile.Tick.HorizontalAlignment=HorizontalAlignment.Right;tile.Tick.VerticalAlignment=VerticalAlignment.Bottom;
    grid.Children.Add(UI.Gap(tile.Tick,0,0,7,12));
   }else{
    var shrink=UI.Symbol(item.Minimized?"restore":"minus",(item.Minimized?"还原 ":"最小化 ")+title,
     ()=>Exit(()=>host.Do(item,item.Minimized?"switch":"min")),33,33,16);
    var close=UI.Symbol("close","关闭 "+title,()=>Exit(()=>host.Do(item,"close")),33,33,16);
    close.MouseEnter+=(s,e)=>{close.Background=Theme.B(Theme.Hex("BA473F"));close.Content=UI.Icon("close",16,Brushes.White);};
    close.MouseLeave+=(s,e)=>close.Content=UI.Icon("close",16,Theme.Text);
    var actions=UI.Row(shrink,close);actions.HorizontalAlignment=HorizontalAlignment.Right;
    actions.VerticalAlignment=VerticalAlignment.Bottom;grid.Children.Add(UI.Gap(actions,0,0,0,8));
    tile.Actions=actions;
    var join=UI.Row(UI.Icon("layers",16,Theme.B(Theme.Accent)),UI.Gap(UI.T("成组",13,Theme.B(Theme.Accent),true),6));
    join.IsHitTestVisible=false;join.HorizontalAlignment=HorizontalAlignment.Right;
    join.VerticalAlignment=VerticalAlignment.Bottom;join.Visibility=Visibility.Collapsed;
    grid.Children.Add(UI.Gap(join,0,0,6,16));tile.Join=join;
   }
  }
  void Paint(int n){
   if(n<0||n>=tiles.Count)return;
   var t=tiles[n];bool chosen=group.Contains(t.Item)||n==dropTarget;
   t.Frame.Background=chosen?Theme.Select:t.Frame.IsMouseOver?Theme.Hover:idleFill;
   t.Frame.BorderBrush=n==dropTarget||n==current&&dragging<0?focusRim:chosen||t.Frame.IsMouseOver?Theme.Rim:Theme.Line;
   if(t.Join!=null){
    t.Join.Visibility=n==dropTarget?Visibility.Visible:Visibility.Collapsed;
    t.Actions.Visibility=n==dropTarget?Visibility.Hidden:Visibility.Visible;
   }
   if(t.Tick!=null){
    t.Tick.Visibility=chosen?Visibility.Visible:Visibility.Hidden;
    AutomationProperties.SetItemStatus(t.Open,chosen?"已选择":"未选择");
   }
  }
  void Highlight(){
   for(int i=0;i<tiles.Count;i++)Paint(i);
   groupLabel.Text=selecting?"取消选择":"选择成组";
   AutomationProperties.SetName(groupMode,groupLabel.Text);
   groupMode.Background=selecting?Theme.Select:Brushes.Transparent;
   groupActions.Visibility=selecting&&!inWorkspaces?Visibility.Visible:Visibility.Collapsed;
   workspaces.Visibility=selecting&&!inWorkspaces?Visibility.Collapsed:Visibility.Visible;
   save.IsEnabled=tileGroup.IsEnabled=group.Count>=2;groupActions.Opacity=save.IsEnabled?1:.45;
   tip.Visibility=selecting?Visibility.Collapsed:Visibility.Visible;
   tip.MaxWidth=Math.Max(185,(cells.Width>0?cells.Width:Math.Max(cells.ActualWidth,643))*.5-98);
   submit.Visibility=selecting&&!inWorkspaces?Visibility.Visible:Visibility.Collapsed;submit.IsEnabled=group.Count>=2;
   submit.Opacity=submit.IsEnabled?1:.48;submitText.Text="创建窗口组   "+group.Count+" / 6";
   // Group selection intentionally survives page changes and filtering.
   // Keep the scope of all three actions visible beside their total.
   int outside=0;
   if(selecting&&!inWorkspaces&&group.Count>0){
    outside=group.Count;
    foreach(var card in tiles)if(group.Contains(card.Item))outside--;
   }
   offPage.Visibility=outside>0?Visibility.Visible:Visibility.Collapsed;
   offPage.Text=outside>0?"另有 "+outside+" 个未显示":"";
   string hidden=outside>0?"已选但未在本页显示"+Environment.NewLine+
     string.Join(Environment.NewLine,group.Where(x=>!tiles.Any(t=>t.Item==x))
       .Select(x=>string.IsNullOrWhiteSpace(x.Title)?x.App:x.Title)):null;
   offPage.ToolTip=hidden;
   AutomationProperties.SetHelpText(submit,hidden??"");
   AutomationProperties.SetHelpText(tileGroup,hidden??"");
   AutomationProperties.SetHelpText(save,hidden??"");
   tip.Text=selecting?(group.Count==6?"已选满 6 个窗口，可点按取消":"选择 2 至 6 个窗口，可跨页选择"):
    cells.ActualWidth>1040?"方向键选择　Enter 切换　拖至相邻窗口成组或靠边分屏":"拖动成组或靠边分屏　Esc 退出";
  }
  void TrackDrag(Point p){
   if(dragging<0)return;
   int old=dropTarget;string oldSplit=split;dropTarget=-1;split=null;
   var bounds=new Rect(cells.RenderSize);
   var inWindow=cells.TranslatePoint(p,(FrameworkElement)Content);
   double monitorMargin=Math.Max(0,(Platform.Area.Width-Width)*.5)+1;
   if(p.Y>=0&&p.Y<=bounds.Height&&inWindow.X>=-monitorMargin&&inWindow.X<=Width+monitorMargin){
    if(p.X<28||p.X>bounds.Width-28){
      double reach=Math.Min(116,bounds.Height*.24);
      split=(p.X<28?"left":"right")+(p.Y<reach?"-up":p.Y>bounds.Height-reach?"-down":"");
    }
    else for(int i=0;i<tiles.Count;i++){
     if(i==dragging)continue;
     var view=tiles[i].Preview;
     var local=cells.TranslatePoint(p,view);
     if(new Rect(view.RenderSize).Contains(local)){dropTarget=i;break;}
    }
   }
   if(dragPainted&&old==dropTarget&&oldSplit==split)return;
   dragPainted=true;
   edgeCue.Visibility=split==null?Visibility.Collapsed:Visibility.Visible;
   bool left=split!=null&&split.StartsWith("left",StringComparison.Ordinal);
   bool upper=split!=null&&split.EndsWith("-up",StringComparison.Ordinal);
   bool lower=split!=null&&split.EndsWith("-down",StringComparison.Ordinal);
   edgeCue.HorizontalAlignment=left?HorizontalAlignment.Left:HorizontalAlignment.Right;
   edgeCue.Height=upper||lower?Math.Max(16,bounds.Height*.5-24):Double.NaN;
   edgeCue.VerticalAlignment=upper?VerticalAlignment.Top:lower?VerticalAlignment.Bottom:VerticalAlignment.Stretch;
   if(old>=0&&old!=dropTarget)Paint(old);
   Paint(dragging);
   if(dropTarget>=0)Paint(dropTarget);
   tip.Text=split!=null?"松开后在"+(left?"左":"右")+(upper?"上角":lower?"下角":"半屏")+"排列":
    dropTarget>=0?"松开后创建两窗口组合":"拖至另一张预览成组　靠边分屏　Esc 取消";
  }
  void StopDrag(){
   if(dragging<0)return;
   dragging=dropTarget=-1;split=null;dragPainted=false;edgeCue.Visibility=Visibility.Collapsed;
   cells.Cursor=null;if(cells.IsMouseCaptured)cells.ReleaseMouseCapture();
   if(!ended)Highlight();
  }
  void CommitDrag(){
   if(ended||dragging<0||dragging>=tiles.Count)return;
   TaskItem source=tiles[dragging].Item;
   TaskItem other=dropTarget>=0&&dropTarget<tiles.Count?tiles[dropTarget].Item:null;
   string side=split;
   StopDrag();
   if(side!=null)Exit(()=>host.Do(source,side));
   else if(other!=null&&other!=source)Exit(()=>host.Group(new List<TaskItem>{source,other}));
  }
  void TileSelected(){
   if(!selecting||group.Count<2)return;
   var selected=group.ToList();Exit(()=>host.TileGroup(selected));
  }
  void SaveSelected(){
   if(!selecting||group.Count<2)return;
   string error=host.SaveWorkspace(group.ToList());
   if(error!=null){
    submitText.Text="保存失败";submit.ToolTip=error;
    var warning=new ToolTip{Content=error,PlacementTarget=save,Placement=PlacementMode.Top,StaysOpen=false};
    warning.IsOpen=true;
    var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
    timer.Tick+=(s,e)=>{timer.Stop();warning.IsOpen=false;if(!ended){submit.ToolTip=null;Highlight();}};
    timer.Start();return;
   }
   selecting=false;group.Clear();WorkspacePage(true,"已保存布局");
  }
  void WorkspacePage(bool show,string status=null){
   StopDrag();inWorkspaces=show;workPanel.Children.Clear();
   workPanel.Visibility=show?Visibility.Visible:Visibility.Collapsed;
   cells.Visibility=searchBox.Visibility=pagination.Visibility=groupMode.Visibility=show?Visibility.Collapsed:Visibility.Visible;
   workLabel.Text=show?"返回总览":"工作区";AutomationProperties.SetName(workspaces,workLabel.Text);
   if(!show){DrawPage();search.Focus();return;}
   Release();Highlight();empty.Visibility=Visibility.Collapsed;
   tip.Visibility=Visibility.Visible;tip.Text=status??"按 Esc 返回总览";
   var list=host.WorkspaceList();
   var column=new StackPanel{MaxWidth=654,Margin=new Thickness(8,14,8,16)};
   column.Children.Add(UI.Gap(UI.T("工作区",24,Theme.Text,true),10,0,0,8));
   var subtitle=UI.T(list==null?"无法读取布局文件，已保留原文件":list.Count==0?
    "在总览中点“选择成组”，选中 2 至 6 个窗口后点“保存布局”。":
    "点按布局排列已打开的窗口。同一应用的多个窗口按顺序匹配。",14,Theme.Muted);
   subtitle.TextWrapping=TextWrapping.Wrap;column.Children.Add(UI.Gap(subtitle,10,0,10,22));
   if(list!=null)for(int i=0;i<list.Count;i++){
    var pair=list[i];
    var row=new Grid{Height=61};row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(92)});
    var name=UI.T(pair.Item2,15,Theme.Text,true);name.MaxWidth=425;name.TextTrimming=TextTrimming.CharacterEllipsis;
    var mark=UI.T((i+1).ToString("00"),14,Theme.B(Theme.Accent));mark.Width=34;
    var open=UI.Btn(UI.Row(mark,name),"恢复 "+pair.Item2,()=>Exit(()=>host.RestoreWorkspace(pair.Item1)),Double.NaN,52);
    open.Padding=new Thickness(16,0,10,0);open.HorizontalContentAlignment=HorizontalAlignment.Left;
    open.Background=Theme.B(Theme.Dark?Colors.White:Colors.Black,.045);
    row.Children.Add(open);
    bool again=false;
    var label=UI.T("移除",13,Theme.Muted);
    var remove=UI.Btn(label,"移除布局 "+pair.Item2,null,84,40);
    remove.Click+=(s,e)=>{
     if(!again){again=true;label.Text="确认移除";AutomationProperties.SetName(remove,"确认移除 "+pair.Item2);return;}
     string error=host.RemoveWorkspace(pair.Item1);
     WorkspacePage(true,error??"布局已移除，原有窗口保持打开");
    };
    remove.LostKeyboardFocus+=(s,e)=>{again=false;label.Text="移除";AutomationProperties.SetName(remove,"移除布局 "+pair.Item2);};
    Grid.SetColumn(remove,1);row.Children.Add(remove);
    column.Children.Add(row);
   }
   workPanel.Children.Add(new ScrollViewer{Content=column,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
   workspaces.Focus();
  }
  void ToggleGroup(){
   if(snapshot.Count<2)return;
   selecting=!selecting;group.Clear();DrawPage();search.Focus();
  }
  void Pick(int index){
   if(index<0||index>=tiles.Count||ended)return;
   var item=tiles[index].Item;
   if(!selecting){Exit(()=>host.Do(item,"switch"));return;}
   if(!group.Remove(item)&&group.Count<6)group.Add(item);
   current=index;Highlight();
  }
  void Submit(){
   if(!selecting||group.Count<2||group.Count>6)return;
   var selected=new List<TaskItem>(group);Exit(()=>host.Group(selected));
  }
  void Turn(int delta){
   int p=page+delta;
   if(p<0||p>=PageCount)return;
   page=p;current=0;DrawPage();search.Focus();
  }
  void Move(int delta){
   if(tiles.Count==0)return;
   int target=Math.Max(0,Math.Min(results.Count-1,page*Capacity+current+delta));
   int old=current;current=target%Capacity;
   if(target/Capacity!=page){page=target/Capacity;DrawPage();}
   else if(current!=old){Paint(old);Paint(current);}
   tiles[current].Open.Focus();
  }
  void Keys(object sender,KeyEventArgs e){
   if(inWorkspaces){if(e.Key==Key.Escape){e.Handled=true;WorkspacePage(false);}return;}
   if(dragging>=0){if(e.Key==Key.Escape)StopDrag();e.Handled=true;return;}
   if(e.Key==Key.Escape){e.Handled=true;Close();return;}
   if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.F){search.Focus();search.SelectAll();}
   else if(!selecting&&tiles.Count>0&&!search.IsKeyboardFocused&&Keyboard.Modifiers==ModifierKeys.Control&&
           (e.Key==Key.Left||e.Key==Key.Right))Exit(()=>host.Do(tiles[current].Item,e.Key==Key.Left?"left":"right"));
   else if(selecting&&Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.Enter)Submit();
   else if(Keyboard.Modifiers!=ModifierKeys.None)return;
   else if(e.Key==Key.PageDown||e.Key==Key.PageUp)Turn(e.Key==Key.PageDown?1:-1);
   else if(e.Key==Key.Enter&&search.IsKeyboardFocused)Pick(current);
   else if(e.Key==Key.Down||e.Key==Key.Up)Move(e.Key==Key.Down?columns:-columns);
   else if((e.Key==Key.Left||e.Key==Key.Right)&&(!search.IsKeyboardFocused||search.Text.Length==0))Move(e.Key==Key.Left?-1:1);
   else return;
   e.Handled=true;
  }
  internal static Rect Fit(Rect rect,int width,int height){
   if(rect.Width<=8||rect.Height<=8||width<2||height<2)return Rect.Empty;
   double f=Math.Min((rect.Width-8)/width,(rect.Height-8)/height);
   int w=Math.Max(1,(int)(width*f)),h=Math.Max(1,(int)(height*f));
   return new Rect(Math.Round(rect.X+(rect.Width-w)/2),Math.Round(rect.Y+(rect.Height-h)/2),w,h);
  }
  internal void BudgetChanged(){
   if(Theme.Quiet){
    Release();
   }else QueueThumbnails();
  }
  void QueueThumbnails(){
   if(ended||scheduled||!IsVisible||Theme.Quiet||inWorkspaces)return;
   scheduled=true;
   Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
    scheduled=false;
    if(ended||!IsVisible||Theme.Quiet||inWorkspaces)return;
    var source=PresentationSource.FromVisual(this) as HwndSource;
    if(source?.CompositionTarget==null)return;
    var device=new MatrixTransform(source.CompositionTarget.TransformToDevice);
    foreach(var tile in tiles){
     try{
      uint tid=GetWindowThreadProcessId(tile.Item.Handle,out uint pid);
      if(tid==0||pid!=tile.Item.Pid||(tile.Item.OwnerThread!=0&&tile.Item.OwnerThread!=tid)){ReleaseTile(tile);continue;}
      if(tile.Token==IntPtr.Zero){
       if(DwmRegisterThumbnail(source.Handle,tile.Item.Handle,out var token)!=0)continue;
       tile.Token=token;
      }
      if(DwmQueryThumbnailSourceSize(tile.Token,out var native)!=0||native.Width<2||native.Height<2){ReleaseTile(tile);continue;}
      Rect r=device.TransformBounds(tile.Preview.TransformToAncestor(this).TransformBounds(new Rect(tile.Preview.RenderSize)));
      var fitted=Fit(r,native.Width,native.Height);
      if(fitted.IsEmpty){ReleaseTile(tile);continue;}
      // DWM_TNP_RECTDESTINATION | DWM_TNP_VISIBLE. No bitmap or clipboard capture.
      var p=new Properties{Flags=1|8,Visible=1,Destination=new Box{Left=(int)fitted.Left,Top=(int)fitted.Top,
          Right=(int)fitted.Right,Bottom=(int)fitted.Bottom}};
      if(DwmUpdateThumbnailProperties(tile.Token,ref p)==0)tile.Preview.Child.Visibility=Visibility.Hidden;
      else ReleaseTile(tile);
     }catch(InvalidOperationException){ReleaseTile(tile);}catch(ArgumentException){ReleaseTile(tile);}
    }
   }));
  }
  static void ReleaseTile(Tile tile){
   if(tile.Token!=IntPtr.Zero){DwmUnregisterThumbnail(tile.Token);tile.Token=IntPtr.Zero;}
   tile.Preview.Child.Visibility=Visibility.Visible;
  }
  void Release(){foreach(var tile in tiles)ReleaseTile(tile);}
 }
}
