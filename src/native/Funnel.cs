using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Prism
{
    // DWM supplies all content, including the last presented frame of an iconic
    // window. Only our temporary, input-transparent popup gets a clipping region.
    internal static class Funnel
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Box {
            public int L,T,R,B;
            public int W=>R-L;
            public int H=>B-T;
            public Box(int l,int t,int r,int b){L=l;T=t;R=r;B=b;}
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Pt { public int X,Y; public Pt(int x,int y){X=x;Y=y;} }
        [StructLayout(LayoutKind.Sequential)]
        struct Props {
            public uint Flags;
            public Box Destination,Source;
            public byte Opacity;
            public int Visible,ClientOnly;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr arg);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h,IntPtr rgn,bool redraw);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h,uint color,byte alpha,uint flags);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr h,out uint affinity);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Box rect);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool ProcessIdToSessionId(uint pid,out uint session);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("gdi32.dll")] static extern IntPtr CreatePolygonRgn([In] Pt[] points,int count,int mode);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out Box bounds,int bytes);
        [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int Cloaked(IntPtr h,int attr,out uint flags,int bytes);
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest,IntPtr src,out IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb,out Pt size);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb,ref Props props);
        [DllImport("dwmapi.dll")] static extern int DwmIsCompositionEnabled(out int enabled);

        static Flight active;
        public static void Finish()
        {
            var f=active;
            if(f==null)return;
            if(f.Owner.CheckAccess())f.Stop();
            else if(!f.Owner.HasShutdownStarted)f.Owner.BeginInvoke((Action)f.Stop);
        }

        // False means the caller still owns the action. Once a full, clipped
        // first frame exists we commit exactly once, not after a second delay.
        public static bool TryMinimize(TaskItem item,Rect dockIconScreenDip,Action commit)
        {
            if(commit==null||item==null||item.Handle==IntPtr.Zero||item.Minimized||dockIconScreenDip.IsEmpty)return false;
            var dispatcher=Dispatcher.FromThread(System.Threading.Thread.CurrentThread);
            if(dispatcher==null||dispatcher.HasShutdownStarted||active!=null)return false;
            var f=new Flight(dispatcher,item);
            try
            {
                if(!Theme.Animate||!SystemParameters.MinimizeAnimation||
                   SystemParameters.HighContrast||System.Windows.Forms.SystemInformation.TerminalServerSession||
                   (Theme.PowerSave&&Platform.Battery)||!f.Prepare(dockIconScreenDip))
                { f.Stop();return false; }
                active=f;
                f.Start();
            }
            catch { f.Stop();return false; }
            try { commit(); }
            catch { f.Stop();throw; }
            return true;
        }

        sealed class Flight
        {
            internal readonly Dispatcher Owner;
            readonly TaskItem item;
            readonly Stopwatch time=new Stopwatch();
            readonly DispatcherTimer timeout;
            IntPtr host;
            IntPtr[] tiles;
            int count;
            Pt[] outline;
            Box start,end,crop;
            bool subscribed;
            double last;
            const int Duration=335;
            internal Flight(Dispatcher ui,TaskItem source)
            {
                Owner=ui;item=source;
                // An occluded WPF surface can stop raising Rendering while DWM
                // still presents our native thumbnail host. Only tick during
                // the flight, and never repeat work done by a recent frame.
                timeout=new DispatcherTimer(DispatcherPriority.Normal,ui){Interval=TimeSpan.FromMilliseconds(34)};
                timeout.Tick+=(s,e)=>{
                    if(!subscribed)return;
                    double now=time.Elapsed.TotalMilliseconds;
                    if(now>=Duration||now-last>=26)Frame(s,e);
                };
            }
            bool Current()
            {
                uint thread=GetWindowThreadProcessId(item.Handle,out uint pid);
                return thread!=0&&pid==item.Pid&&(item.OwnerThread==0||item.OwnerThread==thread);
            }
            internal bool Prepare(Rect icon)
            {
                IntPtr src=item.Handle;
                if(!Current()||!IsWindowVisible(src)||IsIconic(src)||!IsWindowEnabled(src)||GetAncestor(src,2)!=src||
                    !ProcessIdToSessionId(item.Pid,out var session)||!ProcessIdToSessionId(GetCurrentProcessId(),out var self)||session!=self||
                    DwmIsCompositionEnabled(out int composed)!=0||composed==0||
                    (GetWindowDisplayAffinity(src,out uint affinity)&&affinity!=0)||
                    Cloaked(src,14,out uint cloak,4)!=0||cloak!=0||!GetWindowRect(src,out var outer)||
                    DwmGetWindowAttribute(src,9,out var frame,16)!=0||frame.W<100||frame.H<96)return false;

                int sw=GetSystemMetrics(0),sh=GetSystemMetrics(1);
                double dpi=Platform.Dpi;
                if(!(dpi>=.75&&dpi<=5&&icon.Width>0&&icon.Height>0&&icon.Width<=180&&icon.Height<=160))return false;
                int cx=Round((icon.Left+icon.Width*.5)*dpi),cy=Round((icon.Top+icon.Height*.5)*dpi);
                int rx=Math.Max(3,Round(Math.Min(18,icon.Width*.35)*dpi)),ry=Math.Max(3,Round(7*dpi));
                if(cx-rx<0||cx+rx>sw||cy+ry>sh||cy-ry-frame.T<120||
                   frame.L < -12||frame.T < -12||frame.R>sw+12||frame.B>sh+12)return false;
                var visible=new Box(Math.Max(0,frame.L),Math.Max(0,frame.T),Math.Min(sw,frame.R),Math.Min(frame.B,cy-ry));
                if(visible.H<96||visible.W<100)return false;
                int x=Math.Min(visible.L,cx-rx),y=visible.T,w=Math.Max(visible.R,cx+rx)-x,h=cy+ry-y;
                start=new Box(visible.L-x,0,visible.R-x,visible.H);
                end=new Box(cx-rx-x,cy-ry-y,cx+rx-x,h);

                // TOPMOST | TOOLWINDOW | LAYERED | TRANSPARENT | NOACTIVATE.
                // Position just below our Dock if it is still on screen.
                host=CreateWindowExW(0x080800A8,"Static",null,0x80000004,x,y,w,h,
                     IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
                if(host==IntPtr.Zero||!SetLayeredWindowAttributes(host,0,255,2))return false;
                var budget=Stopwatch.StartNew();
                tiles=new IntPtr[Math.Min(128,Math.Max(28,visible.H/8))];
                for(;count<tiles.Length;count++){
                    if(DwmRegisterThumbnail(host,src,out tiles[count])!=0||tiles[count]==IntPtr.Zero)break;
                    if(count%8==7&&budget.ElapsedMilliseconds>40)return false;
                }
                if(count<24||DwmQueryThumbnailSourceSize(tiles[0],out var size)!=0||size.X<90||size.Y<90)return false;
                var origin=Math.Abs(size.X-outer.W)+Math.Abs(size.Y-outer.H)<Math.Abs(size.X-frame.W)+Math.Abs(size.Y-frame.H)?outer:frame;
                crop=new Box(Math.Max(0,visible.L-origin.L),Math.Max(0,visible.T-origin.T),
                    Math.Min(size.X,visible.R-origin.L),Math.Min(size.Y,visible.B-origin.T));
                if(Math.Abs(crop.W-visible.W)>18||Math.Abs(crop.H-visible.H)>18)return false;
                outline=new Pt[2*(count+1)];
                if(!Draw(0)||!Current()||IsIconic(src)||budget.ElapsedMilliseconds>75)return false;
                var after=new IntPtr(-1);
                if(Application.Current!=null)foreach(Window window in Application.Current.Windows)
                    if(window.IsVisible&&window.Topmost&&window.Title=="Prism Dock")
                    {after=new WindowInteropHelper(window).Handle;break;}
                return SetWindowPos(host,after,x,y,w,h,0x0050);
            }

            static int Round(double x)=>(int)Math.Round(x);
            static double Ease(double p){p=Math.Max(0,Math.Min(1,p));return p*p*(3-2*p);}
            static int Mix(int a,int b,double weight)=>Round(a+(b-a)*weight);
            // A traveling contraction starts at the lower edge. The leading
            // rows advance first; the top glides after them on a shorter path.
            bool Draw(double p)
            {
                int n=count;
                for(int i=0;i<=n;i++)
                {
                    double row=(double)i/n;
                    double squeeze=Ease((p-.34*(1-row))/.66);
                    double drop=Ease((p-.15*(1-row))/(.85+.15*row));
                    int y=Mix(Round(start.H*row),end.T+Round(end.H*row),drop);
                    outline[i]=new Pt(Mix(start.L,end.L,squeeze),y);
                    outline[2*n+1-i]=new Pt(Mix(start.R,end.R,squeeze),y);
                }
                int next=0;
                for(int i=0;i<n;i++)
                {
                    var a=outline[i];var b=outline[i+1];
                    var ra=outline[2*n+1-i];var rb=outline[2*n-i];
                    var unit=new Props{Flags=8,Visible=0};
                    if(b.Y>a.Y)
                    {
                        int upper=crop.T+crop.H*next/n,lower=crop.T+crop.H*(i+1)/n;
                        unit.Flags=31;unit.Visible=1;unit.Opacity=255;
                        unit.Source=new Box(crop.L,upper,crop.R,lower);
                        unit.Destination=new Box(Math.Min(a.X,b.X),a.Y,Math.Max(ra.X,rb.X),b.Y);
                        next=i+1;
                    }
                    if(DwmUpdateThumbnailProperties(tiles[i],ref unit)!=0)return false;
                }
                var region=CreatePolygonRgn(outline,outline.Length,2);
                if(region==IntPtr.Zero)return false;
                if(SetWindowRgn(host,region,false)==0){DeleteObject(region);return false;}
                if(p>.79&&!SetLayeredWindowAttributes(host,0,(byte)Round(255*(1-Ease((p-.79)/.21))),2))return false;
                return true;
            }
            internal void Start()
            {
                time.Start();subscribed=true;
                CompositionTarget.Rendering+=Frame;timeout.Start();
            }
            void Frame(object sender,EventArgs e)
            {
                double now=time.Elapsed.TotalMilliseconds;
                if(!subscribed||now<Duration&&now-last<6)return;
                try{
                    if(now>=Duration||!Current()||!IsWindowVisible(item.Handle))
                    {Stop();return;}
                    // Never move a facsimile while an unresponsive application
                    // remains on screen. The async minimize must have landed.
                    if(!IsIconic(item.Handle)){if(last!=0||now>78)Stop();return;}
                    if(!Draw(now/Duration)){Stop();return;}
                    last=now;
                }catch{Stop();}
            }
            internal void Stop()
            {
                if(subscribed){subscribed=false;CompositionTarget.Rendering-=Frame;timeout.Stop();}
                if(host!=IntPtr.Zero){
                    SetWindowPos(host,IntPtr.Zero,0,0,0,0,0x0097); // hide before unregistering tiles
                    if(tiles!=null)foreach(var tile in tiles)if(tile!=IntPtr.Zero)DwmUnregisterThumbnail(tile);
                    DestroyWindow(host);host=IntPtr.Zero;
                }
                if(active==this)active=null;
            }
        }
    }
}
