using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AtriKeys
{
    // A short, non-interactive ink trace. Only the editor creates it.
    internal sealed class OrbitTrace : FrameworkElement
    {
        private readonly Brush ink=SaitriWindow.Accent;
        private readonly Brush edge=SaitriWindow.Surface;
        private Vector delta;
        private double pulse;

        internal OrbitTrace()
        {
            Width=Height=OrbitLayout.Side;
            IsHitTestVisible=false;
        }

        internal void Show(Vector offset,double amount,double opacity)
        {
            delta=offset;pulse=amount;Opacity=opacity;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var origin=new Point(OrbitLayout.Origin,OrbitLayout.Origin);
            var tip=origin+delta;
            double r=9+25*pulse;
            dc.PushOpacity((1-pulse)*.85);
            dc.DrawEllipse(null,OrbitArt.Line(ink,2.7),origin,r,r);dc.Pop();
            if(delta.Length>4)
            {
                dc.DrawLine(OrbitArt.Line(edge,5.4),origin,tip);
                dc.DrawLine(OrbitArt.Line(ink,2.8),origin,tip);
                dc.DrawEllipse(ink,OrbitArt.Line(edge,2),origin,3.8,3.8);
            }
            dc.PushOpacity(.22);
            dc.DrawEllipse(ink,null,tip,16,16);dc.Pop();
            double size=6.7+1.9*Math.Sin(pulse*Math.PI);
            dc.DrawEllipse(ink,OrbitArt.Line(edge,2.4),tip,size,size);
            dc.DrawEllipse(edge,null,tip,2.15,2.15);
        }
    }

    internal sealed partial class StudioWindow
    {
        private sealed partial class OrbitEditor
        {
            private int demoKind=-1,demoStarted,demoSlot;
            private OrbitPress examplePress;
            private OrbitTrace trace;

            private void LabelReplay()
            {
                string label=tablet&&back==null?"演示手势":"重播动效";
                ((TextBlock)((StackPanel)play.Content).Children[1]).Text=label;
                AutomationProperties.SetName(play,label);
            }

            private void PlayGesture(int kind)
            {
                if(!TestPage)return;
                EndTrial();replay.Stop();
                if(!wheel.HasBrushes){Tell("请先添加画笔。");return;}
                if(wheel.Page!=0)wheel.Turn(-wheel.Page);
                var model=Plan.Copy();
                model.Flick=kind==2;
                examplePress=new OrbitPress(model,true,Delay,0);
                var layout=examplePress.Layout;
                int first=layout.Direction(model.Left?-1:1,kind==1?0:-1,-1);
                demoSlot=-1;
                for(int i=0;i<layout.Count;i++)
                {
                    int slot=(first+i)%layout.Count;
                    if(wheel.Item(slot)!=null){demoSlot=slot;break;}
                }
                if(kind==2)
                {
                    for(int i=0;i<layout.Count;i++)
                        if(model.Temporary(i,wheel.Item(i))){demoSlot=i;break;}
                }
                if(kind!=0&&demoSlot<0){examplePress=null;Tell("首页没有画笔，点「布局与键位」添加。");return;}
                demoKind=kind;demoStarted=Environment.TickCount;
                Highlight(kind);
                practiceHint.Text=kind==0?"轻按后原地松开":kind==1?"按住 "+Delay+" ms，再移向画笔":
                    "在 "+Delay+" ms 内向目标短划";
                Tell(kind==0?"演示轻按 · 在最近用过的两支笔之间切换。":
                    kind==1?"演示长按 · 指向画笔后松开，退回圆心取消。":
                    Plan.Flick&&model.Temporary(demoSlot,wheel.Item(demoSlot))?"演示快划 · 借用「"+wheel.Item(demoSlot).Name+"」，画一笔后自动返回。":
                    Plan.Flick?"演示快划 · 越过外圈也能选中，退回起点取消。":"演示快划 · 在右侧开启后即可使用。");
                if(!MotionEnabled){DemoFrame(1);return;}
                if(trace==null)trace=new OrbitTrace();
                wheel.Children.Add(trace);
                DemoFrame(0);trainingTimer.Start();
            }

            private static double Ramp(double t)
            {
                t=Math.Max(0,Math.Min(1,t));return t*t*(3-2*t);
            }

            // Deliberately slowed down for legibility. The demonstration
            // feeds virtual time to the very same classifier as the canvas.
            private void DemoFrame(double t)
            {
                var layout=examplePress.Layout;
                bool tap=demoKind==0,fast=demoKind==2;
                double radius=tap?0:fast?(layout.FlickDistance+32)*Ramp((t-.14)/.32):(layout.Zone+28)*Ramp((t-.43)/.33);
                var delta=layout.PointAt(layout.Angle(demoSlot),radius)-center;
                int ms=(int)(Delay*(fast?.78:tap?.5:2.55)*t);
                var mode=examplePress.Sample(delta,t>=1,ms);
                int at=mode==OrbitPress.Mode.Flick?examplePress.Direction:
                    mode==OrbitPress.Mode.Ring?layout.Hit(center+delta,center,wheel.Selected):-1;
                string label=tap?(t<.6?"按下再松开":"返回上一支"):fast?"快速划选":ms<Delay?"按住等待展开":"指向画笔";
                double outAt=tap?.53:.80;
                double fade=Ramp((t-outAt)/(1-outAt));
                wheel.PracticeMeter(at,label,mode==OrbitPress.Mode.Waiting?(1-fade)*ms/Delay:0);
                if(trace!=null)
                {
                    // Let the hub return while the contact halo is still
                    // fading. A short tap should never end on an empty disc.
                    wheel.DemoSurface(true,1-Ramp(t/.10)*(1-fade));
                    trace.Show(delta,Ramp(t/(tap?.65:.42)),Ramp(t/.1)*(1-Ramp((t-outAt)/.18)));
                }
                if(t>=1)
                {
                    StopDemo();
                    wheel.Indicate(at);
                }
            }

            private void StopDemo()
            {
                if(demoKind<0)return;
                demoKind=-1;examplePress=null;
                trainingTimer.Stop();
                if(trace!=null)wheel.Children.Remove(trace);
                wheel.DemoSurface(false);
                wheel.PracticeMeter(-1,null,0);
            }
        }
    }
}
