using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Prism
{
    internal static class FileActionsTest
    {
        static void Check(bool condition,string note){if(!condition)throw new Exception(note);}
        static void ExpectFailure(Action action)
        {
            try{action();}catch(IOException){return;}catch(ArgumentException){return;}
            throw new Exception("Should reject request");
        }
        static void Layout(Window parent,string temp,string[] names,string expected,bool capture)
        {
            var menu=FileActions.Menu(parent,temp,names,()=>{},s=>{},()=>{},s=>{});
            var labels=menu.Items.OfType<MenuItem>().Select(b=>AutomationProperties.GetName(b)).ToArray();
            Check(labels.Contains(expected),"menu missing "+expected);
            menu.ApplyTemplate();menu.Measure(new Size(400,800));
            var size=menu.DesiredSize;
            menu.Arrange(new Rect(size));menu.UpdateLayout();
            Check(size.Width>=214&&size.Height>60,"menu size "+size);
            var dest=new RenderTargetBitmap((int)Math.Ceiling(size.Width),(int)Math.Ceiling(size.Height),96,96,PixelFormats.Pbgra32);
            dest.Render(menu);
            if(capture){
                var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(dest));
                using(var ms=new MemoryStream()){enc.Save(ms);Console.WriteLine(Convert.ToBase64String(ms.ToArray()));}
            }
        }
        static void Heading(bool create,bool capture)
        {
            var dialog=FileActions.NameDialog(null,create?"新建文件夹":"会议纪要.docx",create,create);
            var target=(FrameworkElement)dialog.Content;
            var name=(TextBox)dialog.Tag;
            if(!create)name.Text="附件?.pdf";
            var size=new Size(dialog.Width,dialog.Height);
            target.Measure(size);target.Arrange(new Rect(size));target.UpdateLayout();
            var actions=((StackPanel)((Grid)target).Children[1]).Children.OfType<StackPanel>().Last();
            var ok=actions.Children.OfType<Button>().Last();
            Check(ok.IsEnabled==create,"name dialog validation");
            if(capture){
                var bitmap=new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);bitmap.Render(target);
                var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bitmap));
                using(var ms=new MemoryStream()){enc.Save(ms);Console.WriteLine(Convert.ToBase64String(ms.ToArray()));}
            }
            name.Text="说明文件2026";
            Check(ok.IsEnabled,"valid new name");dialog.Close();
        }
        [STAThread] public static int Main(string[] args)
        {
            string qa=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            var dir=new DirectoryInfo(qa);
            Check(dir.Name=="qa"&&dir.Parent?.Name=="native"&&dir.Parent.Parent?.Name=="src","isolated QA location");
            string temp=Path.GetFullPath(Path.Combine(qa,"ActionTest-"+Guid.NewGuid().ToString("N")));
            Check(Path.GetDirectoryName(temp)==qa&&!Directory.Exists(temp),"new private sandbox");
            Directory.CreateDirectory(temp);
            try{
                string sample=Path.Combine(temp,"测试一.txt"),other=Path.Combine(temp,"已存在.txt");
                File.WriteAllText(sample,"one");File.WriteAllText(other,"keep");
                foreach(var bad in new[]{"", " ", ".", "..", "a.", "a ", "COM1.txt","con","COM².","LPT9.tmp","AUX .bin","a\\b","C:alt","a/b","nul.exe"})
                    Check(!FileActions.ValidName(bad),"forbidden "+bad);
                foreach(var good in new[]{"🔹 01 导航.docx","演示文稿","试验 (2)",".gitignore","AUXILIARY.txt"})
                    Check(FileActions.ValidName(good),"permitted "+good);
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var parent=new Window();Theme.CanSave=false;Theme.Use(0);
                Layout(parent,temp,new[]{sample},"快速预览",args.Contains("file"));
                Layout(parent,temp,new[]{sample,other},"复制路径",false);
                Layout(parent,temp,new string[0],"新建文件夹…",false);
                Heading(false,args.Contains("file"));
                Theme.Use(7);Layout(parent,temp,new[]{temp},"在新标签页中打开",args.Contains("folder"));
                Heading(true,args.Contains("folder"));
                Console.WriteLine("PASS names, file, folder, multi-select, empty menus");
                void Act(string verb,string current,string src,string name=null)=>FileActions.Operate(IntPtr.Zero,verb,current,src==null?new string[0]:new[]{src},name);
                ExpectFailure(()=>Act("rename",temp,sample,"已存在.txt"));
                ExpectFailure(()=>Act("new",temp,null,".."));
                ExpectFailure(()=>Act("delete",temp,sample));
                Check(File.ReadAllText(other)=="keep"&&File.ReadAllText(sample)=="one","collision protection");
                string sub=Path.Combine(temp,"样本"),renamed=Path.Combine(temp,"改名.txt");
                Act("new",temp,null,"样本");Check(Directory.Exists(sub),"new");
                ExpectFailure(()=>Act("new",temp,null,"样本"));
                ExpectFailure(()=>Act("move",sub,sub));
                Act("rename",temp,sample,"改名.txt");Check(!File.Exists(sample)&&File.ReadAllText(renamed)=="one","rename");
                Act("copy",sub,renamed);Check(File.ReadAllText(Path.Combine(sub,"改名.txt"))=="one"&&File.Exists(renamed),"copy");
                Act("move",sub,other);Check(File.ReadAllText(Path.Combine(sub,"已存在.txt"))=="keep"&&!File.Exists(other),"move");
                Console.WriteLine("PASS Windows Shell new, collision and recursion guards, rename, copy, move");
                // Bind the sandbox folder only. No RecycleItem, clipboard or system UI calls.
                var cls=typeof(FileActions);
                object Call(string method,object x)=>cls.GetMethod(method,BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new[]{x});
                var folder=Call("Item",temp);
                try{var handler=Call("BindTransfer",folder);Check(handler!=null,"ITransferSource");Marshal.ReleaseComObject(handler);}
                finally{Marshal.ReleaseComObject(folder);}
                Console.WriteLine("PASS ITransferSource binding (no recycle request)");
                return 0;
            }catch(Exception e){Console.WriteLine(e);return 1;}
            finally{
                if(Path.GetDirectoryName(Path.GetFullPath(temp))==qa && Path.GetFileName(temp).StartsWith("ActionTest-"))
                    Directory.Delete(temp,true);
            }
        }
    }
}
