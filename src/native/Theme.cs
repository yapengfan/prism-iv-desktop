using System;
using System.IO;
using System.Windows.Media;
using System.Globalization;

namespace Prism {
 internal static class Theme {
    public static int Index=0, Radius=16, Frost=2, Scale=100, Avoid=0;
    public static bool Dark=true, Duo=false, Motion=true, DockStatus=true, PowerSave=true, ReplaceBar=true;
    public static bool Adaptive=true,DesktopOutline=true;
    // Only remember the last choices. Windows owns the enabled state.
    public static bool LoginQuiet=true;
    internal static bool Configured;
    public static int LoginDelay=5;
    internal static bool Quiet;
    internal static bool Animate=>Motion&&!Quiet&&System.Windows.SystemParameters.ClientAreaAnimation&&!System.Windows.SystemParameters.HighContrast;
    public static bool FunnelEnabled=false;
    public static bool BlendDock=true;
    public static bool Edge=>ReplaceBar&&Avoid==3;
    public static int FileSize=100, DockIconSize=100, OuterEdges=1;
    public static bool CanSave=true;
    public static string SettingsPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Prism.ini");
    static Theme(){Use(0);}
    public static void Use(int index){
        Index=Math.Max(0,Math.Min(Art.Palettes.Length-1,index));
        var p=Art.Palettes[Index];
        Dark=p[2]=="night";
    }
    public static Color Hex(string s){
        int n=int.Parse(s.TrimStart('#'),NumberStyles.HexNumber,CultureInfo.InvariantCulture);
        return Color.FromRgb((byte)(n>>16),(byte)(n>>8),(byte)n);
    }
    public static Color Blend(Color a,Color b,double mix){
        return Color.FromRgb((byte)(a.R+(b.R-a.R)*mix),(byte)(a.G+(b.G-a.G)*mix),(byte)(a.B+(b.B-a.B)*mix));
    }
    public static SolidColorBrush B(Color x, double opacity=1){
        var b=new SolidColorBrush(x){Opacity=opacity};b.Freeze();return b;
    }
    // A preview owns its colours. Browsing palettes never mutates the desktop
    // or exposes transient settings to a file window or a pending sync.
    internal sealed class Paint {
        public readonly int Palette,Frost;
        public readonly bool Night,Duo;
        public readonly Color Sea,Sky,Sun,Tint,Pearl,Base,Accent;
        public readonly Brush Text,Muted,Hover,Line,Row,Select,Rim,IconBed,IconShade,IconPaper;
        public Paint(int index,bool dark,int frost,bool duo){
            Palette=index;Night=dark;Frost=frost;Duo=duo;
            var p=Art.Palettes[index];
            var c=Array.ConvertAll(p[3].Split(' '),Hex);
            var f=Array.ConvertAll(p[4].Split(' '),Hex);
            Sea=index<5?f[0]:Blend(c[2],f[1],.50);
            Sky=index<5?f[1]:Blend(f[1],c[1],.36);
            Sun=index<5?f[2]:Blend(c[1],f[2],.55);
            Tint=index<5?f[3]:Blend(f[2],Colors.White,.6);
            Pearl=c[0];Base=dark?c[3]:c[0];
            Accent=dark?Blend(Sea,Colors.White,.54):Blend(c[2],c[3],.68);
            Text=B(Hex(dark?"f5f6fb":"161b24"));Muted=B(Hex(dark?"bec5d1":"475163"));
            // Keep the reflected colours in the rim and in active controls.
            // Quiet, slightly cool selection fills work even over a busy backdrop.
            Color ink=dark?Colors.White:Hex("182037");
            Hover=B(ink,dark?.078:.056);
            Line=B(ink,dark?.10:.115);
            Row=B(dark?Blend(Hex("28313E"),Sea,.14):Blend(Hex("DDE8F1"),Sea,.105),.95);
            var bed=dark?Blend(Base,Hex("8593A5"),.29):Blend(Base,Hex("B8C5D7"),.54);
            var b=new LinearGradientBrush(Blend(bed,Sea,dark?.145:.105),Blend(bed,Sun,dark?.077:.045),8);
            b.GradientStops.Add(new GradientStop(Blend(bed,Sky,dark?.105:.083),.54));
            b.Freeze();Select=b;
            b=new LinearGradientBrush(ink,dark?Sky:Accent,22){Opacity=dark?.165:.20};
            b.Freeze();Rim=b;
            IconBed=B(dark?Blend(Colors.White,Sky,.23):Accent,dark?.083:.064);
            IconShade=B(Hex("242A33"),.94);
            IconPaper=B(Hex("F2F5FB"),.96);
        }
    }
    static Paint paint;
    internal static Paint Ink {
        get {
            var p=paint;
            if(p!=null&&p.Palette==Index&&p.Night==Dark&&p.Frost==Frost&&p.Duo==Duo)return p;
            return paint=new Paint(Index,Dark,Frost,Duo);
        }
    }
    public static Color Sea=>Ink.Sea;
    public static Color Sky=>Ink.Sky;
    public static Color Sun=>Ink.Sun;
    public static Color Tint=>Ink.Tint;
    public static Color Pearl=>Ink.Pearl;
    public static Color Base=>Ink.Base;
    public static Color Accent=>Ink.Accent;
    public static Brush Text=>Ink.Text;
    public static Brush Muted=>Ink.Muted;
    public static Brush Hover=>Ink.Hover;
    public static Brush Line=>Ink.Line;
    public static Brush Select=>Ink.Select;
    public static Brush RowSelection=>Ink.Row;
    public static Brush Rim=>Ink.Rim;
    // Never silently adopt settings, approvals or backups from a private build.
    internal static bool PublicFolder(string path){
      try{
        if(File.Exists(path)){
          if(new FileInfo(path).Length>2048)return false;
          using(var file=File.OpenText(path)){
            var s=file.ReadLine();return s=="publicsetup=230"||s=="publicsetup=0";
          }
        }
        var root=Path.GetDirectoryName(path);
        return !File.Exists(Path.Combine(root,"Prism.link.json"))&&
               !File.Exists(Path.Combine(root,"Prism.dock.json"))&&
               !File.Exists(Path.Combine(root,"Backup","Windhawk.origin.json"))&&
               !File.Exists(Path.Combine(root,"Backup","Windhawk.pending.json"))&&
               !File.Exists(Path.Combine(root,"Backup","Windhawk.applied.json"))&&
               !File.Exists(Path.Combine(root,"Backup","FileManager.before.txt"));
      }catch{return false;}
    }
    public static void Load(){
        try{
          if(!File.Exists(SettingsPath)||new FileInfo(SettingsPath).Length>2048)return;
          foreach(string line in File.ReadAllLines(SettingsPath)){
           var parts=line.Split('=');int v;
           if(parts.Length!=2||!int.TryParse(parts[1],out v))continue;
           switch(parts[0]){
             case "publicsetup":Configured=v==230;break;
             case "loginquiet":if(v==0||v==1)LoginQuiet=v==1;break;
             case "logindelay":if(v==0||v==5||v==10||v==30)LoginDelay=v;break;
             case "palette":Use(v);break;case "dark":Dark=v==1;break;case "motion":Motion=v==1;break;
             case "funnel":FunnelEnabled=v==1;break;
             case "desktopoutline":DesktopOutline=v==1;break;
             case "adaptive":Adaptive=v==1;break;
             case "blenddock":BlendDock=v==1;break;
             case "filesize":FileSize=Math.Max(75,Math.Min(150,(int)Math.Round(v/25d)*25));break;
             case "dockicons":DockIconSize=Math.Max(80,Math.Min(125,v));break;
             case "outeredges":OuterEdges=v>=0&&v<=2?v:0;break;
             case "dockmode":ReplaceBar=v==1;break;case "duo":Duo=v==1;break;case "dockstatus":DockStatus=v==1;break;case "battery":PowerSave=v==1;break;
             case "frost":Frost=Math.Max(0,Math.Min(v,4));break;case "radius":Radius=Math.Max(0,Math.Min(v,40));break;
             case "size":Scale=Math.Max(75,Math.Min(v,125));break;case "avoid":Avoid=Math.Max(0,Math.Min(v,3));break;
           }
          }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    // Two processes share one small preference file. The file window owns
    // only its icon scale. Never write a stale desktop snapshot back from it.
    public static void SaveFileSize()=>SaveCore(true,false);
    public static void Save()=>SaveCore(false,false);
    // Applying a preset intentionally resets file scale to its preset value.
    internal static void SavePreset()=>SaveCore(false,true);
    static void SaveCore(bool sizeOnly,bool resetScale){
        if(!CanSave)return;
        try{
         using(var gate=new System.Threading.Mutex(false,@"Local\Prism.IV.Desktop.Preferences.23")){
          bool held=false;
          try{
           try{held=gate.WaitOne(90);}catch(System.Threading.AbandonedMutexException){held=true;}
           if(!held){CanSave=false;return;}
           bool exists=File.Exists(SettingsPath);
           if(exists&&(File.GetAttributes(SettingsPath)&FileAttributes.ReparsePoint)!=0||!PublicFolder(SettingsPath)){
             CanSave=false;return;
           }
           var old=exists?File.ReadAllLines(SettingsPath):new string[0];
           if(sizeOnly){
            var lines=new System.Collections.Generic.List<string>(old);
            // A file-only launch can precede first run. Mark it as public
            // without completing setup or granting any integration permissions.
            if(!exists)lines.Add("publicsetup=0");
            lines.RemoveAll(l=>l.StartsWith("filesize=",StringComparison.Ordinal));
            lines.Add("filesize="+FileSize);
            WriteSettings(lines.ToArray());return;
           }
           if(!resetScale)foreach(var line in old)if(line.StartsWith("filesize=",StringComparison.Ordinal)&&
             int.TryParse(line.Substring(9),out int v)&&v>=75&&v<=150&&v%25==0)FileSize=v;
           WriteSettings(new[]{"publicsetup="+(Configured?230:0),"palette="+Index,"dark="+(Dark?1:0),"radius="+Radius,"frost="+Frost,"blenddock="+(BlendDock?1:0),
           "motion="+(Motion?1:0),"funnel="+(FunnelEnabled?1:0),"filesize="+FileSize,"dockicons="+DockIconSize,"outeredges="+OuterEdges,
           "duo="+(Duo?1:0),"dockstatus="+(DockStatus?1:0),"size="+Scale,"dockmode="+(ReplaceBar?1:0),"avoid="+Avoid,"battery="+(PowerSave?1:0),"desktopoutline="+(DesktopOutline?1:0),"adaptive="+(Adaptive?1:0),
           "loginquiet="+(LoginQuiet?1:0),"logindelay="+LoginDelay});
          }finally{if(held)gate.ReleaseMutex();}
         }
        }catch(IOException){CanSave=false;}catch(UnauthorizedAccessException){CanSave=false;}
    }
    static void WriteSettings(string[] lines){
        string temp=SettingsPath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
         File.WriteAllLines(temp,lines);
         if(File.Exists(SettingsPath))File.Replace(temp,SettingsPath,null);
         else File.Move(temp,SettingsPath);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
 }
}
