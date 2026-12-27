using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Prism
{
    // Context menus collect no clipboard data. Clipboard access, Shell calls
    // and file mutations occur only after an explicit command.
    internal static class FileActions
    {
        const string Effect="Preferred DropEffect";
        static readonly StringComparer Paths=StringComparer.OrdinalIgnoreCase;
        static int busy;
        internal static bool Busy=>Volatile.Read(ref busy)!=0;
        static uint ownCut;
        static readonly Regex Reserved=new Regex(@"^(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³])$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static string[] Selection(string[] items)=>(items??new string[0]).Where(p=>!string.IsNullOrWhiteSpace(p)).Distinct(Paths).ToArray();

        static FrameworkElement Symbol(string key)
        {
            string shape=null;
            switch(key){
                case "copy":shape="M6.5 14H4.5Q3 14 3 12.5V4.5Q3 3 4.5 3H12.5Q14 3 14 4.5V6.5 M10.5 9H19.5Q21 9 21 10.5V19.5Q21 21 19.5 21H10.5Q9 21 9 19.5V10.5Q9 9 10.5 9Z";break;
                case "cut":shape="M9 6a3 3 0 1 1-6 0a3 3 0 1 1 6 0 M9 18a3 3 0 1 1-6 0a3 3 0 1 1 6 0M8.2 8.2 20 20M8.2 15.8 20 4";break;
                case "path":shape="M10 7 12.8 4.2A5 5 0 0 1 19.8 11.2L17 14M14 17 11.2 19.8A5 5 0 0 1 4.2 12.8L7 10M8.5 15.5 15.5 8.5";break;
                case "tab":shape="M3 6Q3 4 5 4H19Q21 4 21 6V18Q21 20 19 20H5Q3 20 3 18ZM3 8H21M12 11V17M9 14H15";break;
                case "preview":shape="M2 12Q12-3 22 12Q12 27 2 12ZM15.5 12A3.5 3.5 0 1 1 8.5 12A3.5 3.5 0 1 1 15.5 12";break;
                case "rename":shape="M4 16L16 4Q17 3 18 4L20 6Q21 7 20 8L8 20L3 21ZM14 6L18 10 M13 20H21";break;
                case "properties":shape="M21 12A9 9 0 1 1 3 12A9 9 0 1 1 21 12 M12 11V16 M12 7.5V8";break;
                default:return UI.Icon(key,18,Theme.Text);
            }
            var surface=new Canvas{Width=24,Height=24,IsHitTestVisible=false};
            surface.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse(shape),Stroke=Theme.Text,StrokeThickness=1.68,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round});
            return new Viewbox{Width=18,Height=18,Child=surface,IsHitTestVisible=false};
        }

        internal static ContextMenu Menu(Window owner,string current,string[] selected,Action refresh,
            Action<string> openTab,Action preview,Action<string> openHere=null,
            Action<string> bookmark=null,Func<string,bool> isFavorite=null,Action<string> reveal=null)
        {
            var list=Selection(selected);bool one=list.Length==1,any=list.Length!=0;
            bool folder=one&&Directory.Exists(list[0]),here=!string.IsNullOrWhiteSpace(current);
            bool editable=any&&!list.Any(IsRoot);
            var menu=new ContextMenu{Background=Brushes.Transparent,BorderThickness=new Thickness(0),
                Padding=new Thickness(0),FontFamily=UI.Font,Foreground=Theme.Text,HasDropShadow=true};
            var border=new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(Math.Min(12,Theme.Radius)));
            border.SetValue(Border.PaddingProperty,new Thickness(6,7,6,7));
            border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            var scroll=new FrameworkElementFactory(typeof(ScrollViewer));
            scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty,ScrollBarVisibility.Auto);
            scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty,ScrollBarVisibility.Disabled);
            scroll.SetValue(FrameworkElement.MaxHeightProperty,Math.Max(120,Platform.Area.Height-40));
            scroll.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            border.AppendChild(scroll);
            menu.Template=new ControlTemplate(typeof(ContextMenu)){VisualTree=border};
            int height=14;
            void Divider(){
                var divider=new FrameworkElementFactory(typeof(Border));
                divider.SetValue(Border.BackgroundProperty,Theme.Line);
                divider.SetValue(FrameworkElement.MarginProperty,new Thickness(8,4,8,4));
                menu.Items.Add(new Separator{Height=9,Template=new ControlTemplate(typeof(Separator)){VisualTree=divider}});
                height+=9;
            }
            void Add(string title,string icon,string key,string cmd,Action doIt=null,bool enabled=true)
            {
                var row=new DockPanel();
                var glyph=UI.Gap(Symbol(icon),9,0,10);DockPanel.SetDock(glyph,Dock.Left);
                row.Children.Add(glyph);
                if(key.Length>0){
                    var shortcut=UI.Gap(UI.T(key,12,Theme.Muted),10,0,10);DockPanel.SetDock(shortcut,Dock.Right);row.Children.Add(shortcut);
                }
                row.Children.Add(UI.T(title,13.5));
                var frame=new FrameworkElementFactory(typeof(Border)){Name="Hot"};
                frame.SetValue(Border.BackgroundProperty,Brushes.Transparent);
                frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
                var content=new FrameworkElementFactory(typeof(ContentPresenter));
                content.SetValue(ContentPresenter.ContentProperty,new TemplateBindingExtension(HeaderedItemsControl.HeaderProperty));
                content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
                frame.AppendChild(content);
                var template=new ControlTemplate(typeof(MenuItem)){VisualTree=frame};
                var focus=new Trigger{Property=MenuItem.IsHighlightedProperty,Value=true};
                focus.Setters.Add(new Setter(Border.BackgroundProperty,Theme.Select,"Hot"));template.Triggers.Add(focus);
                var entry=new MenuItem{Header=row,Height=34,Width=224,Template=template,IsEnabled=enabled,Opacity=enabled?1:.48};
                AutomationProperties.SetName(entry,title);
                entry.Click+=(s,e)=>{
                    e.Handled=true;menu.IsOpen=false;
                    owner.Dispatcher.BeginInvoke(new Action(()=>{
                        if(!owner.IsVisible)return;
                        if(doIt!=null)doIt();else Run(owner,cmd,current,list,refresh);
                    }),DispatcherPriority.Normal);
                };
                menu.Items.Add(entry);height+=34;
            }
            if(one){
                var navigate=openHere??openTab;
                Add("打开","external","Enter","open",folder&&navigate!=null?(Action)(()=>navigate(list[0])):null,!folder||navigate!=null);
                if(reveal!=null)Add("打开所在文件夹","folder","","",()=>reveal(list[0]));
                if(folder&&openTab!=null)Add("在新标签页中打开","tab","","",()=>openTab(list[0]));
                if(folder&&bookmark!=null)Add(isFavorite?.Invoke(list[0])==true?"从收藏中移除":"添加到个人收藏","pin","","",()=>bookmark(list[0]));
                if(!folder){
                    if(preview!=null)Add("快速预览","preview","空格","",preview);
                    Add("打开方式…","grid","","openwith");
                }
                Divider();
            }
            if(any){
                Add("复制","copy","Ctrl+C","copy",null,editable);
                Add("剪切","cut","Ctrl+X","cut",null,editable);
                Add("复制路径","path","Ctrl+Shift+C","path");
                Divider();
                if(one)Add("重命名…","rename","F2","rename",null,editable);
                Add("移入回收站…","trash","Delete","delete",null,editable);
                Divider();
            }else if(here){
                Add("新建文件夹…","folder","Ctrl+Shift+N","new");
                Add("粘贴","papers","Ctrl+V","paste");
                Divider();
            }
            if(!any&&refresh!=null)Add("刷新","refresh","F5","",refresh);
            if(one||(!any&&here))Add("属性","properties","Alt+Enter","properties");
            var glass=new Glass("panel",Math.Min(12,Theme.Radius)){Width=236,Height=height};
            glass.Measure(new Size(236,height));glass.Arrange(new Rect(0,0,236,height));
            menu.Background=new VisualBrush(glass){Stretch=Stretch.Fill};
            return menu;
        }

        static bool IsRoot(string p)
        {
            try{return Paths.Equals(Path.GetPathRoot(p)?.TrimEnd('\\','/'),p.TrimEnd('\\','/'));}
            catch{return true;}
        }
        internal static bool ValidName(string name)
        {
            return !string.IsNullOrWhiteSpace(name)&&name.Length<=255&&name.IndexOfAny(Path.GetInvalidFileNameChars())<0&&
                !name.EndsWith(".")&&!name.EndsWith(" ")&&!Reserved.IsMatch(name.Split('.')[0].TrimEnd());
        }
        static string Ask(Window owner,string initial,bool create,bool folder)
        {
            var dialog=NameDialog(owner,initial,create,folder);
            return dialog.ShowDialog()==true?((TextBox)dialog.Tag).Text:null;
        }
        internal static Window NameDialog(Window owner,string initial,bool create,bool folder)
        {
            var dialog=new Window{Title=create?"新建文件夹":"重命名",Owner=owner,Width=446,Height=207,
                WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,ShowInTaskbar=false,
                ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var box=new TextBox{Text=initial,FontFamily=UI.Font,FontSize=15,Background=Brushes.Transparent,Foreground=Theme.Text,
                CaretBrush=Theme.Text,BorderThickness=new Thickness(0),Padding=new Thickness(0),
                SelectionBrush=Theme.B(Theme.Accent,.5),VerticalContentAlignment=VerticalAlignment.Center};
            AutomationProperties.SetName(box,create?"文件夹名称":"新名称");
            var field=new Border{Child=box,Background=Theme.Hover,CornerRadius=new CornerRadius(8),Height=40,
                BorderBrush=Theme.B(Theme.Accent,.75),BorderThickness=new Thickness(1),Padding=new Thickness(11,0,11,0)};
            var warning=UI.T("",12.5,Theme.Muted);
            var submit=UI.Label(create?"创建":"确定",()=>dialog.DialogResult=true,86,35,true);
            submit.IsDefault=true;
            var cancel=UI.Label("取消",()=>dialog.DialogResult=false,80,35);cancel.IsCancel=true;
            var actions=UI.Row(cancel,UI.Gap(submit,8));actions.HorizontalAlignment=HorizontalAlignment.Right;
            var panel=UI.Col(UI.Row(UI.Icon(create?"folder":"notes",21,Theme.Text),UI.Gap(UI.T(dialog.Title,17,null,true),10)),
                UI.Gap(field,0,20),UI.Gap(warning,1,7),actions);
            panel.Margin=new Thickness(24,23,24,0);warning.Height=24;actions.Margin=new Thickness(0,10,0,0);
            dialog.Content=UI.Surface(new Glass("surface",Math.Min(Theme.Radius,16)),panel);
            void Check(){
                bool valid=ValidName(box.Text);
                submit.IsEnabled=valid&&(create||initial!=box.Text);
                submit.Opacity=submit.IsEnabled?1:.45;
                warning.Text=valid?"":"名称无效。请检查长度、特殊符号、保留名和末尾的空格或句点。";
            }
            box.TextChanged+=(s,e)=>Check();Check();
            dialog.Loaded+=(s,e)=>{
                box.Focus();
                int dot=initial.LastIndexOf('.');
                box.Select(0,create||folder||dot<=0?initial.Length:dot);
            };
            dialog.Tag=box;
            return dialog;
        }

        static void Notify(Window owner,string message)=>FilePrompt.Show(owner,"Prism 文件管理",message);
        internal static bool Run(Window owner,string command,string current,string[] selected,Action refresh)
        {
            if(owner==null||!owner.IsVisible||!owner.Dispatcher.CheckAccess())return false;
            var list=Selection(selected);
            string single=list.Length==1?list[0]:null;
            try{
                if(command=="properties"){
                    string path=list.Length==0?current:single;
                    if(string.IsNullOrEmpty(path))return false;
                    if(!SHObjectProperties(new WindowInteropHelper(owner).Handle,2,path,null))Notify(owner,"无法打开此项目的属性。");
                    return true;
                }
                if(command=="open"||command=="openwith"){
                    if(single==null||!File.Exists(single))return false;
                    if(command=="open"&&owner is Browser browser&&FolderLinks.TryFolder(single,out string target))
                        browser.NavigateTo(target);
                    else if(command=="open"){using(var process=Process.Start(new ProcessStartInfo(single){UseShellExecute=true})){}}
                    else{
                        var info=new OpenAs{Path=single,Flags=0x24};
                        int result=SHOpenWithDialog(new WindowInteropHelper(owner).Handle,ref info);
                        if(result<0&&result!=unchecked((int)0x800704C7))Marshal.ThrowExceptionForHR(result);
                    }
                    return true;
                }
                if(command=="path"&&list.Length>0){Clipboard.SetText(string.Join(Environment.NewLine,list));ownCut=0;return true;}
                if(command=="paste"){
                    var paths=ReadDrop(out bool move,out uint sequence);
                    if(paths.Length==0){Notify(owner,"剪贴板中没有可粘贴的文件或文件夹。");return false;}
                    return Transfer(owner,current,paths,move,refresh,sequence);
                }
                if(command!="new"&&(list.Length==0||list.Any(IsRoot)))return false;
                if(command=="copy"||command=="cut"){
                    var data=new DataObject();
                    var files=new StringCollection();files.AddRange(list);data.SetFileDropList(files);
                    data.SetData(Effect,new MemoryStream(BitConverter.GetBytes(command=="cut"?2:1)));
                    Clipboard.SetDataObject(data,true);
                    ownCut=command=="cut"?GetClipboardSequenceNumber():0;
                    return true;
                }
                if(Volatile.Read(ref busy)!=0){Notify(owner,"请等待当前文件操作完成。");return false;}
                if(command=="delete"){
                    string description=string.Join("\n",list.Take(4).Select(p=>"    "+Path.GetFileName(p)));
                    if(list.Length>4)description+="\n    …";
                    if(!FilePrompt.Show(owner,"移入回收站","将这 "+list.Length+" 个项目移入回收站？\n\n"+description+"\n\n无法回收的项目将保留在原处。","移入回收站"))return false;
                    return Start(owner,refresh,"移入回收站",(h,p)=>Recycle(list));
                }
                if(command=="new"||command=="rename"){
                    bool create=command=="new";
                    if(create&&string.IsNullOrEmpty(current)||!create&&single==null)return false;
                    bool folder=create||Directory.Exists(single);
                    string old=create?"新建文件夹":Path.GetFileName(single);
                    string name=Ask(owner,old,create,folder);
                    if(name==null)return false;
                    if(!folder&&!Paths.Equals(Path.GetExtension(old),Path.GetExtension(name))&&
                        !FilePrompt.Show(owner,"更改文件扩展名","更改扩展名可能导致文件无法正常打开。继续重命名？","继续重命名"))return false;
                    return Start(owner,refresh,create?"创建文件夹":"重命名",(h,p)=>Operate(h,command,current,list,name,p));
                }
                return false;
            }catch(Exception e){Notify(owner,"未能执行此操作。"+e.Message);return false;}
        }
        internal static bool Drop(Window owner,string current,string[] sources,bool move,Action refresh)
        {
            if(owner==null||!owner.IsVisible||!owner.Dispatcher.CheckAccess())return false;
            return Transfer(owner,current,Selection(sources),move,refresh,0);
        }
        static bool Transfer(Window owner,string current,string[] sources,bool move,Action refresh,uint sequence)
        {
            if(sources.Length==0||string.IsNullOrEmpty(current))return false;
            return Start(owner,refresh,move?"移动":"复制",(h,p)=>Operate(h,move?"move":"copy",current,sources,null,p),move?sequence:0);
        }

        internal static bool Revert(Browser owner,FileUndo plan,Action refresh)=>
            Start(owner,refresh,"撤销"+plan.Verb,(h,p)=>plan.Revert());
        static bool Start(Window owner,Action refresh,string verb,Action<IntPtr,FileProgress> operation,uint cut=0)
        {
            IntPtr hwnd=new WindowInteropHelper(owner).Handle;
            if(hwnd==IntPtr.Zero||Interlocked.CompareExchange(ref busy,1,0)!=0)return false;
            var dispatcher=owner.Dispatcher;
            var job=new FileProgress(verb);
            try{
                var worker=new Thread(()=>{
                    string error=null;bool complete=false;
                    try{operation(hwnd,job);complete=true;}
                    catch(OperationCanceledException){}
                    catch(Exception ex){
                        if(ex.HResult!=unchecked((int)0x800704C7)&&ex.HResult!=unchecked((int)0x80270000))
                            error="操作未全部完成，请检查文件和权限。\n"+ex.Message;
                    }
                    finally{Interlocked.Exchange(ref busy,0);}
                    if(dispatcher.HasShutdownStarted)return;
                    dispatcher.BeginInvoke(new Action(()=>{
                        if(complete&&cut!=0&&cut==ownCut)ClearOurMove(cut);
                        if(owner is Browser view)view.EndWork(job,complete,error!=null);
                        if(!owner.IsVisible)return;
                        refresh?.Invoke();
                        if(error!=null)Notify(owner,error);
                    }));
                }){IsBackground=false,Name="Prism Shell"};
                worker.SetApartmentState(ApartmentState.STA);worker.Start();
                if(owner is Browser view)view.BeginWork(job);
                return true;
            }catch{Interlocked.Exchange(ref busy,0);throw;}
        }

        // Read only the documented binary file-list and drop-effect formats.
        // In particular, never deserialize an arbitrary clipboard object.
        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] static extern bool CloseClipboard();
        [DllImport("user32.dll")] static extern bool EmptyClipboard();
        [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterClipboardFormatW(string format);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr h);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern uint DragQueryFileW(IntPtr drop,uint index,StringBuilder path,uint length);
        static string[] ReadDrop(out bool move,out uint sequence)
        {
            move=false;sequence=0;
            if(!OpenClipboard(IntPtr.Zero))throw new IOException("剪贴板暂时被占用，请稍后重试。");
            try{
                var h=GetClipboardData(15);
                if(h==IntPtr.Zero)return new string[0];
                uint count=DragQueryFileW(h,uint.MaxValue,null,0);
                if(count>20000)throw new IOException("请分批粘贴文件。");
                var paths=new string[count];
                for(uint i=0;i<count;i++){
                    uint n=DragQueryFileW(h,i,null,0);
                    if(n==0||n>32767)throw new IOException("剪贴板中的文件路径无效。");
                    var text=new StringBuilder((int)n+1);
                    if(DragQueryFileW(h,i,text,n+1)!=n)throw new IOException("无法读取文件列表。");
                    paths[i]=text.ToString();
                }
                var effect=GetClipboardData(RegisterClipboardFormatW(Effect));
                if(effect!=IntPtr.Zero&&GlobalSize(effect).ToUInt64()>=4){
                    var data=GlobalLock(effect);
                    if(data!=IntPtr.Zero)try{move=(Marshal.ReadInt32(data)&7)==2;}finally{GlobalUnlock(effect);}
                }
                sequence=GetClipboardSequenceNumber();
                return Selection(paths);
            }finally{CloseClipboard();}
        }
        static void ClearOurMove(uint id)
        {
            if(!OpenClipboard(IntPtr.Zero))return;
            try{if(id==GetClipboardSequenceNumber()&&EmptyClipboard())ownCut=0;}
            finally{CloseClipboard();}
        }

        static string Full(string input)
        {
            if(string.IsNullOrEmpty(input)||!Path.IsPathRooted(input)||input.StartsWith(@"\\?\")||input.StartsWith(@"\\.\"))
                throw new IOException("请选择本地或共享文件夹中的项目。");
            string full=Path.GetFullPath(input);
            if(!Paths.Equals(full.TrimEnd('\\'),input.TrimEnd('\\'))||full.IndexOf(':',2)>=0)
                throw new IOException("项目路径无效。");
            return IsRoot(full)?full:full.TrimEnd('\\');
        }
        static string Source(string path)
        {
            string full=Full(path);
            if(IsRoot(full))throw new IOException("不能操作驱动器根目录。");
            if(!File.Exists(full)&&!Directory.Exists(full))throw new FileNotFoundException("项目已移动或不可用。");
            return full;
        }
        internal static void Operate(IntPtr hwnd,string command,string current,string[] selected,string name,FileProgress progress=null)
        {
            bool create=command=="new",rename=command=="rename",move=command=="move";
            if(!create&&!rename&&!move&&command!="copy")throw new ArgumentException("未知的文件操作。");
            var files=create?new string[0]:Selection(selected).Select(Source).ToArray();
            if(!create&&files.Length==0||rename&&files.Length!=1)throw new ArgumentException("请选择项目。");
            var dest=rename?Path.GetDirectoryName(files[0]):Full(current);
            if(!Directory.Exists(dest))throw new DirectoryNotFoundException("目标文件夹不可用。");
            if(create||rename){
                if(!ValidName(name))throw new ArgumentException("名称无效。");
                var target=Path.Combine(dest,name);
                if((File.Exists(target)||Directory.Exists(target))&&!(rename&&Paths.Equals(target,files[0])))
                    throw new IOException("已有同名项目，请选择其他名称。");
            }else{
                foreach(var file in files){
                    if(Paths.Equals(dest,file)||dest.StartsWith(file+"\\",StringComparison.OrdinalIgnoreCase))
                        throw new IOException("不能把文件夹放入自身或其子目录。");
                }
                if(move)files=files.Where(f=>!Paths.Equals(Path.GetDirectoryName(f),dest)).ToArray();
                if(files.Length==0)return;
            }
            FileUndo reversal=progress==null?null:FileUndo.Plan(command,files,dest,name);
            const uint AddUndo=0x20000000,NoLinkedFiles=0x2000,RenameDuplicate=8;
            var refs=new List<object>();
            try{
                var operation=(FileOp)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
                refs.Add(operation);
                if(hwnd!=IntPtr.Zero)operation.SetOwnerWindow(hwnd);
                // Same-folder copy gets the normal Windows "copy" suffix. Other
                // conflicts are handled by Windows; never suppress its prompts.
                uint flags=NoLinkedFiles;
                if(hwnd!=IntPtr.Zero)flags|=AddUndo;
                else flags|=0x00100404; // isolated QA: no progress/error UI, fail on first error
                if(command=="copy"&&files.All(f=>Paths.Equals(Path.GetDirectoryName(f),dest)))flags|=RenameDuplicate;
                operation.SetOperationFlags(flags);
                var destination=Item(dest);refs.Add(destination);
                if(create)operation.NewItem(destination,0x10,name,null,IntPtr.Zero);
                foreach(var file in files){
                    var source=Item(file);refs.Add(source);
                    if(rename)operation.RenameItem(source,name,IntPtr.Zero);
                    else if(move)operation.MoveItem(source,destination,null,IntPtr.Zero);
                    else operation.CopyItem(source,destination,null,IntPtr.Zero);
                }
                uint cookie=0;bool attached=false;
                if(progress!=null)try{operation.Advise(progress,out cookie);attached=true;}catch(COMException){}
                try{operation.PerformOperations();}
                finally{if(attached)try{operation.Unadvise(cookie);}catch(COMException){}}
                operation.GetAnyOperationsAborted(out bool aborted);
                if(aborted)throw new OperationCanceledException();
                if(move&&files.Any(f=>File.Exists(f)||Directory.Exists(f)))throw new OperationCanceledException();
                if(progress!=null)progress.Reversal=reversal?.Confirm();
            }finally{foreach(var obj in refs)Release(obj);}
        }
        static string Recyclable(string path)
        {
            string full=Source(path);
            if(full.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(full)).DriveType!=DriveType.Fixed||
               full.Split('\\').Any(s=>Paths.Equals(s,"$Recycle.Bin")||Paths.Equals(s,"RECYCLER")))
                throw new IOException("仅支持本地固定驱动器上可回收的项目。");
            // A mount point might leave the fixed volume the user selected.
            for(string p=full;!IsRoot(p);p=Path.GetDirectoryName(p)){
                if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("该路径含链接或云占位符，请使用 Windows 资源管理器确认回收方式。");
            }
            return full;
        }
        // RecycleItem is the only destructive entry point. It is a distinct
        // Shell operation from RemoveItem, which is deliberately not exposed.
        static void Recycle(string[] paths)
        {
            var files=paths.Select(Recyclable).ToArray();
            var recycleId=new Guid("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC");
            var iid=typeof(ShellItem).GUID;
            SHGetKnownFolderItem(ref recycleId,0,IntPtr.Zero,ref iid,out ShellItem bin);
            try{
                foreach(string path in files){
                    ShellItem folder=null,file=null,recycled=null;
                    TransferSource transfer=null;
                    try{
                        folder=Item(Path.GetDirectoryName(path));file=Item(path);
                        transfer=BindTransfer(folder);
                        int result=transfer.RecycleItem(file,bin,0x80,out recycled);
                        if(result<0)Marshal.ThrowExceptionForHR(result);
                        if(recycled==null)throw new IOException("Windows 未确认回收结果，已停止后续操作。");
                    }finally{Release(recycled);Release(transfer);Release(file);Release(folder);}
                }
            }finally{Release(bin);}
        }
        static TransferSource BindTransfer(ShellItem folder)
        {
            var bind=new Guid("D5E346A1-F753-4932-B403-4574800E2498");var iid=typeof(TransferSource).GUID;
            folder.BindToHandler(IntPtr.Zero,ref bind,ref iid,out TransferSource transfer);
            return transfer;
        }
        static void Release(object item){if(item!=null&&Marshal.IsComObject(item))Marshal.ReleaseComObject(item);}
        static ShellItem Item(string path)
        {
            var iid=typeof(ShellItem).GUID;
            SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out ShellItem item);return item;
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct OpenAs {public string Path,Class;public uint Flags;}
        [DllImport("shell32.dll",ExactSpelling=true)]static extern int SHOpenWithDialog(IntPtr hwnd,ref OpenAs info);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern bool SHObjectProperties(IntPtr hwnd,uint type,string path,string page);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
        static extern void SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,out ShellItem result);
        [DllImport("shell32.dll",ExactSpelling=true,PreserveSig=false)]
        static extern void SHGetKnownFolderItem(ref Guid folder,uint flags,IntPtr token,ref Guid iid,out ShellItem result);
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ShellItem {
            void BindToHandler(IntPtr ctx,ref Guid handler,ref Guid iid,out TransferSource result);
        }
        [ComImport,Guid("00ADB003-BDE9-45C6-8E29-D09F9353E108"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface TransferSource {
            void Advise();void Unadvise();void SetProperties();void OpenItem();void MoveItem();
            [PreserveSig]int RecycleItem(ShellItem source,ShellItem recycleFolder,uint flags,out ShellItem destination);
        }
        [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface FileOp {
            void Advise([MarshalAs(UnmanagedType.Interface)]IPrismProgress sink,out uint id);void Unadvise(uint id);void SetOperationFlags(uint flags);void SetProgressMessage();void SetProgressDialog();
            void SetProperties();void SetOwnerWindow(IntPtr hwnd);void ApplyPropertiesToItem();void ApplyPropertiesToItems();
            void RenameItem(ShellItem source,[MarshalAs(UnmanagedType.LPWStr)]string name,IntPtr sink);
            void RenameItems();
            void MoveItem(ShellItem source,ShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name,IntPtr sink);
            void MoveItems();
            void CopyItem(ShellItem source,ShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name,IntPtr sink);
            void CopyItems();void Reserved1();void Reserved2();
            void NewItem(ShellItem folder,uint attributes,[MarshalAs(UnmanagedType.LPWStr)]string name,[MarshalAs(UnmanagedType.LPWStr)]string template,IntPtr sink);
            void PerformOperations();void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
        }
    }
}
