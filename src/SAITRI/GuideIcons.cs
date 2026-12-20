using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml;

namespace AtriKeys
{
    internal static class GuideIcons
    {
        // Cache only the vector data. Each visual keeps its caller's live theme brush.
        private static readonly Dictionary<string, Glyph> Glyphs = new Dictionary<string, Glyph>();

        private sealed class Layer
        {
            internal Geometry Shape;
            internal bool Filled;
            internal double StrokeWidth;
        }

        private sealed class Glyph
        {
            internal Rect ViewBox;
            internal string Color;
            internal readonly List<Layer> Layers = new List<Layer>();
        }

        // Nocturne uses monochrome paths, round pens, and a translated wordmark in each lockup.
        private static Glyph Read(string id)
        {
            Glyph glyph;
            if (Glyphs.TryGetValue(id, out glyph)) return glyph;
            var xml = new XmlDocument();
            using (var stream = typeof(GuideIcons).Assembly.GetManifestResourceStream("AtriKeys.nocturne." + id + ".svg"))
                xml.Load(stream);
            glyph = new Glyph { ViewBox = Rect.Parse(xml.DocumentElement.GetAttribute("viewBox")) };
            foreach (XmlElement path in xml.GetElementsByTagName("path"))
            {
                var winding = path.GetAttribute("fill-rule") == "evenodd" ? "F0 " : "F1 ";
                var geometry = Geometry.Parse(winding + path.GetAttribute("d"));
                var group = (XmlElement)path.ParentNode;
                if (group.HasAttribute("transform"))
                {
                    var position = Point.Parse(group.GetAttribute("transform").Substring("translate(".Length).TrimEnd(')'));
                    geometry = geometry.Clone();
                    geometry.Transform = new TranslateTransform(position.X, position.Y);
                }
                geometry.Freeze();
                var fill = path.GetAttribute("fill");
                glyph.Color = fill == "none" ? path.GetAttribute("stroke") : fill;
                glyph.Layers.Add(new Layer {
                    Shape = geometry, Filled = fill != "none",
                    StrokeWidth = path.HasAttribute("stroke") && path.GetAttribute("stroke") != "none"
                        ? XmlConvert.ToDouble(path.GetAttribute("stroke-width")) : 0
                });
            }
            Glyphs.Add(id, glyph);
            return glyph;
        }

        internal static UIElement Get(string name, Brush foreground, double size)
        {
            if (name != "mark" && name != "wordmark" && name != "lockup-dark" && name != "lockup-light")
                return new MotionIcon(name,foreground,size);
            var glyph = Read(name);
            if (foreground == null) foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(glyph.Color));
            var drawing = new DrawingGroup();
            using (var dc = drawing.Open())
            {
                dc.DrawRectangle(Brushes.Transparent, null, glyph.ViewBox);
                foreach (var layer in glyph.Layers)
                {
                    Pen pen = null;
                    if (layer.StrokeWidth > 0)
                        pen = new Pen(foreground, layer.StrokeWidth) {
                            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
                        };
                    dc.DrawGeometry(layer.Filled ? foreground : null, pen, layer.Shape);
                }
            }
            return new Image {
                Source = new DrawingImage(drawing), Width = size, Height = size * glyph.ViewBox.Height / glyph.ViewBox.Width,
                Stretch = Stretch.Uniform, IsHitTestVisible = false, Focusable = false,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
            };
        }

        internal static Geometry[] BrandParts(bool letters)
        {
            var glyph = Read(letters ? "wordmark" : "mark");
            var parts = new List<Geometry>();
            if (letters)
            {
                foreach (var layer in glyph.Layers) parts.Add(layer.Shape);
            }
            else
            {
                // The mark uses one closed contour per petal. Keep the wordmark's
                // counters in the original compound paths above.
                var mark = PathGeometry.CreateFromGeometry(glyph.Layers[0].Shape);
                foreach (var figure in mark.Figures)
                {
                    var path = new PathGeometry(new[] { figure });
                    path.Freeze();
                    parts.Add(path);
                }
            }
            return parts.ToArray();
        }

        internal static UIElement Wordmark(Brush foreground, double width)
        {
            return Get("wordmark", foreground, width);
        }

        internal static UIElement Lockup(bool darkBackground, double width)
        {
            return Get(darkBackground ? "lockup-dark" : "lockup-light", null, width);
        }
    }
}
