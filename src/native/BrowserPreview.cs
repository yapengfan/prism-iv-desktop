using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Prism
{
    internal sealed partial class Browser
    {
        // Limit concurrent decoders across windows. A WIC decode already in
        // native code must finish, but obsolete queued requests can be dropped.
        static readonly SemaphoreSlim decodeSlots=new SemaphoreSlim(2,2);
        static async Task<T> Decode<T>(Func<T> read,CancellationToken token){
            await decodeSlots.WaitAsync(token).ConfigureAwait(false);
            try{return await Task.Run(read,token).ConfigureAwait(false);}
            finally{decodeSlots.Release();}
        }
        Grid preview;
        Action<int> previewPage;
        CancellationTokenSource previewRead;
        void DismissPreview(){
            previewPage=null;catalogBack=null;
            previewRead?.Cancel();previewRead?.Dispose();previewRead=null;
            if(preview==null)return;
            root.Children.Remove(preview);preview=null;WatchVisibility();ResumeOrder();
            if(!ended&&Cascading&&farWidth>0&&inspected==null&&!Dispatcher.HasShutdownStarted)
               Dispatcher.BeginInvoke(new Action(()=>{if(preview==null)RefreshPreviewColumn();}),System.Windows.Threading.DispatcherPriority.Background);
        }
        async void QuickLook(){
            if(ended||tab.Chosen.Count==0)return;
            var entry=cursor>=0&&cursor<visible.Count&&tab.Chosen.Contains(visible[cursor].Location)?visible[cursor]:
                visible.FirstOrDefault(x=>tab.Chosen.Contains(x.Location));
            if(entry==null)return;
            DismissPreview();
            if(detailRead!=null)ReleaseDetail();
            if(cursor<0||cursor>=visible.Count||visible[cursor]!=entry)cursor=visible.IndexOf(entry);
            var shade=preview=new Grid{Background=Theme.B(Colors.Black,.46)};WatchVisibility();
            var panel=Rows(55,-1,51);
            panel.Margin=new Thickness(16,0,16,0);
            var frame=UI.Surface(new Glass("surface",Math.Min(18,Theme.Radius)),panel);
            frame.Background=Brushes.Transparent;
            frame.MaxHeight=520;frame.MaxWidth=730;frame.Margin=new Thickness(38,32,38,32);
            shade.Children.Add(frame);root.Children.Add(shade);
            shade.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==shade)DismissPreview();};
            var cap=Columns(40,-1,75);
            var close=Tool("关闭预览  空格","close",DismissPreview);At(cap,close);
            var name=Label(entry.Name,15,false,true);name.ToolTip=entry.Location;
            At(cap,UI.Gap(name,8,0,9),1);
            At(cap,UI.Label("打开",()=>{DismissPreview();ActivateEntry(entry);},68,31,true),2);
            At(panel,cap);
            var body=new Border{CornerRadius=new CornerRadius(Math.Min(9,Theme.Radius)),
                Background=Theme.B(Theme.Dark?Colors.Black:Colors.White,.22),Padding=new Thickness(12)};
            At(panel,body,0,1);
            var info=UI.Col(FileArt.Icon(entry.Location,entry.Folder,74),
                UI.Gap(Label(entry.Folder?"文件夹":entry.Kind??"文件",14,true),0,16));
            info.HorizontalAlignment=HorizontalAlignment.Center;info.VerticalAlignment=VerticalAlignment.Center;
            ((TextBlock)info.Children[1]).TextAlignment=TextAlignment.Center;body.Child=info;
            var foot=Columns(-1,0,36,36);
            foot.ColumnDefinitions[1].Width=GridLength.Auto;
            var meta=Label((entry.Folder?"":Bytes(entry.Bytes)+"     ")+(entry.Detail??""),12,true);
            At(foot,meta);
            void Step(int delta){Choose(cursor+delta,ModifierKeys.None);Reveal();QuickLook();}
            At(foot,Tool("上一项","left",()=>Step(-1),cursor>0),2);
            At(foot,Tool("下一项","right",()=>Step(1),cursor+1<visible.Count),3);
            At(panel,foot,0,2);
            KeyboardNavigation.SetTabNavigation(frame,KeyboardNavigationMode.Cycle);
            close.Focus();
            previewRead=new CancellationTokenSource();var token=previewRead.Token;
            var controls=UI.Row();At(foot,controls,1);
            void ShowImage(ImageSource image){
                var view=new Image{Source=image,Stretch=Stretch.Uniform};
                body.Child=view;
                bool fit=true;var label=Label("放大",13);
                var resize=UI.Btn(label,"放大或适应窗口",()=>{
                   fit=!fit;label.Text=fit?"放大":"适应";
                   if(fit){
                      if(body.Child is ScrollViewer old)old.Content=null;
                      view.Width=view.Height=double.NaN;body.Child=view;
                   }else{
                      double w=image.Width,h=image.Height;
                      double fitScale=Math.Min(Math.Max(1,body.ActualWidth-24)/w,Math.Max(1,body.ActualHeight-24)/h);
                      double scale=Math.Min(3500/Math.Max(w,h),Math.Max(1,2*fitScale));
                      body.Child=null;view.Width=w*scale;view.Height=h*scale;
                      body.Child=new ScrollViewer{Content=view,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                        HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
                   }
                },55,31,8);
                controls.Children.Add(resize);
            }
            async Task Page(int number){
                if(ended||preview!=shade||token.IsCancellationRequested)return;
                previewPage=null;
                controls.Children.Clear();
                meta.Text="正在读取 PDF…";
                try{
                    var result=await Task.Run(()=>DocumentPreview.Pdf(entry.Location,number,token),token);
                    if(ended||preview!=shade||token.IsCancellationRequested)return;
                    if(result==null){body.Child=info;meta.Text="暂时无法预览此 PDF";return;}
                    previewPage=async delta=>{
                       int page=number+delta;
                       if(page>=0&&page<result.Count)await Page(page);
                    };
                    meta.Text="PDF    "+Bytes(entry.Bytes);
                    controls.Children.Add(Tool("上一页","left",async()=>await Page(number-1),number>0));
                    controls.Children.Add(Label((number+1)+" / "+result.Count+" 页",13));
                    controls.Children.Add(Tool("下一页","right",async()=>await Page(number+1),number+1<result.Count));
                    ShowImage(result.Image);
                }catch(Exception){if(preview==shade){body.Child=info;meta.Text="无法预览，请检查文件是否加密或损坏";}}
            }
            try{
                if(entry.Folder){
                    bool show=hidden;
                    var children=await Task.Run(()=>new DirectoryInfo(entry.Location).EnumerateFileSystemInfos()
                       .Where(i=>{token.ThrowIfCancellationRequested();
                           return (i.Attributes&FileAttributes.System)==0&&(show||(i.Attributes&FileAttributes.Hidden)==0);})
                       .Take(81).Select(i=>new Entry{Name=i.Name,Location=i.FullName,Folder=i is DirectoryInfo}).ToArray(),token);
                    if(ended||preview!=shade||token.IsCancellationRequested)return;
                    meta.Text=(children.Length>80?"前 80 项":children.Length+" 项")+"    "+entry.Detail;
                    var rows=UI.Col();
                    foreach(var child in children.Take(80).OrderByDescending(c=>c.Folder).ThenBy(c=>c.Name)){
                        var row=Columns(35,-1);row.Height=34;
                        At(row,FileArt.Icon(child.Location,child.Folder,20));At(row,Label(child.Name,14),1);
                        rows.Children.Add(row);
                    }
                    if(children.Length==0)body.Child=CenterNote("此文件夹为空");
                    else body.Child=new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
                    return;
                }
                if(entry.Name.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)){OpenCatalog(entry);return;}
                if(Path.GetExtension(entry.Name).Equals(".pdf",StringComparison.OrdinalIgnoreCase)){await Page(0);return;}
                object content=await Decode(()=>ReadPreview(entry,token),token);
                if(ended||preview!=shade||token.IsCancellationRequested)return;
                if(content is ImageSource image)ShowImage(image);
                if(content is string text){
                    string ext=Path.GetExtension(entry.Name).ToLowerInvariant();
                    if(ext==".docx"||ext==".xlsx"||ext==".pptx")
                        meta.Text=(ext==".xlsx"?"首张表格 · 内容摘录":ext==".pptx"?"幻灯片 · 文字摘录":"文档 · 文字摘录")+"    "+Bytes(entry.Bytes);
                    body.Child=new TextBox{Text=text,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,
                        BorderThickness=new Thickness(0),Background=Brushes.Transparent,Foreground=Theme.Text,
                        FontSize=14,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
                }else if(content==null)meta.Text="此格式或大小暂不支持预览    "+Bytes(entry.Bytes);
            }catch(Exception){if(preview==shade)meta.Text="无法预览此文件";}
        }
        static object ReadColumnPreview(Entry e,int width,int height,CancellationToken token){
            token.ThrowIfCancellationRequested();
            if(!LocalPreview(e.Location))return null;
            return ReadPart(e,Math.Max(1,Math.Min(1024,width)),Math.Max(1,Math.Min(1024,height)),1800,false,token);
        }
        static object ReadPreview(Entry e,CancellationToken token=default)=>ReadPart(e,1024,1024,32768,true,token);
        static object ReadPart(Entry e,int width,int height,int chars,bool full,CancellationToken token){
            token.ThrowIfCancellationRequested();
            string ext=Path.GetExtension(e.Name).ToLowerInvariant();
            switch(ext){
             case ".docx":case ".xlsx":case ".pptx":case ".zip":
                return full?DocumentPreview.Contents(e.Location,ext,token):null;
             case ".png":case ".jpg":case ".jpeg":case ".gif":case ".bmp":case ".webp":case ".tif":case ".tiff":case ".ico":
                if(e.Bytes>24*1024*1024)return null;
                using(var file=File.Open(e.Location,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    if(file.Length>24*1024*1024)return null;
                    var source=BitmapFrame.Create(file,BitmapCreateOptions.DelayCreation|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
                    int w=source.PixelWidth,h=source.PixelHeight;
                    if(w<1||h<1||(long)w*h>64000000)return null;
                    token.ThrowIfCancellationRequested();
                    file.Position=0;
                    var picture=new BitmapImage();
                    picture.BeginInit();picture.CacheOption=BitmapCacheOption.OnLoad;
                    if((long)w*height>=(long)h*width)picture.DecodePixelWidth=Math.Min(w,width);
                    else picture.DecodePixelHeight=Math.Min(h,height);
                    picture.StreamSource=file;
                    picture.EndInit();token.ThrowIfCancellationRequested();picture.Freeze();return picture;
                }
             case ".txt":case ".md":case ".ini":case ".xml":case ".cs":case ".json":case ".html":case ".css":
             case ".csv":case ".tsv":case ".py":case ".js":case ".log":case ".yml":case ".yaml":
                using(var file=File.Open(e.Location,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var reader=new StreamReader(file,true)){
                    const string more="\n\n… 仅预览前 32,768 个字符";
                    int length=0;var buffer=new char[chars+(full?more.Length:0)];
                    while(length<chars){
                        token.ThrowIfCancellationRequested();
                        int n=reader.Read(buffer,length,chars-length);
                        if(n==0)break;
                        length+=n;
                    }
                    bool tail=full&&length==chars&&reader.Peek()>=0;
                    if(length>0&&char.IsHighSurrogate(buffer[length-1]))--length;
                    if(tail){more.CopyTo(0,buffer,length,more.Length);length+=more.Length;}
                    return new string(buffer,0,length);
                }
             default:return null;
            }
        }
    }
}
