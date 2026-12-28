// STA fixture with an unstarted dispatcher, matching a cold --folder call.
// No windows, real drive enumeration, preferences or shell changes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Prism {
 internal static partial class FileArt {
  internal static int TestDriveDispatch(){
   var ui=Dispatcher.CurrentDispatcher;
   var cold=new TaskCompletionSource<List<Disk>>();
   var failed=new TaskCompletionSource<List<Disk>>();
   var closing=new TaskCompletionSource<List<Disk>>();
   var success=new ContentControl{Content="loading"};
   var stale=new ContentControl{Content="loading"};
   var unloaded=new ContentControl{Content="loading"};
   var error=new ContentControl{Content="loading"};
   var late=new ContentControl{Content="loading"};
   int calls=0,result=1;
   FrameworkElement Render(List<Disk> rows){
    ui.VerifyAccess();calls++;
    return new Button{Content=rows[0].Name};
   }
   SynchronizationContext.SetSynchronizationContext(null);
   reading=cold.Task;
   var a=FillDrives(success,Render);
   var b=FillDrives(stale,Render);
   var c=FillDrives(unloaded,Render);
   stale.Content="new view";
   unloaded.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
   reading=failed.Task;
   var d=FillDrives(error,Render);
   reading=closing.Task;
   var e=FillDrives(late,Render);
   reading=null;
   var disks=new List<Disk>{new Disk{Path=@"C:\",Name="Fixture"}};
   var timeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(6)};
   timeout.Tick+=(s,args)=>{Console.Error.WriteLine("Drive dispatcher timeout");ui.InvokeShutdown();};
   timeout.Start();
   Task.Run(()=>{
    cold.SetResult(disks);
    failed.SetException(new IOException("synthetic unavailable drive"));
   });
   Task.WhenAll(a,b,c,d).ContinueWith(done=>{
    ui.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
     timeout.Stop();
     try {
      done.GetAwaiter().GetResult();
      if(calls!=1 || !(success.Content is Button button) || (string)button.Content!="Fixture" ||
         button.Dispatcher!=ui || (string)stale.Content!="new view" || (string)unloaded.Content!="loading" ||
         !(error.Content is FrameworkElement message) || message.Dispatcher!=ui)
        throw new Exception("Missing result, stale layout or unexpected dispatcher");
      Console.WriteLine("PASS cold drive completion, failure and stale/unloaded targets");
      result=0;
     } catch(Exception x){Console.Error.WriteLine(x);}
     finally{ui.BeginInvokeShutdown(DispatcherPriority.Background);}
    }));
   });
   Dispatcher.Run();
   closing.SetResult(disks);
   if(!e.Wait(2000) || (string)late.Content!="loading" || result!=0)return 1;
   Console.WriteLine("PASS late result after dispatcher shutdown ignored");
   return 0;
  }
 }
 internal static class DriveDispatchTest {
  [STAThread]public static int Main(){
   Theme.CanSave=false;Theme.Use(2);
   return FileArt.TestDriveDispatch();
  }
 }
}
