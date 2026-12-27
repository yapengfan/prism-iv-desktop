using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Prism {
 // Own confirmations only. Never intercept or synthesize a Windows file
 // operation, permission, credentials, elevation or conflict dialog.
 internal static class FilePrompt {
  internal static Window Create(Window owner,string title,string message,string accept=null,bool destructive=false){
   bool confirm=accept!=null;
   var window=new Window{Title=title,Width=Math.Min(452,Platform.Area.Width-24),
     WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
     ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.None,AllowsTransparency=true,
     Background=Brushes.Transparent,SizeToContent=SizeToContent.Height,FontFamily=UI.Font};
   if(owner!=null)window.Owner=owner;
   var warning=Theme.B(Theme.Hex(Theme.Dark?"ffb5ab":"982e27"));
   var cap=UI.Row(UI.Icon(destructive?"trash":confirm?"files":"link",22,destructive?warning:Theme.Text),UI.Gap(UI.T(title,17,Theme.Text,true),11));
   var body=new TextBlock{Text=message??"",Foreground=Theme.Text,FontSize=14,LineHeight=22,TextWrapping=TextWrapping.Wrap};
   var scroll=new ScrollViewer{Content=body,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
     MaxHeight=Math.Max(82,Math.Min(260,Platform.Area.Height-190))};
   var safe=UI.Label(confirm?"取消":"知道了",()=>window.DialogResult=false,88,35,!confirm);
   safe.IsCancel=true;safe.IsDefault=true;
   var actions=UI.Row(safe);actions.HorizontalAlignment=HorizontalAlignment.Right;
   if(confirm){
    var ok=destructive?UI.Btn(UI.T(accept,14,warning,true),accept,()=>window.DialogResult=true,112,35):
                       UI.Label(accept,()=>window.DialogResult=true,112,35,true);
    actions.Children.Add(UI.Gap(ok,8));
   }
   var panel=UI.Col(cap,UI.Gap(scroll,0,19),UI.Gap(actions,0,23));
   panel.Margin=new Thickness(24,23,24,19);
   window.Content=UI.Surface(new Glass("surface",Math.Min(16,Theme.Radius)),panel);
   window.Loaded+=(s,e)=>safe.Focus();
   window.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;window.DialogResult=false;}};
   return window;
  }
  public static bool Show(Window owner,string title,string message,string accept=null,bool destructive=false)=>
    owner!=null&&owner.IsVisible&&Create(owner,title,message,accept,destructive).ShowDialog()==true;
 }
}
