using System;
using System.IO;
using System.Windows.Media;
using System.Globalization;

namespace Prism {
 internal static class Theme {
    public static int Index=0, Radius=16, Frost=2, Scale=100, Avoid=0;
    public static bool Dark=true, Duo=false, Motion=true, DockStatus=true, PowerSave=true, ReplaceBar=true;
    public static bool WinE=false,Adaptive=true,DesktopOutline=true;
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
    static Color[] c,f;
    static Theme(){Use(0);}
    public static void Use(int index){
        Index=Math.Max(0,Math.Min(Art.Palettes.Length-1,index));
        var p=Art.Palettes[Index];
        Dark=p[2]=="night";
        c=Array.ConvertAll(p[3].Split(' '),Hex);f=Array.ConvertAll(p[4].Split(' '),Hex);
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
    public static Color Sea=>Index<5?f[0]:Blend(c[2],f[1],.50);
    public static Color Sky=>Index<5?f[1]:Blend(f[1],c[1],.36);
    public static Color Sun=>Index<5?f[2]:Blend(c[1],f[2],.55);
    public static Color Tint=>Index<5?f[3]:Blend(f[2],Colors.White,.6);
    public static Color Pearl=>c[0];
    public static Color Base=>Dark?c[3]:c[0];
    public static Color Accent=>Dark?Blend(Sea,Colors.White,.54):Blend(c[2],c[3],.68);
    // The same immutable paint is shared by visible labels and selections.
    // Keep only the active palette; replacement is automatic on day/night changes.
    sealed class Paint {
        public readonly int Palette=Index;
        public readonly bool Night=Dark;
        public readonly Brush Text=B(Hex(Dark?"f5f6fb":"161b24")), Muted=B(Hex(Dark?"bec5d1":"475163"));
        public readonly Brush Hover=B(Dark?Colors.White:Hex("202438"),Dark?.120:.075);
        public readonly Brush Line=B(Dark?Colors.White:Hex("292b3e"),Dark?.13:.15);
        public readonly Brush Row=B(Dark?Blend(Hex("343e50"),Sea,.20):Blend(Hex("d6e7f2"),Sea,.15),.92);
        public readonly Brush Select,Rim;
        public Paint(){
            Color backdrop=Blend(Base,Dark?Hex("778793"):Colors.White,Dark?.28:.65);
            var b=new LinearGradientBrush(Blend(backdrop,Sea,Dark?.25:.26),Blend(backdrop,Sun,Dark?.27:.27),9);
            b.GradientStops.Add(new GradientStop(Blend(backdrop,Dark?Colors.White:Sky,Dark?.115:.23),.53));
            b.Freeze();Select=b;
            b=new LinearGradientBrush(Colors.White,Dark?Sun:Sea,15){Opacity=Dark?.28:.56};
            b.Freeze();Rim=b;
        }
    }
    static Paint paint;
    static Paint Ink=>paint!=null&&paint.Palette==Index&&paint.Night==Dark?paint:(paint=new Paint());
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
             case "adaptive":Adaptive=v==1;break;case "wine":WinE=v==1;break;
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
    public static void Save(){
        if(!CanSave)return;
        try{
          string temp=SettingsPath+"."+Guid.NewGuid().ToString("N")+".tmp";
          try{
           File.WriteAllLines(temp,new[]{"publicsetup="+(Configured?230:0),"palette="+Index,"dark="+(Dark?1:0),"radius="+Radius,"frost="+Frost,"blenddock="+(BlendDock?1:0),
           "motion="+(Motion?1:0),"funnel="+(FunnelEnabled?1:0),"filesize="+FileSize,"dockicons="+DockIconSize,"outeredges="+OuterEdges,
           "duo="+(Duo?1:0),"dockstatus="+(DockStatus?1:0),"size="+Scale,"dockmode="+(ReplaceBar?1:0),"avoid="+Avoid,"battery="+(PowerSave?1:0),"desktopoutline="+(DesktopOutline?1:0),"adaptive="+(Adaptive?1:0),"wine="+(WinE?1:0),
           "loginquiet="+(LoginQuiet?1:0),"logindelay="+LoginDelay});
           if(File.Exists(SettingsPath))File.Replace(temp,SettingsPath,null);
           else File.Move(temp,SettingsPath);
          }finally{if(File.Exists(temp))File.Delete(temp);}
        }catch(IOException){CanSave=false;}catch(UnauthorizedAccessException){CanSave=false;}
    }
 }
}
