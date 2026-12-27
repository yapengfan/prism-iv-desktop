using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Prism {
 // Accept physical directories, Home and the Recycle Bin explicitly. Keep other
 // virtual views (e.g. portable devices) with Windows if no folder exists.
 internal static class FileRoute {
  internal const string Access="shell:HomeFolder";
  static readonly string[] Home={
    "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}","::{F874310E-B6B7-47DC-BC84-B9E6B38F5903}",
    "::{679F85CB-0220-4080-B29B-5540CC05AAB6}","MyComputerFolder","HomeFolder","QuickAccess","ThisPC"
  };
  [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHParseDisplayName(string name,IntPtr ctx,out IntPtr pidl,uint flags,out uint attrs);
  [DllImport("shell32.dll")] static extern int SHGetNameFromIDList(IntPtr id,uint type,out IntPtr name);
  // Classify argv without invoking anything. The Win32 argv parser can consume
  // a drive root's last backslash as the escape for the closing double quote.
  internal static bool Location(string text,out string folder,out string shell){
   folder=null;shell=null;
   if(text==null||text==""||text=="%1")return true;
   if(text.Length>32760||text.IndexOfAny(new[]{'\0','\r','\n'})>=0)return false;
   if(text.EndsWith("\"",StringComparison.Ordinal))text=text.Substring(0,text.Length-1)+"\\";
   if(text.IndexOf('"')>=0)return false;
   bool prefix=text.StartsWith("shell:",StringComparison.OrdinalIgnoreCase);
   var name=(prefix?text.Substring(6):text).TrimEnd('\\');
   if(Home.Contains(name,StringComparer.OrdinalIgnoreCase)){
     if(!new[]{Home[0],"MyComputerFolder","ThisPC"}.Contains(name,StringComparer.OrdinalIgnoreCase))folder=Access;
     return true;
   }
   if(String.Equals(name,"RecycleBinFolder",StringComparison.OrdinalIgnoreCase)||
      String.Equals(name,"::{645FF040-5081-101B-9F08-00AA002F954E}",StringComparison.OrdinalIgnoreCase)){
    folder=RecycleStore.Location;return true;
   }
   if(prefix||text.StartsWith("::{",StringComparison.Ordinal)){
    if(!name.StartsWith("::{",StringComparison.Ordinal)&&!prefix)return false;
    shell=text;return false;
   }
   if(text.Length>=3&&Char.IsLetter(text[0])&&text[1]==':'&&(text[2]=='\\'||text[2]=='/')||
      text.StartsWith(@"\\",StringComparison.Ordinal)&&!text.StartsWith(@"\\.\",StringComparison.Ordinal)&&!text.StartsWith(@"\\?\",StringComparison.Ordinal)){
     if(text.IndexOf(':',2)>=0||text.IndexOfAny(new[]{'|','*','?','<','>'})>=0)return false;
     try{folder=Path.GetFullPath(text);return true;}catch(PathTooLongException){folder=text;return true;}catch{return false;}
   }
   return false;
  }
  static string Physical(string shell){
   IntPtr id=IntPtr.Zero,s=IntPtr.Zero;
   try{
    if(SHParseDisplayName(shell,IntPtr.Zero,out id,0x20000000,out uint attrs)==0&&id!=IntPtr.Zero&&(attrs&0x20000000)!=0&&
       SHGetNameFromIDList(id,0x80058000,out s)==0&&s!=IntPtr.Zero)return Marshal.PtrToStringUni(s);
   }catch{}finally{if(s!=IntPtr.Zero)Marshal.FreeCoTaskMem(s);if(id!=IntPtr.Zero)Marshal.FreeCoTaskMem(id);}
   return null;
  }
  internal static bool Resolve(string text,out string folder,out string special){
   if(!Location(text,out folder,out special)){
    if(special==null)return false;
    var physical=Physical(special);
    if(physical==null||!Location(physical,out folder,out _))return false;
    special=null;
   }
   if(folder!=null&&folder.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)&&FolderLinks.TryFolder(folder,out string target))folder=target;
   if(folder!=null&&folder.EndsWith(".library-ms",StringComparison.OrdinalIgnoreCase)&&File.Exists(folder)){
    special=folder;folder=null;return false;
   }
   return true;
  }
  public static bool Native(string folder){
    if(folder==null)folder=Home[0];
    if(folder.Length==0||folder[0]=='/'||folder[0]=='-'||folder.IndexOfAny(new[]{'"','\n','\r','\0'})>=0)return false;
    try{
     var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
     var arg=folder.TrimEnd('\\');
     if(arg.Length==2&&arg[1]==':')arg+="\\";
     using(var p=Process.Start(new ProcessStartInfo(exe,arg.EndsWith("\\")?arg:"\""+arg+"\""){UseShellExecute=false}))return p!=null;
    }catch{return false;}
  }

  const string title="Prism IV Desktop 2.3 Files · ";
  static readonly IntPtr messageOnly=new IntPtr(-3);
  [StructLayout(LayoutKind.Sequential)]struct Copy{public IntPtr Format;public int Count;public IntPtr Data;}
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowExW(IntPtr parent,IntPtr after,string cls,string caption);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(uint pid);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessageTimeoutW(IntPtr h,uint msg,IntPtr w,ref Copy data,uint flags,uint ms,out IntPtr result);
  static bool Forward(string mode,string folder){
    var h=FindWindowExW(messageOnly,IntPtr.Zero,null,title+mode);
    if(h==IntPtr.Zero||GetWindowThreadProcessId(h,out uint pid)==0)return false;
    try{
     using(var p=Process.GetProcessById((int)pid))
      if(!String.Equals(p.MainModule.FileName,typeof(FileRoute).Assembly.Location,StringComparison.OrdinalIgnoreCase))return false;
     string msg=folder??"";
     var data=new Copy{Format=new IntPtr(0x50524631),Count=msg.Length*2+2,Data=Marshal.StringToHGlobalUni(msg)};
     try{
      AllowSetForegroundWindow(pid);
      return SendMessageTimeoutW(h,74,IntPtr.Zero,ref data,2,2200,out var result)!=IntPtr.Zero&&result.ToInt32()==1;
     }finally{Marshal.FreeHGlobal(data.Data);}
    }catch{return false;}
  }
  public static HwndSource Listen(string mode,Action<string> open){
    var cfg=new HwndSourceParameters(title+mode){ParentWindow=messageOnly,WindowStyle=0,Width=1,Height=1};
    var source=new HwndSource(cfg);
    source.AddHook((IntPtr h,int m,IntPtr w,IntPtr l,ref bool handled)=>{
     if(m!=74||l==IntPtr.Zero)return IntPtr.Zero;
     handled=true;
     var d=(Copy)Marshal.PtrToStructure(l,typeof(Copy));
     if(d.Format.ToInt64()!=0x50524631||d.Count<2||d.Count>65522||d.Count%2!=0||d.Data==IntPtr.Zero)return IntPtr.Zero;
     var s=Marshal.PtrToStringUni(d.Data,d.Count/2-1);
     if(!Location(s,out var location,out _)||source.Dispatcher.HasShutdownStarted)return IntPtr.Zero;
     source.Dispatcher.BeginInvoke(new Action(()=>open(location)));
     return new IntPtr(1);
    });
    return source;
  }
  public static int Open(string text,bool select=false){
   string folder;
   if(select){
    if(!Location(text,out folder,out _)||folder==null||!File.Exists(folder))return 2;
   }else if(!Resolve(text,out folder,out var special))return special==null?2:Native(special)?0:3;
   if(Forward("desktop",folder)||Forward("window",folder))return 0;
   // Launching a folder while Prism is off must not start the Dock, Windhawk
   // or the taskbar guard. Elect a single standalone window even on cold start.
   using(var gate=new Mutex(false,@"Local\Prism.IV.Standalone.Public23")){
    bool owned=false;
    try{
     try{owned=gate.WaitOne(2500);}catch(AbandonedMutexException){owned=true;}
     if(Forward("desktop",folder)||Forward("window",folder))return 0;
     Theme.CanSave=Theme.PublicFolder(Theme.SettingsPath);
     if(Theme.CanSave)Theme.Load();
     var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
     var browser=new Browser(folder);
     app.MainWindow=browser;
     WindowState last=WindowState.Normal;
     browser.StateChanged+=(s,e)=>{if(browser.WindowState!=WindowState.Minimized)last=browser.WindowState;};
     using(var listener=Listen("window",path=>{
       if(browser.WindowState==WindowState.Minimized)browser.WindowState=last;
       browser.OpenTab(path);browser.Activate();
     })){
       browser.Show();browser.Activate();
       if(owned){gate.ReleaseMutex();owned=false;}
       return app.Run();
     }
    }catch{return Native(folder)?0:3;}
    finally{if(owned)gate.ReleaseMutex();}
   }
  }
 }
}
