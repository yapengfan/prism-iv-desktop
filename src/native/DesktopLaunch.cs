using System;
using System.Globalization;
using System.Threading;

namespace Prism {
 // Only our own login shortcut uses these arguments. A manual launch always
 // bypasses the delay. File routing, the taskbar guard and smoke tests keep
 // their existing entry points.
 internal sealed class LoginPlan {
  internal static readonly int[] Delays={0,5,10,30};
  internal readonly int Seconds;
  internal readonly bool Silent;
  internal LoginPlan(int seconds,bool silent){
   if(Array.IndexOf(Delays,seconds)<0)throw new ArgumentOutOfRangeException(nameof(seconds));
   Seconds=seconds;Silent=silent;
  }
  internal string Arguments=>"--login --delay="+Seconds.ToString(CultureInfo.InvariantCulture)+(Silent?" --silent":"");
  internal static LoginPlan Parse(string[] args){
   if((args.Length!=2&&args.Length!=3)||args[0]!="--login"||
      (args.Length==3&&args[2]!="--silent"))return null;
   foreach(int s in Delays)
    if(args[1]=="--delay="+s.ToString(CultureInfo.InvariantCulture))return new LoginPlan(s,args.Length==3);
   return null;
  }
 }

 internal static class DesktopLaunch {
  // Elect before waiting. A second login command never requests the control
  // center. A deliberate manual launch signals this wait immediately.
  internal static int Start(string key,LoginPlan login,Func<EventWaitHandle,bool,int> run,
                             EventWaitHandle restore=null,bool requestRestore=false){
   using(var gate=new Mutex(true,key,out var first))
   using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,key+".Board")){
    if(!first){
     if(requestRestore)restore?.Set();
     else if(login==null)show.Set();
     return 0;
    }
    try{
     if(login!=null&&login.Seconds!=0){
      var signals=restore==null?new WaitHandle[]{show}:new WaitHandle[]{show,restore};
      int which=WaitHandle.WaitAny(signals,login.Seconds*1000);
      if(which==WaitHandle.WaitTimeout)return run(show,login.Silent);
      if(which==1){restore.Set();return run(show,true);}
      // Replay the user's explicit request once the dispatcher is ready.
      show.Set();
      return run(show,true);
     }
     return run(show,login!=null&&login.Silent);
    }finally{gate.ReleaseMutex();}
   }
  }
 }
}
