using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace AtriKeys
{
    // Deliberately outside the editor's Viewbox. The target can shrink to fit,
    // while the measured distance still corresponds to actual pointer travel.
    internal sealed class OrbitMeter : FrameworkElement
    {
        private static readonly DependencyProperty PulseProperty=DependencyProperty.Register("Pulse",typeof(double),
            typeof(OrbitMeter),new FrameworkPropertyMetadata(1d,FrameworkPropertyMetadataOptions.AffectsRender));
        private readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Input)
            {Interval=TimeSpan.FromMilliseconds(14)};
        private readonly List<Point> trace=new List<Point>();
        private readonly OrbitPlan plan;
        private readonly OrbitLayout layout;
        private readonly List<OrbitBrush> slots;
        private int preview=-1;
        private Point latest;
        private OrbitPress practice;
        private StylusDevice device;
        private Point origin;
        private double unit=1;
        private int started,elapsed;
        private double travel;
        private string last="",source,attempt;
        internal string SourceName {get{return source;}}
        internal readonly OrbitCalibration Calibration=new OrbitCalibration();
        internal int HeldKey {get;private set;}
        internal bool Busy {get{return Calibration.Collecting||practice!=null;}}
        internal Action<string,bool> Changed;
        private Point Center {get{return new Point(ActualWidth*.5,ActualHeight*.51);}}
        private double Radius {get{return Math.Max(45,Math.Min(160,Math.Min(ActualWidth*.4,(ActualHeight-136)*.5)));}}
        private double HitRadius {get{return Math.Min(52,Radius*.55);}}

        internal OrbitMeter(OrbitPlan settings,List<OrbitBrush> home)
        {
            plan=settings.Copy();layout=new OrbitLayout(plan);slots=home;
            Focusable=true;ClipToBounds=true;Cursor=Cursors.Cross;
            Stylus.SetIsFlicksEnabled(this,false);
            Stylus.SetIsPressAndHoldEnabled(this,false);
            Stylus.SetIsTapFeedbackEnabled(this,false);
            Stylus.SetIsTouchFeedbackEnabled(this,false);
            timer.Tick+=delegate{
                if(!Busy){timer.Stop();return;}
                if(HeldKey!=0)Sample(Mouse.GetPosition(this),Environment.TickCount,false);
                else if(practice!=null)Sample(latest,Environment.TickCount,false);
                else
                {
                    elapsed=Math.Max(0,unchecked(Environment.TickCount-started));
                    if(elapsed>1500)Abort("请缩短按住时间，再试一次。");
                    else InvalidateVisual();
                }
            };
            Unloaded+=delegate{Abort(null);};
            SizeChanged+=delegate{if(Busy)Abort("窗口大小已变化，请重试这一次。");};
            PreviewMouseRightButtonDown+=delegate(object s,MouseButtonEventArgs e){
                if(Busy){e.Handled=true;Abort("已取消这一次。");}
            };
            Refresh();
        }

        private void Refresh()
        {
            var c=Calibration;
            AutomationProperties.SetName(this,c.Done?"试用建议，轻按、长按或短划":
                (c.Tapping?"轻按圆心":"从圆心短划")+"，已完成 "+c.Count+" / 6");
            InvalidateVisual();
        }

        private double ScreenUnits()
        {
            var source=PresentationSource.FromVisual(this);
            if(source==null)return 1;
            var t=source.CompositionTarget.TransformFromDevice;
            return (t.Transform(PointToScreen(new Point(100,0)))-t.Transform(PointToScreen(new Point()))).Length*.01;
        }

        internal bool Begin(Point point,int chord,int now)
        {
            if(Busy)return false;
            attempt=chord>0?ShortcutUsage.DisplayKeys(chord):chord<0?"笔尖":"鼠标";
            if(!Calibration.Done&&Calibration.Count>0&&attempt!=source)
            {
                Notify("请继续用"+source+"采样，或点「重新校准」更换输入方式。",true);
                return false;
            }
            if((point-Center).Length>HitRadius+6)
            {
                Notify("先把笔尖或鼠标移进圆心。",true);
                return false;
            }
            if(Calibration.Done)
            {
                plan.Tuning=Calibration.Result;plan.Flick=true;
                practice=new OrbitPress(plan,true,plan.Tuning.Hold,now);
            }
            else if(!Calibration.Start(now))return false;
            origin=latest=point;preview=-1;HeldKey=Math.Max(0,chord);unit=ScreenUnits();started=now;elapsed=0;travel=0;
            trace.Clear();trace.Add(point);
            last="";
            timer.Start();InvalidateVisual();
            return true;
        }

        internal void Sample(Point at,int now,bool release)
        {
            if(!Busy)return;
            elapsed=Math.Max(0,unchecked(now-started));
            latest=at;
            Vector delta=(at-origin)*unit;
            travel=delta.Length;
            if(trace.Count<480&&(trace[trace.Count-1]-at).Length>1)trace.Add(at);
            if(practice!=null)
            {
                if(elapsed>1500){Abort("松开后可再次试选。");return;}
                var mode=practice.Sample(delta*(OrbitLayout.Side/practice.Layout.Diameter),release,now);
                preview=mode==OrbitPress.Mode.Flick?practice.Direction:-1;
                if(release)
                {
                    last=mode==OrbitPress.Mode.Previous?"轻按":mode==OrbitPress.Mode.Ring?"长按":
                        preview<0?"已取消":slots[preview]==null?"空位 · 已取消":
                        "快划 · "+(preview+1)+" 号"+(plan.Temporary(preview,slots[preview])?" · 临时一笔":"");
                    End();Notify("试用结果  ·  "+last+"    "+elapsed+" ms  /  "+(int)Math.Round(travel)+" px",false);
                }
            }
            else
            {
                bool accepted=Calibration.Move(delta,now,release);
                if(!Calibration.Collecting)
                {
                    End();
                    if(accepted)
                    {
                        source=attempt;
                        last=Calibration.Done?"校准完成":Calibration.Tapping?"轻按成功":Calibration.Count==3?"准备短划":"短划成功";
                        Flash();
                    }
                    else last="请重试";
                    Notify(Calibration.Error,Calibration.Error!=null);
                }
            }
            Refresh();
        }

        private void Flash()
        {
            if(!SaitriWindow.MotionEnabled)return;
            BeginAnimation(PulseProperty,new System.Windows.Media.Animation.DoubleAnimation(0,1,TimeSpan.FromMilliseconds(390)){
                FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
        }

        private void Notify(string message,bool error){if(Changed!=null)Changed(message,error);}

        private void End()
        {
            timer.Stop();HeldKey=0;practice=null;device=null;
            if(IsMouseCaptured)ReleaseMouseCapture();
            if(IsStylusCaptured)ReleaseStylusCapture();
            Refresh();
        }

        internal void Abort(string message)
        {
            if(!Busy)return;
            Calibration.Cancel(null);End();trace.Clear();last="";preview=-1;
            if(message!=null)Notify(message,true);
        }

        internal void Undo()
        {
            Abort(null);Calibration.Undo();trace.Clear();last="";preview=-1;if(Calibration.Count==0)source=null;
            Refresh();Notify(null,false);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if(e.StylusDevice!=null)return;
            e.Handled=true;Focus();
            if(Begin(e.GetPosition(this),0,e.Timestamp)&&!CaptureMouse())Abort("未能捕获这一次轻按。");
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(Busy&&IsMouseCaptured&&device==null)Sample(e.GetPosition(this),e.Timestamp,false);
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if(!Busy||!IsMouseCaptured||device!=null)return;
            e.Handled=true;Sample(e.GetPosition(this),e.Timestamp,true);
        }
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            if(HeldKey==0&&device==null)Abort(null);
            base.OnLostMouseCapture(e);
        }

        protected override void OnStylusDown(StylusDownEventArgs e)
        {
            e.Handled=true;Focus();
            if(!Begin(e.GetPosition(this),-1,e.Timestamp))return;
            device=e.StylusDevice;
            if(!CaptureStylus())Abort("未收到笔尖输入，请再试一次。");
        }
        protected override void OnStylusMove(StylusEventArgs e)
        {
            if(device!=e.StylusDevice)return;
            e.Handled=true;
            foreach(var pt in e.GetStylusPoints(this))Sample(new Point(pt.X,pt.Y),e.Timestamp,false);
        }
        protected override void OnStylusUp(StylusEventArgs e)
        {
            if(device!=e.StylusDevice)return;
            e.Handled=true;Sample(e.GetPosition(this),e.Timestamp,true);
        }
        protected override void OnLostStylusCapture(StylusEventArgs e)
        {
            if(device==e.StylusDevice)Abort(null);
            base.OnLostStylusCapture(e);
        }

        private void Label(DrawingContext dc,string value,double x,double y,double size,Brush ink,bool strong=false)
        {
            var text=new FormattedText(value,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                new Typeface(GuideTypography.Display,FontStyles.Normal,strong?FontWeights.SemiBold:FontWeights.Normal,
                    FontStretches.Normal),size,ink,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text,new Point(x-text.Width*.5,y-text.Height*.5));
        }

        private static Point Polar(Point c,double angle,double distance)
        {
            return c+new Vector(Math.Sin(angle),-Math.Cos(angle))*distance;
        }

        private static void Arc(DrawingContext dc,Point c,double radius,double from,double to,double width,Brush ink)
        {
            if(to<=from)return;
            var path=new StreamGeometry();
            using(var g=path.Open())
            {
                g.BeginFigure(Polar(c,from,radius),false,false);
                g.ArcTo(Polar(c,to,radius),new Size(radius,radius),0,to-from>Math.PI,SweepDirection.Clockwise,true,false);
            }
            var pen=new Pen(ink,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
            dc.DrawGeometry(null,pen,path);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var c=Center;double r=Radius,h=HitRadius;
            if(ActualWidth<1||ActualHeight<1)return;
            var ink=SaitriWindow.Ink;var muted=SaitriWindow.Muted;var accent=SaitriWindow.Accent;
            var halo=SaitriWindow.Halo;
            var warm=OrbitArt.Solid("#B7652F","#F0BE86");
            var cal=Calibration;
            bool small=ActualHeight<320;
            dc.DrawRectangle(OrbitArt.Wash("#E6F3F1","#F2F5F6","#1B3141","#131D30"),null,new Rect(RenderSize));
            dc.DrawEllipse(SaitriWindow.Surface,OrbitArt.Line(halo,1),c,r,r);
            dc.PushOpacity(.66);
            dc.DrawEllipse(null,OrbitArt.Line(halo,1),c,r*.67,r*.67);
            for(int i=0;i<48;i++)
            {
                double a=i*Math.PI/24;
                dc.DrawLine(OrbitArt.Line(i%6==0?accent:halo,i%6==0?1.5:1),
                    Polar(c,a,r-7),Polar(c,a,r-(i%6==0?15:10)));
            }
            dc.Pop();
            for(int i=0;i<6;i++)
            {
                double start=i*Math.PI/3+.045;
                Arc(dc,c,r+5,start,start+Math.PI/3-.09,3.5,i>=cal.Count?halo:i<3?accent:warm);
            }
            if(!Busy&&!cal.Tapping&&!cal.Done)
            {
                for(int i=0;i<layout.Count;i++)
                {
                    double angle=layout.Angle(i),a=angle*Math.PI/180;
                    var end=Polar(c,a,r*.78);
                    dc.PushTransform(new RotateTransform(angle,end.X,end.Y));
                    dc.DrawLine(OrbitArt.Line(accent,1.8),end+new Vector(-4,3),end+new Vector(0,-1));
                    dc.DrawLine(OrbitArt.Line(accent,1.8),end+new Vector(4,3),end+new Vector(0,-1));
                    dc.Pop();
                }
            }
            // A practice flick is local. Highlight the actual mirrored/rotated
            // sector and the named brush without dispatching any host action.
            if(preview>=0)
            {
                double a=layout.Angle(preview)*Math.PI/180,half=layout.Arc*Math.PI/360-.045;
                var mark=plan.Temporary(preview,slots[preview])?warm:accent;
                Arc(dc,c,r-3,a-half,a+half,5,mark);
                var where=Polar(c,a,r-19);
                dc.DrawEllipse(SaitriWindow.Surface,OrbitArt.Line(mark,1.5),where,11,11);
                Label(dc,(preview+1).ToString(),where.X,where.Y,12,mark,true);
            }
            else if(!Busy)
            {
                for(int i=3;i<cal.Count;i++)
                {
                    Vector v=cal.Offset(i)/Math.Max(.001,unit);
                    if(v.Length>r-19)v*=Math.Max(1,r-19)/v.Length;
                    dc.PushOpacity(.7);
                    dc.DrawLine(new Pen(warm,1.9){DashStyle=DashStyles.Dot},c,c+v);
                    dc.Pop();
                    dc.DrawEllipse(warm,OrbitArt.Line(SaitriWindow.Surface,1.6),c+v,4,4);
                }
            }
            if(cal.Done)h=Math.Min(h,Math.Max(14,cal.Result.Travel/Math.Max(.001,unit)-7));
            dc.DrawEllipse(Busy?SaitriWindow.Primary:SaitriWindow.AccentSoft,OrbitArt.Line(halo,1),c,h,h);
            if(cal.Done)
            {
                double radius=cal.Result.Travel/Math.Max(.001,unit);
                dc.DrawEllipse(null,new Pen(warm,1.6){DashStyle=DashStyles.Dash},Busy?origin:c,radius,radius);
            }
            var fg=Busy?SaitriWindow.OnPrimary:accent;
            string action=cal.Done?"试用":cal.Tapping?"轻按":"短划";
            if(Busy)
            {
                double t=cal.Done?practice.HoldMs:cal.Tapping?330:650;
                Arc(dc,c,h+4,0,Math.Min(.998,elapsed/t)*2*Math.PI,3,warm);
                if(trace.Count>1)
                {
                    var p=new StreamGeometry();
                    using(var g=p.Open()){g.BeginFigure(origin,false,false);g.PolyLineTo(trace,true,true);}
                    dc.DrawGeometry(null,new Pen(warm,3.1){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},p);
                    dc.DrawEllipse(warm,OrbitArt.Line(SaitriWindow.Surface,2),trace[trace.Count-1],6,6);
                }
                if(travel<8&&h>=27)Label(dc,elapsed+" ms",c.X,c.Y,Math.Min(15,h*.38),fg,true);
            }
            else
            {
                MotionIcon.Stamp(dc,cal.Done?"pen-tune":cal.Tapping?"pen-tap":"pen-flick",
                    new Point(c.X,c.Y-(h<27?0:h*.21)),Math.Min(26,h*(h<27?1.16:.66)),fg);
                if(h>=27)Label(dc,action,c.X,c.Y+h*.36,Math.Min(14,h*.38),fg,true);
            }
            double pulse=(double)GetValue(PulseProperty);
            if(pulse<1)
            {
                dc.PushOpacity(1-pulse);
                dc.DrawEllipse(null,OrbitArt.Line(accent,2),c,h+4+34*pulse,h+4+34*pulse);
                dc.Pop();
            }
            string prompt=cal.Done?"按平时的习惯试选":cal.Tapping?"轻按圆心后松开":"从圆心向任意方向短划";
            if(preview>=0)
            {
                var brush=slots[preview];
                prompt=brush==null?"空位 · 松开不选笔":
                    (plan.Temporary(preview,brush)?"临时一笔":"快划试选")+"  ·  "+
                    OrbitArt.DisplayName(brush.Name,Math.Max(48,ActualWidth-145),small?15:18,false);
            }
            else if(practice!=null&&practice.State==OrbitPress.Mode.Ring)prompt="长按 · 展开选笔环";
            else if(practice!=null&&!practice.CanTap)prompt="松开取消";
            Label(dc,prompt,c.X,small?19:32,small?15:18,ink,true);
            string foot=Busy?elapsed+" ms    ·    "+(int)Math.Round(travel)+" px":
                last!=""?last:cal.Done?"虚线标出快划距离":cal.Tapping?"自然轻按，不必刻意停顿":"划到终点直接松开";
            Label(dc,foot,c.X,ActualHeight-(small?21:32),12.5,muted);
        }
    }
}
