using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace Prism
{
    // All history, filters and selections belong to this window. No indexing or persistent logs.
    internal sealed partial class Browser : Window
    {
        sealed class Entry
        {
            public string Name, Location, Icon, Source;
            public bool Folder,FromDisk,Today;
            public long Bytes;
            public DateTime Modified;
            // Keep only the raw fields until a row enters the viewport or
            // participates in a type sort. Never retain FileSystemInfo.
            string detail,kind;
            public string Detail {
                get {
                    if(detail==null&&FromDisk)
                        detail=Today?"今天  "+Modified.ToString("HH:mm"):Modified.ToString("yyyy-MM-dd  HH:mm");
                    return detail;
                }
                set {detail=value;}
            }
            public string Kind {
                get {
                    if(kind==null&&FromDisk){
                        int dot=Name.LastIndexOf('.');
                        kind=Folder?"文件夹":dot>=0&&dot<Name.Length-1?Name.Substring(dot+1).ToUpperInvariant():"文件";
                    }
                    return kind;
                }
                set {kind=value;}
            }
            public RecycleStore.Entry Recycled;
        }
        static Entry Place(string title, string icon, string path) =>
            new Entry { Name = title, Icon = icon, Location = path, Folder = true };

        [DllImport("shell32.dll", CharSet=CharSet.Unicode)]
        static extern int SHGetKnownFolderPath(ref Guid folder, uint flags, IntPtr token, out IntPtr path);
        static string Folder(Environment.SpecialFolder id) =>
            Environment.GetFolderPath(id, Environment.SpecialFolderOption.DoNotVerify);
        static string Downloads()
        {
            Guid key = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr p = IntPtr.Zero;
            try
            {
                if (SHGetKnownFolderPath(ref key, 0x4000, IntPtr.Zero, out p) == 0)
                    return Marshal.PtrToStringUni(p);
            }
            finally { if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p); }
            return Path.Combine(Folder(Environment.SpecialFolder.UserProfile),"Downloads");
        }

        readonly Entry[] quick = {
            Place("桌面","desktop",Folder(Environment.SpecialFolder.DesktopDirectory)),
            Place("文档","papers",Folder(Environment.SpecialFolder.MyDocuments)),
            Place("下载","download",Downloads()),
            Place("图片","picture",Folder(Environment.SpecialFolder.MyPictures)),
            Place("音乐","music",Folder(Environment.SpecialFolder.MyMusic)),
            Place("视频","video",Folder(Environment.SpecialFolder.MyVideos))
        };
        readonly string profile = Folder(Environment.SpecialFolder.UserProfile);
        sealed class Tab
        {
            public string Path, Query="";
            public Stack<string> Back=new Stack<string>(), Next=new Stack<string>();
            public bool Tiles=true, Reverse, Cascade, RevealAfterLoad, Subfolders;
            public int Group;
            public int Sort;
            public double Offset;
            public HashSet<string> Chosen=new HashSet<string>(StringComparer.Ordinal);
        }
        readonly List<Tab> tabs=new List<Tab>();
        Tab tab;
        string current=>tab.Path;
        public string CurrentFolder=>current;
        public new event Action LocationChanged;
        readonly DispatcherTimer filterDelay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(130)};
        readonly DispatcherTimer resizeDelay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(90)};
        List<Button> items=new List<Button>(),spareRows=new List<Button>();
        CancellationTokenSource pending;
        Grid root, frame, body, toolbar;
        Border rail;
        ContentControl tabStrip,pathStrip,head;
        StackPanel listing;
        ScrollViewer scroller;
        Canvas canvas;
        TextBlock status;
        TextBlock sizeCaption;
        Button sizeDown,sizeUp;
        int sizeWheel;
        TextBox input;
        List<Entry> contents=new List<Entry>(),visible=new List<Entry>();
        string failure="";
        readonly Func<double,Action<string>,Action<FrameworkElement,string>,Action<string>,FrameworkElement> Computer;
        readonly Func<string[]> DriveRoots;
        int anchor=-1,cursor=-1,tileColumns=1,first=-1;
        double contentWidth, homeWidth;
        bool ended,loading,narrow,hidden;
        enum InputMode { None, Address, Filter }
        InputMode editing;
        ControlTemplate keyTemplate;
        double TileIconSize=>Math.Round(50*Theme.FileSize/100.0,MidpointRounding.AwayFromZero);
        double ListIconSize=>24*Theme.FileSize/100.0;
        double RowHeight=>InBin?Math.Max(60,ListIconSize+24):tab.Tiles?TileIconSize+63:ListIconSize+16;
        double WindowWidth=>root!=null&&root.ActualWidth>0?root.ActualWidth:ActualWidth>0?ActualWidth:Width;

        public Browser(string startPath):this(startPath,FileArt.Computer,
            ()=>DriveInfo.GetDrives().Select(d=>d.Name).ToArray()){}
        internal Browser(string startPath,
            Func<double,Action<string>,Action<FrameworkElement,string>,Action<string>,FrameworkElement> computer,
            Func<string[]> driveRoots)
        {
            Computer=computer;DriveRoots=driveRoots;LoadFavorites();
            Title="此电脑 · Prism";
            WindowStyle=WindowStyle.None;
            PrepareMaterial();
            ShowInTaskbar=true;
            ResizeMode=ResizeMode.CanResize;
            UseLayoutRounding=true;
            SnapsToDevicePixels=true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            FontFamily = UI.Font;
            System.Windows.Documents.Typography.SetNumeralAlignment(this,FontNumeralAlignment.Tabular);
            FontSize = 15;
            Rect wa=DisplayFit.Work(this);
            MinWidth=Math.Min(496,wa.Width);
            MinHeight=Math.Min(424,wa.Height);
            DisplayFit.Position(this,DisplayFit.Files(wa));
            PreviewKeyDown+=KeyPressed;
            BindSignals();WireFolderHold();
            PreviewMouseWheel+=(s,e)=>{
                if(preview!=null||Keyboard.Modifiers!=ModifierKeys.Control)return;
                e.Handled=true;
                if(Math.Sign(e.Delta)!=Math.Sign(sizeWheel))sizeWheel=0;
                sizeWheel+=e.Delta;
                int steps=sizeWheel/120;sizeWheel%=120;
                if(steps!=0)SetFileSize(Theme.FileSize+steps*25);
            };
            filterDelay.Tick+=(s,e)=>{filterDelay.Stop();ApplyQuery();};
            refreshDelay.Tick+=(s,e)=>RefreshChanges();
            progressPulse.Tick+=(s,e)=>ShowProgress();
            resizeDelay.Tick+=(s,e)=>{resizeDelay.Stop();if(!ended)LayoutItems();};
            Deactivated+=(s,e)=>EndPointer(true);
            Closing+=(s,e)=>{
                if(Working&&Application.Current?.Dispatcher.HasShutdownStarted!=true){
                    e.Cancel=true;
                    if(status!=null)status.Text="文件操作进行中，请完成后再关闭窗口";
                }
            };
            Closed+=(s,e)=>{EndPointer(false);ended=true;fileIcons.Dispose();progressPulse.Stop();StopWatch();CancelSearch();filterDelay.Stop();resizeDelay.Stop();CancelLoad();CancelColumns();DismissPreview();};
            PreviewMouseDown+=(s,e)=>{
                if(preview!=null)return;
                if(e.ChangedButton==MouseButton.XButton1){GoBack();e.Handled=true;}
                if(e.ChangedButton==MouseButton.XButton2){GoForward();e.Handled=true;}
            };
            SizeChanged+=(s,e)=>ClipSurface();
            StateChanged+=(s,e)=>{
                WatchVisibility();
                if(WindowState==WindowState.Minimized)ReleaseDetail();
                if(root!=null&&WindowState!=WindowState.Minimized){
                    RefreshPreviewColumn();
                    Recoat();
                }
            };
            OpenTab(startPath);
        }

        static Grid At(Grid grid, UIElement item, int col=0, int row=0)
        {
            Grid.SetRow(item,row); Grid.SetColumn(item,col); grid.Children.Add(item); return grid;
        }
        static Grid Columns(params double[] widths)
        {
            var g=new Grid();
            foreach(double w in widths)g.ColumnDefinitions.Add(new ColumnDefinition {
                Width=w<0?new GridLength(1,GridUnitType.Star):new GridLength(w)
            });
            return g;
        }
        static TextBlock Label(string text, double size=15, bool quiet=false, bool bold=false)
        {
            return new TextBlock {Text=text,Foreground=quiet?Theme.Muted:Theme.Text,
                FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        }
        static readonly DependencyProperty RowCurve=DependencyProperty.RegisterAttached("RowCurve",typeof(CornerRadius),typeof(Browser),new FrameworkPropertyMetadata(new CornerRadius(10)));
        static ControlTemplate FlatTemplate()
        {
            var template=new ControlTemplate(typeof(Button));
            var border=new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty,new TemplateBindingExtension(RowCurve));
            border.SetValue(Border.BorderThicknessProperty,new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            border.AppendChild(presenter);
            template.VisualTree=border;
            border.Name="surface";
            void Add(DependencyProperty property, DependencyProperty target, object value)
            {
                var trig=new Trigger{ Property=property,Value=true };
                trig.Setters.Add(new Setter(target,value,"surface"));template.Triggers.Add(trig);
            }
            Add(IsMouseOverProperty,Border.BorderBrushProperty,Theme.Rim);
            Add(IsKeyboardFocusedProperty,Border.BorderBrushProperty,Theme.B(Theme.Accent));
            Add(ButtonBase.IsPressedProperty,Border.BackgroundProperty,Theme.Select);
            return template;
        }
        Button ActionKey(string label, object content, Action operation=null, double w=double.NaN, double h=36)
        {
            var b=new Button {Template=keyTemplate,Background=Brushes.Transparent,BorderBrush=Brushes.Transparent,BorderThickness=new Thickness(1),
                Content=content,Width=w,Height=h,Foreground=Theme.Text,
                HorizontalContentAlignment=HorizontalAlignment.Center,Cursor=Cursors.Hand};
            AutomationProperties.SetName(b,label);
            if(operation!=null)b.Click+=(s,e)=>operation();
            return b;
        }
        Button Tool(string title,string symbol, Action action, bool enabled=true, bool active=false)
        {
            var mark=UI.Icon(symbol,18,active?Theme.B(Theme.Accent):Theme.Text);
            FrameworkElement face=mark;
            if(active)
            {
                // Keep the selected view in the toolbar plane. The marker
                // remains visible without relying on hue or hover.
                face=UI.Surface(new Border{Background=Theme.Select,CornerRadius=new CornerRadius(8)},mark);
                face.Width=32;face.Height=27;
            }
            var b=UI.Btn(face,title,action,36,36,10,!active);
            b.ToolTip=title;b.IsEnabled=enabled;
            b.Opacity=enabled?1:.32;
            return b;
        }

        void ClipSurface()
        {
            if(root==null)return;
            double r=FrameRadius;
            root.Clip=new RectangleGeometry(new Rect(0,0,root.ActualWidth,root.ActualHeight),r,r);
        }
        void Zoom(){
            if(Immersive)ToggleFullscreen();
            else WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
        }
        void MoveTitle(object sender,MouseButtonEventArgs e)
        {
            if(e.ChangedButton!=MouseButton.Left||e.ButtonState!=MouseButtonState.Pressed||e.Handled)return;
            if(e.ClickCount==2)Zoom();
            else if(!Immersive&&WindowState!=WindowState.Maximized)
            {
                try { DragMove(); } catch(InvalidOperationException){}
            }
        }
        void Shortcut(Panel side,string title,string icon,string location,bool compact)
        {
            bool active=String.Equals(current,location,StringComparison.OrdinalIgnoreCase);
            FrameworkElement mark=icon=="drive"?FileArt.Icon(location,true,compact?23:21):UI.Icon(icon,compact?21:19,Theme.Text);
            if(icon=="drive"&&compact){
                mark=UI.Row(mark,UI.Gap(Label(title,12,false,true),5));
                mark.HorizontalAlignment=HorizontalAlignment.Center;
            }
            FrameworkElement content=mark;
            if(!compact)
            {
                var row=Columns(32,-1);row.Margin=new Thickness(13,0,11,0);
                mark.HorizontalAlignment=HorizontalAlignment.Left;
                At(row,mark);At(row,Label(title,15,false,active),1);
                content=row;
            }
            if(active){
                var selected=new Grid();
                selected.Children.Add(content);
                selected.Children.Add(new Border{Width=2.5,Height=14,CornerRadius=new CornerRadius(1.25),
                    Background=Theme.B(Theme.Accent),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(4,0,0,0),IsHitTestVisible=false});
                content=selected;
            }
            var b=ActionKey(title,content,()=>{if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control))OpenTab(location);else NavigateTo(location);},compact?46:double.NaN,compact?33:34);
            if(compact){b.ToolTip=title;b.HorizontalAlignment=HorizontalAlignment.Center;}
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            if(active)b.Background=Theme.Select;
            b.PreviewMouseUp+=(s,e)=>{if(e.ChangedButton==MouseButton.Middle){e.Handled=true;OpenTab(location);}};
            b.PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;FolderMenu(b,location);};
            BindDestination(b,location);
            b.Margin=new Thickness(0,1,0,1);side.Children.Add(b);
        }
        static Brush SidebarTint()
        {
            var tint=Theme.Blend(Theme.Sea,Theme.Sky,.34);
            var light=Theme.Blend(tint,Colors.White,.32);
            Color alpha(Color color,byte value){color.A=value;return color;}
            var brush=new LinearGradientBrush{StartPoint=new Point(.06,0),EndPoint=new Point(.45,1)};
            brush.GradientStops.Add(new GradientStop(alpha(light,Theme.Dark?(byte)23:(byte)31),0));
            brush.GradientStops.Add(new GradientStop(alpha(tint,15),.23));
            brush.GradientStops.Add(new GradientStop(alpha(tint,9),.59));
            brush.GradientStops.Add(new GradientStop(alpha(tint,14),1));
            brush.Freeze();
            return brush;
        }
        Grid Sidebar(bool small)
        {
            double pad=small?4:15;
            var panel=Rows(66,-1,52);
            panel.Background=Brushes.Transparent;panel.MouseLeftButtonDown+=MoveTitle;
            var lights=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(pad,0,pad,0)};
            Signals(lights,small);At(panel,lights);
            var side=new StackPanel{Margin=new Thickness(pad,0,pad,0)};
            void Category(string title){
                if(small)side.Children.Add(new Border{Height=1,Margin=new Thickness(16,8,16,8),Background=Theme.Line});
                else side.Children.Add(UI.Gap(Label(title,12,true),14,11,0,6));
            }
            Category("个人收藏");
            Shortcut(side,"快速访问","star",FileRoute.Access,small);
            Shortcut(side,"个人文件夹","home",profile,small);
            foreach(var p in quick.Where(p=>!string.IsNullOrEmpty(p.Location)))
                Shortcut(side,p.Name,p.Icon,p.Location,small);
            foreach(var path in favorites.Where(x=>!quick.Any(q=>String.Equals(q.Location,x,StringComparison.OrdinalIgnoreCase))&&
                !String.Equals(profile,x,StringComparison.OrdinalIgnoreCase)))Shortcut(side,Heading(path),"pin",path,small);
            Category("位置");
            Shortcut(side,"此电脑","desktop",null,small);
            Shortcut(side,"回收站","trash",RecycleStore.Location,small);
            var device=UI.Btn(small?(UIElement)UI.Icon("mobile-device",20,Theme.Muted):
                UI.Row(UI.Gap(UI.Icon("mobile-device",20,Theme.Muted),12),UI.Gap(Label("便携设备",14),10)),
                "便携设备",()=>OpenCatalog(),small?56:168,36,8);
            if(!small)device.HorizontalContentAlignment=HorizontalAlignment.Left;
            device.ToolTip="浏览手机或平板";side.Children.Add(device);
            // Only inspect the assigned root letters here. FileArt loads volume metadata off-thread.
            try{
                foreach(string path in DriveRoots())Shortcut(side,path.TrimEnd('\\'),"drive",path,small);
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            At(panel,new ScrollViewer{Content=side,Focusable=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled},0,1);
            var go=small?Tool("前往文件夹  Ctrl + L","folder",()=>Edit(InputMode.Address)):
                UI.Btn(UI.Row(UI.Icon("folder",17,Theme.Muted),UI.Gap(Label("前往文件夹",13,true),10),UI.Gap(Label("Ctrl L",11,true),19)),
                    "前往文件夹",()=>Edit(InputMode.Address),158);
            At(panel,go,0,2);return panel;
        }
        static Grid Rows(params double[] heights){
            var g=new Grid();
            foreach(double h in heights)g.RowDefinitions.Add(new RowDefinition{
                Height=h<0?new GridLength(1,GridUnitType.Star):new GridLength(h)});
            return g;
        }
        string Heading(string path){
            if(path==null)return "此电脑";
            if(path==FileRoute.Access)return "快速访问";
            if(path==RecycleStore.Location)return "回收站";
            if(path==profile)return "个人文件夹";
            return quick.FirstOrDefault(p=>p.Location==path)?.Name??new DirectoryInfo(path).Name;
        }
        static ControlTemplate scrollTemplate,horizontalScroll;
        static Style ScrollStyle(){
            // A fixed, locally defined template. No paths or file names enter the XAML.
            // Size the painted stripe separately. The entire system track width
            // remains draggable, even when ScrollViewer enforces a wider template.
            const string markup=@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
                <Grid Background='Transparent'>
                 <Track x:Name='PART_Track' Orientation='Vertical' IsDirectionReversed='True'>
                  <Track.DecreaseRepeatButton><RepeatButton Opacity='0' Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton>
                  <Track.Thumb><Thumb Background='{TemplateBinding Foreground}'>
                   <Thumb.Template><ControlTemplate TargetType='Thumb'>
                    <Grid Background='Transparent'>
                     <Border x:Name='ink' CornerRadius='4' Margin='0,1,0,1' MaxWidth='4' Opacity='.38' Background='{TemplateBinding Background}'/>
                    </Grid>
                    <ControlTemplate.Triggers>
                     <Trigger Property='IsMouseOver' Value='True'>
                      <Setter TargetName='ink' Property='MaxWidth' Value='6'/>
                      <Setter TargetName='ink' Property='Opacity' Value='.65'/>
                     </Trigger>
                     <Trigger Property='IsDragging' Value='True'>
                      <Setter TargetName='ink' Property='MaxWidth' Value='7'/>
                      <Setter TargetName='ink' Property='Opacity' Value='.9'/>
                     </Trigger>
                    </ControlTemplate.Triggers>
                   </ControlTemplate></Thumb.Template>
                  </Thumb></Track.Thumb>
                  <Track.IncreaseRepeatButton><RepeatButton Opacity='0' Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton>
                 </Track>
                </Grid></ControlTemplate>";
            var style=new Style(typeof(ScrollBar));
            if(scrollTemplate==null)scrollTemplate=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(markup);
            style.Setters.Add(new Setter(Control.TemplateProperty,scrollTemplate));
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty,8.0));
            style.Setters.Add(new Setter(Control.ForegroundProperty,Theme.Muted));
            if(horizontalScroll==null)horizontalScroll=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
               markup.Replace("Orientation='Vertical' IsDirectionReversed='True'","Orientation='Horizontal' IsDirectionReversed='False'")
                .Replace("PageUpCommand","PageLeftCommand").Replace("PageDownCommand","PageRightCommand")
                .Replace("0,1,0,1","1,0,1,0").Replace("MaxWidth","MaxHeight"));
            var horizontal=new Trigger{Property=ScrollBar.OrientationProperty,Value=Orientation.Horizontal};
            horizontal.Setters.Add(new Setter(FrameworkElement.WidthProperty,double.NaN));
            horizontal.Setters.Add(new Setter(FrameworkElement.HeightProperty,10.0));
            horizontal.Setters.Add(new Setter(Control.TemplateProperty,horizontalScroll));
            style.Triggers.Add(horizontal);
            return style;
        }
        public void RefreshTheme(){
            CancelColumns();
            if(ended)return;
            EndPointer(false);
            double width=WindowWidth;
            if(scroller!=null&&canvas!=null)tab.Offset=scroller.VerticalOffset;
            DismissPreview();keyTemplate=FlatTemplate();
            root=new Grid {SnapsToDevicePixels=true};
            root.Resources[typeof(ScrollBar)]=ScrollStyle();
            ApplyMaterial();root.Children.Add(Coating());
            frame=Columns(208,-1);frame.Margin=new Thickness(2);root.Children.Add(frame);
            rail=new Border{Background=SidebarTint(),BorderBrush=Theme.Line,BorderThickness=new Thickness(0,0,Glass.Hairline(VisualTreeHelper.GetDpi(this).DpiScaleX),0)};
            At(frame,rail);
            body=Rows(66,0,38,0,-1,38);At(frame,body,1);
            tabStrip=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            pathStrip=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            head=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            At(body,tabStrip,0,1);At(body,pathStrip,0,2);At(body,head,0,3);
            listing=new StackPanel{Background=Brushes.Transparent};
            scroller=new ScrollViewer{Content=listing,Focusable=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Background=Brushes.Transparent};
            scroller.ScrollChanged+=(s,e)=>{if(s==scroller&&canvas!=null){PaintRows();RepaintBand();}};
            scroller.MouseRightButtonUp+=(s,e)=>{if(!e.Handled&&current!=null&&!loading&&failure==""){ClearSelection();Context(scroller);e.Handled=true;}};
            scroller.MouseLeftButtonDown+=(s,e)=>{if(!e.Handled&&current!=null){ClearSelection();scroller.Focus();}};
            scroller.AllowDrop=!InBin&&!InAccess;
            scroller.DragOver+=(s,e)=>DragOverFolder(e,current);
            scroller.Drop+=(s,e)=>DropOn(e,current);
            At(body,scroller,0,4);
            WirePointer();
            CreateColumns();
            status=Label("",12,true);
            var footer=Columns(-1,0,140);
            footer.ColumnDefinitions[1].Width=GridLength.Auto;
            undoButton=UI.Label("撤销",RevertLast,55,29);
            undoButton.ToolTip="撤销上一次移动或重命名  Ctrl + Z";
            At(footer,status);At(footer,undoButton,1);At(footer,SizeControls(),2);
            At(body,footer,0,5);
            var grip=new Thumb{Width=18,Height=18,Cursor=Cursors.SizeNWSE,VerticalAlignment=VerticalAlignment.Bottom,
                HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,0,4,4),Opacity=.01,Focusable=false};
            grip.DragDelta+=(s,e)=>{if(!Immersive&&WindowState==WindowState.Normal){
                Width=Math.Max(MinWidth,ActualWidth+e.HorizontalChange);
                Height=Math.Max(MinHeight,ActualHeight+e.VerticalChange);
            }};
            root.Children.Add(grip);
            root.SizeChanged+=(s,e)=>{
                if(s!=root)return; ClipSurface();
                if(e.WidthChanged&&Math.Abs(e.NewSize.Width-(contentWidth+(narrow?112:262)))>0.5)Reflow(e.NewSize.Width);
            };
            toolbar=null;canvas=null;homeWidth=0;
            Reflow(width,true);Content=root;ClipSurface();Populate();
            if(editing!=InputMode.None)Edit(editing);
        }
        void Reflow(double width,bool reset=false){
            bool small=width<758;
            double railWidth=small?86:208, pad=small?11:25;
            contentWidth=width-railWidth-4-2*pad;
            if(reset||narrow!=small){
                narrow=small;
                frame.ColumnDefinitions[0].Width=new GridLength(railWidth);
                rail.Child=Sidebar(small);
                selectionLayer.Margin=scroller.Margin=new Thickness(pad,0,pad,0);
                status.Margin=new Thickness(pad+9,0,pad,5);
                tabStrip.Margin=pathStrip.Margin=head.Margin=new Thickness(pad,0,pad,0);
            }
            ArrangeColumns(pad);UpdateBar();
            if(!reset){
                if(current==null||InAccess){resizeDelay.Stop();resizeDelay.Start();}
                else LayoutItems();
            }
        }
        void UpdateBar(){
            if(toolbar!=null)body.Children.Remove(toolbar);
            bool compact=contentWidth<475;
            bool cleanHome=(current==null||InBin||InAccess)&&editing==InputMode.None;
            double controls=cleanHome?36:compact?0:DirectoryView?119:0;
            toolbar=Columns(33,33,33,-1,controls,35,35,35);
            toolbar.Margin=new Thickness(narrow?8:17,0,narrow?9:21,0);
            toolbar.Background=Brushes.Transparent;toolbar.MouseLeftButtonDown+=MoveTitle;
            At(toolbar,Tool("后退  Alt + ←","left",GoBack,tab.Back.Count>0));
            At(toolbar,Tool("前进  Alt + →","right",GoForward,tab.Next.Count>0),1);
            At(toolbar,Tool("上一级  Alt + ↑","up",GoUp,current!=null),2);
            string caption=Heading(current)+(tab.Group>0?" · "+groupNames[tab.Group]:"");
            var title=Label(caption,compact?16:19,false,true);
            title.Margin=new Thickness(9,0,8,0);title.ToolTip=current;
            if(DesktopView){
                var face=Columns(-1,24);At(face,title);At(face,UI.Icon("down",15,Theme.Muted),1);
                Button selector=null;
                selector=ActionKey("桌面分类 · "+groupNames[tab.Group],face,()=>Menu(selector,add=>{
                    for(int i=0;i<groupNames.Length;i++){int group=i;add((i==tab.Group?"✓  ":"    ")+groupNames[i],()=>DesktopGroup(group));}
                }));
                selector.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                selector.ToolTip="按类型查看桌面，不会移动文件";
                At(toolbar,selector,3);
            }else At(toolbar,title,3);
            if(cleanHome)At(toolbar,Tool("刷新  F5","refresh",Reload),4);
            if(!compact&&current!=null&&!InBin&&!InAccess){
                var v=UI.Row(Tool("图标  Ctrl + 1","grid",()=>SetView(true),true,tab.Tiles),
                    Tool("列表  Ctrl + 2","list",()=>SetView(false),true,!tab.Tiles&&!Cascading),
                    Tool("分栏  Ctrl + 3","columns",SetColumns,true,Cascading));
                v.HorizontalAlignment=HorizontalAlignment.Left;At(toolbar,v,4);
            }
            var plus=UI.Btn(Label("+",23),"新建标签页",()=>OpenTab(null),33,34);
            plus.ToolTip="新建标签页  Ctrl + T";At(toolbar,plus,5);
            Button more=null;
            more=Tool("更多操作","more",()=>More(more));At(toolbar,more,6);
            At(toolbar,Tool("筛选当前位置  Ctrl + F","search",()=>Edit(InputMode.Filter),true,editing==InputMode.Filter),7);
            At(body,toolbar);
            body.RowDefinitions[1].Height=new GridLength(tabs.Count>1?40:0);
            tabStrip.Content=tabs.Count>1?TabsRow():null;
            body.RowDefinitions[2].Height=new GridLength(cleanHome?(InBin?0:19):38);
            if(editing==InputMode.None)pathStrip.Content=cleanHome?null:Crumbs();
            UpdateHeaders();
        }
        UIElement TabsRow(){
            int capacity=Math.Max(2,(int)(contentWidth-70)/125);
            int firstTab=Math.Max(0,Math.Min(tabs.Count-capacity,tabs.IndexOf(tab)-capacity/2));
            int count=Math.Min(capacity,tabs.Count);
            var row=Columns(firstTab>0?32:0,-1,firstTab+count<tabs.Count?32:0);
            if(firstTab>0)At(row,Tool("前面的标签页","left",()=>Switch(tabs[firstTab-1])));
            if(firstTab+count<tabs.Count)At(row,Tool("后面的标签页","right",()=>Switch(tabs[firstTab+count])),2);
            var cells=new UniformGrid{Rows=1,Columns=count};At(row,cells,1);
            foreach(var t in tabs.Skip(firstTab).Take(count)){
                var cell=Columns(-1,27);
                var name=Heading(t.Path);
                var b=ActionKey(name,UI.Gap(Label(name,13,t!=tab,t==tab),6,0,1),()=>Switch(t),double.NaN,30);
                b.ToolTip=t.Path??name;
                BindDestination(b,t.Path);
                b.PreviewMouseUp+=(s,e)=>{if(e.ChangedButton==MouseButton.Middle){e.Handled=true;CloseTab(t);}};
                At(cell,b);At(cell,UI.Symbol("close","关闭标签页",()=>CloseTab(t),24,26,14),1);
                var tile=new Border{Child=cell,Background=t==tab?Theme.Select:Brushes.Transparent,
                    CornerRadius=new CornerRadius(8),Margin=new Thickness(2,2,2,5)};
                cells.Children.Add(tile);BindTabMovement(b,t,tile,cells);
            }
            return row;
        }
        UIElement Crumbs(){
            var row=Columns(-1,34);
            var chain=UI.Row();chain.ClipToBounds=true;
            var dirs=new List<string>();
            for(var d=current==null||InAccess||InBin?null:new DirectoryInfo(current);d!=null;d=d.Parent)dirs.Add(d.FullName);
            int max=Math.Max(1,(int)((contentWidth-118)/122));
            void AddCrumb(string title,string path,bool omitted=false){
                if(chain.Children.Count>0)chain.Children.Add(UI.Icon("right",13,Theme.Muted));
                var b=ActionKey(title,UI.Gap(Label(title,13,path!=current),7,0,7),
                    ()=>{if(omitted||path==current)Edit(InputMode.Address);else NavigateTo(path);},double.NaN,29);
                b.MaxWidth=path==null?70:107;
                b.ToolTip=omitted?"编辑路径":path??"此电脑";
                if(!omitted)BindDestination(b,path);
                if(!omitted)b.MouseRightButtonUp+=(s,e)=>{e.Handled=true;FolderMenu(b,path);};
                chain.Children.Add(b);
            }
            AddCrumb("此电脑",null);
            if(dirs.Count>max)AddCrumb("…",null,true);
            foreach(var path in dirs.Take(max).Reverse()){
                if(Cascading&&path==current&&tabs.Count>1)continue;
                AddCrumb(Heading(path),path);
            }
            chain.HorizontalAlignment=HorizontalAlignment.Left;
            row.Background=Brushes.Transparent;row.MouseLeftButtonDown+=(s,e)=>{if(!e.Handled)Edit(InputMode.Address);};
            At(row,chain);At(row,Tool("刷新  F5","refresh",Reload),1);
            return row;
        }
        void Edit(InputMode mode){
            bool clear=mode!=InputMode.Filter&&tab.Query.Length!=0;
            editing=mode;input=null;
            if(clear){CancelSearch();tab.Query="";filterDelay.Stop();ClearSelection();tab.Offset=0;Populate();}
            UpdateBar();
            if(mode==InputMode.None){scroller.Focus();return;}
            bool scope=mode==InputMode.Filter&&DirectoryView;
            var row=Columns(31,-1,scope?98:0,33);
            if(scope)At(row,ScopeButton(),2);
            At(row,UI.Icon(mode==InputMode.Address?"folder":"search",17,Theme.Muted));
            input=new TextBox{FontSize=14,VerticalContentAlignment=VerticalAlignment.Center,Background=Brushes.Transparent,
                BorderThickness=new Thickness(0),Foreground=Theme.Text,CaretBrush=Theme.Text,
                Text=mode==InputMode.Address?current??"":tab.Query};
            AutomationProperties.SetName(input,mode==InputMode.Address?"文件夹路径":scope&&tab.Subfolders?"搜索所有子文件夹":"按名称筛选当前位置");
            var placeholder=Label(mode==InputMode.Filter?scope&&tab.Subfolders?"按名称搜索":"按名称筛选当前位置":"输入文件或文件夹路径",13,true);
            placeholder.IsHitTestVisible=false;
            placeholder.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            input.TextChanged+=(s,e)=>{
                if(s!=input)return;
                placeholder.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
                if(editing==InputMode.Filter){
                    CancelSearch();tab.Query=input.Text.Trim();tab.Offset=0;ClearSelection();
                    filterDelay.Stop();filterDelay.Interval=TimeSpan.FromMilliseconds(Deep?285:130);filterDelay.Start();
                }
            };
            At(row,input,1);At(row,placeholder,1);At(row,UI.Symbol("close","退出  Esc",()=>Edit(InputMode.None),30,29,16),3);
            pathStrip.Content=new Border{Child=row,BorderThickness=new Thickness(1),BorderBrush=Theme.Rim,
                Background=Theme.Hover,CornerRadius=new CornerRadius(9),Height=33};
            input.Focus();input.SelectAll();
        }

        bool Normalize(ref string path){
            if(path==RecycleStore.Location||path==FileRoute.Access)return true;
            if(string.IsNullOrWhiteSpace(path)){path=null;return true;}
            try{
                if(path.StartsWith("shell:",StringComparison.OrdinalIgnoreCase)||path.StartsWith("::{",StringComparison.Ordinal)||
                   path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)){
                    if(!FileRoute.Resolve(path,out var target,out _))throw new ArgumentException();
                    path=target;
                    if(path==null||path==RecycleStore.Location||path==FileRoute.Access)return true;
                }
                path=path.Replace('/','\\');
                if(path.IndexOf(':',2)>=0||path.IndexOfAny(new[]{'"','?','*','>','<','|'})>=0||path.StartsWith(@"\\.\")||path.StartsWith(@"\\?\")||
                   !(path.StartsWith(@"\\")||path.Length>=3&&path[1]==':'&&path[2]=='\\'))throw new ArgumentException();
                var d=new DirectoryInfo(path);
                path=d.Parent==null?d.FullName:d.FullName.TrimEnd('\\');
                return true;
            }catch(Exception){if(status!=null)status.Text="请输入完整的文件夹路径。";return false;}
        }
        public void OpenTab(string path){
            if(ended)return;
            if(!Normalize(ref path)){if(tab!=null)return;path=null;}
            var t=new Tab{Path=path,Tiles=tab?.Tiles??true,Cascade=tab?.Cascade??false};
            tabs.Add(t);Switch(t);
        }
        void Switch(Tab next){
            if(tab==next)return;
            if(tab!=null)tab.Offset=scroller.VerticalOffset;
            tab=next;LoadLocation();
        }
        void CloseTab(Tab t){
            int i=tabs.IndexOf(t);if(i<0)return;
            if(tabs.Count==1){Close();return;}
            tabs.RemoveAt(i);
            if(tab==t)Switch(tabs[Math.Min(i,tabs.Count-1)]);else UpdateBar();
        }
        public void NavigateTo(string path){
            if(ended||!Normalize(ref path))return;
            if(path!=current){tab.Back.Push(current);tab.Next.Clear();}
            Visit(path);
        }
        void Visit(string path){
            tab.Path=path;tab.Group=0;tab.Query="";tab.Chosen.Clear();tab.Offset=0;LoadLocation();
        }
        void GoBack(){if(tab.Back.Count>0){tab.Next.Push(current);Visit(tab.Back.Pop());}}
        void GoForward(){if(tab.Next.Count>0){tab.Back.Push(current);Visit(tab.Next.Pop());}}
        void GoUp(){
            if(current==null)return;
            string here=current;bool select=Cascading;
            NavigateTo(InBin||InAccess?null:Directory.GetParent(current)?.FullName);
            if(select&&current!=null)SelectAfterLoad(here);
        }
        void LoadLocation(){
            canvas=null;cursor=anchor=-1;input=null;
            editing=tab.Query==""?InputMode.None:InputMode.Filter;
            Title=Heading(current)+" · Prism";
            Reload();
            LocationChanged?.Invoke();
        }
        void CancelLoad(){
            CancelOrder();
            if(pending!=null){pending.Cancel();pending.Dispose();pending=null;}
        }
        async void Reload(){
            if(ended)return;
            CancelLoad();CancelSearch();StopWatch();filterDelay.Stop();
            if(canvas!=null)tab.Offset=scroller.VerticalOffset;
            string folder=current;
            if(InBin)tab.Chosen.Clear();
            sorted=null;contents=new List<Entry>();loading=folder!=null||tab.Query!="";failure="";
            if(InAccess){contents=AccessItems();loading=false;}
            RefreshTheme();
            if(!loading)return;
            ListenForChanges();
            pending=new CancellationTokenSource();
            var token=pending.Token;
            string message="";bool show=hidden;
            var result=new List<Entry>();bool revealFile=false;
            var order=DirectoryView?new RowOrder(tab):null;
            try{
                result=folder==RecycleStore.Location?await ReadBin(token).ConfigureAwait(false):
                    await Task.Run(()=>{
                        if(folder!=null&&File.Exists(folder)){revealFile=true;return new List<Entry>();}
                        var rows=ReadDirectory(folder,token,show);
                        return order==null?rows:order.Prepare(rows,token);
                    },token).ConfigureAwait(false);
            }
            catch(OperationCanceledException){if(token.IsCancellationRequested)return;message="读取已取消，请刷新";}
            catch(UnauthorizedAccessException){message="没有读取权限";}
            catch(DirectoryNotFoundException){message="找不到此文件夹，请检查路径";}
            catch(PathTooLongException){message="路径过长，请使用 Windows 资源管理器";}
            catch(Exception){message="暂时无法读取此位置，请检查连接后刷新";}
            if(folder==RecycleStore.Location&&message!="")message="无法读取回收站，请刷新或打开系统回收站";
            if(token.IsCancellationRequested||Dispatcher.HasShutdownStarted)return;
            _=Dispatcher.BeginInvoke(new Action(()=>{
                if(ended||token.IsCancellationRequested)return;
                if(revealFile){
                    Visit(Path.GetDirectoryName(folder));SelectAfterLoad(folder);return;
                }
                contents=result;sorted=order;failure=message;loading=false;
                if(folder!=null&&!InBin&&failure=="")RecordFolder(folder);
                if(folder==null)contents.InsertRange(0,quick.Where(p=>!string.IsNullOrEmpty(p.Location)));
                if(Deep&&failure=="")ApplyQuery();else Populate();
            }));
        }
        internal bool Working=>restoring||FileActions.Busy;
        static List<Entry> ReadDirectory(string dir,CancellationToken token,bool show,int max=int.MaxValue,bool foldersOnly=false)
        {
            var entries=new List<Entry>();
            if(dir==null)
            {
                foreach(var d in DriveInfo.GetDrives())
                {
                    token.ThrowIfCancellationRequested();
                    try{
                        var kind=d.DriveType;
                        string label=kind==DriveType.Network?"网络驱动器":kind==DriveType.Removable?"可移动磁盘":
                                     kind==DriveType.CDRom?"光驱":"本地磁盘";
                        var record=Place(label+"  "+d.Name.TrimEnd('\\'),"archive",d.Name);
                        if(kind==DriveType.Fixed&&d.IsReady)
                            record.Detail=String.Format(CultureInfo.CurrentCulture,"{0:N1} GB 可用",d.AvailableFreeSpace/1073741824d);
                        entries.Add(record);
                    }catch(IOException){}catch(UnauthorizedAccessException){}
                }
                return entries;
            }
            DateTime today=DateTime.Today;
            foreach(var e in new DirectoryInfo(dir).EnumerateFileSystemInfos())
            {
                token.ThrowIfCancellationRequested();
                if((e.Attributes&FileAttributes.System)!=0||!show&&(e.Attributes&FileAttributes.Hidden)!=0)continue;
                bool folder=(e.Attributes&FileAttributes.Directory)!=0;
                if(foldersOnly&&!folder)continue;
                entries.Add(DiskEntry(e,folder,today));
                if(entries.Count>=max)break;
            }
            return entries;
        }
        static readonly string[] SizeUnits={"B","KB","MB","GB","TB","PB"};
        static string Bytes(long n){
            int i=0;double b=n;
            while(b>=1024&&i<SizeUnits.Length-1){b/=1024;i++;}
            return b.ToString("0.#")+" "+SizeUnits[i];
        }
        FrameworkElement SizeControls(){
            sizeCaption=Label("",12,true,true);
            Button picker=null;
            picker=UI.Btn(sizeCaption,"选择图标大小",()=>SizeMenu(picker),52,27,7);
            picker.ToolTip="图标大小   Ctrl + 滚轮   ·   Ctrl + 0 恢复默认";
            sizeDown=UI.Btn(Label("−",17,true),"缩小图标",()=>SetFileSize(Theme.FileSize-25),28,27,7);
            sizeUp=UI.Btn(Label("+",17,true),"放大图标",()=>SetFileSize(Theme.FileSize+25),28,27,7);
            sizeDown.ToolTip="缩小图标   Ctrl + −";sizeUp.ToolTip="放大图标   Ctrl + +";
            DisplayFileSize();
            return UI.Gap(UI.Row(sizeDown,picker,sizeUp),0,0,26,5);
        }
        void DisplayFileSize(){
            sizeCaption.Text=Theme.FileSize+"%";
            sizeDown.IsEnabled=Theme.FileSize>75;sizeUp.IsEnabled=Theme.FileSize<150;
            sizeDown.Opacity=sizeDown.IsEnabled?1:.36;sizeUp.Opacity=sizeUp.IsEnabled?1:.36;
        }
        void SizeMenu(FrameworkElement owner){
            Menu(owner,add=>{
                foreach(int value in new[]{75,100,125,150}){
                    string name=value==75?"小图标":value==100?"标准图标":value==125?"大图标":"特大图标";
                    add((value==Theme.FileSize?"✓  ":"    ")+name+"    "+value+"%",()=>SetFileSize(value));
                }
            });
        }
        void SetFileSize(int value){
            value=Math.Max(75,Math.Min(150,25*((value+12)/25)));
            if(ended||value==Theme.FileSize)return;
            // Anchor the first visible item or the current selection, even when
            // changing the number of columns. Keep the filter and focus intact.
            double y=scroller.VerticalOffset;
            int index=Math.Max(0,(int)(y/RowHeight))*tileColumns;
            double selectedY=cursor/tileColumns*RowHeight;
            if(cursor>=0&&selectedY>=y&&selectedY<y+scroller.ViewportHeight)index=cursor;
            double pos=index/tileColumns*RowHeight-y;
            Theme.FileSize=value;Theme.SaveFileSize();
            DisplayFileSize();
            homeWidth=0;UpdateHeaders();LayoutItems();
            if(canvas!=null){
                tab.Offset=Math.Max(0,index/tileColumns*RowHeight-pos);
                scroller.ScrollToVerticalOffset(tab.Offset);
            }
        }
        void SetView(bool tiles){
            if(InBin)return;
            bool was=Cascading;
            tab.Tiles=tiles;tab.Cascade=false;
            if(was)RefreshTheme();else {UpdateBar();LayoutItems();}
            Reveal();
        }
        static readonly string[] sortNames={"名称","修改日期","大小","种类"};
        void SortBy(int mode){
            tab.Reverse=tab.Sort==mode?!tab.Reverse:mode==1;
            tab.Sort=mode;tab.Offset=0;UpdateHeaders();ApplyOrder();
        }
        Grid DetailsGrid()=>Columns(ListIconSize+12,-1,contentWidth<435?0:146,82,contentWidth<610?0:92);
        void UpdateHeaders(){
            if(InBin){BinHeader();return;}
            binRestore=binEmpty=null;
            if(Cascading){ColumnHeaders();return;}
            bool show=!tab.Tiles&&current!=null&&!InAccess;
            body.RowDefinitions[3].Height=new GridLength(show?33:0);
            if(!show){head.Content=null;return;}
            var g=DetailsGrid();g.Margin=new Thickness(0,0,21,0);
            for(int i=0;i<4;i++){
                if(g.ColumnDefinitions[i+1].Width.Value==0)continue;
                int mode=i;
                var l=Label(sortNames[i]+(i==tab.Sort?tab.Reverse?"  ↓":"  ↑":""),12,true);
                var b=ActionKey(sortNames[i],l,()=>SortBy(mode),double.NaN,27);
                b.HorizontalContentAlignment=HorizontalAlignment.Left;
                At(g,b,i+1);
            }
            head.Content=new Border{Child=g,BorderThickness=new Thickness(0,0,0,1),BorderBrush=Theme.Line};
        }
        bool Home=>(current==null||InAccess)&&tab.Query.Length==0;
        void Populate(){
            if(ended)return;
            EndPointer(false);
            cursor=anchor=-1;
            visible=ViewRows();
            if(tab.Chosen.Count!=0){
                if(!loading&&deepRead==null&&(!Deep||matches!=null))tab.Chosen.IntersectWith(visible.Select(x=>x.Location));
                if(tab.Chosen.Count!=0)cursor=anchor=visible.FindIndex(p=>tab.Chosen.Contains(p.Location));
            }
            if(canvas!=null&&!Home&&!loading&&failure==""&&visible.Count!=0){
                canvas.Height=Math.Ceiling(visible.Count/(double)tileColumns)*RowHeight;
                SyncRows(true);
            }else{
                listing.Children.Clear();items.Clear();canvas=null;first=-1;homeWidth=0;
                if(Home)LayoutItems();
                else if(loading||failure!=""||visible.Count==0){
                    var msg=loading?"正在读取…":deepRead!=null?"正在搜索子文件夹…":failure!=""?failure:tab.Query.Length>0?"没有匹配的项目":tab.Group!=0?"这一类中没有项目":InBin?"回收站为空":"此文件夹为空";
                    var blank=UI.Col(UI.Icon(failure!=""?"link":tab.Query!=""?"search":InBin?"trash":"folder",39,Theme.Muted),
                        UI.Gap(Label(msg,15,true),0,14));
                    if(deepRead!=null)blank.Children.Add(UI.Label("停止搜索",()=>ToggleScope(),112,32));
                    blank.HorizontalAlignment=HorizontalAlignment.Center;blank.Margin=new Thickness(0,65,0,0);listing.Children.Add(blank);
                }
                else{
                    canvas=new Canvas{Background=Brushes.Transparent};
                    listing.Children.Add(canvas);
                    LayoutItems();
                }
            }
            scroller.ScrollToVerticalOffset(tab.Offset);Status();RefreshPreviewColumn();
            if(!loading&&deepRead==null&&tab.RevealAfterLoad){tab.RevealAfterLoad=false;if(cursor>=0)Reveal();}
        }
        void Status(){
            if(InBin)UpdateBinRestore();
            int n=tab.Chosen.Count;
            status.Text=Home?"":loading||failure!=""?"":n>0?$"已选 {n:N0} 项   /   共 {visible.Count:N0} 项":
                tab.Query==""?$"{visible.Count:N0} 项":$"找到 {visible.Count:N0} 项";
            if(Deep&&!loading&&failure=="")status.Text=deepRead!=null?"搜索中 · Esc 退出":status.Text+matches?.Suffix;
            ShowProgress();
        }
        // Only materialize the viewport plus a two-row buffer, even on very large directories.
        void LayoutItems(){
            EndPointer(false);
            if(Home){
                double w=Math.Max(320,Math.Floor(contentWidth-19));
                if(homeWidth!=w){
                    homeWidth=w;listing.Children.Clear();
                    listing.Children.Add(InAccess?AccessPage(w):Computer(w,NavigateTo,FolderMenu,OpenTab));
                }
                return;
            }
            if(canvas==null)return;
            tileColumns=tab.Tiles&&!InBin?Math.Max(1,(int)((contentWidth-19)/(TileIconSize+66))):1;
            canvas.Height=Math.Ceiling(visible.Count/(double)tileColumns)*RowHeight;
            canvas.Children.Clear();items.Clear();first=-1;PaintRows();
        }
        void Highlight(Button b){
            int index=(int)b.Tag;
            bool Chosen(int i)=>i>=0&&i<visible.Count&&tab.Chosen.Contains(visible[i].Location);
            bool selected=Chosen(index),row=InBin||!tab.Tiles;
            if(row){
                double start=selected&&Chosen(index-1)?0:7,end=selected&&Chosen(index+1)?0:7;
                var curve=new CornerRadius(start,start,end,end);
                if((CornerRadius)b.GetValue(RowCurve)!=curve)b.SetValue(RowCurve,curve);
                // Join the inner edges without widening the hit target.
                var border=new Thickness(1,start>0?1:0,1,end>0?1:0);
                if(b.BorderThickness!=border)b.BorderThickness=border;
            }
            Brush fill=selected?(row?Theme.RowSelection:Theme.Select):Brushes.Transparent;
            Brush stroke=selected&&!row?Theme.Rim:Brushes.Transparent;
            if(b.Background!=fill)b.Background=fill;
            if(b.BorderBrush!=stroke)b.BorderBrush=stroke;
        }
        void UpdateSelection(){foreach(var b in items)Highlight(b);Status();RefreshPreviewColumn();}
        void ClearSelection(){cursor=anchor=-1;tab.Chosen.Clear();UpdateSelection();}
        void Choose(int n,ModifierKeys mods){
            if(n<0||n>=visible.Count)return;
            bool ctrl=mods.HasFlag(ModifierKeys.Control),range=anchor>=0&&mods.HasFlag(ModifierKeys.Shift);
            if(!ctrl)tab.Chosen.Clear();
            cursor=n;
            if(!range)anchor=n;
            for(int i=Math.Min(anchor,n);i<=Math.Max(anchor,n);i++){
                string key=visible[i].Location;
                if(!tab.Chosen.Add(key)&&!range&&ctrl)tab.Chosen.Remove(key);
            }
            UpdateSelection();
        }
        void Reveal(){
            if(cursor<0)return;
            double y=cursor/tileColumns*RowHeight;
            if(y<scroller.VerticalOffset)scroller.ScrollToVerticalOffset(y);
            else if(y+RowHeight>scroller.VerticalOffset+scroller.ViewportHeight)
                scroller.ScrollToVerticalOffset(y+RowHeight-scroller.ViewportHeight);
        }
        void ActivateEntry(Entry f){
            if(InBin||f.Recycled!=null)return;
            if(f.Folder)NavigateTo(f.Location);
            else if(f.Name.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))OpenCatalog(f);
            else FileActions.Run(this,"open",current,new[]{f.Location},Reload);
        }

        void PreviewSelection(){if(!InBin)QuickLook();}
        void Context(FrameworkElement target){
            if(InBin){BinMenu(target);return;}
            if(InAccess){if(tab.Chosen.Count==1)FolderMenu(target,tab.Chosen.Single());return;}
            var menu=FileActions.Menu(this,current,tab.Chosen.ToArray(),Reload,OpenTab,PreviewSelection,NavigateTo,Bookmark,IsFavorite,Deep?(Action<string>)ShowParent:null);
            if(menu==null)return;
            menu.Placement=PlacementMode.MousePoint;
            menu.PlacementTarget=target;menu.IsOpen=true;
        }
        void Run(string command){
            if(current!=null&&!InBin&&!InAccess&&!loading&&failure=="")FileActions.Run(this,command,current,tab.Chosen.ToArray(),Reload);
        }
        void Menu(FrameworkElement owner,Action<Action<string,Action>> build){
            var popup=new Popup{AllowsTransparency=true,StaysOpen=false,PlacementTarget=owner,
                Placement=PlacementMode.Bottom,PopupAnimation=PopupAnimation.None};
            var list=new StackPanel{Margin=new Thickness(7)};
            build((name,action)=>{
                if(action==null){list.Children.Add(new Border{Background=Theme.Line,Margin=new Thickness(10,4,10,4),Height=1});return;}
                var b=UI.Btn(UI.Gap(Label(name,13),11,0,12),name,()=>{popup.IsOpen=false;action();},205,30,7);
                b.HorizontalContentAlignment=HorizontalAlignment.Left;list.Children.Add(b);
            });
            popup.Child=UI.Surface(new Glass("surface",Math.Min(13,Theme.Radius)),
                new ScrollViewer{Content=list,MaxHeight=Math.Max(130,Platform.Area.Height-40),
                   VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            list.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape){popup.IsOpen=false;owner.Focus();e.Handled=true;}
                if(e.Key==Key.Up||e.Key==Key.Down){
                    (Keyboard.FocusedElement as UIElement)?.MoveFocus(new TraversalRequest(e.Key==Key.Up?
                        FocusNavigationDirection.Previous:FocusNavigationDirection.Next));e.Handled=true;
                }
            };
            popup.IsOpen=true;list.Children[0].Focus();
        }
        void FolderMenu(FrameworkElement owner,string path){
            Menu(owner,add=>{
                add("打开",()=>NavigateTo(path));
                add("在新标签页中打开",()=>OpenTab(path));
                if(CanBookmark(path))add(IsFavorite(path)?"从收藏中移除":"添加到个人收藏",()=>Bookmark(path));
                add("用 Windows 资源管理器打开",()=>Explorer(path));
            });
        }
        async void Explorer(string path){
            bool valid=path==null||path==FileRoute.Access||path==RecycleStore.Location||await Task.Run(()=>Directory.Exists(path));
            if(!ended&&(!valid||!FileRoute.Native(path)))status.Text="无法在 Windows 资源管理器中打开";
        }
        void More(FrameworkElement owner){
            Menu(owner,add=>{
                add("图标大小     "+Theme.FileSize+"%              ›",()=>SizeMenu(owner));
                if(InBin){
                    BinCommands(add);
                }else if(InAccess){
                    add("清空本次访问记录",()=>{visited.Clear();Reload();});
                }else if(current!=null){
                    string where=current;
                    if(CanBookmark(where))add(IsFavorite(where)?"从收藏中移除":"添加到个人收藏",()=>Bookmark(where));
                    if(undo!=null)add("撤销"+undo.Verb+"      Ctrl + Z",RevertLast);
                    add("新建文件夹      Ctrl + Shift + N",()=>Run("new"));
                    add("粘贴                 Ctrl + V",()=>Run("paste"));
                    if(tab.Chosen.Count==1)add("快速预览          空格",PreviewSelection);
                    add("",null);
                    add((tab.Tiles?"✓  ":"    ")+"图标视图",()=>SetView(true));
                    add((!tab.Tiles&&!Cascading?"✓  ":"    ")+"列表视图",()=>SetView(false));
                    add((Cascading?"✓  ":"    ")+"分栏视图   Ctrl + 3",SetColumns);
                    for(int i=0;i<sortNames.Length;i++){
                        int n=i;
                        add("按"+sortNames[n]+"排序"+(tab.Sort==n?tab.Reverse?"   ↓":"   ↑":""),()=>SortBy(n));
                    }
                    add(hidden?"隐藏不可见项目":"显示隐藏项目",()=>{hidden=!hidden;Reload();});
                    add("",null);
                }
                add(Immersive?"退出全屏            F11":"进入全屏            F11",ToggleFullscreen);
                add("前往文件夹      Ctrl + L",()=>Edit(InputMode.Address));
                add(InBin?"打开系统回收站":"用 Windows 资源管理器打开",()=>Explorer(current));
            });
        }
        bool internalDrag;
        void DragOverFolder(DragEventArgs e,string folder){
            // A foreign source might remove its originals immediately on Move. The
            // shell operation is asynchronous, so allow Shift+move only within this window.
            bool copy=(e.KeyStates&DragDropKeyStates.ControlKey)!=0;
            var preferred=internalDrag&&!copy&&(e.KeyStates&DragDropKeyStates.ShiftKey)!=0?DragDropEffects.Move:DragDropEffects.Copy;
            bool blocked=BlockDestination(folder,copy);
            e.Effects=!blocked&&!InBin&&folder!=null&&folder!=FileRoute.Access&&folder!=RecycleStore.Location&&Shelf.FileHover(e.Data)?preferred&e.AllowedEffects:DragDropEffects.None;
            e.Handled=true;
        }
        void DropOn(DragEventArgs e,string folder){
            if(StillHere(e))folder=current;
            justOpened=null;StopHold();DragOverFolder(e,folder);
            if(e.Effects==DragDropEffects.None)return;
            try{
                if(!(e.Data.GetData(DataFormats.FileDrop) is string[] paths)||
                    !FileActions.Drop(this,folder,paths,e.Effects==DragDropEffects.Move,Reload))e.Effects=DragDropEffects.None;
            }catch(Exception){e.Effects=DragDropEffects.None;status.Text="无法接收拖入的项目";}
        }
        void BindDestination(Button b,string folder){
            if(String.IsNullOrEmpty(folder)||folder==RecycleStore.Location||folder==FileRoute.Access)return;
            b.AllowDrop=true;
            b.DragOver+=(s,e)=>HoverFolder(b,folder,e);
            b.DragLeave+=(s,e)=>{if(hoverFolder==b)StopHold();};
            b.Drop+=(s,e)=>DropOn(e,folder);
        }
        void KeyPressed(object sender,KeyEventArgs e){
            Key k=e.Key==Key.System?e.SystemKey:e.Key;
            if(press!=null){
                if(k==Key.Escape)EndPointer(true);
                e.Handled=true;return;
            }
            if(HandleSignalKey(k,e))return;
            if(Keyboard.Modifiers==ModifierKeys.None&&(k==Key.F11||k==Key.Escape&&Immersive&&preview==null&&editing==InputMode.None)){
                e.Handled=true;if(!e.IsRepeat)ToggleFullscreen();return;
            }
            if(e.IsRepeat&&(k==Key.Space||k==Key.Enter||k==Key.Delete)){if(input?.IsKeyboardFocused!=true)e.Handled=true;return;}
            ModifierKeys m=Keyboard.Modifiers;
            bool ctrl=m==ModifierKeys.Control,alt=m==ModifierKeys.Alt,shift=m==ModifierKeys.Shift,
                both=m==(ModifierKeys.Control|ModifierKeys.Shift);
            if(preview!=null){
                if(k==Key.Escape||k==Key.Space&&catalogBack==null){DismissPreview();scroller.Focus();}
                else if(catalogBack!=null){if(k==Key.Back||alt&&k==Key.Left)catalogBack();else return;}
                else if(previewPage!=null&&(k==Key.PageDown||k==Key.PageUp))previewPage(k==Key.PageDown?1:-1);
                else if(k==Key.Left||k==Key.Right||k==Key.Up||k==Key.Down){
                    if(Keyboard.FocusedElement is TextBox)return;
                    int n=cursor+(k==Key.Left||k==Key.Up?-1:1);
                    if(n>=0&&n<visible.Count){Choose(n,ModifierKeys.None);Reveal();QuickLook();}
                }
                else if(k==Key.Enter&&cursor>=0&&cursor<visible.Count){
                    if(Keyboard.FocusedElement is Button)return;
                    var entry=visible[cursor];DismissPreview();ActivateEntry(entry);
                }
                else return;
            }
            else if((ctrl||both)&&(k==Key.OemPlus||k==Key.Add))SetFileSize(Theme.FileSize+25);
            else if(ctrl&&(k==Key.OemMinus||k==Key.Subtract))SetFileSize(Theme.FileSize-25);
            else if(ctrl&&(k==Key.D0||k==Key.NumPad0))SetFileSize(100);
            else if(ctrl&&k==Key.T)OpenTab(null);
            else if(ctrl&&k==Key.W)CloseTab(tab);
            else if(both&&(k==Key.PageUp||k==Key.PageDown))MoveTab(tab,tabs.IndexOf(tab)+(k==Key.PageUp?-1:1));
            else if((ctrl||both)&&k==Key.Tab)Switch(tabs[(tabs.IndexOf(tab)+(both?-1:1)+tabs.Count)%tabs.Count]);
            else if(ctrl&&k==Key.L||alt&&k==Key.D)Edit(InputMode.Address);
            else if(ctrl&&k==Key.F||k==Key.F3)Edit(InputMode.Filter);
            else if(alt&&k==Key.Left)GoBack();
            else if(alt&&k==Key.Right)GoForward();
            else if(alt&&k==Key.Up)GoUp();
            else if(k==Key.F5||ctrl&&k==Key.R)Reload();
            else if(k==Key.Escape&&editing!=InputMode.None)Edit(InputMode.None);
            else if(input!=null&&input.IsKeyboardFocused){
                if(k!=Key.Enter)return;
                if(editing==InputMode.Address){
                    string path=input.Text.Trim().Trim('"');
                    OpenAddress(path.StartsWith("%")?Environment.ExpandEnvironmentVariables(path):path);
                }
                else{
                    if(filterDelay.IsEnabled||deepRead!=null){filterDelay.Stop();ApplyQuery(true);}
                    scroller.Focus();if(deepRead==null&&visible.Count!=0)Choose(0,ModifierKeys.None);
                }
            }
            else if(ctrl&&k==Key.Z&&undo!=null)RevertLast();
            else if(ctrl&&k==Key.D1)SetView(true);
            else if(ctrl&&k==Key.D2)SetView(false);
            else if(ctrl&&k==Key.D3)SetColumns();
            else if(Cascading&&m==ModifierKeys.None&&k==Key.Left)GoUp();
            else if(Cascading&&m==ModifierKeys.None&&k==Key.Right&&cursor>=0&&cursor<visible.Count&&visible[cursor].Folder)
                NavigateTo(visible[cursor].Location);
            else if(k==Key.Back)GoBack();
            else if(k==Key.Escape)ClearSelection();
            else if(InBin&&HandleBinKey(k,m,e))return;
            else if(ctrl&&k==Key.A){tab.Chosen.UnionWith(visible.Select(p=>p.Location));UpdateSelection();}
            else if(ctrl&&k==Key.C)Run("copy");
            else if(ctrl&&k==Key.X)Run("cut");
            else if(ctrl&&k==Key.V)Run("paste");
            else if(both&&k==Key.C)Run("path");
            else if(both&&k==Key.N)Run("new");
            else if(k==Key.Delete&&!shift)Run("delete");
            else if(k==Key.F2)Run("rename");
            else if(alt&&k==Key.Enter)Run("properties");
            else if(visible.Count==0||Home)return;
            else if(k==Key.Apps||shift&&k==Key.F10)Context(scroller);
            else if(k==Key.Space&&tab.Chosen.Count>0)PreviewSelection();
            else if(k==Key.Enter&&tab.Chosen.Count>0){
                if(tab.Chosen.Count>1)status.Text="请选择一个项目打开";
                else{
                    var f=visible.First(x=>tab.Chosen.Contains(x.Location));
                    if(ctrl&&f.Folder)OpenTab(f.Location);else ActivateEntry(f);
                }
            }
            else if(k==Key.Left||k==Key.Right||k==Key.Up||k==Key.Down||k==Key.Home||k==Key.End||k==Key.PageUp||k==Key.PageDown){
                int page=Math.Max(1,(int)(scroller.ViewportHeight/RowHeight))*tileColumns;
                int delta=k==Key.Left?-1:k==Key.Right?1:k==Key.Up?-tileColumns:k==Key.Down?tileColumns:k==Key.PageUp?-page:page;
                int target=k==Key.Home?0:k==Key.End?visible.Count-1:cursor<0?0:cursor+delta;
                scroller.Focus();
                Choose(Math.Max(0,Math.Min(visible.Count-1,target)),m);Reveal();
            }else return;
            e.Handled=true;
        }
    }
}
