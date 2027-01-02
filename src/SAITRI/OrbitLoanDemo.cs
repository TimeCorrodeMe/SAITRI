using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AtriKeys
{
    // A small, local drawing lesson. The original strokes are immutable.
    // The advancing tip masks the crossing, then lifts and hands back the pen.
    internal sealed class OrbitLoanDemo : FrameworkElement
    {
        private static readonly DependencyProperty FrameProperty=DependencyProperty.Register("Frame",typeof(double),
            typeof(OrbitLoanDemo),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
        private static readonly Geometry sweep=Shape("M15 63 C58 61 63 32 100 37 C146 43 168 78 212 43 C183 78 143 56 117 46 C69 24 59 68 15 63 Z");
        private static readonly Geometry cross=Shape("M50 75 C75 64 112 21 169 35 C119 27 98 62 50 75 Z");
        private bool drawing;
        private Point tip;
        private readonly DrawingGroup erased=new DrawingGroup();
        private static Geometry Shape(string path)
        {
            var shape=Geometry.Parse(path);shape.Freeze();return shape;
        }

        internal OrbitLoanDemo()
        {
            Height=102;ClipToBounds=true;Cursor=Cursors.Pen;
            Stylus.SetIsFlicksEnabled(this,false);
            Stylus.SetIsPressAndHoldEnabled(this,false);
            Focusable=true;ToolTip="在这里试着擦一笔，抬起后恢复。按空格重播。";
            AutomationProperties.SetName(this,"从勾线笔借用橡皮擦，抬起后还原。按空格重播本地演示。");
            Loaded+=delegate{Play();};
            Unloaded+=delegate{Stop();};
            KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Space||e.Key==Key.Enter){Play();e.Handled=true;}
            };
            MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                Stop();Focus();if(!CaptureMouse())return;
                drawing=true;tip=e.GetPosition(this);Erase(tip);e.Handled=true;
            };
            MouseMove+=delegate(object sender,MouseEventArgs e){if(drawing)Erase(e.GetPosition(this));};
            MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                if(!drawing)return;
                drawing=false;ReleaseMouseCapture();Lift();e.Handled=true;
            };
            LostMouseCapture+=delegate{if(drawing)Stop();};
        }

        private void Erase(Point p)
        {
            var pen=OrbitArt.Line(SaitriWindow.Subtle,18);
            if(!pen.IsFrozen){pen.StartLineCap=PenLineCap.Round;pen.EndLineCap=PenLineCap.Round;}
            using(var dc=erased.Append())
            {
                dc.DrawLine(pen,tip,p);
                dc.DrawEllipse(SaitriWindow.Subtle,null,p,9,9);
            }
            tip=p;InvalidateVisual();
        }

        private void Stop()
        {
            drawing=false;
            if(IsMouseCaptured)ReleaseMouseCapture();
            BeginAnimation(FrameProperty,null);SetValue(FrameProperty,0d);
            erased.Children.Clear();
            InvalidateVisual();
        }

        internal void Play()
        {
            Stop();
            if(SaitriWindow.MotionEnabled)Animate(0,2200);
        }

        private void Lift()
        {
            if(SaitriWindow.MotionEnabled)Animate(.72,570);
            else Stop();
        }

        private void Animate(double start,int ms)
        {
            var motion=new DoubleAnimation(start,1,TimeSpan.FromMilliseconds(ms)){FillBehavior=FillBehavior.Stop};
            motion.Completed+=delegate{if(!drawing)erased.Children.Clear();};
            BeginAnimation(FrameProperty,motion);
        }

        private static void Caption(DrawingContext dc,string label,Brush ink,double x,double y,double size)
        {
            dc.DrawText(new FormattedText(label,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                new Typeface(GuideTypography.Display,FontStyles.Normal,FontWeights.Medium,FontStretches.Normal),
                size,ink,1.0),new Point(x,y));
        }

        protected override void OnRender(DrawingContext dc)
        {
            if(ActualWidth<1)return;
            var muted=SaitriWindow.Muted;var color=SaitriWindow.Accent;
            var bg=SaitriWindow.Subtle;
            double t=(double)GetValue(FrameProperty);
            bool erase=drawing||t>=.19&&t<.72;
            bool lift=!drawing&&t>=.72;
            dc.DrawRoundedRectangle(bg,OrbitArt.Line(IsKeyboardFocused?color:SaitriWindow.Halo,1),
                new Rect(.5,.5,Math.Max(0,ActualWidth-1),101),12,12);
            dc.PushTransform(new ScaleTransform(ActualWidth/230,1));
            dc.DrawGeometry(color,null,sweep);
            dc.DrawGeometry(OrbitArt.Solid("#BD762A","#F2CA8D"),null,cross);
            double u=Math.Max(0,Math.Min(1,(t-.25)/.37));
            u=u*u*(3-2*u);
            var point=new Point(76+u*42,65-u*33);
            if(!drawing&&erased.Children.Count==0&&t>=.25)
            {
                var p=new Pen(bg,16){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                dc.PushOpacity(Math.Min(1,(1-t)*5));dc.DrawLine(p,new Point(76,65),point);dc.Pop();
            }
            if(erase&&!drawing)MotionIcon.Stamp(dc,"one-eraser",point,22,color);
            dc.Pop();
            if(drawing||lift)
            {
                dc.PushOpacity(drawing?1:Math.Min(1,(1-t)*5));dc.DrawDrawing(erased);dc.Pop();
                if(drawing)dc.DrawEllipse(null,OrbitArt.Line(color,1.4),tip,9,9);
            }
            MotionIcon.Stamp(dc,erase?"one-eraser":lift?"one-return":"one-stroke",new Point(18,16),16,color);
            Caption(dc,erase?"橡皮擦":lift?"已回到勾线笔":"勾线笔",color,32,7,12.5);
            Caption(dc,"本地演示",muted,ActualWidth-61,8,11.5);
            Caption(dc,drawing?"抬起后恢复":lift?"已返回":"按住试擦一笔",muted,ActualWidth*.5-(drawing?29:lift?17:34),79,11.5);
        }
    }
}
