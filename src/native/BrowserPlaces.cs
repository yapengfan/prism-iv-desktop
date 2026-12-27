using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Prism {
 internal sealed partial class Browser {
  bool InAccess=>current==FileRoute.Access;
  bool DirectoryView=>current!=null&&!InAccess&&!InBin;
  bool DesktopView=>String.Equals(current,quick[0].Location,StringComparison.OrdinalIgnoreCase)&&DirectoryView;
  readonly List<string> favorites=new List<string>(),visited=new List<string>();
  static readonly string placesFile=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Prism.places.json");
  static readonly string[] groupNames={"全部","文件夹","文档","图片","音视频","应用","压缩包","其他"};
  static readonly string[] groupIcons={"grid","folder","papers","camera","music","overview","archive","more"};
  static int GroupFor(Entry item){
   if(item.Folder)return 1;
   switch(Path.GetExtension(item.Name).ToLowerInvariant()){
    case ".pdf":case ".doc":case ".docx":case ".txt":case ".md":case ".xls":case ".xlsx":case ".csv":
    case ".ppt":case ".pptx":case ".rtf":case ".odt":case ".ods":case ".wps":return 2;
    case ".jpg":case ".jpeg":case ".png":case ".bmp":case ".gif":case ".webp":case ".heic":case ".tif":
    case ".tiff":case ".psd":case ".svg":case ".avif":return 3;
    case ".mov":case ".avi":case ".mp4":case ".mkv":case ".wmv":case ".webm":case ".flv":
    case ".mp3":case ".wav":case ".flac":case ".m4a":case ".ogg":case ".aac":return 4;
    case ".lnk":case ".exe":case ".url":case ".msi":case ".msix":return 5;
    case ".zip":case ".rar":case ".7z":case ".tgz":case ".gz":case ".tar":case ".bz2":return 6;
    default:return 7;
   }
  }
  internal void DesktopGroup(int group){
   if(group<0||group>=groupNames.Length||String.IsNullOrEmpty(quick[0].Location))return;
   if(!DesktopView)NavigateTo(quick[0].Location);
   if(!DesktopView)return;
   tab.Group=group;tab.Offset=0;ClearSelection();UpdateBar();Populate();
  }
  bool CanBookmark(string path)=>!String.IsNullOrEmpty(path)&&path!=RecycleStore.Location&&path!=FileRoute.Access;
  bool IsFavorite(string path)=>favorites.Contains(path,StringComparer.OrdinalIgnoreCase);
  void LoadFavorites(){
   if(!Theme.CanSave)return;
   try{
    if(!File.Exists(placesFile))return;
    if(new FileInfo(placesFile).Length>131072){placesReadFailed=true;return;}
    var saved=JsonDisk.Read<string[]>(placesFile);
    if(saved==null||saved.Length>24){placesReadFailed=true;return;}
    foreach(var text in saved){
     if(FileRoute.Location(text,out string path,out _)&&CanBookmark(path)&&!IsFavorite(path))
        favorites.Add(path);
    }
   }catch(Exception){placesReadFailed=true;}
  }
  bool placesReadFailed;
  void Bookmark(string path){
   if(!CanBookmark(path))return;
   if(placesReadFailed){status.Text="收藏配置无法读取，已保留原件";return;}
   var copy=new List<string>(favorites);
   if(IsFavorite(path))copy.RemoveAll(s=>String.Equals(s,path,StringComparison.OrdinalIgnoreCase));
   else{
    if(copy.Count>=24){status.Text="最多可添加 24 个收藏位置";return;}
    copy.Add(path);
   }
   try{if(Theme.CanSave)JsonDisk.Put(placesFile,copy);}
   catch(Exception){status.Text="无法保存个人收藏";return;}
   favorites.Clear();favorites.AddRange(copy);
   if(InAccess)Reload();else rail.Child=Sidebar(narrow);
  }
  void RecordFolder(string path){
   if(!CanBookmark(path))return;
   visited.RemoveAll(s=>String.Equals(s,path,StringComparison.OrdinalIgnoreCase));
   visited.Insert(0,path);if(visited.Count>12)visited.RemoveAt(12);
  }
  List<Entry> AccessItems(){
   var set=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   var result=new List<Entry>();
   foreach(string path in favorites.Concat(quick.Select(p=>p.Location)).Concat(visited))
     if(CanBookmark(path)&&set.Add(path))result.Add(Place(Heading(path),IsFavorite(path)?"pin":
        quick.FirstOrDefault(x=>x.Location==path)?.Icon??"folder",path));
   return result;
  }
  FrameworkElement AccessPage(double width){
   var rootPanel=UI.Col();rootPanel.Width=width;rootPanel.HorizontalAlignment=HorizontalAlignment.Left;
   void Section(string title,List<Entry> entries,bool groups=false){
    if(entries.Count==0)return;
    var titleRow=Columns(-1,85);
    At(titleRow,UI.Gap(Label(title,15,false,true),9));
    if(title=="最近访问")At(titleRow,UI.Label("清空记录",()=>{visited.Clear();Reload();},83,31),1);
    rootPanel.Children.Add(UI.Gap(titleRow,0,rootPanel.Children.Count==0?0:18,0,8));
    int n=Math.Max(1,Math.Min(groups?7:4,(int)(width/(groups?102:190))));
    var cells=new UniformGrid{Columns=n};rootPanel.Children.Add(cells);
    foreach(var e in entries){
     int group=groups?Array.IndexOf(groupNames,e.Name):0;
     var row=Columns(42,-1);
     At(row,UI.Icon(e.Icon,groups?19:23,Theme.Text));
     At(row,UI.Gap(Label(e.Name,14),0,0,7),1);
     if(!groups&&title=="最近访问"){
      var item=UI.Col(Label(e.Name,14),UI.Gap(Label(e.Location,12,true),0,2));
      item.VerticalAlignment=VerticalAlignment.Center;
      row.Children.RemoveAt(1);At(row,UI.Gap(item,0,0,9),1);
     }
     var b=UI.Btn(row,groups?"桌面 · "+e.Name:e.Name,()=>{
      if(groups)DesktopGroup(group);
      else if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control))OpenTab(e.Location);
      else NavigateTo(e.Location);
     },double.NaN,title=="最近访问"?58:44,8);
     b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
     b.ToolTip=groups?"只筛选桌面上的"+e.Name+"，不移动文件":e.Location;
     if(!groups){
      b.PreviewMouseRightButtonUp+=(s,args)=>{args.Handled=true;FolderMenu(b,e.Location);};
      b.PreviewMouseUp+=(s,args)=>{if(args.ChangedButton==MouseButton.Middle){args.Handled=true;OpenTab(e.Location);}};
      BindDestination(b,e.Location);
     }
     cells.Children.Add(b);
    }
   }
   Section("个人收藏",contents.Where(e=>IsFavorite(e.Location)).ToList());
   Section("常用位置",contents.Where(e=>!IsFavorite(e.Location)&&quick.Any(q=>q.Location==e.Location)).ToList());
   if(!String.IsNullOrEmpty(quick[0].Location))
    Section("桌面分类",Enumerable.Range(1,7).Select(i=>Place(groupNames[i],groupIcons[i],null)).ToList(),true);
   Section("最近访问",visited.Where(x=>!IsFavorite(x)&&!quick.Any(q=>q.Location==x)).Take(8)
     .Select(path=>Place(Heading(path),"folder",path)).ToList());
   return rootPanel;
  }
 }
}
