using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private readonly Canvas selectionTrack = new Canvas { IsHitTestVisible = false };
        private readonly Border selection = new Border {
            Background = SideSelected, CornerRadius = new CornerRadius(5),
            Child = new Border { Background = Accent, Width = 2, Height = 26,
                HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(1) }
        };
        private readonly TranslateTransform selectionShift = new TranslateTransform();
        private readonly MotionTrack choiceMotion = new MotionTrack();
        private Button currentTab;
        private Grid sheet, leaving;
        private Canvas previousTheme;
        private readonly MotionTrack wave = new MotionTrack();
        private readonly MotionTrack handoff = new MotionTrack();
        internal bool Tucking { get; private set; }

        private void CancelTuck()
        {
            if (!Tucking) return;
            handoff.Stop();
            Tucking = false;
            shell.IsHitTestVisible = true;
            shell.RenderTransform = Transform.Identity;
            shell.Opacity = 1;
        }

        internal void TuckAway()
        {
            SkipIntro();
            if (Tucking) return;
            if (!MotionEnabled || WindowState == WindowState.Minimized) { Hide(); return; }
            Tucking = true;
            EndThemeWave();
            shell.IsHitTestVisible = false;
            var turn = new TranslateTransform();
            shell.RenderTransform = turn;
            handoff.Play(145, t => {
                turn.X = t*t*9;
                shell.Opacity = 1-.28*Smooth(t);
            },delegate {
                Hide();
                CancelTuck();
            });
        }

        private static double Smooth(double t) { return t*t*(3-2*t); }

        private void BuildSelection()
        {
            selection.RenderTransform = selectionShift;
            selection.Visibility = Visibility.Hidden;
            selectionTrack.Children.Add(selection);
            Grid.SetRowSpan(selectionTrack, 3);
            sideBar.Children.Add(selectionTrack);
            sideBar.SizeChanged += delegate { EndGlide(); };
        }

        private void EndGlide()
        {
            choiceMotion.Stop();
            selection.Visibility = Visibility.Hidden;
            if (currentTab != null) currentTab.Background = SideSelected;
        }

        // Only one highlight moves. On a rapid turn its new origin is the last rendered
        // position. The normal button takes over at rest so layout and scrolling stay native.
        private int MoveSelection(Button next, bool animate)
        {
            Button last = currentTab;
            currentTab = next;
            if (!animate || last == null || !last.IsVisible || !next.IsVisible ||
                last == next || next.ActualWidth <= 0)
            {
                EndGlide();
                return 1;
            }
            var from = last.TranslatePoint(new Point(), sideBar);
            var to = next.TranslatePoint(new Point(), sideBar);
            double y = selection.IsVisible ? selectionShift.Y : from.Y;
            selection.Width = next.ActualWidth;
            selection.Height = next.ActualHeight;
            selectionShift.X = to.X;
            selectionShift.Y = y;
            selection.Visibility = Visibility.Visible;
            next.Background = Transparent;
            int direction = to.Y >= from.Y ? 1 : -1;
            // Let long moves to the footer dip under the engraving.
            double stretch = Math.Min(1, Math.Abs(y-to.Y)/240);
            double opacity = selection.Opacity;
            choiceMotion.Play(220+stretch*46, t => {
                double u = 1-t;
                selectionShift.Y = y+(to.Y-y)*(1-u*u*u*(1+1.7*t));
                selection.Opacity = 1-(1-opacity)*u*u-.42*stretch*Math.Sin(t*Math.PI);
            }, EndGlide);
            return direction;
        }

        private void RemoveDeparture()
        {
            if (leaving == null) return;
            var old = leaving;
            leaving = null;
            body.Children.Remove(old);
            old.Children.Clear();
        }

        private void PresentPage(FrameworkElement page, bool animate, int direction, bool redirected)
        {
            // Retain at most one departing view. A returning page is detached before
            // the new presenter is created and keeps its original search and scroll state.
            double start = .12;
            double distance = direction*15;
            if (leaving != null && leaving.Children.Contains(page))
            {
                start = leaving.Opacity;
                distance = ((TranslateTransform)leaving.RenderTransform).Y;
            }
            RemoveDeparture();
            leaving = sheet;
            // When a second click redirects a glide, or rendering is software-only,
            // retire the old tree now. Keep the header, highlight and arriving page in motion.
            bool blend = animate && !redirected && (RenderCapability.Tier >> 16) > 0;
            if (!blend) RemoveDeparture();
            else if (leaving != null)
            {
                var old = leaving;
                old.IsHitTestVisible = false;
                KeyboardNavigation.SetTabNavigation(old,KeyboardNavigationMode.None);
                var drift = (TranslateTransform)old.RenderTransform;
                double from = drift.Y;
                drift.Y = -direction*10;
                Ease(drift, TranslateTransform.YProperty, from, drift.Y, 155);
                var release = new DoubleAnimation(old.Opacity,0,TimeSpan.FromMilliseconds(143)) {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut },
                    FillBehavior = FillBehavior.Stop
                };
                release.Completed += delegate { if (leaving == old) RemoveDeparture(); };
                old.Opacity = 0;
                old.BeginAnimation(OpacityProperty,release);
            }
            var offset = new TranslateTransform();
            sheet = new Grid { RenderTransform = offset };
            sheet.Children.Add(page);
            body.Children.Add(sheet);
            if (!animate) return;
            Ease(offset,TranslateTransform.YProperty,redirected ? direction*6 : distance,0,redirected ? 158 : 274);
            if (!redirected) Appear(sheet,blend ? 224 : 142,blend ? start : .72);
            // A short lead for the heading, then reveal the lower sections in order.
            var grid = page as Grid;
            if (!redirected && grid != null)
                foreach (UIElement row in grid.Children)
                {
                    int i = Math.Min(Grid.GetRow(row), 3);
                    if (i == 0 || row.Visibility != Visibility.Visible || row.Opacity != 1 ||
                        row.RenderTransform != Transform.Identity || row.HasAnimatedProperties) continue;
                    var rise = new TranslateTransform();
                    row.RenderTransform = rise;
                    var move = new DoubleAnimation(5+i*2,0,TimeSpan.FromMilliseconds(205+i*24)) {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                        FillBehavior = FillBehavior.Stop
                    };
                    move.Completed += delegate { if (row.RenderTransform == rise) row.ClearValue(RenderTransformProperty); };
                    rise.BeginAnimation(TranslateTransform.YProperty,move);
                }
            Rise(crumb, -direction*5, .36);
            if (!redirected && sideArtwork.IsVisible) Rise(sideArtwork, direction*4, .80);
        }

        // Capture just the *outgoing* palette once. The new page stays live underneath
        // the cutout, including editors, keyboard focus and any running pen replay.
        private BitmapSource CaptureTheme()
        {
            if (!IsVisible || !MotionEnabled || shell.ActualWidth < 1 || shell.ActualHeight < 1) return null;
            double w = shell.ActualWidth, h = shell.ActualHeight;
            double dpi = PresentationSource.FromVisual(shell).CompositionTarget.TransformToDevice.M11;
            double scale = Math.Min(dpi, Math.Sqrt(2000000/(w*h)));
            var snapshot = new RenderTargetBitmap((int)Math.Ceiling(w*scale),(int)Math.Ceiling(h*scale),
                96*scale,96*scale,PixelFormats.Pbgra32);
            // Render the actual root directly. In maximized windows the chrome adds
            // a non-zero margin, so map its local client bounds to the bitmap origin.
            Vector offset = VisualTreeHelper.GetOffset(shell);
            if (offset == new Vector()) snapshot.Render(shell);
            else
            {
                var local = new DrawingVisual();
                using (var dc = local.RenderOpen())
                    dc.DrawRectangle(new VisualBrush(shell) { ViewboxUnits = BrushMappingMode.Absolute,
                        Viewbox = new Rect(offset.X,offset.Y,w,h) }, null, new Rect(0,0,w,h));
                snapshot.Render(local);
            }
            snapshot.Freeze();
            return snapshot;
        }

        private void EndThemeWave()
        {
            if (previousTheme == null) return;
            shell.Children.Remove(previousTheme);
            wave.Stop();
            previousTheme = null;
        }

        // Each tile samples the same bitmap at device pixel boundaries. Only tiles
        // intersecting the moving arc get a new clip. Fully revealed tiles drop out.
        private sealed class WaveTile : Border
        {
            private readonly Point center;
            private readonly double near, far;
            private readonly RectangleGeometry bounds;

            internal WaveTile(BitmapSource source, Rect area, Size size, Point origin)
            {
                Width = area.Width;
                Height = area.Height;
                Canvas.SetLeft(this,area.X);
                Canvas.SetTop(this,area.Y);
                Background = new ImageBrush(source) {
                    Viewbox = new Rect(area.X/size.Width,area.Y/size.Height,Width/size.Width,Height/size.Height)
                };
                center = new Point(origin.X-area.X,origin.Y-area.Y);
                double dx = Math.Max(0,Math.Max(-center.X,center.X-Width));
                double dy = Math.Max(0,Math.Max(-center.Y,center.Y-Height));
                near = Math.Sqrt(dx*dx+dy*dy);
                dx = Math.Max(center.X, Width-center.X);
                dy = Math.Max(center.Y, Height-center.Y);
                far = Math.Sqrt(dx*dx+dy*dy);
                // Only the circular edge should be antialiased, never a shared tile edge.
                bounds = new RectangleGeometry(new Rect(-2,-2,Width+4,Height+4));
            }

            internal bool Reveal(double radius)
            {
                if (radius <= near) return false;
                if (radius >= far)
                {
                    Visibility = Visibility.Hidden;
                    return true;
                }
                Clip = Geometry.Combine(bounds,new EllipseGeometry(center,radius,radius),
                    GeometryCombineMode.Exclude,null);
                return false;
            }
        }

        private void RevealTheme(BitmapSource cover)
        {
            EndThemeWave();
            if (cover == null) return;
            var size = shell.RenderSize;
            var point = themeButton.TranslatePoint(new Point(themeButton.ActualWidth/2,themeButton.ActualHeight/2),shell);
            double x = Math.Max(size.Width-point.X,point.X), y = Math.Max(size.Height-point.Y,point.Y);
            double radius = Math.Sqrt(x*x+y*y)+2;
            var layer = previousTheme = new Canvas { IsHitTestVisible=false, ClipToBounds=true };
            const int columns=10, rows=8;
            var tiles = new List<WaveTile>(columns*rows);
            double dpi = PresentationSource.FromVisual(shell).CompositionTarget.TransformToDevice.M11;
            for (int row=0; row<rows; row++)
            for (int col=0; col<columns; col++)
            {
                double left = Math.Round(col*size.Width*dpi/columns)/dpi;
                double right = Math.Round((col+1)*size.Width*dpi/columns)/dpi;
                double top = Math.Round(row*size.Height*dpi/rows)/dpi;
                double bottom = Math.Round((row+1)*size.Height*dpi/rows)/dpi;
                var tile = new WaveTile(cover,new Rect(left,top,right-left,bottom-top),size,point);
                layer.Children.Add(tile);
                tiles.Add(tile);
            }
            Panel.SetZIndex(layer,50);
            Grid.SetColumnSpan(layer,2);
            shell.Children.Add(layer);
            wave.Play(435,t => {
                double edge = radius*Smooth(t);
                for (int i=tiles.Count-1; i>=0; i--)
                    if (tiles[i].Reveal(edge)) tiles.RemoveAt(i);
            },EndThemeWave);
        }
    }
}
