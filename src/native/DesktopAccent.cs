using System;
using System.Runtime.InteropServices;
namespace Prism {
 // The original Explorer list view remains responsible for labels, marquee
 // hit testing, positions and file operations. Only the selection style bit and its
 // selection outline are borrowed for the lifetime of the taskbar lease.
 internal sealed class DesktopAccent {
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowExW(IntPtr parent,IntPtr after,string cls,string name);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
  [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
  [DllImport("user32.dll")]static extern IntPtr SendMessageTimeoutW(IntPtr h,int msg,IntPtr w,IntPtr l,uint flags,uint time,out IntPtr result);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool SetPropW(IntPtr h,string key,IntPtr data);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetPropW(IntPtr h,string key);
  const string Name="Prism.Outline.22";
  const int ReadStyle=0x1037,WriteStyle=0x1036,ReadColor=0x10b0,WriteColor=0x10b1;
  internal const int Mask=0x8000;
  readonly Func<uint,IntPtr> find;
  public DesktopAccent():this(FindList){}
  internal DesktopAccent(Func<uint,IntPtr> lookup){find=lookup;}
  IntPtr current;
  uint owner;
  int style,original,applied;
  bool contested,changed;
  public static int ColorValue(){
   if(!Theme.DesktopOutline||System.Windows.SystemParameters.HighContrast)return 0;
   var color=Theme.Blend(Theme.Sea,Theme.Tint,.50);
   return 1+(color.R|(color.G<<8)|(color.B<<16));
  }
  public static void Publish(IntPtr h,int color){if(h!=IntPtr.Zero)SetPropW(h,Name,new IntPtr(color));}
  static bool Owned(IntPtr h,uint pid)=>h!=IntPtr.Zero&&GetWindowThreadProcessId(h,out var p)!=0&&pid==p;
  internal static IntPtr FindList(uint pid){
   var shell=GetShellWindow();
   if(!Owned(shell,pid))return IntPtr.Zero;
   IntPtr worker=IntPtr.Zero;
   for(int i=0;i<32;i++){
    var parent=i==0?shell:(worker=FindWindowExW(IntPtr.Zero,worker,"WorkerW",null));
    if(parent==IntPtr.Zero)break;
    var view=FindWindowExW(parent,IntPtr.Zero,"SHELLDLL_DefView",null);
    if(!Owned(view,pid))continue;
    var list=FindWindowExW(view,IntPtr.Zero,"SysListView32","FolderView");
    if(Owned(list,pid))return list;
   }
   return IntPtr.Zero;
  }
  static bool Send(IntPtr h,int msg,int w,int l,out int value){
   var ok=SendMessageTimeoutW(h,msg,new IntPtr(w),new IntPtr(l),3,45,out var result)!=IntPtr.Zero;
   value=unchecked((int)result.ToInt64());return ok;
  }
  public void Check(uint shell,int main,IntPtr source){
   if(!Owned(source,(uint)main)){Release();return;}
   long encoded=GetPropW(source,Name).ToInt64();
   if(encoded<1||encoded>0x1000000){Release();return;}
   int rgb=(int)encoded-1;
   if(current!=IntPtr.Zero&&(!Owned(current,owner)||owner!=shell))Release();
   if(contested)return;
   if(current!=IntPtr.Zero&&applied==rgb)return;
   IntPtr list=find(shell);
   if(list==IntPtr.Zero||!Send(list,ReadStyle,0,0,out int state)||!Send(list,ReadColor,0,0,out int color))return;
   if(current!=list){
    Release();owner=shell;current=list;style=state&Mask;original=applied=color;
   }else if(color!=applied||(state&Mask)!=Mask){contested=true;return;}
   changed=true;
   if(!Send(list,WriteColor,0,rgb,out _)||!Send(list,ReadColor,0,0,out int result)||result!=rgb){
    applied=rgb;Release();contested=true;return;
   }
   applied=rgb;
   if(!Send(list,WriteStyle,Mask,Mask,out _)||!Send(list,ReadStyle,0,0,out int check)||(check&Mask)!=Mask){
    Release();contested=true;
   }
  }
  public void Release(){
   if(changed&&Owned(current,owner)&&find(owner)==current){
    if(Send(current,ReadStyle,0,0,out int state)&&(state&Mask)==Mask)Send(current,WriteStyle,Mask,style,out _);
    if(Send(current,ReadColor,0,0,out int color)&&color==applied)Send(current,WriteColor,0,original,out _);
   }
   current=IntPtr.Zero;changed=contested=false;
  }
 }
}