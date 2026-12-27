using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
namespace Prism {
 // Windows remains the source of taskbar pins. The optional overlay contains
 // only Prism order, hidden pin identities and explicitly kept applications.
 internal sealed class DockOrder {
  public sealed class Saved {
   public List<string> Order {get;set;}=new List<string>();
   public List<string> Hidden {get;set;}=new List<string>();
   public List<App> Local {get;set;}=new List<App>();
   public bool Follow {get;set;}=true;
   public bool Recent {get;set;}
  }
  public sealed class App {
   public string Target {get;set;}
   public string Title {get;set;}
   public string ProcessKey {get;set;}
   public TaskPin Resolve(){
    try{
     if(String.IsNullOrWhiteSpace(Target)||String.IsNullOrWhiteSpace(ProcessKey)||Target.Length>1000||
        ProcessKey.Length>150||Target.Any(Char.IsControl)||ProcessKey.Any(Char.IsControl))return null;
     string model=null;
     if(Regex.IsMatch(Target,@"^[A-Za-z0-9._-]+![A-Za-z0-9._-]+$"))model=Target;
     else {
      // Only a local .exe. Reject relative, device, alternate stream, UNC,
      // argument-bearing or different-process entries in a modified file.
      if(!Regex.IsMatch(Target,@"^[a-zA-Z]:\\[^:""<>|?*]+\.exe$",RegexOptions.IgnoreCase)||
         Path.GetFullPath(Target)!=Target||new DriveInfo(Target.Substring(0,3)).DriveType!=DriveType.Fixed||
         !String.Equals(Path.GetFileNameWithoutExtension(Target),ProcessKey,StringComparison.OrdinalIgnoreCase))return null;
     }
     var name=String.IsNullOrWhiteSpace(Title)||Title.Length>100||Title.Any(Char.IsControl)?ProcessKey:Title;
     return new TaskPin{Key="@local:"+Target.ToLowerInvariant(),Title=name,Target=Target,
        AppId=model,ProcessKey=ProcessKey.ToLowerInvariant(),Local=true,Glyph=Shelf.Glyph(ProcessKey)};
    }catch(Exception){return null;}
   }
  }
  static App Record(TaskPin pin)=>new App{Title=pin.Title,Target=pin.Target,ProcessKey=pin.ProcessKey};
  internal static TaskPin FromWindow(TaskItem t){
   if(t==null||t.Key=="@files"||t.Key=="explorer"||t.Key=="systemsettings"||t.Key=="applicationframehost"||
      !WindowOps.Same(t))return null;
   var app=new App{ProcessKey=t.Key,Title=t.App,Target=String.IsNullOrEmpty(t.ModelId)?
        DockArt.ProcessFile(t.AppPid==0?t.Pid:t.AppPid):t.ModelId};
   var pin=app.Resolve();
   return WindowOps.Same(t)?pin:null;
  }
  readonly string path;
  Saved state=new Saved();
  bool invalid;
  readonly List<TaskPin> recent=new List<TaskPin>();
  List<TaskPin> native=new List<TaskPin>();
  List<TaskPin> local=new List<TaskPin>();
  public bool Follow=>state.Follow;
  public bool ShowRecent=>state.Recent;
  public bool Customized=>state.Order.Count+state.Local.Count+state.Hidden.Count>0;
  public DockOrder(string folder){
   if(folder==null)return;
   path=Path.Combine(folder,"Prism.dock.json");
   try{
    if(!File.Exists(path))return;
    if(new FileInfo(path).Length>262144)throw new InvalidDataException();
    var data=JsonDisk.Read<Saved>(path);
    if(data==null||data.Order==null||data.Hidden==null||data.Local==null||
      data.Hidden.Count+data.Order.Count>512||data.Local.Count>64)throw new InvalidDataException();
    state=data;local=data.Local.Select(a=>a?.Resolve()).Where(x=>x!=null).ToList();
   }catch(Exception){invalid=true;}
  }
  bool Commit(Saved next){
   if(invalid||next.Local.Count>64||next.Order.Count+next.Hidden.Count>512)return false;
   try{
    if(path!=null)JsonDisk.Put(path,next);
    state=next;local=next.Local.Select(a=>a?.Resolve()).Where(x=>x!=null).ToList();
    if(!next.Recent)recent.Clear();
    return true;
   }catch(Exception){return false;}
  }
  Saved Edit()=>new Saved{Order=new List<string>(state.Order),Hidden=new List<string>(state.Hidden),
      Local=local.Select(Record).ToList(),Recent=state.Recent,Follow=false};
  public void ReadPins(List<TaskPin> pins){native=new List<TaskPin>(pins);}
  internal static bool Equivalent(TaskPin a,TaskPin b){
   if(a.Key==b.Key)return true;
   if(a.AppId!=null&&b.AppId!=null)return String.Equals(a.AppId,b.AppId,StringComparison.OrdinalIgnoreCase);
   return !String.IsNullOrEmpty(a.ProcessKey)&&a.ProcessKey==b.ProcessKey&&!a.FolderPin&&!b.FolderPin;
  }
  public List<TaskPin> Pins(){
   if(Follow)return new List<TaskPin>(native);
   var result=native.Where(p=>!state.Hidden.Contains(p.Key)).ToList();
   foreach(var p in local)if(!result.Any(x=>Equivalent(x,p)))result.Add(p);
   return result.OrderBy(p=>{int i=state.Order.IndexOf(p.Key);return i<0?int.MaxValue:i;}).ToList();
  }
  public bool Arrange(string key,int to){
   var pins=Pins();int from=pins.FindIndex(p=>p.Key==key);
   if(from<0||to<0||to>=pins.Count)return false;
   if(from==to)return true;
   var p=pins[from];pins.RemoveAt(from);pins.Insert(to,p);
   var next=Edit();
   if(Follow){next.Local.Clear();next.Hidden.Clear();}
   next.Order=pins.Select(x=>x.Key).ToList();return Commit(next);
  }
  public bool Change(TaskPin pin,bool add){
   if(pin==null)return false;
   var next=Edit();
   if(Follow){next.Local.Clear();next.Hidden.Clear();next.Order.Clear();}
   // Several shortcuts can start the same executable (for example separate
   // profiles). A Remove request must affect only the clicked shortcut.
   var found=native.FirstOrDefault(p=>p.Key==pin.Key);
   if(found==null&&add)found=native.FirstOrDefault(p=>Equivalent(p,pin));
   next.Local.RemoveAll(a=>a.Resolve() is TaskPin p&&Equivalent(p,pin));
   next.Order.Remove(pin.Key);
   if(found!=null){
    next.Hidden.Remove(found.Key);
    if(!add)next.Hidden.Add(found.Key);
   }else if(add){
    if(!pin.Local||Record(pin).Resolve()==null)return false;
    next.Local.Add(Record(pin));
   }
   return Commit(next);
  }
  public bool FollowWindows(bool enable){var next=Edit();next.Follow=enable;return Commit(next);}
  public bool ToggleRecent(){var next=Edit();next.Follow=Follow;next.Recent=!state.Recent;return Commit(next);}
  public void Remember(TaskPin pin){
   if(pin==null||!state.Recent)return;
   recent.RemoveAll(p=>Equivalent(p,pin));recent.Insert(0,pin);
   if(recent.Count>8)recent.RemoveAt(8);
  }
  public IEnumerable<TaskPin> Recent(List<TaskPin> pins,List<TaskItem> tasks,int limit)=>
   recent.Where(p=>!tasks.Any(p.Matches)&&!pins.Any(x=>Equivalent(x,p))).Take(Math.Min(3,Math.Max(0,limit)));
 }
}
