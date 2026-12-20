using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private sealed class ThumbnailSlot
        {
            internal readonly SaiTool Tool;
            internal readonly Border Paper;
            internal readonly TextBlock Source;

            internal ThumbnailSlot(SaiTool tool,Border paper,TextBlock source)
            {
                Tool=tool;Paper=paper;Source=source;
            }
        }

        // Only frozen image data is retained. A cached preview owns no controls,
        // dispatcher clocks or references to a card that has left the viewport.
        private sealed class Thumbnail
        {
            internal SaiTool Tool;
            internal BitmapSource Image;
            internal SwatchState State;
            internal int Reference=-1;
            internal long Bytes { get; private set; }

            internal static Thumbnail Read(SaiProfile profile,SaiTool tool)
            {
                var item=new Thumbnail{Tool=tool};
                var photo=UserSwatch.ReadTracked(profile,tool,true,out item.State);
                if(!CurrentSample(item.State))item.Reference=MeasuredBrush.Match(profile,tool);
                // Prepare a simulated reference on this decoder thread, never
                // in the UI render pass of a freshly scrolled personal card.
                if(item.Reference>=0&&!BrushStudy.All[item.Reference].HasPathTrial)
                    item.Image=BrushStudy.All[item.Reference].Sample;
                if(item.Reference<0)
                {
                    var trial=PersonalTrial.For(photo);
                    item.Image=photo==null?ParametricStroke.Render(profile,tool):
                        item.State==SwatchState.Current&&trial==null?FrameStroke(photo):photo;
                    if(item.Image!=null)item.Bytes=4L*item.Image.PixelWidth*item.Image.PixelHeight+(trial==null?0:trial.Bytes);
                }
                return item;
            }
        }

        private readonly Dictionary<SaiTool,LinkedListNode<Thumbnail>> thumbCache =
            new Dictionary<SaiTool,LinkedListNode<Thumbnail>>();
        private readonly LinkedList<Thumbnail> thumbOrder=new LinkedList<Thumbnail>();
        private readonly HashSet<SaiTool> decoding=new HashSet<SaiTool>();
        private long thumbBytes;
        private int thumbGeneration;

        private void ResetThumbnails()
        {
            thumbGeneration++;
            thumbCache.Clear();thumbOrder.Clear();thumbBytes=0;
        }

        private void StoreThumbnail(Thumbnail item)
        {
            thumbBytes+=item.Bytes;
            thumbCache[item.Tool]=thumbOrder.AddFirst(item);
            while(thumbBytes>32*1024*1024 || thumbOrder.Count>96)
            {
                var oldest=thumbOrder.Last.Value;
                thumbBytes-=oldest.Bytes;
                thumbCache.Remove(oldest.Tool);
                thumbOrder.RemoveLast();
            }
        }

        private void PresentThumbnail(Button card,ThumbnailSlot slot,Thumbnail sample)
        {
            card.Tag=null;
            var source=slot.Source;
            if(sample==null){source.Text="预览不可用";return;}
            var image=(SwatchImage)slot.Paper.Child;
            if(sample.Reference>=0)
            {
                bool requested=image.PendingReplay;
                var paper=new BrushPaper(BrushStudy.All[sample.Reference],false,false);
                slot.Paper.Child=paper;
                if(requested)paper.Replay();
            }
            else
            {
                image.SetSample(sample.Image,sample.State);
                slot.Paper.Background=image.Paper;
            }
            if(sample.State==SwatchState.Current&&sample.Reference<0&&image.Trial==null)
            {
                var profile=galleryProfile;
                var tool=slot.Tool;
                DetailWhenLarge(image,560,delegate {
                    SwatchState state;
                    var original=UserSwatch.ReadSized(profile,tool,1120,out state);
                    return state==SwatchState.Current?original:null;
                });
            }
            bool simulated=sample.Reference>=0&&!BrushStudy.All[sample.Reference].HasPathTrial;
            bool measured=sample.Reference>=0&&!simulated||sample.State==SwatchState.Current;
            bool old=sample.Reference<0&&(sample.State==SwatchState.Stale||sample.State==SwatchState.PanelStale);
            source.Text=simulated?"本地模拟":sample.Reference>=0?"内置实测":sample.State==SwatchState.Current?"个人实测":
                sample.State==SwatchState.PanelCurrent?"面板预览":sample.State==SwatchState.PanelStale?"旧面板图":old?"旧实测图":
                sample.State==SwatchState.Missing?"参数模拟":"待核对";
            source.Foreground=measured?Accent:old?Danger:Muted;
            source.Background=measured?AccentSoft:Subtle;
            source.ToolTip=simulated?"匹配内置配方，笔迹由本地模拟。":sample.Reference>=0?"与内置画笔参数和素材匹配的 SAI2 样张":
                sample.State==SwatchState.Missing?"根据笔尖和参数估算，尚无实测图。":SampleDescription(sample.State);
            AutomationProperties.SetHelpText(card,slot.Tool.Group+" · "+source.Text+"。"+source.ToolTip);
        }

        // The live rows are the queue. On a long drag there is no backlog of
        // work for intermediate pages. Give visible cells priority over neighbours.
        private void LoadVisibleSwatches()
        {
            if(customCards==null||!customCards.IsVisible)return;
            // While scrubbing, bind cache hits immediately but spend at most one
            // decoder on the entering edge. Preload neighbouring rows after rest.
            bool moving=GalleryBusy(customScroll);
            int count=customCards.Children.Count;
            for(int pass=0;pass<2;pass++)
            for(int n=0;n<count;n++)
            {
                int i=moving&&customCards.Forward?count-1-n:n;
                var card=(Button)customCards.Children[i];
                var slot=card.Tag as ThumbnailSlot;
                if(slot==null||customCards.InView(i)!=(pass==0))continue;
                LinkedListNode<Thumbnail> node;
                if(thumbCache.TryGetValue(slot.Tool,out node))
                {
                    thumbOrder.Remove(node);thumbOrder.AddFirst(node);
                    PresentThumbnail(card,slot,node.Value);
                }
                else if((moving?pass==0&&decoding.Count==0:decoding.Count<2) && decoding.Add(slot.Tool))
                    StartThumbnail(slot.Tool);
            }
        }

        private void StartThumbnail(SaiTool tool)
        {
            var profile=galleryProfile;
            int version=thumbGeneration;
            var ui=Dispatcher;
            Task.Run(()=>Thumbnail.Read(profile,tool)).ContinueWith(task=>{
                var error=task.Exception;
                if(ui.HasShutdownStarted)return;
                ui.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                    decoding.Remove(tool);
                    if(version==thumbGeneration && profile==galleryProfile)
                    {
                        Thumbnail item=error==null?task.Result:null;
                        if(item!=null)StoreThumbnail(item);
                        Button card;
                        if(customButtons.TryGetValue(tool,out card) && card.Tag is ThumbnailSlot)
                            PresentThumbnail(card,(ThumbnailSlot)card.Tag,item);
                    }
                    if(!GalleryBusy(customScroll))LoadVisibleSwatches();
                }));
            });
        }
    }
}
