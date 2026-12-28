// Compile independently of Prism. No desktop switching, SendInput or global settings.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Prism
{
    internal static partial class LiveSmoke
    {
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct Startup
        {
            public int Size;
            public string Reserved, Desktop, Title;
            public int X,Y,Width,Height,BufferX,BufferY,Fill,Flags;
            public short Show,ReservedCount;
            public IntPtr ReservedBytes,In,Out,Err;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Child
        {
            public IntPtr Process,Thread;
            public uint Pid,Tid;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { public int L,T,R,B; }
        delegate bool Callback(IntPtr window, IntPtr arg);
        [DllImport("user32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
        static extern IntPtr CreateDesktopW(string name, string device, IntPtr mode, int flags, uint access, IntPtr security);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll")] static extern bool EnumDesktopWindows(IntPtr desktop, Callback cb, IntPtr arg);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Bounds r);
        [DllImport("user32.dll")] static extern uint GetWindowLongW(IntPtr h, int index);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)]
        static extern int GetWindowTextW(IntPtr h, StringBuilder title, int count);
        [DllImport("user32.dll")] static extern bool PostThreadMessageW(uint thread, int message, IntPtr wp, IntPtr lp);
        [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
        static extern bool CreateProcessW(string file, StringBuilder cmd, IntPtr ps, IntPtr ts, bool inherit, uint flags,
            IntPtr env, string folder, ref Startup si, out Child process);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr process,uint ms);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process,out uint code);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr process,out long created,out long exited,out long kernel,out long user);
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process,uint code);
        static readonly string[] Titles={"Prism Dock","Prism Menu","Prism Status","Prism · 窗口总览"};
        const int Dock=1, OldTopBars=2|4, Overview=8, DuplicateDock=16;

        static int Inspect(IntPtr desktop, uint pid, out string details)
        {
            int bits=0,dockCount=0;
            var text=new StringBuilder();
            var title=new StringBuilder(96);
            EnumDesktopWindows(desktop,(h,unused)=>{
                if(GetWindowThreadProcessId(h,out uint owner)==0 || owner!=pid || !IsWindowVisible(h)) return true;
                if(GetWindowTextW(h,title,title.Capacity)<=0)return true;
                int slot=Array.IndexOf(Titles,title.ToString());
                // Count visible HWNDs, not just unique titles. A second Dock or a
                // legacy bar is a regression even during startup or a transition.
                if(slot==0 && ++dockCount>1)bits|=DuplicateDock;
                if(slot==1 || slot==2)bits|=1<<slot;
                if(slot<0 || !GetWindowRect(h,out Bounds b))return true;
                int w=b.R-b.L,ht=b.B-b.T;
                if(w<32 || ht<12)return true;
                uint style=GetWindowLongW(h,-20);
                bits |= 1<<slot;
                text.AppendFormat("{0} {1}x{2} @{3},{4} [tool={5}, noactivate={6}]  ",
                    Titles[slot],w,ht,b.L,b.T,(style&0x80)!=0,(style&0x8000000)!=0);
                return true;
            },IntPtr.Zero);
            details=text.ToString();
            return bits;
        }
        static long Ticks(IntPtr process)
        {
            return GetProcessTimes(process,out _,out _,out long kernel,out long user) ? kernel+user : -1;
        }
        static int Test(string file,bool smoke)
        {
            string name="PrismQA"+Guid.NewGuid().ToString("N");
            // Read, create windows/menus, enumerate and write on this temporary desktop only.
            IntPtr desktop=CreateDesktopW(name,null,IntPtr.Zero,0,0xC7,IntPtr.Zero);
            if(desktop==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),"CreateDesktopW");
            Child child=default;
            EventWaitHandle shutdown=null;
            try
            {
                var si=new Startup{Size=Marshal.SizeOf(typeof(Startup)),Desktop=name};
                var command=new StringBuilder("\""+file+"\""+(smoke?" --smoke":""));
                var wall=Stopwatch.StartNew();
                if(!CreateProcessW(file,command,IntPtr.Zero,IntPtr.Zero,false,0x08000000,
                    IntPtr.Zero,Path.GetDirectoryName(file),ref si,out child))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),"CreateProcessW");
                long ready=-1,first=-1,last=-1,firstCpu=-1,lastCpu=-1;
                shutdown=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\WindUI.Prism.QA.Stopping."+child.Pid,out bool created);
                if(!created)throw new InvalidOperationException("Test signal already in use");
                long stopping=-1;
                bool memorySample=false;
                int samples=0,all=0,seen=0,overview=0;
                bool interaction=Path.GetFileName(file)=="InteractionTest.exe"||Path.GetFileName(file)=="MissionLiveTest.exe";
                string initial="",stable="";
                bool longBoard=Path.GetFileName(file)=="BoardSoakTest.exe"&&Environment.GetEnvironmentVariable("PRISM_QA_BOARD_LONG")=="1";
                while(wall.ElapsedMilliseconds<(longBoard?75000:Path.GetFileName(file)=="SetupTest.exe"?35000:Path.GetFileName(file)=="MediaThumbnailTest.exe"?30000:Path.GetFileName(file)=="BoardSoakTest.exe"||Path.GetFileName(file)=="FilePeerTest.exe"||Path.GetFileName(file)=="DragDesktopTest.exe"?20000:interaction||Path.GetFileName(file)=="DockMotionTest.exe"||Path.GetFileName(file)=="PressureTest.exe"||Path.GetFileName(file)=="AnimationBudgetTest.exe"||Path.GetFileName(file)=="SortGestureTest.exe"?20000:13500) && WaitForSingleObject(child.Process,90)==258)
                {
                    long elapsed=wall.ElapsedMilliseconds;
                    int bits=Inspect(desktop,child.Pid,out string info);
                    if((bits&(OldTopBars|DuplicateDock))!=0 && (seen&(OldTopBars|DuplicateDock))==0)
                        Console.WriteLine("Unexpected top bar or duplicate Dock at {0}ms: {1}",elapsed,info);
                    if((bits&~seen)!=0)initial=info;
                    seen|=bits;
                    // A WPF shutdown can spend a few hundred ms waiting for
                    // DWM after the explicit quit. Still check duplicates,
                    // process timeout and exit status during that interval.
                    if(shutdown.WaitOne(0)){
                        if(stopping<0)stopping=elapsed;
                        continue;
                    }
                    if(bits==Dock && ready<0) ready=elapsed;
                    if(ready<0 || elapsed-ready<1000)continue;
                    // Mission intentionally replaces the Dock. Do not relax
                    // the production smoke test, or count a blank desktop as valid.
                    if(interaction&&bits==Overview&&++overview<=10)continue;
                    // A still-visible Dock can overlap the opening overview.
                    if(interaction)bits &= ~Overview;
                    if(bits!=Dock)Console.WriteLine("Visibility transition at {0}ms slots={1}",elapsed,bits);
                    ++samples;
                    if(bits==Dock)
                    {
                        ++all;stable=info;
                        if(first<0){first=elapsed;firstCpu=Ticks(child.Process);}
                        if(!memorySample && elapsed-first>=3600 && Path.GetFileName(file)=="Prism.exe")
                        {
                            memorySample=true;
                            using(var current=Process.GetProcessById((int)child.Pid))
                                Console.WriteLine("4.6s after visible: private={0:F2}MiB working={1:F2}MiB handles={2}",
                                  current.PrivateMemorySize64/1048576.0,current.WorkingSet64/1048576.0,current.HandleCount);
                        }
                        if(elapsed-first<=4200){last=elapsed;lastCpu=Ticks(child.Process);}
                    }
                    if(!smoke && first>=0 && elapsed-first>4300)break;
                }
                bool rail=Path.GetFileName(file)=="SetupTest.exe"||Path.GetFileName(file)=="QuickRailTest.exe"||Path.GetFileName(file)=="BrowserPerfTest.exe"||Path.GetFileName(file)=="WatchPerfTest.exe"||Path.GetFileName(file)=="SortGestureTest.exe";
                if(!rail)Console.WriteLine("Private desktop. first-ready={0}ms, single visible Dock={1}/{2} polls.",ready,all,samples);
                Console.WriteLine((stable.Length==0?initial:stable).Trim());
                if(last>first && lastCpu>=firstCpu && firstCpu>=0)
                {
                    double ms=(lastCpu-firstCpu)/10000.0;
                    Console.WriteLine("CPU {0:F2}ms / {1}ms wall, {2:F2}% of one logical CPU ({3} available).",
                        ms,last-first,ms*100/(last-first),Environment.ProcessorCount);
                }
                bool running=WaitForSingleObject(child.Process,0)==258;
                if(stopping>=0)Console.WriteLine("Explicit shutdown at {0}ms, process drain {1}ms.",stopping,wall.ElapsedMilliseconds-stopping);
                if(!running && GetExitCodeProcess(child.Process,out uint code))
                {
                    Console.WriteLine("Child exited 0x{0:X8} at {1}ms.",code,wall.ElapsedMilliseconds);
                    if(code!=0)return 4;
                }
                if(smoke && running){Console.WriteLine("Smoke child auto-exit timeout.");return 3;}
                if(rail)return seen==0 && !running ? 0:5; // Standalone UI fixture; never run a Dock here.
                if((seen&(OldTopBars|DuplicateDock))!=0)return 5;
                return all>=15 && samples-all<=2 ? 0:2;
            }
            finally
            {
                shutdown?.Dispose();
                if(child.Process!=IntPtr.Zero)
                {
                    if(WaitForSingleObject(child.Process,0)==258)
                    {
                        // WM_QUIT is scoped to the UI thread of the process we just spawned.
                        PostThreadMessageW(child.Tid,0x12,IntPtr.Zero,IntPtr.Zero);
                        if(WaitForSingleObject(child.Process,2500)==258)
                        {
                            Console.WriteLine("Unresponsive private child. Ending that child only.");
                            TerminateProcess(child.Process,88);
                            WaitForSingleObject(child.Process,1500);
                        }
                    }
                    CloseHandle(child.Thread);CloseHandle(child.Process);
                }
                CloseDesktop(desktop);
            }
        }
        [DllImport("user32.dll")]static extern bool PostMessageW(IntPtr h,int msg,IntPtr w,IntPtr l);
        // Test the unpacked executable, including its real entry point, with no
        // running shell or live associations. Only this desktop's test children
        // can be closed. The folder and selected item belong to this package.
        internal static int TestFiles(string file,string first="--folder ThisPC")
        {
            string name="PrismQA"+Guid.NewGuid().ToString("N");
            string dir=Path.GetDirectoryName(file);
            string note=Path.Combine(dir,"使用说明.txt");
            if(Path.GetFileName(file)!="Prism.exe"||!File.Exists(note))return 1;
            IntPtr desktop=CreateDesktopW(name,null,IntPtr.Zero,0,0xC7,IntPtr.Zero);
            if(desktop==IntPtr.Zero)return 2;
            var children=new List<Child>();
            Child Start(string args){
                var si=new Startup{Size=Marshal.SizeOf(typeof(Startup)),Desktop=name};
                if(!CreateProcessW(file,new StringBuilder("\""+file+"\" "+args),IntPtr.Zero,IntPtr.Zero,false,0x08000000,
                    IntPtr.Zero,dir,ref si,out var c))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                children.Add(c);return c;
            }
            IntPtr Find(Child c,string title){
                var time=Stopwatch.StartNew();
                while(time.ElapsedMilliseconds<5400&&WaitForSingleObject(c.Process,65)==258){
                    IntPtr found=IntPtr.Zero;int count=0;bool dock=false;
                    EnumDesktopWindows(desktop,(h,unused)=>{
                        if(!IsWindowVisible(h))return true;
                        var t=new StringBuilder(512);GetWindowTextW(h,t,t.Capacity);
                        if(t.ToString()=="Prism Dock")dock=true;
                        if(t.ToString().EndsWith(" · Prism",StringComparison.Ordinal))count++;
                        if(GetWindowThreadProcessId(h,out var pid)!=0&&pid==c.Pid&&t.ToString()==title+" · Prism")found=h;
                        return true;
                    },IntPtr.Zero);
                    if(dock||count>1)throw new InvalidOperationException("Duplicate surface in file-only launch");
                    if(found!=IntPtr.Zero)return found;
                }
                throw new TimeoutException("Missing Prism file window: "+title);
            }
            bool Done(Child c)=>WaitForSingleObject(c.Process,4900)==0&&GetExitCodeProcess(c.Process,out var code)&&code==0;
            try{
                var main=Start(first);
                var window=Find(main,"此电脑");
                Thread.Sleep(800);
                string folder=Path.GetFileName(dir);
                foreach(string command in new[]{"--folder \""+dir+"\"","--files-show","--select \""+note+"\""}){
                    if(!Done(Start(command))||Find(main,folder)!=window)return 3;
                }
                if(!Done(Start("--folder ThisPC"))||Find(main,"此电脑")!=window)return 4;
                Thread.Sleep(700);
                if(!PostMessageW(window,0x10,IntPtr.Zero,IntPtr.Zero)||!Done(main))return 5;
                Console.WriteLine("PASS packaged cold "+first+", folder, show, select, return and close. Same PID and HWND. No Dock.");
                return 0;
            }finally{
                foreach(var c in children){
                    if(WaitForSingleObject(c.Process,0)==258){
                        PostThreadMessageW(c.Tid,0x12,IntPtr.Zero,IntPtr.Zero);
                        if(WaitForSingleObject(c.Process,2700)==258){TerminateProcess(c.Process,88);WaitForSingleObject(c.Process,1200);}
                    }
                    CloseHandle(c.Thread);CloseHandle(c.Process);
                }
                CloseDesktop(desktop);
            }
        }
        public static int Main(string[] args)
        {
            if(args.Length!=2 || args[1]!="--smoke" || !File.Exists(args[0]))
            {
                Console.Error.WriteLine("LiveSmoke.exe <path-to-Prism.exe> --smoke");
                return 1;
            }
            try{return Test(Path.GetFullPath(args[0]),args.Length==2);}
            catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
