namespace Prism {
 internal enum PresetMode { Light, Recommended, Complete }

 // Presets are starting points, not locks. Persist the normal editable settings
 // so existing public installations and subsequent manual tweaks keep working.
 internal sealed class DesktopPreset {
  internal const int DefaultPalette=2;
  internal readonly PresetMode Mode;
  internal readonly Theme.Paint Ink;
  internal readonly int Radius,Scale;
  internal readonly bool Dock;
  internal DesktopPreset(PresetMode mode=PresetMode.Recommended,int palette=DefaultPalette,bool dark=true){
   Mode=mode;
   Dock=mode!=PresetMode.Light;
   Ink=new Theme.Paint(palette,dark,Dock?4:2,true);
   Radius=10;Scale=90;
  }

  // File routing, login, pin order, hotkeys and Windhawk are independent of
  // appearance. Complete uses the same finish and opens the optional guide.
  internal void Apply(){
   Theme.Use(Ink.Palette);Theme.Dark=Ink.Night;
   Theme.Radius=Radius;Theme.Frost=Ink.Frost;Theme.Duo=Ink.Duo;
   Theme.Scale=Scale;Theme.DockIconSize=100;Theme.FileSize=100;
   Theme.DockStatus=true;Theme.BlendDock=true;Theme.Avoid=3;
   Theme.ReplaceBar=Dock;Theme.OuterEdges=Dock?1:0;Theme.DesktopOutline=Dock;
   Theme.Motion=Dock;Theme.FunnelEnabled=Dock;
   Theme.PowerSave=true;Theme.Adaptive=true;
  }

  internal bool Save(bool reapply){
   if(!Theme.PublicFolder(Theme.SettingsPath)||Theme.Configured!=reapply)return false;
   // No nested message loop or shell work until the atomic settings write
   // succeeds. Restore in-memory values on failure, even in an existing session.
   int index=Theme.Index,radius=Theme.Radius,frost=Theme.Frost,scale=Theme.Scale,avoid=Theme.Avoid,
       icons=Theme.DockIconSize,files=Theme.FileSize,edges=Theme.OuterEdges;
   bool dark=Theme.Dark,duo=Theme.Duo,status=Theme.DockStatus,blend=Theme.BlendDock,
        dock=Theme.ReplaceBar,outline=Theme.DesktopOutline,motion=Theme.Motion,
        funnel=Theme.FunnelEnabled,power=Theme.PowerSave,adaptive=Theme.Adaptive,
        shortcut=Theme.WinE,writable=Theme.CanSave;
   Apply();
   if(!reapply)Theme.WinE=false;
   Theme.Configured=true;Theme.CanSave=true;Theme.SavePreset();
   if(Theme.CanSave)return true;
   Theme.Use(index);Theme.Dark=dark;Theme.Radius=radius;Theme.Frost=frost;Theme.Duo=duo;
   Theme.Scale=scale;Theme.DockIconSize=icons;Theme.FileSize=files;
   Theme.DockStatus=status;Theme.BlendDock=blend;Theme.Avoid=avoid;
   Theme.ReplaceBar=dock;Theme.OuterEdges=edges;Theme.DesktopOutline=outline;
   Theme.Motion=motion;Theme.FunnelEnabled=funnel;
   Theme.PowerSave=power;Theme.Adaptive=adaptive;Theme.WinE=shortcut;
   Theme.Configured=reapply;Theme.CanSave=writable;
   return false;
  }
 }
}
