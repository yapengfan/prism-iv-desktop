using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Prism
{
    internal static partial class DockArt
    {
        // One STA serializes shell work. A single frozen image can back all
        // dock rebuilds, DPI changes and palette changes for the same app.
        sealed class Request
        {
            public string Id,Shortcut;
            public uint Pid;
            public long LastUsed,RetryAfter;
            public readonly TaskCompletionSource<BitmapSource> Result=new TaskCompletionSource<BitmapSource>();
        }
        const int MaxIcons=96,MaxQueued=64;
        static readonly Task<BitmapSource> missing=Task.FromResult<BitmapSource>(null);
        static readonly BlockingCollection<Request> queue=new BlockingCollection<Request>(MaxQueued);
        static long serial;
        static bool workerStarted;
        static readonly Dictionary<string,Request> cache=new Dictionary<string,Request>(StringComparer.OrdinalIgnoreCase);
        sealed class Shape { public bool Tile,Light,Dark; }
        static readonly ConditionalWeakTable<BitmapSource,Shape> shapes=new ConditionalWeakTable<BitmapSource,Shape>();
        static void EnsureWorker()
        {
            if(workerStarted)return;
            var thread=new Thread(Worker){IsBackground=true,Name="Prism shell icons"};
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();workerStarted=true;
        }
        static void Worker()
        {
            foreach(var request in queue.GetConsumingEnumerable())
            {
                BitmapSource image=null;
                try { image=Read(request); }
                catch(Exception) { /* A missing, stale or inaccessible app falls back to its vector glyph. */ }
                if(image==null)request.RetryAfter=System.Diagnostics.Stopwatch.GetTimestamp()+30*System.Diagnostics.Stopwatch.Frequency;
                request.Result.TrySetResult(image);
            }
        }
        internal static Task<BitmapSource> Load(TaskPin pin,TaskItem item)
        {
            string model=pin?.AppId??item?.ModelId;
            string shortcut=pin?.Target;
            uint pid=item==null?0:item.AppPid!=0?item.AppPid:item.Pid;
            if(pid==0&&string.IsNullOrEmpty(model)&&string.IsNullOrEmpty(shortcut))return missing;
            string key=!string.IsNullOrEmpty(model)?"app:"+model:
                       !string.IsNullOrEmpty(shortcut)?"link:"+shortcut:"pid:"+pid+":"+item?.Key;
            lock(cache)
            {
                if(cache.TryGetValue(key,out var entry)){
                    if(!entry.Result.Task.IsCompleted||entry.RetryAfter==0||System.Diagnostics.Stopwatch.GetTimestamp()<entry.RetryAfter){
                        entry.LastUsed=++serial;
                        return entry.Result.Task;
                    }
                    cache.Remove(key);
                }
                // Reserve space for already-visible icons during a slow burst.
                if(queue.Count>=MaxQueued)return missing;
                if(cache.Count>=MaxIcons){
                    // Keep requests in flight coalesced. Discard failures first,
                    // then the least recently used icon, including old pins.
                    string victim=null;Request oldest=null;
                    foreach(var pair in cache){
                        var value=pair.Value;
                        if(!value.Result.Task.IsCompleted)continue;
                        if(oldest==null||(value.RetryAfter!=0&&oldest.RetryAfter==0)||
                           ((value.RetryAfter==0)==(oldest.RetryAfter==0)&&value.LastUsed<oldest.LastUsed)){
                           oldest=value;victim=pair.Key;
                        }
                    }
                    // Never block a pointer event waiting for the shell.
                    if(victim==null)return missing;
                    cache.Remove(victim);
                }
                EnsureWorker();
                entry=new Request{Id=model,Shortcut=shortcut,Pid=pid,LastUsed=++serial};
                if(!queue.TryAdd(entry))return missing;
                cache.Add(key,entry);
                return entry.Result.Task;
            }
        }
        public static void Warm(IEnumerable<TaskPin> pins)
        {
            if(pins!=null)foreach(var p in pins)Load(p,null);
        }

        public static FrameworkElement Create(TaskPin pin,TaskItem task,FrameworkElement fallback,double size)
        {
            if(pin==null && task==null)return fallback;
            var host=new Grid{Width=size,Height=size,IsHitTestVisible=false};
            bool dark=Theme.Dark;
            Color glow=dark?Colors.White:Theme.Accent;
            Color fade(Color c,byte a){ c.A=a;return c; }
            var film=new LinearGradientBrush(fade(Colors.White,dark?(byte)53:(byte)247),fade(glow,20),78);
            film.GradientStops.Add(new GradientStop(fade(Theme.Sky,dark?(byte)22:(byte)18),.55));
            var lip=new LinearGradientBrush(fade(Theme.Sea,134),fade(Theme.Sun,122),48);
            lip.GradientStops.Add(new GradientStop(fade(glow,98),.33));
            lip.GradientStops.Add(new GradientStop(fade(glow,dark?(byte)40:(byte)62),.68));
            var plate=new Border{CornerRadius=new CornerRadius(size*.28),
                Background=film,BorderBrush=lip,BorderThickness=new Thickness(.78)};
            host.Children.Add(plate);
            void apply(BitmapSource src)
            {
                if(src==null)
                {
                    if(fallback!=null)host.Children.Add(fallback);
                    return;
                }
                var shape=shapes.GetValue(src,_=>new Shape());
                // Maintain contrast for white-on-transparent and black-on-
                // transparent marks even when the light band passes behind.
                if(shape.Light)plate.Background=new LinearGradientBrush(Theme.Hex("3C4850"),Theme.Hex("1B232C"),75);
                if(shape.Dark)plate.Background=new LinearGradientBrush(Theme.Hex("FFFFFF"),Theme.Hex("DAE5ED"),75);
                if(shape.Tile)
                {
                    // Round only the homogeneous background of a filled tile.
                    host.Children.Add(new Border{CornerRadius=new CornerRadius(size*.235),
                        Margin=new Thickness(size*.045),Background=new ImageBrush(src){Stretch=Stretch.Uniform}});
                    RenderOptions.SetBitmapScalingMode(host,BitmapScalingMode.HighQuality);
                    return;
                }
                double side=size*(shape.Light||shape.Dark?.77:.84);
                var icon=new Image{Source=src,Width=side,Height=side,Stretch=Stretch.Uniform};
                RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
                host.Children.Add(icon);
            }
            var work=Load(pin,task);
            if(work.IsCompleted)apply(work.Result);
            else work.ContinueWith(t=>{
                if(!host.Dispatcher.HasShutdownStarted)
                    host.Dispatcher.BeginInvoke(new Action(()=>apply(t.Result)));
            },TaskScheduler.Default);
            return host;
        }

        static Shape Inspect(byte[] b,int stride,int left,int top,int right,int bottom)
        {
            int w=right-left+1,h=bottom-top+1;
            int index(int x,int y)=>((top+y)*stride+left+x)*4;
            long alpha=0,brightness=0;
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            {
                int i=index(x,y);
                alpha+=b[i+3];
                brightness+=b[i]+b[i+1]+b[i+2];
            }
            var shape=new Shape{Light=brightness>2.76*alpha,Dark=brightness<.46*alpha};
            if(w!=h || w<24 || alpha<w*h*255*.86)return shape;
            // Refuse to mask any corner with distinct foreground artwork.
            double r=w*.26;
            for(int corner=0;corner<4;corner++)
            {
                int offset(int x,int y)=>index((corner&1)==0?x:w-1-x,(corner&2)==0?y:h-1-y);
                int reference=offset(w/9,h/9);
                if(b[reference+3]<220)return shape;
                for(int y=0;y<r;y++)for(int x=0;x<r;x++)
                {
                    if((r-x)*(r-x)+(r-y)*(r-y)<r*r)continue;
                    int i=offset(x,y);
                    if(b[i+3]<32)continue;
                    for(int ch=0;ch<3;ch++)
                        if(Math.Abs(b[i+ch]*255/b[i+3]-b[reference+ch])>60)return shape;
                }
            }
            shape.Tile=true;
            return shape;
        }

        static BitmapSource Crop(BitmapSource src,bool fileView=false)
        {
            if(src==null)return null;
            int w=src.PixelWidth,h=src.PixelHeight;
            if(w<=0 || h<=0 || w>1024 || h>1024)return null;
            if(src.Format!=PixelFormats.Pbgra32)
                src=new FormatConvertedBitmap(src,PixelFormats.Pbgra32,null,0);
            var bytes=new byte[w*h*4];src.CopyPixels(bytes,w*4,0);
            int x0=w,y0=h,x1=-1,y1=-1;
            for(int y=0;y<h;++y)
                for(int x=0;x<w;++x)
                    if(bytes[(y*w+x)*4+3]>12)
                    {x0=Math.Min(x0,x);x1=Math.Max(x1,x);y0=Math.Min(y0,y);y1=Math.Max(y1,y);}
            if(x1<=x0 || y1<=y0)return null;
            x0=Math.Max(0,x0-1);x1=Math.Min(w-1,x1+1);
            y0=Math.Max(0,y0-1);y1=Math.Min(h-1,y1+1);
            var result=new CroppedBitmap(src,new Int32Rect(x0,y0,x1-x0+1,y1-y0+1));
            result.Freeze();
            if(!fileView)shapes.Add(result,Inspect(bytes,w,x0,y0,x1,y1));
            return result;
        }

        // Reject UNC, device, relative, mapped and removable paths before
        // following a local link. Never resolve, repair, save or launch it.
        internal static bool Local(string path)=>Local(path,true);
        static bool Local(string path,bool allowJunction)
        {
            if(string.IsNullOrEmpty(path) || path.Length<4 || path[1]!=':' || path[2]!='\\' ||
               !char.IsLetter(path[0]) || path.IndexOf(':',2)>=0)return false;
            uint type=GetDriveTypeW(path.Substring(0,3));
            if(type!=3&&(allowJunction||type!=2))return false; // local removable media, never for shortcuts
            // A local-looking path can still redirect to a share or trigger a
            // cloud download. Inspect each component before going any deeper.
            string full=Path.GetFullPath(path);
            for(int i=3;i<=full.Length;i++)
            {
                if(i!=full.Length && full[i]!='\\')continue;
                string part=full.Substring(0,i);
                uint attr=GetFileAttributesW(part);
                const uint remote=0x1000 | 0x40000 | 0x400000;
                if(attr==uint.MaxValue || (attr&remote)!=0)return false;
                if((attr&0x400)!=0)
                {
                    if(!allowJunction)return false;
                    // Migrated local applications may sit behind a directory
                    // junction. Exclude symlinks and cloud-provider tags.
                    var search=FindFirstFileW(part,out var data);
                    if(search==new IntPtr(-1))return false;
                    FindClose(search);
                    if(data.tag!=0xA0000003)return false;
                }
            }
            return true;
        }
        // Non-authoritative display classification only. Use one limited
        // handle instead of a system process snapshot on every focus change.
        // Keep the old lookup for protected processes and nonstandard images.
        internal static string ProcessBaseName(uint pid)
        {
            if(pid==0||pid>int.MaxValue)return "";
            try{
                string path=ProcessFile(pid);
                if(path!=null&&path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)){
                    int first=path.LastIndexOf('\\')+1;
                    if(path.Length-first>4)return path.Substring(first,path.Length-first-4);
                }
                using(var app=System.Diagnostics.Process.GetProcessById((int)pid))return app.ProcessName;
            }
            catch(ArgumentException){}catch(InvalidOperationException){}
            catch(System.ComponentModel.Win32Exception){}catch(NotSupportedException){}
            return "";
        }
        internal static string ProcessFile(uint pid)
        {
            if(pid==0)return null;
            var process=OpenProcess(0x1000,false,pid);
            if(process==IntPtr.Zero)return null;
            try{return ImageFile(process);}
            finally {CloseHandle(process);}
        }
        internal static string ImageFile(IntPtr process)
        {
            int count=512;var path=new StringBuilder(count);
            if(QueryFullProcessImageNameW(process,0,path,ref count))return path.ToString();
            if(Marshal.GetLastWin32Error()!=122)return null; // ERROR_INSUFFICIENT_BUFFER
            count=32768;path=new StringBuilder(count);
            return QueryFullProcessImageNameW(process,0,path,ref count)?path.ToString():null;
        }
        static BitmapSource Read(Request work)
        {
            if(work.Id!=null && Regex.IsMatch(work.Id,@"\A[a-zA-Z0-9._-]+![a-zA-Z0-9._-]+\z"))
            {
                var packaged=ShellImage(@"shell:AppsFolder\"+work.Id);
                if(packaged!=null)return packaged;
            }
            return ReadLocal(work.Shortcut??ProcessFile(work.Pid));
        }
        // The file window has its own bounded queue. Only share extraction,
        // never the Dock's queue, request cache or rounded icon plate.
        internal static BitmapSource ReadLocal(string path,bool fileView=false)
        {
            if(!Local(path))return null;
            if(path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))
            {
                var link=(ILink)new ShellLinkObject();
                try
                {
                    ((IPersistFile)link).Load(path,0);
                    var buf=new StringBuilder(32768);
                    if(link.GetIconLocation(buf,buf.Capacity,out int index)==0)
                    {
                        string icon=Environment.ExpandEnvironmentVariables(buf.ToString().Trim('"'));
                        if(Local(icon))
                        {
                            var image=Extract(icon,index,fileView);
                            if(image!=null)return image;
                        }
                    }
                    buf.Clear();
                    if(link.GetPath(buf,buf.Capacity,IntPtr.Zero,4)!=0)return null;
                    path=Environment.ExpandEnvironmentVariables(buf.ToString().Trim('"'));
                }
                finally {Marshal.ReleaseComObject(link);}
            }
            if(!Local(path) || !path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return null;
            return Extract(path,0,fileView)??ShellImage(path);
        }
        internal static BitmapSource IconResource(string path,int index)=>
            Local(path)?Extract(path,index,true):null;
        static BitmapSource Extract(string path,int index,bool fileView=false)
        {
            string ext=Path.GetExtension(path).ToLowerInvariant();
            if(ext!=".exe" && ext!=".ico" && ext!=".dll" && ext!=".icl")return null;
            // A partially written game ICO can have a complete small frame
            // even when its high-resolution directory entry runs past EOF.
            for(int size=128;size>=32;size/=2)
            {
                if(PrivateExtractIconsW(path,index,size,size,out var h,IntPtr.Zero,1,0)==1 && h!=IntPtr.Zero)
                {
                    var image=TakeIcon(h,fileView);
                    if(image!=null)return image;
                }
                if(!fileView||ext!=".ico")break;
            }
            return null;
        }
        internal static BitmapSource TakeIcon(IntPtr h,bool fileView)
        {
            try{return Crop(Imaging.CreateBitmapSourceFromHIcon(h,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions()),fileView);}
            finally{DestroyIcon(h);}
        }
        static BitmapSource ShellImage(string path)
        {
            Guid iid=typeof(IFactory).GUID;
            if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out var source)<0 || source==null)return null;
            try
            {
                if(source.GetImage(new PixelSize{width=128,height=128},5,out var hb)<0 || hb==IntPtr.Zero)return null;
                try
                {
                    if(GetObjectW(hb,Marshal.SizeOf(typeof(Bitmap)),out var b)==0 || b.width<1 || b.height<1 ||
                       b.width>1024 || b.height>1024 || b.bpp!=32 || b.bits==IntPtr.Zero)return null;
                    var data=new byte[b.width*b.height*4];
                    for(int y=0;y<b.height;y++)
                        Marshal.Copy(IntPtr.Add(b.bits,(b.height-y-1)*b.stride),data,y*b.width*4,b.width*4);
                    return Crop(BitmapSource.Create(b.width,b.height,96,96,PixelFormats.Pbgra32,null,data,b.width*4));
                }
                finally {DeleteObject(hb);}
            }
            finally {Marshal.ReleaseComObject(source);}
        }
        [StructLayout(LayoutKind.Sequential)]struct PixelSize {public int width,height;}
        [StructLayout(LayoutKind.Sequential)]struct Bitmap
        {
            public int type,width,height,stride;
            public ushort planes,bpp;
            public IntPtr bits;
        }
        [ComImport,Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFactory
        {
            [PreserveSig]int GetImage(PixelSize size,uint flags,out IntPtr image);
        }
        [ComImport,Guid("00021401-0000-0000-C000-000000000046")]class ShellLinkObject {}
        [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ILink
        {
            [PreserveSig]int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int count,IntPtr data,int flags);
            void GetIDList();void SetIDList();void GetDescription();void SetDescription();
            void GetWorkingDirectory();void SetWorkingDirectory();void GetArguments();void SetArguments();
            void GetHotkey();void SetHotkey();void GetShowCmd();void SetShowCmd();
            [PreserveSig]int GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int count,out int index);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr ctx,ref Guid iid,out IFactory source);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint PrivateExtractIconsW(string file,int index,int w,int h,out IntPtr icon,IntPtr ids,uint count,uint flags);
        [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll",ExactSpelling=true)]static extern int GetObjectW(IntPtr obj,int size,out Bitmap bm);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern uint GetDriveTypeW(string path);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern uint GetFileAttributesW(string path);
        [StructLayout(LayoutKind.Explicit,Size=592)]struct FindData { [FieldOffset(36)]public uint tag; }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern IntPtr FindFirstFileW(string path,out FindData data);
        [DllImport("kernel32.dll")]static extern bool FindClose(IntPtr search);
        [DllImport("kernel32.dll")]static extern IntPtr OpenProcess(uint flags,bool inherit,uint pid);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
        static extern bool QueryFullProcessImageNameW(IntPtr h,uint flags,StringBuilder file,ref int size);
    }
}
