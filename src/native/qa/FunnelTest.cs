using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace Prism
{
    internal static class FunnelTest
    {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateDesktopW(string name,string device,IntPtr mode,uint flags,uint access,IntPtr security);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr arg);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int how);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] static extern uint GetWindowLongW(IntPtr h,int key);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        static object Active()=>typeof(Funnel).GetField("active",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        static object Field(object o,string name)=>o.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(o);
        static void Check(bool value,string note){if(!value)throw new Exception(note);}
        static void Run()
        {
            var dispatcher=Dispatcher.CurrentDispatcher;
            IntPtr fixture=CreateWindowExW(0x08000080,"Static","PrismQA",0x80020000,120,70,680,456,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            Check(fixture!=IntPtr.Zero,"fixture creation");
            try{
                var tid=GetWindowThreadProcessId(fixture,out uint pid);
                var item=new TaskItem{Handle=fixture,Pid=pid,OwnerThread=tid};
                // Prism's rendering dispatcher already runs before a Dock click.
                var warm=new DispatcherFrame();
                EventHandler prime=(s,e)=>warm.Continue=false;
                var guard=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
                guard.Tick+=(s,e)=>warm.Continue=false;
                System.Windows.Media.CompositionTarget.Rendering+=prime;
                guard.Start();Dispatcher.PushFrame(warm);guard.Stop();
                System.Windows.Media.CompositionTarget.Rendering-=prime;
                var icon=new Rect((GetSystemMetrics(0)-100)/1.5,(GetSystemMetrics(1)-120)/1.5,38,38);
                Theme.Motion=true;Theme.PowerSave=false;Platform.Dpi=1.5;
                int commits=0;
                Action commit=()=>{commits++;ShowWindow(fixture,7);};
                Check(!Funnel.TryMinimize(item,icon,commit)&&commits==0,"hidden source fallback");
                ShowWindow(fixture,4);DwmFlush();
                Theme.Motion=false;
                Check(!Funnel.TryMinimize(item,icon,commit)&&commits==0,"motion off");
                Theme.Motion=true;
                item.Pid++;
                Check(!Funnel.TryMinimize(item,icon,commit)&&commits==0,"stale source");
                item.Pid--;
                Console.WriteLine("System animations: {0}/{1}; high contrast={2}; remote={3}",SystemParameters.ClientAreaAnimation,SystemParameters.MinimizeAnimation,SystemParameters.HighContrast,System.Windows.Forms.SystemInformation.TerminalServerSession);
                for(int i=0;i<3;i++){
                    if(i>0){ShowWindow(fixture,4);DwmFlush();}
                    var time=Stopwatch.StartNew();
                    Check(Funnel.TryMinimize(item,icon,commit),"private DWM host unavailable after "+time.ElapsedMilliseconds+" ms");
                    var obj=Active();
                    Check(obj!=null&&commits==i+1&&IsIconic(fixture),"commit once");
                    var host=(IntPtr)Field(obj,"host");
                    Check((GetWindowLongW(host,-20)&0x080800A0)==0x080800A0,"overlay flags");
                    Console.WriteLine("Pass {0}, setup={1}ms, strips={2}",i+1,time.ElapsedMilliseconds,Field(obj,"count"));
                    if(i==1){
                        // Reproduce a compositor that stops notifying the WPF
                        // owner mid-flight. The native thumbnail must finish.
                        var callback=obj.GetType().GetMethod("Frame",BindingFlags.NonPublic|BindingFlags.Instance);
                        System.Windows.Media.CompositionTarget.Rendering-=(EventHandler)Delegate.CreateDelegate(typeof(EventHandler),obj,callback);
                        Console.WriteLine("Suspended WPF callback");
                    }
                    if(i<2)
                    {
                        var frame=new DispatcherFrame();
                        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(12)};
                        timer.Tick+=(s,e)=>{if(Active()==null||time.ElapsedMilliseconds>800)frame.Continue=false;};
                        timer.Start();Dispatcher.PushFrame(frame);timer.Stop();
                        Console.WriteLine("Natural stop {0}ms. Last rendered update {1}ms.",time.ElapsedMilliseconds,Field(obj,"last"));
                        Check(Active()==null,"bounded lifetime");
                        Check((double)Field(obj,"last")>=230,"early abort");
                    }
                    else Funnel.Finish();
                    Funnel.Finish();
                    Check(!IsWindow(host)&&Active()==null&&commits==i+1,"release host and callback");
                }
                Console.WriteLine("PASS private desktop, hidden/stale/motion fallback, completion and forced finish");
            }
            finally{Funnel.Finish();DestroyWindow(fixture);dispatcher.InvokeShutdown();}
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct StartInfo {
            public int Size;
            public string Reserved,Desktop,Title;
            public int X,Y,W,H,BytesX,BytesY,Fill,Flags;
            public short Show,Extra;
            public IntPtr ExtraPtr,StdIn,StdOut,StdErr;
        }
        [StructLayout(LayoutKind.Sequential)] struct Child {public IntPtr Process,Thread;public uint Pid,Tid;}
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool CreateProcessW(string exe,System.Text.StringBuilder args,IntPtr psa,IntPtr tsa,bool inherit,
            uint flags,IntPtr env,string dir,ref StartInfo start,out Child child);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int code);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h,uint timeout);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h,out int code);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint id);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformationW(IntPtr h,int n,System.Text.StringBuilder name,int bytes,out int size);
        [STAThread] public static int Main(string[] args)
        {
            if(args.Length>0)
            {
                var name=new System.Text.StringBuilder(128);
                if(!args[0].StartsWith("PrismFunnel") || !GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),
                    2,name,256,out _)||name.ToString()!=args[0])return 4;
                try{Run();return 0;}catch(Exception e){Console.WriteLine(e);return 2;}
            }
            var id="PrismFunnel"+Guid.NewGuid().ToString("N");
            IntPtr desktop=CreateDesktopW(id,null,IntPtr.Zero,0,0xC7,IntPtr.Zero);
            if(desktop==IntPtr.Zero)return 1;
            Child child=default;
            try{
                var exe=Assembly.GetExecutingAssembly().Location;
                var si=new StartInfo{Size=Marshal.SizeOf(typeof(StartInfo)),Desktop=id,Flags=0x100,
                    StdIn=GetStdHandle(-10),StdOut=GetStdHandle(-11),StdErr=GetStdHandle(-12)};
                if(!CreateProcessW(exe,new System.Text.StringBuilder("\""+exe+"\" "+id),IntPtr.Zero,IntPtr.Zero,true,
                    0x08000000,IntPtr.Zero,null,ref si,out child))return 5;
                if(WaitForSingleObject(child.Process,8500)!=0||!GetExitCodeProcess(child.Process,out int code))return 6;
                return code;
            }finally{
                if(child.Process!=IntPtr.Zero){CloseHandle(child.Process);CloseHandle(child.Thread);}
                CloseDesktop(desktop);
            }
        }
    }
}
