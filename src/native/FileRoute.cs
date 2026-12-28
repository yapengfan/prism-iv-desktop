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
  internal const int Show=1,Refresh=2,Check=3,Select=4,Group=10;
  const int protocol=0x50524631;
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern uint GetFinalPathNameByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle file,StringBuilder name,uint count,uint flags);
  static string FinalImage(string path){
    using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
     var name=new StringBuilder(2048);
     uint size=GetFinalPathNameByHandleW(stream.SafeFileHandle,name,(uint)name.Capacity,0);
     return size>0&&size<name.Capacity?name.ToString():null;
    }
  }
  // A shortcut and a file association may reach one image via two junctions.
  internal static bool SameImage(uint pid){
    try{
     using(var p=Process.GetProcessById((int)pid)){
      string a=p.MainModule.FileName,b=typeof(FileRoute).Assembly.Location;
      if(String.Equals(a,b,StringComparison.OrdinalIgnoreCase))return true;
      if(!String.Equals(Path.GetFileName(a),Path.GetFileName(b),StringComparison.OrdinalIgnoreCase))return false;
      string final=FinalImage(a);
      return final!=null&&String.Equals(final,FinalImage(b),StringComparison.OrdinalIgnoreCase);
     }
    }catch{return false;}
  }
  // Only workers, or a short lived forwarding process, may wait on a peer.
  // A timeout on a live listener is NOT permission to create a duplicate.
  internal static bool? Forward(string mode,string folder,int op=0){
    IntPtr h=IntPtr.Zero;uint pid;
    do{
     h=FindWindowExW(messageOnly,h,null,title+mode);
     if(h==IntPtr.Zero)return null;
    }while(GetWindowThreadProcessId(h,out pid)==0||!SameImage(pid));
    try{
     string msg=folder??"";
     var data=new Copy{Format=new IntPtr(protocol+op),Count=msg.Length*2+2,Data=Marshal.StringToHGlobalUni(msg)};
     try{
      if(op!=Check&&op!=Refresh)AllowSetForegroundWindow(pid);
      return SendMessageTimeoutW(h,74,IntPtr.Zero,ref data,2,op==Check?90u:op==Show?1000u:1400u,out var result)!=IntPtr.Zero&&result.ToInt32()==1;
     }finally{Marshal.FreeHGlobal(data.Data);}
    }catch{return false;}
  }
  public static HwndSource Listen(string mode,Action<string> open)=>ListenCore(mode,(path,op)=>open(path),null);
  static HwndSource ListenCore(string mode,Action<string,int> open,Browser peer){
    var cfg=new HwndSourceParameters(title+mode){ParentWindow=messageOnly,WindowStyle=0,Width=1,Height=1};
    var source=new HwndSource(cfg);
    source.AddHook((IntPtr h,int m,IntPtr w,IntPtr l,ref bool handled)=>{
     if(m!=74||l==IntPtr.Zero)return IntPtr.Zero;
     handled=true;
     var d=(Copy)Marshal.PtrToStructure(l,typeof(Copy));
     long op=d.Format.ToInt64()-protocol;
     if(op<0||op>Select&&op<Group||op>Group+7||peer==null&&op!=0||
        d.Count<2||d.Count>65522||d.Count%2!=0||d.Data==IntPtr.Zero)return IntPtr.Zero;
     var s=Marshal.PtrToStringUni(d.Data,d.Count/2-1);
     if(!Location(s,out var location,out _)||source.Dispatcher.HasShutdownStarted)return IntPtr.Zero;
     if(op==Check)return peer.IsActive&&peer.IsEnabled&&location!=null&&peer.ShowsFile(location)?new IntPtr(1):IntPtr.Zero;
     if(op==Select&&(location==null||peer.Working||!peer.IsEnabled))return IntPtr.Zero;
     source.Dispatcher.BeginInvoke(new Action(()=>open(location,(int)op)));
     return new IntPtr(1);
    });
    return source;
  }
  public static int Open(string text,bool select=false,int op=0){
   string folder;
   if(select){
    if(!Location(text,out folder,out _)||folder==null||!File.Exists(folder))return 2;
    op=Select;
   }else if(!Resolve(text,out folder,out var special))return special==null?2:Native(special)?0:3;
   int ForwardResult(){
    bool? f=op==0?Forward("desktop",folder):null;
    f=f??Forward("window",folder,op);
    return !f.HasValue?-1:f.Value?0:4;
   }
   int status=ForwardResult();if(status>=0)return status;
   using(var gate=new Mutex(false,@"Local\Prism.IV.Standalone.Public23")){
    bool owned=false;
    try{
     try{owned=gate.WaitOne(3500);}catch(AbandonedMutexException){owned=true;}
     status=ForwardResult();if(status>=0)return status;
     if(!owned)return 4;
     bool publicFolder=Theme.PublicFolder(Theme.SettingsPath);
     Theme.CanSave=Theme.CanSave&&publicFolder;
     if(publicFolder)Theme.Load();
     var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
     SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
     var browser=new Browser(select?Path.GetDirectoryName(folder):folder);
     app.MainWindow=browser;
     WindowState last=WindowState.Normal;
     browser.StateChanged+=(s,e)=>{if(browser.WindowState!=WindowState.Minimized)last=browser.WindowState;};
     void Activate(){
       var from=WindowOps.ForegroundWindow;int at=Environment.TickCount;
       if(browser.WindowState==WindowState.Minimized)browser.WindowState=last;
       browser.Activate();
       FileWindowFocus.RequestFocus(new WindowInteropHelper(browser).Handle,from,at,()=>!app.Dispatcher.HasShutdownStarted);
     }
     void Receive(string path,int action){
       if(!browser.IsVisible||app.Dispatcher.HasShutdownStarted)return;
       if(action==Refresh){
        if(publicFolder&&Theme.PublicFolder(Theme.SettingsPath)){Theme.Load();browser.RefreshTheme();}
        return;
       }
       if(!browser.IsEnabled)return;
       if(action==Select){
        if(browser.Working)return;
        browser.OpenTab(Path.GetDirectoryName(path));browser.RevealFile(path);
       }else if(action!=Show)browser.OpenTab(path);
       if(action>=Group)browser.DesktopGroup(action-Group);
       Activate();
     }
     using(var listener=ListenCore("window",Receive,browser)){
       browser.SourceInitialized+=(s,e)=>FilePeer.Attach(browser,()=>last);
       browser.Show();
       if(select)browser.RevealFile(folder);
       if(op>=Group)browser.DesktopGroup(op-Group);
       Activate();
       gate.ReleaseMutex();owned=false;
       return app.Run();
     }
    }catch{
     // The executable can receive a file to select. Never start that file
     // as an Explorer command if standalone UI initialization fails.
     return !select&&(folder==null||folder==Access||folder==RecycleStore.Location||Directory.Exists(folder))&&Native(folder)?0:3;
    }
    finally{if(owned)gate.ReleaseMutex();}
   }
  }
 }
}
