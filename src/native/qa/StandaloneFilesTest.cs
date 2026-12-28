using System;
using System.IO;
using System.Reflection;
namespace Prism {
 // Runs without loading the desktop or touching a real file association.
 internal static class StandaloneFilesTest {
  [STAThread] public static int Main(){
   var assembly=typeof(Program).Assembly;
   foreach(string old in new[]{"FilesShortcut","DownloadBridge"})
    if(assembly.GetType("Prism."+old)!=null)throw new Exception(old+" still compiled");
   var flags=BindingFlags.DeclaredOnly|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
   foreach(var m in typeof(FolderDefault.Binding).GetMethods(flags))
    if(m.Name=="Set"||m.Name=="Change"||m.Name=="Prepare")throw new Exception("registration still available");
   if(Program.Main(new[]{"--files-default"})!=2)throw new Exception("retired option");
   string dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"Prism-standalone-"+Guid.NewGuid().ToString("N"))).FullName;
   string file=Path.Combine(dir,"Prism.ini");
   try{
    File.WriteAllLines(file,new[]{"publicsetup=230","wine=1","radius=17"});
    Theme.SettingsPath=file;Theme.CanSave=true;Theme.Load();
    if(Theme.Radius!=17||typeof(Theme).GetField("WinE")!=null)throw new Exception("legacy setting");
    Theme.Save();
    if(!Theme.CanSave||File.ReadAllText(file).Contains("wine="))throw new Exception("obsolete setting persisted");
   }finally{File.Delete(file);Directory.Delete(dir);}
   Console.WriteLine("Standalone files: retired association switch, legacy setting and interceptors absent");
   return 0;
  }
 }
}
