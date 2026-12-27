// Disposable test shortcuts under the test executable's physical QA directory.
// No pinned items, folder associations or shell verbs are read or invoked.
using System;
using System.IO;
using System.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Prism {
 internal static class FolderLinksTest {
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
  static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle,StringBuilder path,uint size,uint flags);
  static string PhysicalDirectory(){
   using(var f=File.OpenRead(Assembly.GetExecutingAssembly().Location)){
    var name=new StringBuilder(32768);
    uint size=GetFinalPathNameByHandleW(f.SafeFileHandle,name,(uint)name.Capacity,0);
    if(size==0||size>=name.Capacity||!name.ToString().StartsWith(@"\\?\"))throw new IOException();
    string directory=Path.GetDirectoryName(name.ToString().Substring(4));
    if(!string.Equals(Path.GetFileName(directory),"qa",StringComparison.OrdinalIgnoreCase))throw new IOException("Expected QA directory");
    return directory;
   }
  }
  static void Check(bool ok,string name){
   if(!ok)throw new InvalidOperationException(name);
   Console.WriteLine("PASS "+name);
  }
  static void Shortcut(string file,string target,string arguments){
   var shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
   object link=null;
   try{
    link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});
    var t=link.GetType();
    t.InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{target});
    t.InvokeMember("Arguments",BindingFlags.SetProperty,null,link,new object[]{arguments});
    t.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
   }finally{
    if(link!=null)Marshal.ReleaseComObject(link);
    Marshal.ReleaseComObject(shell);
   }
  }
  [STAThread]static int Main(){
   string root=Path.Combine(PhysicalDirectory(),"FolderLinks "+Guid.NewGuid().ToString("N"));
   string file=Path.Combine(root,"sample.lnk");
   string explorer=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
   Directory.CreateDirectory(root);
   try{
    void Test(string target,string args,bool accepted,string expected,string name){
     try{
      Shortcut(file,target,args);
      Check(FolderLinks.TryFolder(file,out string path)==accepted&&
            string.Equals(path,expected,StringComparison.OrdinalIgnoreCase),name);
      if(accepted)Check(FileRoute.Resolve(file,out string route,out _)&&
            string.Equals(route,expected,StringComparison.OrdinalIgnoreCase),"file route "+name);
     }finally{File.Delete(file);}
    }
    Test(root,"",true,root,"direct folder with spaces");
    Test(explorer,"",true,null,"plain Explorer merges with Files");
    Test(explorer,"\""+root+"\"",true,root,"Explorer with one quoted folder");
    Test(explorer,"shell:RecycleBinFolder",true,RecycleStore.Location,"exact bin");
    Test(explorer,"shell:RecycleBinFolder\\extra",false,null,"reject namespace suffix");
    Test(explorer,"/select,\""+root+"\"",false,null,"reject switches");
    Test(Assembly.GetExecutingAssembly().Location,"",false,null,"reject application");
    Check(!FolderLinks.TryFolder(@"\\invalid.example\share\probe.lnk",out _),"reject UNC link");
    Check(!FolderLinks.Destination(explorer,@"\\invalid.example\share",out _),"reject UNC target");
    Check(!FolderLinks.Destination(explorer,"shell:AppsFolder\\a!b",out _),"reject packaged app");
    Check(!new TaskPin{FolderPin=true,ProcessKey="explorer"}.Matches(new TaskItem{Key="explorer"}),"folder pins never match native windows");
    return 0;
   }catch(Exception e){Console.Error.WriteLine(e);return 1;}
   finally{Directory.Delete(root,false);}
  }
 }
}
