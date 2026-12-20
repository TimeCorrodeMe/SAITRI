using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Xml;
using ShapePath=System.Windows.Shapes.Path;

namespace SaitriSetup
{
    // Read only the project's path-only icon and brand masters. Reuse their actual outlines at any DPI.
    static class Artwork
    {
        internal static Stream Resource(string name){return typeof(Artwork).Assembly.GetManifestResourceStream(name);}
        internal static IEnumerable<XmlElement> Paths(string name)
        {
            var doc=new XmlDocument();
            using(var input=Resource(name+".svg"))doc.Load(input);
            foreach(XmlElement e in doc.GetElementsByTagName("path"))yield return e;
        }
        internal static void Icon(ContentControl host,string name,double size)
        {
            var canvas=new Canvas{Width=24,Height=24};
            foreach(var e in Paths(name))
            {
                var path=new ShapePath{Data=Geometry.Parse(e.GetAttribute("d")),StrokeLineJoin=PenLineJoin.Round,
                    StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
                bool line=e.HasAttribute("stroke");
                if(line)path.StrokeThickness=Double.Parse(e.GetAttribute("stroke-width"),CultureInfo.InvariantCulture);
                path.SetBinding(line?ShapePath.StrokeProperty:ShapePath.FillProperty,new Binding("Foreground"){Source=host});
                canvas.Children.Add(path);
            }
            host.Content=new Viewbox{Width=size,Height=size,Child=canvas};
        }
        internal static Color Color(string value){return (Color)ColorConverter.ConvertFromString("#"+value);}
        internal static SolidColorBrush Brush(string value){return new SolidColorBrush(Color(value));}
        internal static DoubleAnimation Ease(double from,double to,double ms,double delay=0)
        {
            return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){
                BeginTime=TimeSpan.FromMilliseconds(delay),EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
        }
    }

    // The sky, ink leaves and orbital engraving are static. Only the six nibs, stars and wordmark move.
    sealed class Nocturne
    {
        const double X=146,Y=177;
        readonly Canvas stage=new Canvas{Width=292,Height=480,IsHitTestVisible=false};
        readonly Image sky=new Image{Width=292,Height=480};
        readonly Image afterglow=new Image{Width=292,Height=480};
        readonly Canvas flower=new Canvas(), nameplate=new Canvas();
        readonly List<ShapePath> petals=new List<ShapePath>();
        readonly List<FrameworkElement> sparks=new List<FrameworkElement>();
        readonly Canvas wheel=new Canvas{Width=292,Height=480};
        readonly RotateTransform sweep=new RotateTransform(0,X,Y);
        readonly Canvas starlight=new Canvas{Opacity=0};
        static readonly Geometry diamond=Geometry.Parse("M0,-1 Q.09,-.09 .7,0 Q.09,.09 0,1 Q-.09,.09 -.7,0 Q-.09,-.09 0,-1Z");
        static readonly double[] angles={0,38,-38,58,-58,0};
        static readonly double[] delays={0,65,100,124,156,35};

        internal Nocturne(Grid panel)
        {
            panel.Children.Add(stage);
            stage.Children.Add(sky);
            stage.Children.Add(afterglow);
            stage.Children.Add(wheel);
            Canvas.SetLeft(starlight,X);Canvas.SetTop(starlight,Y);
            stage.Children.Add(starlight);
            foreach(var s in new[]{new[]{0,0,23},new[]{-21,12,5},new[]{20,-20,7}}){
                var star=new ShapePath{Data=diamond,RenderTransform=new ScaleTransform(s[2],s[2])};
                star.SetResourceReference(ShapePath.FillProperty,s[0]==0?"Letter":"Gold");
                Canvas.SetLeft(star,s[0]);Canvas.SetTop(star,s[1]);
                starlight.Children.Add(star);
            }
            foreach(var master in Artwork.Paths("mark"))
            foreach(var part in Regex.Split(master.GetAttribute("d"),@"\s+(?=M)"))
            {
                var path=new ShapePath{Data=Geometry.Parse(part)};
                petals.Add(path);flower.Children.Add(path);
            }
            Canvas.SetLeft(flower,X-50);Canvas.SetTop(flower,Y-51);
            stage.Children.Add(flower);
            foreach(var letter in Artwork.Paths("wordmark"))
                nameplate.Children.Add(new ShapePath{Data=Geometry.Parse(letter.GetAttribute("d"))});
            stage.Children.Add(nameplate);
            nameplate.LayoutTransform=new ScaleTransform(.565,.565);
            Canvas.SetLeft(nameplate,65);Canvas.SetTop(nameplate,297);
            var label=new TextBlock{Text="N  O  C  T  U  R  N  E",FontFamily=new FontFamily("Georgia"),
                FontSize=10.4,Width=292,TextAlignment=TextAlignment.Center};
            label.SetResourceReference(TextBlock.ForegroundProperty,"Letter");
            Canvas.SetTop(label,344);stage.Children.Add(label);
            var stars=new double[,]{{45,125,7},{236,222,8},{155,61,4},{249,78,4},{73,265,4},{29,331,3},{200,382,5}};
            for(int i=0;i<stars.GetLength(0);i++)
            {
                double size=stars[i,2];
                var spark=new ShapePath{Data=diamond,RenderTransform=new ScaleTransform(size,size)};
                spark.SetResourceReference(ShapePath.FillProperty,i%3==1?"Gold":"Letter");
                Canvas.SetLeft(spark,stars[i,0]);Canvas.SetTop(spark,stars[i,1]);
                stage.Children.Add(spark);sparks.Add(spark);
            }
            for(int i=0;i<3;i++)
            {
                double a=(22+i*120)*Math.PI/180;
                var glint=new ShapePath{Data=diamond,RenderTransform=new ScaleTransform(5,5)};
                glint.SetResourceReference(ShapePath.FillProperty,i==0?"Letter":"Gold");
                Canvas.SetLeft(glint,X+95*Math.Cos(a));Canvas.SetTop(glint,Y+95*Math.Sin(a));
                wheel.Children.Add(glint);
            }
        }

        static Brush Glow(string color)
        {
            var c=Artwork.Color(color);
            return new RadialGradientBrush(c,Color.FromArgb(0,c.R,c.G,c.B));
        }
        static void Star(DrawingContext dc,double x,double y,double h,Brush ink)
        {
            dc.PushTransform(new MatrixTransform(h,0,0,h,x,y));
            dc.DrawGeometry(ink,null,diamond);dc.Pop();
        }
        static void Leaves(DrawingContext dc,bool day,bool mirror)
        {
            // Layered brush-shaped blades curl towards the moon. Separate cut lines catch its light.
            dc.PushTransform(mirror?new MatrixTransform(-.88,0,0,.79,292,101):Transform.Identity);
            var silhouettes=new[]{
                "M-30,480 Q-26,353 38,292 Q3,355 14,480Z",
                "M-10,483 Q20,358 91,351 Q42,368 16,480Z",
                "M6,485 C19,417 78,415 94,363 Q91,402 6,485Z",
                "M21,495 C37,434 98,401 139,403 Q71,417 21,495Z",
                "M28,487 Q87,422 159,435 Q93,438 28,487Z",
                "M-8,472 C5,382 47,377 59,344 Q60,379 -8,472Z",
                "M9,491 Q42,444 107,446 Q63,448 9,491Z",
                "M65,484 Q128,439 177,464 Q125,449 65,484Z",
                "M-4,428 Q39,409 51,376 Q44,403 -4,428Z",
                "M-27,504 Q38,450 90,463 Q30,469 -27,504Z"
            };
            string[] light={"7ACCBF","458C92","2A767A","519687","76B49B","33888C","69BBB8","329290","589A8C","39877E"};
            string[] dark={"355570","3C727D","619FA8","568896","487084","549291","91BFB4","487B87","AECBC1","396375"};
            for(int i=0;i<silhouettes.Length;i++)
            {
                var ink=Artwork.Color((day?light:dark)[i]);
                var gradient=new LinearGradientBrush(Color.FromArgb(175,ink.R,ink.G,ink.B),Color.FromArgb(20,ink.R,ink.G,ink.B),79);
                dc.DrawGeometry(gradient,null,Geometry.Parse(silhouettes[i]));
            }
            var line=new Pen(Artwork.Brush(day?"7844877D":"729ACDBF"),.7);
            for(int k=0;k<6;k++)
            {
                var g=new StreamGeometry();
                using(var ctx=g.Open()){
                    ctx.BeginFigure(new Point(-12,374+8*k),false,false);
                    ctx.BezierTo(new Point(44,497-7*k),new Point(159,422+7*k),new Point(311,352+4*k),true,true);
                }
                dc.DrawGeometry(null,line,g);
            }
            dc.Pop();
        }
        static DrawingImage Sky(bool day)
        {
            var scene=new DrawingGroup{ClipGeometry=new RectangleGeometry(new Rect(0,0,292,480))};
            var center=new Point(X,Y);
            var ink=Artwork.Brush(day?"337374":"BDEAE6");
            var gold=Artwork.Brush(day?"A27445":"FADBA4");
            var line=new Pen(Artwork.Brush(day?"5A2D7979":"60BDEBE6"),.78);
            var hair=new Pen(Artwork.Brush(day?"37206468":"36A3DDE0"),.65);
            var goldLine=new Pen(Artwork.Brush(day?"7DA27841":"8FE7CDA0"),.9);
            var grain=new Random(19);
            using(var dc=scene.Open())
            {
                var skyColor=new LinearGradientBrush(Artwork.Color(day?"D3ECE8":"141E35"),Artwork.Color(day?"B3D7D7":"0F1A2E"),90);
                skyColor.GradientStops.Add(new GradientStop(Artwork.Color(day?"F5F8F1":"213C52"),.45));
                dc.DrawRectangle(skyColor,null,new Rect(0,0,292,480));
                dc.DrawEllipse(Glow(day?"DBFFFFFF":"90226674"),null,center,181,204);
                dc.DrawEllipse(Glow(day?"99FFEDCD":"573C907F"),null,new Point(220,40),148,152);
                dc.DrawEllipse(Glow(day?"84FFFFFF":"7182CACA"),null,center,94,94);
                for(int i=0;i<160;i++)
                {
                    double x=grain.Next(2,291),y=grain.Next(2,480),s=.28+grain.NextDouble()*.65;
                    if((x>57&&x<232&&y>285&&y<364)||(x-X)*(x-X)+(y-Y)*(y-Y)<3300)continue;
                    dc.PushOpacity(.15+grain.NextDouble()*.68);
                    dc.DrawEllipse(i%4==0?gold:ink,null,new Point(x,y),s,s);dc.Pop();
                }
                dc.DrawGeometry(null,hair,Geometry.Parse("M-14,98 C66,17 174,48 240,-20 M43,-1 Q176,86 309,29"));
                dc.DrawGeometry(null,line,Geometry.Parse("M-10,128 C48,20 182,72 269,-12"));
                dc.DrawGeometry(null,goldLine,Geometry.Parse("M-15,253 Q25,219 65,209 M226,145 Q271,130 299,110"));
                dc.DrawEllipse(null,hair,center,103,103);
                dc.DrawEllipse(null,line,center,95,95);
                dc.DrawEllipse(null,hair,center,80,80);
                var dotted=new Pen(ink,.85){DashStyle=new DashStyle(new double[]{1,5},0)};
                dc.PushOpacity(.61);dc.DrawEllipse(null,dotted,center,89,89);dc.Pop();
                dc.PushTransform(new RotateTransform(-24,X,Y));
                dc.DrawEllipse(null,line,center,181,54);
                dc.DrawEllipse(null,hair,center,197,59);
                dc.DrawEllipse(null,hair,center,167,48);
                dc.DrawGeometry(null,goldLine,Geometry.Parse("M-10,149 Q21,127 98,125 M191,229 Q269,224 306,195"));
                dc.Pop();
                for(int i=0;i<12;i++){
                    double a=i*Math.PI/6;
                    Star(dc,X+95*Math.Cos(a),Y+95*Math.Sin(a),i%3==0?5:2.8,i%3==0?gold:ink);
                }
                foreach(var p in new[]{new Point(45,125),new Point(236,222),new Point(146,82),new Point(202,382)})
                    dc.DrawEllipse(Glow(day?"DCFFFFFF":"70F2D7AF"),null,p,17,17);
                for(int i=0;i<2;i++){
                    dc.PushTransform(i==1?new MatrixTransform(-1,0,0,1,292,0):Transform.Identity);
                    dc.DrawLine(line,new Point(48,351),new Point(72,351));Star(dc,77,351,3.5,gold);dc.Pop();
                }
                Leaves(dc,day,false);Leaves(dc,day,true);
                Star(dc,146,407,6,gold);
                Star(dc,57,378,4,ink);
                Star(dc,259,370,4,ink);
            }
            var image=new DrawingImage(scene);image.Freeze();return image;
        }
        internal void Theme(bool day,bool animate)
        {
            afterglow.Source=sky.Source;
            sky.Source=Sky(day);
            afterglow.Opacity=0;
            if(animate)afterglow.BeginAnimation(UIElement.OpacityProperty,Artwork.Ease(1,0,240));
            var tint=new LinearGradientBrush(Artwork.Color(day?"174C58":"F3FFF4"),Artwork.Color(day?"32867F":"85D9D7"),90);
            foreach(var petal in petals)petal.Fill=tint;
            foreach(ShapePath letter in nameplate.Children)letter.SetResourceReference(ShapePath.FillProperty,"Letter");
        }

        internal void Wake()
        {
            for(int i=0;i<sparks.Count;i++)
            {
                var pulse=Artwork.Ease(.34,1,1400+i*184,i*91);
                pulse.AutoReverse=true;pulse.RepeatBehavior=RepeatBehavior.Forever;
                sparks[i].Opacity=.34;
                sparks[i].BeginAnimation(UIElement.OpacityProperty,pulse);
            }
            var turn=new RotateTransform(0,X,Y);
            wheel.RenderTransform=new TransformGroup{Children={turn,sweep}};
            turn.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(0,360,TimeSpan.FromSeconds(64)){
                RepeatBehavior=RepeatBehavior.Forever});
            Bloom(false,true);
            nameplate.Opacity=0;
            nameplate.BeginAnimation(UIElement.OpacityProperty,Artwork.Ease(0,1,430,190));
            var drift=new TranslateTransform(0,12);nameplate.RenderTransform=drift;
            drift.BeginAnimation(TranslateTransform.YProperty,Artwork.Ease(12,0,510,170));
        }

        static DoubleAnimationUsingKeyFrames Release(double from,double bud,double full,double delay)
        {
            var motion=new DoubleAnimationUsingKeyFrames();
            motion.KeyFrames.Add(new LinearDoubleKeyFrame(from,TimeSpan.Zero));
            motion.KeyFrames.Add(new EasingDoubleKeyFrame(bud,TimeSpan.FromMilliseconds(170+delay*.65),
                new QuadraticEase{EasingMode=EasingMode.EaseInOut}));
            motion.KeyFrames.Add(new EasingDoubleKeyFrame(full,TimeSpan.FromMilliseconds(590+delay),
                new CubicEase{EasingMode=EasingMode.EaseOut}));
            return motion;
        }

        internal void Bloom(bool folding,bool opening=false)
        {
            bool breathe=!opening&&!folding;
            double ms=opening?570:breathe?295:530;
            starlight.BeginAnimation(UIElement.OpacityProperty,Artwork.Ease(starlight.Opacity,folding?1:0,250,folding?470:0));
            if(folding){
                var expand=new ScaleTransform(.12,.12);
                starlight.RenderTransform=expand;
                var emerge=Artwork.Ease(.12,1,405,458);
                expand.BeginAnimation(ScaleTransform.ScaleXProperty,emerge);
                expand.BeginAnimation(ScaleTransform.ScaleYProperty,emerge);
            }
            for(int i=0;i<petals.Count;i++)
            {
                var petal=petals[i];
                var previous=petal.RenderTransform as TransformGroup;
                var group=new TransformGroup();
                var turn=new RotateTransform(0,50,64);
                var scale=new ScaleTransform(1,1,50,64);
                group.Children.Add(turn);group.Children.Add(scale);petal.RenderTransform=group;
                double delay=folding?156-delays[i]:delays[i];
                double start=opening?.13:previous==null?1:((ScaleTransform)previous.Children[1]).ScaleX;
                double end=folding?.16:breathe?.68:1;
                var ease=opening?EasingMode.EaseOut:EasingMode.EaseInOut;
                var zoom=Artwork.Ease(start,end,ms,delay);
                zoom.EasingFunction=new CubicEase{EasingMode=ease};
                var rotate=Artwork.Ease(opening?angles[i]:previous==null?0:((RotateTransform)previous.Children[0]).Angle,
                    folding?angles[i]:breathe?angles[i]*.65:0,ms,delay);
                rotate.EasingFunction=zoom.EasingFunction;
                turn.Angle=breathe?0:rotate.From.Value;
                scale.ScaleX=scale.ScaleY=breathe?1:start;
                if(breathe){
                    // Contract from the current pose, then return to the master silhouette.
                    var pulse=Release(start,end,1,delay);
                    turn.BeginAnimation(RotateTransform.AngleProperty,Release(rotate.From.Value,rotate.To.Value,0,delay));
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty,pulse);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty,pulse);
                }else{
                    turn.BeginAnimation(RotateTransform.AngleProperty,rotate);
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty,zoom);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty,zoom);
                }
                petal.Opacity=opening?0:1;
                petal.BeginAnimation(UIElement.OpacityProperty,Artwork.Ease(opening?0:1,folding?0:1,opening?260:220,delay+(folding?310:0)));
            }
            if(!opening){
                sweep.BeginAnimation(RotateTransform.AngleProperty,Artwork.Ease(sweep.Angle,sweep.Angle+(folding?-124:124),920));
                for(int i=0;i<sparks.Count;i++){
                    var zoom=new ScaleTransform(1,1);
                    var spark=sparks[i];
                    var original=spark.RenderTransform as TransformGroup;
                    spark.RenderTransform=new TransformGroup{Children={original==null?spark.RenderTransform:original.Children[0],zoom}};
                    var pulse=Artwork.Ease(1,2,230,43*i);
                    pulse.AutoReverse=true;
                    zoom.BeginAnimation(ScaleTransform.ScaleXProperty,pulse);zoom.BeginAnimation(ScaleTransform.ScaleYProperty,pulse);
                }
            }
        }
    }
}
