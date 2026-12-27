// Exercise the embedded Prism.Themes resource against an in-memory adapter.
// Every external operation is overridden. The only disk I/O is in this test's own
// fresh qa subdirectory, using the production snapshot and recovery code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Dict = System.Collections.Generic.Dictionary<string, object>;
using Modules = System.Collections.Generic.Dictionary<string, Prism.ModuleState>;

namespace Prism
{
    internal static class SyncTest
    {
        static string sandbox;
        static readonly string[] Ids = Windhawk.Ids;
        const string Notification = "windows-11-notification-center-styler";
        static void Assert(bool ok, string what)
        {
            if (!ok) throw new Exception("Assertion failed: " + what);
        }
        static void Reject(Action action, string reason)
        {
            try { action(); }
            catch (Exception e) when (e.Message.Contains(reason)) { return; }
            throw new Exception("Missing rejection: " + reason);
        }
        static bool Same(Dict a, Dict b) =>
            a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out object v) && Equals(v,p.Value));
        static void Match(ShellSnapshot a, ShellSnapshot b)
        {
            Assert(a.DirectoryPath == b.DirectoryPath && a.Modules.Count == b.Modules.Count,"snapshot identity");
            foreach (var id in Ids)
            {
                var x=a.Modules[id]; var y=b.Modules[id];
                Assert(x.Enabled==y.Enabled && x.Version==y.Version && Same(x.Settings,y.Settings),id+" restored");
            }
        }

        sealed class Fake : Windhawk
        {
            public Modules State = new Modules();
            public int Changes, Writes, Checks, Starts, Toggles, Calls;
            public bool AlreadyRunning;
            public int RejectCheck, FailWrite, FailToggle;
            public bool StartError, Misread;
            public string Missing;
            public string Scope;
            readonly Dictionary<string,Dict> schemas = new Dictionary<string,Dict>();
            static readonly string[][] includes = {
                new[]{"EXPLORER.EXE"},new[]{"StartMenuExperienceHost.exe","SearchHost.exe","SearchApp.exe"},
                new[]{"explorer.exe"},new[]{"explorer.exe"},new[]{"SystemSettings.exe"},
                new[]{"ShellExperienceHost.exe","ShellHost.exe"}
            };
            public readonly List<string> History = new List<string>();
            public Fake() : base(Path.Combine(sandbox,"no-executables"),sandbox)
            {
                Assert(Path.GetFullPath(Backup)==Path.Combine(sandbox,"Backup","Windhawk.origin.json"),"safe backup path");
                Assert(Path.GetFullPath(Journal)==Path.Combine(sandbox,"Backup","Windhawk.pending.json"),"safe journal path");
                for(int i=0;i<Ids.Length;++i)
                {
                    var defaults=Windhawk.Profile("0D")[Ids[i]].Where(p=>!p.Key.Contains("["))
                        .ToDictionary(p=>p.Key,p=>p.Value);
                    defaults["qa.preserveInt"]=0;
                    if(i==0){defaults["clickThroughTaskbar"]=0;defaults["xamlDiagnosticsHandling"]="alert";}
                    if(i==1){defaults["webContentCustomJs"]="";defaults["webContentStyles[0].target"]="";
                        defaults["webContentStyles[0].styles[0]"]="";}
                    if(i!=3)
                    {
                        defaults["controlStyles[0].target"]="";
                        defaults["controlStyles[0].styles[0]"]="";
                        defaults["styleConstants[0]"]="";
                        defaults["themeResourceVariables[0]"]="";
                    }
                    schemas[Ids[i]]=defaults;
                    var values=new Dict(defaults) { ["qa.preserveInt"]=17+i, ["qa.preserveText"]="原样保留 • \""+i+"\"",
                        ["qa.empty"]="" };
                    if(i==0){values["clickThroughTaskbar"]=1;values["xamlDiagnosticsHandling"]="allow";}
                    if(i==1){values["webContentStyles[0].target"]="body";values["webContentStyles[0].styles[0]"]="color: inherit";}
                    if(i!=3)
                    {
                        values["theme"]="before";
                        values["controlStyles[0].target"]="stale";
                        values["styleConstants[0]"]="stale";
                        values["themeResourceVariables[0]"]="stale";
                    }
                    else values["materialsAndTint.theme"]="auto";
                    State[Ids[i]]=new ModuleState{Enabled=i%2==0,Version=Windhawk.Supported[i],Settings=values};
                }
            }
            internal override void Check() { }
            // Model only CLI's data payload. Production List/Get/Write/SetEnabled
            // still parse the wire data and construct the actual command lines.
            internal override Dict Command(string args, Dict input=null)
            {
                ++Calls;
                Dict Wire(Dict value)=>JsonDisk.Json().Deserialize<Dict>(JsonDisk.Json().Serialize(value));
                if(args=="list")
                {
                    var entries=new List<Dict>();
                    for(int i=0;i<Ids.Length;++i)
                    {
                        string key=Ids[i];
                        if(Missing==key)continue;
                        var config=new Dict{
                            ["include"]=Scope=="empty"||(Scope=="empty-notice"&&key==Notification)?new string[0]:
                                Scope=="unsafe"&&i==2?new[]{"other.exe"}:
                                Scope=="extra-notice"&&key==Notification?includes[i].Concat(new[]{"explorer.exe"}).ToArray():includes[i],
                            ["includeCustom"]=Scope=="custom"&&i==1?new[]{"unknown.exe"}:new string[0],
                            ["includeExcludeCustomOnly"]=Scope=="customOnly",
                            ["excludeCustom"]=Scope=="exclude"?new[]{"test.exe"}:new string[0]};
                        entries.Add(new Dict{["id"]=key,["enabled"]=State[key].Enabled,
                            ["config"]=config,["version"]=State[key].Version});
                    }
                    return Wire(new Dict{["mods"]=entries});
                }
                var parts=args.Split(' ');
                if(parts.Length==2&&(parts[0]=="enable"||parts[0]=="disable"))
                {
                    Toggle(parts[1],parts[0]=="enable");
                    return new Dict();
                }
                Assert(parts.Length>=3&&parts[0]=="settings"&&State.ContainsKey(parts[2]),"unknown mock command");
                string id=parts[2];
                if(args=="settings defaults "+id)return Wire(new Dict{["settings"]=schemas[id]});
                if(args=="settings get "+id)return Wire(new Dict{["settings"]=ReadIni(id)});
                Assert(input!=null && (args=="settings write "+id+" -" ||
                    args=="settings write "+id+" - --dry-run"),"unexpected settings command "+args);
                Assert(schemas[id].Keys.Where(k=>!k.Contains("[")).All(input.ContainsKey),"required scalars");
                Save(id,Wire(input),args.EndsWith(" --dry-run"));
                return new Dict();
            }
            Dict ReadIni(string id)
            {
                // Portable INI reads include numeric fields as strings.
                var clone=State[id].Settings.ToDictionary(p=>p.Key,p=>(object)Convert.ToString(p.Value));
                if(Misread && Writes>0 && id==Notification)
                {
                    Misread=false;
                    clone["qa.error"]="read mismatch";
                }
                return clone;
            }
            void Save(string id, Dict settings, bool check)
            {
                if(check)
                {
                    History.Add("check");
                    if(++Checks==RejectCheck)throw new InvalidOperationException("mock rejected");
                    return;
                }
                Assert(File.Exists(Journal),"no write without durable journal");
                State[id].Settings=new Dict(settings);
                Changes++; History.Add("write");
                if(++Writes==FailWrite)throw new IOException("mock partial write"); // failed after mutation
            }
            void Toggle(string id, bool enabled)
            {
                Assert(File.Exists(Journal),"no toggle without durable journal");
                State[id].Enabled=enabled;
                Changes++; History.Add(enabled?"on":"off");
                if(++Toggles==FailToggle)throw new IOException("mock partial enable");
            }
            internal override bool Running()=>AlreadyRunning;
            internal override void EnsureRunning()
            {
                Starts++;
                if(StartError)throw new InvalidOperationException("mock engine failed");
            }
        }

        static void Scenario(string name, Action<Fake,ShellSnapshot> test)
        {
            var app=new Fake();
            try {
                var initial=app.Capture();
                test(app,initial);
                Console.WriteLine("PASS "+name);
            }
            finally {
                foreach(var file in new[]{app.Backup,app.Journal,app.Applied,app.External})if(File.Exists(file))File.Delete(file);
            }
        }

        static void Profiles(Fake f, ShellSnapshot origin)
        {
            Assert(Ids.Length==6 && Ids.Distinct().Count()==6 && Ids.Last()==Notification,"six distinct modules");
            string snapshotText=null;
            for(int i=0;i<15;i++)foreach(var suffix in new[]{"D","L"})
            {
                string key=i+suffix;
                var profile=Windhawk.Profile(key);
                Assert(profile.Count==Ids.Length && Ids.All(id=>profile[id]?.Count>0),key+" populated");
                foreach(string setting in new[]{"controlStyles[0].target","controlStyles[0].styles[0]"})
                    Assert(profile[Notification].TryGetValue(setting,out var fieldValue)&&
                        !string.IsNullOrWhiteSpace(fieldValue as string),key+" active notification panel style");
                f.Sync(key);
                Assert(!File.Exists(f.Journal),key+" committed");
                foreach(var id in Ids)
                {
                    var state=f.State[id];
                    Assert(state.Enabled,key+" enabled "+id);
                    var actual=state.Settings;
                    Assert(profile[id].All(p=>actual.ContainsKey(p.Key)&&Equals(actual[p.Key],p.Value)),key+" full patch "+id);
                    foreach(var field in new[]{"qa.preserveInt","qa.preserveText","qa.empty"})
                        Assert(Equals(actual[field],origin.Modules[id].Settings[field]),"preserve "+field);
                    if(id==Ids[0])Assert(Equals(actual["clickThroughTaskbar"],1)&&Equals(actual["xamlDiagnosticsHandling"],"allow"),"taskbar options");
                    if(id==Ids[1])Assert(Equals(actual["webContentStyles[0].target"],"body"),"start web styles");
                    foreach(var group in new[]{"styleConstants[","themeResourceVariables[","controlStyles["})
                        Assert(actual.Keys.Count(k=>k.StartsWith(group))==profile[id].Keys.Count(k=>k.StartsWith(group)),"replace complete arrays");
                    Assert(!actual.Values.Contains("stale"),"retire old styles");
                }
                if(snapshotText==null)
                {
                    Assert(f.History.Take(Ids.Length).All(v=>v=="check") && f.Checks==Ids.Length,"validate all before first write");
                    snapshotText=File.ReadAllText(f.Backup);
                }
                Assert(File.ReadAllText(f.Backup)==snapshotText,"origin immutable");
            }
            Match(origin,JsonDisk.Read<ShellSnapshot>(f.Backup));
            int before=f.Changes;
            f.Sync("14L");
            Assert(f.Changes==before,"same theme idempotent");
            int starts=f.Starts;
            f.Sync("",true);
            Match(origin,f.Capture());
            Assert(!File.Exists(f.Journal) && f.Starts==starts,"restore did not start backend");
            Console.WriteLine("Verified 30 x 6 populated profiles, repeated apply, exact mixed-state restore.");
        }

        [STAThread] public static int Main()
        {
            string qa=Path.GetFullPath(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location));
            var dir=new DirectoryInfo(qa);
            Assert(dir.Name=="qa" && dir.Parent?.Name=="native" && dir.Parent.Parent?.Name=="src","compile to src/native/qa");
            sandbox=Path.GetFullPath(Path.Combine(qa,"SyncTest-"+Guid.NewGuid().ToString("N")));
            Assert(Path.GetDirectoryName(sandbox)==qa && !Directory.Exists(sandbox),"isolated location");
            Directory.CreateDirectory(sandbox);
            try
            {
                var storage=new[]{"[Storage]","Portable=1","AppDataPath=AppData"};
                Assert(Windhawk.PortableStorage(storage),"known portable storage");
                foreach(string invalid in new[]{"Portable=0","Portable=1","AppDataPath=Elsewhere","[Storage]"})
                    Assert(!Windhawk.PortableStorage(storage.Concat(new[]{invalid})),"ambiguous storage");
                Assert(!Windhawk.PortableStorage(storage.Skip(1))&&!Windhawk.PortableStorage(storage.Take(2)),
                    "missing storage scope");
                Scenario("foreign module version in recovery records",(f,s)=>{
                    s.Modules[Ids[1]].Version="future";
                    JsonDisk.Put(f.Backup,s);
                    Reject(()=>f.Sync(null,true),"不匹配");
                    JsonDisk.Put(f.Journal,s);
                    Reject(()=>f.Sync("1D"),"不匹配");
                    Assert(f.Changes==0&&File.Exists(f.Journal),"no writes on incompatible backup or journal");
                });
                Scenario("repeat sync cost and ownership",(f,s)=>{
                    f.Sync("2D/10/4");
                    f.AlreadyRunning=true;
                    File.SetLastWriteTimeUtc(f.Applied,new DateTime(2000,1,1,0,0,0,DateTimeKind.Utc));
                    var written=File.GetLastWriteTimeUtc(f.Applied);
                    int calls=f.Calls,writes=f.Writes;
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    f.Sync("2D/10/4");timer.Stop();
                    int diff=f.Calls-calls;
                    bool changed=File.GetLastWriteTimeUtc(f.Applied)!=written;
                    Console.WriteLine("REPEAT calls="+diff+" appliedRewritten="+changed+" settingsWrites="+(f.Writes-writes)+" ms="+timer.Elapsed.TotalMilliseconds.ToString("F2"));
                    Assert(f.Writes==writes&&!File.Exists(f.Journal),"no repeated setting writes");
                    Assert(diff==7&&!changed,"exactly one full read and unchanged receipt");
                    f.State[Ids[3]].Version="different";Reject(()=>f.Sync("2D/10/4"),"版本有变化");
                    f.State[Ids[3]].Version=s.Modules[Ids[3]].Version;
                    f.State[Ids[3]].Enabled=false;Reject(()=>f.Sync("2D/10/4"),"单独修改");
                    f.State[Ids[3]].Enabled=true;
                    f.State[Ids[0]].Settings["qa.preserveInt"]=41;
                    f.Sync("2D/10/4");
                    Assert((int)f.State[Ids[0]].Settings["qa.preserveInt"]==41,"external preference retained");
                    f.State[Ids[1]].Settings["controlStyles[99].target"]="ours?";
                    Reject(()=>f.Sync("2D/10/4"),"单独修改");
                });
                Scenario("profile matrix",Profiles);
                Scenario("material scale and independent ownership",(f,s)=>{
                    foreach(int index in Enumerable.Range(0,15))foreach(var mode in new[]{"D","L"}){
                        string key=index+mode;
                        var plain=Windhawk.Profile(key);
                        foreach(int strength in Enumerable.Range(0,5)){
                            var p=Windhawk.Profile(key+"/"+new[]{0,4,7,16,40}[strength]+"/"+strength);
                            Assert(p.Values.All(m=>m.Count>0)&&p.Count==6,"material populated");
                            Assert(p[Ids[3]]["cornerStyle"].ToString()==(strength==0?"none":strength<3?"small":"round"),"classic corner");
                            Assert(p[Ids[5]].Values.Contains("CornerRadius="+new[]{0,4,7,16,20}[strength]),"panel cap");
                            Assert(p[Ids[0]].Values.Any(v=>v.ToString().Contains("BlurAmount=\""+(14+5*strength)+"\"")),"tray blur");
                            Assert(plain[Ids[5]].Values.Contains("CornerRadius=16"),"base never mutated");
                        }
                    }
                    f.Sync("3D/7/4");
                    f.State[Ids[0]].Settings["qa.preserveText"]="outside scope";
                    f.Sync("4L/0/0");
                    Assert((string)f.State[Ids[0]].Settings["qa.preserveText"]=="outside scope","unowned retained");
                    f.State[Ids[1]].Settings["controlStyles[99].target"]="hand edited";
                    var changed=f.Capture();
                    Reject(()=>f.Sync("2D/4/3"),"单独修改");
                    Match(changed,f.Capture());
                    f.Sync("2D/4/3",false,true);
                    Match(changed,JsonDisk.Read<ShellSnapshot>(f.External));
                    f.State[Ids[4]].Enabled=false;
                    Reject(()=>f.Sync("5D"),"单独修改");
                    f.State[Ids[4]].Enabled=true;
                    f.State[Ids[4]].Version="unreviewed";
                    Reject(()=>f.Sync("5D"),"版本有变化");
                });
                Scenario("unreviewed module on first use",(f,s)=>{
                    for(int i=0;i<Ids.Length;i++){
                        var current=f.State[Ids[i]];
                        current.Version="future";
                        Reject(()=>f.Sync("0D"),"版本有变化");
                        current.Version=Windhawk.Supported[i];
                    }
                    Assert(f.Changes==0&&!File.Exists(f.Backup),"no changes on mismatch");
                });
                Scenario("missing module",(f,s)=>{
                    foreach(string id in Ids){f.Missing=id;Reject(()=>f.Sync("0D"),"缺少模组");}
                    f.Missing=null;
                    Assert(f.Changes==0&&!File.Exists(f.Backup)&&!File.Exists(f.Journal),"abort before backup");
                    Match(s,f.Capture());
                });
                Scenario("reject out-of-scope processes",(f,s)=>{
                    foreach(string flavor in new[]{"unsafe","empty","custom","customOnly","exclude","extra-notice","empty-notice"})
                    {
                        f.Scope=flavor;Reject(()=>f.Sync("0D"),"进程范围");
                    }
                    f.Scope=null;
                    Assert(f.Changes==0&&!File.Exists(f.Backup)&&!File.Exists(f.Journal),"abort unsafe scope");
                    Match(s,f.Capture());
                });
                Scenario("preflight rejection",(f,s)=>{
                    f.RejectCheck=Ids.Length;Reject(()=>f.Sync("0D"),"mock rejected");
                    Assert(f.Changes==0&&!File.Exists(f.Journal)&&!File.Exists(f.Backup),"no partial preflight"); Match(s,f.Capture());
                });
                Scenario("interrupted third write",(f,s)=>{
                    f.FailWrite=3;Reject(()=>f.Sync("0D"),"mock partial write");
                    Assert(f.Writes==6 && f.Starts==0&&!File.Exists(f.Journal),"restore failed write as well");Match(s,f.Capture());
                });
                Scenario("interrupted final notification style write",(f,s)=>{
                    f.FailWrite=Ids.Length;Reject(()=>f.Sync("0D"),"mock partial write");
                    Assert(f.Writes==2*Ids.Length&&f.Starts==0&&!File.Exists(f.Journal),"roll back all six");Match(s,f.Capture());
                });
                Scenario("interrupted enabling",(f,s)=>{
                    f.FailToggle=s.Modules.Count(p=>!p.Value.Enabled);Reject(()=>f.Sync("0D"),"mock partial enable");
                    Match(s,f.Capture());Assert(!File.Exists(f.Journal),"toggle rollback");
                });
                Scenario("readback mismatch",(f,s)=>{
                    f.Misread=true;Reject(()=>f.Sync("0D"),"读回");
                    Assert(!f.Misread&&!File.Exists(f.Journal) && f.Starts==0,"readback rollback");Match(s,f.Capture());
                });
                Scenario("backend start failure",(f,s)=>{
                    f.StartError=true;Reject(()=>f.Sync("0D"),"mock engine failed");
                    Match(s,f.Capture());Assert(f.Starts==1&&!File.Exists(f.Journal),"start rollback");
                });
                Scenario("interrupted origin restore and successful retry",(f,s)=>{
                    f.Sync("0D");var applied=f.Capture();
                    f.FailWrite=f.Writes+2;
                    Reject(()=>f.Sync("",true),"mock partial write");
                    Assert(!File.Exists(f.Journal),"origin restore rolled back");
                    Match(applied,f.Capture());Match(s,JsonDisk.Read<ShellSnapshot>(f.Backup));
                    f.Sync("",true);
                    Match(s,f.Capture());Assert(f.Starts==1,"restore did not start backend");
                });
                Scenario("failed rollback and next-run journal replay",(f,s)=>{
                    f.Sync("0D");var previous=f.Capture();
                    f.StartError=true;
                    f.FailWrite=f.Writes+Ids.Length+1;
                    Reject(()=>f.Sync("0L"),"恢复记录");
                    Assert(File.Exists(f.Journal),"durable incomplete recovery");
                    Match(previous,JsonDisk.Read<ShellSnapshot>(f.Journal));
                    Match(s,JsonDisk.Read<ShellSnapshot>(f.Backup));
                    var restart=new Fake{State=f.State,RejectCheck=1};
                    Reject(()=>restart.Sync("0L"),"mock rejected");
                    Assert(restart.Changes==0&&File.Exists(f.Journal),"failed journal preflight must not write");
                    restart.RejectCheck=0;
                    try{restart.Sync("bad-key");throw new Exception("unexpected key");}catch(KeyNotFoundException){}
                    Match(previous,restart.Capture());Assert(!File.Exists(f.Journal),"recover previous session before next profile");
                    restart.Sync("",true);Match(s,restart.Capture());
                });
                Scenario("wrong-directory backup and invalid journal",(f,s)=>{
                    var foreign=f.Capture();foreign.DirectoryPath=Path.Combine(sandbox,"unrelated");
                    JsonDisk.Put(f.Backup,foreign);
                    Reject(()=>f.Sync("0D"),"不匹配");
                    var invalid=f.Capture();invalid.Modules.Remove(Ids[4]);
                    JsonDisk.Put(f.Journal,invalid);
                    Reject(()=>f.Sync("0D"),"不匹配");
                    Assert(f.Changes==0 && File.Exists(f.Journal),"do not consume foreign or malformed records");Match(s,f.Capture());
                });
                Scenario("five-module backup rejected without changes",(f,s)=>{
                    var legacy=f.Capture();legacy.Modules.Remove(Notification);
                    JsonDisk.Put(f.Backup,legacy);string original=File.ReadAllText(f.Backup);
                    Reject(()=>f.Sync("",true),"不匹配");Reject(()=>f.Sync("0D"),"不匹配");
                    Assert(f.Changes==0&&File.ReadAllText(f.Backup)==original&&!File.Exists(f.Journal),"preserve old backup");
                    Match(s,f.Capture());
                });
                Scenario("restore migrated five-module origin plus notification baseline",(f,s)=>{
                    // The deployer, not this test, combines the old five snapshots
                    // and the newly installed module in a separate data folder.
                    var migrated=f.Capture();
                    migrated.Modules.Remove(Notification);
                    foreach(var id in Ids.Take(5)){
                        f.State[id].Settings["qa.preserveText"]="previous live appearance";
                        f.State[id].Enabled=true;
                    }
                    migrated.Modules[Notification]=f.Capture().Modules[Notification];
                    JsonDisk.Put(f.Backup,migrated);
                    string baseline=File.ReadAllText(f.Backup);
                    f.Sync("7L");
                    Assert(f.State[Notification].Enabled && File.ReadAllText(f.Backup)==baseline,"preexisting origin untouched");
                    f.Sync("",true);
                    Match(s,f.Capture());Assert(!File.Exists(f.Journal),"all six restored");
                });
                return 0;
            }
            catch(Exception e){ Console.Error.WriteLine(e);return 1; }
            finally
            {
                var backup=Path.Combine(sandbox,"Backup");
                if(Directory.Exists(backup))Directory.Delete(backup,false);
                Directory.Delete(sandbox,false);
            }
        }
    }
}
