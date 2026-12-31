// Standalone entry points are tested on an invisible desktop. Close only sheets
// in the test process. No shortcuts, user associations or live shell ownership.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Prism {
 internal static partial class LiveSmoke {
  [DllImport("user32.dll")]static extern bool PostMessageW(IntPtr h,uint message,IntPtr w,IntPtr l);
  internal static void InspectSheet(string exe,string args,string title,int exit){
   var name="PrismQA"+Guid.NewGuid().ToString("N");
   var desk=CreateDesktopW(name,null,IntPtr.Zero,0,0xC7,IntPtr.Zero);
   if(desk==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
   Child child=default;
   try{
    var si=new Startup{Size=Marshal.SizeOf(typeof(Startup)),Desktop=name};
    var cmd=new StringBuilder("\""+exe+"\" "+args);
    if(!CreateProcessW(exe,cmd,IntPtr.Zero,IntPtr.Zero,false,0x08000000,
       IntPtr.Zero,Path.GetDirectoryName(exe),ref si,out child))
     throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),"CreateProcess");
    var clock=Stopwatch.StartNew();
    int shown=0;bool closed=false;
    string unexpected=null;
    while(clock.ElapsedMilliseconds<11000&&WaitForSingleObject(child.Process,50)==258){
     EnumDesktopWindows(desk,(h,unused)=>{
      if(GetWindowThreadProcessId(h,out uint pid)==0||pid!=child.Pid||!IsWindowVisible(h))return true;
      var text=new StringBuilder(128);
      if(GetWindowTextW(h,text,text.Capacity)<=0)return true;
      if(text.ToString()!=title){unexpected=text.ToString();return true;}
      if(!closed&&++shown>=6)closed=PostMessageW(h,0x0010,IntPtr.Zero,IntPtr.Zero);
      return true;
     },IntPtr.Zero);
     if(unexpected!=null)throw new Exception("Unexpected window "+unexpected);
    }
    if(WaitForSingleObject(child.Process,0)==258)throw new Exception("Sheet timeout "+args);
    if(!GetExitCodeProcess(child.Process,out uint rc)||rc!=exit)throw new Exception("Exit "+rc+" for "+args);
    if((title!=null)!=closed)throw new Exception("Unexpected sheet lifetime "+args);
    Console.WriteLine("PASS packaged executable {0} ({1}, exit {2})",args==""?"manual":args,title??"no UI",rc);
   }finally{
    if(child.Process!=IntPtr.Zero){
     if(WaitForSingleObject(child.Process,0)==258){
      PostThreadMessageW(child.Tid,0x12,IntPtr.Zero,IntPtr.Zero);
      if(WaitForSingleObject(child.Process,2000)==258){
       TerminateProcess(child.Process,86);WaitForSingleObject(child.Process,2500);
      }
     }
     CloseHandle(child.Process);CloseHandle(child.Thread);
    }
    CloseDesktop(desk);
   }
  }
 }
 internal static class PackageTest {
  // The packager has already compared every entry with its local build
  // input. Still enforce the exact file list before opening anything.
  static int Archive(string file){
   const string root="Prism-IV-Desktop-v2.3.5";
   string[] names={"Prism.exe","使用说明.txt","RECOVERY.md","PRIVACY.md","THIRD_PARTY_NOTICES.md","LICENSE"};
   string stage=Path.Combine(Path.GetTempPath(),"Prism 解压 (x64) "+Guid.NewGuid().ToString("N"));
   if(Directory.Exists(stage)||File.Exists(stage))return 2;
   string folder=Path.Combine(stage,root);
   Directory.CreateDirectory(folder);
   try{
    using(var input=File.OpenRead(file))
    using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
     if(zip.Entries.Count!=names.Length)throw new InvalidDataException("release file count");
     foreach(string name in names){
      var entry=zip.Entries.Single(e=>e.FullName==root+"/"+name);
      using(var read=entry.Open())
      using(var write=File.Open(Path.Combine(folder,name),FileMode.CreateNew,FileAccess.Write))read.CopyTo(write);
     }
    }
    var exe=Path.Combine(folder,names[0]);
    LiveSmoke.InspectSheet(exe,"--preview","Prism IV Desktop · 预览",0);
    LiveSmoke.InspectSheet(exe,"--restore","Prism IV Desktop · 恢复 Windows",3);
    if(LiveSmoke.Main(new[]{exe,"--smoke"})!=0)throw new Exception("Dock from archive");
    LiveSmoke.InspectSheet(exe,"--files-default",null,2);
    if(LiveSmoke.TestFiles(exe,"--files-show")!=0)throw new Exception("File-only startup from archive");
    if(LiveSmoke.TestFiles(exe)!=0)throw new Exception("File manager from archive");
    if(Directory.GetFileSystemEntries(folder).Length!=names.Length||
       names.Any(n=>!File.Exists(Path.Combine(folder,n))))throw new Exception("startup changed portable directory");
    Console.WriteLine("PASS extracted ZIP, preview, cancelled recovery and single Dock");
    return 0;
   }catch(Exception e){Console.Error.WriteLine(e);return 1;}
   finally{
    foreach(var name in names)File.Delete(Path.Combine(folder,name));
    Directory.Delete(folder,false);Directory.Delete(stage,false);
   }
  }
  public static int Main(string[] args){
   if(args.Length==2&&args[0]=="--archive")return Archive(args[1]);
   if(args.Length!=1||Path.GetFileName(args[0])!="Prism.exe"||!File.Exists(args[0]))return 2;
   var dir=Path.Combine(Path.GetTempPath(),"Prism 测试 "+Guid.NewGuid().ToString("N"));
   var exe=Path.Combine(dir,"Prism.exe");
   var ini=Path.Combine(dir,"Prism.ini");
   const string title="Prism IV Desktop · 预览";
   const string original="palette=3\r\ndockmode=1";
   Directory.CreateDirectory(dir);
   try{
    File.Copy(args[0],exe,false);
    LiveSmoke.InspectSheet(exe,"--preview",title,0);
    LiveSmoke.InspectSheet(exe,"--restore","Prism IV Desktop · 恢复 Windows",3);
    LiveSmoke.InspectSheet(exe,"",title,0);
    LiveSmoke.InspectSheet(exe,"--login --delay=0 --silent",null,0);
    LiveSmoke.InspectSheet(exe,"--login --delay=7 --silent",null,2);
    if(Directory.GetFileSystemEntries(dir).Length!=1)throw new Exception("No settings expected before consent");
    File.WriteAllText(ini,original);
    LiveSmoke.InspectSheet(exe,"",title,0);
    if(Directory.GetFileSystemEntries(dir).Length!=2||File.ReadAllText(ini)!=original)
      throw new Exception("Legacy data changed");
    foreach(string previous in new[]{"publicsetup=230\r\npalette=6\r\nradius=32\r\ndockmode=0",
     "publicsetup=230\r\npalette=2\r\ndockmode=1\r\navoid=3\r\nwine=1\r\nlogindelay=10",
     "publicsetup=0\r\npalette=8\r\ndockmode=0"}){
     File.WriteAllText(ini,previous);
     LiveSmoke.InspectSheet(exe,"--preview",title,0);
     LiveSmoke.InspectSheet(exe,"--restore","Prism IV Desktop · 恢复 Windows",3);
     if(previous.StartsWith("publicsetup=0"))LiveSmoke.InspectSheet(exe,"--login --delay=0 --silent",null,0);
     if(File.ReadAllText(ini)!=previous||Directory.GetFileSystemEntries(dir).Length!=2)throw new Exception("upgrade mutated settings");
    }
    File.Delete(ini);
    Console.WriteLine("PASS previous public and recovered preferences unchanged during preview and cancellation");
    Console.WriteLine("PASS isolated Unicode path, no writes on preview, cancel, unconfigured login or legacy launch");
    return 0;
   }catch(Exception e){Console.Error.WriteLine(e);return 1;}
   finally{
    if(File.Exists(ini)&&File.ReadAllText(ini)==original)File.Delete(ini);
    if(File.Exists(exe))File.Delete(exe);
    if(Directory.GetFileSystemEntries(dir).Length==0)Directory.Delete(dir);
   }
  }
 }
}
