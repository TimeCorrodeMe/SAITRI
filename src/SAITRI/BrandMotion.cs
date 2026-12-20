using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace AtriKeys
{
    // All artwork is rendered from the same vector paths as the title bar.
    // No video decoder, browser start-up or fixed-rate timer in the animation path.
    internal sealed class BloomSequence : FrameworkElement
    {
        private static readonly Geometry[] petals = GuideIcons.BrandParts(false);
        private static readonly Geometry[] letters = GuideIcons.BrandParts(true);
        private static readonly Geometry star = Geometry.Parse("M0,-1 Q.12,-.12 .65,0 Q.12,.12 0,1 Q-.12,.12 -.65,0 Q-.12,-.12 0,-1 Z");
        private static readonly double[] turns = { 0, 39, -39, 52, -52, 0 };
        private static readonly double[] delays = { .03,.105,.13,.19,.21,0 };
        private readonly Pen orbit = new Pen(SaitriWindow.Halo, .85);
        private readonly Pen horizon;
        private readonly RadialGradientBrush aura, sky;
        private readonly VisualCollection layers;
        private readonly DrawingVisual backdrop = new DrawingVisual();
        private readonly DrawingVisual emblem = new DrawingVisual();
        private readonly bool ending;
        private readonly bool floating;
        private double time;

        internal BloomSequence(bool ending, bool floating)
        {
            this.ending = ending;
            this.floating = floating;
            layers = new VisualCollection(this);
            if (!floating) layers.Add(backdrop);
            layers.Add(emblem);
            var color = ((SolidColorBrush)SaitriWindow.Halo).Color;
            horizon = new Pen(new SolidColorBrush(Color.FromArgb(38,color.R,color.G,color.B)),.85);
            horizon.Freeze();
            aura = new RadialGradientBrush(Color.FromArgb(68,color.R,color.G,color.B),
                Color.FromArgb(0,color.R,color.G,color.B));
            aura.Freeze();
            bool dark = SaitriWindow.IsDark;
            sky = new RadialGradientBrush(
                dark ? Color.FromRgb(34,57,75) : Color.FromRgb(252,251,241),
                dark ? Color.FromRgb(14,23,41) : Color.FromRgb(225,241,239)) {
                RadiusX = .57, RadiusY = .73, Center = new Point(.5,.48), GradientOrigin = new Point(.5,.48)
            };
            sky.Freeze();
            IsHitTestVisible = false;
            ClipToBounds = true;
            Grid.SetColumnSpan(this,2);
            Panel.SetZIndex(this,100);
            Pose(0);
        }

        protected override int VisualChildrenCount { get { return layers.Count; } }
        protected override Visual GetVisualChild(int index) { return layers[index]; }

        internal void Pose(double progress)
        {
            time = progress;
            double fade = ending ? Silk(Range(time,0,.27)) : 1-Silk(Range(time,.71,1));
            if (!floating && backdrop.Opacity != fade) backdrop.Opacity = fade;
            double alpha = fade * (ending ? 1-Silk(Range(time,.81,1)) : 1);
            if (emblem.Opacity != alpha) emblem.Opacity = alpha;
            if (alpha > 0 && RenderSize.Width > 0 && RenderSize.Height > 0)
                using (var dc = emblem.RenderOpen()) DrawEmblem(dc);
        }

        private static double Range(double value, double start, double end)
        {
            return Math.Min(1,Math.Max(0,(value-start)/(end-start)));
        }

        private static double Silk(double t) { return t*t*(3-2*t); }

        private static void Spark(DrawingContext dc, double x, double y, double size)
        {
            if (size <= .01) return;
            dc.PushTransform(new MatrixTransform(size,0,0,size,x,y));
            dc.DrawGeometry(SaitriWindow.Accent,null,star);
            dc.Pop();
        }

        // Keep the full-window gradient and the engraving on a separate retained
        // visual. Only the central sparkle, orbits and logo change between fades.
        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            double w = RenderSize.Width, h = RenderSize.Height;
            double k = Math.Min(1,Math.Min(w/440,h/350));
            if (!floating && k > 0)
            using (var dc = backdrop.RenderOpen())
            {
                dc.DrawRectangle(sky,null,new Rect(RenderSize));
                dc.PushTransform(new TranslateTransform(w*.5,h*.5-17*k));
                dc.PushTransform(new RotateTransform(-18));
                dc.DrawEllipse(null,horizon,new Point(),w*.63,h*.32);
                dc.DrawEllipse(null,horizon,new Point(),w*.63+8*k,h*.327);
                dc.PushTransform(new RotateTransform(-43));
                dc.DrawEllipse(null,horizon,new Point(),w*.58,h*.52);
                dc.Pop(); dc.Pop(); dc.Pop();
            }
            Pose(time);
        }

        private void DrawEmblem(DrawingContext dc)
        {
            double w = RenderSize.Width, h = RenderSize.Height;
            double t = time;
            double sweep = ending ? 1-t : t;
            double k = Math.Min(1, Math.Min(w/440,h/350));
            dc.PushTransform(new MatrixTransform(k,0,0,k,w*.5,h*.5-17*k));
            double bloom = ending ? 1-Silk(Range(t,.25,.82)) : Silk(Range(t,0,.50));
            dc.DrawEllipse(aura,null,new Point(),58+134*bloom,36+94*bloom);
            dc.PushTransform(new RotateTransform(-18+10*sweep));
            for(int i=0;i<2;i++)
            {
                double rx = 51+75*bloom+i*22, ry = 13+28*bloom+i*11;
                dc.PushOpacity(.46-.22*i);
                dc.DrawEllipse(null,orbit,new Point(),rx,ry);
                dc.Pop();
                double angle = sweep*1.15 + (i==0 ? -1.65 : 1.98);
                Spark(dc, Math.Cos(angle)*rx, Math.Sin(angle)*ry, (i==0?9:6)*bloom);
                dc.PushTransform(new RotateTransform(17));
            }
            dc.Pop(); dc.Pop(); dc.Pop();
            for(int i=0;i<14;i++)
            {
                double p = Range(sweep,.02+(i%4)*.055,.91);
                double a = i*2.399;
                double r = 40+(86+i%5*13)*(1-Math.Pow(1-p,2));
                double sx = Math.Cos(a)*r, sy = Math.Sin(a)*r*.62;
                // Keep sparkles outside the wordmark even during its ascent.
                double clearance = 1-Range(sy,43,57)*(1-Range(Math.Abs(sx),84,107));
                Spark(dc,sx,sy,clearance*(i%3==0?4.8:2.1)*Math.Sin(p*Math.PI));
            }
            for(int i=0;i<petals.Length;i++)
            {
                double p = ending ? 1-Range(t,.19+delays[i],.79) : Range(t,delays[i],delays[i]+.38);
                if(p<=0) continue;
                double u = 1-p;
                double open = 1-u*u*(1-1.75*p);
                double s = .83*(.13+.87*open);
                dc.PushOpacity(Silk(Math.Min(1,p*3)));
                dc.PushTransform(new TranslateTransform(0,9));
                dc.PushTransform(new RotateTransform(turns[i]*(1-open)));
                dc.PushTransform(new MatrixTransform(s,0,0,s,-50*s,-62*s));
                dc.DrawGeometry(SaitriWindow.Accent,null,petals[i]);
                dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
            }
            for(int i=0;i<letters.Length;i++)
            {
                double p = ending ? 1-Range(t,.09+(5-i)*.018,.48) : Range(t,.245+i*.039,.50+i*.039);
                if(p<=0) continue;
                dc.PushOpacity(Silk(p));
                dc.PushTransform(new MatrixTransform(.55,0,0,.55,-79.2+(i-2.5)*4*(1-p),59+12*(1-p)*(1-p)));
                dc.DrawGeometry(SaitriWindow.Ink,null,letters[i]);
                dc.Pop(); dc.Pop();
            }
            Spark(dc,0,9,ending ? 18*Math.Sin(Math.PI*Range(t,.49,1)) : 16*(1-Silk(Range(t,.09,.34))));
            dc.Pop();
        }
    }

    internal abstract partial class SaitriWindow
    {
        protected Grid SequenceHost;
        private readonly MotionTrack brandTrack = new MotionTrack();
        private BloomSequence sequence;
        private bool exiting, introCovered;
        private Action deferredPlayback;

        protected SaitriWindow()
        {
            Title = "SATRI";
            // A click or shortcut can act on the underlying interface immediately.
            PreviewKeyDown += delegate { SkipIntro(); };
            PreviewMouseDown += delegate { SkipIntro(); };
            PreviewMouseWheel += delegate { SkipIntro(); };
            IsVisibleChanged += delegate { if(!IsVisible) SkipIntro(); };
        }

        // Brush cards are laid out under the launch artwork. Start their clocks
        // as the backdrop starts to fade so the first strokes are actually visible.
        internal bool DeferPlayback(Action playback)
        {
            if (!introCovered) return false;
            deferredPlayback += playback;
            return true;
        }

        private void Uncover()
        {
            introCovered = false;
            var resume = deferredPlayback;
            deferredPlayback = null;
            if (resume != null && !exiting) resume();
        }

        private void RemoveSequence()
        {
            brandTrack.Stop();
            if(sequence == null) return;
            SequenceHost.Children.Remove(sequence);
            sequence = null;
            Uncover();
        }

        internal void SkipIntro()
        {
            if(!exiting && sequence != null) RemoveSequence();
        }

        private void PlaySequence(bool closing, Action complete)
        {
            RemoveSequence();
            if (!MotionEnabled || !IsVisible || WindowState == WindowState.Minimized)
            {
                if(complete!=null) complete();
                return;
            }
            introCovered = !closing;
            var film = sequence = new BloomSequence(closing,false);
            SequenceHost.Children.Add(film);
            // Let the initial typography and workspace layout finish before starting
            // the clock. This also prevents a skipped first half on cold launch.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate {
                if(sequence != film) return;
                brandTrack.Play(closing ? 410 : 855,t => {
                    if (introCovered && t >= .68) Uncover();
                    film.Pose(t);
                },delegate {
                    if(!exiting) RemoveSequence();
                    if(complete!=null) complete();
                });
            }));
        }

        internal void PlayIntro() { PlaySequence(false,null); }

        protected void PreviewSequence()
        {
            if (!exiting) PlaySequence(true,PlayIntro);
        }

        internal void PlayExit(Action completed)
        {
            exiting = true;
            IsHitTestVisible = false;
            PlaySequence(true,completed);
        }

        internal static void TrayFarewell(Action completed)
        {
            if (!MotionEnabled) { completed(); return; }
            var emblem = new BloomSequence(true,true);
            var host = new Window {
                WindowStyle=WindowStyle.None, ShowInTaskbar=false, ShowActivated=false,
                AllowsTransparency=true, Background=Transparent, IsHitTestVisible=false,
                ResizeMode=ResizeMode.NoResize, Topmost=true,
                WindowStartupLocation=WindowStartupLocation.CenterScreen, Width=300, Height=194,
                Content = new Border { Child=emblem, Background=Paper, CornerRadius=new CornerRadius(18) }
            };
            var track = new MotionTrack();
            host.Closed += delegate { track.Stop(); };
            host.Opacity=0;
            host.Show();
            track.Play(430,t=>{
                host.Opacity = Math.Max(0,Math.Min(1,Math.Min(t*5,(1-t)*5)));
                emblem.Pose(t);
            },completed);
        }
    }
}
