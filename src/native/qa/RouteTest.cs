// LiveSmoke private desktop only. Test two independent shell-like callers
// against our actual argv handling and message-only dispatch, no registry writes.
using System;
using System.Collections;
using System.Reflection;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows;
namespace Prism{
 static class RouteTest{
  [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder name,uint length,out uint needed);
  static readonly string log=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"routes.log");
  static void Check(bool ok,string name){
    File.AppendAllText(log,name+" "+(ok?"PASS":"FAIL")+Environment.NewLine);
    if(!ok)throw new Exception(name);
  }
  static T Field<T>(object obj,string field)=>(T)obj.GetType().GetField(field,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(obj);
  [STAThread]static int Main(string[] args){
   var name=new StringBuilder(320);
   if(!GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,640,out _)||!name.ToString().StartsWith("PrismQA"))return 20;
   if(args.Length==2&&args[0]=="--folder")return FileRoute.Open(args[1]);
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   var code=2;
   app.Startup+=async(s,e)=>{
     Theme.CanSave=false;Theme.DockStatus=true;
     var host=new Host(true);host.Start();File.WriteAllText(log,"");
     try{
      Check(FileRoute.Location("C:\"",out var root,out _)&&root=="C:\\","Drive slash escaping");
      Check(FileRoute.Location(@"\\server\team room\report",out var unc,out _)&&unc.EndsWith("report"),"UNC parse");
      RecycleStore.Fixture=()=>new System.Collections.Generic.List<RecycleStore.Entry>();
      Check(FileRoute.Location(@"shell:RecycleBinFolder",out var bin,out _)&&bin==RecycleStore.Location,"Recycle Bin shell alias");
      Check(FileRoute.Location(@"shell:::{645FF040-5081-101B-9F08-00AA002F954E}",out var trash,out _)&&trash==RecycleStore.Location,"Recycle Bin CLSID");
      Check(!FileRoute.Location(@"shell:RecycleBinFolder\other",out _,out var unknown)&&unknown!=null,"unrelated shell location");
      Check(FileRoute.Resolve("shell:Downloads",out var downloads,out _)&&downloads!=null&&Path.IsPathRooted(downloads),"known folder alias resolves to physical folder");
      Check(!FileRoute.Location("https://example.org",out _,out _)&&!FileRoute.Location("\"bad\"",out _,out _),"Non-folder rejected");
      using(var listener=FileRoute.Listen("desktop",host.OpenFolder)){
       async Task Send(string path){
        using(var p=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--folder \""+path+"\""){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden})){
         for(int i=0;i<90&&!p.HasExited;i++)await Task.Delay(30);
         Check(p.HasExited&&p.ExitCode==0,"Secondary instance hands off");
        }
        await Task.Delay(180);
       }
       await Send("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}");
       var b=Field<Browser>(host,"browser");
       Check(b!=null&&b.IsVisible&&b.CurrentFolder==null,"This PC opens Prism");
       b.WindowState=WindowState.Minimized;await Task.Delay(220);
       string source=Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\');
       await Send(source);
       Check(b.CurrentFolder==source&&b.WindowState==WindowState.Normal,"Folder recovered from minimized");
       await Send("shell:HomeFolder");
       Check(b.CurrentFolder==FileRoute.Access&&Field<IList>(b,"tabs").Count==3,"Home opens distinct Quick Access in same window");
       Check(FileRoute.Location("shell:QuickAccess",out var home,out _)&&home==FileRoute.Access,"Quick Access alias");
       host.Files();Check(Field<IList>(b,"tabs").Count==3,"dock reuses active tab");
       await Send("::{645FF040-5081-101B-9F08-00AA002F954E}");
       Check(b.CurrentFolder==RecycleStore.Location&&Field<IList>(b,"tabs").Count==4,"desktop-style recycle bin route");
       await Send("shell:RecycleBinFolder");
       Check(b.CurrentFolder==RecycleStore.Location,"Recycle Bin uses Prism");
       var one=Path.Combine(source,"RouteTest.cs");
       await Send(one);
       for(int i=0;i<32&&!b.ShowsFile(one);i++)await Task.Delay(48);
       Check(b.ShowsFile(one),"physical file selects in parent without launching");
       Check(DownloadBridge.LocalSelection(one,source)&&!DownloadBridge.LocalSelection(one,Path.GetDirectoryName(source))
          &&!DownloadBridge.LocalSelection(one+".part",source)&&DownloadBridge.BrowserName("msedge")&&
          !DownloadBridge.BrowserName("explorer"),"download handoff narrow scope");
       await Task.Delay(1500);b.Close();code=0;
      }
     }catch(Exception ex){File.AppendAllText(log,ex.ToString());}
     finally{host.Quit();}
   };
   app.Run();return code;
  }
 }
}
