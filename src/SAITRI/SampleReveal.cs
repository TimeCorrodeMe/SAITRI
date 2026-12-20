using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    internal static class SampleReveal
    {
        private sealed class Stroke
        {
            private readonly Point[] points;
            private readonly double[] distance;
            internal readonly double Radius;
            internal double Start;
            internal readonly double Length;

            internal Stroke(double radius,double[] xy)
            {
                Radius=radius;
                var path=new List<Point>{new Point(xy[0],xy[1])};
                for(int j=2;j<xy.Length;j+=6)
                {
                    Point a=path[path.Count-1],b=new Point(xy[j],xy[j+1]);
                    Point c=new Point(xy[j+2],xy[j+3]),d=new Point(xy[j+4],xy[j+5]);
                    double hull=(b-a).Length+(c-b).Length+(d-c).Length;
                    int count=Math.Max(8,(int)Math.Ceiling(hull/7));
                    for(int i=1;i<=count;i++)
                    {
                        double t=(double)i/count,u=1-t;
                        path.Add(new Point(u*u*u*a.X+3*u*u*t*b.X+3*u*t*t*c.X+t*t*t*d.X,
                                           u*u*u*a.Y+3*u*u*t*b.Y+3*u*t*t*c.Y+t*t*t*d.Y));
                    }
                }
                points=path.ToArray();
                distance=new double[points.Length];
                for(int i=1;i<points.Length;i++)distance[i]=distance[i-1]+(points[i]-points[i-1]).Length;
                Length=distance[distance.Length-1];
            }

            private int Segment(double s)
            {
                int i=Array.BinarySearch(distance,s);
                return Math.Max(1,Math.Min(points.Length-1,i<0?~i:i));
            }

            private Point Position(double s,int i)
            {
                return points[i-1]+(points[i]-points[i-1])*((s-distance[i-1])/(distance[i]-distance[i-1]));
            }

            internal Point Position(double s){return Position(s,Segment(s));}

            internal double FirstContact(Point pixel,double radius)
            {
                double best=Double.MaxValue;
                for(int segment=1;segment<points.Length;segment++)
                {
                    if(distance[segment-1]>=best)break;
                    Vector direction=points[segment]-points[segment-1];
                    Vector offset=pixel-points[segment-1];
                    double length=distance[segment]-distance[segment-1];
                    double center=Vector.Multiply(direction,offset)/length;
                    double normal=Math.Max(0,offset.LengthSquared-center*center);
                    double projection=Math.Max(0,Math.Min(length,center));
                    double gap=Math.Sqrt(normal+(projection-center)*(projection-center));
                    double contact=Math.Max(0,center-Math.Sqrt(Math.Max(0,radius*radius-normal)));
                    if(gap>radius+2)continue;
                    double candidate=gap>radius?projection+2*(gap-radius):contact;
                    if(segment==1&&candidate==0)candidate=offset.Length*.38;
                    best=Math.Min(best,distance[segment-1]+candidate);
                }
                if(best==Double.MaxValue)Project(pixel.X,pixel.Y,out best);
                return best;
            }

            internal double Project(double x,double y,out double along)
            {
                double best=Double.MaxValue;
                along=0;
                for(int segment=1;segment<points.Length;segment++)
                {
                    var origin=points[segment-1];
                    double dx=points[segment].X-origin.X,dy=points[segment].Y-origin.Y;
                    double rx=x-origin.X,ry=y-origin.Y;
                    double factor=Math.Max(0,Math.Min(1,(rx*dx+ry*dy)/(dx*dx+dy*dy)));
                    rx-=factor*dx;
                    ry-=factor*dy;
                    double square=rx*rx+ry*ry;
                    if(square>=best)continue;
                    best=square;
                    along=distance[segment-1]+factor*(distance[segment]-distance[segment-1]);
                }
                return best/(Radius*Radius);
            }
        }

        private static readonly List<Stroke>[] paths=new List<Stroke>[10];
        private static readonly double[] lengths=new double[10];
        private static readonly Point[] pearls, stars;

        private static void Add(int brush,double radius,params double[] coordinates)
        {
            var penDown=new Stroke(radius,coordinates);
            penDown.Start=lengths[brush];
            paths[brush].Add(penDown);
            lengths[brush]+=penDown.Length;
        }

        static SampleReveal()
        {
            for(int i=0;i<paths.Length;i++)paths[i]=new List<Stroke>();
            // Each Add is a separate pen-down. Radius includes the measured
            // brush half-width and a small allowance for the mouse segments.
            Add(0,13,74,216,137,206,178,42,316,70,454,96,353,234,483,216);
            Add(0,7.5,87,233,165,183,220,34,340,84,423,118,388,214,462,224);
            Add(0,8.5,125,240,212,206,232,78,309,116,381,151,304,218,414,246);
            Add(0,6.5,198,220,257,177,268,94,314,144,334,166,313,228,376,252);
            for(int i=0;i<8;i++)Add(0,4.5,176+i*10,108-i*6,178+i*10,122-i*5,184+i*10,129-i*5,187+i*10,142-i*5);
            Add(1,9,59,234,150,211,160,46,301,60,443,74,329,261,504,217);
            Add(1,7,90,243,181,239,221,60,314,100,384,130,318,228,448,246);
            Add(1,6,181,236,289,192,298,72,332,149,343,178,306,217,377,260);
            Add(2,22,104,169,170,117,263,88,344,72);
            Add(2,22,132,199,198,145,321,107,402,95);
            Add(2,22,179,222,235,174,337,137,448,125);
            Add(2,22,239,245,300,206,370,178,426,160);
            Add(3,41,106,184,190,134,305,78,344,84,382,90,147,223,200,228,247,229,376,141,454,139);
            Add(4,29,69,235,125,232,187,59,309,86,425,109,324,251,487,180);
            Add(4,29,111,256,193,230,216,102,300,126,345,144,304,212,416,249);
            // Uncover the centre seam before the passes on either side.
            Add(6,7,301,84,286,145,271,184,258,239);
            Add(6,23,276,227,283,185,304,153,312,109);
            Add(6,29,292,100,271,139,252,196,250,222);
            Add(7,14.5,56,218,161,218,177,36,300,76,394,107,332,267,508,201);
            Add(7,14.5,100,246,214,233,208,74,312,106,374,125,297,225,452,246);
            Add(7,14.5,147,247,260,217,255,86,307,148,331,177,306,228,362,258);
            Add(8,39,69,193,173,168,257,52,386,81,448,93,222,169,159,232,149,269,346,167,489,159);
            Add(8,39,259,251,355,196,393,210,462,199);
            Add(9,13.5,58,105,111,125,145,261,280,211,370,181,366,55,502,109);
            var arc=paths[9][0];
            var beads=new List<Point>();
            const double spacing=24*.86;
            // Per-dab offsets measured from the exported SAI2 chain. Mouse
            // coordinates round differently along the arc at desktop scale.
            double[] correction={
                -1.5,-.4, -1.4,-1.8, -1.5,-1.7, -1.6,-1.4, -.5,-1.2, -2.3,-.3,
                -1.4,-1.2, -1.9,-1.4, -2.6,-.6, -2.3,-1.4, -2.5,-1.4, -.8,-2.9,
                -1,-2.9, -.7,-1.8, -1.8,-1.6, -2.8,-1.9, -2.1,-2.3, -1.6,-2.7,
                -1,-.6, -2.6,-1.2, -1.7,-1.5, -.8,-2.2, -2.1,-1.1, -.5,-1.8,
                -.8,-1.3, -.8,-1.1
            };
            for(int i=0;i<correction.Length/2;i++)
                beads.Add(arc.Position(i*spacing)+new Vector(correction[2*i],correction[2*i+1]));
            pearls=beads.ToArray();
            stars=new[]{new Point(123,186),new Point(238,111),new Point(334,205),new Point(442,123)};
        }

        private const int Width=560,Height=320;
        private static readonly double[] softness={.016,.014,.016,.013,.022,.131,.081,.016,.031,.033,.073};

        private struct Touch
        {
            internal double First,Second,Weight;
        }

        private static Touch Stamp(int brush,Point position)
        {
            var centers=brush==9?pearls:stars;
            int closest=0;
            double distance=Double.MaxValue;
            for(int index=0;index<centers.Length;index++)
            {
                double current=(centers[index]-position).Length;
                if(current>=distance)continue;
                distance=current;
                closest=index;
            }
            double spread=brush==9?1.32:1.15;
            double advance=Math.Pow(Math.Min(1,distance/(brush==9?11:38)),.73)*spread;
            double time=(closest+advance)/(centers.Length-1+spread);
            return new Touch{First=time,Second=time,Weight=1};
        }

        private static Touch Project(int brush,Point position)
        {
            if(brush>=9)return Stamp(brush,position);
            if(brush==5)
            {
                double across=Math.Max(0,Math.Min(1,(position.X-48)/460));
                double vertical=(position.Y-153+30*Math.Sin(Math.PI*across))/90;
                double offset=.047*vertical*vertical;
                return new Touch{First=.43*across+offset,Second=.89-.43*across+offset,
                    Weight=.54-.23*Math.Tanh(vertical*1.6)};
            }
            if(brush==3)
            {
                var sweep=paths[brush][0];
                double contact=sweep.FirstContact(position,35);
                double at=contact/(sweep.Length+6);
                return new Touch{First=at,Second=at,Weight=1};
            }
            double nearest=Double.MaxValue,runnerUp=Double.MaxValue;
            double primary=0,secondary=0;
            foreach(var path in paths[brush])
            {
                double along;
                double distance=path.Project(position.X,position.Y,out along);
                if(distance>=runnerUp)continue;
                double reach=Math.Sqrt(distance)*path.Radius;
                double front=brush==4?.14:brush==8?.24:.76;
                double travel=along+front*reach;
                if(along==0)travel+=reach*.4;
                if(brush==2)travel=path.FirstContact(position,17);
                double at=(path.Start+travel)/lengths[brush];
                if(distance<nearest)
                {
                    runnerUp=nearest;
                    secondary=primary;
                    nearest=distance;
                    primary=at;
                }
                else {runnerUp=distance;secondary=at;}
            }
            double sharpness=brush==6?1.4:brush==8?4:6;
            double weight=runnerUp-nearest>5?1:1/(1+Math.Exp((nearest-runnerUp)*sharpness));
            if(weight>.997){weight=1;secondary=primary;}
            return new Touch{First=primary,Second=secondary,Weight=weight};
        }

        private static int[] Sample(BitmapSource source,int brush)
        {
            int[] pixels=new int[Width*Height];
            source.CopyPixels(new Int32Rect(brush%3*Width,brush/3*Height,Width,Height),pixels,Width*4,0);
            return pixels;
        }

        private static int Bin(double time)
        {
            return (int)Math.Round(4095*Math.Min(1,Math.Max(0,time)));
        }

        private static void Bake(int brush,int[] paper,int[] ink,string file)
        {
            var touches=new Touch[ink.Length];
            var amounts=new double[4096];
            double total=0;
            for(int index=0;index<ink.Length;index++)
            {
                if(ink[index]==paper[index])continue;
                var visit=Project(brush,new Point(index%Width+.5,index/Width+.5));
                touches[index]=visit;
                double contrast=0;
                for(int shift=0;shift<24;shift+=8)
                    contrast+=Math.Abs(((ink[index]>>shift)&255)-((paper[index]>>shift)&255));
                double mass=Math.Sqrt(contrast);
                amounts[Bin(visit.First)]+=mass*visit.Weight;
                amounts[Bin(visit.Second)]+=mass*(1-visit.Weight);
                total+=mass;
            }
            if(total<=0)throw new InvalidDataException("Empty trial "+brush);
            double accumulated=0,feather=softness[brush];
            double balance=brush==9?0:brush==10?.60:brush==5?.56:.50;
            var clock=new int[amounts.Length];
            for(int bin=0;bin<clock.Length;bin++)
            {
                double coverage=(accumulated+.5*amounts[bin])/total;
                double fraction=bin/4095.0;
                double speed=fraction+Math.Sin(2*Math.PI*fraction)*.022;
                double timing=speed*(1-balance)+coverage*balance;
                double margin=feather;
                if(brush==5){timing=(timing-.034)/.90;margin*=.60;}
                if(brush==6||brush==10)margin*=.68;
                clock[bin]=Bin(Math.Max(margin,Math.Min(1-margin,margin+(1-2*margin)*timing)));
                accumulated+=amounts[bin];
            }
            var map=new int[ink.Length];
            for(int index=0;index<map.Length;index++)
            {
                var touch=touches[index];
                if(touch.Weight==0)continue;
                map[index]=clock[Bin(touch.First)]|(clock[Bin(touch.Second)]<<12)|
                    ((int)Math.Round(255*touch.Weight)<<24);
            }
            var raw=new byte[map.Length*4];
            Buffer.BlockCopy(map,0,raw,0,raw.Length);
            using(var output=File.Create(file))
            using(var deflate=new DeflateStream(output,CompressionMode.Compress))
            using(var writer=new BinaryWriter(deflate))
            {
                writer.Write(feather);
                writer.Write(raw);
            }
        }

        private static BitmapSource Read(string file)
        {
            var frame=BitmapFrame.Create(new Uri(file),BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            return new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);
        }

        [STAThread]
        private static void Main(string[] args)
        {
            var trials=Read(Path.Combine(args[0],"trials.png"));
            var background=Read(Path.Combine(args[0],"empty-chart.png"));
            for(int brush=0;brush<softness.Length;brush++)
                Bake(brush,Sample(background,brush),Sample(trials,brush),Path.Combine(args[1],brush+".ink"));
        }
    }
}
