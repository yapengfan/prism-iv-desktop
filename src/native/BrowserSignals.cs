using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Prism
{
    // Shared by the browser, Dock previews and window switcher. A small optical
    // face sits inside a full button so neither the glare nor its edge steals input.
    internal static class WindowSignals
    {
        static readonly Color[] tones = {
            Color.FromRgb(252,125,112),Color.FromRgb(246,193,90),Color.FromRgb(91,213,172)
        };

        sealed class Face : Grid
        {
            readonly Func<bool> active;
            readonly Ellipse lens;
            readonly FrameworkElement mark;
            readonly Brush pigment,neutral;
            readonly bool highContrast;
            public Face(int index,Func<bool> active,string glyph)
            {
                this.active=active;
                Width=Height=13;
                IsHitTestVisible=false;
                UseLayoutRounding=false;
                highContrast=SystemParameters.HighContrast;
                var color=tones[index];
                // Color is semantic; only the bevel borrows a hint of the palette.
                Brush Lens(Color baseColor)
                {
                    var b=new LinearGradientBrush {StartPoint=new Point(.35,0),EndPoint=new Point(.56,1)};
                    b.GradientStops.Add(new GradientStop(Theme.Blend(baseColor,Colors.White,.42),0));
                    b.GradientStops.Add(new GradientStop(baseColor,.37));
                    b.GradientStops.Add(new GradientStop(Theme.Blend(baseColor,Colors.Black,.08),.8));
                    b.GradientStops.Add(new GradientStop(Theme.Blend(baseColor,Theme.Pearl,.28),1));
                    b.Freeze();return b;
                }
                pigment=Lens(color);
                neutral=Lens(Theme.Dark?Theme.Hex("8f99a5"):Theme.Hex("9ba4ae"));
                var rim=new LinearGradientBrush(Colors.White,Theme.Dark?Theme.Sea:Theme.Hex("778593"),85);
                rim.Opacity=Theme.Dark?.60:.65;rim.Freeze();
                lens=new Ellipse{Stroke=highContrast?SystemColors.WindowTextBrush:rim,StrokeThickness=.75};
                Children.Add(lens);
                Brush ink=highContrast?SystemColors.WindowTextBrush:Theme.B(Theme.Hex("182228"),.94);
                if(glyph==null&&index==2)
                {
                    mark=new Path {Data=Geometry.Parse("M0,0 H5 L0,5 Z M7,7 H2 L7,2 Z"),
                        Width=7,Height=7,Fill=ink,HorizontalAlignment=HorizontalAlignment.Center,
                        VerticalAlignment=VerticalAlignment.Center};
                }
                else mark=UI.Icon(glyph??(index==0?"close":"minus"),11,ink);
                Children.Add(mark);
                Update(false,false);
            }
            public void Update(bool reveal,bool pressed)
            {
                lens.Fill=highContrast?SystemColors.WindowBrush:reveal||active()?pigment:neutral;
                lens.Opacity=pressed?.74:1;
                mark.Opacity=highContrast||reveal?1:0;
            }
        }
        public static Button Create(int index,string name,Action action,FrameworkElement band,Func<bool> active,string glyph=null)
        {
            var face=new Face(index,active,glyph);
            var b=UI.Btn(face,name,action,24,28,12,false);
            void Render()=>face.Update(band.IsMouseOver||band.IsKeyboardFocusWithin||b.IsKeyboardFocused,b.IsPressed);
            band.MouseEnter+=(s,e)=>Render();
            band.MouseLeave+=(s,e)=>Render();
            band.IsKeyboardFocusWithinChanged+=(s,e)=>Render();
            b.IsKeyboardFocusedChanged+=(s,e)=>Render();
            b.IsMouseCapturedChanged+=(s,e)=>Render();
            b.Loaded+=(s,e)=>Render();
            return b;
        }
        public static void Refresh(FrameworkElement band)
        {
            if(!(band is Panel p))return;
            foreach(var el in p.Children)
                if(el is Button b&&b.Content is Face face)
                    face.Update(band.IsMouseOver||band.IsKeyboardFocusWithin||b.IsKeyboardFocused,b.IsPressed);
        }
    }

    internal sealed partial class Browser
    {
        public Action MinimizeRequested { get; set; }
        StackPanel signalBand;
        Button green;
        Popup signalMenu;
        readonly DispatcherTimer signalTimer=new DispatcherTimer();

        void BindSignals()
        {
            Activated+=(s,e)=>WindowSignals.Refresh(signalBand);
            Deactivated+=(s,e)=>{DismissSignalMenu();WindowSignals.Refresh(signalBand);};
            base.LocationChanged+=(s,e)=>DismissSignalMenu();
            StateChanged+=(s,e)=>DismissSignalMenu();
            IsVisibleChanged+=(s,e)=>{if(!IsVisible)DismissSignalMenu();};
            Closed+=(s,e)=>DismissSignalMenu();
            PreviewMouseDown+=(s,e)=>{if(signalMenu?.Child?.IsMouseOver!=true)DismissSignalMenu();};
            signalTimer.Tick+=(s,e)=>{
                signalTimer.Stop();
                if(signalMenu!=null){
                    if(green?.IsMouseOver!=true&&!signalMenu.Child.IsMouseOver&&!signalMenu.Child.IsKeyboardFocusWithin)
                        DismissSignalMenu();
                }else if(!ended&&IsActive&&green?.IsMouseOver==true&&Mouse.LeftButton==MouseButtonState.Released&&
                         Keyboard.Modifiers==ModifierKeys.None&&preview==null)ShowSignalMenu(false);
            };
        }
        void DelaySignal(int ms)
        {
            signalTimer.Stop();
            signalTimer.Interval=TimeSpan.FromMilliseconds(ms);
            signalTimer.Start();
        }
        void DismissSignalMenu()
        {
            signalTimer.Stop();
            var menu=signalMenu;
            signalMenu=null;
            if(menu!=null)menu.IsOpen=false;
        }
        void Signals(StackPanel side,bool compact)
        {
            DismissSignalMenu();
            signalBand=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(compact?0:6,0,0,0),
                HorizontalAlignment=compact?HorizontalAlignment.Center:HorizontalAlignment.Left};
            bool Active()=>IsActive||!IsLoaded;
            void Minimize(){
                DismissSignalMenu();
                if(MinimizeRequested!=null)MinimizeRequested();else WindowState=WindowState.Minimized;
            }
            var close=WindowSignals.Create(0,"关闭",Close,signalBand,Active);
            var minimize=WindowSignals.Create(1,"最小化",Minimize,signalBand,Active);
            green=WindowSignals.Create(2,"全屏切换",()=>{
                DismissSignalMenu();
                if(Keyboard.Modifiers==ModifierKeys.Alt)Zoom();else ToggleFullscreen();
            },signalBand,Active);
            close.ToolTip="关闭此窗口";minimize.ToolTip="最小化";
            AutomationProperties.SetHelpText(green,"切换全屏 F11。Alt 加单击可最大化或还原，按下箭头展开窗口布局。");
            green.MouseEnter+=(s,e)=>{if(signalMenu==null)DelaySignal(460);else signalTimer.Stop();};
            green.MouseLeave+=(s,e)=>{if(signalMenu==null)signalTimer.Stop();else DelaySignal(230);};
            green.PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;ShowSignalMenu(true);};
            signalBand.Children.Add(close);signalBand.Children.Add(minimize);signalBand.Children.Add(green);
            side.Children.Add(signalBand);
        }
        bool HandleSignalKey(Key key,KeyEventArgs e)
        {
            if(signalMenu!=null){
                if(key==Key.Escape){DismissSignalMenu();green.Focus();e.Handled=true;return true;}
                if(signalMenu.Child.IsKeyboardFocusWithin)return true;
                DismissSignalMenu();
            }
            if(signalBand?.IsKeyboardFocusWithin!=true)return false;
            if(green.IsKeyboardFocused&&(key==Key.Down||key==Key.Apps||
               (key==Key.F10&&Keyboard.Modifiers==ModifierKeys.Shift))){
                e.Handled=true;if(!e.IsRepeat)ShowSignalMenu(true);return true;
            }
            if(key==Key.Space||key==Key.Enter){
                // Leave activation to the focused Button. Enter should never
                // open the file selection behind these window controls.
                if(e.IsRepeat)e.Handled=true;
                return true;
            }
            return false;
        }

        internal void ShowSignalMenu(bool keyboard)
        {
            DismissSignalMenu();
            if(ended||green==null||!green.IsLoaded||WindowState==WindowState.Minimized)return;
            var owner=green;
            var menu=new Popup{PlacementTarget=owner,Placement=PlacementMode.Bottom,HorizontalOffset=-10,
                StaysOpen=true,AllowsTransparency=true,PopupAnimation=PopupAnimation.None};
            var panel=new StackPanel{Margin=new Thickness(6)};
            var surface=UI.Surface(new Glass("paper",13),panel);
            var area=System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle).WorkingArea;
            var dpi=VisualTreeHelper.GetDpi(this);
            bool split=area.Width/2/dpi.DpiScaleX>=MinWidth&&area.Height/dpi.DpiScaleY>=MinHeight;
            void Tile(bool left){
                if(Immersive)ToggleFullscreen();
                WindowState=WindowState.Normal;
                int half=area.Width/2;
                Width=(left?half:area.Width-half)/dpi.DpiScaleX;
                Height=area.Height/dpi.DpiScaleY;
                Left=(area.Left+(left?0:half))/dpi.DpiScaleX;
                Top=area.Top/dpi.DpiScaleY;
            }
            void Add(string label,string icon,string hint,Action action,bool enabled=true){
                var row=Columns(26,-1,59);
                row.Width=186;
                FrameworkElement mark=icon=="full"?new Path{
                    Width=14,Height=14,Data=Geometry.Parse(Immersive?
                        "M0,5 H5 V0 M9,0 V5 H14 M14,9 H9 V14 M5,14 V9 H0":
                        "M5,1 H1 V5 M9,1 H13 V5 M13,9 V13 H9 M5,13 H1 V9"),
                    Stroke=Theme.Muted,StrokeThickness=1.25,StrokeLineJoin=PenLineJoin.Round,
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center
                }:UI.Icon(icon,17,Theme.Muted);
                At(row,mark);
                At(row,UI.Gap(UI.T(label,13.5),5),1);
                var key=UI.T(hint,12,Theme.Muted);key.TextAlignment=TextAlignment.Right;At(row,key,2);
                var b=UI.Btn(row,label,()=>{
                    DismissSignalMenu();owner.Focus();action();
                },206,34,8);
                b.IsEnabled=enabled;b.Opacity=enabled?1:.5;
                if(!enabled){
                    b.ToolTip="当前屏幕工作区不足以并排显示两个文件窗口。";
                    ToolTipService.SetShowOnDisabled(b,true);
                }
                panel.Children.Add(b);
            }
            Add(Immersive?"退出全屏":"进入全屏","full","F11",ToggleFullscreen);
            Add("最大化或还原",WindowState==WindowState.Maximized?"restore":"max","Alt+单击",Zoom);
            panel.Children.Add(new Border{Height=1,Margin=new Thickness(9,4,9,4),Background=Theme.Line});
            Add("左侧平铺","snapleft","",()=>Tile(true),split);
            Add("右侧平铺","snapright","",()=>Tile(false),split);
            surface.MouseEnter+=(s,e)=>signalTimer.Stop();
            surface.MouseLeave+=(s,e)=>{if(signalMenu==menu)DelaySignal(230);};
            surface.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape){DismissSignalMenu();owner.Focus();e.Handled=true;}
                else if(e.Key==Key.F11&&Keyboard.Modifiers==ModifierKeys.None){
                    e.Handled=true;if(!e.IsRepeat){DismissSignalMenu();owner.Focus();ToggleFullscreen();}
                }
                else if(e.Key==Key.Up||e.Key==Key.Down){
                    (Keyboard.FocusedElement as UIElement)?.MoveFocus(new TraversalRequest(
                        e.Key==Key.Up?FocusNavigationDirection.Previous:FocusNavigationDirection.Next));
                    e.Handled=true;
                }
            };
            KeyboardNavigation.SetTabNavigation(surface,KeyboardNavigationMode.Cycle);
            menu.Child=surface;signalMenu=menu;menu.IsOpen=true;
            if(keyboard)panel.Children[0].Focus();
        }
    }
}
