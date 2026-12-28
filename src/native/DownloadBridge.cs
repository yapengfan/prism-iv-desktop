using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
namespace Prism {
 // Some browsers bypass folder verbs for "Show in folder". Only consider
 // a newly created, single-tab Explorer view immediately after a browser.
 // Don't subscribe to clipboard, keyboard events or Explorer navigation.
 internal sealed class DownloadBridge {
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowExW(IntPtr h,IntPtr prev,string kind,string name);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassNameW(IntPtr h,StringBuilder name,int n);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref InputStamp stamp);
  [DllImport("user32.dll")]static extern bool PostMessageW(IntPtr h,int msg,IntPtr w,IntPtr l);
  [StructLayout(LayoutKind.Sequential)]struct InputStamp{internal uint Size,Time;}
  static uint Stamp(){var info=new InputStamp{Size=8};return GetLastInputInfo(ref info)?info.Time:0;}
  static string Kind(IntPtr h){var s=new StringBuilder(100);GetClassNameW(h,s,100);return s.ToString();}
  static string ProcessName(IntPtr h){
   return GetWindowThreadProcessId(h,out var pid)!=0?DockArt.ProcessBaseName(pid).ToLowerInvariant():"";
  }
  internal static bool BrowserName(string app){
   switch(app){
    case "msedge":case "chrome":case "firefox":case "brave":case "vivaldi":case "opera":case "arc":return true;
    default:return false;
   }
  }
  static bool SingleTab(IntPtr h){
   var first=FindWindowExW(h,IntPtr.Zero,"ShellTabWindowClass",null);
   return first!=IntPtr.Zero&&FindWindowExW(h,first,"ShellTabWindowClass",null)==IntPtr.Zero;
  }
  static HashSet<IntPtr> Existing(){
   var known=new HashSet<IntPtr>();var h=IntPtr.Zero;
   while((h=FindWindowExW(IntPtr.Zero,h,"CabinetWClass",null))!=IntPtr.Zero){
    if(!known.Add(h)||known.Count>96)return null;
   }
   return known;
  }
  internal static bool LocalSelection(string path,string folder){
   try{
    return !String.IsNullOrWhiteSpace(path)&&!String.IsNullOrEmpty(folder)&&path.Length>=4&&path[1]==':'&&path[2]=='\\'&&
      String.Equals(Path.GetDirectoryName(path)?.TrimEnd('\\'),folder.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)&&
      !path.EndsWith(".crdownload",StringComparison.OrdinalIgnoreCase)&&!path.EndsWith(".part",StringComparison.OrdinalIgnoreCase)&&
      FileRoute.Location(path,out var full,out _)&&full==path&&new DriveInfo(path.Substring(0,3)).DriveType==DriveType.Fixed;
   }catch{return false;}
  }
  static string Selected(IntPtr h){
   object app=null,views=null;
   try{
    app=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
    views=ShellDispatch.Read(app,"Windows");
    int n=Math.Min(64,Convert.ToInt32(ShellDispatch.Read(views,"Count")));
    for(int i=0;i<n;i++){
     object v=null,doc=null,list=null,item=null,dir=null,self=null;
     try{
      v=ShellDispatch.Read(views,"Item",i);
      if(Convert.ToInt64(ShellDispatch.Read(v,"HWND"))!=h.ToInt64())continue;
      doc=ShellDispatch.Read(v,"Document");list=ShellDispatch.Read(doc,"SelectedItems");
      if(Convert.ToInt32(ShellDispatch.Read(list,"Count"))!=1)return null;
      item=ShellDispatch.Read(list,"Item",0);
      if(!Convert.ToBoolean(ShellDispatch.Read(item,"IsFileSystem")))return null;
      var selected=Convert.ToString(ShellDispatch.Read(item,"Path"));
      dir=ShellDispatch.Read(doc,"Folder");self=ShellDispatch.Read(dir,"Self");
      if(LocalSelection(selected,Convert.ToString(ShellDispatch.Read(self,"Path")))&&File.Exists(selected))return selected;
     }catch(Exception){}finally{
      ShellDispatch.Release(self);ShellDispatch.Release(dir);ShellDispatch.Release(item);
      ShellDispatch.Release(list);ShellDispatch.Release(doc);ShellDispatch.Release(v);
     }
    }
   }catch{}finally{ShellDispatch.Release(views);ShellDispatch.Release(app);}
   return null;
  }
  HashSet<IntPtr> known;
  IntPtr prior;
  bool probing;
  int revision;
  long verifiedAt;
  readonly Stopwatch age=Stopwatch.StartNew();
  public void Clear(){known=null;prior=IntPtr.Zero;revision++;}
  public async void Observe(IntPtr h,Func<string,Task<bool>> show){
   long now=age.ElapsedMilliseconds;
   if(h==prior){
    // A browser can keep focus for hours. Do not treat pre-existing or
    // background Explorer windows from that interval as newly opened.
    if(known!=null&&now-verifiedAt>=650){known=Existing();verifiedAt=now;}
    return;
   }
   int version=++revision;
   var previous=known;known=null;prior=h;
   if(h==IntPtr.Zero||Platform.Own(h)||Platform.Desktop(h))return;
   string kind=Kind(h);
   if(kind!="CabinetWClass"){
    if((kind.StartsWith("Chrome_WidgetWin")||kind=="MozillaWindowClass"||kind=="ApplicationFrameWindow")&&BrowserName(ProcessName(h)))
      {known=Existing();verifiedAt=now;}
    return;
   }
   if(previous==null||now-verifiedAt>1100||previous.Contains(h)||probing||ProcessName(h)!="explorer"||!SingleTab(h)||!FolderDefault.Active)return;
   uint stamp=Stamp();if(stamp==0)return;
   var thread=GetWindowThreadProcessId(h,out var pid);if(thread==0)return;
   var timer=Stopwatch.StartNew();
   bool Fresh()=>version==revision&&timer.ElapsedMilliseconds<1800&&Stamp()==stamp&&
      GetWindowThreadProcessId(h,out var current)==thread&&current==pid&&SingleTab(h);
   probing=true;
   try{
    string path=null;
    for(int i=0;i<4&&path==null;i++){
     await Task.Delay(110);
     if(!Fresh()||WindowOps.Foreground!=h)return;
     path=await ShellDispatch.Sta(()=>Selected(h));
    }
    if(path==null||!Fresh()||WindowOps.Foreground!=h)return;
    if(!await show(path))return;
    // Only retire Explorer after the peer twice confirms this exact file in
    // its active window. Any timeout, input, or navigation leaves it intact.
    Task<bool> Confirm()=>Task.Run(()=>FileRoute.Forward("window",path,FileRoute.Check)==true);
    bool ready=false;
    for(int i=0;i<12&&timer.ElapsedMilliseconds<1650;i++){
     if(Stamp()!=stamp)return;
     if(await Confirm()){ready=true;break;}
     await Task.Delay(45);
    }
    if(!ready||timer.ElapsedMilliseconds>=1800||Stamp()!=stamp||!SingleTab(h))return;
    if(await ShellDispatch.Sta(()=>Selected(h))!=path||!await Confirm()||Stamp()!=stamp||
       timer.ElapsedMilliseconds>=1800||!SingleTab(h)||GetWindowThreadProcessId(h,out var owner)!=thread||owner!=pid||
       Kind(h)!="CabinetWClass")return;
    PostMessageW(h,0x10,IntPtr.Zero,IntPtr.Zero);
   }catch(Exception){/* Explorer remains the fallback. */}finally{probing=false;}
  }
 }
}