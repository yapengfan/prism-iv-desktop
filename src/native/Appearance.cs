using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Prism
{
    internal static class Appearance
    {
        // Keep the user's place when the board is rebuilt by a change.
        static string restoreFocus;
        static double? restoreScroll;

        public static FrameworkElement Build(Action changed)
        {
            var root = new Grid { Width=790, Height=428 };
            var palette = new StackPanel();
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                Focusable=false, PanningMode=PanningMode.VerticalOnly, Content=palette
            };
            AutomationProperties.SetName(scroll,"配色方案");
            var focus = restoreFocus;
            restoreFocus = null;
            var offset = restoreScroll ?? Math.Max(0,Theme.Index-3)*48;
            restoreScroll = null;

            T Add<T>(T el, double x, double y, double w, double h) where T:FrameworkElement
            {
                el.Width=w; el.Height=h; el.Margin=new Thickness(x,y,0,0);
                el.HorizontalAlignment=HorizontalAlignment.Left;
                el.VerticalAlignment=VerticalAlignment.Top;
                root.Children.Add(el);
                return el;
            }
            void Tag(Control el, string id)
            {
                if (focus == id) el.Loaded += (s,e) => el.Focus();
            }
            void Commit(string key)
            {
                restoreFocus=key;
                restoreScroll=scroll.VerticalOffset;
                changed();
            }

            Add(new Grid{Children={UI.T("主题配色",15,null,true)}},14,2,100,31);
            var count=UI.T((Theme.Index+1).ToString("00")+"  /  "+Art.Palettes.Length,12,Theme.Muted);
            count.TextAlignment=TextAlignment.Right;
            Add(new Grid{Children={count}},128,5,62,24);
            var up=Add(UI.Symbol("up","上一页配色",()=>scroll.PageUp(),28,28,17),200,2,28,28);
            var down=Add(UI.Symbol("up","下一页配色",()=>scroll.PageDown(),28,28,17),231,2,28,28);
            ((FrameworkElement)down.Content).RenderTransformOrigin=new Point(.5,.5);
            ((FrameworkElement)down.Content).RenderTransform=new RotateTransform(180);
            Add(scroll,2,40,253,384);
            var rail = Add(new Border { Background=Brushes.Transparent, Cursor=Cursors.Hand },255,40,14,384);
            var indicator = new Border { Width=3, CornerRadius=new CornerRadius(2),
                VerticalAlignment=VerticalAlignment.Top,Background=Theme.B(Theme.Dark?Colors.White:Colors.Black,.22) };
            rail.Child=indicator;
            scroll.ScrollChanged+=(s,e)=>{
                if(scroll.ExtentHeight<=0) return;
                indicator.Height=Math.Min(384,384*scroll.ViewportHeight/scroll.ExtentHeight);
                indicator.Margin=new Thickness(0,384*scroll.VerticalOffset/scroll.ExtentHeight,0,0);
                up.IsEnabled=scroll.VerticalOffset>.01;
                down.IsEnabled=scroll.VerticalOffset<scroll.ScrollableHeight-.01;
                up.Opacity=up.IsEnabled?1:.32;
                down.Opacity=down.IsEnabled?1:.32;
            };
            double grab=0;
            rail.MouseLeftButtonDown+=(s,e)=>{
                double y=e.GetPosition(rail).Y;
                grab=y-indicator.Margin.Top;
                if(grab<0 || grab>indicator.Height) grab=indicator.Height/2;
                rail.CaptureMouse();
                scroll.ScrollToVerticalOffset((y-grab)*scroll.ExtentHeight/384);
                e.Handled=true;
            };
            rail.MouseMove+=(s,e)=>{
                if(rail.IsMouseCaptured) scroll.ScrollToVerticalOffset((e.GetPosition(rail).Y-grab)*scroll.ExtentHeight/384);
            };
            rail.MouseLeftButtonUp+=(s,e)=>rail.ReleaseMouseCapture();
            for(int i=0;i<Art.Palettes.Length;i++)
            {
                int index=i;
                var p=Art.Palettes[i];
                bool selected=i==Theme.Index;
                var title=UI.T(p[0],14,null,selected);
                var subtitle=UI.T(p[1],11.5,selected?Theme.Text:Theme.Muted);
                var text=UI.Col(title,subtitle); text.Width=142;
                var row=UI.Row(Swatch(i),UI.Gap(text,13),selected?UI.Icon("check",19,Theme.Text):null);
                var btn=UI.Btn(row,p[0]+(selected?"，已选中":""),()=>{
                    if(Theme.Index==index)return;
                    Theme.Use(index);
                    Commit(p[0]);
                },253,46,11,!selected);
                btn.HorizontalContentAlignment=HorizontalAlignment.Left;
                btn.Padding=new Thickness(12,0,0,0); btn.Margin=new Thickness(0,1,0,1);
                btn.ToolTip=p[1]+" · "+(p[2]=="night"?"深色":"浅色");
                if(selected)btn.Background=Theme.Select;
                Tag(btn,p[0]);
                palette.Children.Add(btn);
            }
            scroll.ScrollToVerticalOffset(offset);
            Add(new Border {Background=Theme.Line},282,6,1,412);

            // The miniature uses the very same glass and outlines as the Dock.
            var sample = Add(new Grid { IsHitTestVisible=false },304,0,480,86);
            var demo = new Grid {Width=276,Height=60,RenderTransformOrigin=new Point(.5,.5)};
            demo.Children.Add(new Glass("dock",30));
            var apps=UI.Row();
            apps.HorizontalAlignment=HorizontalAlignment.Center;
            foreach(var icon in new[]{"files","search","overview","project","trash"})
            {
                var slot=new Grid{Width=51,Height=49};
                if(icon=="files")slot.Children.Add(new Glass("thumb",12){Width=40,Height=40});
                var glyph=UI.Icon(icon,25,Theme.Text);
                if(icon=="files" && Theme.Dark)
                    glyph.Effect=new System.Windows.Media.Effects.DropShadowEffect {ShadowDepth=.7,BlurRadius=3,Opacity=.70};
                slot.Children.Add(glyph); apps.Children.Add(slot);
            }
            demo.Children.Add(apps); sample.Children.Add(demo);
            var zoom=new ScaleTransform(Theme.Scale/100.0,Theme.Scale/100.0);
            demo.RenderTransform=zoom;

            void Choices(double x, double width, string name, string[] labels, int current, Action<int> select, string help=null, double y=90)
            {
                var group=UI.Row();
                for(int i=0;i<labels.Length;i++)
                {
                    int index=i;
                    string label=labels[i];
                    bool on=i==current;
                    var content=UI.Row();
                    if(labels.Length==2)content.Children.Add(UI.Gap(UI.Icon(i==0?"sun":"moon",18,Theme.Text),0,0,7));
                    content.Children.Add(UI.T(label,13.5,null,on));
                    var btn=UI.Btn(content,name+"，"+label+(on?"，已选中":""),()=>{
                        if(index==current)return;
                        select(index); Commit(label);
                    },(width-8)/labels.Length,32,8,!on);
                    if(help!=null)btn.ToolTip=help;
                    if(on){btn.Background=Theme.Select;btn.BorderBrush=Theme.Rim;btn.BorderThickness=new Thickness(.8);}
                    Tag(btn,label); group.Children.Add(btn);
                }
                Add(new Border { Background=Theme.B(Theme.Dark?Colors.White:Colors.Black,.052),
                    CornerRadius=new CornerRadius(12),Padding=new Thickness(4),Child=group },x,y,width,40);
            }
            Choices(310,180,"明暗",new[]{"浅色","深色"},Theme.Dark?1:0,v=>Theme.Dark=v==1);
            Choices(500,277,"Dock 显示",new[]{"智能避让","仅桌面","常驻","贴边隐藏"},Theme.Avoid,v=>Theme.Avoid=v,
                "桌面、普通窗口和分屏时常显。前台窗口最大化时收起，在底边稍停或下推即可唤出。全屏时让位。");

            void Range(double y,string title,int current,int min,int max,Func<int,string> format,Action<int> set,Action<int> preview=null)
            {
                Add(new Grid{Children={UI.T(title)}},314,y,106,38);
                var display=UI.T(format(current),13.5,Theme.Muted);
                display.TextAlignment=TextAlignment.Right;
                Add(new Grid{Children={display}},703,y,65,38);
                var slider=new Level(min,max,current,v=>{
                    display.Text=format(v);
                    preview?.Invoke(v);
                },v=>{set(v);Commit(title);});
                AutomationProperties.SetName(slider,title);
                AutomationProperties.SetHelpText(slider,"方向键微调，Home 和 End 跳至两端");
                Tag(slider,title);
                Add(slider,421,y,282,38);
            }
            Range(137,"Dock 大小",Theme.Scale,75,125,v=>v+"%",v=>Theme.Scale=v,v=>zoom.ScaleX=zoom.ScaleY=v/100.0);
            Range(178,"窗口与面板圆角",Theme.Radius,0,40,v=>v+" px",v=>Theme.Radius=v);
            Range(219,"玻璃浓度",Theme.Frost,0,4,v=>new[]{"清透","轻薄","均衡","柔雾","浓雾"}[v],v=>Theme.Frost=v);
            Add(new Grid{Children={UI.T("其他窗口外沿")}},314,267,108,38);
            Choices(424,350,"其他窗口外沿",new[]{"保持原样","跟随圆角","圆角和细边"},Theme.OuterEdges,
                v=>Theme.OuterEdges=v,"适用于标准系统与应用窗口。关闭细边后恢复系统边色，应用自定边色可能需重开窗口。",266);

            void Toggle(double x,double y,string title,string icon,bool on,Action update,string tip)
            {
                var track=Glass.Switch(on,focus==title);
                var label=UI.Gap(UI.T(title,14),9); label.Width=124;
                var btn=UI.Btn(UI.Row(UI.Icon(icon,21,Theme.Muted),label,track),
                    title+(on?"，已开启":"，已关闭"),()=>{update();Commit(title);},214,43,10);
                btn.ToolTip=tip; Tag(btn,title); Add(btn,x,y,214,37);
            }
            Toggle(304,314,"双色图标","palette",Theme.Duo,()=>Theme.Duo=!Theme.Duo,"用主题色强调图标的第二层线条");
            Toggle(561,314,"流光动效","sliders",Theme.Motion,()=>Theme.Motion=!Theme.Motion,"控制流光与按键动画");
            Toggle(304,353,"Dock 状态区","sliders",Theme.DockStatus,()=>Theme.DockStatus=!Theme.DockStatus,"在 Dock 右端显示明暗、网络、快捷设置、通知和时间");
            Toggle(561,353,"电池省电","power",Theme.PowerSave,()=>Theme.PowerSave=!Theme.PowerSave,"使用电池时减少动效");
            Toggle(561,391,"忙时静止","sliders",Theme.Adaptive,()=>Theme.Adaptive=!Theme.Adaptive,"前台应用繁忙或内存紧张时暂停装饰动画与动态预览，负载降低后自动恢复");
            return root;
        }

        static FrameworkElement Swatch(int index)
        {
            var p=Art.Palettes[index];
            var c=Array.ConvertAll(p[3].Split(' '),Theme.Hex);
            var f=Array.ConvertAll(p[4].Split(' '),Theme.Hex);
            var brush=new LinearGradientBrush {StartPoint=new Point(0,.47),EndPoint=new Point(1,.53)};
            brush.GradientStops.Add(new GradientStop(index<5?f[0]:c[2],0));
            brush.GradientStops.Add(new GradientStop(index<5?f[1]:f[0],.35));
            brush.GradientStops.Add(new GradientStop(index<5?f[2]:c[1],.8));
            brush.GradientStops.Add(new GradientStop(index<5?f[3]:f[2],1));
            var border=new Border {Width=54,Height=27,CornerRadius=new CornerRadius(8),
                Background=brush, BorderBrush=Theme.B(Colors.White,.6),BorderThickness=new Thickness(.8)};
            return border;
        }

        // Preserve Slider's accessible RangeValue and keyboard behavior, while
        // deferring the expensive host rebuild until the pointer is released.
        sealed class Level : Slider
        {
            readonly int initial;
            readonly Action<int> preview, commit;
            public Level(int min,int max,int value,Action<int> preview,Action<int> commit)
            {
                Minimum=min; Maximum=max; TickFrequency=SmallChange=1; LargeChange=max==4?1:5;
                Value=initial=value; IsSnapToTickEnabled=true;
                this.preview=preview; this.commit=commit;
                Cursor=Cursors.Hand;
                Template=new ControlTemplate(typeof(Slider)){VisualTree=new FrameworkElementFactory(typeof(Grid))};
                IsKeyboardFocusedChanged+=(s,e)=>InvalidateVisual();
                IsMouseCapturedChanged+=(s,e)=>InvalidateVisual();
                MouseEnter+=(s,e)=>InvalidateVisual(); MouseLeave+=(s,e)=>InvalidateVisual();
            }
            protected override void OnRender(DrawingContext dc)
            {
                Glass.ControlRail(dc,RenderSize,(Value-Minimum)/(Maximum-Minimum),Maximum==4,
                    IsMouseOver,IsMouseCaptured,IsKeyboardFocused);
            }
            void PointTo(MouseEventArgs e)
            {
                Value=Math.Round(Minimum+(Maximum-Minimum)*(e.GetPosition(this).X-11)/Math.Max(1,ActualWidth-22));
            }
            protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                e.Handled=true; Focus(); if(CaptureMouse())PointTo(e);
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                if(IsMouseCaptured)PointTo(e);
            }
            protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
            {
                if(IsMouseCaptured){e.Handled=true; PointTo(e); ReleaseMouseCapture();}
            }
            protected override void OnLostMouseCapture(MouseEventArgs e)
            {
                base.OnLostMouseCapture(e);
                if((int)Value!=initial)commit((int)Value);
            }
            protected override void OnValueChanged(double oldValue,double newValue)
            {
                base.OnValueChanged(oldValue,newValue);
                InvalidateVisual();
                int v=(int)Math.Round(newValue);
                preview?.Invoke(v);
                if(!IsMouseCaptured && v!=initial)commit?.Invoke(v);
            }
        }
    }
}
