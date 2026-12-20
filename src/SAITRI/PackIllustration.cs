using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        // The pack banners use live theme brushes. The smaller illustrations
        // keep Illustrator's original inks and can be shared between windows.
        private static DrawingImage PlateLayer(XmlNode group,double width,double height,IDictionary<string,Brush> palette=null)
        {
            var drawing=new DrawingGroup();
            using(var dc=drawing.Open())
            {
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,width,height));
                foreach(XmlElement path in group.ChildNodes)
                {
                    var shape=Geometry.Parse(path.GetAttribute("d"));
                    shape.Freeze();
                    string fill=path.GetAttribute("fill");
                    double alpha=XmlConvert.ToDouble(path.GetAttribute("opacity"));
                    // A separate transparency group for every stroke forces
                    // thousands of offscreen blends in the software renderer.
                    bool composite=alpha<1&&(palette!=null||(fill!="none"&&path.HasAttribute("stroke")));
                    double ink=composite?1:alpha;
                    Pen stroke=null;
                    if(path.HasAttribute("stroke"))
                        stroke=new Pen(PlateColor(path.GetAttribute("stroke"),palette,ink),XmlConvert.ToDouble(path.GetAttribute("stroke-width")))
                            {StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
                    if(composite)dc.PushOpacity(alpha);
                    dc.DrawGeometry(fill=="none"?null:PlateColor(fill,palette,ink),stroke,shape);
                    if(composite)dc.Pop();
                }
            }
            var image=new DrawingImage(drawing);
            if(palette==null)image.Freeze();
            return image;
        }

        private static Brush PlateColor(string hex,IDictionary<string,Brush> palette,double opacity)
        {
            return palette==null?new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)){Opacity=opacity}:palette[hex];
        }

        // Each Illustrator board retains independent orbits, ink and stars.
        // Crop from both ends so the central motif never stretches.
        private sealed class PackIllustration : Grid
        {
            private static readonly Brush jade=ThemeBrush("#277370","#9CD9D5");
            private readonly Image[] portrait,practice;
            private BrushPack shown;

            internal PackIllustration()
            {
                IsHitTestVisible=false;
                ClipToBounds=true;
                Margin=new Thickness(4,-5,6,-5);
                var mask=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
                mask.GradientStops.Add(new GradientStop(Colors.Transparent,0));
                mask.GradientStops.Add(new GradientStop(Colors.Black,.22));
                mask.GradientStops.Add(new GradientStop(Colors.Black,.78));
                mask.GradientStops.Add(new GradientStop(Colors.Transparent,1));
                mask.Freeze();
                OpacityMask=mask;
                var svg=new XmlDocument();
                using(var stream=typeof(StudioWindow).Assembly.GetManifestResourceStream("AtriKeys.nocturne.PackMotifs.svg"))
                    svg.Load(stream);
                portrait=Read(svg,"portrait");
                practice=Read(svg,"practice");
                SizeChanged+=delegate{Opacity=Math.Max(0,Math.Min(1,(ActualWidth-100)/105));};
            }

            private Image[] Read(XmlDocument svg,string board)
            {
                var palette=new Dictionary<string,Brush>{{"#C3ECEB",Accent},{"#9CD9D5",jade},{"#F1CE92",pollen}};
                var layers=new List<Image>();
                foreach(string name in new[]{"orbits","ink","stars"})
                {
                    var group=svg.SelectSingleNode("//*[@id='"+board+"-"+name+"']");
                    var layer=new Image{Source=PlateLayer(group,600,60,palette),Stretch=Stretch.None,Width=600,Height=60,
                        HorizontalAlignment=HorizontalAlignment.Center,Opacity=0,RenderTransform=new TranslateTransform()};
                    Children.Add(layer);
                    layers.Add(layer);
                }
                return layers.ToArray();
            }

            internal void Select(BrushPack pack)
            {
                if(shown==pack)return;
                bool leaves=pack==BrushPack.Classic;
                var arrive=leaves?practice:portrait;
                var leave=leaves?portrait:practice;
                bool animate=shown!=null&&IsVisible&&MotionEnabled&&Opacity>0;
                for(int i=0;i<arrive.Length;i++)
                {
                    var layer=arrive[i];
                    FadeTo(leave[i],0,animate?145:0);
                    // During a reversal continue from the visible position.
                    var shift=(TranslateTransform)layer.RenderTransform;
                    double from=layer.Opacity<.001?(leaves?1:-1)*(9+i*9):shift.X;
                    if(animate)Ease(shift,TranslateTransform.XProperty,from,0,285+i*65);
                    else shift.BeginAnimation(TranslateTransform.XProperty,null);
                    FadeTo(layer,1,animate?200+i*75:0);
                }
                shown=pack;
            }
        }
    }
}
