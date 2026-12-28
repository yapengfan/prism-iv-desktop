using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Prism
{
    internal sealed partial class Browser
    {
        // The viewport owns capture. Replacing a virtualized button during a
        // scroll must not interrupt either a band selection or an outgoing drag.
        sealed class Press
        {
            public Point Start, Current;
            public int Index, Cursor, Anchor;
            public ModifierKeys Mods;
            public HashSet<string> Before;
            public bool Drawing;
            public Rect Range=Rect.Empty;
        }
        Press press;
        Canvas selectionLayer;
        Rectangle selectionBand;
        readonly DispatcherTimer edgeScroll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(35)};
        double CellWidth=>Math.Max(90,(contentWidth-nearWidth-farWidth-(nearWidth>0?6:0)-19)/tileColumns);

        void WirePointer(){
            selectionLayer=new Canvas{IsHitTestVisible=false,ClipToBounds=true};
            At(body,selectionLayer,0,4);
            selectionBand=new Rectangle{
                Fill=Theme.B(Theme.Accent,Theme.Dark?.13:.11),Stroke=Theme.B(Theme.Accent,.85),
                StrokeThickness=1,RadiusX=4,RadiusY=4,Visibility=Visibility.Collapsed
            };
            selectionLayer.Children.Add(selectionBand);
            edgeScroll.Tick-=ScrollBand;
            edgeScroll.Tick+=ScrollBand;
            scroller.PreviewMouseLeftButtonDown+=(s,e)=>{
                if(e.Handled||s!=scroller||canvas==null||current==null||InAccess||loading||preview!=null||InBin&&restoring)return;
                Point p=e.GetPosition(scroller);
                if(p.X<0||p.X>=scroller.ViewportWidth||p.Y<0||p.Y>=scroller.ViewportHeight)return;
                if(!InBin&&e.ClickCount==2&&PointerItem(p)>=0)return; // keep native button double-click
                scroller.Focus();
                if(!scroller.CaptureMouse())return;
                StartPointer(p,Keyboard.Modifiers);
                e.Handled=true;
            };
            scroller.PreviewMouseMove+=(s,e)=>{
                if(press==null||s!=scroller)return;
                if(e.LeftButton!=MouseButtonState.Pressed){EndPointer(true);return;}
                e.Handled=true;MovePointer(e.GetPosition(scroller));
            };
            scroller.PreviewMouseLeftButtonUp+=(s,e)=>{
                if(press==null||s!=scroller)return;
                e.Handled=true;FinishPointer(e.GetPosition(scroller));
            };
            scroller.LostMouseCapture+=(s,e)=>{
                if(s==scroller&&press!=null&&!scroller.IsMouseCaptured)EndPointer(true);
            };
        }
        int PointerItem(Point p){
            double w=CellWidth,h=RowHeight,y=p.Y+scroller.VerticalOffset;
            int col=(int)(p.X/w),row=(int)(y/h),i=row*tileColumns+col;
            if(col>=tileColumns||i<0||i>=visible.Count)return -1;
            double dx=p.X-col*w,dy=y-row*h;
            // Recycle Bin rows always use list geometry, regardless of the
            // previous folder view. Dragging even on text starts a marquee.
            if(InBin)return dx>=5&&dx<w-6&&dy>=3&&dy<h-3?i:-1;
            // Buttons extend across each cell for keyboard navigation. Allow
            // rubber-banding in the gaps around the actual artwork and label.
            if(tab.Tiles){
                double half=dy<TileIconSize+25 ? TileIconSize/2+7 : w/2-8;
                return dy>=6&&dy<h-9&&Math.Abs(dx-w/2)<=half?i:-1;
            }
            if(dx<5||dx>=w-12||dy<3||dy>=h-3)return -1;
            if(Cascading)return i;
            // The stretch column can contain several hundred pixels of empty
            // space between a short name and the first metadata column.
            double metadata=w-82-(contentWidth<435?0:146)-(contentWidth<610?0:92);
            if(dx>ListIconSize+24&&dx<metadata-4){
                var label=Label(visible[i].Name,14);
                label.FontFamily=FontFamily;
                label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                if(dx>ListIconSize+20+label.DesiredSize.Width)return -1;
            }
            return i;
        }
        void StartPointer(Point p,ModifierKeys mods){
            int i=PointerItem(p);
            press=new Press{Index=i,Mods=mods,Cursor=cursor,Anchor=anchor,Current=p,
                Start=new Point(p.X,p.Y+scroller.VerticalOffset)};
            if(i<0||InBin)return;
            if(!tab.Chosen.Contains(visible[i].Location)&&mods==ModifierKeys.None)Choose(i,mods);
        }
        void MovePointer(Point p){
            var a=press;if(a==null)return;
            a.Current=p;
            if(!a.Drawing){
                if(Math.Abs(p.X-a.Start.X)<SystemParameters.MinimumHorizontalDragDistance&&
                    Math.Abs(p.Y+scroller.VerticalOffset-a.Start.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                if(a.Index>=0&&!InBin){
                    EndPointer(false);
                    // Once a drag starts the modifiers select the shell effect, never
                    // extend/toggle the payload. Only a click may change the range.
                    if(a.Index>=visible.Count)return;
                    if(!tab.Chosen.Contains(visible[a.Index].Location))Choose(a.Index,ModifierKeys.None);
                    BeginFileDrag();
                    return;
                }
                a.Drawing=true;
                a.Before=new HashSet<string>(tab.Chosen,StringComparer.Ordinal);
                selectionBand.Visibility=Visibility.Visible;
            }
            RepaintBand();
            if(p.Y<18||p.Y>scroller.ViewportHeight-18)edgeScroll.Start();else edgeScroll.Stop();
        }
        void ScrollBand(object sender,EventArgs e){
            if(press==null||!press.Drawing){edgeScroll.Stop();return;}
            double y=press.Current.Y,v=scroller.ViewportHeight;
            double d=y<18?y-18:Math.Max(0,y-v+18);
            double next=Math.Max(0,Math.Min(scroller.ScrollableHeight,scroller.VerticalOffset+Math.Max(-42,Math.Min(42,d))));
            if(next==scroller.VerticalOffset)edgeScroll.Stop();
            else scroller.ScrollToVerticalOffset(next);
        }
        void RepaintBand(){
            var a=press;
            if(a==null||!a.Drawing)return;
            double top=scroller.VerticalOffset,w=CellWidth,h=RowHeight;
            var r=new Rect(a.Start,new Point(Math.Max(0,Math.Min(a.Current.X,scroller.ViewportWidth)),
                top+Math.Max(0,Math.Min(a.Current.Y,scroller.ViewportHeight))));
            Canvas.SetLeft(selectionBand,r.Left);Canvas.SetTop(selectionBand,r.Top-top);
            selectionBand.Width=Math.Max(1,r.Width);selectionBand.Height=Math.Max(1,r.Height);
            // Map the band to logical rows, including items outside the recycled viewport.
            bool grid=tab.Tiles&&!InBin;
            double ix=grid?Math.Min(w*.20,20):InBin?0:5,iy=grid?9:3;
            int c0=Math.Max(0,(int)Math.Floor((r.Left+ix)/w)), c1=Math.Min(tileColumns-1,(int)Math.Floor((r.Right-ix)/w));
            if(InBin){c0=0;c1=0;}
            int r0=Math.Max(0,(int)Math.Floor((r.Top+iy)/h)),r1=Math.Min((visible.Count-1)/tileColumns,(int)Math.Floor((r.Bottom-iy)/h));
            Rect range=new Rect(c0,r0,Math.Max(0,c1-c0+1),Math.Max(0,r1-r0+1));
            if(a.Range==range)return;
            var previous=a.Range;a.Range=range;
            bool toggle=(a.Mods&ModifierKeys.Control)!=0;
            bool keep=toggle||(a.Mods&ModifierKeys.Shift)!=0;
            // The same press owns the immutable pre-drag set. Only cells entering
            // or leaving its rectangle can change. Far-edge scrolling over a long
            // selection must not rebuild thousands of unchanged identities.
            if(previous.IsEmpty&&!keep)tab.Chosen.Clear();
            var common=Rect.Intersect(previous,range);
            void Difference(Rect box,bool enter){
                if(box.IsEmpty||box.Width<1||box.Height<1)return;
                int left=(int)box.Left,right=(int)box.Right;
                for(int row=(int)box.Top;row<(int)box.Bottom;row++){
                    bool shared=!common.IsEmpty&&row>=common.Top&&row<common.Bottom;
                    if(shared&&left==common.Left&&right==common.Right){row=(int)common.Bottom-1;continue;}
                    for(int col=left;col<right;col++){
                        if(shared&&col>=common.Left&&col<common.Right)continue;
                        int index=row*tileColumns+col;if(index>=visible.Count)break;
                        string path=visible[index].Location;
                        bool was=keep&&a.Before.Contains(path);
                        bool select=enter?!(toggle&&was):was;
                        if(select)tab.Chosen.Add(path);else tab.Chosen.Remove(path);
                    }
                }
            }
            Difference(previous,false);Difference(range,true);
            anchor=cursor=-1;
            for(int row=r0;row<=r1&&anchor<0;row++)
                for(int col=c0;col<=c1;col++){
                    int i=row*tileColumns+col;if(i>=visible.Count)break;
                    if(tab.Chosen.Contains(visible[i].Location)){anchor=i;break;}
                }
            for(int row=r1;row>=r0&&cursor<0;row--)
                for(int col=c1;col>=c0;col--){
                    int i=row*tileColumns+col;
                    if(i<visible.Count&&tab.Chosen.Contains(visible[i].Location)){cursor=i;break;}
                }
            if(cursor<0&&tab.Chosen.Count!=0)cursor=anchor=visible.FindIndex(x=>tab.Chosen.Contains(x.Location));
            UpdateSelection();
        }
        void FinishPointer(Point p){
            var a=press;if(a==null)return;
            if(a.Drawing){a.Current=p;RepaintBand();}
            else if(a.Index>=0)Choose(a.Index,a.Mods);
            else if((a.Mods&(ModifierKeys.Control|ModifierKeys.Shift))==0)ClearSelection();
            EndPointer(false);
        }
        void EndPointer(bool cancel){
            var a=press;if(a==null)return;
            press=null;ResumeOrder();edgeScroll.Stop();selectionBand.Visibility=Visibility.Collapsed;
            if(scroller.IsMouseCaptured)scroller.ReleaseMouseCapture();
            if(cancel&&a.Drawing){
                tab.Chosen.Clear();tab.Chosen.UnionWith(a.Before);
                cursor=a.Cursor;anchor=a.Anchor;UpdateSelection();
            }
        }
        internal bool DraggingFiles=>internalDrag;
        void BeginFileDrag(){
            if(tab.Chosen.Count==0||current==null||InBin||InAccess||internalDrag)return;
            try{
                dragSelection=tab.Chosen.ToArray();
                var data=new DataObject(DataFormats.FileDrop,dragSelection);
                justOpened=null;dragOrigin=current;internalDrag=true;FilePeer.Publish(this);
                DragDrop.DoDragDrop(scroller,data,DragDropEffects.Copy|DragDropEffects.Move);
            }catch(Exception){status.Text="无法拖动这些项目";}
            finally{internalDrag=false;FilePeer.Publish(this);dragOrigin=null;dragSelection=null;justOpened=null;StopHold();}
        }
    }
}
