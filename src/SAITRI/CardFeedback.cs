using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private sealed partial class BrushCardLayout
        {
            private Button play;
            private Border contact;
            private DockPanel readout;
            private TextBlock trialStatus;
            private PressureTrace pressure;
            private ContentControl deviceIcon;
            private bool tracing;

            internal void EnableReplay(string title,BrushPaper paper)
            {
                var glyph=new PlaybackGlyph();
                play=MakeButton("",glyph,Transparent,switchHover,Transparent,28,27);
                play.Margin=new Thickness(5,0,-3,0);
                DockPanel.SetDock(play,Dock.Right);
                name.Children.Insert(0,play);
                play.Click+=delegate(object sender,RoutedEventArgs e){
                    e.Handled=true;
                    if(!tracing)paper.TogglePlayback();
                };
                Action<bool> describe=running=>{
                    play.ToolTip=running?"显示完整样张":"重播这支笔";
                    AutomationProperties.SetName(play,play.ToolTip+" "+title);
                };
                describe(false);
                paper.PlaybackChanged+=value=>{
                    if((value<1)!=(glyph.Progress<1))describe(value<1);
                    glyph.Progress=value;
                    glyph.InvalidateVisual();
                };
            }

            // Allocate only after contact. Source can change while its thumbnail
            // loads. Hiding that row leaves the actual source entirely intact.
            internal void ShowTrial(bool drawing,bool pen=false,bool sensitive=false)
            {
                tracing=drawing;
                if(readout==null)
                {
                    deviceIcon=new ContentControl{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0)};
                    trialStatus=LabText("本地模拟",12,Accent);
                    trialStatus.VerticalAlignment=VerticalAlignment.Center;
                    trialStatus.Margin=new Thickness(0,0,9,0);
                    pressure=new PressureTrace();
                    readout=new DockPanel{IsHitTestVisible=false,Children={deviceIcon,trialStatus,pressure}};
                    AddAt((Grid)line.Parent,readout,1);
                    contact=new Border{CornerRadius=new CornerRadius(11),BorderBrush=FocusRing,BorderThickness=new Thickness(2),
                        IsHitTestVisible=false,Opacity=0};
                    SetRowSpan(contact,2);
                    Children.Add(contact);
                }
                line.Visibility=drawing?Visibility.Hidden:Visibility.Visible;
                if(play!=null)play.Visibility=line.Visibility;
                readout.Visibility=drawing?Visibility.Visible:Visibility.Collapsed;
                FadeTo(contact,drawing?1:0,drawing?80:155);
                if(drawing)
                {
                    // Freeze a pending hover lift so the tip does not drift.
                    double y=lift.Y;
                    lift.BeginAnimation(TranslateTransform.YProperty,null);
                    lift.Y=y;
                    string icon=pen?"pen-contact":"mouse-contact";
                    if(!Object.Equals(deviceIcon.Tag,icon))
                    {
                        deviceIcon.Tag=icon;
                        deviceIcon.Content=GuideIcons.Get(icon,Accent,17);
                    }
                    pressure.Begin(pen,sensitive);
                }
                else
                {
                    Lift(MotionEnabled&&IsVisible);
                    pressure.Clear();
                }
            }

            internal void ReadPressure(double value){pressure.Add(value);}
        }

        // Driven by the existing paper clock, including the pause under a pen.
        // No extra animation or timer per card.
        private sealed class PlaybackGlyph : FrameworkElement
        {
            private static readonly Geometry triangle=Geometry.Parse("M8 5.95Q8 5.3 8.6 5.7L14.1 9.45Q14.85 10 14.1 10.55L8.6 14.3Q8 14.7 8 14.05Z");
            internal double Progress=1;

            internal PlaybackGlyph(){Width=Height=20;IsHitTestVisible=false;}

            protected override void OnRender(DrawingContext dc)
            {
                var center=new Point(10,10);
                dc.DrawEllipse(null,new Pen(Progress<1?OutlineBrush:Quiet,1.2),center,8.7,8.7);
                if(Progress>=1)
                {
                    dc.DrawGeometry(Accent,null,triangle);
                    return;
                }
                dc.DrawRoundedRectangle(Accent,null,new Rect(7,7,6,6),1.2,1.2);
                if(Progress<=0)return;
                double angle=2*Math.PI*Progress;
                var arc=new StreamGeometry();
                using(var pen=arc.Open())
                {
                    pen.BeginFigure(new Point(10,1.3),false,false);
                    pen.ArcTo(new Point(10+Math.Sin(angle)*8.7,10-Math.Cos(angle)*8.7),new Size(8.7,8.7),
                        0,Progress>.5,SweepDirection.Clockwise,true,false);
                }
                dc.DrawGeometry(null,new Pen(FocusRing,1.9){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},arc);
            }
        }

        // One bounded history for the contact. Preserve per-packet pressure
        // changes but draw the readout only once per WPF render pass.
        private sealed class PressureTrace : FrameworkElement
        {
            private const int Capacity=56;
            private readonly double[] samples=new double[Capacity];
            private int count,next;
            private bool stylus,pressure;
            private static readonly Typeface face=new Typeface(GuideTypography.Display,FontStyles.Normal,
                FontWeights.SemiBold,FontStretches.Normal);

            internal void Begin(bool pen,bool sensitive)
            {
                stylus=pen;pressure=sensitive;
                Clear();
                AutomationProperties.SetName(this,sensitive?"笔尖压感":pen?"手写笔 · 固定力度":"鼠标 · 固定力度");
                InvalidateVisual();
            }
            internal void Clear()
            {
                Array.Clear(samples,0,samples.Length);
                count=next=0;
            }

            internal void Add(double value)
            {
                samples[next]=Math.Max(0,Math.Min(1,value));
                next=(next+1)%Capacity;
                if(count<Capacity)count++;
                InvalidateVisual();
            }

            protected override void OnRender(DrawingContext dc)
            {
                double w=ActualWidth,y=ActualHeight*.5;
                if(w<1||y<1)return;
                string label=stylus?"手写笔":"鼠标";
                if(pressure)
                {
                    double latest=samples[(next+Capacity-1)%Capacity];
                    label="压感 "+Math.Round(latest*100)+"%";
                }
                else if(w>=95)label+=" · 固定力度";
                var text=new FormattedText(label,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,face,12,
                    pressure?pollen:Muted,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(text,new Point(Math.Max(0,w-text.Width),y-text.Height*.5));
                if(!pressure||count==0||w<103)return;

                double end=w-73,step=(end-3)/(Capacity-1);
                dc.DrawLine(new Pen(OutlineBrush,1),new Point(0,y),new Point(end,y));
                var trace=new StreamGeometry();
                using(var pen=trace.Open())
                {
                    pen.BeginFigure(new Point(end,y),true,true);
                    for(int i=0;i<count;i++)
                        pen.LineTo(new Point(end-i*step,y-1-7*samples[(next+Capacity-1-i)%Capacity]),true,true);
                    for(int i=count-1;i>=0;i--)
                        pen.LineTo(new Point(end-i*step,y+1+7*samples[(next+Capacity-1-i)%Capacity]),true,true);
                }
                dc.DrawGeometry(Bloom,null,trace);
                dc.DrawEllipse(pollen,null,new Point(end,y),2.5,2.5);
            }
        }
    }
}
