using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using Dict=System.Collections.Generic.Dictionary<string,object>;

namespace Prism {
 internal sealed class ModuleState {
   public bool Enabled {get;set;}
   public string Version {get;set;}
   public Dict Settings {get;set;}
 }
 internal sealed class ShellSnapshot {
   public string DirectoryPath {get;set;}
   public Dictionary<string,ModuleState> Modules {get;set;}=new Dictionary<string,ModuleState>();
 }
 internal static class JsonDisk {
   public static JavaScriptSerializer Json()=>new JavaScriptSerializer{MaxJsonLength=8388608};
   public static readonly Encoding Utf8=new UTF8Encoding(false);
   public static T Read<T>(string path)=>Json().Deserialize<T>(File.ReadAllText(path,Utf8));
   public static void Put(string path,object data,bool replace=true){
     Directory.CreateDirectory(Path.GetDirectoryName(path));
     string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
     try {
        File.WriteAllText(temp,Json().Serialize(data),Utf8);
        if(File.Exists(path)&&replace)File.Replace(temp,path,null);else File.Move(temp,path);
     } finally {if(File.Exists(temp))File.Delete(temp);}
   }
 }
 internal sealed class ShellConflict:InvalidOperationException {
   internal ShellConflict(string name):base(name+" 的外观或启用状态被单独修改。已保留现状。选择“备份后同步”会备份这些修改并应用 Prism。"){}
 }
 internal class Windhawk {
   internal static readonly string[] Ids={"windows-11-taskbar-styler","windows-11-start-menu-styler","windows-11-file-explorer-styler","explorer-translucent-menus","windows-11-settings-styler","windows-11-notification-center-styler"};
   internal static readonly string[] Supported={"1.11.2","1.8","1.7.2","1.4.1","1.2.1","1.8"};
   static readonly string[] Labels={"任务栏","开始菜单","资源管理器","经典菜单","Windows 设置","通知与快捷设置"};
   static readonly string[][] Allowed={new[]{"explorer.exe"},new[]{"StartMenuExperienceHost.exe","SearchHost.exe","SearchApp.exe"},new[]{"explorer.exe"},new[]{"explorer.exe"},new[]{"SystemSettings.exe"},new[]{"ShellExperienceHost.exe","ShellHost.exe"}};
   // Keep only one base palette. References under transformation remain
   // valid after a concurrent user change; no shared dictionary is mutated.
   static readonly object paletteLock=new object();
   static string paletteKey;
   static Dictionary<string,Dict> palette;
   static Dictionary<string,Dict> Load(string key){
     lock(paletteLock){
      if(key==paletteKey&&palette!=null)return palette;
      using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Prism.Themes"))
      using(var z=new System.IO.Compression.ZipArchive(s,System.IO.Compression.ZipArchiveMode.Read)){
       var entry=z.GetEntry(key);
       if(entry==null)throw new KeyNotFoundException("未找到该配色");
       using(var r=new StreamReader(entry.Open())){
        var data=JsonDisk.Json().Deserialize<Dictionary<string,Dict>>(r.ReadToEnd());
        if(data.Count!=Ids.Length||!Ids.All(id=>data.ContainsKey(id)))throw new InvalidDataException();
        paletteKey=key;return palette=data;
       }
      }
     }
   }
   static string Label(string id)=>Labels[Array.IndexOf(Ids,id)];
   internal static Dictionary<string,Dict> Profile(string key){
      var parts=key.Split('/');
      return NativeMaterial.Resolve(Load(parts[0]),parts);
   }
   internal readonly string Root,Backup,Journal,Applied,External;
   readonly string cli,app;
   readonly Dictionary<string,Dict> defaults=new Dictionary<string,Dict>();
   internal Windhawk(string root,string data){
      if(!string.IsNullOrWhiteSpace(root)){
       Root=Path.GetFullPath(root).TrimEnd('\\');cli=Path.Combine(Root,"windhawk-cli.exe");app=Path.Combine(Root,"windhawk.exe");
      }
      Backup=Path.Combine(data,"Backup","Windhawk.origin.json");
      Journal=Path.Combine(data,"Backup","Windhawk.pending.json");
      Applied=Path.Combine(data,"Backup","Windhawk.applied.json");
      External=Path.Combine(data,"Backup","Windhawk.before-resync.json");
   }
   static bool Match(string file,string expected){
      using(var f=File.OpenRead(file))using(var h=SHA256.Create())
        return BitConverter.ToString(h.ComputeHash(f)).Replace("-","")==expected;
   }
   // A portable flag in another section (or a later override) must not
   // authorize changes to a different storage location.
   internal static bool PortableStorage(IEnumerable<string> lines){
      bool storage=false,seen=false,portable=false,local=false;
      foreach(var raw in lines){
        var line=raw.Trim();
        if(line.Length==0||line.StartsWith(";")||line.StartsWith("#"))continue;
        if(line.StartsWith("[")){
          storage=string.Equals(line,"[Storage]",StringComparison.OrdinalIgnoreCase);
          if(storage&&seen)return false;
          seen|=storage;continue;
        }
        if(!storage)continue;
        int n=line.IndexOf('=');
        if(n<1)return false;
        string key=line.Substring(0,n).Trim(),value=line.Substring(n+1).Trim();
        if(string.Equals(key,"Portable",StringComparison.OrdinalIgnoreCase)){
          if(portable||value!="1")return false;
          portable=true;
        }else if(string.Equals(key,"AppDataPath",StringComparison.OrdinalIgnoreCase)){
          if(local||!string.Equals(value,"AppData",StringComparison.OrdinalIgnoreCase))return false;
          local=true;
        }
      }
      return portable&&local;
   }
   // Restrict unattended launches to the exact portable binaries verified for this build.
   internal virtual void Check(){
      if(string.IsNullOrEmpty(Root))throw new FileNotFoundException("请先选择 Windhawk 便携版目录。");
      string ini=Path.Combine(Root,"windhawk.ini");
      string core=Path.Combine(Root,"windhawk-core.dll");
      if(!File.Exists(cli)||!File.Exists(app)||!File.Exists(ini)||!File.Exists(core))
        throw new FileNotFoundException("请检查 Windhawk 2.0 便携目录中的程序、命令行、核心库和配置文件。");
      if(!PortableStorage(File.ReadAllLines(ini)))
        throw new InvalidOperationException("请使用默认的 Windhawk 便携存储方式（Portable=1，AppDataPath=AppData）。");
      if(!Match(core,"5CD19C4BA1C91FB0D566FD27E600B2A2857926637ED00594AA6EB543F0141C63")||
         !Match(cli,"A9B2450F77D1A26C7583893D17BBAB5DA30BFF8F02E8C9C4825911816A19B7F5")||
         !Match(app,"18CB23551ED9960E2C948EAFCD28F336BBA2F788736C8B9C8A40C785A44FEC7B"))
        throw new InvalidOperationException("安装版本与已验证的 Windhawk 2.0 Beta 1 不符，已停止写入。");
   }
   internal virtual Dict Command(string args,Dict input=null) {
     var psi=new ProcessStartInfo(cli,"--app-root \""+Root+"\" --json mod "+args){
         UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Root,
         RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
         StandardOutputEncoding=JsonDisk.Utf8,StandardErrorEncoding=JsonDisk.Utf8};
     using(var p=Process.Start(psi)){
       var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();
       var writer=Task.Run(()=>{
         using(var pipe=p.StandardInput){
           if(input==null)return;
           var raw=JsonDisk.Utf8.GetBytes(JsonDisk.Json().Serialize(input));
           pipe.BaseStream.Write(raw,0,raw.Length);
         }
       });
       if(!p.WaitForExit(18000)){
         // Only the command created above, never the user's Windhawk or Explorer.
         if(!p.HasExited)p.Kill();
         throw new TimeoutException("Windhawk 命令超时。");
       }
       writer.GetAwaiter().GetResult();
       var result=JsonDisk.Json().Deserialize<Dict>(output.Result);
       if(p.ExitCode!=0||result==null||!result.ContainsKey("success")||!(bool)result["success"]){
          var details=result!=null&&result.ContainsKey("error")?result["error"] as Dict:null;
          var issue=details!=null&&details.ContainsKey("message")?details["message"].ToString():"错误 "+p.ExitCode;
          string part=Ids.FirstOrDefault(id=>args.Contains(id));
          throw new InvalidOperationException((part==null?"Windhawk":Label(part))+" · "+issue.Substring(0,Math.Min(110,issue.Length)));
       }
       return (Dict)result["data"];
     }
   }
   internal virtual Dictionary<string,ModuleState> List(){
     var entries=((System.Collections.IList)Command("list")["mods"]).Cast<Dict>().ToArray();
     var ret=new Dictionary<string,ModuleState>();
     for(int i=0;i<Ids.Length;i++){
        var id=Ids[i];var record=entries.FirstOrDefault(r=>(string)r["id"]==id);
        if(record==null)throw new FileNotFoundException("缺少模组 "+id+"，安装后再连接。");
        if(!record.TryGetValue("version",out var version)||!string.Equals(version as string,Supported[i],StringComparison.Ordinal))
          throw new InvalidOperationException(Label(id)+" 模组版本有变化。此版仅支持 "+Supported[i]+"，未更改任何设置。");
        var cfg=(Dict)record["config"];
        var includes=((System.Collections.IList)cfg["include"]).Cast<string>();
        if(!includes.Any()||includes.Except(Allowed[i],StringComparer.OrdinalIgnoreCase).Any()||
          ((System.Collections.IList)cfg["includeCustom"]).Count>0||(bool)cfg["includeExcludeCustomOnly"]||
          ((System.Collections.IList)cfg["excludeCustom"]).Count>0)
          throw new InvalidOperationException(Label(id)+" 的进程范围已自定义，请先确认或还原默认范围。");
        ret[id]=new ModuleState{Enabled=(bool)record["enabled"],Version=(string)record["version"]};
     }
     return ret;
   }
   internal virtual Dict Get(string id){
     if(!defaults.TryGetValue(id,out var def))defaults[id]=def=(Dict)Command("settings defaults "+id)["settings"];
     var stored=(Dict)Command("settings get "+id)["settings"];
     // A portable INI reads number fields as strings. Reapply the declared types.
     var values=new Dict();
     foreach(var d in def)if(!d.Key.Contains("["))values[d.Key]=d.Value;
     foreach(var e in stored){
       if(def.TryGetValue(e.Key,out var value)&&value is int&&int.TryParse(Convert.ToString(e.Value),out var n))values[e.Key]=n;
       else values[e.Key]=e.Value;
     }
     return values;
   }
   internal virtual void Write(string id,Dict values,bool check)=>Command("settings write "+id+" -"+(check?" --dry-run":""),values);
   internal virtual void SetEnabled(string id,bool enable)=>Command((enable?"enable ":"disable ")+id);
   internal virtual bool Running(){
     bool found=false,other=false;
     int session;using(var self=Process.GetCurrentProcess())session=self.SessionId;
     foreach(var p in Process.GetProcessesByName("windhawk")){
       using(p){
         try{
           if(p.SessionId!=session)continue;
           if(string.Equals(p.MainModule.FileName,app,StringComparison.OrdinalIgnoreCase))found=true;else other=true;
         }catch{other=true;}
       }
     }
     if(!found&&other)throw new InvalidOperationException("检测到其他 Windhawk 实例，未启动第二份。");
     return found;
   }
   internal virtual void EnsureRunning(){
     if(Running())return;
     using(var p=Process.Start(new ProcessStartInfo(app,"-tray-only"){WorkingDirectory=Root,UseShellExecute=false,CreateNoWindow=true})){
        Thread.Sleep(750);
        if(!Running())throw new InvalidOperationException("配置已写入，但 Windhawk 未运行，请检查其托盘状态。");
     }
   }
   static bool Same(Dict a,Dict b)=>a.Count==b.Count&&a.All(k=>b.TryGetValue(k.Key,out var v)&&object.Equals(k.Value,v));
   internal ShellSnapshot Capture(){
     var snap=new ShellSnapshot{DirectoryPath=Root,Modules=List()};
     foreach(var key in Ids)snap.Modules[key].Settings=Get(key);
     return snap;
   }
   static bool ArrayKey(string key)=>key.StartsWith("controlStyles[")||key.StartsWith("themeResourceVariables[")||key.StartsWith("styleConstants[");
   internal static Dict Overlay(Dict original,Dict patch){
     var d=new Dict(original);
     foreach(var key in original.Keys)if(ArrayKey(key))d.Remove(key);
     foreach(var pair in patch)d[pair.Key]=pair.Value;
     return d;
   }
   ShellSnapshot ReadBackup(string filename){
     var value=JsonDisk.Read<ShellSnapshot>(filename);
     if(value==null||!string.Equals(value.DirectoryPath,Root,StringComparison.OrdinalIgnoreCase)||value.Modules==null||
       Ids.Any(id=>!value.Modules.ContainsKey(id)||value.Modules[id]?.Settings==null||
          value.Modules[id].Version!=Supported[Array.IndexOf(Ids,id)]))
       throw new InvalidOperationException("备份与此 Windhawk 目录不匹配，未继续操作。");
     return value;
   }
   void Preflight(ShellSnapshot from,ShellSnapshot dest){
      foreach(var id in Ids)if(!Same(from.Modules[id].Settings,dest.Modules[id].Settings))
        Write(id,dest.Modules[id].Settings,true);
   }
   void Replace(ShellSnapshot from,ShellSnapshot dest){
      foreach(string id in Ids)if(from.Modules[id].Enabled&&!dest.Modules[id].Enabled)SetEnabled(id,false);
      foreach(string id in Ids)if(!Same(from.Modules[id].Settings,dest.Modules[id].Settings))
         Write(id,dest.Modules[id].Settings,false);
      foreach(string id in Ids)if(!from.Modules[id].Enabled&&dest.Modules[id].Enabled)SetEnabled(id,true);
      var actual=Capture();
      foreach(var key in Ids)if(actual.Modules[key].Enabled!=dest.Modules[key].Enabled||!Same(actual.Modules[key].Settings,dest.Modules[key].Settings))
          throw new InvalidOperationException(Label(key)+"读回不一致。"+String.Join(", ",actual.Modules[key].Settings.Keys.Union(dest.Modules[key].Settings.Keys).Where(k=>!actual.Modules[key].Settings.ContainsKey(k)||!dest.Modules[key].Settings.ContainsKey(k)||!Equals(actual.Modules[key].Settings[k],dest.Modules[key].Settings[k])).Take(2)));
   }
   ShellSnapshot CheckOwnership(ShellSnapshot start,bool manual){
      if(!File.Exists(Applied))return null;
      var previous=ReadBackup(Applied);
      foreach(var id in Ids)if(start.Modules[id].Version!=previous.Modules[id].Version)
         throw new InvalidOperationException(Label(id)+" 模组版本有变化，已停止写入，请先验证新版本。");
      foreach(var id in Ids){
        var old=previous.Modules[id];var current=start.Modules[id];
        if(current.Enabled==old.Enabled&&Same(Overlay(current.Settings,old.Settings),current.Settings))continue;
        if(!manual)throw new ShellConflict(Label(id));
        JsonDisk.Put(External,start);
        return null;
      }
      return previous;
   }
   internal void Sync(string key,bool restore=false,bool manual=false){
      Check();
      if(File.Exists(Journal)){
        var pending=ReadBackup(Journal);
        var partial=Capture();
        Preflight(partial,pending);
        Replace(partial,pending);File.Delete(Journal);
      }
      var start=Capture();
      ShellSnapshot owned=null;
      bool first=!File.Exists(Backup)&&!restore;
      var target=first?new ShellSnapshot {DirectoryPath=Root,Modules=Ids.ToDictionary(id=>id,id=>new ModuleState{Version=start.Modules[id].Version})}:ReadBackup(Backup);
      if(!restore){
        var profile=Profile(key);
        var previous=CheckOwnership(start,manual);
        // Capture and ownership checks are always live. If the active engine
        // already has exactly this profile there is no transaction to journal,
        // no write to verify again and no reason to replace the last receipt.
        bool active=Running();
        if(!first&&!manual&&active&&previous!=null&&Ids.All(id=>
            start.Modules[id].Enabled&&Same(previous.Modules[id].Settings,profile[id])))return;
        owned=new ShellSnapshot{DirectoryPath=Root};
        foreach(var id in Ids){
          target.Modules[id].Settings=Overlay(start.Modules[id].Settings,profile[id]);
          target.Modules[id].Enabled=true;
          owned.Modules[id]=new ModuleState{Enabled=true,Version=start.Modules[id].Version,Settings=profile[id]};
        }
      }
      Preflight(start,target);
      if(first)JsonDisk.Put(Backup,start,false);
      JsonDisk.Put(Journal,start);
      try {
         Replace(start,target);
         if(!restore){
            EnsureRunning();
            JsonDisk.Put(Applied,owned);
         }else if(File.Exists(Applied))File.Delete(Applied);
         File.Delete(Journal);
      }catch(Exception failure){
         try{Replace(Capture(),start);File.Delete(Journal);}
         catch{throw new InvalidOperationException("未能完整回退，已保留恢复记录。请检查 Windhawk 后重试。");}
         throw new InvalidOperationException("已回退本次变更。"+failure.Message);
      }
   }
 }
}
