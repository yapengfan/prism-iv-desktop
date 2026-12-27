using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Xml;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace Prism {
 internal static class DocumentPreview {
  internal sealed class Page {
   public int Number,Count;
   public BitmapSource Image;
  }
  const int MaxBytes=32*1024*1024;
  static FileStream Read(string path)=>File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
  public static async Task<Page> Pdf(string path,int index,CancellationToken cancel){
   cancel.ThrowIfCancellationRequested();
   using(var source=Read(path)){
    if(source.Length>MaxBytes||source.Length<5)return null;
    using(var input=source.AsRandomAccessStream()){
     var document=await PdfDocument.LoadFromStreamAsync(input).AsTask(cancel).ConfigureAwait(false);
     if(index<0||index>=document.PageCount)return null;
     using(var page=document.GetPage((uint)index))
     using(var buffer=new InMemoryRandomAccessStream()){
      var size=page.Size;
      if(!(size.Width>0&&size.Height>0))return null;
      double factor=Math.Min(2.25,1680/Math.Max(size.Width,size.Height));
      var options=new PdfPageRenderOptions{
       DestinationWidth=(uint)Math.Max(1,size.Width*factor),DestinationHeight=(uint)Math.Max(1,size.Height*factor)};
      await page.RenderToStreamAsync(buffer,options).AsTask(cancel).ConfigureAwait(false);
      buffer.Seek(0);cancel.ThrowIfCancellationRequested();
      using(var stream=buffer.AsStreamForRead()){
       var picture=new BitmapImage();picture.BeginInit();picture.CacheOption=BitmapCacheOption.OnLoad;
       picture.StreamSource=stream;picture.EndInit();picture.Freeze();
       return new Page{Number=index,Count=(int)document.PageCount,Image=picture};
      }
     }
    }
   }
  }
  // Bounded, read-only plain text. Never extract archives, instantiate Office,
  // run macros, or follow any relationship, linked image, schema or external DTD.
  internal static string Contents(string path,string extension,CancellationToken cancel=default){
   cancel.ThrowIfCancellationRequested();
   using(var input=Read(path)){
    if(input.Length>MaxBytes)return null;
    using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
     if(zip.Entries.Count>10000)return null;
     cancel.ThrowIfCancellationRequested();
     if(extension==".zip"){
      var names=zip.Entries.Take(80).Select(x=>x.FullName.Replace('\r',' ').Replace('\n',' '));
      string list=String.Join("\n",names.Select(s=>s.Substring(0,Math.Min(160,s.Length))));
      return zip.Entries.Count+" 项\n\n"+list+(zip.Entries.Count>80?"\n… 仅显示前 80 项":"");
     }
     var text=new StringBuilder();
     if(extension==".docx")Text(zip,"word/document.xml",text,cancel);
     if(extension==".pptx")for(int i=1;i<=8&&text.Length<30000;i++){
       cancel.ThrowIfCancellationRequested();
       var slide="ppt/slides/slide"+i+".xml";
       if(zip.GetEntry(slide)==null)continue;
       text.AppendLine("第 "+i+" 页");Text(zip,slide,text,cancel);text.AppendLine();
     }
     if(extension==".xlsx")Sheet(zip,text,cancel);
     if(text.Length==0)return null;
     if(text.Length<=30000)return text.ToString().Trim();
     return text.ToString(0,char.IsHighSurrogate(text[29999])?29999:30000)+"\n…";
    }
   }
  }
  static void XmlPart(ZipArchive archive,string name,Action<XmlReader> handler){
   var part=archive.GetEntry(name);
   if(part==null||part.Length>2*1024*1024)return;
   var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,
      MaxCharactersInDocument=2097152,IgnoreWhitespace=true,IgnoreComments=true};
   using(var data=part.Open())using(var xml=XmlReader.Create(data,settings))handler(xml);
  }
  // Read even a very long XML text node in slices. One sentinel character
  // preserves the existing truncation marker without copying megabytes.
  static void AppendText(XmlReader reader,StringBuilder target,char[] scratch,CancellationToken cancel){
   while(target.Length<30001){
    cancel.ThrowIfCancellationRequested();
    int n=reader.ReadValueChunk(scratch,0,Math.Max(2,Math.Min(scratch.Length,30001-target.Length)));
    if(n==0)break;
    target.Append(scratch,0,n);
   }
  }
  static void Text(ZipArchive archive,string name,StringBuilder text,CancellationToken cancel){
   XmlPart(archive,name,x=>{
    bool run=false;var scratch=new char[2048];
    while(text.Length<30000&&x.Read()){
     cancel.ThrowIfCancellationRequested();
     if(x.NodeType==XmlNodeType.Element){
      if(x.LocalName=="t")run=!x.IsEmptyElement;
      if(x.LocalName=="br")text.AppendLine();
      if(x.LocalName=="tab")text.Append("    ");
     }
     if(x.NodeType==XmlNodeType.Text&&run)AppendText(x,text,scratch,cancel);
     if(x.NodeType==XmlNodeType.EndElement){
      if(x.LocalName=="p")text.AppendLine();
      if(x.LocalName=="t")run=false;
     }
    }
   });
  }
  static void Sheet(ZipArchive archive,StringBuilder text,CancellationToken cancel){
   var scratch=new char[2048];
   var shared=new List<string>();
   XmlPart(archive,"xl/sharedStrings.xml",x=>{
    var value=new StringBuilder();
    while(shared.Count<8192&&x.Read()){
     cancel.ThrowIfCancellationRequested();
     if(x.NodeType==XmlNodeType.Text)AppendText(x,value,scratch,cancel);
     if(x.NodeType==XmlNodeType.EndElement&&x.LocalName=="si"){shared.Add(value.ToString());value.Clear();}
    }
   });
   XmlPart(archive,"xl/worksheets/sheet1.xml",x=>{
    int lines=0;bool reading=false,lookup=false;
    while(lines<60&&text.Length<30000&&x.Read()){
     cancel.ThrowIfCancellationRequested();
     if(x.NodeType==XmlNodeType.Element){
      if(x.LocalName=="c")lookup=x.GetAttribute("t")=="s";
      reading=!x.IsEmptyElement&&(x.LocalName=="v"||x.LocalName=="t");
     }
     if(x.NodeType==XmlNodeType.Text&&reading){
      if(!lookup)AppendText(x,text,scratch,cancel);
      else{
       var cell=new StringBuilder();AppendText(x,cell,scratch,cancel);
       string value=cell.ToString();
       if(int.TryParse(value,out int n)&&n>=0&&n<shared.Count)value=shared[n];
       text.Append(value,0,Math.Min(30001-text.Length,value.Length));
      }
     }
     if(x.NodeType==XmlNodeType.EndElement){
      reading=false;
      if(x.LocalName=="c")text.Append("    ");
      if(x.LocalName=="row"){lines++;text.AppendLine();}
     }
    }
   });
  }
 }
}
