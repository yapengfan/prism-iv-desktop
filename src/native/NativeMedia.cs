using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Prism {
 // A file thumbnail belongs to Windows. Don't route it through the Dock's
 // trim, tile, theme or mask logic. No document is opened by the UI thread.
 internal static class NativeMedia {
  static readonly HashSet<string> extensions=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
   ".jpg",".jpeg",".jpe",".jfif",".png",".apng",".gif",".bmp",".dib",".svg",".tif",".tiff",
   ".avif",".heif",".heic",".hif",".webp",".jxl",".psd",".ico",".dng",".nef",".arw",".cr2",".cr3",
   ".raf",".rw2",".orf",".raw",".wdp",".jxr",".mp4",".m4v",".avi",".mov",".mkv",".wmv",".webm",
   ".mpg",".mpeg",".mpv",".mpe",".m2v",".mts",".m2ts",".3gp",".3g2",".asf",".flv",".vob",
   ".ogv",".divx",".rm",".rmvb",".f4v",".qt",".mxf"
  };
  internal static bool IsMedia(string path){
   if(string.IsNullOrEmpty(path))return false;
   try{return extensions.Contains(Path.GetExtension(path));}catch(ArgumentException){return false;}
  }
  internal static bool IsExtension(string key)=>extensions.Contains(key);
 }

 internal static partial class DockArt {
  // Same local-only path policy as icon extraction, with junctions excluded
  // as well. Let the installed Windows provider choose and cache the frame.
  internal static BitmapSource NativeThumbnail(string path){
   if(!Local(path,false))return null;
   const int side=160;
   const uint thumbnailOnly=8;
   Guid iid=typeof(IFactory).GUID;
   IFactory source=null;IntPtr hb=IntPtr.Zero;
   try{
    if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out source)<0||source==null)return null;
    if(source.GetImage(new PixelSize{width=side,height=side},thumbnailOnly,out hb)<0||hb==IntPtr.Zero)return null;
    if(GetObjectW(hb,Marshal.SizeOf(typeof(Bitmap)),out var b)==0||b.width<1||b.height<1||
       b.width>side||b.height>side)return null;
    var result=Imaging.CreateBitmapSourceFromHBitmap(hb,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
    result.Freeze();return result;
   }finally{
    if(hb!=IntPtr.Zero)DeleteObject(hb);
    if(source!=null)Marshal.ReleaseComObject(source);
   }
  }
 }
}
