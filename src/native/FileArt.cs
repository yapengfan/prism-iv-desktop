using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Prism
{
    internal static partial class FileArt
    {
        // The key contains only the visual role and rounded icon size. No
        // paths or file metadata survive in the vector cache.
        static readonly Dictionary<(string,int),DrawingImage> cache = new Dictionary<(string,int),DrawingImage>();
        static int palette = -1;
        static string Kind(string path, bool directory)
        {
            if (directory) return path!=null && path.Length<=3 && path.Length>=2 && path[1]==':' ? "disk":"folder";
            string ext;
            try { ext=Path.GetExtension(path??"").ToLowerInvariant(); }
            catch (ArgumentException) { return "page"; }
            switch (ext)
            {
                case ".xls": case ".xlsx": case ".xlsm": case ".csv": case ".tsv": case ".ods": return "sheet";
                case ".doc": case ".docx": case ".docm": case ".odt": case ".rtf": case ".wps": return "doc";
                case ".ppt": case ".pptx": case ".ppsx": case ".odp": return "slides";
                case ".pdf": case ".xps": return "pdf";
                case ".zip": case ".7z": case ".rar": case ".tar": case ".gz": case ".xz": case ".cab": return "zip";
                case ".jpg": case ".jpeg": case ".png": case ".gif": case ".bmp": case ".svg": case ".tif":
                case ".tiff": case ".avif": case ".heic": case ".webp": case ".psd": case ".ico": return "picture";
                case ".mp4": case ".avi": case ".mov": case ".mkv": case ".wmv": case ".webm": return "video";
                case ".mp3": case ".m4a": case ".flac": case ".aac": case ".wav": case ".wma": case ".ogg": return "music";
                case ".js": case ".jsx": case ".ts": case ".tsx": case ".css": case ".cs": case ".cpp":
                case ".java": case ".xml": case ".json": case ".html": case ".py": case ".rs": case ".go":
                case ".cmd": case ".bat": case ".ps1": case ".sh": case ".yaml": case ".yml": return "code";
                case ".lnk": case ".url": return "link";
                case ".exe": case ".msi": case ".msix": return "app";
                case ".txt": case ".md": case ".log": case ".ini": return "text";
                default: return "page";
            }
        }
        public static FrameworkElement Icon(string path, bool directory, double size) =>
            Glyph(Kind(path,directory),size);
        internal static bool Placeholder(string path){
            var kind=Kind(path,false);
            return kind=="page"||kind=="link"||kind=="app";
        }

        internal static DrawingImage Symbol(string path,bool directory,double size)=>Drawing(Kind(path,directory),size);
        static Image Glyph(string kind,double size)=>
            new Image {Width=size,Height=size,Source=Drawing(kind,size),Stretch=Stretch.Uniform,IsHitTestVisible=false};
        static DrawingImage Drawing(string kind, double size)
        {
            int style=Theme.Index*4+(Theme.Dark?2:0)+(Theme.Duo?1:0);
            if (style!=palette) { cache.Clear(); palette=style; }
            int units=Math.Max(12,Math.Min(144,(int)Math.Round(size)));
            var key=(kind,units);
            if(!cache.TryGetValue(key,out var drawing)){
                if(cache.Count>=320)cache.Clear();
                cache[key]=drawing=Draw(kind,units);
            }
            return drawing;
        }

        static DrawingImage Draw(string kind,int units)
        {
            bool dark=Theme.Dark, small=units<37;
            bool folder=kind=="folder" || kind.StartsWith("place-");
            bool disk=kind=="disk" || kind=="system";
            bool warm=kind=="pdf" || kind=="slides" || kind=="zip" || kind=="video";
            Color mix(Color a,Color b,double t)=>Theme.Blend(a,b,t);
            Color ink=((SolidColorBrush)Theme.Text).Color;
            Color cold=mix(Theme.Sea,ink,dark?.28:.48), hot=mix(Theme.Sun,ink,dark?.20:.54);
            Color tint=warm?hot:cold;
            if (kind=="doc" || kind=="code" || kind=="music") tint=mix(Theme.Sky,ink,dark?.30:.50);
            if (kind=="page" || kind=="text") tint=mix(cold,ink,.65);
            Color a(Color c,double v) { c.A=(byte)(255*v);return c; }
            LinearGradientBrush light(double x,double y,params Color[] colors)
            {
                var b=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(x,y)};
                for(int i=0;i<colors.Length;i++) b.GradientStops.Add(new GradientStop(colors[i],i/(colors.Length-1d)));
                return b;
            }
            // Keep the displayed line weight continuous at every list/tile
            // zoom step, then convert from DIPs to the 64-unit artboard.
            double line=Math.Min(1.82,1.06+.0064*units)*64/units;
            double symbol=small?line*.91:line;
            Color edgeA=mix(tint,ink,dark?.12:.31);
            Color edgeB=mix(tint,hot,folder||disk?.72:.24);
            var edge=light(.87,1,a(edgeA,.98),a(mix(ink,tint,.45),.84),a(edgeB,.91));
            var film=light(.7,1,a(tint,folder?.19:.11),a(tint,.055),a(edgeB,folder?.115:.072));
            var fold=Theme.B(mix(tint,ink,.24),small?.8:.61);
            var mark=Theme.B(Theme.Duo?mix(tint,ink,.34):ink,small?1:.93);
            var group=new DrawingGroup();
            using(var dc=group.Open())
            {
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,64,64));
                void path(string data,Brush stroke,double thickness,Brush fill=null)
                {
                    var pen=stroke==null?null:new Pen(stroke,thickness){
                        LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                    dc.DrawGeometry(fill,pen,Geometry.Parse(data));
                }
                if (folder)
                {
                    // The translucent tab is the only highlight. A single
                    // swept shoulder keeps the silhouette clear at list size.
                    path("M6 23V16Q6 11 11 11H23Q25 11 27 13L31 17H53Q58 17 58 22V48Q58 53 53 53H11Q6 53 6 48Z",edge,line,film);
                    if(!small)path("M7 22V16Q7 12 11 12H23Q25 12 27 14L31 18H53Q57 18 57 22Z",null,0,
                         light(1,0,a(tint,.18),a(tint,.038)));
                    path("M6 24H58",fold,line*.86);
                    if (kind!="folder")
                    {
                        dc.PushTransform(new TranslateTransform(0,6));
                        path(Marks[kind.Substring(6)],mark,symbol);
                        dc.Pop();
                    }
                }
                else if (disk)
                {
                    path("M5 39L11 16Q12 12 17 12H47Q52 12 53 16L59 39V46Q59 52 53 52H11Q5 52 5 46Z",edge,line,film);
                    path("M5 41Q5 36 11 36H53Q59 36 59 41",fold,line);
                    path("M13 44H29",mark,line);
                    dc.DrawEllipse(Theme.B(cold),null,new Point(50,44),small?2.9:1.75,small?2.9:1.75);
                    if(!small)
                    {
                        if(kind=="system") path("M26 19H31V24H26ZM33 19H38V24H33ZM26 26H31V31H26ZM33 26H38V31H33Z",null,0,mark);
                    }
                }
                else
                {
                    path("M11 10Q11 5 16 5H37L53 21V54Q53 59 48 59H16Q11 59 11 54Z",edge,line,film);
                    path("M37 5V17Q37 21 41 21H53",fold,line*.9,Theme.B(tint,.095));
                    if(Marks.TryGetValue(kind,out string lines))
                    {
                        dc.PushTransform(new TranslateTransform(0,5));
                        path(lines,mark,symbol);
                        dc.Pop();
                    }
                }
            }
            var result=new DrawingImage(group);result.Freeze();return result;
        }

        static readonly Dictionary<string,string> Marks=new Dictionary<string,string>{
            {"desktop","M22 25H42V36H22ZM28 40H36M32 36V40"},
            {"doc","M24 25H40M24 30H40M24 35H40M24 40H34"},
            {"download","M32 23V36M26 30L32 36 38 30M23 40H41"},
            {"picture","M22 39L28 31 32 35 36 29 42 39ZM29 26A2 2 0 1 1 25 26A2 2 0 1 1 29 26Z"},
            {"music","M29 37V26L40 23V34M29 37A3 3 0 1 1 23 37A3 3 0 1 1 29 37ZM40 34A3 3 0 1 1 34 34A3 3 0 1 1 40 34Z"},
            {"video","M27 23L40 32 27 41Z"},
            {"sheet","M23 24H41V40H23ZM23 30H41M30 30V40"},
            {"slides","M22 24H42V36H22ZM32 36V41M26 41H38M29 28L35 30 29 32Z"},
            {"pdf","M23 39C25 44 38 20 32 22C26 23 38 42 42 36C43 31 17 36 23 39Z"},
            {"zip","M28 23H32M32 28H36M28 33H32M32 38H36M28 43H32"},
            {"code","M26 26L20 32 26 38M38 26L44 32 38 38M34 23L30 41"},
            {"link","M23 40L40 24M26 24H40V38"},
            {"app","M23 24H29V30H23ZM35 24H41V30H35ZM23 35H29V41H23ZM35 35H41V41H35Z"},
            {"text","M23 26H41M23 33H41M23 40H33"}
        };

        static readonly string[] names={"桌面","文档","下载","图片","音乐","视频"};
        static readonly string[] marks={"desktop","doc","download","picture","music","video"};
        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr value);
        static string Folder(int i)
        {
            string known(Environment.SpecialFolder id)=>Environment.GetFolderPath(id,Environment.SpecialFolderOption.DoNotVerify);
            switch(i)
            {
                case 0:return known(Environment.SpecialFolder.DesktopDirectory);
                case 1:return known(Environment.SpecialFolder.MyDocuments);
                case 3:return known(Environment.SpecialFolder.MyPictures);
                case 4:return known(Environment.SpecialFolder.MyMusic);
                case 5:return known(Environment.SpecialFolder.MyVideos);
                default:
                    Guid id=new Guid("374DE290-123F-4565-9164-39C4925E467B");
                    IntPtr path=IntPtr.Zero;
                    try
                    {
                        if(SHGetKnownFolderPath(ref id,0x4000,IntPtr.Zero,out path)==0)
                            return Marshal.PtrToStringUni(path);
                    }
                    finally { if(path!=IntPtr.Zero) Marshal.FreeCoTaskMem(path); }
                    string home=known(Environment.SpecialFolder.UserProfile);
                    return string.IsNullOrEmpty(home)?null:Path.Combine(home,"Downloads");
            }
        }

        class Disk
        {
            public string Path,Name,Note;
            public bool System;
            public long Free,Total;
        }
        static List<Disk> ReadDisks()
        {
            var disks=new List<Disk>();
            string sys=Path.GetPathRoot(Environment.SystemDirectory);
            foreach(var d in DriveInfo.GetDrives())
            {
                var disk=new Disk{Path=d.Name,Name="驱动器",Note="容量不可用",
                    System=string.Equals(sys,d.Name,StringComparison.OrdinalIgnoreCase)};
                disks.Add(disk);
                try
                {
                    var kind=d.DriveType;
                    if(kind!=DriveType.Fixed)
                    {
                        disk.Name=kind==DriveType.Network?"网络驱动器":kind==DriveType.Removable?"可移动磁盘":
                                  kind==DriveType.CDRom?"光驱":"驱动器";
                        disk.Note=d.Name;
                        continue;
                    }
                    disk.Name=disk.System?"系统盘":"本地磁盘";
                    disk.Free=d.AvailableFreeSpace;
                    disk.Total=d.TotalSize;
                    var label=d.VolumeLabel;
                    if(!string.IsNullOrWhiteSpace(label))disk.Name=label;
                }
                catch(Exception e) when(e is IOException || e is UnauthorizedAccessException ||
                                        e is System.Security.SecurityException) { }
            }
            return disks;
        }

        static string Bytes(long value)
        {
            double n=value;
            string[] suffix={"B","KB","MB","GB","TB","PB","EB"};
            int i=0;
            while(n>=1024 && i<suffix.Length-1) {n/=1024;i++;}
            return n.ToString(n>=100?"0":"0.#")+" "+suffix[i];
        }
        static Button Link(FrameworkElement face,string name,string path,double height,
                           Action<string> open,Action<FrameworkElement,string> context,Action<string> tab)
        {
            var b=UI.Btn(face,name,()=>((Keyboard.Modifiers & ModifierKeys.Control)!=0 && tab!=null?tab:open)?.Invoke(path),
                         height:height,radius:10);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.BorderThickness=new Thickness(1);
            b.ToolTip=path;
            if(tab!=null)b.PreviewMouseUp+=(s,e)=>{
                if(e.ChangedButton==MouseButton.Middle){e.Handled=true;tab(path);}
            };
            if(context!=null)
            {
                b.MouseRightButtonUp+=(s,e)=>{e.Handled=true;context(b,path);};
                b.PreviewKeyDown+=(s,e)=>{
                    if(e.Key==Key.Apps || (e.Key==Key.F10 && Keyboard.Modifiers==ModifierKeys.Shift))
                    { e.Handled=true;context(b,path); }
                };
            }
            return b;
        }
        static FrameworkElement Section(string text)
        {
            var row=new DockPanel();
            var label=UI.T(text,14,Theme.Text,true);
            DockPanel.SetDock(label,Dock.Left);
            row.Children.Add(UI.Gap(label,0,0,16));
            return UI.Gap(row,8,0,8,12);
        }
        static FrameworkElement Capacity(double used)
        {
            var grid=new Grid{Height=4};
            var track=new Border{CornerRadius=new CornerRadius(3),Background=Theme.Line};
            Grid.SetColumnSpan(track,2);
            grid.Children.Add(track);
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(used,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1-used,GridUnitType.Star)});
            Color c=Theme.Dark?Theme.Sea:Theme.Blend(Theme.Sea,Theme.Accent,.52);
            Color h=Theme.Dark?Theme.Sun:Theme.Blend(Theme.Sun,Theme.Accent,.40);
            if(used>=.9) c=h;
            var lit=new LinearGradientBrush(c,used>=.9?Theme.Hex("EB816E"):h,0);
            if(used<.9)lit.GradientStops.Add(new GradientStop(Theme.Blend(c,Theme.Sky,.67),.55));
            grid.Children.Add(new Border{Background=lit,CornerRadius=new CornerRadius(2)});
            return grid;
        }

        [ThreadStatic] static Task<List<Disk>> reading;
        [ThreadStatic] static DateTime started;
        // The control owns its callback. A stalled drive should not retain a
        // discarded layout, the Browser or its tabs through the pending task.
        sealed class DriveFill
        {
            readonly ContentControl host;
            readonly object placeholder;
            Func<List<Disk>,FrameworkElement> build;
            internal DriveFill(ContentControl host,Func<List<Disk>,FrameworkElement> build)
            {
                this.host=host;this.build=build;placeholder=host.Content;
                host.Unloaded+=Cancel;
            }
            void Cancel(object sender,RoutedEventArgs e)
            {
                host.Unloaded-=Cancel;
                build=null;
            }
            internal void Apply(List<Disk> disks)
            {
                var render=build;
                Cancel(null,null);
                if(render==null || host.Dispatcher.HasShutdownStarted ||
                   !ReferenceEquals(host.Content,placeholder))return;
                host.Content=disks==null?UI.Gap(UI.T("无法读取驱动器",13,Theme.Muted),8):render(disks);
            }
        }
        // Share a single short-lived snapshot across window resize events.
        static Task FillDrives(ContentControl host,Func<List<Disk>,FrameworkElement> build)
        {
            host.VerifyAccess();
            if(reading==null || reading.IsFaulted || reading.IsCanceled ||
               (reading.IsCompleted && (DateTime.UtcNow-started).TotalSeconds>2))
            {
                started=DateTime.UtcNow;
                reading=Task.Run(ReadDisks);
            }
            return QueueDrives(reading,host.Dispatcher,new WeakReference<DriveFill>(new DriveFill(host,build)));
        }
        // A standalone browser can be constructed before Application.Run
        // installs a SynchronizationContext. Never build controls on the pool.
        static async Task QueueDrives(Task<List<Disk>> snapshot,System.Windows.Threading.Dispatcher ui,
                                      WeakReference<DriveFill> target)
        {
            List<Disk> items=null;
            try { items=await snapshot.ConfigureAwait(false); }
            catch(Exception) when(snapshot.IsFaulted || snapshot.IsCanceled) { /* Local error view below. */ }
            if(ui.HasShutdownStarted || ui.HasShutdownFinished)return;
            try {
                _=ui.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>{
                    if(target.TryGetTarget(out var fill))fill.Apply(items);
                }));
            }
            catch(InvalidOperationException) when(ui.HasShutdownStarted || ui.HasShutdownFinished) { }
        }
        public static FrameworkElement Computer(double width,Action<string> open)=>Computer(width,open,null,null);
        public static FrameworkElement Computer(double width,Action<string> open,Action<FrameworkElement,string> context,
                                                 Action<string> tab)=>Layout(width,open,context,tab,false);
        public static FrameworkElement SampleComputer(double width,Action<string> open,
            Action<FrameworkElement,string> context=null,Action<string> tab=null)=>Layout(width,open,context,tab,true);

        static FrameworkElement Layout(double width,Action<string> open,Action<FrameworkElement,string> context,
                                       Action<string> tab,bool sample)
        {
            var pane=new StackPanel{Width=width,HorizontalAlignment=HorizontalAlignment.Left};
            // Switch to two rows when the requested icon would crowd the caption.
            // Keep the reference cell independent of the size setting so that a
            // change in column count cannot unexpectedly shrink larger icons.
            double scale=Theme.FileSize/100.0;
            int cols=width<Math.Max(516,6*(scale*66+18))?3:6;
            double size=Math.Min(width/cols-12,Math.Max(58,Math.Min(90,width/(width<516?3:6)*.62))*scale);
            var folders=new UniformGrid{Columns=cols};
            for(int i=0;i<names.Length;i++)
            {
                string target=sample?@"C:\Sample\"+names[i]:Folder(i);
                if(string.IsNullOrEmpty(target))continue;
                var caption=UI.T(names[i],14);
                caption.HorizontalAlignment=HorizontalAlignment.Center;
                var content=UI.Col(Glyph("place-"+marks[i],size),UI.Gap(caption,0,3));
                folders.Children.Add(Link(content,names[i],target,size+44,open,context,tab));
            }
            pane.Children.Add(Section("常用文件夹"));
            pane.Children.Add(UI.Gap(folders,0,0,0,28));
            pane.Children.Add(Section("设备和驱动器"));
            FrameworkElement drives(List<Disk> disks)
            {
                if(disks.Count==0)return UI.Gap(UI.T("未找到驱动器",13,Theme.Muted),8);
                int ncols=width<640?1:width>=1056 && disks.Count>=3?3:2;
                var grid=new UniformGrid{Columns=ncols};
                double iconSize=Math.Min(width/ncols*.30,Math.Min(84,width/ncols*.21)*scale);
                foreach(var disk in disks)
                {
                    string letter="("+disk.Path.Substring(0,2)+")";
                    var title=new DockPanel();
                    var suffix=UI.Gap(UI.T(letter,14,Theme.Muted,true),6);
                    DockPanel.SetDock(suffix,Dock.Right);
                    title.Children.Add(suffix);
                    title.Children.Add(UI.T(disk.Name,15,Theme.Text,true));
                    title.HorizontalAlignment=HorizontalAlignment.Left;
                    var info=UI.Col(title);
                    string detail=disk.Note;
                    if(disk.Total>0)
                    {
                        double used=Math.Max(0,Math.Min(1,1-disk.Free/(double)disk.Total));
                        info.Children.Add(UI.Gap(Capacity(used),0,10,0,3));
                        detail=Bytes(disk.Free)+" 可用，共 "+Bytes(disk.Total);
                    }
                    info.Children.Add(UI.Gap(UI.T(detail,13,Theme.Muted),0,4));
                    info.VerticalAlignment=VerticalAlignment.Center;
                    var row=new DockPanel();
                    var icon=UI.Gap(Glyph(disk.System?"system":"disk",iconSize),0,0,14);
                    DockPanel.SetDock(icon,Dock.Left);
                    row.Children.Add(icon);row.Children.Add(info);
                    string label=disk.Name+" "+letter+"，"+detail;
                    var button=Link(UI.Gap(row,8,0,16),label,disk.Path,Math.Max(96,iconSize+24),open,context,tab);
                    button.ToolTip=label;
                    grid.Children.Add(button);
                }
                return grid;
            }
            var host=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,Focusable=false,
                                        Content=UI.Gap(UI.T("正在读取驱动器…",13,Theme.Muted),8)};
            pane.Children.Add(host);
            if(sample)
            {
                const long gb=1L<<30;
                host.Content=drives(new List<Disk>{
                    new Disk{Path=@"C:\",System=true,Name="Windows",Free=186*gb,Total=476*gb},
                    new Disk{Path=@"D:\",Name="工作资料",Free=542*gb,Total=953*gb}
                });
            }
            else _=FillDrives(host,drives);
            return pane;
        }
    }
}
