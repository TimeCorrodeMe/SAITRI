using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Xml;
using ShapePath=System.Windows.Shapes.Path;

namespace SaitriSetup
{
    // The gesture is carried by one part of the original Illustrator drawing.
    // The tray / bin, label and button always keep their measured positions.
    sealed class ActionGlyph
    {
        readonly string kind;
        readonly TranslateTransform slide=new TranslateTransform();
        readonly RotateTransform pivot=new RotateTransform();
        internal ActionGlyph(ContentControl host,string kind,double size)
        {
            this.kind=kind;
            host.RenderTransform=Transform.Identity;
            if(kind=="setup"||kind=="remove")
            {
                var sheet=new XmlDocument();
                using(var stream=Artwork.Resource("Actions.svg"))sheet.Load(stream);
                var board=sheet.SelectSingleNode("//*[@id='"+kind+"-button']");
                var canvas=new Canvas{Width=64,Height=64,IsHitTestVisible=false};
                pivot.CenterX=11;pivot.CenterY=18;
                foreach(XmlElement source in board.ChildNodes)
                {
                    string name=source.GetAttribute("data-part");
                    var path=new ShapePath{Data=Geometry.Parse(source.GetAttribute("d")),Tag=name};
                    path.SetBinding(ShapePath.FillProperty,new Binding("Foreground"){Source=host});
                    if(name=="arrow")path.RenderTransform=slide;
                    if(name=="lid")path.RenderTransform=pivot;
                    canvas.Children.Add(path);
                }
                host.Content=new Viewbox{Child=canvas,Width=size,Height=size};
                return;
            }
            if(kind=="done")
            {
                var tick=new ShapePath{Data=Geometry.Parse("M4,12.4 L9.3,17.7 L20.2,6.8"),
                    StrokeThickness=2.35,StrokeLineJoin=PenLineJoin.Round,
                    StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
                tick.SetBinding(ShapePath.StrokeProperty,new Binding("Foreground"){Source=host});
                var canvas=new Canvas{Width=24,Height=24};
                canvas.Children.Add(tick);
                host.Content=new Viewbox{Width=size,Height=size,Child=canvas};
                return;
            }
            Artwork.Icon(host,kind,size);
            pivot.CenterX=pivot.CenterY=size/2;
            host.RenderTransform=kind=="next"?(Transform)slide:pivot;
        }

        internal void Cue(bool active,bool motion)
        {
            if(!motion)return;
            if(kind=="setup"&&active)
            {
                var fall=new DoubleAnimationUsingKeyFrames();
                fall.KeyFrames.Add(new SplineDoubleKeyFrame(-5,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(95)),
                    new KeySpline(.26,0,.38,1)));
                fall.KeyFrames.Add(new SplineDoubleKeyFrame(3.4,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(245)),
                    new KeySpline(.38,.02,.24,1)));
                fall.KeyFrames.Add(new SplineDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(350)),
                    new KeySpline(.19,.56,.25,1)));
                slide.BeginAnimation(TranslateTransform.YProperty,fall);
            }
            else if(kind=="setup")
                slide.BeginAnimation(TranslateTransform.YProperty,Artwork.Ease(slide.Y,0,165));
            else if(kind=="next")
                slide.BeginAnimation(TranslateTransform.XProperty,Artwork.Ease(slide.X,active?2.5:0,170));
            else if(kind!="done")
            {
                double angle=kind=="remove"?-12:kind=="sync"?60:-32;
                pivot.BeginAnimation(RotateTransform.AngleProperty,Artwork.Ease(pivot.Angle,active?angle:0,active?210:175));
            }
        }

        // Follow measured deployment progress. Even a single-frame install
        // never creates a free-running timer or delays completion.
        internal void AtProgress(double value)
        {
            if(kind=="setup")slide.Y=-5+8*value;
            else if(kind=="remove")pivot.Angle=-14*Math.Sin(value*Math.PI);
            else pivot.Angle=180*value;
        }
    }
}
