using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    // The pad only consumes its own WPF pointer events. Setting IsHitTestVisible
    // to false turns the same pad into a non-interactive comparison viewer.
    internal sealed class StrokePad : FrameworkElement
    {
        private static readonly DependencyProperty PhaseProperty=DependencyProperty.Register(
            "Phase",typeof(double),typeof(StrokePad),
            new FrameworkPropertyMetadata(1d,FrameworkPropertyMetadataOptions.AffectsRender));
        private readonly InkClock clock;
        private readonly WriteableBitmap image;
        private sealed class PreviousDrawing
        {
            internal List<PenPacket> Packets;
            internal int LoadedCount;
        }
        private readonly List<PreviousDrawing> history=new List<PreviousDrawing>();
        private int loadedCount;
        private List<PenPacket> packets=new List<PenPacket>();
        private InkRecipe recipe=new InkRecipe();
        private StrokeStudio surface;
        private int drawn,origin,baseTime,previousTimestamp;
        private byte source;
        private bool drawing,continuing;
        private StylusDevice device;
        private CancellationTokenSource redraw;
        internal event Action Changed;

        internal StrokePad()
        {
            image=new WriteableBitmap(StrokeStudio.Width,StrokeStudio.Height,96,96,PixelFormats.Bgr32,null);
            clock=new InkClock(this,PhaseProperty);
            Cursor=Cursors.Cross;
            Focusable=true;
            ClipToBounds=true;
            SnapsToDevicePixels=true;
            Stylus.SetIsFlicksEnabled(this,false);
            Stylus.SetIsPressAndHoldEnabled(this,false);
            Stylus.SetIsTapFeedbackEnabled(this,false);
            Stylus.SetIsTouchFeedbackEnabled(this,false);
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
            IsVisibleChanged+=delegate{
                if(!IsVisible){Finish();clock.Stop();CancelRedraw();continuing=false;}
            };
        }

        internal InkRecipe Recipe
        {
            get { return recipe; }
            set
            {
                recipe=(value??new InkRecipe()).Copy();
                if(redraw!=null)return; // The worker picks up the latest slider position when it finishes.
                if(IsVisible&&!drawing&&surface!=null&&drawn==packets.Count&&HasInk&&
                    (double)GetValue(PhaseProperty)>=1)
                {
                    QueueRedraw();
                    return;
                }
                surface=null;
                drawn=0;
                InvalidateVisual();
            }
        }

        private void CancelRedraw()
        {
            if(redraw==null)return;
            redraw.Cancel();redraw.Dispose();redraw=null;
            surface=null;drawn=0;
        }

        private void QueueRedraw()
        {
            // Keep the last complete bitmap on screen. At most one worker is
            // painting per pad, even when a slider sends many changes per frame.
            redraw=new CancellationTokenSource();
            var token=redraw.Token;
            var ui=Dispatcher;
            var request=recipe;
            var trace=packets.ToArray();
            Task.Run(delegate{
                var buffer=new StrokeStudio(request);
                foreach(var point in trace)
                {
                    token.ThrowIfCancellationRequested();
                    buffer.Add(point);
                }
                return buffer;
            },token).ContinueWith(job=>{
                var error=job.Exception;
                if(token.IsCancellationRequested||ui.HasShutdownStarted)return;
                ui.BeginInvoke(new Action(delegate{
                    if(token.IsCancellationRequested)return;
                    redraw.Dispose();redraw=null;
                    if(error==null)
                    {
                        surface=job.Result;
                        drawn=trace.Length;
                        surface.Flush(image);
                        InvalidateVisual();
                    }
                    if(request!=recipe)QueueRedraw();
                }));
            });
        }

        internal bool CanUndo { get { return !drawing&&(HasInk||history.Count>0); } }
        internal bool HasInk { get { return packets.Count>0; } }
        internal string Status
        {
            get
            {
                if(!HasInk)return "在画布上试画，记录运笔与压力";
                bool mouse=false,pen=false,touch=false,unavailable=false;
                double low=1,high=0;
                foreach(var point in packets)
                {
                    if(point.Device==PenPacket.Mouse)mouse=true;
                    else if(point.Device==PenPacket.Touch)touch=true;
                    else if(point.Device==PenPacket.NoPressure)unavailable=true;
                    else
                    {
                        if(point.Device==PenPacket.Pen)pen=true;
                        low=Math.Min(low,point.Pressure);high=Math.Max(high,point.Pressure);
                    }
                }
                var labels=new List<string>();
                if(packets[0].Device==PenPacket.Pattern)labels.Add("模拟运笔");
                if(pen)labels.Add("数位笔");
                if(low<=high)
                {
                    string a=Math.Round(low*100).ToString("0"),b=Math.Round(high*100).ToString("0");
                    labels.Add("压力 "+(a==b?a:a+"–"+b)+"%");
                }
                if(unavailable)labels.Add("数位笔未报告压力");
                if(mouse)labels.Add("鼠标恒压");
                if(touch)labels.Add("触控恒压");
                labels.Add((packets[packets.Count-1].Time*.001).ToString("0.00",CultureInfo.InvariantCulture)+" 秒");
                if(packets.Count==PenPacket.Limit)labels.Add("记录已满");
                return String.Join("  ·  ",labels);
            }
        }

        private void Notify()
        {
            InvalidateVisual();
            if(Changed!=null)Changed();
        }

        private void Replace(List<PenPacket> next)
        {
            // Keep the old packets, not a raster snapshot. Switching between
            // built-in demonstrations should not push a personal drawing out.
            if(HasInk&&packets[0].Device!=PenPacket.Pattern)
            {
                if(history.Count==8)history.RemoveAt(0);
                history.Add(new PreviousDrawing{Packets=packets,LoadedCount=loadedCount});
            }
            loadedCount=next.Count;
            ShowDrawing(next);
        }

        private void ShowDrawing(List<PenPacket> next)
        {
            CancelRedraw();
            Finish();
            clock.Stop();
            continuing=false;
            packets=next;
            drawn=0;
            if(surface!=null)surface.Clear();
            Notify();
        }

        internal void Pattern(int index)
        {
            Replace(PenPacket.Preset(index));
            if(IsVisible&&SaitriWindow.MotionEnabled)Replay();
        }

        internal void Replay()
        {
            if(drawing||!HasInk)return;
            CancelRedraw();
            clock.Play(Math.Max(1,packets[packets.Count-1].Time),0);
            drawn=0;
            if(surface!=null)surface.Clear();
            InvalidateVisual();
        }

        internal void Clear(){Replace(new List<PenPacket>());}

        internal void Undo()
        {
            if(!CanUndo)return;
            // Undo strokes drawn on top of a recording first, then undo the
            // whole replacement (including a clear) as one operation.
            if(history.Count>0&&packets.Count<=loadedCount)
            {
                int last=history.Count-1;
                var previous=history[last];
                history.RemoveAt(last);
                loadedCount=previous.LoadedCount;
                ShowDrawing(previous.Packets);
                return;
            }
            int start=packets.FindLastIndex(p=>p.Begin);
            packets.RemoveRange(start,packets.Count-start);
            ShowDrawing(packets);
        }

        internal string Serialize(){return PenPacket.Save(packets);}
        internal void Restore(string data){Replace(PenPacket.ReadOrEmpty(data));}

        private static BitmapSource Bake(InkRecipe brush,List<PenPacket> path)
        {
            var renderer=new StrokeStudio(brush);
            foreach(var point in path)renderer.Add(point);
            return renderer.Snapshot();
        }

        // A PNG export during playback still contains the complete composition.
        internal BitmapSource Snapshot()
        {
            return redraw==null&&surface!=null&&drawn==packets.Count?surface.Snapshot():Bake(recipe,packets);
        }

        internal static BitmapSource Sample(InkRecipe recipe,string data)
        {
            var path=PenPacket.ReadOrEmpty(data);
            if(path.Count==0)path=PenPacket.Preset(0);
            return Bake(recipe??new InkRecipe(),path);
        }

        internal static BitmapSource Preview(InkRecipe recipe,string data)
        {
            var source=Sample(recipe,data);
            var thumbnail=new TransformedBitmap(source,new ScaleTransform(.5625,.5625));
            thumbnail.Freeze();
            return thumbnail;
        }

        protected override Size ArrangeOverride(Size area)
        {
            // Keep the tablet coordinate space and PNG aspect identical even
            // when the host gives the interactive pad a non-proportional slot.
            if(!IsHitTestVisible)return area;
            double scale=Math.Min(area.Width/StrokeStudio.Width,area.Height/StrokeStudio.Height);
            return new Size(StrokeStudio.Width*scale,StrokeStudio.Height*scale);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if(ActualWidth<=0||ActualHeight<=0)return;
            var area=new Rect(RenderSize);
            dc.DrawRectangle(Brushes.White,null,area);
            if(!HasInk)return;
            if(surface==null)surface=new StrokeStudio(recipe);
            double until=(double)GetValue(PhaseProperty)*packets[packets.Count-1].Time;
            while(drawn<packets.Count&&packets[drawn].Time<=until)surface.Add(packets[drawn++]);
            surface.Flush(image);
            if(!IsHitTestVisible)
            {
                double scale=Math.Min(ActualWidth/StrokeStudio.Width,ActualHeight/StrokeStudio.Height);
                double w=StrokeStudio.Width*scale,h=StrokeStudio.Height*scale;
                area=new Rect((ActualWidth-w)*.5,(ActualHeight-h)*.5,w,h);
            }
            dc.DrawImage(image,area);
        }

        private void Start(Point position,double pressure,byte kind,int timestamp)
        {
            CancelRedraw();
            clock.Stop();
            if(HasInk&&packets[0].Device==PenPacket.Pattern)
            {
                packets.Clear();
                loadedCount=0;
                drawn=0;
                if(surface!=null)surface.Clear();
            }
            if(!HasInk||!continuing)
            {
                origin=timestamp;
                baseTime=HasInk?Math.Min(3600000,packets[packets.Count-1].Time+160):0;
            }
            previousTimestamp=timestamp;
            source=kind;
            drawing=continuing=true;
            Record(position,pressure,timestamp,true);
        }

        private void Record(Point point,double force,int timestamp,bool begin)
        {
            if(!drawing||packets.Count>=PenPacket.Limit||ActualWidth<1||ActualHeight<1)return;
            if(point.X<0||point.Y<0||point.X>ActualWidth||point.Y>ActualHeight)
            {
                Finish();
                return;
            }
            int time=baseTime+Math.Min(3600000,Math.Max(0,unchecked(timestamp-origin)));
            if(HasInk)time=Math.Max(time,packets[packets.Count-1].Time);
            packets.Add(new PenPacket(point.X/ActualWidth,point.Y/ActualHeight,
                source==PenPacket.Pen?force:1,Math.Min(3600000,time),source,begin));
            InvalidateVisual();
        }

        private void Finish()
        {
            if(!drawing)return;
            drawing=false;
            device=null;
            if(IsStylusCaptured)ReleaseStylusCapture();
            if(IsMouseCaptured)ReleaseMouseCapture();
            Notify();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if(drawing||e.StylusDevice!=null||packets.Count>=PenPacket.Limit)return;
            if(CaptureMouse())
            {
                Focus();
                Start(e.GetPosition(this),1,PenPacket.Mouse,e.Timestamp);
                e.Handled=true;
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(!drawing||source!=PenPacket.Mouse||!IsMouseCaptured||e.StylusDevice!=null)return;
            if(e.LeftButton!=MouseButtonState.Pressed){Finish();return;}
            Record(e.GetPosition(this),1,e.Timestamp,false);e.Handled=true;
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if(!drawing||source!=PenPacket.Mouse||e.StylusDevice!=null)return;
            Record(e.GetPosition(this),1,e.Timestamp,false);
            Finish();e.Handled=true;
        }
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            if(source==PenPacket.Mouse)Finish();
            base.OnLostMouseCapture(e);
        }
        protected override void OnStylusDown(StylusDownEventArgs e)
        {
            if(drawing||packets.Count>=PenPacket.Limit)return;
            var points=e.GetStylusPoints(this);
            if(points.Count==0||!CaptureStylus())return;
            Focus();
            device=e.StylusDevice;
            var tablet=device.TabletDevice;
            byte kind=tablet.Type==TabletDeviceType.Touch?PenPacket.Touch:
                (tablet.TabletHardwareCapabilities&TabletHardwareCapabilities.SupportsPressure)!=0?
                    PenPacket.Pen:PenPacket.NoPressure;
            var first=points[0];
            Start(new Point(first.X,first.Y),first.PressureFactor,kind,e.Timestamp);
            RecordStylus(points,1,e.Timestamp);
            e.Handled=true;
        }
        private void RecordStylus(StylusPointCollection points,int first,int timestamp)
        {
            // WPF may batch several pressure samples in a single move event.
            // Only the event has a timestamp. Spread the batch across its interval.
            int interval=Math.Max(0,unchecked(timestamp-previousTimestamp));
            for(int i=first;i<points.Count&&drawing;i++)
            {
                var point=points[i];
                int time=unchecked(previousTimestamp+(int)((long)interval*(i-first+1)/(points.Count-first)));
                Record(new Point(point.X,point.Y),point.PressureFactor,time,false);
            }
            previousTimestamp=timestamp;
        }
        protected override void OnStylusMove(StylusEventArgs e)
        {
            if(!drawing||device!=e.StylusDevice||!IsStylusCaptured)return;
            RecordStylus(e.GetStylusPoints(this),0,e.Timestamp);
            e.Handled=true;
        }
        protected override void OnStylusUp(StylusEventArgs e)
        {
            if(!drawing||device!=e.StylusDevice)return;
            RecordStylus(e.GetStylusPoints(this),0,e.Timestamp);
            Finish();e.Handled=true;
        }
        protected override void OnLostStylusCapture(StylusEventArgs e)
        {
            if(device==e.StylusDevice)Finish();
            base.OnLostStylusCapture(e);
        }
    }
}
