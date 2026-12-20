using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        // The ScrollViewer still owns pixel scrolling. Only the rows near its
        // viewport have controls, while DesiredSize describes the entire library.
        private sealed class BrushViewport : Panel
        {
            private readonly StudioWindow owner;
            private readonly ScrollViewer scroll;
            private readonly List<SaiTool> shown = new List<SaiTool>();
            private List<SaiTool> results = new List<SaiTool>();
            private int columns = 1, start, topRow = -1, bottomRow;
            private double cellWidth, rowHeight;
            private bool enter, dirty;
            private int anchorIndex=-1;
            private bool restoreAnchor;
            private bool restoreQueued;
            internal bool Forward { get; private set; }

            internal BrushViewport(StudioWindow owner, ScrollViewer scroll)
            {
                this.owner = owner;
                this.scroll = scroll;
                Margin = new Thickness(0,0,0,16);
                owner.WatchGalleryScroll(scroll,delegate {
                    if(owner.customCards==this)owner.LoadVisibleSwatches();
                });
                scroll.ScrollChanged += delegate(object sender,ScrollChangedEventArgs e) {
                    if (owner.customCards != this || rowHeight == 0) return;
                    if (e.VerticalChange != 0) Forward = e.VerticalChange > 0;
                    if (topRow != FirstRow() || bottomRow != EndRow()) InvalidateMeasure();
                };
                IsVisibleChanged += delegate {
                    if (IsVisible && owner.customCards == this) owner.LoadVisibleSwatches();
                };
            }

            private int FirstRow() { return (int)(scroll.VerticalOffset/rowHeight); }
            private int EndRow()
            {
                double height = scroll.ViewportHeight > 0 ? scroll.ViewportHeight : 620;
                return (int)Math.Ceiling((scroll.VerticalOffset+height)/rowHeight);
            }

            internal void SetResults(List<SaiTool> items, bool animate)
            {
                results = items;
                dirty = true;
                enter = animate;
                restoreAnchor = false;
                anchorIndex = -1;
                InvalidateMeasure();
            }

            internal void ResizeCards()
            {
                KeepTopBrush();
                InvalidateMeasure();
            }

            private void KeepTopBrush()
            {
                if(restoreAnchor||topRow<0||topRow*columns>=results.Count)return;
                // Retain the same item over a series of column changes even if it
                // is no longer the leftmost item on the first visible row.
                if(anchorIndex<0||anchorIndex/columns!=topRow)anchorIndex=topRow*columns;
                restoreAnchor=true;
            }

            protected override Size MeasureOverride(Size available)
            {
                double width = Math.Max(1,available.Width);
                int next = owner.CountColumns(width);
                bool resized = columns != next || cellWidth != Math.Floor(width/next);
                // A newly attached viewer can still have a pending restoration
                // from RefreshCustomGallery. Do not overwrite it with row zero.
                if (!dirty && resized && (topRow>0||anchorIndex>0)) KeepTopBrush();
                columns = next;
                cellWidth = Math.Floor(width/columns);
                rowHeight = owner.CardHeight(cellWidth,false);
                int rows = (results.Count+columns-1)/columns;
                // WPF can measure twice (with and without the scrollbar).
                // Keep the original anchor until the *final* row width is known.
                if (restoreAnchor && !restoreQueued)
                {
                    restoreQueued=true;
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate {
                        restoreQueued=false;
                        if (!restoreAnchor || owner.customCards!=this) return;
                        restoreAnchor = false;
                        scroll.ScrollToVerticalOffset((anchorIndex/columns)*rowHeight);
                    }));
                }
                int first = FirstRow(), end = EndRow();
                if ((dirty || resized || first != topRow || end != bottomRow) && owner.customCards == this)
                {
                    // A new filter can shrink the extent before WPF clamps the old offset.
                    topRow = first;
                    bottomRow = end;
                    int last = Math.Max(0, rows-Math.Max(1,end-first));
                    int baseRow = Math.Min(first,last);
                    Sync(Math.Max(0,baseRow-1)*columns, Math.Min(results.Count,(baseRow+end-first+1)*columns));
                    dirty = false;
                }
                var cell = new Size(cellWidth,rowHeight);
                foreach (UIElement card in Children) card.Measure(cell);
                return new Size(width,rows*rowHeight);
            }

            private void Sync(int first, int end)
            {
                start = first;
                // Reuse the overlap on scroll and keep keyboard traversal in result order.
                for (int i=shown.Count-1;i>=0;i--)
                {
                    var tool=shown[i];
                    if (results.IndexOf(tool,first,end-first)>=0) continue;
                    owner.customPreviews.Remove((Button)Children[i]);
                    owner.customButtons.Remove(tool);
                    Children.RemoveAt(i);
                    shown.RemoveAt(i);
                }
                for (int i=first;i<end;i++)
                {
                    int position = i-first;
                    var tool = results[i];
                    if (position < shown.Count && shown[position] == tool) continue;
                    int old = shown.IndexOf(tool,position);
                    Button card;
                    if (old >= 0)
                    {
                        card = (Button)Children[old];
                        shown.RemoveAt(old);
                        Children.RemoveAt(old);
                    }
                    else card = owner.BuildPersonalCard(tool);
                    shown.Insert(position,tool);
                    Children.Insert(position,card);
                }
                if (enter && MotionEnabled && !owner.GalleryBusy(scroll) && Children.Count>0) RevealBrushCards(this,scroll);
                enter = false;
                owner.LoadVisibleSwatches();
            }

            protected override Size ArrangeOverride(Size size)
            {
                for(int i=0;i<Children.Count;i++)
                {
                    int slot = start+i;
                    Children[i].Arrange(new Rect(slot%columns*cellWidth,slot/columns*rowHeight,cellWidth,rowHeight));
                }
                return size;
            }

            internal bool InView(int slot)
            {
                int row = (slot+start)/columns;
                return row >= topRow && row < bottomRow;
            }

            internal void Reveal(SaiTool tool)
            {
                int index=results.IndexOf(tool);
                if (index<0) return;
                double top=(index/columns)*rowHeight;
                if (top < scroll.VerticalOffset) scroll.ScrollToVerticalOffset(top);
                else if (top+rowHeight > scroll.VerticalOffset+scroll.ViewportHeight)
                    scroll.ScrollToVerticalOffset(top+rowHeight-scroll.ViewportHeight);
                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(delegate {
                    Button card;
                    if (owner.customCards==this && IsVisible && owner.IsActive &&
                        owner.customButtons.TryGetValue(tool,out card)) card.Focus();
                }));
            }
        }
    }
}
