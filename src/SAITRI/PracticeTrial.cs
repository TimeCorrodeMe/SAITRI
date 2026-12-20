using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    // Local pen gestures, never registered as SAI2 captures. Pressure and
    // contact times travel through the same rasterizer as the freehand pad.
    internal sealed class PracticeTrial
    {
        private const int W=BrushPath.Width,H=BrushPath.Height;
        private readonly List<PenPacket> path=new List<PenPacket>();
        private double elapsed;

        private void Stroke(int x,int y,int a,int b,int c,int d,int u,int v,double peak,
            double start=.015,double end=.015)
        {
            if(path.Count>0)elapsed+=22;
            double lastX=x,lastY=y;
            for(int j=0;j<=120;j++)
            {
                double t=j/120.0,s=1-t;
                double px=x*s*s*s+3*a*s*s*t+3*c*s*t*t+u*t*t*t;
                double py=y*s*s*s+3*b*s*s*t+3*d*s*t*t+v*t*t*t;
                double force=start*s+end*t;
                force+=(peak-force)*Math.Sin(Math.PI*t);
                elapsed+=Math.Sqrt((px-lastX)*(px-lastX)+(py-lastY)*(py-lastY));
                path.Add(new PenPacket(px/W,py/H,force,(int)(elapsed*10),PenPacket.Pattern,j==0));
                lastX=px;lastY=py;
            }
        }

        private PracticeTrial(int index)
        {
            switch(index)
            {
                case 25:
                    Stroke(53,193,174,99,289,138,480,38,.34);
                    Stroke(94,170,174,-8,341,88,476,38,.31);
                    Stroke(93,171,209,223,391,174,475,39,.43);
                    Stroke(99,166,181,2,335,90,475,39,.78);
                    Stroke(93,169,194,202,370,201,475,39,.91);
                    Stroke(62,192,178,106,294,135,452,53,.77);
                    for(int i=0;i<9;i++)
                        Stroke(135+i*20,153-i*5,148+i*21,161-i*4,164+i*21,166-i*4,188+i*22,173-i*4,.77-i*.053);
                    break;
                case 26:
                    Stroke(51,193,175,70,336,143,489,37,.91);
                    Stroke(128,141,173,120,180,74,231,48,.64,.43);
                    Stroke(173,103,186,85,181,55,196,31,.33,.25);
                    Stroke(214,117,276,107,331,184,445,154,.71,.55);
                    Stroke(282,129,324,149,330,182,373,198,.44,.34);
                    Stroke(322,102,372,93,368,58,426,31,.43,.35);
                    break;
                case 27:
                    Stroke(56,186,128,159,200,141,267,116,.10,.09);
                    Stroke(141,158,185,115,210,45,308,34,.94);
                    Stroke(265,116,332,52,400,50,484,46,.72);
                    Stroke(209,136,263,149,340,197,424,168,.86);
                    Stroke(101,170,110,135,102,85,162,61,.47);
                    break;
                case 28:
                    Stroke(270,185,270,111,270,68,270,27,1);
                    Stroke(263,185,190,149,201,98,158,39,.97);
                    Stroke(277,185,350,149,339,98,382,39,.97);
                    Stroke(255,185,181,177,127,165,63,101,.8);
                    Stroke(285,185,359,177,413,165,477,101,.8);
                    Stroke(266,183,232,135,189,113,194,83,.60);
                    Stroke(274,183,308,135,351,113,346,83,.60);
                    break;
                case 29:
                    Stroke(74,98,184,3,350,225,460,136,.95);
                    Stroke(440,146,342,224,201,19,94,93,.91);
                    Stroke(131,77,227,60,311,174,407,157,.77);
                    break;
                case 30:
                    Stroke(51,158,202,-13,299,130,481,43,1);
                    Stroke(93,176,227,38,325,175,458,80,.73);
                    Stroke(164,194,242,124,332,195,412,133,.57);
                    break;
                case 31:
                    Stroke(52,149,119,111,161,40,223,68,.78);
                    Stroke(235,74,307,112,351,202,483,94,1);
                    Stroke(103,154,147,111,208,59,270,116,.34);
                    Stroke(308,157,349,181,397,184,438,148,.42);
                    Stroke(150,58,166,47,180,44,196,43,.36);
                    break;
                default: throw new ArgumentOutOfRangeException("index");
            }
        }

        private static int Mix(int a,int b,double t)
        {
            if(t<=0)return a;
            if(t>=1)return b;
            int result=0;
            for(int shift=0;shift<=16;shift+=8)
                result|=(int)Math.Round(((a>>shift)&255)*(1-t)+((b>>shift)&255)*t)<<shift;
            return result;
        }

        private static int[] Ground(int index)
        {
            var pixels=new int[W*H];
            int paper=index==31?0x243653:0xFCFAF6;
            for(int x=0;x<W;x++)
            {
                double edge=index==29?117-42*Math.Cos((x-154)*Math.PI/226):0;
                for(int y=0;y<H;y++)
                {
                    int color=paper;
                    // Leave plain paper around the two-tone paint. Wider and
                    // taller cards extend the corner pixel into the margins.
                    if(index==29&&x>=36&&x<W-36&&y>=20&&y<H-20)
                    {
                        double dx=Math.Max(0,Math.Abs(x+.5-W/2)-W/2+36+22);
                        double dy=Math.Max(0,Math.Abs(y+.5-H/2)-H/2+20+22);
                        double alpha=22.5-Math.Sqrt(dx*dx+dy*dy);
                        color=Mix(paper,Mix(0xC65868,0xFFE2BC,y+.5-edge),alpha);
                    }
                    pixels[y*W+x]=unchecked((int)0xff000000)|color;
                }
            }
            return pixels;
        }

        internal static InkPlan Render(BrushStudy study)
        {
            var packets=new PracticeTrial(study.Index).path;
            var trace=new BenchTrace(Ground(study.Index));
            var pen=new BrushInk(study,W,H,trace,0,study.Color);
            foreach(var point in packets)
            {
                trace.At(point,packets[packets.Count-1].Time);
                if(point.Begin)pen.Begin(point.X*W,point.Y*H,point.Pressure);
                else pen.Line(point.X*W,point.Y*H,point.Pressure);
            }
            return trace.Complete(W,pen.Snapshot());
        }

        internal static BitmapSource Image(int[] pixels)
        {
            var image=BitmapSource.Create(W,H,96,96,PixelFormats.Pbgra32,null,pixels,W*4);
            image.Freeze();
            return image;
        }
    }
}
