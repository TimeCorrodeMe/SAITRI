using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AtriKeys
{
    // This whole window is transparent to hit testing. Its compass follows
    // the selected sector, never the outline of the tablet or a screen edge.
    internal sealed class OrbitCue : Border
    {
        internal const double Wide=202, High=62;
        private readonly Canvas compass=new Canvas{Width=38,Height=38};
        private readonly RotateTransform direction=new RotateTransform(0,19,19);
        private readonly TextBlock name=new TextBlock{FontSize=14,FontWeight=FontWeights.SemiBold,
            Foreground=SaitriWindow.Ink,TextTrimming=TextTrimming.CharacterEllipsis};
        private readonly TextBlock hint=new TextBlock{FontSize=11.5,Foreground=SaitriWindow.Muted,
            TextTrimming=TextTrimming.CharacterEllipsis};
        private readonly Border medallion=new Border{Width=40,Height=40,CornerRadius=new CornerRadius(20),
            Background=SaitriWindow.AccentSoft,VerticalAlignment=VerticalAlignment.Center};
        private int count,slot=-1;

        internal OrbitCue()
        {
            IsHitTestVisible=false;
            BorderBrush=SaitriWindow.OutlineBrush;BorderThickness=new Thickness(1);
            CornerRadius=new CornerRadius(16);Margin=new Thickness(3);Padding=new Thickness(8,0,9,0);
            var body=new DockPanel();
            medallion.Margin=new Thickness(0,0,10,0);
            DockPanel.SetDock(medallion,Dock.Left);body.Children.Add(medallion);
            var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            labels.Children.Add(name);labels.Children.Add(hint);body.Children.Add(labels);
            Child=body;
        }

        private void Compass(int positions)
        {
            if(count==positions)return;
            count=positions;compass.Children.Clear();
            for(int i=0;i<count;i++)
            {
                double a=i*2*Math.PI/count;
                var mark=new Ellipse{Width=2.5,Height=2.5,Fill=SaitriWindow.Accent,Opacity=.56};
                Canvas.SetLeft(mark,17.75+Math.Sin(a)*15.2);
                Canvas.SetTop(mark,17.75-Math.Cos(a)*15.2);
                compass.Children.Add(mark);
            }
            var needle=new Path{Data=Geometry.Parse("M19 4.1L25.1 23.3 19 20.8 12.9 23.3Z M17.4 26.2A1.6 1.6 0 1 0 20.6 26.2 A1.6 1.6 0 1 0 17.4 26.2"),
                Fill=SaitriWindow.Accent,RenderTransform=direction};
            compass.Children.Add(needle);slot=-1;
        }

        internal void PointTo(OrbitLayout layout,int next,OrbitBrush pen,bool applied)
        {
            bool back=layout==null;
            if(!back&&next>=0)
            {
                Compass(layout.Count);
                medallion.Child=compass;
                double to=layout.Angle(next);
                if(slot!=next||direction.Angle!=to&&!direction.HasAnimatedProperties)
                    OrbitArt.Ease(direction,RotateTransform.AngleProperty,slot<0?to:to+Math.IEEERemainder(direction.Angle-to,360),to,62);
            }
            else medallion.Child=GuideIcons.Get(back?"brush-return":"close",SaitriWindow.Accent,22);
            slot=next;
            name.Text=pen==null?(next<0?"已回到起点":"这个方向没有画笔"):OrbitArt.DisplayName(pen.Name,120,14,false);
            hint.Text=back?"已返回上一支":pen==null?"松开取消":applied?"已划选":"松开选用";
            System.Windows.Automation.AutomationProperties.SetName(this,name.Text+" · "+hint.Text);
        }

        internal void BorrowHint()
        {
            hint.Text="松开借用一笔";
            System.Windows.Automation.AutomationProperties.SetName(this,name.Text+" · "+hint.Text);
        }

        internal void Borrow(string caption,string text,bool returned)
        {
            var glyph=(MotionIcon)GuideIcons.Get(returned?"one-return":"one-stroke",SaitriWindow.Accent,24);
            medallion.Child=glyph;
            glyph.SetActive(true);
            name.Text=OrbitArt.DisplayName(caption,122,14,false);
            hint.Text=text;
            System.Windows.Automation.AutomationProperties.SetName(this,caption+" · "+text);
        }

        internal void Reveal()
        {
            Background=OrbitArt.Wash("#FCFFFF","#F1F8F8","#20354A","#142239");
            slot=-1;
            OrbitArt.Fade(this,0,1,72);
        }

        internal void Dismiss()
        {
            if(SaitriWindow.MotionEnabled)OrbitArt.Fade(this,1,0,116,344);
        }
    }
}
