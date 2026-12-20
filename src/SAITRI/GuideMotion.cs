using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AtriKeys
{
    internal abstract partial class SaitriWindow
    {
        protected sealed class MotionTrack
        {
            private readonly Stopwatch elapsed=new Stopwatch();
            private Action<double> update;
            private Action finish;
            private double duration;

            // A turn can reverse before its first frame. Keep a single render callback
            // while replacing the motion, and release it as soon as the track settles.
            private void Render(object sender, EventArgs args)
            {
                if (!elapsed.IsRunning) return;
                double progress=elapsed.Elapsed.TotalMilliseconds/duration;
                if(progress<1 && MotionEnabled){update(progress);return;}
                var complete=finish;
                Stop();
                complete();
            }

            internal void Play(double milliseconds,Action<double> render,Action complete)
            {
                duration=milliseconds;
                update=render;
                finish=complete;
                if (!elapsed.IsRunning) CompositionTarget.Rendering += Render;
                elapsed.Restart();
            }

            internal void Stop()
            {
                if (elapsed.IsRunning) CompositionTarget.Rendering -= Render;
                elapsed.Stop();
                update=null;
                finish=null;
            }
        }
    }

    internal sealed partial class GuideWindow
    {
        private readonly PixiSurface pixi = new PixiSurface();
        private bool motionActive;
        private bool motionDisposed;
        private bool closingMotion;
        private readonly Grid pageStage = new Grid();
        private readonly TranslateTransform pageSlide = new TranslateTransform();
        private readonly Dictionary<int, ScrollViewer> slidingPages = new Dictionary<int, ScrollViewer>();
        private int pageTurnVersion;
        private readonly MotionTrack panelTrack=new MotionTrack();
        private readonly MotionTrack pageTrack=new MotionTrack();

        private void EaseGuide(DependencyObject target,DependencyProperty property,double end,int duration,int delay=0)
        {
            double from=(double)target.GetValue(property);
            var view=target as UIElement;
            var transform=target as Animatable;
            target.SetValue(property,end);
            DoubleAnimationUsingKeyFrames motion=null;
            if(MotionEnabled && IsVisible && outline.Opacity>.2 && Math.Abs(end-from)>.001)
            {
                motion=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
                motion.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.Zero)));
                if(delay>0)motion.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
                motion.KeyFrames.Add(new EasingDoubleKeyFrame(end,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(duration+delay)),
                    new CubicEase{EasingMode=EasingMode.EaseOut}));
            }
            if(view!=null)view.BeginAnimation(property,motion);
            else transform.BeginAnimation(property,motion);
        }

        private void LaunchResults()
        {
            var position=new TranslateTransform(0,3);
            rows.RenderTransform=position;
            rows.Opacity=.88;
            EaseGuide(position,TranslateTransform.YProperty,0,125);
            EaseGuide(rows,UIElement.OpacityProperty,1,104);
        }

        private static ScrollViewer NewPageViewport(StackPanel content)
        {
            return new ScrollViewer { Content = content, Focusable = false,
                RenderTransform = new TranslateTransform(),
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private Grid BuildPageStage()
        {
            viewport = NewPageViewport(rows);
            pageStage.Children.Add(viewport);
            pageStage.RenderTransform = pageSlide;
            var clip = new Grid { ClipToBounds = true };
            clip.Children.Add(pageStage);
            clip.SizeChanged += delegate { FinishPageSlide(); };
            clip.IsVisibleChanged += delegate { if (!clip.IsVisible) FinishPageSlide(); };
            return clip;
        }

        private static TranslateTransform OffsetOf(ScrollViewer pane)
        {
            return (TranslateTransform)pane.RenderTransform;
        }

        private void TurnToPage(int target)
        {
            double width = pageStage.ActualWidth;
            if (!pageStage.IsVisible || !IsHitTestVisible || !MotionEnabled || width < 1)
            {
                page = target;
                RenderPage();
                return;
            }

            // Preserve the real on-screen positions when a second press reverses a turn.
            // Keep at most the two visible pages and the destination, even under key repeat.
            double track = pageSlide.X;
            if (slidingPages.Count == 0) slidingPages.Add(page, viewport);
            double left = Double.PositiveInfinity, right = Double.NegativeInfinity;
            double targetX = Double.NaN;
            foreach (var entry in new List<KeyValuePair<int, ScrollViewer>>(slidingPages))
            {
                double x = OffsetOf(entry.Value).X + track;
                if (Math.Abs(x) < width)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    if (entry.Key == target) targetX = x;
                }
                else if (entry.Key != target)
                {
                    pageStage.Children.Remove(entry.Value);
                    slidingPages.Remove(entry.Key);
                }
            }
            if (Double.IsNaN(targetX)) targetX = target > page ? right + width : left - width;
            if (viewport.IsKeyboardFocusWithin) FocusSearch(false);
            viewport.IsEnabled = false;
            viewport.IsHitTestVisible = false;
            if (!slidingPages.TryGetValue(target, out viewport))
            {
                viewport = NewPageViewport(new StackPanel());
                slidingPages.Add(target, viewport);
                pageStage.Children.Add(viewport);
            }
            foreach (var pane in slidingPages.Values) OffsetOf(pane).X += track - targetX;
            OffsetOf(viewport).X = 0;
            viewport.IsEnabled = true;
            viewport.IsHitTestVisible = true;
            rows = (StackPanel)viewport.Content;
            page = target;
            RenderPageContents();

            int version = ++pageTurnVersion;
            double milliseconds = Math.Max(72, Math.Min(224, 195 * Math.Sqrt(Math.Abs(targetX) / width)));
            pageSlide.X = targetX;
            pageTrack.Play(milliseconds, progress=>{
                double remaining=1-progress;
                pageSlide.X=targetX*remaining*remaining;
            },delegate{if(version==pageTurnVersion)FinishPageSlide();});
            if (motionActive && pixi.IsSceneActive && surface.ActualWidth > 0 && surface.ActualHeight > 0)
            {
                var clip = (FrameworkElement)pageStage.Parent;
                var origin = clip.TranslatePoint(new Point(), surface);
                var bounds = new Rect(origin.X / surface.ActualWidth, origin.Y / surface.ActualHeight,
                    clip.ActualWidth / surface.ActualWidth, clip.ActualHeight / surface.ActualHeight);
                pixi.PlayPageTurn(bounds, targetX / width, milliseconds / 1000);
            }
        }

        private void FinishPageSlide()
        {
            if (slidingPages.Count == 0) return;
            pageTrack.Stop();
            pixi.EndPageTurn();
            pageTurnVersion++;
            pageSlide.X = 0;
            foreach (var pane in slidingPages.Values)
                if (pane != viewport) pageStage.Children.Remove(pane);
            slidingPages.Clear();
            OffsetOf(viewport).X = 0;
        }

        private void ConnectMotion()
        {
            Activated += MotionStateChanged;
            Deactivated += MotionStateChanged;
            StateChanged += MotionStateChanged;
            IsVisibleChanged += delegate { UpdateMotion(); };
            IsHitTestVisibleChanged += delegate { UpdateMotion(); };
            hero.SizeChanged += delegate { pixi.SetHeaderHeight(hero.ActualHeight); };
            SystemParameters.StaticPropertyChanged += AnimationPreferenceChanged;
            Closed += delegate { DisposeMotion(); };
        }

        private void MotionStateChanged(object sender, EventArgs args) { UpdateMotion(); }

        private void AnimationPreferenceChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "ClientAreaAnimation" || String.IsNullOrEmpty(args.PropertyName))
                UpdateMotion();
        }

        private void UpdateMotion()
        {
            bool active = IsVisible && (closingMotion || (IsActive && IsHitTestVisible))
                && WindowState != WindowState.Minimized && MotionEnabled;
            if (motionDisposed || active == motionActive) return;
            motionActive = active;
            if (!active) FinishPageSlide();
            pixi.SetActive(active);
            if (active) pixi.Play("open");
        }

        internal void BeginHideMotion()
        {
            SkipIntro();
            FinishPageSlide();
            closingMotion = motionActive;
            if (closingMotion) pixi.Play("close");
        }

        internal void EndHideMotion()
        {
            bool reversing = closingMotion && IsVisible;
            closingMotion = false;
            if (reversing && motionActive) pixi.Play("open");
            UpdateMotion();
        }

        protected override void PlayPress(Button button)
        {
            if (!motionActive || surface.ActualWidth <= 0 || surface.ActualHeight <= 0) return;
            Point origin = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), surface);
            pixi.Play("press", origin.X / surface.ActualWidth, origin.Y / surface.ActualHeight);
        }

        internal void DisposeMotion()
        {
            if (motionDisposed) return;
            motionDisposed = true;
            panelTrack.Stop();
            FinishPageSlide();
            SystemParameters.StaticPropertyChanged -= AnimationPreferenceChanged;
            pixi.Dispose();
        }
    }
}
