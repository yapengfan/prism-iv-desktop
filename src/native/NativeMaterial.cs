using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Dict=System.Collections.Generic.Dictionary<string,object>;

namespace Prism {
 // Take a complete immutable choice on the UI thread. Never consult live sliders
 // in the CLI worker or mutate the base profile shared by all future requests.
 internal static class NativeMaterial {
  static readonly CultureInfo Numbers=CultureInfo.InvariantCulture;
  internal static string Key=>Theme.Index+(Theme.Dark?"D":"L")+"/"+Theme.Radius+"/"+Theme.Frost+
    (Theme.Motion&&System.Windows.SystemParameters.ClientAreaAnimation&&!System.Windows.SystemParameters.HighContrast?"":"/still");
  static readonly Regex Movement=new Regex(@"<Grid\.Triggers>.*?</Grid\.Triggers>|<VisualStateGroup\.Transitions>.*?</VisualStateGroup\.Transitions>|<DoubleAnimation Storyboard.TargetName=""GlintShift"".*?</DoubleAnimation>",RegexOptions.CultureInvariant);
  static readonly Regex Blur=new Regex("BlurAmount=\"([0-9.]+)\"",RegexOptions.CultureInvariant);
  static readonly Regex Density=new Regex("TintOpacity=\"([0-9.]+)\"",RegexOptions.CultureInvariant);
  static readonly Regex Corners=new Regex(@"^CornerRadius=([0-9]+(?:,[0-9]+){0,3})$",RegexOptions.CultureInvariant);
  internal static Dictionary<string,Dict> Resolve(Dictionary<string,Dict> original,string[] parts){
    if(parts.Length==1)return original;
    bool still=parts.Length==4&&parts[3]=="still";
    if((parts.Length!=3&&!still)||!int.TryParse(parts[1],out int radius)||!int.TryParse(parts[2],out int frost)||
       radius<0||radius>40||frost<0||frost>4)throw new ArgumentOutOfRangeException("material");
    var result=new Dictionary<string,Dict>();
    foreach(var module in original){
      var profile=result[module.Key]=new Dict(module.Value);
      if(module.Key=="explorer-translucent-menus"){
        profile["materialsAndTint.tintOpacity"]=(int)profile["materialsAndTint.tintOpacity"]+2*frost;
        profile["cornerStyle"]=radius==0?"none":radius<=10?"small":"round";
        profile["hoverHighlight.highlightRadius"]=Math.Min(8,(radius+1)/2);
        continue;
      }
      foreach(var pair in module.Value){
        if(!(pair.Value is string v))continue;
        if(still&&v.StartsWith("Template:=<ControlTemplate ",StringComparison.Ordinal))
          v=Movement.Replace(v,"");
        if(still&&(v.StartsWith("OpacityTransition:=",StringComparison.Ordinal)||
                   v.StartsWith("BackgroundTransition:=",StringComparison.Ordinal)||
                   v.StartsWith("RenderTransform@",StringComparison.Ordinal)))v="//"+v;
        var curve=Corners.Match(v);
        if(curve.Success){
          // Preserve the zeroes at seams. Keep the pill-shaped taskbar and
          // the independent system hit-target geometry. Small rows are capped.
          int Radius(string value){
            int n=int.Parse(value,Numbers);
            if(n==0||n>16)return n;
            if(n<=10)return Math.Min(n,(radius+1)/2);
            if(n==15)return Math.Max(0,Math.Min(20,radius)-1);
            return Math.Min(n==16?20:n,radius);
          }
          v="CornerRadius="+String.Join(",",curve.Groups[1].Value.Split(',').Select(Radius));
        }else if(v.Contains("<WindhawkBlur ")||v.Contains("<AcrylicBrush ")){
          v=Blur.Replace(v,m=>"BlurAmount=\""+Math.Max(10,int.Parse(m.Groups[1].Value,Numbers)+(frost-2)*5)+"\"");
          // Keep the verified contrast floor. The compositor receives both a
          // wider blur kernel and denser pigment at the mistier settings.
          v=Density.Replace(v,m=>"TintOpacity=\""+Math.Min(.97,double.Parse(m.Groups[1].Value,Numbers)+.016*frost).ToString("0.###",Numbers)+"\"");
        }else if(v.StartsWith("PrismFrame=",StringComparison.Ordinal)){
          v=v.Replace("Opacity=\"0.84\"","Opacity=\""+(.84+frost*.025).ToString("0.###",Numbers)+"\"");
        }
        profile[pair.Key]=v;
      }
    }
    return result;
  }
 }
}
