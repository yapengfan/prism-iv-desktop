using System;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

[assembly: AssemblyTitle("Prism IV Desktop")]
[assembly: AssemblyInformationalVersion("2.3.4")]
[assembly: AssemblyCopyright("Copyright (c) 2026 yapengfan and Prism IV Desktop contributors")]
[assembly: AssemblyProduct("Prism IV Desktop")]
[assembly: AssemblyDescription("桌面工具栏 · 窗口总览 · 文件管理")]
[assembly: AssemblyVersion("2.3.4.0")]
[assembly: AssemblyFileVersion("2.3.4.0")]

namespace Prism {
 internal static class Program {
  // Isolate requests from other portable copies. A separate cross-version
  // lease below protects the shared Windows shell itself.
  internal static string SessionKey(string path){
    using(var hash=SHA256.Create()){
      byte[] data=hash.ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant()));
      return @"Local\PrismIV.Desktop.23."+BitConverter.ToString(data,0,12).Replace("-","");
    }
  }
  static int Standalone(bool preview){
    Theme.CanSave=!preview;
    if(!preview){
      if(!Theme.PublicFolder(Theme.SettingsPath)){
        MessageBox.Show("此目录已有其他版本的数据，或设置不可读。请用原版本恢复。","Prism IV Desktop");
        return 4;
      }
      Theme.Load();
    }
    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
    try{
     if(preview){new FirstRun(true).ShowDialog();return 0;}
     var sheet=new RecoveryWindow(RecoveryPlan.ForUser(new ShellLink(false),null));
     sheet.ShowDialog();return sheet.Completed?0:3;
    }finally{app.Shutdown();}
  }
  [STAThread]
  public static int Main(string[] args){
    if(args.Length>0&&args[0]=="--bar-guard")return TaskbarSession.Guard(args);
    if(args.Length>0&&args[0]=="--files-show")return args.Length==1?FileRoute.Open(null,false,FileRoute.Show):2;
    if(args.Length>0&&args[0]=="--folder-group")
     return args.Length==2&&int.TryParse(args[1],out var group)&&group>=0&&group<=7?
       FileRoute.Open(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),false,FileRoute.Group+group):2;
    if(args.Length==2&&args[0]=="--select")return FileRoute.Open(args[1],true);
    if(args.Length>0&&args[0]=="--folder")return args.Length<=2?FileRoute.Open(args.Length==1?null:args[1]):2;
    if(args.Length==1&&args[0]=="--files-restore")
      return Theme.PublicFolder(Theme.SettingsPath)&&FolderDefault.RestoreLegacy()==null?0:4;
    bool smoke=args.Length==1&&args[0]=="--smoke";
    bool restore=args.Length==1&&args[0]=="--restore";
    if(args.Length==1&&args[0]=="--preview")return Standalone(true);
    var login=LoginPlan.Parse(args);
    if(args.Length>0&&!smoke&&!restore&&login==null)return 2;
    string key=SessionKey(typeof(Program).Assembly.Location)+(smoke?"."+Guid.NewGuid().ToString("N"):"");
    using(var recovery=new EventWaitHandle(false,EventResetMode.AutoReset,key+".Recover")){
      return DesktopLaunch.Start(key,login,(show,quiet)=>{
        if(restore||recovery.WaitOne(0))return Standalone(false);
        return Launch(show,smoke,quiet,login!=null,recovery);
      },recovery,restore);
    }
  }
  static int Launch(EventWaitHandle show,bool smoke,bool quiet,bool atLogin,EventWaitHandle recovery){
    try{
     if(smoke)return Run(show,true,quiet,atLogin,recovery,null);
     using(var lease=new Mutex(false,@"Local\WindUI.PrismIV.1",out bool available)){
       string blocked=available?null:"另一个 Prism 桌面正在运行。退出后再启用此版本。";
       if(Environment.OSVersion.Version.Build<22000)
         blocked="此版本支持 Windows 11。当前只提供外观预览。";
       if(!Theme.PublicFolder(Theme.SettingsPath))
         blocked="此目录已有其他版本的数据或设置不可读。请解压到新的空目录。";
       if(blocked!=null&&atLogin)return 0;
       return Run(show,false,quiet,atLogin,recovery,blocked);
     }
    }
    catch(Exception e){
      if(!smoke&&!quiet)MessageBox.Show("无法启动 Prism。请将压缩包完整解压到本地文件夹后重试。\n"+e.GetType().Name,"Prism IV");
      return 1;
    }
  }
  static int Run(EventWaitHandle show,bool smoke,bool quiet,bool atLogin,EventWaitHandle recovery,string blocked){
    if(smoke){Theme.CanSave=false;Theme.DockStatus=true;}else if(blocked==null)Theme.Load();
    if(!smoke&&atLogin&&!Theme.Configured)return 0;
    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
    Host host=null;
    int code=0;
    var watch=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(7000)};
    RegisteredWaitHandle request=null,restoreRequest=null;
    watch.Tick+=(s,e)=>{
      watch.Stop();host.Quit();
    };
    app.DispatcherUnhandledException+=(s,e)=>{
      if(code!=0)return;
      code=2;e.Handled=true;watch.Stop();
      if(!smoke)MessageBox.Show("Prism 遇到错误，即将退出。Windows 原有任务栏仍可使用。\n"+e.Exception.GetType().Name,"Prism IV");
      if(host!=null)host.Quit();else app.Shutdown();
    };
    app.Exit+=(s,e)=>{request?.Unregister(null);restoreRequest?.Unregister(null);host?.ReleaseBar();};
    app.Startup+=(s,e)=>{
      bool first=!smoke&&!Theme.Configured;
      bool guide=false;
      if(first||blocked!=null){
       var welcome=new FirstRun(false,blocked);
       welcome.ShowDialog();
       if(!welcome.Accepted){app.Shutdown();return;}
       guide=welcome.Choice.Mode==PresetMode.Complete;
      }
      // An in-place upgrade can still own a legacy Windows folder command.
      // Previews, standalone file windows and cancelled setup never migrate.
      if(!smoke)FolderDefault.RestoreLegacy();
      host=new Host(smoke);
      host.Start(quiet);
      if(smoke)watch.Start();
      else request=ThreadPool.RegisterWaitForSingleObject(show,(state,timedOut)=>{
        if(!app.Dispatcher.HasShutdownStarted)try{
         app.Dispatcher.BeginInvoke(new Action(()=>{if(!app.Dispatcher.HasShutdownStarted)host.Resume();}));
        }catch(InvalidOperationException){}
      },null,Timeout.Infinite,false);
      if(!smoke){
       restoreRequest=ThreadPool.RegisterWaitForSingleObject(recovery,(state,timedOut)=>{
        if(!app.Dispatcher.HasShutdownStarted)try{
         app.Dispatcher.BeginInvoke(new Action(()=>{if(!app.Dispatcher.HasShutdownStarted)host.OpenRecovery();}));
        }catch(InvalidOperationException){}
       },null,Timeout.Infinite,false);
       if(guide)host.OpenBoard(Board.PresetsTab);
       else if(first&&!Theme.ReplaceBar)host.OpenBoard(4);
      }
      if(!smoke&&!quiet&&!guide){
       if(Theme.ReplaceBar)host.Message("点击 Dock 的上箭头可查看系统托盘。再次打开 Prism 可切回原生任务栏。");
       else if(atLogin)host.Message("Prism 已启动。可从系统托盘打开控制中心。");
      }
    };
    app.Run();
    return code;
  }
 }
}
