using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Xml;

namespace AtriKeys
{
    // All paths in an icon use the same reversible timeline. At rest the drawing
    // is retained by WPF, with no timer or per-frame callback.
    internal sealed class MotionIcon : FrameworkElement
    {
        private sealed class Part
        {
            internal readonly Geometry Shape;
            internal readonly double Weight;
            private readonly double dx, dy, angle, cx, cy, sx, sy, delay, startAlpha, endAlpha;
            private readonly MatrixTransform end;

            internal Part(XmlElement path)
            {
                Shape = Geometry.Parse("F0 " + path.GetAttribute("d"));
                Shape.Freeze();
                if (path.GetAttribute("fill") == "none")
                    Weight = XmlConvert.ToDouble(path.GetAttribute("stroke-width"));
                var move = Values(path,"data-move",0,0,0,12,12,1,1);
                dx = move[0]; dy = move[1]; angle = move[2]; cx = move[3];
                cy = move[4]; sx = move[5]-1; sy = move[6]-1;
                var alpha = Values(path,"data-alpha",1,1);
                startAlpha = alpha[0]; endAlpha = alpha[1];
                if (path.HasAttribute("data-delay")) delay = XmlConvert.ToDouble(path.GetAttribute("data-delay"));
                if (path.HasAttribute("data-move")) end = At(1);
            }

            private static double[] Values(XmlElement path, string name, params double[] values)
            {
                if (!path.HasAttribute(name)) return values;
                var fields = path.GetAttribute(name).Split(new[]{' '}, StringSplitOptions.RemoveEmptyEntries);
                for (int i=0; i<fields.Length; i++)
                    values[i] = double.Parse(fields[i], CultureInfo.InvariantCulture);
                return values;
            }

            private MatrixTransform At(double t)
            {
                Matrix m = Matrix.Identity;
                m.ScaleAt(1+sx*t,1+sy*t,cx,cy);
                if (angle != 0) m.RotateAt(angle*t,cx,cy);
                m.Translate(dx*t,dy*t);
                var transform = new MatrixTransform(m);
                transform.Freeze();
                return transform;
            }

            internal void Draw(DrawingContext dc, double progress, Brush ink, Pen pen)
            {
                double u = Math.Max(0,(progress-delay)/(1-delay));
                double t = u*u*(3-2*u);
                double alpha = startAlpha + (endAlpha-startAlpha)*t;
                if (alpha <= 0) return;
                bool transform = end != null && t > 0;
                if (transform) dc.PushTransform(t == 1 ? end : At(t));
                if (alpha < 1) dc.PushOpacity(alpha);
                dc.DrawGeometry(pen == null ? ink : null,pen,Shape);
                if (alpha < 1) dc.Pop();
                if (transform) dc.Pop();
            }
        }

        private static Dictionary<string,Part[]> ReadSheets()
        {
            var icons = new Dictionary<string,Part[]>();
            foreach (string sheet in new[]{"Navigation","Tools","Actions","Orbit","Pen","Stroke"})
            {
                var svg = new XmlDocument();
                using (var stream = typeof(MotionIcon).Assembly.GetManifestResourceStream(
                    "AtriKeys.nocturne.motion."+sheet+".svg")) svg.Load(stream);
                foreach (XmlElement symbol in svg.GetElementsByTagName("symbol"))
                {
                    var parts = new List<Part>();
                    foreach (XmlElement path in symbol.GetElementsByTagName("path")) parts.Add(new Part(path));
                    icons.Add(symbol.GetAttribute("id"),parts.ToArray());
                }
            }
            return icons;
        }

        private static readonly Dictionary<string,Part[]> Library = ReadSheets();
        internal static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
            "Progress",typeof(double),typeof(MotionIcon),new FrameworkPropertyMetadata(0d,
                FrameworkPropertyMetadataOptions.AffectsRender));

        private readonly Brush ink;
        private readonly Part[] parts;
        private readonly Pen[] pens;
        private readonly ScaleTransform units;
        private SaitriWindow.ControlFace owner;

        internal MotionIcon(string name, Brush color, double size)
        {
            parts = Library[name];
            ink = color;
            Width = Height = size;
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Center;
            Focusable = IsHitTestVisible = false;
            units = new ScaleTransform(size/24,size/24);
            units.Freeze();
            pens = new Pen[parts.Length];
            for (int i=0; i<parts.Length; i++)
            {
                if (parts[i].Weight == 0) continue;
                pens[i] = new Pen(ink,parts[i].Weight * (size <= 18 ? 1.14 : 1)) {
                    StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            }
            IsVisibleChanged += VisibilityChanged;
        }

        // Resolve the nearest button once, even for a glyph nested inside a caption
        // or menu item. Recycled pages and replaced icons detach on the same path.
        private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (owner != null) owner.IconStateChanged -= SetActive;
            owner = null;
            if (!IsVisible)
            {
                SetActive(false);
                return;
            }
            for (DependencyObject p = VisualTreeHelper.GetParent(this); p != null; p = VisualTreeHelper.GetParent(p))
            {
                owner = p as SaitriWindow.ControlFace;
                if (owner == null) continue;
                owner.IconStateChanged += SetActive;
                if (owner.IconActive) SetActive(true);
                break;
            }
        }

        internal void SetActive(bool active)
        {
            double target = active && SaitriWindow.MotionEnabled ? 1 : 0;
            double from = (double)GetValue(ProgressProperty);
            SetValue(ProgressProperty,target);
            double distance = Math.Abs(target-from);
            BeginAnimation(ProgressProperty,IsVisible && SaitriWindow.MotionEnabled && distance > .001
                ? new DoubleAnimation(from,target,TimeSpan.FromMilliseconds((active ? 220 : 180)*distance)) {
                    FillBehavior = FillBehavior.Stop } : null);
        }

        // Petals draw the same Illustrator paths directly into their retained
        // visual without adding a control or an input target to the wheel.
        internal static void Stamp(DrawingContext dc,string name,Point center,double size,Brush ink)
        {
            dc.PushTransform(new TranslateTransform(center.X-size*.5,center.Y-size*.5));
            dc.PushTransform(new ScaleTransform(size/24,size/24));
            foreach(var part in Library[name])
            {
                var pen=part.Weight==0?null:new Pen(ink,part.Weight*(size<=18?1.14:1)){
                    StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
                part.Draw(dc,0,ink,pen);
            }
            dc.Pop();dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double progress = (double)GetValue(ProgressProperty);
            dc.PushTransform(units);
            for (int i=0; i<parts.Length; i++) parts[i].Draw(dc,progress,ink,pens[i]);
            dc.Pop();
        }
    }
}
