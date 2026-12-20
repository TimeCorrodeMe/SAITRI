using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AtriKeys
{
    internal abstract partial class SaitriWindow
    {
        // Never animate a shared palette brush. An interrupted tint resumes at its
        // displayed color and yields to the live palette once the transition ends.
        private static readonly DependencyProperty DestinationProperty =
            DependencyProperty.RegisterAttached("Destination", typeof(Brush), typeof(SaitriWindow));

        protected internal static void Tint(FrameworkElement element, DependencyProperty property,
            Brush target, int ms = 135)
        {
            var old = element.GetValue(property) as SolidColorBrush;
            var next = target as SolidColorBrush;
            if (old == target && old != null) return;
            if (!element.IsVisible || !MotionEnabled || old == null || next == null || ms <= 0)
            {
                element.SetCurrentValue(property, target);
                return;
            }
            if (old.GetValue(DestinationProperty) == target) return;
            var from = old.Color;
            var to = next.Color;
            // Brushes.Transparent is transparent white. Preserve hue on dark surfaces.
            if (from.A == 0) from = Color.FromArgb(0,to.R,to.G,to.B);
            if (to.A == 0) to = Color.FromArgb(0,from.R,from.G,from.B);
            if (from == to) { element.SetCurrentValue(property, target); return; }

            var local = new SolidColorBrush(to);
            local.SetValue(DestinationProperty, target);
            var change = new ColorAnimation(from,to,TimeSpan.FromMilliseconds(ms)) {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop
            };
            change.Completed += delegate {
                if (element.GetValue(property) == local) element.SetCurrentValue(property, target);
            };
            element.SetCurrentValue(property, local);
            local.BeginAnimation(SolidColorBrush.ColorProperty, change);
        }

        protected internal static void FadeTo(UIElement element, double opacity, int ms = 125)
        {
            double from = element.Opacity;
            element.Opacity = opacity;
            element.BeginAnimation(OpacityProperty, MotionEnabled && element.IsVisible && from != opacity && ms > 0
                ? Tween(from, opacity, ms, false) : null);
        }

        protected internal static void FieldMotion(Border frame, TextBox input)
        {
            var resting = frame.BorderBrush ?? Transparent;
            if (frame.BorderBrush == null) frame.BorderBrush = resting;
            MotionIcon lens = null;
            var panel = frame.Child as Panel;
            if (panel != null)
                foreach (UIElement child in panel.Children)
                    if (child is MotionIcon) { lens = (MotionIcon)child; break; }
            Action update = delegate {
                var focus = input.IsKeyboardFocusWithin;
                var color = focus ? FocusRing : frame.IsMouseOver && input.IsEnabled ? Halo : resting;
                Tint(frame, Border.BorderBrushProperty, color, focus ? 110 : 155);
                if (lens != null) lens.SetActive(focus || (frame.IsMouseOver && input.IsEnabled));
            };
            frame.MouseEnter += delegate { update(); };
            frame.MouseLeave += delegate { update(); };
            input.IsKeyboardFocusWithinChanged += delegate { update(); };
            input.IsEnabledChanged += delegate { update(); };
        }

        protected internal static void PulseFavorite(UIElement icon)
        {
            if (icon == null || !MotionEnabled) return;
            var scale = new ScaleTransform();
            icon.RenderTransformOrigin = new Point(.5, .5);
            icon.RenderTransform = scale;
            var pulse = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            pulse.KeyFrames.Add(new LinearDoubleKeyFrame(.84,TimeSpan.Zero));
            pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.18,TimeSpan.FromMilliseconds(110),
                new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1,TimeSpan.FromMilliseconds(255),
                new CubicEase { EasingMode = EasingMode.EaseOut }));
            pulse.Completed += delegate {
                if (icon.RenderTransform == scale) icon.RenderTransform = Transform.Identity;
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
        }
    }
}
