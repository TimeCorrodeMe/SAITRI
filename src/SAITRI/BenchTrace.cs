using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace AtriKeys
{
    // Record first contact and a second application in the rasterizer itself.
    // A nearest-curve reveal paints overlapping folds in the wrong order.
    internal sealed class BenchTrace
    {
        internal readonly int[] Paper;
        private readonly int[] visits;
        private int moment,strokeStart;

        internal BenchTrace(int[] paper)
        {
            Paper=paper;
            visits=new int[paper.Length];
        }
        internal void At(PenPacket packet,int duration)
        {
            moment=60+(int)(3975L*packet.Time/duration);
            if(packet.Begin)strokeStart=moment;
        }
        internal void Mark(int i)
        {
            int old=visits[i];
            if(old==0)visits[i]=unchecked((int)0xff000000)|moment;
            else if((old&4095)<strokeStart&&((old>>12)&4095)<strokeStart)
                visits[i]=unchecked((int)0xaa000000)|(moment<<12)|(old&4095);
        }
        internal InkPlan Complete(int width,int[] ink)
        {
            for(int i=0;i<ink.Length;i++)
            {
                ink[i]|=unchecked((int)0xff000000);
                if(ink[i]==Paper[i])visits[i]=0;
            }
            return new InkPlan(width,Paper,ink,visits,.015);
        }
    }

    // Every participant gets the same immutable drawing inputs. The selected
    // paper is painted before the brush, so even a blur can work at the edge.
    internal sealed class BenchScene
    {
        internal readonly int Size,Color,Duration;
        private readonly List<PenPacket> packets;
        private readonly Lazy<int[]> standard,large;
        private readonly int paper;
        private readonly string scene;
        private readonly bool original;

        internal static int DefaultInk(string scene)
        {
            return scene=="肤色"?0xf3b5a2:scene=="衣褶"?0x647caa:
                scene=="发束"?0x246a87:scene=="眼线"?0x492e46:0x27374e;
        }

        internal BenchScene(BrushPath preset,string data,int size,double response,int color,int ground)
        {
            Size=size;Color=color;paper=ground;
            scene=preset==null?"":preset.Name;
            original=data==null&&(scene=="衣褶"||scene=="肤色")&&size==0&&response==1&&
                ground==-1&&color==DefaultInk(scene);
            if(data!=null)packets=PenPacket.Read(data);
            else
            {
                packets=new List<PenPacket>();
                preset.TraceTimed(1.7,(x,y,p,first,t)=>packets.Add(new PenPacket(
                    x/BrushPath.Width,y/BrushPath.Height,p,(int)Math.Round(1540*t),PenPacket.Pattern,first)));
            }
            Duration=Math.Max(1,packets[packets.Count-1].Time);
            if(response!=1)
            {
                for(int i=0;i<packets.Count;i++)
                {
                    var point=packets[i];
                    point.Force=(ushort)Math.Round(Math.Pow(point.Pressure,response)*65535);
                    packets[i]=point;
                }
            }
            standard=new Lazy<int[]>(()=>Ground(BrushPath.Width,BrushPath.Height));
            large=new Lazy<int[]>(()=>Ground(StrokeStudio.Width,StrokeStudio.Height));
        }

        internal InkPlan Measured(SaiProfile profile,SaiTool tool,BrushStudy study)
        {
            if(!original)return null;
            int index=tool!=null?MeasuredBrush.Match(profile,tool):study==null?-1:study.Index;
            return BenchMeasured.Find(scene,index);
        }

        internal InkPlan Render(SaiProfile profile,SaiTool tool,BrushStudy study,CancellationToken token)
        {
            bool measured;
            return Resolve(profile,tool,study,token,out measured);
        }

        internal InkPlan Resolve(SaiProfile profile,SaiTool tool,BrushStudy study,CancellationToken token,out bool measured)
        {
            token.ThrowIfCancellationRequested();
            var reference=Measured(profile,tool,study);
            measured=reference!=null;
            if(measured)return reference;
            if(study==null)
            {
                // A user can resize a measured brush without changing its
                // material. Reuse its local model, never the measured image.
                for(int i=0;i<MeasuredBrush.Recipes.Length;i++)
                    if(MeasuredBrush.Recipes[i].Matches(profile,tool,true)){study=BrushStudy.All[i];break;}
            }
            token.ThrowIfCancellationRequested();
            if(study!=null||tool.Kind=="blur")
            {
                var trace=new BenchTrace(standard.Value);
                double diameter=Size==0&&tool!=null?tool.Size:Size;
                var pen=new BrushInk(study,BrushPath.Width,BrushPath.Height,trace,diameter,Color,tool);
                foreach(var sample in packets)
                {
                    token.ThrowIfCancellationRequested();
                    trace.At(sample,Duration);
                    double x=sample.X*pen.W,y=sample.Y*pen.H;
                    if(sample.Begin)pen.Begin(x,y,sample.Pressure);
                    else pen.Line(x,y,sample.Pressure);
                }
                return trace.Complete(pen.W,pen.Snapshot());
            }
            var recipe=LabStorage.FromSai(profile,tool,null);
            recipe.Color=Color;
            if(Size>0)recipe.Size=Size;
            var visits=new BenchTrace(large.Value);
            var brush=new StrokeStudio(recipe,visits);
            foreach(var sample in packets)
            {
                token.ThrowIfCancellationRequested();
                visits.At(sample,Duration);
                brush.Add(sample);
            }
            return brush.FinishBench();
        }

        private int[] Ground(int width,int height)
        {
            int[] pixels=new int[width*height];
            using(var bitmap=new Bitmap(width,height,PixelFormat.Format32bppArgb))
            {
                using(var g=Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.ScaleTransform(width/(float)BrushPath.Width,height/(float)BrushPath.Height);
                    g.Clear(Rgb(paper>=0?paper:0xfafafb));
                    if(paper<0)DrawScene(g);
                }
                var bits=bitmap.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                Marshal.Copy(bits.Scan0,pixels,0,pixels.Length);
                bitmap.UnlockBits(bits);
            }
            return pixels;
        }

        private static System.Drawing.Color Rgb(int rgb)
        {
            return System.Drawing.Color.FromArgb(unchecked((int)0xff000000)|rgb);
        }

        private void DrawScene(Graphics g)
        {
            if(scene=="肤色")
            {
                using(var sample=new GraphicsPath())
                using(var edge=new GraphicsPath())
                using(var skin=new SolidBrush(Rgb(0xffdfc8)))
                using(var wash=new LinearGradientBrush(new Point(0,0),new Point(0,188),Rgb(0xca707d),Rgb(0xe99388)))
                {
                    sample.AddArc(30,18,40,40,180,90);
                    sample.AddArc(470,18,40,40,270,90);
                    sample.AddArc(470,176,40,40,0,90);
                    sample.AddArc(30,176,40,40,90,90);
                    sample.CloseFigure();
                    g.FillPath(skin,sample);
                    g.SetClip(sample);
                    edge.AddBezier(17,137,151,-35,332,269,523,76);
                    edge.AddLine(523,76,523,0);
                    edge.AddLine(523,0,17,0);
                    g.FillPath(wash,edge);
                    g.ResetClip();
                }
            }
            if(scene=="衣褶")
            {
                g.Clear(Rgb(0xf0f2fa));
                using(var cloth=new GraphicsPath())
                using(var shade=new LinearGradientBrush(new Point(0,60),new Point(0,205),Rgb(0xc4cee9),Rgb(0xe8ebf8)))
                {
                    cloth.AddBezier(94,51,173,153,199,222,278,105);
                    cloth.AddBezier(278,105,218,246,150,207,94,51);
                    cloth.StartFigure();
                    cloth.AddBezier(157,54,242,109,243,159,384,51);
                    cloth.AddBezier(384,51,249,196,231,125,157,54);
                    cloth.StartFigure();
                    cloth.AddBezier(316,131,373,110,398,158,461,92);
                    cloth.AddBezier(461,92,412,180,384,137,316,131);
                    g.FillPath(shade,cloth);
                }
            }
            if(scene=="发束")
            {
                using(var hair=new GraphicsPath())
                using(var wash=new LinearGradientBrush(new Point(80,155),new Point(122,40),Rgb(0xadc8df),Rgb(0xecf3fc)))
                {
                    hair.AddBezier(53,141,182,-89,310,223,487,115);
                    hair.AddBezier(487,115,297,270,204,25,74,177);
                    g.FillPath(wash,hair);
                }
            }
            if(scene=="眼线")
            {
                g.Clear(Rgb(0xffede6));
                using(var lid=new GraphicsPath())
                using(var iris=new LinearGradientBrush(new Point(0,90),new Point(0,201),Rgb(0x393455),Rgb(0x64cfcf)))
                using(var pupil=new SolidBrush(Rgb(0x333852)))
                {
                    lid.AddBezier(58,181,176,53,324,76,456,160);
                    lid.AddBezier(456,160,349,213,206,227,58,181);
                    g.FillPath(Brushes.White,lid);
                    g.SetClip(lid);
                    g.FillEllipse(iris,191,47,148,148);
                    g.FillEllipse(pupil,234,82,62,77);
                    g.FillEllipse(Brushes.White,207,113,30,17);
                    g.FillEllipse(Brushes.White,315,149,8,8);
                    g.ResetClip();
                }
            }
        }
    }
}
