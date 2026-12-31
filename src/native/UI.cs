using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Collections.Generic;
using System.Windows.Media.Animation;

namespace Prism {
 internal static class UI {
    public static readonly FontFamily Font=new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
    static readonly Dictionary<string,Geometry> cache=new Dictionary<string,Geometry>();
    static Geometry G(string path){
        Geometry g;
        if(!cache.TryGetValue(path,out g)){g=Geometry.Parse(path);g.Freeze();cache.Add(path,g);}
        return g;
    }
    // A single image per view; geometry and frozen drawings can be reused
    // without retaining any live controls or old previews across palette changes.
    [ThreadStatic] static Theme.Paint lastInk;
    [ThreadStatic] static Dictionary<(string,double,Brush),DrawingImage> symbols;
    internal static double Stroke(double size)=>size<14?1.02:size<18?1.12:size<23?1.21:size<=32?1.32:size<46?1.53:1.85;
    public static FrameworkElement Icon(string name,double size,Brush ink,Theme.Paint palette=null){
        palette=palette??Theme.Ink;
        if(!Art.Paths.TryGetValue(name,out string[] paths)){name="grid";paths=Art.Paths[name];}
        if(lastInk!=palette){
            lastInk=palette;
            if(symbols==null)symbols=new Dictionary<(string,double,Brush),DrawingImage>();
            else symbols.Clear();
        }
        bool reusable=ink==palette.Text||ink==palette.Muted;
        var key=(name,size,ink);
        if(!reusable||!symbols.TryGetValue(key,out var art)){
            var drawing=new DrawingGroup();
            using(var dc=drawing.Open()){
                // Keep the original 32-unit registration box even for narrow marks.
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,32,32));
                if(palette.Duo&&paths.Length>=3)dc.DrawGeometry(Theme.B(palette.Accent,.17),null,G(paths[2]));
                double width=32*Stroke(size)/size;
                for(int i=0;i<Math.Min(2,paths.Length);i++){
                    var brush=i==1&&palette.Duo?Theme.B(palette.Accent):ink;
                    var pen=new Pen(brush,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
                    dc.DrawGeometry(null,pen,G(paths[i]));
                }
            }
            art=new DrawingImage(drawing);
            if(reusable){
                art.Freeze();
                if(symbols.Count>=192)symbols.Clear();
                symbols.Add(key,art);
            }
        }
        return new Image{Width=size,Height=size,Source=art,Stretch=Stretch.Uniform,IsHitTestVisible=false};
    }
    public static TextBlock T(string text,double size=14,Brush color=null,bool bold=false){
        var label=new TextBlock{Text=text??"",Foreground=color??Theme.Text,FontSize=size,FontFamily=Font,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
          VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        System.Windows.Documents.Typography.SetNumeralAlignment(label,FontNumeralAlignment.Tabular);
        return label;
    }
    public static StackPanel Row(params UIElement[] items){
        var s=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        foreach(var el in items)if(el!=null)s.Children.Add(el);return s;
    }
    public static StackPanel Col(params UIElement[] items){
        var s=new StackPanel{Orientation=Orientation.Vertical};
        foreach(var el in items)if(el!=null)s.Children.Add(el);return s;
    }
    public static T Gap<T>(T el,double x,double y=0,double r=0,double b=0) where T:FrameworkElement{el.Margin=new Thickness(x,y,r,b);return el;}
    [ThreadStatic] static Dictionary<(double,Type),ControlTemplate> frames;
    [ThreadStatic] static Color frameAccent;
    public static ControlTemplate ButtonTemplate(double radius,Type target=null,Theme.Paint palette=null){
        var accent=(palette??Theme.Ink).Accent;
        if(frames==null)frames=new Dictionary<(double,Type),ControlTemplate>();
        if(frameAccent!=accent){frames.Clear();frameAccent=accent;}
        var key=(radius,target??typeof(Button));
        if(frames.TryGetValue(key,out var cached))return cached;
        var border=new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty,new CornerRadius(radius));
        border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
        border.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty,new TemplateBindingExtension(Control.BorderThicknessProperty));
        border.Name="Frame";
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty,new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        border.AppendChild(presenter);
        var template=new ControlTemplate(target??typeof(Button)){VisualTree=border};
        var focus=new Trigger{Property=UIElement.IsKeyboardFocusedProperty,Value=true};
        focus.Setters.Add(new Setter(Border.BorderBrushProperty,Theme.B((palette??Theme.Ink).Accent),"Frame"));
        focus.Setters.Add(new Setter(Border.BorderThicknessProperty,new Thickness(1),"Frame"));
        template.Triggers.Add(focus);
        if(frames.Count>=48)frames.Clear();
        frames.Add(key,template);
        return template;
    }
    public static Button Btn(UIElement content,string label,Action action,double width=double.NaN,double height=36,double radius=11,bool hover=true,Theme.Paint palette=null){
        var b=new Button{Content=content,BorderThickness=new Thickness(0),BorderBrush=Brushes.Transparent,Background=Brushes.Transparent,Foreground=(palette??Theme.Ink).Text,FontFamily=Font,Height=height,Width=width,Cursor=Cursors.Hand,Padding=new Thickness(0),
           HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,Template=ButtonTemplate(radius,null,palette),RenderTransformOrigin=new Point(.5,.5)};
        AutomationProperties.SetName(b,label);
        if(action!=null)b.Click+=(s,e)=>{e.Handled=true;action();};
        if(hover){
         Brush previous=null;
         b.MouseEnter+=(s,e)=>{previous=b.Background;b.Background=(palette??Theme.Ink).Hover;};
         b.MouseLeave+=(s,e)=>{b.Background=previous??Brushes.Transparent;};
        }
        ScaleTransform st=null;
        Action<double> scale=target=>{
         if(!Theme.Animate){
          if(st!=null){st.BeginAnimation(ScaleTransform.ScaleXProperty,null);st.BeginAnimation(ScaleTransform.ScaleYProperty,null);}
          return;
         }
         if(st==null){
          if(target==1)return;
          b.RenderTransform=st=new ScaleTransform(1,1);
         }
         var a=new DoubleAnimation(target,TimeSpan.FromMilliseconds(target==1?180:75)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}};
         st.BeginAnimation(ScaleTransform.ScaleXProperty,a);st.BeginAnimation(ScaleTransform.ScaleYProperty,a);
        };
        b.PreviewMouseLeftButtonDown+=(s,e)=>scale(.966);b.LostMouseCapture+=(s,e)=>scale(1);
        return b;
    }
    public static Button Symbol(string key,string label,Action a,double w=36,double h=36,double size=20,Theme.Paint palette=null){
        var b=Btn(Icon(key,size,(palette??Theme.Ink).Text,palette),label,a,w,h,palette:palette);b.ToolTip=label;ToolTipService.SetInitialShowDelay(b,550);return b;
    }
    public static Button Label(string text,Action a,double w=double.NaN,double h=35,bool selected=false,Theme.Paint palette=null){
        var ink=palette??Theme.Ink;
        var b=Btn(T(text,14,ink.Text,selected),text,a,w,h,12,!selected,palette);
        if(selected){b.Background=ink.Select;b.BorderBrush=ink.Rim;b.BorderThickness=new Thickness(.85);}
        return b;
    }
    public static Grid Surface(FrameworkElement bg,FrameworkElement fg){
        var g=new Grid();g.Children.Add(bg);g.Children.Add(fg);return g;
    }
    public static FrameworkElement Orb(double size=17){
        return new Ellipse{Width=size,Height=size,Fill=new LinearGradientBrush(Theme.Sea,Theme.Sun,28),
           Stroke=Theme.B(Colors.White,.7),StrokeThickness=1};
    }
 }
}
