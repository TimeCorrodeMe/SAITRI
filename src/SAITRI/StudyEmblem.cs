using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private sealed class StudyEmblem : Grid
        {
            // The position follows the stable brush ID, independent of the
            // order, category, translated name or installed copies in SAI2.
            private static readonly string[] purposes={
                "sketch","line","shade","fill","shade","soft","blend","line","dry","line","blend","glow","shade",
                "sketch","line","line","fill","shade","shade","blend","soft","soft","line","glow","iris",
                "sketch","line","fill","shade","blend","dry","glow"};
            private static readonly Dictionary<string,string> labels=new Dictionary<string,string>{
                {"sketch","起稿"},{"line","勾线"},{"fill","铺色"},{"shade","明暗"},{"blend","接色"},
                {"soft","柔化"},{"dry","干刷"},{"glow","提光"},{"iris","眼神光"}};

            private static readonly Lazy<XmlDocument> art=new Lazy<XmlDocument>(delegate{
                var svg=new XmlDocument();
                using(var stream=typeof(StudioWindow).Assembly.GetManifestResourceStream("AtriKeys.nocturne.StudyMarks.svg"))
                    svg.Load(stream);
                return svg;
            });
            private static readonly Dictionary<string,DrawingImage[]> cache=new Dictionary<string,DrawingImage[]>();

            internal StudyEmblem(int index)
            {
                IsHitTestVisible=false;
                Width=Height=80;
                Margin=new Thickness(0,0,15,0);
                VerticalAlignment=VerticalAlignment.Center;
                string id=purposes[index];
                AutomationProperties.SetName(this,"用途 · "+labels[id]);
                DrawingImage[] layers;
                if(!cache.TryGetValue(id,out layers))
                {
                    var board=art.Value.SelectSingleNode("//*[@id='"+id+"']");
                    layers=new DrawingImage[3];
                    for(int i=0;i<layers.Length;i++)layers[i]=PlateLayer(board.ChildNodes[i],96,96);
                    cache.Add(id,layers);
                }
                foreach(var source in layers)
                    Children.Add(new Image{Source=source,RenderTransformOrigin=new Point(.5,.5)});
                Loaded+=Reveal;
            }

            private void Reveal(object sender,RoutedEventArgs e)
            {
                Loaded-=Reveal;
                if(!MotionEnabled||!IsVisible)return;
                var orbit=new RotateTransform();
                Children[0].RenderTransform=orbit;
                Ease(orbit,RotateTransform.AngleProperty,-22,0,440);
                Rise(Children[1],6,.4);
                var light=new ScaleTransform();
                Children[2].RenderTransform=light;
                Ease(light,ScaleTransform.ScaleXProperty,.72,1,390);
                Ease(light,ScaleTransform.ScaleYProperty,.72,1,390);
                Appear(Children[2],360,0);
            }
        }
    }
}
