using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace Prism
{
    internal sealed partial class Browser
    {
        bool InBin=>current==RecycleStore.Location;
        Button binRestore,binEmpty;
        bool restoring;
        bool BinReady=>InBin&&!loading&&!restoring&&!ended&&failure=="";
        bool CanEmpty=>BinReady&&contents.Count>0&&tab.Query.Length==0&&tab.Group==0&&visible.Count==contents.Count;

        // A row key is local to this enumeration. Never expose the original path
        // or the shell's private item identifier to filesystem commands.
        static async Task<List<Entry>> ReadBin(CancellationToken token){
            var records=await RecycleStore.ReadAsync().ConfigureAwait(false);
            var rows=new List<Entry>(records.Count);
            foreach(var item in records){
                token.ThrowIfCancellationRequested();
                rows.Add(new Entry{Name=item.Name??"未命名项目",Location="bin:"+rows.Count,Recycled=item});
            }
            return rows;
        }

        void BinHeader(){
            body.RowDefinitions[3].Height=new GridLength(44);
            var row=Columns(-1,108,122);
            At(row,UI.Gap(Label("名称与原位置",12,true),10));
            binRestore=ActionKey("还原所选项目",UI.Row(UI.Icon("undelete",16,Theme.Muted),
                UI.Gap(Label("还原所选",13),5)),RestoreSelected,104,32);
            binRestore.ToolTip="将所选项目还原到原位置";
            At(row,binRestore,1);
            binEmpty=ActionKey("清空回收站",UI.Row(UI.Icon("trash",17,Theme.Text),
                UI.Gap(Label("清空回收站",13,false,true),6)),EmptyBin,120,32);
            ToolTipService.SetShowOnDisabled(binEmpty,true);
            At(row,binEmpty,2);
            head.Content=new Border{Child=row,BorderBrush=Theme.Line,BorderThickness=new Thickness(0,0,0,1)};
            UpdateBinRestore();
        }
        void OpenSystemBin()=>Explorer(RecycleStore.Location);

        void UpdateBinRestore(){
            if(binRestore==null||binEmpty==null)return;
            binRestore.IsEnabled=BinReady&&tab.Chosen.Count>0;
            binRestore.Opacity=binRestore.IsEnabled?1:.4;
            binEmpty.IsEnabled=CanEmpty;
            binEmpty.Opacity=binEmpty.IsEnabled?1:.45;
            binEmpty.ToolTip=tab.Query.Length>0?"请先退出筛选，再清空回收站":contents.Count==0?"回收站为空":"永久删除所有驱动器回收站中的项目";
        }
        Button BinButton(Entry entry,int index){
            var item=entry.Recycled;
            bool compact=contentWidth<480;
            var grid=Columns(ListIconSize+22,-1,compact?0:162);
            var icon=UI.Icon(item.Folder?"folder":"papers",ListIconSize,Theme.Muted);
            At(grid,icon);
            var info=Rows(24,19);
            At(info,Label(entry.Name,14));
            At(info,Label(item.Original??"",12,true),0,1);
            At(grid,UI.Gap(info,2,0,12),1);
            if(!compact){
                var meta=Rows(24,19);
                At(meta,Label(item.Deleted??"",12,true));
                At(meta,Label(item.Size??"",12,true),0,1);
                At(grid,meta,2);
            }
            var button=ActionKey(entry.Name,grid,()=>Choose(index,Keyboard.Modifiers),double.NaN,RowHeight);
            button.Tag=index;
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.ToolTip=string.Join("\n",entry.Name,item.Original,item.Deleted,item.Size).TrimEnd();
            button.MouseRightButtonUp+=(s,e)=>{
                e.Handled=true;
                if(!tab.Chosen.Contains(entry.Location))Choose(index,ModifierKeys.None);
                BinMenu(button);
            };
            Highlight(button);
            return button;
        }
        void BinMenu(FrameworkElement owner){
            Menu(owner,add=>{
                BinCommands(add);
                add("打开系统回收站",OpenSystemBin);
            });
        }
        void BinCommands(Action<string,Action> add){
            if(BinReady&&tab.Chosen.Count>0)add("还原所选项目",RestoreSelected);
            add("刷新                  F5",Reload);
            if(CanEmpty)add("清空回收站…",EmptyBin);
        }
        // File commands must not receive virtual shell identities. Keyboard
        // selection operates on the filtered set, never on hidden rows.
        bool HandleBinKey(Key k,ModifierKeys modifiers,KeyEventArgs e){
            if(k==Key.Enter||k==Key.Space)return true;
            if(k==Key.A&&modifiers==ModifierKeys.Control){
                if(BinReady){
                    tab.Chosen.Clear();tab.Chosen.UnionWith(visible.Select(v=>v.Location));
                    if(cursor<0&&visible.Count>0)cursor=anchor=0;
                    UpdateSelection();
                }
                e.Handled=true;return true;
            }
            if(k==Key.Delete||k==Key.F2||((modifiers&ModifierKeys.Control)!=0&&
                (k==Key.A||k==Key.C||k==Key.X||k==Key.V||k==Key.N))){
                e.Handled=true;return true;
            }
            return false;
        }
        void RestoreSelected()=>ChangeBin(false);
        void EmptyBin()=>ChangeBin(true);
        async void ChangeBin(bool empty){
            if(!BinReady||Working||press!=null||empty&&!CanEmpty)return;
            var source=tab;
            RecycleStore.Entry[] Entries()=>(empty?contents.AsEnumerable():
                visible.Where(row=>tab.Chosen.Contains(row.Location))).Select(row=>row.Recycled).ToArray();
            var target=Entries();
            if(target.Length==0)return;
            string title=empty?"清空回收站":"还原所选项目";
            string text=empty?$"将永久删除所有驱动器回收站中的 {target.Length:N0} 个项目。此操作无法撤销。":
                target.Length==1?"将“"+target[0].Name+"”还原到原位置？\n\n"+target[0].Original:
                $"将所选的 {target.Length:N0} 个项目还原到各自的原位置？\n\n"+
                String.Join("\n",target.Take(4).Select(entry=>entry.Name))+(target.Length>4?"\n…":"");
            if(!FilePrompt.Show(this,title,text,empty?"永久清空":"还原",empty)||
                source!=tab||!BinReady||Working||empty&&!CanEmpty||!target.SequenceEqual(Entries()))return;
            restoring=true;UpdateBinRestore();
            status.Text=empty?"正在清空回收站…":"正在还原…";
            string error=null;
            try{
                if(empty)await RecycleStore.EmptyAsync(target,new WindowInteropHelper(this).Handle);
                else await RecycleStore.RestoreAsync(target);
            }catch(InvalidOperationException ex){error=ex.Message;}
            catch(Exception){error="Windows 未能完成操作，请刷新后检查或打开系统回收站。";}
            finally{restoring=false;}
            if(ended)return;
            if(InBin)Reload();
            if(error!=null)FilePrompt.Show(this,title,error);
        }
    }
}
