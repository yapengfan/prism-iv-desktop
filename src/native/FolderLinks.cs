using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Prism {
 // Only classify shortcuts. Never invoke Resolve, Save, a shell verb or the target.
 internal static class FolderLinks {
  const int Capacity=32768;
  const string BinId="::{645FF040-5081-101B-9F08-00AA002F954E}";
  static readonly string Explorer=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
  static extern uint GetDriveTypeW(string path);
  [DllImport("shell32.dll")] static extern int SHGetSpecialFolderLocation(IntPtr owner,int folder,out IntPtr id);
  [DllImport("shell32.dll")] static extern bool ILIsEqual(IntPtr a,IntPtr b);
  [ComImport,Guid("00021401-0000-0000-C000-000000000046")]class ShellLinkObject {}
  [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface ILink {
   [PreserveSig]int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int count,IntPtr data,int flags);
   [PreserveSig]int GetIDList(out IntPtr id);
   void SetIDList();void GetDescription();void SetDescription();
   void GetWorkingDirectory();void SetWorkingDirectory();
   [PreserveSig]int GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder args,int count);
  }
  static bool Eq(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
  static bool Bin(string s)=>Eq(s,BinId)||Eq(s,"shell:"+BinId)||Eq(s,"shell:RecycleBinFolder");
  static bool Bin(ILink link){
   // Compare exact PIDLs rather than asking the shell to bind arbitrary namespaces.
   IntPtr target=IntPtr.Zero,bin=IntPtr.Zero;
   try{
    return link.GetIDList(out target)==0&&target!=IntPtr.Zero&&
     SHGetSpecialFolderLocation(IntPtr.Zero,10,out bin)==0&&bin!=IntPtr.Zero&&ILIsEqual(target,bin);
   }finally{
    if(target!=IntPtr.Zero)Marshal.FreeCoTaskMem(target);
    if(bin!=IntPtr.Zero)Marshal.FreeCoTaskMem(bin);
   }
  }
  static bool Local(string raw,bool directory,out string path){
   path=null;
   if(string.IsNullOrWhiteSpace(raw)||raw.Length<3||raw[1]!=':'||raw[2]!='\\'||
      !char.IsLetter(raw[0])||raw.IndexOf(':',2)>=0||raw.IndexOfAny(new[]{'"','/','*','?','|','<','>','\r','\n','\0'})>=0)return false;
   if(GetDriveTypeW(raw.Substring(0,3))!=3)return false;
   string full=Path.GetFullPath(raw);
   if(full.Length>3)full=full.TrimEnd('\\');
   // Refuse offline, recall-on-access and reparse points before descending.
   const FileAttributes avoid=FileAttributes.ReparsePoint|FileAttributes.Offline|(FileAttributes)0x440000;
   for(int i=3;i<=full.Length;i++){
    if(i!=full.Length&&full[i]!='\\')continue;
    var attrs=File.GetAttributes(full.Substring(0,i));
    if((attrs&avoid)!=0||((attrs&FileAttributes.Directory)!=0)!=(i!=full.Length||directory))return false;
   }
   path=full;
   return true;
  }
  internal static bool Destination(string target,string arguments,out string path){
   path=null;
   if(string.IsNullOrEmpty(target)||arguments==null)return false;
   string arg=arguments.Trim();
   if(arg.Length==0&&Bin(target)){path=RecycleStore.Location;return true;}
   if(!Eq(target,Explorer))return arg.Length==0&&Local(target,true,out path);
   if(!Local(target,false,out _))return false;
   if(arg.Length==0)return true; // merge the plain Explorer pin into @files
   // Only a single, literal folder argument is meaningful here. Never reinterpret
   // /select, /root, /e, shell commands, application IDs or compound arguments.
   if(arg.Length>1&&arg[0]=='"'&&arg[arg.Length-1]=='"')arg=arg.Substring(1,arg.Length-2);
   if(Bin(arg)){path=RecycleStore.Location;return true;}
   if(FileRoute.Location(arg,out var view,out _)&&view==FileRoute.Access){path=view;return true;}
   return arg.IndexOf(',')<0&&Local(arg,true,out path);
  }
  public static bool TryFolder(string link,out string path){
   path=null;
   if(string.IsNullOrEmpty(link)||!link.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))return false;
   ILink shortcut=null;
   try{
    if(!Local(link,false,out string file)||!Eq(Path.GetExtension(file),".lnk"))return false;
    shortcut=(ILink)new ShellLinkObject();
    ((IPersistFile)shortcut).Load(file,0);
    var args=new StringBuilder(Capacity);
    if(shortcut.GetArguments(args,args.Capacity)!=0||args.Length>=Capacity-1)return false;
    var target=new StringBuilder(Capacity);
    int hr=shortcut.GetPath(target,target.Capacity,IntPtr.Zero,4); // SLGP_RAWPATH
    if(hr!=0||target.Length==0){
     if(args.Length!=0||!Bin(shortcut))return false;
     path=RecycleStore.Location;return true;
    }
    if(target.Length>=Capacity-1)return false;
    return Destination(Environment.ExpandEnvironmentVariables(target.ToString()),args.ToString(),out path);
   }catch{return false;}
   finally{if(shortcut!=null)Marshal.ReleaseComObject(shortcut);}
  }
 }
}
