using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AtriKeys
{
    internal static class OrbitArt
    {
        internal static Color ColorOf(string light,string dark)
        {
            return (Color)ColorConverter.ConvertFromString(SaitriWindow.IsDark?dark:light);
        }

        internal static Brush Solid(string light,string dark)
        {
            var b=new SolidColorBrush(ColorOf(light,dark));b.Freeze();return b;
        }

        internal static Brush Wash(string a,string b,string c,string d)
        {
            var brush=new LinearGradientBrush(ColorOf(a,c),ColorOf(b,d),90);
            brush.Freeze();return brush;
        }

        internal static Pen Line(Brush brush,double width)
        {
            var p=new Pen(brush,width);
            if(brush.IsFrozen)p.Freeze();
            return p;
        }

        internal static void Ease(Animatable target,DependencyProperty prop,double from,double to,int duration,int delay=0)
        {
            target.BeginAnimation(prop,null);
            target.SetValue(prop,to);
            if(!SaitriWindow.MotionEnabled||from==to)return;
            var frames=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.Zero)));
            if(delay>0)frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(to,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(duration+delay)),
                new CubicEase{EasingMode=EasingMode.EaseOut}));
            target.BeginAnimation(prop,frames);
        }

        internal static void Fade(UIElement target,double from,double to,int duration,int delay=0)
        {
            target.BeginAnimation(UIElement.OpacityProperty,null);
            target.Opacity=to;
            if(!SaitriWindow.MotionEnabled||from==to)return;
            var frames=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.Zero)));
            if(delay>0)frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(to,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(duration+delay)),
                new QuadraticEase{EasingMode=EasingMode.EaseOut}));
            target.BeginAnimation(UIElement.OpacityProperty,frames);
        }

        // Brush families often differ only in a size or variant suffix.
        // Keep both ends when even two lines in the hub would clip the name.
        internal static string DisplayName(string name,double width,double size,bool twoLines)
        {
            if(String.IsNullOrEmpty(name)||name.Length<=Math.Floor(width/size))return name??"";
            var face=new Typeface(GuideTypography.Display,FontStyles.Normal,
                twoLines?FontWeights.SemiBold:FontWeights.Medium,FontStretches.Normal);
            Func<string,FormattedText> format=text=>new FormattedText(text,CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,face,size,SaitriWindow.Ink,1.0);
            var whole=format(name);
            if(whole.WidthIncludingTrailingWhitespace<=width)return name;
            if(twoLines)
            {
                whole.MaxTextWidth=width;
                if(whole.Height<=34)return name;
            }
            var offsets=StringInfo.ParseCombiningCharacters(name);
            int left=1,right=Math.Min(offsets.Length-1,64);
            string result="…";
            while(left<=right)
            {
                int count=(left+right)/2;
                int head=(count+1)/2,tail=count-head;
                string first=name.Substring(0,offsets[head]).TrimEnd();
                string last=tail==0?"":name.Substring(offsets[offsets.Length-tail]).TrimStart();
                string candidate=first+"…"+(twoLines?"\n":"")+last;
                if(format(candidate).Width<=width){result=candidate;left=count+1;}
                else right=count-1;
            }
            return result;
        }

        internal static StreamGeometry Petal(OrbitLayout layout,double angle)
        {
            Func<double,double,Point> point=(offset,r)=>layout.PointAt(angle+offset,r);
            double h=layout.Arc*.5,inner=layout.Zone+1;
            var path=new StreamGeometry();
            using(var g=path.Open())
            {
                g.BeginFigure(point(-h+7,inner),true,true);
                g.QuadraticBezierTo(point(-h+1.2,inner),point(-h+1.2,inner+9),true,false);
                g.LineTo(point(-h+.68,180),true,false);
                g.QuadraticBezierTo(point(-h+.65,193),point(-h+5,195),true,false);
                g.ArcTo(point(h-5,195),new Size(191,191),0,false,SweepDirection.Clockwise,true,false);
                g.QuadraticBezierTo(point(h-.65,193),point(h-.68,180),true,false);
                g.LineTo(point(h-1.2,inner+9),true,false);
                g.QuadraticBezierTo(point(h-1.2,inner),point(h-7,inner),true,false);
                g.ArcTo(point(-h+7,inner),new Size(inner,inner),0,false,SweepDirection.Counterclockwise,true,false);
            }
            path.Freeze();return path;
        }

        internal static void Star(DrawingContext dc,Point center,double r,Brush ink)
        {
            double x=center.X,y=center.Y;
            var p=new StreamGeometry();
            using(var g=p.Open())
            {
                g.BeginFigure(new Point(x,y-r),true,true);
                g.QuadraticBezierTo(new Point(x+.14*r,y-.14*r),new Point(x+.82*r,y),true,false);
                g.QuadraticBezierTo(new Point(x+.14*r,y+.14*r),new Point(x,y+r),true,false);
                g.QuadraticBezierTo(new Point(x-.14*r,y+.14*r),new Point(x-.82*r,y),true,false);
                g.QuadraticBezierTo(new Point(x-.14*r,y-.14*r),new Point(x,y-r),true,false);
            }
            p.Freeze();dc.DrawGeometry(ink,null,p);
        }
    }

    // The two faces are retained by WPF during open and close. Only the
    // previously indicated petal and the new one have to redraw on hover.
    internal sealed class OrbitPetal : FrameworkElement
    {
        private readonly OrbitLayout layout;
        private readonly double angle;
        private readonly Geometry shape;
        private readonly Brush fill,chosen;
        private readonly Pen line,active;
        private readonly Point center;
        private readonly ScaleTransform unfold=new ScaleTransform(1,1,OrbitLayout.Origin,OrbitLayout.Origin);
        private readonly TranslateTransform lift=new TranslateTransform();
        private readonly RotateTransform drift=new RotateTransform(0,OrbitLayout.Origin,OrbitLayout.Origin);
        private readonly RotateTransform spin=new RotateTransform(0,OrbitLayout.Origin,OrbitLayout.Origin);
        private readonly RotateTransform upright;
        private readonly bool pinned,editable;
        internal readonly OrbitBrush Brush;
        internal OrbitSample Sample {get;private set;}
        internal bool Selected {get;private set;}
        internal bool Borrow;
        private ImageBrush silhouette;
        private FormattedText title;
        private readonly string caption;

        internal void ResizeCaption(bool compact)
        {
            double size=compact?16.5:13,limit=layout.Count==8?82:96;
            title=new FormattedText(OrbitArt.DisplayName(caption,limit,size,false),
                CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                new Typeface(GuideTypography.Display,FontStyles.Normal,FontWeights.Medium,FontStretches.Normal),
                size,SaitriWindow.Ink,1.0){MaxTextWidth=limit,MaxLineCount=1,TextAlignment=TextAlignment.Center,
                    Trimming=TextTrimming.CharacterEllipsis};
            InvalidateVisual();
        }

        internal OrbitPetal(OrbitLayout positions,int slot,OrbitBrush brush,bool fixedSlot,bool editing)
        {
            Brush=brush;pinned=fixedSlot;editable=editing;
            Width=Height=OrbitLayout.Side;IsHitTestVisible=false;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
            layout=positions;angle=layout.Angle(slot);
            center=layout.PointAt(angle,OrbitLayout.Middle+(layout.Zone-OrbitLayout.Inner)*.4);
            shape=OrbitArt.Petal(layout,angle);
            var transforms=new TransformGroup();
            transforms.Children.Add(unfold);transforms.Children.Add(drift);transforms.Children.Add(lift);
            transforms.Children.Add(spin);
            upright=new RotateTransform(0,center.X,center.Y);
            RenderTransform=transforms;
            fill=OrbitArt.Wash("#FFFFFF","#F1F7F7","#293B53","#1D2B42");
            chosen=OrbitArt.Wash("#317F80","#1A595F","#D7FEF0","#8DDDD3");
            line=OrbitArt.Line(OrbitArt.Solid("#C6DDDB","#405878"),1);
            active=OrbitArt.Line(OrbitArt.Solid("#215D63","#C1FFF3"),1.5);
            caption=brush!=null?brush.Name:fixedSlot?"缺少画笔":editing?"空位":"";
            ResizeCaption(false);
            System.Windows.Automation.AutomationProperties.SetName(this,caption??"");
        }

        internal void ChangeSample(OrbitSample sample)
        {
            Sample=sample;
            if(sample.Mask!=null)
            {
                silhouette=new ImageBrush(sample.Mask){Stretch=Stretch.Uniform};
                silhouette.Freeze();
            }
            InvalidateVisual();
        }

        internal void SetSelected(bool selected)
        {
            if(Selected==selected)return;
            Selected=selected;
            Point offset=layout.PointAt(angle,selected?5:0);
            OrbitArt.Ease(lift,TranslateTransform.XProperty,lift.X,offset.X-OrbitLayout.Origin,selected?86:116);
            OrbitArt.Ease(lift,TranslateTransform.YProperty,lift.Y,offset.Y-OrbitLayout.Origin,selected?86:116);
            InvalidateVisual();
        }

        internal void RotateForward()
        {
            // The position orbits the hub, the sample counter-rotates around
            // its own centre. Repeated taps pick up the current animation.
            double to=(double)spin.GetAnimationBaseValue(RotateTransform.AngleProperty)+layout.Arc;
            double from=spin.Angle;
            OrbitArt.Ease(spin,RotateTransform.AngleProperty,from,to,224);
            OrbitArt.Ease(upright,RotateTransform.AngleProperty,-from,-to,224);
        }

        internal void Bloom(int delay,bool close,int turn)
        {
            double from=close?unfold.ScaleX:turn==0?.62:.95;
            double to=close?.79:1;
            int ms=close?95:turn==0?166:126;
            OrbitArt.Ease(unfold,ScaleTransform.ScaleXProperty,from,to,ms,delay);
            OrbitArt.Ease(unfold,ScaleTransform.ScaleYProperty,from,to,ms,delay);
            OrbitArt.Ease(drift,RotateTransform.AngleProperty,close?drift.Angle:turn==0?-6:turn*9,close?4:0,ms,delay);
            OrbitArt.Fade(this,close?Opacity:0,close?0:1,close?78:98,delay);
        }

        protected override void OnRender(DrawingContext dc)
        {
            bool dim=Brush==null&&!Selected;
            if(dim)dc.PushOpacity(editable?.62:.29);
            dc.DrawGeometry(Selected?chosen:fill,Selected?active:line,shape);
            var ink=Selected?SaitriWindow.OnPrimary:SaitriWindow.Ink;
            var wash=Selected?SaitriWindow.OnPrimary:SaitriWindow.Accent;
            var mark=layout.PointAt(angle,188);
            dc.PushClip(shape);
            dc.PushTransform(upright);
            if(Brush!=null&&Brush.Eraser)
                MotionIcon.Stamp(dc,"one-eraser",new Point(center.X,center.Y-11),28,ink);
            else if(silhouette!=null)
            {
                double w=layout.Count==8?79:92;
                var rect=new Rect(center.X-w/2,center.Y-26,w,30);
                dc.PushOpacityMask(silhouette);
                dc.DrawRectangle(ink,null,rect);dc.Pop();
            }
            else if(Brush!=null&&Sample==null)
            {
                for(int i=-1;i<=1;i++)dc.DrawEllipse(wash,null,new Point(center.X+i*7,center.Y-10),1.6,1.6);
            }
            title.SetForegroundBrush(ink);
            dc.DrawText(title,new Point(center.X-title.MaxTextWidth/2,center.Y+(Brush==null?-9:7)));
            dc.Pop();dc.Pop();
            if(Borrow)
            {
                var at=layout.PointAt(angle,185);
                dc.DrawEllipse(Selected?SaitriWindow.OnPrimary:OrbitArt.Solid("#D6EDEA","#294C53"),null,at,10.2,10.2);
                MotionIcon.Stamp(dc,"one-stroke",at,16,Selected?SaitriWindow.Primary:SaitriWindow.Accent);
            }
            else if(pinned)OrbitArt.Star(dc,mark,5.6,Selected?ink:OrbitArt.Solid("#B16825","#FFD297"));
            else if(Brush!=null&&Brush.Favorite)dc.DrawEllipse(OrbitArt.Solid("#B76D28","#FFCE91"),null,mark,2.2,2.2);
            if(dim)dc.Pop();
        }
    }
}
