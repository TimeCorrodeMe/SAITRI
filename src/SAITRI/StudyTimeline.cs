using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        // The replay file records where an ink pixel changes, not the actual
        // pressure of the hand. Display relative activity, never inferred force.
        private sealed class StudyTimeline : Slider
        {
            private const int Bins=96;
            private const double Inset=8;
            private readonly BrushPaper paper;
            private InkPlan plan;
            private Geometry bars;
            private bool following,dragging;
            private double lastWidth;

            internal StudyTimeline(BrushPaper target)
            {
                paper=target;
                Minimum=0;Maximum=100;SmallChange=1;LargeChange=10;
                Height=36;Cursor=Cursors.Hand;
                Margin=new Thickness(8,0,8,0);
                var area=new FrameworkElementFactory(typeof(Border));
                area.SetValue(IsHitTestVisibleProperty,false);
                Template=new ControlTemplate(typeof(Slider)){VisualTree=area};
                AutomationProperties.SetName(this,"笔迹回放进度");
                ToolTip="拖动查看笔迹变化，左右键微调。条高表示笔迹变化量。";
                AutomationProperties.SetHelpText(this,(string)ToolTip);
                Stylus.SetIsPressAndHoldEnabled(this,false);
                Stylus.SetIsFlicksEnabled(this,false);
                ShowProgress(target.Progress);
                ValueChanged+=delegate{
                    if(!following)paper.SeekReplay(Value*.01);
                    InvalidateVisual();
                };
                paper.PlaybackChanged+=ShowProgress;
            }

            private void ShowProgress(double phase)
            {
                following=true;
                try{Value=phase*100;}
                finally{following=false;}
            }

            private void PointAt(MouseEventArgs e)
            {
                double ratio=(e.GetPosition(this).X-Inset)/Math.Max(1,ActualWidth-2*Inset);
                paper.SeekReplay(ratio);
                e.Handled=true;
            }

            protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                if(!CaptureMouse())return;
                Focus();dragging=true;
                PointAt(e);
            }
            protected override void OnPreviewMouseMove(MouseEventArgs e)
            {
                if(!dragging)return;
                if(e.LeftButton==MouseButtonState.Pressed)PointAt(e);
                else ReleaseMouseCapture();
            }
            protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
            {
                if(!dragging)return;
                PointAt(e);
                ReleaseMouseCapture();
            }
            protected override void OnLostMouseCapture(MouseEventArgs e)
            {
                dragging=false;
                base.OnLostMouseCapture(e);
            }

            internal void RefreshPlan()
            {
                plan=null;
                InvalidateVisual();
            }

            private void Rebuild(double width)
            {
                plan=paper.Plan;
                lastWidth=width;
                // The upper byte apportions a pixel between its two recorded visits.
                var counts=new double[Bins];
                foreach(int pixel in plan.Changed)
                {
                    int visit=plan.Visits[pixel],first=(int)((uint)visit>>24);
                    counts[(visit&4095)*Bins/4096]+=first;
                    if(first<255)counts[((visit>>12)&4095)*Bins/4096]+=255-first;
                }
                double peak=1;
                foreach(double amount in counts)peak=Math.Max(peak,amount);
                var geometry=new StreamGeometry();
                using(var path=geometry.Open())
                {
                    for(int i=0;i<Bins;i++)
                    {
                        double x=Inset+width*(i+.5)/Bins;
                        double r=1+9*Math.Sqrt(counts[i]/peak);
                        path.BeginFigure(new Point(x,18-r),false,false);
                        path.LineTo(new Point(x,18+r),true,false);
                    }
                }
                geometry.Freeze();
                bars=geometry;
            }

            protected override void OnRender(DrawingContext dc)
            {
                double width=ActualWidth-Inset*2;
                if(width<=0)return;
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
                if(plan==null||width!=lastWidth)Rebuild(width);
                double pos=Inset+Value*.01*width;
                double weight=Math.Max(1,Math.Min(3,width/(Bins*1.85)));
                var future=new Pen(OutlineBrush,weight){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                var past=new Pen(Accent,weight){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                dc.DrawGeometry(null,future,bars);
                dc.PushClip(new RectangleGeometry(new Rect(0,0,pos,ActualHeight)));
                dc.DrawGeometry(null,past,bars);
                dc.Pop();
                dc.DrawRoundedRectangle(pollen,new Pen(Surface,1),new Rect(pos-2.2,4,4.4,28),2,2);
                dc.DrawEllipse(pollen,null,new Point(pos,5),3.4,3.4);
            }
        }
    }
}
