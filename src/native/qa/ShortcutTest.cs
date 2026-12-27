using System;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Threading;
namespace Prism {
 internal static class ShortcutTest {
  [StructLayout(LayoutKind.Explicit,Size=40)]struct Key {
   [FieldOffset(0)]public int Type;
   [FieldOffset(8)]public ushort Id;
   [FieldOffset(10)]public ushort Code;
   [FieldOffset(12)]public int Flags;
  }
  [DllImport("user32.dll")]static extern uint SendInput(uint count,Key[] p,int size);
  [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref long n);
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern short GetAsyncKeyState(int k);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
  static string Foreground(){GetWindowThreadProcessId(GetForegroundWindow(),out int pid);return Process.GetProcessById(pid).ProcessName;}
  static void Test(bool result,string description){
   if(!result)throw new Exception(description);
   Console.WriteLine("PASS "+description);
  }
  [STAThread]static int Main(string[] args){
   bool held=false;
   Test(FilesShortcut.Decide(ref held,false,false,false,false)==FilesShortcut.Route.Pass,"plain E");
   Test(FilesShortcut.Decide(ref held,false,true,true,false)==FilesShortcut.Route.Pass,"extra modifiers");
   Test(FilesShortcut.Decide(ref held,false,true,false,true)==FilesShortcut.Route.Pass,"E already down before Win");
   Test(FilesShortcut.Decide(ref held,false,true,false,false)==FilesShortcut.Route.Open,"Win+E requested");
   for(int i=0;i<80;i++)if(FilesShortcut.Decide(ref held,false,true,false,false)!=FilesShortcut.Route.Consume)throw new Exception("held");
   Test(FilesShortcut.Decide(ref held,true,false,false,false)==FilesShortcut.Route.Pass&&!held,"release after auto-repeat");
   Test(FilesShortcut.Decide(ref held,false,false,false,false)==FilesShortcut.Route.Pass,"plain E after release");
   if(args.Length!=1||args[0]!="--own-window")return 0;
   long check=8;
   if(!GetLastInputInfo(ref check)||unchecked(Environment.TickCount-(int)(check>>32))<5500||Foreground()!="ChatGPT")return 4;
   int n=0;
   using(var window=new Form{Text="Prism · Win+E",ShowInTaskbar=false,StartPosition=FormStartPosition.CenterScreen})
   using(var shortcut=new FilesShortcut(()=>{n++;return null;})){
    window.Show();window.Activate();
    for(int i=0;i<50;i++){Application.DoEvents();Thread.Sleep(10);}
    long last=8;
    if(!shortcut.Ready||GetForegroundWindow()!=window.Handle||!GetLastInputInfo(ref last)||last!=check||Control.MouseButtons!=MouseButtons.None)return 5;
    foreach(int k in new[]{16,17,18,91,92,69})if(GetAsyncKeyState(k)<0)return 6;
    var a=new Key{Type=1,Id=91,Code=91,Flags=1};var b=new Key{Type=1,Id=69,Code=18};
    var c=b;c.Flags=2;var d=a;d.Flags=3;
    var seq=new[]{a,b,b,b,c,d};
    uint sent=SendInput((uint)seq.Length,seq,40);
    if(sent!=seq.Length){if(sent>0)SendInput(2,new[]{c,d},40);return 7;}
    string fg="";
    for(int i=0;i<142;i++){
      Application.DoEvents();Thread.Sleep(10);
      string name=Foreground();if(name!=fg){fg=name;Console.WriteLine("foreground="+fg);}
    }
    Console.WriteLine("calls="+n);
    return n==1&&GetForegroundWindow()==window.Handle?0:9;
   }
  }
 }
}
