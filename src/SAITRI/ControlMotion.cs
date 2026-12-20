using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AtriKeys
{
    internal abstract partial class SaitriWindow
    {
        // The template owns these transforms. Card lifts, rail icons and page
        // transitions remain free to move the parent or its content independently.
        protected internal sealed class ControlFace : Border
        {
            internal static readonly DependencyProperty HotBrushProperty =
                DependencyProperty.Register("HotBrush", typeof(Brush), typeof(ControlFace),
                    new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
            internal static readonly DependencyProperty HotProperty =
                DependencyProperty.Register("Hot", typeof(bool), typeof(ControlFace),
                    new PropertyMetadata(false, (d,e) => ((ControlFace)d).HoverChanged((bool)e.NewValue)));
            internal static readonly DependencyProperty DownProperty =
                DependencyProperty.Register("Down", typeof(bool), typeof(ControlFace),
                    new PropertyMetadata(false, (d,e) => ((ControlFace)d).PressChanged((bool)e.NewValue)));
            internal static readonly DependencyProperty FocusedProperty =
                DependencyProperty.Register("Focused", typeof(bool), typeof(ControlFace),
                    new PropertyMetadata(false, (d,e) => ((ControlFace)d).FocusChanged((bool)e.NewValue)));
            private static readonly DependencyProperty FocusAmountProperty =
                DependencyProperty.Register("FocusAmount", typeof(double), typeof(ControlFace),
                    new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
            private static readonly DependencyProperty WashProperty =
                DependencyProperty.Register("Wash", typeof(double), typeof(ControlFace),
                    new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
            private static readonly DependencyProperty LightProperty =
                DependencyProperty.Register("Light", typeof(double), typeof(ControlFace),
                    new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

            private ScaleTransform scale;
            private RadialGradientBrush light, glint;
            private static readonly Pen FocusPen = new Pen(FocusRing, 1.25);

            public ControlFace()
            {
                IsEnabledChanged += delegate {
                    // Disabling an editor's entire background should not animate every row.
                    var owner = TemplatedParent as UIElement;
                    bool direct = owner != null && owner.ReadLocalValue(IsEnabledProperty) != DependencyProperty.UnsetValue;
                    FadeTo(this, RestOpacity(), direct ? (IsEnabled ? 140 : 90) : 0);
                    UpdateIcons();
                };
            }

            internal event Action<bool> IconStateChanged;
            internal bool IconActive { get; private set; }
            private bool keyboardFocus;

            private void FocusChanged(bool focused)
            {
                keyboardFocus = focused && !IsMouseOver;
                Fade(FocusAmountProperty, focused ? 1 : 0, focused ? 105 : 150);
                UpdateIcons();
            }

            private void UpdateIcons()
            {
                bool active = IsEnabled && (keyboardFocus || (bool)GetValue(HotProperty) || (bool)GetValue(DownProperty));
                if (active == IconActive) return;
                IconActive = active;
                if (IconStateChanged != null) IconStateChanged(active);
            }

            private double RestOpacity()
            {
                if (!IsEnabled) return .32;
                return !MotionEnabled && (bool)GetValue(DownProperty) ? .76 : 1;
            }

            // Take the current animated value when reversing. The underlying
            // property always holds the resting value, even on an interrupted tap.
            private void Fade(DependencyProperty property, double target, int milliseconds)
            {
                double current = (double)GetValue(property);
                SetValue(property, target);
                BeginAnimation(property, MotionEnabled && IsVisible && current != target
                    ? Tween(current, target, milliseconds, false) : null);
            }

            private void HoverChanged(bool over)
            {
                UpdateIcons();
                var brush = GetValue(HotBrushProperty) as Brush;
                if (brush == null || brush == Brushes.Transparent) return;
                if (over)
                {
                    glint = null;
                    if (MotionEnabled && IsVisible && IsMouseOver && brush != AppRed &&
                        ActualWidth <= 360 && ActualHeight <= 68)
                    {
                        var color = ((SolidColorBrush)(Background == Primary ? OnPrimary : Accent)).Color;
                        double radius = Math.Min(82, Math.Max(25, ActualWidth * .52));
                        glint = new RadialGradientBrush(Color.FromArgb(22,color.R,color.G,color.B),
                            Color.FromArgb(0,color.R,color.G,color.B)) {
                            MappingMode = BrushMappingMode.Absolute, RadiusX = radius, RadiusY = radius,
                            Center = Mouse.GetPosition(this), GradientOrigin = Mouse.GetPosition(this)
                        };
                    }
                }
                Fade(WashProperty, over ? 1 : 0, over ? 105 : 145);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (glint == null || !MotionEnabled || !IsEnabled) return;
                var p = e.GetPosition(this);
                if ((p-glint.Center).LengthSquared < 4) return;
                glint.Center = glint.GradientOrigin = p;
            }

            private void Flash()
            {
                var center = new Point(ActualWidth / 2, ActualHeight / 2);
                if (IsMouseOver && Mouse.LeftButton == MouseButtonState.Pressed)
                    center = Mouse.GetPosition(this);
                double radius = Math.Min(90, Math.Max(25, ActualWidth * .65));
                var color = ((SolidColorBrush)(Background == Primary ? OnPrimary : Accent)).Color;
                light = new RadialGradientBrush(color, Color.FromArgb(0, color.R, color.G, color.B)) {
                    MappingMode = BrushMappingMode.Absolute, Center = center, GradientOrigin = center,
                    RadiusX = radius, RadiusY = radius
                };
                light.Freeze();
                Fade(LightProperty, .24, 60);
            }

            private void PressChanged(bool down)
            {
                UpdateIcons();
                // Reduced motion still confirms a held pointer or Space key.
                if (!MotionEnabled || !IsEnabled) FadeTo(this,RestOpacity(),0);
                if (!MotionEnabled || !IsVisible || ActualWidth <= 0)
                {
                    RenderTransform = Transform.Identity;
                    scale = null;
                    BeginAnimation(LightProperty, null);
                    SetValue(LightProperty, 0d);
                    return;
                }
                if (scale == null)
                {
                    RenderTransformOrigin = new Point(.5, .5);
                    RenderTransform = scale = new ScaleTransform();
                }
                double depth = Math.Min(.063, 2.75 / Math.Max(ActualWidth, ActualHeight));
                double target = down ? 1 - depth : 1;
                double from = scale.ScaleX;
                if (down) Flash();
                else
                {
                    // A very short tap can finish before the first render.
                    from = Math.Min(from, 1 - depth * .58);
                    double strength = Math.Max(.16, (double)GetValue(LightProperty));
                    SetValue(LightProperty, 0d);
                    BeginAnimation(LightProperty, Tween(strength, 0, 215, false));
                }
                scale.ScaleX = scale.ScaleY = target;
                var motion = Tween(from, target, down ? 75 : 180, !down);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, motion);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, motion);
            }

            internal void Confirm()
            {
                if (IsVisible && MotionEnabled && !(bool)GetValue(DownProperty) &&
                    (double)GetValue(LightProperty) <= 0)
                {
                    PressChanged(true);
                    PressChanged(false);
                }
            }

            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);
                double hot = (double)GetValue(WashProperty), glow = (double)GetValue(LightProperty);
                double focus = (double)GetValue(FocusAmountProperty);
                if (hot <= 0 && glow <= 0 && focus <= 0) return;
                var b = BorderThickness;
                if (ActualWidth <= b.Left + b.Right || ActualHeight <= b.Top + b.Bottom) return;
                var area = new Rect(b.Left, b.Top, ActualWidth - b.Left - b.Right, ActualHeight - b.Top - b.Bottom);
                double r = Math.Max(0, CornerRadius.TopLeft - b.Left);
                if (hot > 0)
                {
                    // Keep selected tabs legible when the pointer rests on them.
                    dc.PushOpacity(hot * (Background == SideSelected || Background == AccentSoft ? .36 : 1));
                    dc.DrawRoundedRectangle((Brush)GetValue(HotBrushProperty), null, area, r, r);
                    if (glint != null && MotionEnabled) dc.DrawRoundedRectangle(glint, null, area, r, r);
                    dc.Pop();
                }
                if (glow > 0 && light != null)
                {
                    dc.PushOpacity(glow);
                    dc.DrawRoundedRectangle(light, null, area, r, r);
                    dc.Pop();
                }
                if (focus > 0 && ActualWidth > 2 && ActualHeight > 2)
                {
                    dc.PushOpacity(focus);
                    dc.DrawRoundedRectangle(null, FocusPen, new Rect(.75,.75,ActualWidth-1.5,ActualHeight-1.5),
                        CornerRadius.TopLeft,CornerRadius.TopLeft);
                    dc.Pop();
                }
            }
        }

        private static DoubleAnimation Tween(double from, double to, int milliseconds, bool rebound)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds)) {
                EasingFunction = rebound
                    ? (IEasingFunction)new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .5 }
                    : new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
        }

        protected static void AnimatePopup(Popup popup)
        {
            popup.PopupAnimation = PopupAnimation.None;
            popup.Opened -= PopupOpened;
            popup.Opened += PopupOpened;
        }

        private static void PopupOpened(object sender, EventArgs args)
        {
            var popup = (Popup)sender;
            OpenMenuFace(popup.Child as FrameworkElement, popup.PlacementTarget);
        }

        private static void OpenMenuFace(FrameworkElement panel, UIElement anchor)
        {
            if (panel == null) return;
            panel.BeginAnimation(OpacityProperty, null);
            panel.RenderTransform = Transform.Identity;
            if (!MotionEnabled) return;
            bool above = anchor != null && PresentationSource.FromVisual(anchor) != null &&
                PresentationSource.FromVisual(panel) != null &&
                panel.PointToScreen(new Point()).Y < anchor.PointToScreen(new Point()).Y;
            panel.RenderTransformOrigin = new Point(.14, above ? 1 : 0);
            var growth = new ScaleTransform();
            panel.RenderTransform = growth;
            growth.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(.98, 1, 165, false));
            growth.BeginAnimation(ScaleTransform.ScaleYProperty, Tween(.948, 1, 185, false));
            panel.BeginAnimation(OpacityProperty, Tween(.52, panel.Opacity, 120, false));
        }
    }
}
