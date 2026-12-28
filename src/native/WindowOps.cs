using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Prism
{
    internal sealed class TaskItem
    {
        public IntPtr Handle;
        public uint Pid;
        public string Title, App, Key, ModelId;
        public bool Minimized;

        // Keep enough identity to reject stale hover cards if an app exits.
        internal uint OwnerThread, AppPid;
        internal string WindowClass;
    }

    internal static partial class WindowOps
    {
        const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
        const uint WS_CHILD = 0x40000000, WS_CAPTION = 0xC00000, WS_THICKFRAME = 0x40000;
        const uint TOOLWINDOW = 0x80, APPWINDOW = 0x40000, NOACTIVATE = 0x8000000;
        const uint WM_CLOSE = 0x10, GW_OWNER = 4;
        const uint SWP_NOACTIVATE = 0x10, SWP_NOZORDER = 4, SWP_ASYNCWINDOWPOS = 0x4000;
        static int layoutRequest;
        const int SW_SHOWNORMAL = 1, SW_MAXIMIZE = 3, SW_MINIMIZE = 6, SW_RESTORE = 9;
        static readonly uint Self = GetCurrentProcessId();

        [StructLayout(LayoutKind.Sequential)] struct RECT
        {
            public int Left, Top, Right, Bottom;
            public int Width => Right - Left;
            public int Height => Bottom - Top;
        }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo
        {
            public int Size; public RECT Bounds, Work; public int Flags;
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] struct ProcessEntry
        {
            public uint Size, Usage, Pid;
            public UIntPtr Heap;
            public uint Module, Threads, Parent;
            public int Priority;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string FileName;
        }

        delegate bool Visitor(IntPtr hwnd, IntPtr unused);
        [DllImport("user32.dll")] static extern bool EnumWindows(Visitor cb, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Visitor cb, IntPtr data);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint command);
        [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowLongW(IntPtr h, int index);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder text, int count);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder text, int count);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT rect);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);


        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr h, uint msg, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr h, uint msg, IntPtr wp, IntPtr lp, uint flags, uint timeout, out UIntPtr result);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT value, int size);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry entry);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry entry);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

        static string ClassOf(IntPtr h)
        {
            var buf = new StringBuilder(256);
            return GetClassNameW(h, buf, buf.Capacity) > 0 ? buf.ToString() : "";
        }

        static bool Shell(string kind)
        {
            switch (kind)
            {
                case "": case "Progman": case "WorkerW": case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd": case "Windows.UI.Core.CoreWindow":
                case "XamlExplorerHostIslandWindow": case "TaskListThumbnailWnd": return true;
                default: return false;
            }
        }

        static bool Cloaked(IntPtr h) =>
            DwmGetWindowAttribute(h, 14, out int value, 4) == 0 && value != 0;

        static bool Eligible(IntPtr h)
        {
            if (h == IntPtr.Zero || !IsWindowVisible(h)) return false;
            uint ex = GetWindowLongW(h, GWL_EXSTYLE);
            if ((ex & (TOOLWINDOW | NOACTIVATE)) != 0 || (GetWindowLongW(h, GWL_STYLE) & WS_CHILD) != 0) return false;
            if ((ex & APPWINDOW) == 0 && GetWindow(h, GW_OWNER) != IntPtr.Zero) return false;
            return !Cloaked(h);
        }

        // A packaged application's window may belong to ApplicationFrameHost.
        // Keep this HWND and host PID for commands, use the child PID for grouping.
        static uint ContentPid(IntPtr h, uint host)
        {
            uint content = host;
            EnumChildWindows(h, (child, _) => {
                GetWindowThreadProcessId(child, out uint pid);
                if (pid == 0 || pid == host || ClassOf(child) != "Windows.UI.Core.CoreWindow") return true;
                content = pid;
                return false;
            }, IntPtr.Zero);
            return content;
        }

        // Single fallback snapshot only for window owners that did not expose
        // a name via the existing limited-information application ID query.
        static Dictionary<uint,string> Names(HashSet<uint> wanted)
        {
            var result = new Dictionary<uint,string>();
            if (wanted.Count == 0) return result;
            IntPtr handle = CreateToolhelp32Snapshot(2, 0);
            if (handle == new IntPtr(-1)) return result;
            try
            {
                var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf(typeof(ProcessEntry)) };
                if (Process32FirstW(handle, ref entry))
                do
                {
                    if (!wanted.Contains(entry.Pid) || string.IsNullOrEmpty(entry.FileName)) continue;
                    var name = entry.FileName;
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
                    result[entry.Pid] = name;
                    if (result.Count == wanted.Count) break;
                } while (Process32NextW(handle, ref entry));
            }
            finally { CloseHandle(handle); }
            return result;
        }

        public static List<TaskItem> List() => Sample(null);
        // Reuse display metadata only for the very same window and process.
        // Actions always check the live owner. Titles, visibility and window
        // state are never cached. No additional process handles are retained.
        internal static List<TaskItem> Sample(TaskItem[] previous)
        {
            var known = new Dictionary<IntPtr,TaskItem>();
            if (previous != null) foreach (var prior in previous)
                if (prior.OwnerThread != 0 && prior.Pid != Self && !string.IsNullOrEmpty(prior.App) &&
                    !string.IsNullOrEmpty(prior.Key) && !prior.App.StartsWith("App-",StringComparison.Ordinal))
                    known[prior.Handle] = prior;
            var items = new List<TaskItem>();
            var pids = new HashSet<uint>();
            var text = new StringBuilder(1024);
            IntPtr shell = GetShellWindow();
            EnumWindows((h, _) => {
                if (h == shell || !IsWindowVisible(h)) return true;
                uint thread = GetWindowThreadProcessId(h, out uint pid);
                if (thread == 0 || pid == Self || !Eligible(h)) return true;
                var kind = ClassOf(h);
                if (Shell(kind) || GetWindowTextW(h, text, text.Capacity) == 0) return true;
                var title = text.ToString().Trim();
                if (title.Length == 0) return true;
                bool min = IsIconic(h);
                if (!min && (!GetWindowRect(h, out RECT rect) || rect.Width <= 0 || rect.Height <= 0)) return true;
                uint appPid = kind == "ApplicationFrameWindow" ? ContentPid(h, pid) : pid;
                var current = new TaskItem { Handle = h, OwnerThread = thread, WindowClass = kind, Pid = pid,
                    AppPid = appPid, Title = title, Minimized = min };
                if (known.TryGetValue(h, out var last) && last.OwnerThread == thread && last.WindowClass == kind &&
                    last.Pid == pid && last.AppPid == appPid)
                {
                    current.Key = last.Key; current.ModelId = last.ModelId; current.App = last.App;
                }
                else if (FilePeer.Recognize(h,pid))
                {
                    current.Key="@files";current.App="Prism 文件管理";
                }
                else pids.Add(appPid);
                items.Add(current);
                return true;
            }, IntPtr.Zero);
            if (pids.Count == 0) return items;
            var labels = new Dictionary<uint,string>();
            var models = new Dictionary<uint,string>();
            HashSet<uint> missing=null;
            foreach(var pid in pids){
                models[pid]=TaskPins.Model(pid,out var name);
                if(!string.IsNullOrWhiteSpace(name))labels[pid]=name;
                else (missing??(missing=new HashSet<uint>())).Add(pid);
            }
            if(missing!=null)foreach(var pair in Names(missing))labels[pair.Key]=pair.Value;
            foreach (var item in items)
            {
                if (item.Key=="@files" || !pids.Contains(item.AppPid)) continue;
                if (!labels.TryGetValue(item.AppPid, out string label)) label = "App-" + item.AppPid;
                item.Key = label.ToLowerInvariant();
                item.ModelId=models[item.AppPid];
                item.App = item.Key == "explorer" ? "文件资源管理器" : item.Key == "notepad" ? "记事本" : label;
            }
            return items;
        }

        public static IntPtr Foreground => ForegroundOwner(GetForegroundWindow());
        internal static IntPtr ForegroundWindow => GetForegroundWindow();
        internal static IntPtr ForegroundOwner(IntPtr h)
        {
                for (int i=0; i<10 && h!=IntPtr.Zero; i++)
                {
                    if ((GetWindowLongW(h, GWL_EXSTYLE) & APPWINDOW) != 0) break;
                    var owner = GetWindow(h, GW_OWNER);
                    if (owner == IntPtr.Zero || !IsWindowVisible(owner)) break;
                    h = owner;
                }
                return h;
        }

        // Test the actual front window, not its task-switch owner. A normal
        // dialog above a maximized document is still a normal window.
        internal static bool MaximizedOnDock(IntPtr h) =>
            h!=IntPtr.Zero && IsZoomed(h) && IsWindowVisible(h) && !IsIconic(h) &&
            MonitorOf(h,out var mi) && (mi.Flags & 1)!=0 && !Cloaked(h);

        static bool MonitorOf(IntPtr h, out MonitorInfo mi)
        {
            mi = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            var monitor = MonitorFromWindow(h, 2);
            return monitor != IntPtr.Zero && GetMonitorInfoW(monitor, ref mi);
        }

        internal static bool MaximizedFrame(bool zoomed,uint style,bool edge) =>
            zoomed && ((style & WS_CAPTION)==WS_CAPTION || (edge && (style & (WS_THICKFRAME | 0x10000u))!=0));

        // Called only by the guard when it changes the primary work area.
        // Let each app recompute its own non-client frame. Never resize or
        // activate foreign windows, nor broadcast to Explorer's shell windows.
        static void NotifyAreaClient(IntPtr h, int oldBottom, bool staleOnly)
        {
            if (!Eligible(h) || IsIconic(h) || h==GetShellWindow() || Shell(ClassOf(h)) ||
                !MonitorOf(h,out var mi) || (mi.Flags & 1)==0) return;
            if (DwmGetWindowAttribute(h,9,out RECT frame,16)!=0 && !GetWindowRect(h,out frame)) return;
            bool atEdge=Math.Abs(frame.Bottom-oldBottom)<=3;
            bool max=MaximizedFrame(IsZoomed(h),GetWindowLongW(h,GWL_STYLE),true);
            if (staleOnly ? !max || !atEdge : !max && (!atEdge || (GetWindowLongW(h,GWL_STYLE)&WS_THICKFRAME)==0)) return;
            // WM_SETTINGCHANGE with SPI_SETWORKAREA must be sent, not posted.
            SendMessageTimeoutW(h,0x001a,(IntPtr)0x2f,IntPtr.Zero,3,90,out _);
        }
        internal static void NotifyWorkArea(int oldBottom)
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            var first=GetForegroundWindow();
            NotifyAreaClient(first,oldBottom,false);
            EnumWindows((h,unused)=>{
                if(h!=first)NotifyAreaClient(h,oldBottom,false);
                return timer.ElapsedMilliseconds<500;
            },IntPtr.Zero);
        }
        internal static void CheckAreaOnActivation(IntPtr h,int oldBottom) => NotifyAreaClient(h,oldBottom,true);
        internal static bool CoversWorkspace(IntPtr h,System.Drawing.Rectangle area) =>
            h!=IntPtr.Zero && !IsIconic(h) && DwmGetWindowAttribute(h,9,out RECT frame,16)==0 &&
            frame.Left<=area.Left && frame.Right>=area.Right && frame.Top<=area.Top && frame.Bottom>=area.Bottom;

        internal static bool CoversDockMonitor(bool primary,Rect window,Rect monitor,Rect main)
        {
            // A game or video on a second monitor must not hide the main Dock.
            return window.Contains(primary?monitor:main);
        }
        public static bool Fullscreen
        {
            get
            {
                var h = GetForegroundWindow();
                if (h == IntPtr.Zero || h == GetShellWindow() || IsIconic(h) || Shell(ClassOf(h))) return false;
                if (GetWindowThreadProcessId(h, out uint pid) == 0 || pid == Self) return false;
                if (!MonitorOf(h, out MonitorInfo mi) || !GetWindowRect(h, out RECT r)) return false;
                if (MaximizedFrame(IsZoomed(h),GetWindowLongW(h,GWL_STYLE),Theme.Edge)) return false;
                if (r.Width<=0 || r.Height<=0) return false;
                var primary=System.Windows.Forms.Screen.PrimaryScreen;
                if(primary==null)return false;
                var m=primary.Bounds;
                return CoversDockMonitor((mi.Flags&1)!=0,new Rect(r.Left,r.Top,r.Width,r.Height),
                    new Rect(mi.Bounds.Left,mi.Bounds.Top,mi.Bounds.Width,mi.Bounds.Height),
                    new Rect(m.Left,m.Top,m.Width,m.Height));
            }
        }

        internal static bool Same(TaskItem item)
        {
            if (item == null || item.OwnerThread == 0 || item.Pid == Self) return false;
            var h = item.Handle;
            if (GetWindowThreadProcessId(h, out uint pid) != item.OwnerThread || pid != item.Pid ||
                !Eligible(h) || ClassOf(h) != item.WindowClass) return false;
            return item.AppPid == pid || ContentPid(h,pid) == item.AppPid;
        }

        static bool Arrange(TaskItem item, string verb,bool allowRestore=true,System.Drawing.Rectangle destination=default(System.Drawing.Rectangle),bool maximize=false)
        {
            IntPtr h = item.Handle;
            if (!MonitorOf(h, out MonitorInfo mi) || !GetWindowRect(h, out RECT outer)) return false;
            bool restore = IsZoomed(h) || IsIconic(h);
            if (verb!="center" && (GetWindowLongW(h,GWL_STYLE)&WS_THICKFRAME)==0) return false;
            if (restore) {
                if(!allowRestore)return false;
                // Some application frameworks reapply their previous bounds while
                // restoring. Let the destination process finish first, then size
                // the actual restored frame. Never wait on the WPF dispatcher.
                int request=Volatile.Read(ref layoutRequest);
                if(!ShowWindowAsync(h,SW_SHOWNORMAL))return false;
                Task.Run(() => {
                    for(int tick=0;tick<35;tick++){
                        Thread.Sleep(16);
                        if(request!=Volatile.Read(ref layoutRequest)||!Same(item)||!IsWindowEnabled(h))return;
                        if(IsZoomed(h)||IsIconic(h))continue;
                        if(!GetWindowRect(h,out RECT before))return;
                        Thread.Sleep(24);
                        if(request!=Volatile.Read(ref layoutRequest)||!Same(item)||IsZoomed(h)||IsIconic(h)||!IsWindowEnabled(h))return;
                        if(!GetWindowRect(h,out RECT after)||before.Left!=after.Left||before.Top!=after.Top||
                            before.Right!=after.Right||before.Bottom!=after.Bottom)continue;
                        Arrange(item,verb,false,destination,maximize);return;
                    }
                });
                return true;
            }
            var visible = VisibleFrame(h,outer);
            var area = mi.Work;
            if(verb=="center"){
                int w=Math.Min(visible.Width,area.Width),ht=Math.Min(visible.Height,area.Height);
                destination=new System.Drawing.Rectangle(area.Left+(area.Width-w)/2,area.Top+(area.Height-ht)/2,w,ht);
            }else if(verb!="workspace"){
                destination=LayoutSlot.Split(System.Drawing.Rectangle.FromLTRB(area.Left,area.Top,area.Right,area.Bottom),verb);
            }
            if(destination.Width<1||destination.Height<1||!Same(item)||!IsWindowEnabled(h))return false;
            // DWM returns physical visible bounds. Only use them if the DPI
            // coordinate spaces agree within the invisible resizing margin.
            bool sent=SetWindowPos(h, IntPtr.Zero, destination.X+outer.Left-visible.Left,destination.Y+outer.Top-visible.Top,
                destination.Width+outer.Width-visible.Width,destination.Height+outer.Height-visible.Height,
                SWP_ASYNCWINDOWPOS | SWP_NOZORDER | SWP_NOACTIVATE);
            return sent&&(!maximize||Same(item)&&ShowWindowAsync(h,SW_MAXIMIZE));
        }

        // Return focus only to the original, still-visible document. A
        // dismissal must never restore a minimized window or select a dialog.
        internal static bool ReturnFromFlyout(TaskItem item) =>
            Same(item) && !IsIconic(item.Handle) && IsWindowEnabled(item.Handle) &&
            SetForegroundWindow(item.Handle);

        public static bool Act(TaskItem item, string verb)
        {
            if (!Same(item)) return false;
            var h = item.Handle;
            Interlocked.Increment(ref layoutRequest);
            if (verb == "switch")
            {
                bool restoring = IsIconic(h) && ShowWindowAsync(h, SW_RESTORE);
                if (!IsWindowEnabled(h))
                {
                    var dialog = GetLastActivePopup(h);
                    if (dialog != IntPtr.Zero && IsWindowVisible(dialog)) h = dialog;
                }
                return SetForegroundWindow(h) || restoring;
            }
            if (!IsWindowEnabled(h)) return false;
            switch (verb)
            {
                case "min": return IsIconic(h) || ShowWindowAsync(h, SW_MINIMIZE);
                case "max": return ShowWindowAsync(h, IsZoomed(h) ? SW_RESTORE : SW_MAXIMIZE);
                case "close": return PostMessageW(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                case "left-up": case "left-down": case "right-up": case "right-down":
                case "left": case "right": case "center": return Arrange(item,verb);
                default: return false;
            }
        }
    }
}
