using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Prism
{
    // Geometry and coating are retained by WPF. Only the two light rays use a
    // writable texture. A host can freeze them simply by not calling SetTime.
    internal sealed partial class Glass : FrameworkElement
    {
        readonly string kind;
        readonly double corner;
        readonly static Color White = Colors.White;
        readonly static Color Black = Color.FromRgb(4, 6, 12);
        readonly static double[] Profile = MakeProfile();
        static readonly double[] HaloOpacity = MakeOpacity();
        // A small tiled, immutable grain field avoids drawing or sampling the desktop.
        static readonly ImageBrush Grain = MakeGrain();
        static ImageBrush MakeGrain()
        {
            const int n=128;
            byte[] data=new byte[n*n*4];var rng=new Random(2214);
            for(int i=0;i<data.Length;i+=4){
                byte v=rng.Next(2)==0?(byte)0:(byte)255;
                data[i]=data[i+1]=data[i+2]=v;data[i+3]=(byte)rng.Next(1,8);
            }
            var image=BitmapSource.Create(n,n,96,96,PixelFormats.Bgra32,null,data,n*4);
            image.Freeze();
            var brush=new ImageBrush(image){Viewport=new Rect(0,0,n*.69,n*.69),ViewportUnits=BrushMappingMode.Absolute,TileMode=TileMode.Tile,Opacity=.58};
            brush.Freeze();return brush;
        }
        WriteableBitmap field;
        static readonly Duration NoWait = new Duration(TimeSpan.Zero);
        long busySince;
        bool replaceTexture;
        int[] pixels;
        double[] scanY;
        int[] firstRow;
        int radiusLimit;
        readonly Color[] rays = new Color[4];
        double time, hover = -1, focus, intensity;

        readonly Theme.Paint preview;
        public Glass(string kind, double radius, Theme.Paint preview = null)
        {
            this.kind = kind;
            this.preview = preview;
            corner = Math.Max(0, radius);
            IsHitTestVisible = false;
            Focusable = false;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
        }

        public void Refresh()
        {
            InvalidateVisual();
        }

        public void SetTime(double seconds, double hoverX)
        {
            if (kind != "dock") return;
            bool animate=Theme.Animate;
            double next = animate ? seconds : 0;
            if (next == time && (hoverX == hover || !animate)) return;
            double response = 1.0 - Math.Exp(-Math.Min(.25, Math.Abs(next - time)) * 13);
            time = next;
            if (hoverX >= 0) hover = Math.Min(1, hoverX);
            focus += ((hoverX < 0 ? 0 : 1) - focus) * response;
            if (!animate) focus = 0;
            if (field != null && IsVisible) DrawRays();
        }

        static Color Mix(Color a, Color b, double v)
        {
            return Color.FromRgb((byte)(a.R + (b.R-a.R)*v + .5),
                (byte)(a.G + (b.G-a.G)*v + .5), (byte)(a.B + (b.B-a.B)*v + .5));
        }

        static Color Alpha(Color color, double opacity)
        {
            color.A = (byte)(Math.Min(1, Math.Max(0, opacity)) * 255 + .5);
            return color;
        }

        static SolidColorBrush Fill(Color c, double alpha)
        {
            var brush = new SolidColorBrush(Alpha(c, alpha));
            brush.Freeze();
            return brush;
        }

        static GradientStop Stop(double at, Color color, double alpha = 1)
        {
            return new GradientStop(Alpha(color, alpha), at);
        }

        static LinearGradientBrush Ramp(double x0, double y0, double x1, double y1, params GradientStop[] stops)
        {
            var brush = new LinearGradientBrush(new GradientStopCollection(stops), new Point(x0,y0), new Point(x1,y1));
            brush.Freeze();
            return brush;
        }

        static RadialGradientBrush Pool(Color color, double opacity, double u, double v, double rx, double ry)
        {
            var brush = new RadialGradientBrush(Alpha(color, opacity), Alpha(color, 0))
            {
                Center = new Point(u,v), GradientOrigin = new Point(u,v),
                RadiusX = rx, RadiusY = ry
            };
            brush.Freeze();
            return brush;
        }

        static void Edge(DrawingContext dc, Rect rect, double radius, Brush brush, double width, double inset = 0)
        {
            double margin = inset + width * .5;
            if (Math.Min(rect.Width, rect.Height) <= 2*margin) return;
            rect.Inflate(-margin, -margin);
            double r = Math.Max(0, radius-margin);
            var pen = new Pen(brush, width);
            pen.Freeze();
            dc.DrawRoundedRectangle(null, pen, rect, r, r);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var size = RenderSize;
            if (size.Width < 1 || size.Height < 1) return;
            double radius = Math.Min(corner, .5 * Math.Min(size.Width, size.Height));
            Rect box = new Rect(size);
            var ink = preview ?? Theme.Ink;
            bool dark = ink.Night, satin = ink.Palette == 2;
            bool dock = kind == "dock", bar = kind == "bar", finder=kind=="finder",paper=kind=="paper";
            bool surface = kind == "surface"||finder||paper;
            double frost = Math.Min(4, Math.Max(0, ink.Frost)) * .25;
            Color left = ink.Sea, right = ink.Sun;
            Color ice = Mix(left, White, .22), gold = Mix(right, White, .38);
            if (kind == "thumb" || kind == "button")
            {
                PaintThumb(dc, box, radius, ice, gold, dark, satin, ink);
                return;
            }

            // Keep UI text independent of the wallpaper, especially on the
            // large, stationary work surfaces. Frost varies optical density.
            Color body = dark ? Mix(ink.Base, Black, .22) : Mix(ink.Base, White, .63);
            double opacity = paper?1:finder?(dark?.61:.68)+.275*frost:surface ? .908 + .080*frost : dock ? .766 + .211*frost : .846 + .147*frost;
            dc.DrawRoundedRectangle(Fill(body, opacity), null, box, radius, radius);
            double dye = satin ? .052 : (finder||paper?.155:dock ? .129 : bar ? .092 : .124);
            dye *= 1.08 - .18*frost;
            if (surface)
            {
                dc.DrawRoundedRectangle(Pool(left, dye, -.04, 1, .62, .77), null, box, radius, radius);
                dc.DrawRoundedRectangle(Pool(right, dye, 1.03, 1, .47, .83), null, box, radius, radius);
                dc.DrawRoundedRectangle(Pool(Mix(ink.Sky,White,.73), dark ? .25 : .7, .5, -.035, .61, .168), null, box, radius, radius);
            }
            else
            {
                dc.DrawRoundedRectangle(Ramp(0,.4,1,.6,
                    Stop(0,left,dye), Stop(.414,left,0), Stop(.575,right,0), Stop(1,right,dye)), null, box, radius, radius);
                dc.DrawRoundedRectangle(Ramp(0,0,0,1,
                    Stop(0,White, dark ? dock ? .109 : .085 : .50),
                    Stop(.32,White,dark ? .020 : .10), Stop(.78,White,dark ? .051 : .15),
                    Stop(1,White,dark ? .13 : .39)), null, box, radius, radius);
            }

            if (surface||bar)dc.DrawRoundedRectangle(Grain,null,box,radius,radius);
            if (surface) {
                if(finder||paper){
                    Edge(dc,box,radius,Ramp(0,.5,1,.5,Stop(0,ice,.24),Stop(.18,ice,.045),
                      Stop(.43,White,.015),Stop(.79,gold,.042),Stop(1,gold,.25)),2.3,.6);
                    Edge(dc,box,radius,Ramp(0,0,0,1,Stop(0,White,.37),Stop(.10,White,.0),
                      Stop(.92,White,.0),Stop(1,White,.20)),.72,.8);
                }
                Edge(dc,box,radius,Ramp(0,0,0,1,Stop(0,White,.12),Stop(.08,White,.005),Stop(.94,White,.01),Stop(1,White,.09)),2.4,.8);
                Edge(dc,box,radius,Ramp(0,.47,1,.53,Stop(0,ice,.55),Stop(.09,ice,.07),Stop(.84,gold,.034),Stop(1,gold,.4)),.75);
            }
            if (dock)
            {
                PrepareRays(size, dark, satin, ink);
                var cut = new RectangleGeometry(box, radius, radius);
                cut.Freeze();
                dc.PushClip(cut);
                dc.DrawImage(field, box);
                dc.Pop();
                // Specular shoulder and thickness of the lower cut.
                Edge(dc, box, radius, Fill(White,.014), 5.5, .4);
                Edge(dc, box, radius, Fill(White,.032), 2.9, .4);
                Edge(dc, box, radius, Fill(White,.085), 1.27, .55);
                dc.PushOpacityMask(Ramp(0,0,0,1,Stop(0,White,.02),Stop(.36,White,.04),
                    Stop(.70,White,satin ? .12 : .55), Stop(1,White,satin ? .20 : .84)));
                Edge(dc, box, radius, Ramp(0,.40,1,.60, Stop(0,ice), Stop(.35,ink.Sky),
                    Stop(.70,gold), Stop(1,White)), satin ? 1 : 1.65);
                dc.Pop();
            }
            else
            {
                Edge(dc, box, radius, Ramp(0,0,0,1, Stop(0,White,.18), Stop(.08,White,0),
                    Stop(.78,Black,0), Stop(1,Black,.19)), surface ? 1.6 : 1, .8);
            }
            Edge(dc, box, radius, Ramp(0,.04,.985,.96,
                Stop(0,ice,dark ? .53 : .87), Stop(.35,White,dark ? .16 : .55),
                Stop(.62,White,dark ? .25 : .62), Stop(1,gold,dark ? .42 : .87)), 1);
            if (!dark) Edge(dc, box, radius, Fill(Black,.165), .83);
        }

        static void PaintThumb(DrawingContext dc, Rect box, double radius, Color ice, Color gold, bool dark, bool satin, Theme.Paint ink)
        {
            Brush face;
            if (satin)
            {
                face = dark
                    ? Ramp(.4,0,.6,1, Stop(0,Color.FromRgb(73,82,105)), Stop(.5,Color.FromRgb(43,48,66)), Stop(1,Black,.87))
                    : Ramp(.4,0,.6,1, Stop(0,White),Stop(1,Color.FromRgb(203,215,237)));
            }
            else if (dark)
            {
                face = Ramp(0,.44,1,.56,
                    Stop(0,Mix(Color.FromRgb(1,31,36), ink.Sea,.47),.95),
                    Stop(.35,Mix(Color.FromRgb(21,38,61),ink.Sky,.45),.92),
                    Stop(.69,Mix(Color.FromRgb(48,37,54),ink.Sun,.77),.97),
                    Stop(1,ink.Tint));
            }
            else face = Ramp(0,.40,1,.60, Stop(0,Mix(White, ink.Sea,.41)),Stop(.52,White,.93),Stop(1,Mix(White,ink.Sun,.48)));
            dc.DrawRoundedRectangle(face,null,box,radius,radius);
            if (!satin)
            {
                dc.DrawRoundedRectangle(Pool(White,dark ? .73 : .55,.98,.46,.38,.702),null,box,radius,radius);
                Edge(dc,box,radius,Fill(White,.031),4.1,.5);
                Edge(dc,box,radius,Fill(White,.064),2.12,.75);
            }
            if (satin)
                Edge(dc,box,radius,Ramp(0,.4,1,.6,Stop(0,ice,.49),Stop(.95,White,.42)),1.35);
            else
                Edge(dc,box,radius,Ramp(0,.40,1,.60,Stop(0,ice), Stop(.27,ink.Sky), Stop(.70,gold), Stop(1,White)),1.68);
        }

        static double[] MakeProfile()
        {
            // Four smooth lobes of the source light, sampled once at startup.
            // Distances beyond 1535 were clamped to a zero sample. Pad that
            // tail through the furthest possible ray (.787 + .118 + .084 +
            // .052 = 1.041 heights) so the hot loop can index it directly.
            // Keep the original float rounding, but promote to double here
            // once rather than at both texture samples of every pixel.
            var field = new double[2176];
            for (int i=0;i<1536;i++)
            {
                double d = i / 2048.0;
                field[i] = (float)(.43*Math.Exp(-d*d/.0005) + .27*Math.Exp(-d*d/.0055)
                    + .21*Math.Exp(-d*d/.044) + .063*Math.Exp(-d*d/.165));
            }
            return field;
        }

        static double[] MakeOpacity()
        {
            var opacity = new double[256];
            for (int i=0; i<opacity.Length; ++i) opacity[i] = i / 255.0;
            return opacity;
        }

        void PrepareRays(Size size, bool dark, bool satin, Theme.Paint ink)
        {
            // Light intensity changes slowly along X. Sample it more densely
            // in the Y axis, where the bright core is only a few pixels tall.
            int width = Math.Min(960, Math.Max(8, (int)Math.Ceiling(size.Width * .89)));
            int height = Math.Min(160, Math.Max(8, (int)Math.Ceiling(size.Height * 1.52)));
            if (field == null || field.PixelWidth != width || field.PixelHeight != height)
            {
                pixels = new int[width*height];
                firstRow = new int[width];
                scanY = new double[height];
                double delta=2048.0/height, row=delta*.5;
                for (int y=0; y<height; ++y,row+=delta)scanY[y]=row;
                replaceTexture = true;
            }
            if (replaceTexture)
            {
                field = new WriteableBitmap(width,height,96,96,PixelFormats.Pbgra32,null);
                busySince = 0;
                replaceTexture = false;
            }
            intensity = satin ? .074 : dark ? .947 : .42;
            // Beyond this monotone profile distance, even two fully overlapping
            // lobes quantize to alpha zero. Keep two extra samples for rounding.
            radiusLimit=1535;
            while(radiusLimit>0&&intensity*(Profile[radiusLimit]+.701*Profile[radiusLimit])*288<1)radiusLimit--;
            radiusLimit+=2;
            rays[0] = ink.Sea;
            rays[1] = Mix(ink.Sky,White,.21);
            rays[2] = Mix(ink.Sun,White,.12);
            rays[3] = Mix(ink.Tint,White,.16);
            DrawRays();
        }

        // Evaluate each harmonic at the column centre. The increment is fixed
        // within a row of columns, so one sine/cosine pair can rotate the
        // sample. Start fresh each frame to avoid long-term phase drift.
        struct Wave
        {
            double s, c;
            readonly double ds, dc;
            public Wave(double angle,double increment)
            {
                s=Math.Sin(angle+increment*.5);c=Math.Cos(angle+increment*.5);
                ds=Math.Sin(increment);dc=Math.Cos(increment);
            }
            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
            public double Next()
            {
                double v=s;
                s=v*dc+c*ds;
                c=c*dc-v*ds;
                return v;
            }
        }

        // Keep the original 12 s optical motion and 2:3 harmonic timing.
        void DrawRays()
        {
            if (replaceTexture) return; // The next retained draw binds a new image.
            int w = field.PixelWidth, h = field.PixelHeight;
            var profile = Profile;
            var opacity = HaloOpacity;
            var target = pixels;
            double strength = intensity;
            double phase = (time + .54) * Math.PI / 6, rows = h/2048.0;
            var positions=scanY;
            var starts=firstRow;
            int limit=radiusLimit;
            double quarter=Math.PI*.5;
            var waveA=new Wave(phase*2+.69,6.19/w);
            var waveB=new Wave(phase*3-1.17,3.0/w);
            var waveC=new Wave(phase+quarter,4.1/w);
            var waveD=new Wave(-phase*2+1.53,5.01/w);
            var waveE=new Wave(phase*3+quarter,6.2/w);
            var waveF=new Wave(-phase*3+quarter,6.28/w);
            var waveG=new Wave(phase*2,2.0/w);
            for (int x=0;x<w;x++)
            {
                double u = (x+.5)/w;
                double lift = focus < .001 ? 0 : .084*focus*Math.Exp(-(u-hover)*(u-hover)/.028);
                double y1 = 2048 * (.787 - .118*waveA.Next()
                    - .084*waveB.Next() - .052*waveC.Next() - lift);
                double y2 = 2048 * (.825 - .119*waveD.Next()
                    - .091*waveE.Next() - lift);
                double second = .52 + .18*waveF.Next();
                double m = Math.Max(0, Math.Min(2.9999, u*3.07+.16*waveG.Next()));
                int j = (int)m;
                Color a = rays[j], b = rays[j+1];
                double blend = m-j;
                double r = a.R + (b.R-a.R)*blend, g = a.G + (b.G-a.G)*blend, blue = a.B + (b.B-a.B)*blend;
                int first=Math.Max(0,(int)((Math.Min(y1,y2)-limit)*rows));
                for(int y=starts[x];y<first;y++)target[y*w+x]=0;
                starts[x]=first;
                for (int y=first, p=x+first*w; y<h; y++,p+=w)
                {
                    double py=positions[y];
                    int i1 = (int)Math.Abs(y1-py), i2 = (int)Math.Abs(y2-py);
                    double energy = strength*(profile[i1] + second*profile[i2]);
                    int alpha = (int)(energy*288);
                    if (alpha == 0) { target[p] = 0; continue; }
                    // Only the bright core needs a white component. In the
                    // halo the original premultiplier is exactly alpha/255.
                    double factor, fill;
                    if (energy <= .59)
                    {
                        factor = opacity[alpha];
                        fill = .5;
                    }
                    else
                    {
                        if (alpha > 255) alpha = 255;
                        double core = energy - .59;
                        if (core > .87) core = .87;
                        factor = (1-core)*alpha/255.0;
                        fill = core*alpha+.5;
                    }
                    target[p] = (alpha<<24) | ((int)(r*factor+fill)<<16)
                        | ((int)(g*factor+fill)<<8) | (int)(blue*factor+fill);
                }
            }
            // A single contiguous Pbgra32 copy avoids WritePixels(Array)'s
            // per-frame pinning wrapper. Keep the WPF lock short.
            // The compositor can keep the previous frame indefinitely. Never
            // block the shared Dock / Files dispatcher waiting for it.
            if (!field.TryLock(NoWait))
            {
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                if (busySince == 0) busySince = now;
                else if (now - busySince >= 2L * System.Diagnostics.Stopwatch.Frequency)
                {
                    // Keep the last image visible until OnRender can replace it.
                    replaceTexture = true;
                    InvalidateVisual();
                }
                return;
            }
            try
            {
                busySince = 0;
                Marshal.Copy(target, 0, field.BackBuffer, target.Length);
                field.AddDirtyRect(new Int32Rect(0,0,w,h));
            }
            finally { field.Unlock(); }
        }
    }
}
