using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed class BrushPaper : FrameworkElement
    {
        private readonly BrushStudy study;
        private readonly bool interactive, original;
        private readonly BrushInk ink;
        private bool useChart, showBase;
        private readonly List<int[]> undo = new List<int[]>();
        private readonly List<bool> undoBlank = new List<bool>();
        private static readonly DependencyProperty ProgressProperty=DependencyProperty.Register(
            "Progress",typeof(double),typeof(BrushPaper),
            new FrameworkPropertyMetadata(1.0,FrameworkPropertyMetadataOptions.AffectsRender,(target,e)=>{
                var notify=((BrushPaper)target).PlaybackChanged;
                if(notify!=null)notify((double)e.NewValue);
            }));
        internal event Action<double> PlaybackChanged;
        private static readonly int[] Durations={1580,1560,1440,1180,1430,1270,1180,1560,1340};
        private InkMotion motion;
        private readonly InkClock clock;
        private bool drawing, demonstration = true, blank, presented;
        private bool halfSpeed;
        internal event Action Changed;
        internal bool CanUndo { get { return undo.Count>0; } }
        internal bool CanClear { get { return !blank; } }
        internal bool ShowingDemo { get { return demonstration; } }
        internal bool Playing { get { return clock.Running; } }
        internal double Progress { get { return (double)GetValue(ProgressProperty); } }
        internal InkPlan Plan { get { return useChart?InkPlan.ForChart(study):InkPlan.For(study); } }
        private int Duration { get { return (useChart?Durations[study.Index]:1540)*(halfSpeed?2:1); } }
        internal bool HalfSpeed
        {
            get { return halfSpeed; }
            set { halfSpeed=value;if(Playing)clock.Continue(Duration); }
        }

        internal BrushPaper(BrushStudy brush,bool actual,bool trial)
        {
            study=brush; original=actual; interactive=trial;
            clock=new InkClock(this,ProgressProperty);
            SnapsToDevicePixels=true;
            UseLayoutRounding=true;
            ClipToBounds=true;
            if(interactive)
            {
                ink=new BrushInk(study,900,320);
                Cursor=Cursors.Cross;
                Stylus.SetIsFlicksEnabled(this,false);
                Stylus.SetIsPressAndHoldEnabled(this,false);
                Stylus.SetIsTapFeedbackEnabled(this,false);
                Stylus.SetIsTouchFeedbackEnabled(this,false);
                Focusable=true;
            }
            else IsHitTestVisible=false;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
            IsVisibleChanged+=delegate {
                if (!IsVisible) { Stop(); EndInput(); }
                else if(!presented&&!original)clock.WhenInView(this,delegate{
                    if(!presented&&demonstration)Replay();
                });
            };
        }

        internal void Replay() { PlayAfter(0); }

        // A comparison always uses the last frame, even if the paper was
        // waiting for its first visible frame when the button was pressed.
        internal void ShowComplete()
        {
            presented=true;
            Stop();
        }

        // The detail timeline can inspect a stroke without changing the gallery
        // cards. Keep only one undo entry when a scrub replaces a freehand trial.
        internal void SeekReplay(double phase)
        {
            if(!interactive||drawing||!IsVisible)return;
            bool changed=!demonstration||Playing;
            EnterDemo();
            clock.Seek(Math.Max(0,Math.Min(1,phase)));
            if(changed){InvalidateVisual();Notify();}
        }

        internal void Hold()
        {
            if(!interactive)return;
            presented=true;
            if(!Playing)return;
            clock.Seek(Progress);
            Notify();
        }

        internal void Transport()
        {
            if(!interactive||drawing||!IsVisible)return;
            if(Playing){Hold();return;}
            if(!demonstration||Progress>=1){Replay();return;}
            clock.Continue(Duration);
            Notify();
        }

        internal void TogglePlayback()
        {
            if((double)GetValue(ProgressProperty)<1)Stop();
            else Replay();
        }

        internal void ShowBase(bool before)
        {
            showBase=before;
            InvalidateVisual();
        }

        internal void UseChart(bool value)
        {
            if(useChart==value||!study.HasChart)return;
            Stop();
            useChart=value;
            // A change of reference must leave a hand-drawn trial intact.
            if(demonstration&&!original&&SaitriWindow.MotionEnabled)Replay();
            InvalidateVisual();
        }

        private void EnterDemo()
        {
            if(interactive && !demonstration && !blank)SaveUndo();
            presented=true;
            demonstration=true;
            blank=false;
        }

        internal void PlayAfter(int delay)
        {
            if(original || drawing || !IsVisible)return;
            EnterDemo();
            clock.Play(Duration,delay);
            Notify();
            InvalidateVisual();
        }

        private void Stop()
        {
            clock.Stop();
            motion=null;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w=ActualWidth,h=ActualHeight;
            if(w<=0 || h<=0)return;
            var paper=new Rect(0,0,w,h);
            if(interactive && !demonstration)
            {
                dc.DrawImage(ink.Image,paper);
                return;
            }

            dc.DrawRectangle(useChart?study.ChartPaper:study.SamplePaper,null,paper);
            var source=useChart?study.Chart:study.Sample;
            if(showBase && study.Paper!=null)
                source=useChart?BrushStudy.BlendStart:study.Paper.Value;
            double scale=Math.Min(w/source.PixelWidth,h/source.PixelHeight);
            if(scale<=0)return;
            double sw=source.PixelWidth*scale,sh=source.PixelHeight*scale;
            var rect=new Rect((w-sw)*.5,(h-sh)*.5,sw,sh);
            double progress=(double)GetValue(ProgressProperty);
            if(progress>=1){dc.DrawImage(source,rect);return;}
            if(motion==null)motion=new InkMotion(Plan);
            dc.DrawImage(motion.Frame(progress),rect);
        }
        private void Notify() { if(Changed!=null)Changed(); }
        private void SaveUndo()
        {
            if(undo.Count>=8){undo.RemoveAt(0);undoBlank.RemoveAt(0);}
            undo.Add(ink.Snapshot());
            undoBlank.Add(blank);
        }
        internal void Undo()
        {
            if(!CanUndo || drawing)return;
            Stop();
            demonstration=false;
            int last=undo.Count-1;blank=undoBlank[last];undoBlank.RemoveAt(last);
            ink.Restore(undo[last]);undo.RemoveAt(last);
            InvalidateVisual();Notify();
        }
        internal void ClearTrial()
        {
            if(!interactive || drawing || blank)return;
            Stop();
            if(!demonstration)SaveUndo();
            demonstration=false;blank=true;
            ink.Clear();ink.Commit();InvalidateVisual();Notify();
        }
        private void BeginInput(Point location,double pressure)
        {
            if(!interactive || drawing || ActualWidth<1 || ActualHeight<1)return;
            Stop();Focus();
            if(demonstration){ink.Clear();blank=true;}
            SaveUndo();
            drawing=true;demonstration=false;blank=false;
            ink.Begin(location.X*ink.W/ActualWidth,location.Y*ink.H/ActualHeight,pressure);
            ink.Commit(); InvalidateVisual();Notify();
        }
        private void ContinueInput(Point position,double pressure)
        {
            if(!drawing || ActualWidth<1 || ActualHeight<1)return;
            ink.Line(Math.Max(-1,Math.Min(2,position.X/ActualWidth))*ink.W,
                     Math.Max(-1,Math.Min(2,position.Y/ActualHeight))*ink.H,pressure);
        }
        private void EndInput()
        {
            if(!drawing)return;
            drawing=false;
            if(IsStylusCaptured)ReleaseStylusCapture();
            if(IsMouseCaptured)ReleaseMouseCapture();
            ink.Commit();InvalidateVisual();Notify();
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if(!interactive || e.StylusDevice!=null)return;
            if(CaptureMouse()) BeginInput(e.GetPosition(this),.88);
            e.Handled=true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(!drawing || !IsMouseCaptured || e.StylusDevice!=null)return;
            if(e.LeftButton!=MouseButtonState.Pressed){EndInput();return;}
            ContinueInput(e.GetPosition(this),.88);ink.Commit();InvalidateVisual();e.Handled=true;
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if(!drawing || !IsMouseCaptured)return;
            ContinueInput(e.GetPosition(this),.88);EndInput();e.Handled=true;
        }
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            if(!IsStylusCaptured) EndInput();
            base.OnLostMouseCapture(e);
        }
        protected override void OnStylusDown(StylusDownEventArgs e)
        {
            if(!interactive || drawing)return;
            var points=e.GetStylusPoints(this);
            if(points.Count>0 && CaptureStylus())
            {
                var p=points[0]; BeginInput(new Point(p.X,p.Y),p.PressureFactor);
                for(int i=1;i<points.Count;i++) ContinueInput(new Point(points[i].X,points[i].Y),points[i].PressureFactor);
            }
            e.Handled=true;
        }
        protected override void OnStylusMove(StylusEventArgs e)
        {
            if(!drawing || !IsStylusCaptured)return;
            foreach(var p in e.GetStylusPoints(this))ContinueInput(new Point(p.X,p.Y),p.PressureFactor);
            ink.Commit();InvalidateVisual();e.Handled=true;
        }
        protected override void OnStylusUp(StylusEventArgs e)
        {
            if(!drawing || !IsStylusCaptured)return;
            EndInput();e.Handled=true;
        }
        protected override void OnLostStylusCapture(StylusEventArgs e)
        {
            if(!IsMouseCaptured)EndInput();
            base.OnLostStylusCapture(e);
        }
    }
}
