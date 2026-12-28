using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using Forms=System.Windows.Forms;

namespace Prism {
 // A workspace contains only app identifiers and fractions of monitor work
 // areas. No document titles, paths, command lines, or preview content.
 internal sealed class LayoutSlot {
  public string Key {get;set;}
  public string Model {get;set;}
  public string Monitor {get;set;}
  public int Index {get;set;}
  public int Count {get;set;}
  public bool Maximized {get;set;}
  public double X {get;set;}
  public double Y {get;set;}
  public double W {get;set;}
  public double H {get;set;}
  internal bool IsValid=>!String.IsNullOrWhiteSpace(Key)&&Key.Length<=256&&
   Model!=null&&Model.Length<=256&&Monitor!=null&&Monitor.Length<=128&&
   Index>=0&&Index<Count&&Count<=1024&&X>=0&&Y>=0&&W>0&&H>0&&X+W<=1.000001&&Y+H<=1.000001;
  internal bool Matches(TaskItem task)=>String.Equals(task.Key,Key,StringComparison.OrdinalIgnoreCase)&&
   String.Equals(task.ModelId??"",Model,StringComparison.OrdinalIgnoreCase);
  internal Rectangle Bounds(Rectangle area){
    int l=(int)Math.Round(area.Width*X),t=(int)Math.Round(area.Height*Y);
    return Rectangle.FromLTRB(area.Left+l,area.Top+t,
      area.Left+(int)Math.Round(area.Width*(X+W)),area.Top+(int)Math.Round(area.Height*(Y+H)));
  }
  internal bool Measure(Rectangle bounds,Rectangle area){
   if(area.Width<1||area.Height<1||bounds.Width<1||bounds.Height<1)return false;
   W=Math.Min(1,(double)bounds.Width/area.Width);H=Math.Min(1,(double)bounds.Height/area.Height);
   X=Math.Min(1-W,Math.Max(0,(double)(bounds.Left-area.Left)/area.Width));
   Y=Math.Min(1-H,Math.Max(0,(double)(bounds.Top-area.Top)/area.Height));
   return true;
  }
  internal static Rectangle Work(Forms.Screen screen){
   if(Theme.Edge&&screen.Primary){
    var rect=EdgeWorkArea.Current();
    if(!rect.IsEmpty)return rect;
   }
   return screen.WorkingArea;
  }
  internal static Rectangle Tile(Rectangle area,int n,int i){
   if(n<2||n>6||i<0||i>=n||area.Width<=0||area.Height<=0)return Rectangle.Empty;
   // Distribute the extra cell to the first row, no unused half tile.
   bool portrait=area.Height>area.Width;
   int rows=n<3?1:2,first=(n+rows-1)/rows;
   int row=i<first?0:1,col=row==0?i:i-first,cols=row==0?first:n-first;
   if(portrait){
    return Rectangle.FromLTRB(area.X+area.Width*row/rows,area.Y+area.Height*col/cols,
       area.X+area.Width*(row+1)/rows,area.Y+area.Height*(col+1)/cols);
   }
   return Rectangle.FromLTRB(area.X+area.Width*col/cols,area.Y+area.Height*row/rows,
       area.X+area.Width*(col+1)/cols,area.Y+area.Height*(row+1)/rows);
  }
  internal static bool IsSplit(string verb){
   switch(verb){
    case "left":case "right":case "left-up":case "left-down":case "right-up":case "right-down":return true;
    default:return false;
   }
  }
  internal static Rectangle Split(Rectangle a,string verb){
    if(!IsSplit(verb))return Rectangle.Empty;
    bool left=verb.StartsWith("left",StringComparison.Ordinal);
    int x=a.Left+a.Width/2,y=a.Top+a.Height/2;
    return Rectangle.FromLTRB(left?a.Left:x,verb.EndsWith("-down",StringComparison.Ordinal)?y:a.Top,
      left?x:a.Right,verb.EndsWith("-up",StringComparison.Ordinal)?y:a.Bottom);
  }
 }
 internal sealed class SavedDesk {
  public string Id {get;set;}
  public LayoutSlot[] Slots {get;set;}
  internal bool Valid=>Guid.TryParseExact(Id,"N",out _)&&Slots!=null&&Slots.Length>=2&&Slots.Length<=6&&Slots.All(t=>t!=null&&t.IsValid);
  internal string Title=>String.Join("  ·  ",Slots.GroupBy(t=>t.Key).Select(g=>
   Name(g.Key)+(g.Count()>1?" × "+g.Count():"")));
  static string Name(string k){
   switch(k){
    case "@files":return "Prism 文件";case "explorer":return "资源管理器";case "notepad":return "记事本";
    case "msedge":return "Edge";case "chrome":return "Chrome";case "code":return "VS Code";
    case "winword":return "Word";case "powerpnt":return "PowerPoint";case "excel":return "Excel";
    default:return String.IsNullOrEmpty(k)?"":Char.ToUpperInvariant(k[0])+k.Substring(1);
   }
  }
  // Never guess when a saved app has gained/lost windows since capture.
  // Within the same session, prefer the exact live handle and owner.
  internal List<TaskItem> Resolve(IList<TaskItem> live,List<TaskItem> remembered){
   var targets=new List<TaskItem>();
   for(int i=0;i<Slots.Length;i++){
    var spec=Slots[i];
    var subset=live.Where(spec.Matches).OrderBy(t=>t.Handle.ToInt64()).ToList();
    TaskItem match=null;
    if(remembered!=null&&remembered.Count==Slots.Length){
     var old=remembered[i];
     match=subset.FirstOrDefault(t=>t.Handle==old.Handle&&t.Pid==old.Pid&&t.OwnerThread==old.OwnerThread&&t.WindowClass==old.WindowClass);
    }
    if(match==null&&subset.Count==spec.Count)match=subset[spec.Index];
    if(match==null||targets.Any(t=>t.Handle==match.Handle))return null;
    targets.Add(match);
   }
   return targets;
  }
 }
 internal sealed class WorkspaceStore {
  internal string FileName=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Prism.workspaces.json");
  internal readonly Dictionary<string,List<TaskItem>> Remembered=new Dictionary<string,List<TaskItem>>();
  internal List<SavedDesk> Load(){
    if(!File.Exists(FileName))return new List<SavedDesk>();
    if(new FileInfo(FileName).Length>131072)throw new InvalidDataException();
    var saved=JsonDisk.Read<List<SavedDesk>>(FileName);
    if(saved==null||saved.Count>8||saved.Any(d=>d==null||!d.Valid)||saved.Select(d=>d.Id).Distinct().Count()!=saved.Count)throw new InvalidDataException();
    return saved;
  }
  internal string Add(List<TaskItem> group,List<TaskItem> all){
    var current=Load();
    if(current.Count>=8)return "工作区已满，请先移除一个已保存的布局";
    if(group.Count<2||group.Count>6||group.Select(t=>t.Handle).Distinct().Count()!=group.Count)return "需要选择 2 至 6 个窗口";
    var saved=new SavedDesk{Id=Guid.NewGuid().ToString("N"),Slots=new LayoutSlot[group.Count]};
    for(int i=0;i<group.Count;i++){
     var item=group[i];
     var screen=Forms.Screen.FromHandle(item.Handle);
     var slot=new LayoutSlot{Key=item.Key,Model=item.ModelId??"",Monitor=screen.DeviceName};
     var matching=all.Where(slot.Matches).OrderBy(t=>t.Handle.ToInt64()).ToList();
     slot.Index=matching.FindIndex(t=>t.Handle==item.Handle);slot.Count=matching.Count;
     if(!WindowOps.ReadFrame(item,out Rectangle frame,out bool max)||!slot.Measure(frame,LayoutSlot.Work(screen))||!slot.IsValid)
       return "请先还原最小化的窗口，并确认所选窗口都可调整大小";
     slot.Maximized=max;saved.Slots[i]=slot;
    }
    current.Insert(0,saved);JsonDisk.Put(FileName,current);
    Remembered[saved.Id]=group.ToList();
    return null;
  }
  internal void Forget(string id){
   var list=Load();
   if(list.RemoveAll(d=>d.Id==id)>0){JsonDisk.Put(FileName,list);Remembered.Remove(id);}
  }
 }
 internal static partial class WindowOps {
  static RECT VisibleFrame(IntPtr h,RECT outer){
    if(DwmGetWindowAttribute(h,9,out RECT frame,16)==0&&frame.Width>0&&frame.Height>0&&
      Math.Abs(frame.Left-outer.Left)<=48&&Math.Abs(frame.Top-outer.Top)<=48&&
      Math.Abs(frame.Right-outer.Right)<=48&&Math.Abs(frame.Bottom-outer.Bottom)<=48)return frame;
    return outer;
  }
  internal static bool AllowLayout(TaskItem item){
    if(item==null||item.Handle==IntPtr.Zero)return false;
    var h=item.Handle;
    if(item.Key=="@files"&&item.Pid==Self){
     if(GetWindowThreadProcessId(h,out uint p)==0||p!=Self)return false;
    }else if(!Same(item)||(GetWindowLongW(h,GWL_STYLE)&WS_THICKFRAME)==0)return false;
    return IsWindowEnabled(h)&&IsWindowVisible(h)&&!Cloaked(h);
  }
  internal static bool ReadFrame(TaskItem item,out Rectangle bounds,out bool max){
   bounds=Rectangle.Empty;max=false;
   if(!AllowLayout(item)||IsIconic(item.Handle)||!GetWindowRect(item.Handle,out RECT r))return false;
   var actual=VisibleFrame(item.Handle,r);
   max=IsZoomed(item.Handle);
   bounds=Rectangle.FromLTRB(actual.Left,actual.Top,actual.Right,actual.Bottom);
   return true;
  }
  internal static int StartLayout()=>Interlocked.Increment(ref layoutRequest);
  internal static bool Place(TaskItem t,Rectangle r,bool maximize,int request){
   return request==Volatile.Read(ref layoutRequest)&&Same(t)&&AllowLayout(t)&&r.Width>=120&&r.Height>=96&&
      Arrange(t,"workspace",true,r,maximize);
  }
 }
}
