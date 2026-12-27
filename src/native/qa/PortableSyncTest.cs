// Optional offline integration check. Only the genuine CLI runs, under a
// freshly generated portable root. No settings, DLLs of mods or compiled
// engine are copied from the supplied installation. Never starts Windhawk.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Prism {
 internal static class PortableSyncTest {
  sealed class Offline : Windhawk {
   internal Offline(string root,string data):base(root,data){}
   internal override bool Running()=>true;
   internal override void EnsureRunning(){}
  }
  static readonly string[] scopes={"explorer.exe","StartMenuExperienceHost.exe|SearchHost.exe|SearchApp.exe",
    "explorer.exe","explorer.exe","SystemSettings.exe","ShellExperienceHost.exe|ShellHost.exe"};
  static void Require(bool ok,string name){if(!ok)throw new InvalidDataException(name);}
  static void CopyDefinitions(string source,string folder){
   var manifest=JsonDisk.Read<Dictionary<string,string>[]>(Path.Combine(
    AppDomain.CurrentDomain.BaseDirectory,@"..\..\shell-theme\upstream.json"));
   var configs=Directory.CreateDirectory(Path.Combine(folder,@"AppData\Engine\Mods"));
   var files=Directory.CreateDirectory(Path.Combine(folder,@"AppData\ModsSource"));
   for(int i=0;i<Windhawk.Ids.Length;i++){
    string id=Windhawk.Ids[i],file=id+".wh.cpp";
    string text=File.ReadAllText(Path.Combine(source,@"AppData\ModsSource",file)).Replace("\r\n","\n");
    using(var h=SHA256.Create()){
     var digest=BitConverter.ToString(h.ComputeHash(JsonDisk.Utf8.GetBytes(text))).Replace("-","").ToLowerInvariant();
     Require(manifest.Single(item=>item["id"]==id)["sha256_lf"]==digest,id+" source mismatch");
    }
    File.WriteAllText(Path.Combine(files.FullName,file),text,JsonDisk.Utf8);
    File.WriteAllLines(Path.Combine(configs.FullName,id+".ini"),new[]{"[Mod]","LibraryFileName="+id+"_fixture.dll",
     "Disabled=1","Include="+scopes[i],"Exclude=","Architecture=x86-64","Version="+Windhawk.Supported[i],"[Settings]"},Encoding.Unicode);
   }
  }
  static void Verify(Offline test){
   test.Check();
   var before=test.Capture();
   Require(before.Modules.Values.All(m=>!m.Enabled),"synthetic disabled modules");
   string baseline=null;
   for(int i=0;i<15;i++)foreach(string mode in new[]{"D","L"}){
    string key=i+mode+(mode=="D"?"/10/4":"/0/0/still");
    test.Sync(key);
    var observed=test.Capture();var expected=Windhawk.Profile(key);
    foreach(var pair in observed.Modules){
     Require(pair.Value.Enabled&&expected[pair.Key].All(p=>
      pair.Value.Settings.TryGetValue(p.Key,out var value)&&Equals(value,p.Value)),key+" "+pair.Key);
    }
    if(baseline==null)baseline=File.ReadAllText(test.Backup);
    Require(File.ReadAllText(test.Backup)==baseline&&!File.Exists(test.Journal),"durable backup");
    Console.WriteLine("PASS portable CLI stored and read back "+key+" x 6");
   }
   test.Sync(null,true);
   var after=test.Capture();
   Require(!File.Exists(test.Journal)&&!File.Exists(test.Applied),"no outstanding transaction");
   foreach(var id in Windhawk.Ids){
    var a=before.Modules[id];var b=after.Modules[id];
    Require(a.Enabled==b.Enabled&&a.Version==b.Version&&a.Settings.Count==b.Settings.Count&&
      a.Settings.All(p=>b.Settings.TryGetValue(p.Key,out var value)&&Equals(value,p.Value)),id+" restoration");
   }
   Console.WriteLine("PASS portable CLI restored original settings and disabled state for all six modules");
  }
  public static int Main(string[] args){
   if(args.Length!=1)return 2;
   string source=Path.GetFullPath(args[0]);
   string temp=Path.GetFullPath(Path.GetTempPath());
   string folder=Path.Combine(temp,"Prism 联动 "+Guid.NewGuid().ToString("N"));
   if(Directory.Exists(folder)||File.Exists(folder))return 3;
   Directory.CreateDirectory(folder);
   try{
    new Windhawk(source,folder).Check(); // Checks hashes and INI only.
    string root=Directory.CreateDirectory(Path.Combine(folder,"Portable")).FullName;
    foreach(string file in new[]{"windhawk-cli.exe","windhawk-core.dll","windhawk.exe"})
     File.Copy(Path.Combine(source,file),Path.Combine(root,file));
    File.WriteAllLines(Path.Combine(root,"windhawk.ini"),new[]{"[Storage]","Portable=1","CompilerPath=",
     @"EnginePath=Engine\2.0.0","UIPath=","AppDataPath=AppData"},Encoding.ASCII);
    CopyDefinitions(source,root);
    Verify(new Offline(root,folder));
    return 0;
   }catch(Exception e){Console.Error.WriteLine(e);return 1;}
   finally{
    if(Path.GetFullPath(folder)==folder&&Directory.GetParent(folder).FullName==temp.TrimEnd('\\')&&
       (File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0)Directory.Delete(folder,true);
   }
  }
 }
}
