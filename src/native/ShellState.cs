using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace Prism
{
    // Read the active UI thread and selected native flyouts on the host's tick.
    // No event hooks, secondary poller or title matching.
    internal static class ShellState
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { public int L, T, R, B; }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder text, int count);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string kind, string title);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Bounds rect);
        [DllImport("user32.dll")] static extern uint GetWindowLongW(IntPtr h, int index);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint color, out byte alpha, out uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out uint value, int bytes);

        static readonly uint Self = GetCurrentProcessId();
        [ThreadStatic] static uint lastPid;
        [ThreadStatic] static bool lastResult;
        [ThreadStatic] static bool lastSearch;
        [ThreadStatic] static bool lastQuickHost;
        [ThreadStatic] static StringBuilder textBuffer;

        // Only look up specific popup classes on this desktop. Generic XAML core
        // windows, dialogs and Explorer itself remain foreground-only checks.
        static readonly string[] Flyouts = {
            "#32768", "TaskListThumbnailWnd", "TaskSwitcherWnd", "MultitaskingViewFrame",
            "ControlCenterWindow", "Shell_InputSwitchTopLevelWindow", "LauncherTipWnd",
            "XamlExplorerHostIslandWindow"
        };

        static bool Overlaps(Rect bar, Bounds b, double dpi)
        {
            return !bar.IsEmpty && bar.Width > 0 && bar.Height > 0 &&
                b.L < bar.Right*dpi && b.R > bar.Left*dpi &&
                b.T < bar.Bottom*dpi && b.B > bar.Top*dpi;
        }

        // Non-activating taskbar previews and menus need not become foreground.
        // Pass bar rectangles in DIPs on the primary monitor, or Empty to ignore.
        public static bool ShouldYield(Rect topL, Rect topR, Rect dock, double dpi,IntPtr placing=default)
        {
            if (dpi <= 0 || (topL.IsEmpty && topR.IsEmpty && dock.IsEmpty)) return false;
            foreach (string kind in Flyouts)
            {
                IntPtr h = IntPtr.Zero;
                // Bound the search even if a flyout is destroyed or reordered mid-call.
                for (int i = 0; i < 12; ++i)
                {
                    h = FindWindowExW(IntPtr.Zero, h, kind, null);
                    if (h == IntPtr.Zero) break;
                    if (h==placing&&kind=="ControlCenterWindow")continue;
                    if (!IsWindowVisible(h) || IsIconic(h) ||
                        GetWindowThreadProcessId(h, out uint pid) == 0 || pid == Self ||
                        !GetWindowRect(h, out Bounds b) || b.R <= b.L || b.B <= b.T) continue;
                    if (!Overlaps(topL,b,dpi) && !Overlaps(topR,b,dpi) && !Overlaps(dock,b,dpi)) continue;
                    uint style = GetWindowLongW(h,-20);
                    // Some XAML islands are permanently present as non-interactive hosts.
                    const uint Topmost = 0x8, Transparent = 0x20, Layered = 0x80000;
                    if (kind == "XamlExplorerHostIslandWindow" && (style & (Topmost|Transparent)) != Topmost) continue;
                    if ((style & Layered) != 0 && GetLayeredWindowAttributes(h,out _,out byte alpha,out uint flags)
                        && (flags & 2) != 0 && alpha == 0) continue;
                    if (DwmGetWindowAttribute(h,14,out uint cloak,4) == 0 && cloak == 0) return true;
                }
            }
            return false;
        }

        static bool IsShellHost(uint pid)
        {
            // Read the process base name once per foreground change. Inaccessible
            // elevated processes are left alone; no permission escalation or retries.
            if (lastPid == pid) return lastResult;
            lastPid = pid;
            lastResult = false;
            lastSearch = false;
            lastQuickHost = false;
            switch (DockArt.ProcessBaseName(pid).ToLowerInvariant())
            {
                case "startmenuexperiencehost":
                case "searchhost":
                case "searchapp":
                case "searchui":
                    lastSearch = true;
                    lastResult = true;
                    break;
                case "shellexperiencehost":
                case "shellhost":
                    lastQuickHost = true;
                    lastResult = true;
                    break;
                case "textinputhost":
                case "lockapp":
                case "logonui":
                case "credentialuibroker":
                case "consent":
                    lastResult = true;
                    break;
            }
            return lastResult;
        }

        public static bool Suppress => ShouldSuppress(out _);
        internal static IntPtr QuickWindow(out System.Drawing.Rectangle bounds)
        {
            bounds=System.Drawing.Rectangle.Empty;
            var h=GetForegroundWindow();
            if(h==IntPtr.Zero||!IsWindowVisible(h)||IsIconic(h)||GetWindowThreadProcessId(h,out uint pid)==0||
               !IsShellHost(pid)||!lastQuickHost)return IntPtr.Zero;
            var cls=new StringBuilder(64);
            if(GetClassNameW(h,cls,cls.Capacity)==0||cls.ToString()!="ControlCenterWindow"||
               !GetWindowRect(h,out var r)||DwmGetWindowAttribute(h,14,out uint cloak,4)!=0||cloak!=0)
                 return IntPtr.Zero;
            bounds=System.Drawing.Rectangle.FromLTRB(r.L,r.T,r.R,r.B);
            return h;
        }
        internal static bool BoundedPopup(string kind) =>
            kind=="#32768" || kind=="#32770" || kind=="TaskListThumbnailWnd" ||
            kind=="Windows.UI.Input.InputSite.WindowClass" || kind=="Shell_InputSwitchTopLevelWindow" ||
            kind=="LauncherTipWnd" || kind=="XamlExplorerHostIslandWindow";

        public static bool ShouldSuppress(out bool quick) => ShouldSuppress(out quick, Rect.Empty, 1);
        public static bool ShouldSuppress(out bool quick, Rect dock, double dpi)
        {
                quick = false;
                var h = GetForegroundWindow();
                // Secure desktop and session transitions may expose no foreground.
                if (h == IntPtr.Zero) return true;
                uint tid = GetWindowThreadProcessId(h, out uint pid);
                if (pid == Self || tid == 0) return false;
                if (textBuffer == null) textBuffer = new StringBuilder(256);
                string kind = GetClassNameW(h, textBuffer, textBuffer.Capacity) > 0 ? textBuffer.ToString() : "";
                // A native Quick Settings flyout can own a menu even above the
                // reserved area. ShouldYield still checks its actual bounds.
                if (kind == "ControlCenterWindow" && IsShellHost(pid) && lastQuickHost)
                {
                    quick = true;
                    return false;
                }
                // The owner of a menu often spans the whole screen. Test the menu
                // itself in ShouldYield, never infer a collision from its owner.
                if (BoundedPopup(kind))
                {
                    if (IsShellHost(pid) && !lastQuickHost && !lastSearch) return true;
                    return IsWindowVisible(h) && !IsIconic(h) && GetWindowRect(h,out Bounds r) &&
                        Overlaps(dock,r,dpi) && (DwmGetWindowAttribute(h,14,out uint cloak,4)!=0 || cloak==0);
                }
                if (kind.Length == 0) return false;
                switch (kind)
                {
                    case "TaskSwitcherWnd":
                    case "MultitaskingViewFrame":
                    case "ControlCenterWindow":
                        return true;
                    // The native tray is independently topmost. Keep the Dock in place.
                    case "NotifyIconOverflowWindow":
                    case "TopLevelWindowForOverflowXamlIsland":
                    case "WorkerW":
                    case "Progman":
                    case "CabinetWClass":
                    case "ExploreWClass":
                    case "Shell_TrayWnd":
                    case "Shell_SecondaryTrayWnd":
                        return false;
                    default:
                        if (!IsShellHost(pid)) return false;
                        // After Start closes, 25H2 can keep its hidden SearchHost
                        // as the foreground HWND. Do not suppress the Dock forever.
                        if (lastSearch && (!IsWindowVisible(h) ||
                            DwmGetWindowAttribute(h,14,out uint hidden,4)==0 && hidden!=0))
                            return false;
                        return true;
                }
        }
    }
}
