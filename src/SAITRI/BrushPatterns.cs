using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    // Identical coordinates and simulated pressure for every brush. Resample by
    // arc length so a scatter tip keeps its spacing on steeper parts of the arc.
    internal sealed class BrushPath
    {
        internal const int Width=540,Height=234;
        private readonly List<Point[]> strokes=new List<Point[]>();
        internal IList<Point[]> Strokes { get { return strokes.AsReadOnly(); } }
        internal static readonly BrushPath[] Presets={
            new BrushPath(1,"长弧","从轻到重再收尖，观察起笔、弧顶与末端的粗细。"),
            new BrushPath(2,"轻重","两次由轻到重，观察直径与浓度响应。"),
            new BrushPath(3,"排线","九条平行短线，观察分束、纹理与间距。"),
            new BrushPath(4,"铺色","五次往返，观察叠色和边缘。"),
            new BrushPath(5,"发束","两条长线汇成发梢，再轻扫一根细丝。观察交接和收尖。"),
            new BrushPath(6,"眼线","沿眼睑弧线加三笔短挑，观察接笔和提锋。"),
            new BrushPath(7,"流星","同向扫出一长两短，观察散点间距和尾迹。")
        };
        // Comparison scenes have their own ground. They are not saved editor
        // presets or measured SAI2 paths, whose existing indices stay fixed.
        internal static readonly BrushPath[] Bench=new List<BrushPath>(Presets){
            new BrushPath(8,"衣褶","顺着布料的折线压下再提起，比较暗面的硬边和收尖。"),
            new BrushPath(9,"肤色","沿肤色明暗交界往返三次，比较混色、叠色和柔边。")
        }.ToArray();
        internal readonly string Name,Hint;
        private readonly int mode;
        private readonly double[] starts;
        private readonly double length;
        private const double Lift=26;
        private readonly Lazy<int[]> timing;
        internal bool Layers { get { return mode==4; } }
        internal int[] Timing { get { return timing.Value; } }

        private BrushPath(int pattern,string name,string hint)
        {
            mode=pattern;Name=name;Hint=hint;
            if(mode==5)
            {
                // Two contours share one tip. The lighter interior line lifts early.
                Curve(53,141, 182,-89, 310,223, 487,115);
                Curve(74,177, 204,25, 297,270, 487,115);
                Curve(127,107, 225,34, 323,186, 402,148);
            }
            else if(mode==6)
            {
                Curve(58,181, 176,53, 324,76, 456,160);
                // Start each flick on the lid, with a tangent take-off.
                Flick(49,55,46);
                Flick(68,82,50);
                Flick(84,94,47);
            }
            else if(mode==7)
            {
                Curve(55,177, 157,167, 374,98, 484,65);
                Curve(91,124, 166,109, 250,74, 328,51);
                Curve(240,183, 302,174, 409,140, 461,120);
            }
            else if(mode==8)
            {
                Curve(94,51, 173,153, 199,222, 278,105);
                Curve(157,54, 242,109, 243,159, 384,51);
                Curve(316,131, 373,110, 398,158, 461,92);
                Curve(230,202, 271,158, 330,140, 402,171);
            }
            else if(mode==9)
            {
                Curve(74,99, 174,23, 323,235, 466,115);
                Curve(451,138, 365,204, 197,70, 127,92);
                Curve(161,84, 243,98, 289,175, 385,147);
            }
            else Basic();
            starts=new double[strokes.Count];
            for(int i=0;i<strokes.Count;i++)
            {
                if(i!=0)length+=Lift;
                starts[i]=length;
                var line=strokes[i];
                for(int j=1;j<line.Length;j++)length+=(line[j]-line[j-1]).Length;
            }
            timing=new Lazy<int[]>(BuildTiming);
        }

        private void Flick(int index,double dx,double dy)
        {
            var main=strokes[0];
            Point p=main[index];
            Vector tangent=main[index+1]-main[index-1];
            Curve(p.X,p.Y, p.X+dx*.44,p.Y+dx*.44*tangent.Y/tangent.X,
                p.X+dx*.82,p.Y-dy*.40, p.X+dx,p.Y-dy);
        }

        private void Curve(double x,double y,double a,double b,double c,double d,double u,double v)
        {
            var line=new Point[101];
            for(int j=0;j<=100;j++)
            {
                double t=j*.01,s=1-t;
                line[j]=new Point(x*s*s*s+3*a*s*s*t+3*c*s*t*t+u*t*t*t,
                                  y*s*s*s+3*b*s*s*t+3*d*s*t*t+v*t*t*t);
            }
            strokes.Add(line);
        }

        private void Basic()
        {
            int lines=mode==3?9:mode==4?5:1;
            for(int row=0;row<lines;row++)
            {
                var line=new Point[101];
                for(int j=0;j<line.Length;j++)
                {
                    double t=j*.01,wave=Math.Sin(t*Math.PI);
                    if(mode==1)line[j]=new Point(57+426*t,163-97*wave-24*t+13*Math.Sin(2*t*Math.PI));
                    else if(mode==2)line[j]=new Point(57+426*t,117+23*Math.Sin(2*t*Math.PI));
                    else if(mode==3)
                    {
                        // Shorter outer hatches frame the long centre strokes.
                        double length=82+54*Math.Sin(row*Math.PI/8);
                        double y=126-2.3*row+2.8*Math.Sin(1.75*row);
                        line[j]=new Point(102+41*row+.78*length*(t-.5),y+length*(.5-t+.06*wave));
                    }
                    else
                    {
                        double u=(row%2==0?t:1-t);
                        int edge=Math.Abs(row-2);
                        line[j]=new Point(60+34*edge+8*(row-2)+(420-62*edge)*u,
                            140+20*(row-2)-46*u+14*Math.Sin(2*Math.PI*u+.16*row));
                    }
                }
                strokes.Add(line);
            }
        }

        private double Pressure(double t,int row)
        {
            double s=Math.Sin(Math.PI*t);
            // A broader pressure crest keeps the third strand legible at card size.
            // The two outer strokes taper towards the same tip.
            if(mode==5)return .018+(row==0?.98:row==1?.82:.56)*s*(2-s)*(1.035-.1*t);
            if(mode==6)return row==0?.015+.95*s*(.62+.73*t):.008+(.48+.12*row)*Math.Pow(s,1.3)*(1.42-t);
            if(mode==7)return .01+(.94-.17*row)*s*(.45+t);
            if(mode==8)return .02+(.98-.105*row)*Math.Pow(s,.88)*(1.22-.48*t);
            if(mode==9)return .12+(.86-.15*row)*s*(2-s);
            if(mode==4)return .42+.58*s;
            if(mode==2)return .05+.95*Math.Pow(Math.Sin(2*Math.PI*t),2);
            return mode==3?.09+(.34+.07*row)*s:.03+.97*s;
        }

        internal void Trace(double stride,Action<double,double,double> begin,Action<double,double,double> dab)
        {
            TraceTimed(stride,(x,y,p,first,time)=>(first?begin:dab)(x,y,p));
        }

        internal void TraceTimed(double stride,Action<double,double,double,bool,double> draw)
        {
            for(int row=0;row<strokes.Count;row++)
            {
                var line=strokes[row];
                draw(line[0].X,line[0].Y,Pressure(0,row),true,starts[row]/length);
                double next=stride,travel=starts[row];
                for(int j=1;j<line.Length;j++)
                {
                    Point a=line[j-1];
                    Vector delta=line[j]-a;
                    double step=delta.Length;
                    while(next<=step)
                    {
                        double t=next/step;
                        draw(a.X+t*delta.X,a.Y+t*delta.Y,Pressure((j-1+t)*.01,row),false,(travel+next)/length);
                        next+=stride;
                    }
                    next-=step;
                    travel+=step;
                }
                // Include the physical endpoint of a fine pen. A widely spaced
                // stamp must keep its spacing, even at a shared tip.
                if(stride<=3&&next<stride-.01)
                    draw(line[100].X,line[100].Y,Pressure(1,row),false,travel/length);
            }
        }

        // One immutable lookup per preset, built on the decoder thread. Project
        // onto short segments, not the chord of a curved stroke. Keep the two
        // nearest distinct passes for the reveal at an intersection.
        private int[] BuildTiming()
        {
            var map=new int[Width*Height];
            var nearest=new double[map.Length];
            var second=new double[map.Length];
            var distances=new double[map.Length];
            var moments=new int[map.Length];
            for(int k=0;k<map.Length;k++)nearest[k]=second[k]=Double.MaxValue;
            for(int row=0;row<strokes.Count;row++)
            {
                var line=strokes[row];
                double travel=starts[row];
                for(int j=0;j<100;j+=5)
                {
                    Point a=line[j];
                    Vector delta=line[j+5]-a;
                    double segment=0;
                    for(int h=j;h<j+5;h++)segment+=(line[h+1]-line[h]).Length;
                    double inv=1/delta.LengthSquared;
                    double start=100+3895*travel/length,span=3895*segment/length;
                    for(int y=0,k=0;y<Height;y++)
                    {
                        double dy=y-a.Y;
                        for(int x=0;x<Width;x++,k++)
                        {
                            double dx=x-a.X;
                            double t=(dx*delta.X+dy*delta.Y)*inv;
                            t=t<0?0:t>1?1:t;
                            double u=dx-t*delta.X,v=dy-t*delta.Y;
                            double d=u*u+v*v;
                            if(j>0&&d>=distances[k])continue;
                            distances[k]=d;
                            moments[k]=(int)(start+span*t);
                        }
                    }
                    travel+=segment;
                }
                for(int k=0;k<map.Length;k++)
                {
                    double d=distances[k];
                    if(d<nearest[k])
                    {
                        second[k]=nearest[k];nearest[k]=d;
                        map[k]=((map[k]&4095)<<12)|moments[k];
                    }
                    else if(d<second[k])
                    {
                        second[k]=d;
                        map[k]=(map[k]&4095)|(moments[k]<<12);
                    }
                }
            }
            // A broad wash needs a wider overlap than adjacent hairlines.
            double scale=Layers?.25:mode==3?1:4;
            for(int k=0;k<map.Length;k++)
            {
                double gap=second[k]-nearest[k];
                int weight=128+(int)Math.Min(127,gap*scale);
                map[k]|=weight<<24;
            }
            return map;
        }

        // At a tangential join the nearest centreline may be a later lash.
        // The unobstructed lower edge gives the lid's local half-width even
        // after scaling and cropping. Only re-time pixels already carrying ink.
        internal void KeepLidContinuous(int[] visits,int width,int fullWidth,int fullHeight,int left,int top)
        {
            if(mode!=6)return;
            var lid=strokes[0];
            int segment=1,height=visits.Length/width;
            double distance=0;
            for(int x=0;x<width;x++)
            {
                double u=(x+left+.5)*Width/fullWidth;
                if(u<lid[0].X)continue;
                if(u>lid[100].X)break;
                while(lid[segment].X<u)
                {
                    distance+=(lid[segment]-lid[segment-1]).Length;
                    segment++;
                }
                if(segment<44)continue;
                Point a=lid[segment-1];
                Vector delta=lid[segment]-a;
                double t=(u-a.X)/delta.X;
                double center=(a.Y+t*delta.Y)*fullHeight/Height-top-.5;
                int y=(int)Math.Round(center),mirror=(int)Math.Round(2*center)-y;
                if(y<0||y>=height)continue;
                int when=100+(int)(3895*(distance+t*delta.Length)/length);
                for(int r=0;y+r<height&&visits[(y+r)*width+x]!=0;r++)
                {
                    visits[(y+r)*width+x]=when|unchecked((int)0xff000000);
                    int upper=mirror-r;
                    if(upper>=0&&upper<height&&visits[upper*width+x]!=0)
                        visits[upper*width+x]=when|unchecked((int)0xff000000);
                }
            }
        }

        internal bool HasTrial(BrushStudy study)
        {
            return study!=null&&study.HasPathTrial&&mode==SaiPathTrial.Pattern(study.Index);
        }

        internal InkPlan Render(SaiProfile profile,SaiTool tool,BrushStudy study)
        {
            if(HasTrial(study))return InkPlan.For(study);
            int[] ink,paper;
            if(study!=null)
            {
                var brush=new BrushInk(study,Width,Height);
                paper=brush.Snapshot();
                Trace(1.5,brush.Begin,brush.Line);
                ink=brush.Snapshot();
            }
            else
            {
                ink=InkPlan.Pixels(ParametricStroke.RenderPath(profile,tool,this));
                paper=new int[ink.Length];
                for(int i=0;i<paper.Length;i++)paper[i]=0xffffff;
            }
            var visits=new int[ink.Length];
            var map=Timing;
            for(int i=0;i<paper.Length;i++)
            {
                paper[i]|=unchecked((int)0xff000000);
                ink[i]|=unchecked((int)0xff000000);
                if(ink[i]!=paper[i])visits[i]=map[i];
            }
            KeepLidContinuous(visits,Width,Width,Height,0,0);
            return new InkPlan(Width,paper,ink,visits,.024);
        }
    }

    internal sealed class PatternPaper : FrameworkElement
    {
        private static readonly DependencyProperty Phase=DependencyProperty.Register(
            "Phase",typeof(double),typeof(PatternPaper),
            new FrameworkPropertyMetadata(1d,FrameworkPropertyMetadataOptions.AffectsRender));
        private readonly InkMotion motion;
        private readonly InkClock clock;
        private readonly double aspect;
        private readonly Brush ground;
        private readonly int duration;
        private bool onPaper;
        internal PatternPaper(InkPlan plan,int milliseconds=1540)
        {
            duration=milliseconds;
            motion=new InkMotion(plan);
            clock=new InkClock(this,Phase);
            // A captured SAI2 canvas can have a one-pixel border. Extend the
            // colour just inside the paper into the letterbox, as in BrushStudy.
            int rgb=plan.Paper[plan.Width>3&&plan.Height>3?3*plan.Width+3:0];
            ground=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
            ground.Freeze();
            aspect=(double)plan.Width/plan.Height;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
            IsVisibleChanged+=delegate{if(!IsVisible)ShowBase(onPaper);};
        }
        internal void ShowBase(bool before)
        {
            onPaper=before;
            clock.Stop();
            SetValue(Phase,before?0d:1d);
        }
        internal void Replay(){onPaper=false;clock.Play(duration,0);}
        protected override void OnRender(DrawingContext dc)
        {
            double w=Math.Min(ActualWidth,ActualHeight*aspect),h=w/aspect;
            if(w<=0)return;
            dc.DrawRectangle(ground,null,new Rect(RenderSize));
            dc.DrawImage(motion.Frame((double)GetValue(Phase)),new Rect((ActualWidth-w)/2,(ActualHeight-h)/2,w,h));
        }
    }
}
