using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Drawing=System.Drawing;

namespace Prism {
 // Extend each visible window that meets the Dock reservation. No app list,
 // IsZoomed requirement, caption style or dependency on the active process.
 internal sealed class DockBlend {
  [StructLayout(LayoutKind.Sequential)]struct Box {public int l,t,r,b;}
  [StructLayout(LayoutKind.Sequential)]struct PT {public int x,y;}
  [DllImport("user32.dll")]static extern uint GetWindowLongW(IntPtr h,int index);
  [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Box bounds);
  [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(PT p);
  [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr w,int flag);
  [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr w,uint relation);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassNameW(IntPtr h,StringBuilder name,int capacity);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
  [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr h);
  [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr h,IntPtr dc);
  [DllImport("gdi32.dll")]static extern uint GetPixel(IntPtr dc,int x,int y);
  [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
  [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr hwnd,int cmd);
  [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int a,out Box bounds,int n);
  [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int a,out int value,int n);
  readonly HwndSource slot;
  readonly DrawingVisual wash=new DrawingVisual();
  IntPtr last;
  Drawing.Rectangle band;
  internal sealed class Region {
   public IntPtr Owner;
   public int Left,Right;
   public Color Tone;
  }
  List<Region> painted;
  int nextScan,nextTone,theme=-1;
  bool reading;
  double scale;
  int revision;
  bool visible;
  internal bool Visible=>visible;
  public DockBlend(HwndSource slot){
   this.slot=slot;
   slot.CompositionTarget.BackgroundColor=Colors.Transparent;
   slot.RootVisual=wash;
   slot.SizeToContent=SizeToContent.Manual;
   RenderOptions.SetEdgeMode(wash,EdgeMode.Aliased);
  }
  public void Clear(){
   if(painted==null&&!visible)return;
   ++revision;last=IntPtr.Zero;painted=null;reading=false;
   if(visible){ShowWindow(slot.Handle,0);visible=false;}
  }
  internal static bool MeetsEdge(Drawing.Rectangle app,Drawing.Rectangle area,int tolerance){
   return Math.Abs(app.Bottom-area.Bottom)<=tolerance&&app.Top<area.Bottom-tolerance&&
          app.Left<area.Right&&app.Right>area.Left;
  }
  static bool Eligible(IntPtr h,Drawing.Rectangle area,double dpi){
   if(Platform.Desktop(h)||!IsWindowVisible(h)||IsIconic(h)||
      (GetWindowLongW(h,-20)&0x080000A0)!=0||
      (DwmGetWindowAttribute(h,14,out int cloak,4)==0&&cloak!=0))return false;
   bool frame=DwmGetWindowAttribute(h,9,out Box r,16)==0;
   if(!frame&&!GetWindowRect(h,out r))return false;
   return MeetsEdge(Drawing.Rectangle.FromLTRB(r.l,r.t,r.r,r.b),area,(int)Math.Ceiling(dpi*(frame?3:9)));
  }
  static IntPtr Root(int x,int y)=>GetAncestor(WindowFromPoint(new PT{x=x,y=y}),2);
  // Candidate lists can be hosted in the foreground app, in a dedicated
  // input host, or in a full-screen XAML island with a small hit-test region.
  // Never probe window titles, IME state, composition text or key events.
  internal static bool InputSurface(string kind,uint flags,Func<string> process){
   switch(kind){
    case "IME":case "MSCTFIME UI":case "SysShadow":case "tooltips_class32":
    case "CandidateWindow":case "IME_Candidate_Window":case "IMEUI":return true;
   }
   bool tool=(flags&0x08000080)!=0;
   if(tool&&(kind.IndexOf("candidate",StringComparison.OrdinalIgnoreCase)>=0||
      kind.StartsWith("MSCTF",StringComparison.OrdinalIgnoreCase)))return true;
   if(!tool&&kind!="Windows.UI.Core.CoreWindow"&&kind!="ApplicationFrameWindow"&&
      kind!="Windows.UI.Composition.DesktopWindowContentBridge"&&kind!="Microsoft.UI.Content.DesktopChildSiteBridge"&&
      kind!="XamlExplorerHostIslandWindow"&&kind!="NativeHWNDHost"&&kind!="WindowsInternal.ComposableShell.Experiences.TextInput.InputApp")return false;
   switch(process().ToLowerInvariant()){
    // On 25H2 the visible Microsoft Pinyin candidate surface is a
    // nonactivating, topmost ApplicationFrameWindow owned by Explorer.
    // Its hit target includes the transparent margins around the list.
    case "explorer":return kind=="ApplicationFrameWindow"&&(flags&0x08000008)==0x08000008;
    case "textinputhost":case "inputapp":case "chsime":case "chtime":case "cangjieime":
    case "windowsinternal.composableshell.experiences.textinput.inputapp":return true;
    case "sogouinput":case "sogoupy":case "wetype":case "wetypeserver":case "weaselserver":
    case "baidupinyin":case "qqpinyin":return tool;
    default:return false;
   }
  }
  sealed class Overlays {
   readonly Dictionary<IntPtr,bool> tools=new Dictionary<IntPtr,bool>();
   readonly Dictionary<int,string> processes=new Dictionary<int,string>();
   readonly StringBuilder name=new StringBuilder(180);
   string ProcessName(int id){
    if(processes.TryGetValue(id,out var value))return value;
    value=DockArt.ProcessBaseName((uint)id);
    return processes[id]=value;
   }
   public bool Contains(IntPtr h){
    if(tools.TryGetValue(h,out var yes))return yes;
    uint flags=GetWindowLongW(h,-20);
    if(GetWindowThreadProcessId(h,out int pid)==0)return tools[h]=false;
    if(pid==Platform.Self&&(flags&0x08000080)!=0)return tools[h]=true;
    name.Clear();
    return tools[h]=GetClassNameW(h,name,name.Capacity)>0&&InputSurface(name.ToString(),flags,()=>ProcessName(pid));
   }
  }
  // Resolve through the entire stack of previews, input windows and shadows.
  // Stop at real occluders even when they cannot themselves be extended.
  static List<Region> UnderTool(IntPtr tool,Drawing.Rectangle area,int y,Overlays tools){
   var row=new List<Region>();
   const uint next=2;
   var h=tool;
   for(int i=0;i<256;i++){
    h=GetWindow(h,next);
    if(h==IntPtr.Zero||h==tool)break;
    if(!IsWindowVisible(h)||IsIconic(h)||(GetWindowLongW(h,-20)&0x20)!=0)continue;
    if(DwmGetWindowAttribute(h,9,out Box r,16)!=0&&!GetWindowRect(h,out r))continue;
    if(y<r.t||y>=r.b||r.r<=area.Left||r.l>=area.Right||
       (DwmGetWindowAttribute(h,14,out int cloak,4)==0&&cloak!=0)||tools.Contains(h))continue;
    row.Add(new Region{Owner=h,Left=r.l,Right=r.r});
    if(r.l<=area.Left&&r.r>=area.Right)break;
   }
   return row;
  }
  // The probe row only checks window identities. Refine transitions to physical
  // pixels so two tiled apps do not share a blurred stripe along the join.
  internal static List<Region> Split(Drawing.Rectangle area,double dpi,Func<int,IntPtr> owner){
   var parts=new List<Region>();
   int step=Math.Max(1,(int)Math.Round(36*dpi));
   int inset=Math.Min(area.Width/2-1,(int)Math.Round(4*dpi));
   int x=area.Left+inset,end=area.Right-1-inset,left=area.Left;
   IntPtr prior=owner(x);
   while(x<end){
    int next=Math.Min(end,x+step);
    IntPtr here=owner(next);
    if(here!=prior){
     int lo=x,hi=next;
     while(hi-lo>1){
      int mid=lo+(hi-lo)/2;
      if(owner(mid)==prior)lo=mid;else hi=mid;
     }
     if(prior!=IntPtr.Zero)parts.Add(new Region{Owner=prior,Left=left,Right=hi});
     // Preserve narrow strips of wallpaper or a divider between two apps.
     lo=hi-1;hi=next;
     while(hi-lo>1){
      int mid=lo+(hi-lo)/2;
      if(owner(mid)==here)hi=mid;else lo=mid;
     }
     left=hi;prior=here;
    }
    x=next;
   }
   if(prior!=IntPtr.Zero)parts.Add(new Region{Owner=prior,Left=left,Right=area.Right});
   return parts;
  }
  internal static List<Region> Scan(Drawing.Rectangle area,double dpi,bool gapOnly=false){
   int y=area.Bottom-Math.Max(4,(int)Math.Round(5*dpi));
   var valid=new Dictionary<IntPtr,bool>();
   var tools=new Overlays();
   var upper=new Dictionary<IntPtr,List<Region>>();
   var lower=new Dictionary<IntPtr,List<Region>>();
   IntPtr OwnerAt(int x,int sampleY,Dictionary<IntPtr,List<Region>> under){
    var h=Root(x,sampleY);
    if(h!=IntPtr.Zero&&!valid.ContainsKey(h)&&tools.Contains(h)){
     if(!under.TryGetValue(h,out var row))under[h]=row=UnderTool(h,area,sampleY,tools);
     h=IntPtr.Zero;
     foreach(var candidate in row)
      if(x>=candidate.Left&&x<candidate.Right){h=candidate.Owner;break;}
    }
    return h;
   }
   return Split(area,dpi,x=>{
    var h=OwnerAt(x,y,upper);
    if(!valid.TryGetValue(h,out var ok))valid[h]=ok=Eligible(h,area,dpi);
    if(ok&&gapOnly&&!Platform.Desktop(OwnerAt(x,area.Bottom+Math.Max(5,(int)Math.Ceiling(5*dpi)),lower)))
      return IntPtr.Zero;
    return ok?h:IntPtr.Zero;
   });
  }
  static bool Same(List<Region> a,List<Region> b){
   if(a==null||a.Count!=b.Count)return false;
   for(int i=0;i<a.Count;i++)
    if(a[i].Owner!=b[i].Owner||a[i].Left!=b[i].Left||a[i].Right!=b[i].Right)return false;
   return true;
  }
  internal static Color Median(List<Color> samples,Color fallback){
   if(samples.Count<4)return fallback;
   int Y(Color v)=>v.R*3+v.G*6+v.B;
   samples.Sort((a,b)=>Y(a).CompareTo(Y(b)));
   return samples[samples.Count/2];
  }
  static readonly double[] positions={.04,.125,.25,.375,.5,.625,.75,.875,.96};
  static int Distance(Color a,Color b)=>Math.Max(Math.Abs(a.R-b.R),Math.Max(Math.Abs(a.G-b.G),Math.Abs(a.B-b.B)));
  // Find the repeated fill, not the middle brightness of an image or thumbnail.
  // The thin bottom frame wins if it spans the window. Otherwise require
  // agreement across multiple positions and heights before changing the band.
  static bool Consensus(List<Color> samples,int need,out Color result){
   int best=0;
   result=default(Color);
   foreach(var v in samples){
    int score=0;
    foreach(var s in samples)if(Distance(s,v)<=3)score++;
    if(score>best){result=v;best=score;}
   }
   return best>=need;
  }
  internal static Color SampleEdge(Drawing.Rectangle area,double dpi,Color fallback,Func<int,int,Color?> read){
   var samples=new List<Color>(27);
   int inset=Math.Max(2,(int)Math.Round(1.5*dpi));
   foreach(int offset in new[]{inset,Math.Max(inset+1,(int)Math.Round(5*dpi)),(int)Math.Round(32*dpi)}){
    int y=area.Bottom-offset;
    if(y<area.Top)continue;
    foreach(double fraction in positions){
     int x=area.Left+(int)(area.Width*fraction);
     var tone=read(x,y);
     if(tone.HasValue)samples.Add(tone.Value);
    }
    if(offset==inset&&Consensus(samples,Math.Max(4,(samples.Count*2+2)/3),out var edge))return edge;
   }
   if(Consensus(samples,Math.Max(4,(samples.Count+4)/5),out var fill))return fill;
   // A full-bleed picture with no common background should not tint the
   // entire lower screen with a random pixel from the picture.
   return fallback;
  }
  static Color Surface(IntPtr owner,Drawing.Rectangle area,double dpi,Color fallback){
   // Read only point colors owned by the measured application. No image buffer.
   var dc=GetDC(IntPtr.Zero);
   if(dc==IntPtr.Zero)return fallback;
   try{
    return SampleEdge(area,dpi,fallback,(x,y)=>{
     if(Root(x,y)!=owner)return null;
     uint v=GetPixel(dc,x,y);
     if(v==uint.MaxValue)return null;
     return Color.FromRgb((byte)v,(byte)(v>>8),(byte)(v>>16));
    });
   }finally{ReleaseDC(IntPtr.Zero,dc);}
  }
  internal static Brush BrushFor(Color surface){
   // Start at the app's lower edge. Keep a little reflected color at the foot
   // of the glass without exposing a hard strip of high-contrast wallpaper.
   bool dark=surface.R*3+surface.G*6+surface.B<1400;
   var end=Theme.Blend(surface,dark?Theme.Hex("0b0e16"):Theme.Hex("e4e9ef"),.36);
   end=Theme.Blend(end,Theme.Blend(Theme.Sea,Theme.Sun,.4),.045);
   var middle=Theme.Blend(surface,end,.36);
   middle.A=253;end.A=242;
   var g=new LinearGradientBrush{StartPoint=new Point(.5,0),EndPoint=new Point(.5,1)};
   g.GradientStops.Add(new GradientStop(surface,0));
   g.GradientStops.Add(new GradientStop(middle,.46));
   g.GradientStops.Add(new GradientStop(end,1));
   g.Freeze();return g;
  }
  void Paint(List<Region> parts,double dpi){
   using(var d=wash.RenderOpen()){
    foreach(var p in parts)
     d.DrawRectangle(BrushFor(p.Tone),null,new Rect((p.Left-band.Left)/dpi,0,(p.Right-p.Left)/dpi,Math.Ceiling(band.Height/dpi)));
   }
  }
  internal void Present(Drawing.Rectangle strip,double dpi,List<Region> parts){
   band=strip;scale=dpi;painted=parts;Paint(parts,dpi);
   const uint noActivate=16,noOrder=4,show=64;
   visible=SetWindowPos(slot.Handle,IntPtr.Zero,strip.X,strip.Y,strip.Width,strip.Height,noActivate|noOrder|show);
  }
  public async void Update(IntPtr active,Drawing.Rectangle screen,Drawing.Rectangle area,double dpi,bool enabled,bool gapOnly=false){
   if(!enabled||dpi<=0||area.Width<2||area.Bottom>=screen.Bottom||SystemParameters.HighContrast){Clear();return;}
   var strip=Drawing.Rectangle.FromLTRB(area.Left,area.Bottom,area.Right,screen.Bottom);
   int now=Environment.TickCount,key=Theme.Index*2+(Theme.Dark?1:0)+(gapOnly?100:0);
   bool unchanged=band==strip&&scale==dpi&&theme==key;
   bool sameTarget=last==active;
   if(unchanged&&sameTarget&&unchecked(now-nextScan)<0)return;
   nextScan=unchecked(now+(sameTarget&&unchanged?(Theme.Quiet?1650:590):240));last=active;theme=key;
   var parts=Scan(area,dpi,gapOnly);
   if(parts.Count==0){Clear();band=strip;scale=dpi;return;}
   bool refresh=unchanged&&sameTarget&&visible&&Same(painted,parts);
   if(refresh&&(Theme.Quiet||reading||unchecked(now-nextTone)<0))return;
   nextTone=unchecked(now+(refresh?(Platform.Battery&&Theme.PowerSave?5200:2650):680));
   int ticket=++revision;
   Color fallback=Theme.Dark?Theme.Hex("292929"):Theme.Hex("f5f5f6");
   foreach(var p in parts){
    var old=painted?.Find(v=>v.Owner==p.Owner);
    p.Tone=old?.Tone??fallback;
   }
   if(!refresh)Present(strip,dpi,parts);
   if(!visible)return;
   // Let the compositor finish a resize. Discard stale work before reading.
   if(!refresh)await Task.Delay(85);
   if(revision!=ticket||!visible)return;
   List<Color> tones;
   reading=true;
   try{
    tones=await Task.Run(()=>parts.ConvertAll(p=>Surface(p.Owner,
      Drawing.Rectangle.FromLTRB(p.Left,area.Top,p.Right,area.Bottom),dpi,p.Tone)));
   }finally{if(revision==ticket)reading=false;}
   if(revision!=ticket||!visible)return;
   if(!Same(parts,Scan(area,dpi,gapOnly))){theme=-1;if(gapOnly)Clear();return;}
   bool changed=false;
   for(int i=0;i<parts.Count;i++){
    if(Distance(painted[i].Tone,tones[i])<=(refresh?3:0))continue;
    painted[i].Tone=tones[i];changed=true;
   }
   if(changed)Paint(painted,dpi);
  }
 }
}
