using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml;

namespace AtriKeys
{
    internal abstract partial class SaitriWindow
    {
        // The four Illustrator layers share one palette. Keep the live theme brushes
        // on retained WPF drawings so an open search responds to a theme change.
        protected static class Stationery
        {
            internal static readonly Dictionary<string,DrawingImage> Plates = Load();

            private static Dictionary<string,DrawingImage> Load()
            {
                var colors = new Dictionary<string,Brush> {
                    {"#215E62", Primary}, {"#DFF1EF", AccentSoft}, {"#FFFFFF", Surface},
                    {"#47918B", ThemeBrush("#47918B","#80BDBA")}, {"#A1D7CE", ThemeBrush("#A1D7CE","#487B80")},
                    {"#CC9058", ThemeBrush("#BB7842","#F2C590")}, {"#BCDBD9", ThemeBrush("#BCDBD9","#446275")}
                };
                var plates = new Dictionary<string,DrawingImage>();
                var svg = new XmlDocument();
                using (var stream = typeof(SaitriWindow).Assembly.GetManifestResourceStream("AtriKeys.nocturne.Stationery.svg"))
                    svg.Load(stream);
                foreach (XmlElement group in svg.GetElementsByTagName("g"))
                {
                    var drawing = new DrawingGroup();
                    using (var dc = drawing.Open())
                    {
                        dc.DrawRectangle(Transparent, null, new Rect(0,0,192,112));
                        foreach (XmlElement path in group.GetElementsByTagName("path"))
                        {
                            string fill = path.GetAttribute("fill");
                            Pen stroke = null;
                            if (path.HasAttribute("stroke"))
                                stroke = new Pen(colors[path.GetAttribute("stroke")], XmlConvert.ToDouble(path.GetAttribute("stroke-width"))) {
                                    StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round, LineJoin=PenLineJoin.Round };
                            var shape = Geometry.Parse(path.GetAttribute("d"));
                            shape.Freeze();
                            dc.DrawGeometry(fill == "none" ? null : colors[fill], stroke, shape);
                        }
                    }
                    plates.Add(group.GetAttribute("id"), new DrawingImage(drawing));
                }
                return plates;
            }
        }
    }

    internal sealed partial class StudioWindow
    {
        private sealed class EmptyState : Border
        {
            private string lastTitle, lastDetail;

            internal EmptyState()
            {
                HorizontalAlignment = HorizontalAlignment.Center;
                VerticalAlignment = VerticalAlignment.Center;
                Visibility = Visibility.Collapsed;
            }

            internal void Show(string art, string title, string detail = null, string caption = null, Action action = null)
            {
                // Typing further into a zero-result search must not restart the entrance.
                if (IsVisible && title == lastTitle && detail == lastDetail) return;
                lastTitle = title;
                lastDetail = detail;
                var stack = new StackPanel { MaxWidth=435 };
                if (art != null)
                    stack.Children.Add(new Image { Source=Stationery.Plates[art], Width=168, Height=98,
                        Margin=new Thickness(0,0,0,10), IsHitTestVisible=false });
                var heading = Label(title, 16, Ink, FontWeights.SemiBold);
                heading.TextAlignment = TextAlignment.Center;
                stack.Children.Add(heading);
                if (detail != null)
                {
                    var info = Label(detail, 13, Muted, FontWeights.Normal);
                    info.Margin = new Thickness(0,6,0,0);
                    info.TextAlignment = TextAlignment.Center;
                    info.TextWrapping = TextWrapping.Wrap;
                    stack.Children.Add(info);
                }
                if (action != null)
                {
                    var button = ProfileButton(caption, Math.Max(102,caption.Length*14+28), true, action);
                    button.HorizontalAlignment = HorizontalAlignment.Center;
                    button.Height = 34;
                    button.Margin = new Thickness(0,17,0,0);
                    stack.Children.Add(button);
                }
                Child = new Viewbox { StretchDirection=StretchDirection.DownOnly, Child=stack };
                Visibility = Visibility.Visible;
                if (art != null && IsVisible) Rise(stack,6,.6);
            }
        }
    }
}
