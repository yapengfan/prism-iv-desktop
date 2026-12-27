using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;

namespace Prism
{
    internal static class OpsTest
    {
        [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr CreateDesktopW(string name, string device, IntPtr mode, int flags, uint access, IntPtr sa);
        [DllImport("user32.dll", SetLastError=true)] static extern bool SetThreadDesktop(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Bounds rect);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);
        [StructLayout(LayoutKind.Sequential)] struct Bounds { public int Left, Top, Right, Bottom; }
        static class Fixture
        {
            sealed class InvisibleForm : Form { protected override bool ShowWithoutActivation => true; }
            internal static void Run(string id)
            {
                var main = new InvisibleForm { Text=id, StartPosition=FormStartPosition.Manual, Left=-14100, Top=-14000, Width=400, Height=200, Opacity=0 };
                int closes=0;
                var watchdog = new System.Windows.Forms.Timer { Interval=7500 };
                watchdog.Tick += (s,e)=>{closes=1;Application.Exit();};
                watchdog.Start();
                main.FormClosing+=(s,e)=>{ if(++closes==1) { e.Cancel=true; main.Text=id+" cancelled"; } };
                Application.Run(main);
            }
        }
        static void Verify(bool value, string note) { if (!value) throw new Exception(note); }
        static void Until(Func<bool> condition, string note)
        {
            for(int i=0;i<100;i++){if (condition()) return; Thread.Sleep(22);}
            throw new Exception(note);
        }
        static void Exercise(string id)
        {
            using (var child=Process.Start(new ProcessStartInfo {
                FileName=System.Reflection.Assembly.GetExecutingAssembly().Location,
                Arguments=id,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden}))
            {
                TaskItem get()=>WindowOps.List().Find(t=>t.Pid==(uint)child.Id);
                Until(()=>get()!=null || child.HasExited,"fixture not listed");
                var task=get();
                Verify(task!=null && task.Title==id && task.Key=="ops","fixture identity");
                IntPtr target=task.Handle;
                bool act(string command)=>WindowOps.Act(task,command);
                Verify(!act("other"),"unknown verb");
                task.Pid++;
                Verify(!act("close"),"stale pid");
                task.Pid--;
                var area=Screen.FromHandle(target).WorkingArea;
                Bounds rect(){GetWindowRect(target,out Bounds r);return r;}
                Verify(act("left"),"left");
                Until(()=>Math.Abs(rect().Left-area.Left)<40,"left bounds");
                Verify(act("right"),"right");
                Until(()=>Math.Abs(rect().Right-area.Right)<40,"right bounds");
                Verify(act("center"),"center");
                Until(()=>Math.Abs(rect().Right+rect().Left-area.Left-area.Right)<40,"center bounds");
                Verify(act("max"),"max");
                Until(()=>IsZoomed(target),"max state");
                Verify(act("left"),"max->left");
                Until(()=>!IsZoomed(target) && Math.Abs(rect().Right-area.Left-area.Width/2)<40,"max->left bounds");
                Verify(act("min"),"min");
                Until(()=>get()?.Minimized==true,"min state");
                Verify(act("center"),"min->center");
                Until(()=>get()?.Minimized==false && Math.Abs(rect().Right+rect().Left-area.Left-area.Right)<40,"min->center bounds");
                Verify(act("min"),"min again");
                Until(()=>get()?.Minimized==true,"min again state");
                bool accepted=act("switch");
                Until(()=>get()?.Minimized==false,"switch->restore");
                Console.WriteLine("Switch response="+accepted+"; private desktop foreground matches="+(WindowOps.Foreground==target));
                Verify(act("close"),"close request 1");
                Until(()=>get()?.Title==id+" cancelled","app cancellation");
                Verify(act("close"),"close request 2");
                Verify(child.WaitForExit(1500),"fixture did not close");
                Verify(!act("close"),"dead handle");
                Console.WriteLine("Disposable private desktop fixture passed: identity, stale HWND, snap, center, max, min, restore, close cancellation.");
            }
        }
        public static int Main(string[] args)
        {
            bool host=args.Length!=0;
            var id=host?args[0]:"PrismQA"+Guid.NewGuid().ToString("N");
            // The QA desktop is private and is never switched onto the display.
            IntPtr test=CreateDesktopW(id,null,IntPtr.Zero,0,0x0002|0x0001|0x0080|0x0040,IntPtr.Zero);
            if(test==IntPtr.Zero){Console.WriteLine("Desktop unavailable "+Marshal.GetLastWin32Error());return 1;}
            Exception fail=null;
            var worker=new Thread(()=>{
                try{
                    Verify(SetThreadDesktop(test),"Cannot enter private test desktop: "+Marshal.GetLastWin32Error());
                    if(host)Fixture.Run(id);else Exercise(id);
                }catch(Exception e){fail=e;}
            });
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();worker.Join();CloseDesktop(test);
            if(fail!=null){Console.WriteLine(fail);return 1;}
            return 0;
        }
    }
}
