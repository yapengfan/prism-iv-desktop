using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
namespace Prism {
 internal sealed class ShellLink {
   public sealed class Prefs {
      public string Root {get;set;}
      public bool Auto {get;set;}
      public bool Restored {get;set;}
   }
   readonly string folder,config;
   readonly bool test;
   readonly DispatcherTimer debounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(280)};
   Prefs prefs;
   Windhawk engine;
   public Action AfterWork;
   public event Action Changed;
   public int Mode {get;private set;}
   public string Status {get;private set;}="等待连接";
   public string Detail {get;private set;}="连接后，配色、明暗、窗口圆角和玻璃浓度会同步到支持的面板。首次写入前会备份。";
   public bool Configured=>!string.IsNullOrEmpty(prefs.Root);
   public bool Enabled=>!test&&prefs.Auto&&Configured;
   internal bool NeedsRecovery=>!test&&(Enabled||File.Exists(engine.Applied)||File.Exists(engine.Journal)||CanRestore&&!prefs.Restored);
   internal string RecoveryNote=>!NeedsRecovery?"未接管或已经还原":Configured&&CanRestore?"将覆盖此后对六个模组的更改":"需要原便携目录和首次备份";
   public bool CanRestore=>!test&&File.Exists(engine.Backup);
   public bool Busy=>running||debounce.IsEnabled;
   bool running,restore,saveIntent,approved;
   string pending,last;
   string Current=>NativeMaterial.Key;
   internal ShellLink(bool isolated,string location=null){
     test=isolated;
     folder=location??AppDomain.CurrentDomain.BaseDirectory;
     config=Path.Combine(folder,"Prism.link.json");
     if(!test&&File.Exists(config))try{prefs=JsonDisk.Read<Prefs>(config);}catch{}
     if(prefs==null||!LocalRoot(prefs.Root))prefs=new Prefs();
     try{engine=new Windhawk(prefs.Root,folder);}
     catch{prefs=new Prefs();engine=new Windhawk(null,folder);}
     if(!test&&!prefs.Auto){
       if(File.Exists(engine.Journal))Set(4,"上次同步中断","请检查 Windhawk 目录和备份，再尝试还原。");
       else if(!Configured)Set(0,"未连接","可选功能。选择 Windhawk 2.0 Beta 1 便携版目录后，再确认同步。");
       else if(prefs.Restored)Paused();
       else Set(3,"已选择目录","核对下方范围，选择同步后才会备份并启用六个模组。");
     }
     debounce.Tick+=(o,e)=>{debounce.Stop();Drain();};
   }
   void Set(int mode,string title,string note){Mode=mode;Status=title;Detail=note;Changed?.Invoke();}
   void Paused(){
      if(prefs.Restored)Set(6,"已还原","首次备份中的设置和启用状态已恢复。联动已暂停。");
      else Set(3,"已暂停","Windows 保持当前外观。恢复联动后将应用 Prism 中选定的配色。");
   }
   static bool LocalRoot(string path){
      if(string.IsNullOrWhiteSpace(path)||path.Length<3||path[1]!=':'||path[2]!=Path.DirectorySeparatorChar)return false;
      try{return new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Fixed;}
      catch{return false;}
   }
   internal bool CanKeep=>NeedsRecovery&&!File.Exists(engine.Journal);
   internal void StopAndKeep(){
      if(Busy||!CanKeep)throw new InvalidOperationException("联动状态已更改，请重新检查。");
      if(!SavePause())throw new IOException("无法暂停系统联动。");
      Paused();
   }
   internal async Task Recover(){
      if(Busy||test)throw new InvalidOperationException("请等待同步完成。");
      if(!NeedsRecovery)return;
      if(!SavePause())throw new IOException("无法暂停系统联动。");
      if(!Configured||!CanRestore)throw new IOException("请在系统联动中检查原便携目录与备份。");
      running=true;
      try{
         string key=Current;
         await Task.Run(()=>engine.Sync(key,true));
         prefs.Restored=true;
         if(!Save())throw new IOException("已还原，请检查本地文件夹写权限。");
         Paused();
      }finally{running=false;}
   }
   public void Start(){if(Enabled)Queue(true);}
   public void Enable(){if(test||Busy)return;if(!Configured){Locate();return;}approved=Mode==7;saveIntent=true;Queue(true);}
   public void PaletteChanged(){if(!test&&!restore&&Mode!=7&&(Enabled||saveIntent)&&Current!=last)Queue(false);}
   void Queue(bool now){
     pending=last=Current;
     Set(1,"正在同步 · "+Art.Palettes[Theme.Index][0],"正在检查并更新六个模组。连续切换时以最后一次选择为准。");
     debounce.Stop();
     if(now)Drain();else debounce.Start();
   }
   bool Save(){
      try{
        var file=new FileInfo(config);
        if(file.Exists&&file.Length<=4096&&File.ReadAllText(config,JsonDisk.Utf8)==JsonDisk.Json().Serialize(prefs))return true;
        JsonDisk.Put(config,prefs);return true;
      }
      catch{Set(4,"无法保存联动状态","请确认 Prism 所在文件夹可以写入。");return false;}
   }
   public void Pause(){
      if(test||Busy)return;
      if(SavePause())Paused();
   }
   bool SavePause(){
      bool auto=prefs.Auto,restored=prefs.Restored;
      prefs.Auto=false;prefs.Restored=false;saveIntent=false;
      if(Save())return true;
      prefs.Auto=auto;prefs.Restored=restored;
      Changed?.Invoke();
      return false;
   }
   public void Restore(){
      if(!CanRestore||Busy||!SavePause())return;
      restore=true;saveIntent=false;pending=Current;
      Set(1,"正在还原","正在恢复首次备份中的设置与模组启用状态。");Drain();
   }
   public void Locate(){
      if(test||Busy)return;
      using(var d=new Forms.FolderBrowserDialog{Description="选择含 windhawk-cli.exe 的 Windhawk 2.0 便携版目录",ShowNewFolderButton=false}){
         if(d.ShowDialog()!=Forms.DialogResult.OK)return;
         try{
           if(!LocalRoot(d.SelectedPath))throw new InvalidOperationException("请选择本机固定磁盘上的目录。");
           var next=new Windhawk(d.SelectedPath,folder);next.Check();
           if((CanRestore||File.Exists(engine.Journal))&&!string.Equals(next.Root,
                JsonDisk.Read<ShellSnapshot>(CanRestore?engine.Backup:engine.Journal).DirectoryPath,StringComparison.OrdinalIgnoreCase))
             throw new InvalidOperationException("首次备份已绑定当前安装。要使用其他目录，请将新版 Prism 解压到单独的文件夹。");
           if(Configured&&string.Equals(next.Root,engine.Root,StringComparison.OrdinalIgnoreCase)&&Enabled){
              Set(2,"已连接","当前正在使用所选的便携版目录。");return;
           }
           var old=prefs;
           prefs=new Prefs{Root=next.Root,Restored=old.Restored};
           if(!Save()){prefs=old;return;}
           engine=next;Set(3,"目录已验证","选择“开始同步”后会备份并启用六个模组。原有外观可通过“还原备份”恢复。");
         }catch(Exception e){Set(5,"无法连接",e.Message);}
      }
   }
   async void Drain(){
      if(running||test||pending==null)return;
      running=true;
      try{
        while(pending!=null){
           string key=pending;pending=null;
           bool revert=restore;
           try{
              bool manual=approved;approved=false;
              await Task.Run(()=>engine.Sync(key,revert,manual));
              if(!revert&&pending==key&&key==Current)pending=null;
              prefs.Auto=!revert;prefs.Restored=revert;
              saveIntent=false;
              if(!Save()){pending=null;break;}
              if(revert)Paused();
              else if(key!=Current&&pending==null)pending=last=Current;
              else if(key==Current&&pending==null)
                 Set(2,"已同步 · "+Art.Palettes[Theme.Index][0],"已读回 6 个模组的配置。已打开的部分系统面板需要重新打开才能显示新配色。");
           }catch(ShellConflict e){
              pending=null;saveIntent=false;last=null;
              Set(7,"检测到单独修改",e.Message);
           }catch(Exception e){
              if(pending==null){
                saveIntent=false;last=null;
                Set(e is FileNotFoundException?5:4,e is FileNotFoundException?"尚未就绪":"同步失败",e.Message);
              }
           }finally{restore=false;}
           if(pending!=null){debounce.Stop();await Task.Delay(260);}
        }
      }finally{
        running=false;
        if(pending==null)debounce.Stop();
        var done=AfterWork;AfterWork=null;if(done!=null)done();
      }
   }
 }
}
