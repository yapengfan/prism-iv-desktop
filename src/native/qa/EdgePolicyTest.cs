// Invoke only under LiveSmoke.exe --smoke. Both processes must remain on
// the same private test desktop. No input automation or persisted settings.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Forms = System.Windows.Forms;

namespace Prism
{
    internal static class EdgePolicyTest
    {
        const int Corner = 33, AppChangesCorner = 0x8000 + 137;
        const int Square = 1, Round = 2, Small = 3;
        const string Title = "Window edge probe";
        static readonly string Log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "edge-policy.log");

        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint tid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool GetUserObjectInformationW(IntPtr desktop, int index, StringBuilder value, uint bytes, out uint needed);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int id, out int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int id, ref int value, int size);

        static string DesktopName()
        {
            var name = new StringBuilder(160);
            if (!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()), 2, name, 320, out _))
                return null;
            string s = name.ToString();
            return s.StartsWith("PrismQA", StringComparison.Ordinal) && Guid.TryParseExact(s.Substring(7), "N", out _) ? s : null;
        }

        sealed class Probe : Forms.Form
        {
            protected override void WndProc(ref Forms.Message message)
            {
                if (message.Msg == AppChangesCorner)
                {
                    // Simulate an application explicitly choosing its own corners.
                    int value = message.WParam.ToInt32();
                    if (value >= Square && value <= Small)
                        DwmSetWindowAttribute(Handle, Corner, ref value, sizeof(int));
                    return;
                }
                base.WndProc(ref message);
            }
        }

        static int Fixture()
        {
            using (var w = new Probe { Text = Title, FormBorderStyle = Forms.FormBorderStyle.Sizable,
                                       StartPosition = Forms.FormStartPosition.CenterScreen, Width = 600, Height = 380 })
            using (var timer = new Forms.Timer { Interval = 10000 })
            {
                // A hung or terminated harness cannot leave the child running.
                timer.Tick += (s,e) => w.Close();
                timer.Start();
                Forms.Application.Run(w);
            }
            return 0;
        }

        static void Check(bool pass, string label)
        {
            File.AppendAllText(Log, label + (pass ? " PASS" : " FAIL") + Environment.NewLine);
            if (!pass) throw new InvalidOperationException(label);
        }

        static async Task Until(Func<bool> ready, string label)
        {
            var timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < 2400)
            {
                if (ready()) { Check(true, label); return; }
                await Task.Delay(45);
            }
            Check(false, label);
        }

        static int Read(IntPtr hwnd)
        {
            int hr = DwmGetWindowAttribute(hwnd, Corner, out int result, sizeof(int));
            if (hr != 0) throw new InvalidOperationException("Read corner failed: 0x" + hr.ToString("X8"));
            return result;
        }

        static void CheckTints()
        {
            int previous = Theme.Index;
            bool previousDark = Theme.Dark;
            int Spread(System.Windows.Media.Color c) =>
                Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B));
            int Tone(System.Windows.Media.Color c) => (c.R * 3 + c.G * 6 + c.B) / 10;
            try
            {
                for (int i = 0; i < Art.Palettes.Length; ++i)
                {
                    Theme.Use(i);
                    foreach (bool dark in new[] {true, false})
                    {
                        Theme.Dark = dark;
                        var front = WindowEdges.BorderTint(true);
                        var back = WindowEdges.BorderTint(false);
                        int separation = (Tone(front) - Tone(back)) * (dark ? 1 : -1);
                        if (front.A != 255 || back.A != 255 || Spread(front) > 19 || Spread(back) > 8 ||
                            separation < 14 || separation > 39)
                            throw new InvalidOperationException($"Unexpected edge tint {i}, dark={dark}: {front} / {back}");
                    }
                }
                Check(true, "Neutral foreground and subdued inactive edges in 15 dark and 15 light palettes");
            }
            finally { Theme.Use(previous); Theme.Dark = previousDark; }
        }

        static async Task Exercise(string desktop)
        {
            var start = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--probe " + desktop)
                { UseShellExecute = false, CreateNoWindow = true };
            using (var child = Process.Start(start))
            {
                var edges = new WindowEdges();
                TaskItem target = null;
                try
                {
                    await Until(() => {
                        if (child.HasExited) throw new Exception("Child exited " + child.ExitCode);
                        target = WindowOps.List().SingleOrDefault(t => t.Pid == child.Id && t.Title == Title);
                        return target != null && WindowOps.Same(target);
                    }, "Independent standard window");
                    var hwnd = target.Handle;
                    var tasks = new[] { target };
                    int original = Read(hwnd);
                    Check(original == 0, "Fresh standard window uses default corners");
                    void Sync(int mode, int radius, int expected, string label)
                    {
                        Theme.OuterEdges = mode;
                        Theme.Radius = radius;
                        edges.Sync(tasks, hwnd);
                        int actual = Read(hwnd);
                        Check(actual == expected, label + " expected=" + expected + " actual=" + actual);
                    }

                    Sync(0, 0, original, "Disabled");
                    Theme.OuterEdges = 2;
                    var wrong = new TaskItem{ Handle = hwnd, OwnerThread = target.OwnerThread, Pid = target.Pid,
                        AppPid = target.Pid, WindowClass = target.WindowClass + ".stale" };
                    edges.Sync(new[] { wrong }, hwnd);
                    Check(Read(hwnd) == original, "Skip stale HWND class");
                    wrong.WindowClass = target.WindowClass;
                    wrong.AppPid = target.Pid + 1;
                    edges.Sync(new[] { wrong }, hwnd);
                    Check(Read(hwnd) == original, "Skip mismatched application identity");
                    Sync(1, 0, Square, "Square");
                    Sync(1, 1, Small, "Small, lower bound");
                    Sync(1, 6, Small, "Small, upper bound");
                    Sync(1, 7, Round, "Regular, lower bound");
                    Check(ShowWindowAsync(hwnd, 3), "Request maximize");
                    await Until(() => IsZoomed(hwnd), "Maximized");
                    Sync(1, 7, original, "Maximized window released");
                    Check(ShowWindowAsync(hwnd, 9), "Request restore");
                    await Until(() => !IsZoomed(hwnd), "Restored");
                    await Task.Delay(180);
                    Sync(1, 7, Round, "Restored window reacquired");
                    Sync(0, 7, original, "Disable while active");
                    // Attribute 34 is write-only on this machine. Check the 33
                    // contract in both modes without claiming border readback.
                    Sync(2, 5, Small, "Optional color mode keeps corner policy");
                    edges.Sync(tasks, IntPtr.Zero);
                    Check(Read(hwnd) == Small, "Loss of focus keeps corner policy");
                    Sync(1, 7, Round, "Revert opt-in border to corners only");
                    Sync(3, 5, original, "Invalid preference leaves window unmodified");
                    Sync(2, 5, Small, "Reacquire after invalid preference");
                    edges.Reset();
                    edges.Reset();
                    Check(Read(hwnd) == original, "Idempotent reset");

                    Sync(1, 8, Round, "Reacquire after reset");
                    Check(WindowOps.Same(target) && PostMessageW(hwnd, AppChangesCorner, (IntPtr)Square, IntPtr.Zero),
                          "Application requests square");
                    await Until(() => Read(hwnd) == Square, "Application changed its own preference");
                    Sync(1, 8, Square, "Preserve external change");
                    Sync(1, 8, Square, "Repeated sync still respects application");
                    edges.Reset();
                    Check(Read(hwnd) == Square, "Reset preserves external preference");
                    Sync(2, 8, Square, "Client opt-out survives reacquisition");
                    Check(PostMessageW(hwnd, AppChangesCorner, (IntPtr)Small, IntPtr.Zero), "Request compact corners");
                    await Until(() => Read(hwnd) == Small, "Application chose compact corners");
                    Sync(1, 8, Round, "Adopt compatible window with non-default corners");
                    edges.Sync(Array.Empty<TaskItem>(), IntPtr.Zero);
                    Check(Read(hwnd) == Small, "Removal restores exact pre-existing corner preference");
                }
                finally
                {
                    try { edges.Reset(); }
                    finally
                    {
                        if (target != null && WindowOps.Same(target)) WindowOps.Act(target, "close");
                        if (!child.HasExited) await Task.Run(() => child.WaitForExit(1200));
                    }
                }
                Check(child.HasExited && child.ExitCode == 0, "Probe closed");
            }
        }

        [STAThread] static int Main(string[] args)
        {
            string desktop = DesktopName();
            if (desktop == null) return 20;
            if (args.Length == 2 && args[0] == "--probe" && args[1] == desktop) return Fixture();
            if (args.Length != 1 || args[0] != "--smoke") return 21;
            Theme.CanSave = false;
            Theme.DockStatus = true;
            Theme.OuterEdges = 0;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            int code = 1;
            app.Startup += async (sender, e) => {
                File.WriteAllText(Log, "Private desktop, DWM corner policy" + Environment.NewLine);
                var host = new Host(true);
                try
                {
                    CheckTints();
                    host.Start();
                    // LiveSmoke also checks the single Dock during this test.
                    var visible = Task.Delay(3800);
                    await Exercise(desktop);
                    await visible;
                    code = 0;
                }
                catch (Exception ex) { File.AppendAllText(Log, ex.ToString()); }
                finally { host.Quit(); }
            };
            app.Run();
            return code;
        }
    }
}
