using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace Prism
{
    // The host calls once, on a worker, in response to a user command. Never
    // hold a UIA element across clicks or across a restart of Explorer.
    internal static class NativeActions
    {
        [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern IntPtr FindWindowW(string className,string title);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);

        [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern IntPtr FindWindowExW(IntPtr parent,IntPtr after,string className,string title);

        static bool Desktop()
        {
            var type=Type.GetTypeFromProgID("Shell.Application");
            if(type==null)return false;
            object shell=Activator.CreateInstance(type);
            try
            {
                type.InvokeMember("ToggleDesktop",System.Reflection.BindingFlags.InvokeMethod,null,shell,null);
                return true;
            }
            finally{if(shell!=null&&Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);}
        }

        static bool IsShellBar(IntPtr bar,out uint pid)
        {
            pid=0;
            var desktop=GetShellWindow();
            if(bar==IntPtr.Zero || desktop==IntPtr.Zero)return false;
            uint owner;
            return GetWindowThreadProcessId(desktop,out owner)!=0 &&
                   GetWindowThreadProcessId(bar,out pid)!=0 && pid==owner && pid!=0;
        }

        static bool MatchesLabel(string verb,string label)
        {
            // SystemTrayIcon is shared by the clock, the volume control, the
            // overflow button and application icons. Never infer from position.
            if(verb=="tray")
                return label=="显示隐藏的图标" || label=="显示隐藏的图示" ||
                       label=="顯示隱藏的圖示" || label=="Show hidden icons" ||
                       label=="隐藏图标菜单" || label=="关闭隐藏的图标" || label=="Hide hidden icons";
            if(verb=="quick")
                return label.StartsWith("音量",StringComparison.Ordinal) ||
                       label.StartsWith("Volume",StringComparison.OrdinalIgnoreCase) ||
                       label=="快速设置" || label=="快速設定" || label=="Quick settings";
            if(verb=="notice")
                return Regex.IsMatch(label,@"\d{1,2}[:：]\d{2}") ||
                       label=="通知中心" || label=="Notification center";
            return true;
        }

        static AutomationElement FindTarget(string verb,out bool toggle)
        {
            toggle=false;
            string id="SystemTrayIcon",kind="ToggleButton";
            switch(verb)
            {
                case "start": id="StartButton"; break;
                case "search": id="SearchButton"; break;
                case "task": id="TaskViewButton"; break;
                case "widgets": id="WidgetsButton"; break;
                case "quick": kind="SystemTray.OmniButtonCenter"; break;
                case "notice": kind="SystemTray.OmniButton"; break;
                case "tray": kind="SystemTray.NormalButton"; break;
                default: return null;
            }
            toggle=kind=="ToggleButton";
            IntPtr hwnd=FindWindowW("Shell_TrayWnd",null);
            uint pid;
            if(!IsShellBar(hwnd,out pid))return null;
            // Explorer's hidden parent has no UIA descendants, but its own XAML bridge
            // remains accessible. A taskbar lease must never be released for this.
            IntPtr root=IsWindowVisible(hwnd)?hwnd:FindWindowExW(hwnd,IntPtr.Zero,
                "Windows.UI.Composition.DesktopWindowContentBridge",null);
            if(root==IntPtr.Zero || GetWindowThreadProcessId(root,out uint child)==0 || child!=pid)return null;
            var bar=AutomationElement.FromHandle(root);
            if(bar==null || bar.Current.IsOffscreen)return null;
            var query=new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
                new PropertyCondition(AutomationElement.AutomationIdProperty,id),
                new PropertyCondition(AutomationElement.ClassNameProperty,kind));
            AutomationElement target=null;
            foreach(AutomationElement el in bar.FindAll(TreeScope.Descendants,query))
            {
                var info=el.Current;
                if(info.ProcessId!=pid || info.FrameworkId!="XAML" || !info.IsEnabled || info.IsOffscreen)continue;
                var rect=info.BoundingRectangle;
                if(rect.Width<=0 || rect.Height<=0)continue;
                if(!toggle && !MatchesLabel(verb,(info.Name??"").Trim()))continue;
                if(target!=null)return null;
                target=el;
            }
            uint current;
            return target!=null && IsShellBar(hwnd,out current) && current==pid ? target : null;
        }

        public static bool TryOpen(string verb)
        {
            try
            {
                if(verb=="desktop")return Desktop();
                bool toggle;
                var target=FindTarget(verb,out toggle);
                if(target==null)return false;
                object pattern;
                if(toggle)
                {
                    if(!target.TryGetCurrentPattern(TogglePattern.Pattern,out pattern))return false;
                    ((TogglePattern)pattern).Toggle();
                }
                else
                {
                    if(!target.TryGetCurrentPattern(InvokePattern.Pattern,out pattern))return false;
                    ((InvokePattern)pattern).Invoke();
                }
                return true;
            }
            // A shell relaunch, a hidden bar or an unavailable provider may
            // invalidate the element between lookup and invocation.
            catch(Exception){return false;}
        }
    }
}
