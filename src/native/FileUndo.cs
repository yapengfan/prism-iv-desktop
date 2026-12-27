using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Prism {
 // One explicit, in-memory reversal for an unambiguous local rename/move.
 // Do not issue global Ctrl+Z, delete files, or assume a name still identifies
 // the previous object after a conflict dialog, reconnect or external edit.
 internal sealed class FileUndo {
  [StructLayout(LayoutKind.Sequential)]
  struct Info {
   public uint Attributes,CreatedL,CreatedH,AccessL,AccessH,WrittenL,WrittenH,Serial,LengthH,LengthL,Links,IndexH,IndexL;
   public bool Same(Info other,bool contents,bool acrossMove=false)=>Serial==other.Serial&&IndexL==other.IndexL&&IndexH==other.IndexH&&
     (IndexL!=0||IndexH!=0)&&(acrossMove||CreatedH==other.CreatedH&&CreatedL==other.CreatedL)&&
     (!contents||WrittenL==other.WrittenL&&WrittenH==other.WrittenH&&LengthL==other.LengthL&&LengthH==other.LengthH);
  }
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern SafeFileHandle CreateFileW(string name,uint access,uint sharing,IntPtr security,uint creation,uint flags,IntPtr template);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetFileInformationByHandle(SafeFileHandle file,out Info info);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetFileInformationByHandle(SafeFileHandle file,int operation,byte[] data,uint count);
  readonly Info previous,parent;
  public readonly string From,To,Verb;
  FileUndo(string before,string after,Info info,Info dir,string verb){
   From=before;To=after;previous=info;parent=dir;Verb=verb;
  }
  static SafeFileHandle Open(string path,bool revert=false)=>CreateFileW(path,revert?0x10080u:0x80u,
   revert?1u:7u,IntPtr.Zero,3,0x02200000,IntPtr.Zero);
  static Info Read(SafeFileHandle f){
   if(f.IsInvalid||!GetFileInformationByHandle(f,out var data)||(data.Attributes&0x400)!=0)
     throw new IOException("该项目已变化、正在使用或无法访问。");
   return data;
  }
  static Info Read(string p){using(var file=Open(p))return Read(file);}
  static bool Local(string path){
   if(string.IsNullOrEmpty(path)||path.StartsWith(@"\\")||!Path.IsPathRooted(path)||
      new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)return false;
   for(string dir=Path.GetDirectoryName(path);dir!=null;dir=Path.GetDirectoryName(dir))
     if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return false;
   return true;
  }
  internal static FileUndo Plan(string command,string[] files,string dest,string name){
   if(files==null||files.Length!=1||command!="rename"&&command!="move")return null;
   try{
    var from=Path.GetFullPath(files[0]);
    var to=Path.Combine(command=="rename"?Path.GetDirectoryName(from):dest,command=="rename"?name:Path.GetFileName(from));
    if(!Local(from)||!Local(to)||!String.Equals(Path.GetPathRoot(from),Path.GetPathRoot(to),StringComparison.OrdinalIgnoreCase)||
       Directory.Exists(to)||File.Exists(to))return null;
    var info=Read(from);
    if(info.Links!=1)return null;
    return new FileUndo(from,to,info,Read(Path.GetDirectoryName(from)),command=="move"?"移动":"重命名");
   }catch(Exception){return null;}
  }
  internal FileUndo Confirm(){
   // NTFS can retain creation time when a name was recently vacated.
   // Compare volume, file ID, length and last-write across the operation,
   // then pin the actual creation stamp for every later undo check.
   try{
    if(File.Exists(From)||Directory.Exists(From))return null;
    var after=Read(To);
    return previous.Same(after,true,true)&&parent.Same(Read(Path.GetDirectoryName(From)),false)
       ?new FileUndo(From,To,after,parent,Verb):null;
   }catch{return null;}
  }
  internal bool Ready(){
   try{return !File.Exists(From)&&!Directory.Exists(From)&&previous.Same(Read(To),true)&&
     parent.Same(Read(Path.GetDirectoryName(From)),false);}catch{return false;}
  }
  internal void Revert(){
   if(!Local(From)||!Local(To)||!Ready())throw new IOException("文件或原位置已经变化。未覆盖任何项目。");
   using(var file=Open(To,true)){
    if(!previous.Same(Read(file),true)||!parent.Same(Read(Path.GetDirectoryName(From)),false))
      throw new IOException("项目已变化，请手动确认。");
    // Native FILE_RENAME_INFO, ReplaceIfExists=false, RootDirectory=NULL.
    int sizeOffset=IntPtr.Size*2;
    byte[] name=Encoding.Unicode.GetBytes(From),record=new byte[sizeOffset+4+name.Length+2];
    Buffer.BlockCopy(BitConverter.GetBytes(name.Length),0,record,sizeOffset,4);
    Buffer.BlockCopy(name,0,record,sizeOffset+4,name.Length);
    if(!SetFileInformationByHandle(file,3,record,(uint)record.Length))throw new Win32Exception(Marshal.GetLastWin32Error());
   }
  }
 }
}