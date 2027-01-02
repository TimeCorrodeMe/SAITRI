using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    internal sealed class OrbitSample
    {
        internal BitmapSource Mask;
        internal string Source;
        private BitmapSource paper;
        private static readonly SemaphoreSlim Workers=new SemaphoreSlim(3,3);

        // Cache only the current working set. Rebinding the same named preset
        // after a refresh always uses its new object and therefore a new mask.
        internal sealed class Cache
        {
            private readonly Dictionary<object,Task<OrbitSample>> items=new Dictionary<object,Task<OrbitSample>>();
            private readonly Queue<object> queue=new Queue<object>();
            private int since;

            internal Task<OrbitSample> Get(OrbitCatalog library,OrbitBrush brush,CancellationToken token)
            {
                if(unchecked(Environment.TickCount-since)>8000||items.Count==0)
                {
                    items.Clear();queue.Clear();since=Environment.TickCount;
                }
                if(brush.Eraser)return Task.FromResult(new OrbitSample{Source="橡皮擦工具"});
                object key=brush.Identity;
                Task<OrbitSample> pending;
                if(items.TryGetValue(key,out pending)&&pending.Status==TaskStatus.RanToCompletion)return pending;
                if(!items.ContainsKey(key))queue.Enqueue(key);
                while(queue.Count>32)items.Remove(queue.Dequeue());
                return items[key]=Load(library,brush,token);
            }
        }

        private static async Task<OrbitSample> Load(OrbitCatalog catalog,OrbitBrush brush,CancellationToken stop)
        {
            await Workers.WaitAsync(stop).ConfigureAwait(false);
            try
            {
                return await Task.Run(delegate{
                    stop.ThrowIfCancellationRequested();
                    var result=new OrbitSample();
                    try
                    {
                        var image=brush.Example!=null?result.Bundled(brush.Example):
                            brush.Sai==null?result.Ps(catalog.Photoshop,brush.Ps):result.Sai(catalog.Profile,brush.Sai);
                        stop.ThrowIfCancellationRequested();
                        result.Mask=Silhouette(image,result.paper);
                        result.paper=null;
                    }
                    catch(Exception ex){if(!LabStorage.Recoverable(ex))throw;}
                    if(result.Mask==null)result.Source="暂无笔迹";
                    return result;
                }).ConfigureAwait(false);
            }
            finally{Workers.Release();}
        }

        private BitmapSource Sai(SaiProfile profile,SaiTool pen)
        {
            SwatchState state;
            var sample=UserSwatch.ReadSized(profile,pen,360,out state);
            if(sample!=null&&(state==SwatchState.Current||state==SwatchState.PanelCurrent))
            {
                Source=state==SwatchState.Current?"个人实测":"面板预览";
                return sample;
            }
            int match=MeasuredBrush.Match(profile,pen);
            if(match>=0)
            {
                return Bundled(BrushStudy.All[match]);
            }
            Source="参数模拟";
            return ParametricStroke.Render(profile,pen);
        }

        private BitmapSource Bundled(BrushStudy study)
        {
            Source=study.HasPathTrial?"内置实测":"本地模拟";
            if(study.Paper!=null)paper=study.Paper.Value;
            return study.Sample;
        }

        private BitmapSource Ps(PsOrbit library,PsPreset pen)
        {
            string path=PsBridge.PreviewPath(pen);
            if(File.Exists(path))
            {
                try {Source="PS 实测";return UserSwatch.Decode(path,360,false);}
                catch(Exception ex){if(!UserSwatch.ImageError(ex))throw;}
            }
            Source="参数模拟";
            PsCatalog.Tip mask;
            BitmapSource tip=null;
            if(!String.IsNullOrEmpty(pen.SampleId)&&library.Tips.TryGetValue(pen.SampleId,out mask))
            {
                try{tip=mask.Read();if(tip!=null)Source="笔尖模拟";}
                catch(Exception ex){if(!UserSwatch.ImageError(ex))throw;}
            }
            // Use the same pressure engine as the live gallery card. Clamp
            // the display diameter so very wide tips still show their edge.
            var model=new PsPreset{Tool=pen.Tool,Size=Math.Max(9,Math.Min(82,pen.Size>0?pen.Size:32)),
                Angle=pen.Angle,Hardness=pen.Hardness,Roundness=pen.Roundness};
            var ink=new CardInk(null,null,null,model,new InkRecipe{Tip=tip},320,116);
            for(int i=0;i<=54;i++)
            {
                double t=i/54.0;
                ink.Add(.09+.82*t,.54+.215*Math.Cos(2.4*Math.PI*t+.33)-.10*t,
                    Math.Max(.05,Math.Pow(Math.Sin(Math.PI*t),.75)),i==0);
            }
            return ink.Flush();
        }

        private static double Feather(int index,int length,int margin)
        {
            int d=Math.Min(index,length-index-1);
            if(d>=margin||margin<2)return 1;
            double t=d/(double)margin;
            return t*t*(3-2*t);
        }

        // Subtract the paper, including dark paper used for white ink. The
        // full colour sample and its provenance remain untouched in the gallery.
        internal static BitmapSource Silhouette(BitmapSource source,BitmapSource backdrop)
        {
            if(source==null)return null;
            var image=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
            int w=image.PixelWidth,h=image.PixelHeight,x0=w,x1=-1,y0=h,y1=-1;
            var data=new byte[w*h*4];
            image.CopyPixels(data,w*4,0);
            var ground=new byte[]{data[0],data[1],data[2],data[3]};
            if(backdrop!=null&&backdrop.PixelWidth==w&&backdrop.PixelHeight==h)
            {
                ground=new byte[data.Length];
                new FormatConvertedBitmap(backdrop,PixelFormats.Bgra32,null,0).CopyPixels(ground,w*4,0);
            }
            int peak=0;
            long weight=0;
            for(int i=0;i<data.Length;i+=4)
            {
                int b=ground.Length==4?0:i;
                int d=Math.Max(Math.Abs(data[i]-ground[b]),Math.Max(Math.Abs(data[i+1]-ground[b+1]),Math.Abs(data[i+2]-ground[b+2])));
                d=Math.Max(Math.Abs(data[i+3]-ground[b+3]),d*data[i+3]/255);
                peak=Math.Max(peak,d);
                data[i]=data[i+1]=data[i+2]=255;
                data[i+3]=(byte)d;
                if(d<3)continue;
                weight+=d;
                int x=(i/4)%w,y=(i/4)/w;
                x0=Math.Min(x0,x);x1=Math.Max(x1,x);y0=Math.Min(y0,y);y1=Math.Max(y1,y);
            }
            if(x1<x0)return null;
            // Thin lashes and low-opacity airbrush marks need a larger value
            // range at icon size. Preserve the relative falloff of each dab.
            var ramp=new byte[256];
            for(int k=0;k<256;k++)ramp[k]=(byte)Math.Min(255,264*Math.Pow(k/(double)peak,.71));
            // Soften only the outer crop of samples that touch the edge of
            // their paper. This keeps diffuse tips round at small icon sizes.
            int width=x1-x0+1,height=y1-y0+1;
            int marginX=Math.Min(width/5,height/3),marginY=height/5;
            for(int y=y0;y<=y1;y++)
            {
                int i=(y*w+x0)*4+3;
                double vertical=peak<36?Feather(y-y0,height,marginY):Feather(y,h,h/12);
                double dy=(2.0*(y-y0)+1)/height-1;
                for(int x=x0;x<=x1;x++,i+=4)
                {
                    double edge=peak<36?Feather(x-x0,width,marginX):Feather(x,w,w/12);
                    if(peak<36)
                    {
                        double dx=(2.0*(x-x0)+1)/width-1;
                        edge*=Math.Max(0,Math.Min(1,1.3-1.3*(dx*dx+dy*dy)));
                    }
                    data[i]=(byte)Math.Round(ramp[data[i]]*vertical*edge);
                }
            }
            // A thread of ink can be narrower than a fifth of a display
            // pixel. Use neighbouring coverage only for sparse line work.
            // Airbrush gradients and solid silhouettes retain their opacity.
            if(weight<.045*peak*width*height&&width>120&&height>10)
            {
                var expanded=(byte[])data.Clone();
                for(int y=Math.Max(1,y0);y<=Math.Min(h-2,y1);y++)
                for(int x=Math.Max(1,x0);x<=Math.Min(w-2,x1);x++)
                {
                    int i=(y*w+x)*4+3;
                    int nearby=Math.Max(Math.Max(data[i-4],data[i+4]),Math.Max(data[i-w*4],data[i+w*4]));
                    expanded[i]=(byte)Math.Min(255,Math.Max(data[i]*1.45,nearby*1.11));
                }
                data=expanded;
            }
            var mask=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,data,w*4);
            var trim=new CroppedBitmap(mask,new Int32Rect(x0,y0,x1-x0+1,y1-y0+1));
            double reduction=Math.Min(1,Math.Min(224.0/trim.PixelWidth,86.0/trim.PixelHeight));
            BitmapSource result=reduction==1?(BitmapSource)trim:new TransformedBitmap(trim,new ScaleTransform(reduction,reduction));
            result.Freeze();return result;
        }
    }
}
