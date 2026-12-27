using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Prism {
 // Current user's visible Windows Startup folder is the single authority.
 // No service, scheduled task, Run key, elevation, or automatic re-enrolment.
 internal sealed class LoginShortcut {
  internal const string Name="Prism IV Desktop.lnk";
  internal const string Description="登录 Windows 后启动 Prism IV Desktop";
  internal enum State { Off, On, Disabled, Conflict, Unavailable }
  internal sealed class Snapshot {
   internal readonly State Mode;
   internal readonly LoginPlan Plan;
   internal readonly byte[] Data;
   internal Snapshot(State mode,LoginPlan plan=null,byte[] data=null){Mode=mode;Plan=plan;Data=data;}
   internal bool Writable=>Mode==State.On||Mode==State.Off;
   internal bool Same(Snapshot other)=>other!=null&&Mode==other.Mode&&
      (Data==null?other.Data==null:other.Data!=null&&Data.SequenceEqual(other.Data));
  }
  readonly string folder,exe;
  readonly Func<bool> disabled;
  internal LoginShortcut(string directory,string executable,Func<bool> blocked){
   folder=directory;exe=executable;disabled=blocked;
  }
  internal static LoginShortcut Current(){
   string directory=null;
   try{directory=Environment.GetFolderPath(Environment.SpecialFolder.Startup,Environment.SpecialFolderOption.DoNotVerify);}catch{}
   return new LoginShortcut(directory,typeof(LoginShortcut).Assembly.Location,WindowsDisabled);
  }
  internal string Entry=>Path.Combine(folder,Name);
  static bool WindowsDisabled(){
   // Read only. Windows may turn the item off in Settings/Task Manager.
   const string key=@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
   foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})
    using(var k=hive.OpenSubKey(key)){
     var value=k?.GetValue(Name);
     if(value!=null&&(!(value is byte[] data)||data.Length<1||data[0]!=2&&data[0]!=6))return true;
    }
   return false;
  }

  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern uint GetFinalPathNameByHandleW(SafeFileHandle h,StringBuilder path,uint size,uint flags);
  static string Physical(string file){
   if(!Path.IsPathRooted(file)||file.StartsWith(@"\\")||
      new DriveInfo(Path.GetPathRoot(file)).DriveType!=DriveType.Fixed)return null;
   using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
    var text=new StringBuilder(4096);
    var n=GetFinalPathNameByHandleW(f.SafeFileHandle,text,(uint)text.Capacity,0);
    return n>0&&n<text.Capacity?text.ToString():null;
   }
  }
  bool OwnedTarget(string path){
   if(string.Equals(path,exe,StringComparison.OrdinalIgnoreCase))return true;
   if(!string.Equals(Path.GetFileName(path),Path.GetFileName(exe),StringComparison.OrdinalIgnoreCase))return false;
   // A project folder can be reached via a local directory junction.
   try{var target=Physical(path);return target!=null&&string.Equals(target,Physical(exe),StringComparison.OrdinalIgnoreCase);}
   catch{return false;}
  }
  static byte[] ReadBytes(string file){
   var info=new FileInfo(file);
   if(!info.Exists)return null;
   if((info.Attributes&FileAttributes.ReparsePoint)!=0||info.Length<76||info.Length>1024*1024)
     throw new InvalidDataException();
   return File.ReadAllBytes(file);
  }
  Snapshot Inspect(string file){
   if(Directory.Exists(file))return new Snapshot(State.Conflict);
   var bytes=ReadBytes(file);
   if(bytes==null)return new Snapshot(State.Off);
   // Do not resolve, repair or execute an arbitrary shortcut. Refuse RunAs.
   if((bytes[0x15]&0x20)!=0)return new Snapshot(State.Conflict);
   var link=(ILink)new ShellObject();
   try{
    ((IPersistFile)link).Load(file,0);
    var text=new StringBuilder(32768);
    link.GetPath(text,text.Capacity,IntPtr.Zero,4);
    if(!OwnedTarget(text.ToString()))return new Snapshot(State.Conflict);
    link.GetHotkey(out var hot);
    link.GetDescription(text,text.Capacity);
    if(hot!=0||text.ToString()!=Description)return new Snapshot(State.Conflict);
    link.GetArguments(text,text.Capacity);
    var args=text.ToString();
    // The pre-2.2.3 shortcut directly started this exact executable.
    var plan=args.Length==0?new LoginPlan(0,false):LoginPlan.Parse(args.Split(' '));
    return plan!=null?new Snapshot(State.On,plan,bytes):new Snapshot(State.Conflict);
   }finally{Marshal.ReleaseComObject(link);}
  }
  internal Snapshot Read(){
   try{
    if(string.IsNullOrEmpty(folder)||!Path.IsPathRooted(folder)||!Directory.Exists(folder))
     return new Snapshot(State.Unavailable);
    var found=Inspect(Entry);
    if(found.Writable&&disabled())return new Snapshot(State.Disabled,found.Plan,found.Data);
    return found;
   }catch{return new Snapshot(State.Unavailable);}
  }

  // Restore only an entry still owned by this directory. A disabled entry
  // can be removed without writing the Windows startup approval flags.
  internal bool RemoveOwned(Snapshot prior){
   var now=Read();
   if(!now.Same(prior))throw new IOException("登录项在操作期间已更改，请重试。");
   if(now.Mode==State.Unavailable)throw new IOException("无法读取启动目录。");
   if(now.Mode==State.Conflict||now.Data==null)return false;
   if(now.Mode==State.On)Save(now,null);
   else if(now.Mode==State.Disabled&&now.Plan!=null){
    if(!now.Same(Read()))throw new IOException("登录项已变化。");
    File.Delete(Entry);
    if(File.Exists(Entry))throw new IOException("登录项未移除。");
   }
   return true;
  }

  // Never touch an unknown or externally modified entry. Write to a sibling
  // outside Startup, read back the exact plan, then atomically publish it.
  internal Snapshot Save(Snapshot observed,LoginPlan next){
   if(observed==null||!observed.Writable||!observed.Same(Read()))throw new IOException("启动项已变化，请重新确认。");
   if(next==null){
    if(observed.Mode==State.On)File.Delete(Entry);
   }else if(observed.Plan?.Arguments!=next.Arguments||observed.Mode!=State.On){
    if(!File.Exists(exe))throw new FileNotFoundException();
    var parent=Directory.GetParent(folder);
    if(parent==null)throw new DirectoryNotFoundException();
    string stage=Path.Combine(parent.FullName,"Prism-IV-"+Guid.NewGuid().ToString("N")+".lnk");
    try{
     var link=(ILink)new ShellObject();
     try{
      link.SetPath(exe);link.SetWorkingDirectory(Path.GetDirectoryName(exe));
      link.SetDescription(Description);link.SetArguments(next.Arguments);
      link.SetIconLocation(exe,0);link.SetShowCmd(1);
      ((IPersistFile)link).Save(stage,true);
     }finally{Marshal.ReleaseComObject(link);}
     if(Inspect(stage).Plan?.Arguments!=next.Arguments||!observed.Same(Read()))
       throw new IOException("启动项已变化，请重新确认。");
     if(observed.Mode==State.Off)File.Move(stage,Entry);
     else File.Replace(stage,Entry,null);
    }finally{if(File.Exists(stage))File.Delete(stage);}
   }
   var result=Read();
   if(!result.Writable||result.Plan?.Arguments!=next?.Arguments)
    throw new IOException("未能确认登录设置。");
   return result;
  }

  [ComImport,Guid("00021401-0000-0000-C000-000000000046")]class ShellObject {}
  [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface ILink {
   void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int capacity,IntPtr findData,uint flags);
   void GetIDList(out IntPtr list);
   void SetIDList(IntPtr list);
   void GetDescription([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int capacity);
   void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
   void GetWorkingDirectory([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int capacity);
   void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string text);
   void GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int capacity);
   void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string text);
   void GetHotkey(out short value);
   void SetHotkey(short value);
   void GetShowCmd(out int value);
   void SetShowCmd(int value);
   void GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int capacity,out int index);
   void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string file,int index);
   void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string file,int reserved);
   void Resolve(IntPtr owner,uint flags);
   void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
  }
 }
}
