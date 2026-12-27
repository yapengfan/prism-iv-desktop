using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace Prism
{
    internal static class FlyoutTest
    {
        [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr CreateDesktopW(string name, string device, IntPtr mode, int flags, uint access, IntPtr sa);
        [DllImport("user32.dll", SetLastError=true)] static extern bool SetThreadDesktop(IntPtr h);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr h);
        [DllImport("user32.dll", CharSet=CharSet.Unicode,SetLastError=true)] static extern ushort RegisterClassW(ref WndClass cls);
        [DllImport("user32.dll", CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr CreateWindowExW(uint ex,string kind,string title,uint style,int x,int y,int w,int h,
             IntPtr parent,IntPtr menu,IntPtr instance,IntPtr data);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h,uint color,byte alpha,uint flags);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref uint on,int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out uint on,int size);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr h,uint msg,IntPtr wp,IntPtr lp);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string name);
        delegate IntPtr WndProc(IntPtr h,uint msg,IntPtr wp,IntPtr lp);
        static readonly WndProc Wnd = DefWindowProcW;
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct WndClass
        {
            public uint style;
            public WndProc proc;
            public int clsExtra,winExtra;
            public IntPtr instance,icon,cursor,brush;
            public string menu,kind;
        }

        static void Check(bool pass,string text){if(!pass)throw new Exception(text+" "+Marshal.GetLastWin32Error());}
        static Rect Zone(int i) => new Rect(115+200*i,515,20,20);
        static void Fixture(string id)
        {
            using(var ready = EventWaitHandle.OpenExisting(id+"Ready"))
            using(var stop = EventWaitHandle.OpenExisting(id+"Stop"))
            {
                var windows=new IntPtr[8];
                var module=GetModuleHandleW(null);
                foreach(var name in new[]{"TaskListThumbnailWnd","XamlExplorerHostIslandWindow","MockPrism","ControlCenterWindow"})
                {
                    var wc=new WndClass {proc=Wnd,instance=module,kind=name};
                    Check(RegisterClassW(ref wc)!=0,"register");
                }
                for(int i=0;i<windows.Length;++i)
                {
                    string name=i==7?"ControlCenterWindow":i==5?"XamlExplorerHostIslandWindow":i==3?"MockPrism":"TaskListThumbnailWnd";
                    uint ex=0x08000080u|(i==5?0u:8u)|(i==1?0x80000u:0);
                    var h=windows[i]=CreateWindowExW(ex,name,id,i==0?0x80000000u:0x90000000u,100+i*200,500,i==4?0:100,100,
                        IntPtr.Zero,IntPtr.Zero,module,IntPtr.Zero);
                    Check(h!=IntPtr.Zero,"create");
                    if(i==1)Check(SetLayeredWindowAttributes(h,0,0,2),"layer");
                    if(i==6){uint yes=1;Check(DwmSetWindowAttribute(h,13,ref yes,4)==0,"cloak");}
                }
                DwmGetWindowAttribute(windows[2],14,out uint visible,4);
                DwmGetWindowAttribute(windows[6],14,out uint hidden,4);
                Console.WriteLine("DWM visible={0}; cloaked={1}",visible,hidden);
                Check(!ShellState.ShouldYield(Rect.Empty,Rect.Empty,Zone(2),1),"self exclusion");
                ready.Set();
                stop.WaitOne(7000);
                foreach(var h in windows)DestroyWindow(h);
            }
        }
        static void Exercise(string id)
        {
            var main=new Rect(0,0,2560,1600);
            var second=new Rect(-1920,0,1920,1080);
            Check(WindowOps.CoversDockMonitor(true,main,main,main),"primary fullscreen");
            Check(!WindowOps.CoversDockMonitor(false,second,second,main),"secondary fullscreen");
            Check(WindowOps.CoversDockMonitor(false,new Rect(-1920,0,4480,1600),second,main),"spanning window");
            Check(!WindowOps.CoversDockMonitor(true,new Rect(0,0,2560,1467),main,main),"maximized work area");
            Check(ShellState.BoundedPopup("#32770")&&ShellState.BoundedPopup("#32768"),"dialogs and menus use bounds");
            Check(!ShellState.BoundedPopup("TaskSwitcherWnd"),"task switching still takes priority");
            using(var session=new TaskbarSession(null)){
                session.OnSessionMessage(0x02b1,7);Check(session.Dormant,"locked");
                session.OnSessionMessage(0x0218,4);session.OnSessionMessage(0x0218,18);
                Check(session.Dormant,"resume while still locked");
                session.OnSessionMessage(0x02b1,8);Check(!session.Dormant,"unlocked");
                session.OnSessionMessage(0x0218,4);Check(session.Dormant,"suspend");
                session.OnSessionMessage(0x0218,7);Check(!session.Dormant,"resume without lock");
            }
            Console.WriteLine("PASS monitor, popup, power and session state checks");
            using(var ready=new EventWaitHandle(false,EventResetMode.AutoReset,id+"Ready"))
            using(var stop=new EventWaitHandle(false,EventResetMode.AutoReset,id+"Stop"))
            using(var child=Process.Start(new ProcessStartInfo {
                FileName=System.Reflection.Assembly.GetExecutingAssembly().Location,
                Arguments=id,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden}))
            {
                try
                {
                    Check(ready.WaitOne(3500),"fixture");
                    var empty=Rect.Empty;
                    for(int i=0;i<7;++i)Check(ShellState.ShouldYield(empty,empty,Zone(i),1)==(i==2),"zone "+i);
                    Check(!ShellState.ShouldYield(empty,empty,new Rect(1500,614,100,40),1),"quick panel 14px above Dock");
                    Check(!ShellState.ShouldYield(empty,empty,new Rect(1500,600,100,40),1),"quick panel adjacent");
                    Check(ShellState.ShouldYield(empty,empty,new Rect(1500,599,100,40),1),"quick panel overlaps by 1px");
                    Check(ShellState.ShouldYield(new Rect(264,256,24,15),empty,empty,2),"2x DPI");
                    Check(ShellState.ShouldYield(empty,new Rect(348,345,28,12),empty,1.5),"1.5x DPI");
                    Check(!ShellState.ShouldYield(new Rect(600,515,20,25),empty,empty,1),"edge touching");
                    var watch=Stopwatch.StartNew();
                    for(int i=0;i<800;++i) ShellState.ShouldYield(Zone(0),Zone(1),Zone(6),1);
                    Console.WriteLine("Private flyout checks passed. Worst-path mean with 8 windows: {0:F4} ms.",watch.Elapsed.TotalMilliseconds/800);
                } finally { stop.Set();child.WaitForExit(2000); }
                Check(!ShellState.ShouldYield(emptyRect,emptyRect,Zone(2),1),"removed");
            }
        }
        static readonly Rect emptyRect=Rect.Empty;
        public static int Main(string[] args)
        {
            bool host=args.Length!=0;
            var id=host?args[0]:"PrismQA"+Guid.NewGuid().ToString("N");
            IntPtr test=CreateDesktopW(id,null,IntPtr.Zero,0,0xC7,IntPtr.Zero);
            Check(test!=IntPtr.Zero,"private desktop");
            Exception fail=null;
            var worker=new Thread(()=>{
                try{
                    Check(SetThreadDesktop(test),"assign desktop");
                    if(host)Fixture(id);else Exercise(id);
                }catch(Exception e){fail=e;}
            });
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();worker.Join();CloseDesktop(test);
            if(fail!=null){Console.WriteLine(fail);return 1;}
            return 0;
        }
    }
}
