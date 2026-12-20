using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    internal sealed class InkRecipe
    {
        internal double Size=20,Density=100,Minimum=5,Hardness=90,Blend=0,Grain=0,Spacing=12,Pressure=1;
        internal int Color=0x425ECE;
        internal BitmapSource Tip,Texture;

        internal InkRecipe Copy()
        {
            var result=(InkRecipe)MemberwiseClone();
            result.Tip=Frozen(Tip);
            result.Texture=Frozen(Texture);
            return result;
        }

        private static BitmapSource Frozen(BitmapSource source)
        {
            if(source==null||source.IsFrozen)return source;
            var copy=source.CloneCurrentValue();
            copy.Freeze();
            return copy;
        }
    }

    // Normalized coordinates and pressure are quantized once, at acquisition.
    // Restoring a recording therefore produces the same dabs as the live canvas.
    internal struct PenPacket
    {
        internal const byte Pattern=0,Mouse=1,Pen=2,Touch=3,NoPressure=4;
        internal const int Limit=32000;
        internal ushort U,V,Force;
        internal byte Device;
        internal bool Begin;
        internal int Time;
        internal double X { get { return U/65535.0; } }
        internal double Y { get { return V/65535.0; } }
        internal double Pressure { get { return Force/65535.0; } }

        private static ushort Encode(double value)
        {
            return (ushort)Math.Round(Math.Max(0,Math.Min(1,value))*65535);
        }

        internal PenPacket(double x,double y,double p,int time,byte device,bool first)
        {
            U=Encode(x);V=Encode(y);Force=Encode(p);Time=time;Device=device;Begin=first;
        }

        internal static List<PenPacket> Preset(int mode)
        {
            var path=BrushPath.Presets[Math.Min(BrushPath.Presets.Length-1,Math.Max(0,mode))];
            var points=new List<PenPacket>();
            path.TraceTimed(2,(x,y,p,first,t)=>
                points.Add(new PenPacket(x/BrushPath.Width,y/BrushPath.Height,p,(int)Math.Round(1540*t),Pattern,first)));
            return points;
        }

        internal static string Save(List<PenPacket> points)
        {
            if(points.Count==0)return "";
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            {
                writer.Write((byte)1);
                foreach(var p in points)
                {
                    writer.Write((byte)(p.Device|(p.Begin?128:0)));
                    writer.Write(p.U);writer.Write(p.V);writer.Write(p.Force);writer.Write(p.Time);
                }
                return Convert.ToBase64String(stream.ToArray());
            }
        }

        internal static List<PenPacket> Read(string data)
        {
            if(String.IsNullOrEmpty(data))return new List<PenPacket>();
            if(data.Length>470000)throw new InvalidDataException("运笔数据过长。");
            byte[] bytes=Convert.FromBase64String(data);
            if(bytes.Length<12||bytes.Length>Limit*11+1||(bytes.Length-1)%11!=0||bytes[0]!=1)
                throw new InvalidDataException("运笔数据格式无效。");
            var list=new List<PenPacket>(bytes.Length/11);
            using(var input=new BinaryReader(new MemoryStream(bytes,1,bytes.Length-1)))
            {
                int last=0;
                while(input.BaseStream.Position<input.BaseStream.Length)
                {
                    byte flags=input.ReadByte();
                    var p=new PenPacket{Begin=(flags&128)!=0,Device=(byte)(flags&127),
                        U=input.ReadUInt16(),V=input.ReadUInt16(),Force=input.ReadUInt16(),Time=input.ReadInt32()};
                    if(p.Device>NoPressure||p.Time<last||p.Time>3600000||
                        (list.Count==0&&(!p.Begin||p.Time!=0))||
                        (list.Count!=0&&!p.Begin&&p.Device!=list[list.Count-1].Device))
                        throw new InvalidDataException("运笔数据的时间或设备无效。");
                    list.Add(p);
                    last=p.Time;
                }
            }
            return list;
        }

        internal static List<PenPacket> ReadOrEmpty(string data)
        {
            try{return Read(data);}
            catch(InvalidDataException){return new List<PenPacket>();}
            catch(FormatException){return new List<PenPacket>();}
        }
    }

    // A local practice surface, independent of the SAI2 file format and renderer.
    internal sealed class StrokeStudio
    {
        internal const int Width=960,Height=416;
        private const int Kernel=256;
        private readonly int w,h;
        private readonly int[] pixels;
        private readonly byte[] coverage;
        private readonly byte[] stamp=new byte[Kernel*Kernel];
        private readonly byte[] grain;
        private readonly double size,minimum,density,curve,spacing,stepRatio,blend,softness,opacityFloor;
        private readonly int pigment;
        private readonly bool shaped,smudge;
        private readonly Point[] bristles;
        private int left,top,right,bottom,pickup;
        private double lastX,lastY,lastP,next;

        private static double Clamp(double v,double min,double max)
        {
            return Double.IsNaN(v)?min:Math.Min(max,Math.Max(min,v));
        }

        private readonly BenchTrace trace;
        internal StrokeStudio(InkRecipe recipe):this(recipe,null) {}
        internal StrokeStudio(InkRecipe recipe,BenchTrace trial)
            :this(recipe,trial,Width,Height,null,trial==null?1:Width/(double)BrushPath.Width,.33,false) {}

        // The temporary card owns just one surface, at the preview's aspect
        // ratio. The editor and recorded gestures retain their native canvas.
        internal StrokeStudio(InkRecipe recipe,BenchTrace trial,int width,int height,int[] ground,
            double scale,double floor,bool dragColor)
        {
            trace=trial;
            w=width;h=height;
            pixels=ground??new int[w*h];
            coverage=new byte[w*h];
            size=Clamp(recipe.Size,1,300)*scale;
            opacityFloor=Clamp(floor,0,1);
            smudge=dragColor;
            minimum=Clamp(recipe.Minimum,0,100)*.01;
            density=Clamp(recipe.Density,0,100)*.01;
            curve=Clamp(recipe.Pressure,.3,3);
            spacing=Clamp(recipe.Spacing,1,200)*.01;
            blend=Clamp(recipe.Blend,0,100)*.01;
            pigment=recipe.Color&0xffffff;
            shaped=recipe.Tip!=null;
            stepRatio=ground!=null&&shaped?spacing:Math.Max(.04,spacing);
            if(shaped&&recipe.Tip.PixelWidth==63&&recipe.Tip.PixelHeight==63)
            {
                // SAI bristle maps encode individual fibre centres in a sparse
                // transposed grid. Resizing this as a stamp loses the fine tips.
                var centers=new List<Point>();
                var gray=new FormatConvertedBitmap(recipe.Tip,PixelFormats.Bgra32,null,0);
                var map=new byte[63*63*4];
                gray.CopyPixels(map,63*4,0);
                for(int i=0;i<63*63;i++)
                    if(map[4*i+1]<128&&map[4*i+3]>=128)
                        centers.Add(new Point((i/63-31)/63.0,(i%63-31)/63.0));
                if(centers.Count>0&&centers.Count<=320)bristles=centers.ToArray();
            }
            softness=1-Clamp(recipe.Hardness,0,100)*.01;
            BuildStamp(Gray(recipe.Tip,true),1-softness);
            if(recipe.Grain>0)
            {
                var texture=Gray(recipe.Texture,false);
                var random=new Random(2917);
                double intensity=Clamp(recipe.Grain,0,100)*.01;
                grain=new byte[Kernel*Kernel];
                for(int i=0;i<grain.Length;i++)
                {
                    double value=texture==null?random.NextDouble():texture[i]/255.0;
                    grain[i]=(byte)Math.Round(255*(1-intensity*(1-value)));
                }
            }
            if(ground==null)Clear();else MarkAll();
        }

        // Accept transparent stamps, black on white masks, and light on dark masks.
        internal static byte[] Gray(BitmapSource source,bool tip)
        {
            if(source==null||source.PixelWidth<1||source.PixelHeight<1)return null;
            var resized=new TransformedBitmap(source,new ScaleTransform(
                (double)Kernel/source.PixelWidth,(double)Kernel/source.PixelHeight));
            var bitmap=new FormatConvertedBitmap(resized,PixelFormats.Bgra32,null,0);
            int w=bitmap.PixelWidth,h=bitmap.PixelHeight;
            var color=new byte[w*h*4];
            bitmap.CopyPixels(color,w*4,0);
            bool alpha=false,black=true;
            int border=0;
            for(int i=0;i<color.Length;i+=4)
            {
                if(color[i+3]<255)alpha=true;
                if((color[i]|color[i+1]|color[i+2])!=0)black=false;
                if(i/4<w||i/4>=(h-1)*w)border+=color[i+1];
            }
            bool invert=tip&&(border>w*255||black);
            var values=new byte[Kernel*Kernel];
            for(int y=0;y<Kernel;y++)
            for(int x=0;x<Kernel;x++)
            {
                int k=4*((y*h/Kernel)*w+x*w/Kernel);
                int gray=(color[k]*29+color[k+1]*150+color[k+2]*77)>>8;
                values[y*Kernel+x]=(byte)(alpha?(tip?color[k+3]:255-color[k+3]):invert?255-gray:gray);
            }
            return values;
        }

        private void BuildStamp(byte[] tip,double hardness)
        {
            for(int y=0;y<Kernel;y++)
            for(int x=0;x<Kernel;x++)
            {
                double u=(x+.5)/128-1,v=(y+.5)/128-1;
                double d=Math.Sqrt(u*u+v*v);
                double fade=Clamp((1-d)/Math.Max(.006,1-hardness),0,1);
                double a=fade*fade*(3-2*fade);
                int i=y*Kernel+x;
                if(tip!=null)a=tip[i]/255.0*(hardness+(1-hardness)*a);
                stamp[i]=(byte)Math.Round(a*255);
            }
        }

        internal void Clear()
        {
            if(trace!=null)Array.Copy(trace.Paper,pixels,pixels.Length);
            else for(int i=0;i<pixels.Length;i++)pixels[i]=0xffffff;
            MarkAll();
        }

        private void MarkAll(){left=0;top=0;right=w-1;bottom=h-1;}

        internal void Flush(WriteableBitmap destination)
        {
            if(right<left)return;
            destination.WritePixels(new Int32Rect(left,top,right-left+1,bottom-top+1),pixels,w*4,top*w+left);
            left=w;top=h;right=bottom=-1;
        }

        internal InkPlan FinishBench() { return trace.Complete(w,pixels); }
        internal BitmapSource Snapshot()
        {
            var result=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,pixels,w*4);
            result.Freeze();
            return result;
        }

        private static int Mix(int from,int to,int alpha)
        {
            unchecked
            {
                int other=256-alpha;
                return ((((from&0xff00ff)*other+(to&0xff00ff)*alpha+0x800080)>>8)&0xff00ff)
                    | ((((from&0xff00)*other+(to&0xff00)*alpha+0x8000)>>8)&0xff00);
            }
        }

        private int Under(double x,double y)
        {
            return pixels[Math.Min(h-1,(int)y)*w+Math.Min(w-1,(int)x)];
        }

        private double Stamp(double cx,double cy,double pressure)
        {
            double p=Math.Pow(pressure,curve);
            double diameter=size*(minimum+(1-minimum)*p);
            double step=bristles!=null&&spacing<=.3?Math.Max(.42,spacing*5.5):
                Math.Max(.45,diameter*stepRatio);
            if(diameter<.025||density==0)return step;
            double r=Math.Max(.4,diameter*.5);
            int x0=Math.Max(0,(int)(cx-r-.5)),x1=Math.Min(w-1,(int)(cx+r+.5));
            int y0=Math.Max(0,(int)(cy-r-.5)),y1=Math.Min(h-1,(int)(cy+r+.5));
            int paint=pigment;
            if(blend>0||smudge)
            {
                pickup=Mix(pickup,Under(cx,cy),82);
                paint=smudge?pickup:Mix(pigment,pickup,(int)(blend*195));
            }
            double opacity=density*Math.Min(1,diameter)*(opacityFloor+(1-opacityFloor)*Math.Sqrt(p));
            if(bristles!=null)
            {
                double radius=.6+.58*p;
                foreach(var point in bristles)
                {
                    double x=cx+point.X*diameter,y=cy+point.Y*diameter;
                    int endX=Math.Min(w-1,(int)(x+radius)),endY=Math.Min(h-1,(int)(y+radius));
                    for(int j=Math.Max(0,(int)(y-radius-1));j<=endY;j++)
                    for(int i=Math.Max(0,(int)(x-radius-1));i<=endX;i++)
                    {
                        double dx=i+.5-x,dy=j+.5-y;
                        double a=Math.Min(1,radius+.48-Math.Sqrt(dx*dx+dy*dy));
                        if(a<=0)continue;
                        if(grain!=null)a*=grain[((j&255)<<8)+(i&255)]/255.0;
                        int value=(int)(255*a*(1-softness*(1-a))*opacity),index=j*w+i;
                        int prior=coverage[index];
                        if(value<=prior)continue;
                        pixels[index]=Mix(pixels[index],paint,256*(value-prior)/(255-prior));
                        if(trace!=null)trace.Mark(index);
                        coverage[index]=(byte)value;
                    }
                }
                left=Math.Min(left,Math.Max(0,x0-2));top=Math.Min(top,Math.Max(0,y0-2));
                right=Math.Max(right,Math.Min(w-1,x1+2));bottom=Math.Max(bottom,Math.Min(h-1,y1+2));
                return step;
            }
            double ratio=128/r;
            for(int y=y0;y<=y1;y++)
            {
                double dy=y+.5-cy;
                int sy=Math.Min(255,Math.Max(0,(int)(128+dy*ratio)))*Kernel;
                int index=y*w+x0;
                for(int x=x0;x<=x1;x++,index++)
                {
                    double dx=x+.5-cx;
                    int sx=Math.Min(255,Math.Max(0,(int)(128+dx*ratio)));
                    double alpha=stamp[sy+sx];
                    if(!shaped)
                    {
                        double d=dx*dx+dy*dy;
                        if(d>(r+.5)*(r+.5))continue;
                        if((softness*r<1.1&&d>(r-1)*(r-1))||r<1.1)
                        {
                            double edge=Math.Min(1,Math.Max(0,r+.5-Math.Sqrt(d)));
                            alpha=255*edge;
                        }
                    }
                    else if(Math.Abs(dx)>r||Math.Abs(dy)>r)continue;
                    if(grain!=null)alpha*=grain[((y&255)<<8)+(x&255)]/255.0;
                    int value=(int)Math.Round(alpha*opacity);
                    int prior=coverage[index];
                    if(value<=prior)continue;
                    // Coverage accumulates within one stroke only. Lifting and
                    // painting a second pass deposits another layer of pigment.
                    pixels[index]=Mix(pixels[index],paint,256*(value-prior)/(255-prior));
                    if(trace!=null)trace.Mark(index);
                    coverage[index]=(byte)value;
                }
            }
            left=Math.Min(left,x0);top=Math.Min(top,y0);
            right=Math.Max(right,x1);bottom=Math.Max(bottom,y1);
            return step;
        }

        internal void Add(PenPacket packet)
        {
            double x=packet.X*w,y=packet.Y*h,p=packet.Pressure;
            if(packet.Begin)
            {
                Array.Clear(coverage,0,coverage.Length);
                pickup=smudge?Under(x,y):pigment;
                next=Stamp(x,y,p);
            }
            else
            {
                double dx=x-lastX,dy=y-lastY;
                double distance=Math.Sqrt(dx*dx+dy*dy);
                // Tablets can report initial contact at zero pressure, then
                // build pressure without moving. Keep that dot in the replay.
                if(distance==0&&p>lastP)next=Stamp(x,y,p);
                while(next<=distance&&distance>0)
                {
                    double t=next/distance;
                    next+=Stamp(lastX+dx*t,lastY+dy*t,lastP+(p-lastP)*t);
                }
                next-=distance;
            }
            lastX=x;lastY=y;lastP=p;
        }
    }
}
