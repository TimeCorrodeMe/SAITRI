using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    internal sealed class SwatchImage : Image
    {
        private static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
            "Progress", typeof(double), typeof(SwatchImage),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
        private InkMotion motion;
        private bool analyzed;
        private ScrollViewer viewport;
        private readonly InkClock clock;
        private SwatchState sourceKind;
        internal PersonalTrial Trial { get; private set; }
        internal Brush Paper { get { return Trial==null?Brushes.White:Trial.Ground; } }
        internal bool PendingReplay { get; private set; }
        // The animation keeps its small, route-bound bitmap. A larger still
        // replaces only its final draw, never the WPF layout or replay clock.
        internal Func<BitmapSource> ReadDetail;
        internal BitmapSource Detail;

        internal void DisplayDetail(BitmapSource bitmap)
        {
            if(Detail==bitmap)return;
            Detail=bitmap;
            InvalidateVisual();
        }

        internal SwatchImage()
        {
            clock=new InkClock(this,ProgressProperty);
            Stretch=Stretch.Uniform;
            IsHitTestVisible=false;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
            IsVisibleChanged+=delegate { if(!IsVisible){ResetPlayback();DisplayDetail(null);} };
            Unloaded+=delegate { ResetPlayback();DisplayDetail(null); };
        }

        private void ResetPlayback()
        {
            if(viewport!=null)viewport.ScrollChanged-=ViewportChanged;
            viewport=null;
            PendingReplay=false;
            clock.Stop();
            motion=null;
            analyzed=false;
        }

        private void ViewportChanged(object sender,ScrollChangedEventArgs e)
        {
            if(!InkClock.InView(this,viewport))ResetPlayback();
        }

        internal void SetSample(BitmapSource bitmap,SwatchState state)
        {
            bool requested=PendingReplay;
            ResetPlayback();
            ReadDetail=null;
            DisplayDetail(null);
            Source=bitmap;
            sourceKind=state;
            Trial=state==SwatchState.Current?PersonalTrial.For(bitmap):null;
            if(requested)Replay();
            else if(IsVisible&&bitmap!=null)clock.WhenInView(this,Replay);
        }

        internal void Replay() { PlayAfter(0); }

        internal void PlayAfter(int delay)
        {
            if(!IsVisible)return;
            // Watch cards with a pending replay or a live buffer. Release both
            // on scroll-out, keeping the original sample for a return.
            if(viewport==null)
            {
                var scroll=InkClock.Viewport(this);
                if(!InkClock.InView(this,scroll))return;
                viewport=scroll;
                if(viewport!=null)viewport.ScrollChanged+=ViewportChanged;
            }
            if(Source==null){PendingReplay=true;return;}
            clock.Play(Trial!=null?1540:SampleRoute.Duration((BitmapSource)Source),delay);
        }

        private static InkMotion PanelMotion(BitmapSource bitmap,bool panel)
        {
            int width=bitmap.PixelWidth,height=bitmap.PixelHeight;
            if(width<32||height<8||width*height>512000)return null;
            var colors=InkPlan.Pixels(bitmap);
            var pixels=(int[])colors.Clone();
            // A crop can start midway through a tile. Measure the next full
            // run and confirm the alternation before inferring a checkerboard.
            int first=pixels[0],edge=1;
            while(edge<width&&pixels[edge]==first)edge++;
            int second=edge<width?pixels[edge]:first,tile=0;
            while(edge+tile<width&&pixels[edge+tile]==second)tile++;
            bool checker=tile>=4&&edge<=tile&&edge+tile*2<width&&
                pixels[edge+tile]==first&&pixels[edge+tile*2]==second;
            int left=width,right=-1;
            var weights=new double[width];
            var centers=new double[width];
            double total=0;
            for(int row=0;row<height;row++)
            {
                int offset=row*width;
                int leading=pixels[offset],trailing=pixels[offset+width-1];
                bool tiles=checker&&(leading==first||leading==second);
                for(int col=0;col<width;col++)
                {
                    int paper=col<=(width-1)/2?leading:trailing;
                    if(tiles)paper=((col+tile-edge)/tile)%2==0?leading:(leading==first?second:first);
                    if(!panel)paper=-1;
                    if(pixels[offset+col]!=paper)
                    {
                        int ink=pixels[offset+col];
                        double strength=Math.Sqrt(Math.Abs((ink&255)-(paper&255))+
                            Math.Abs(((ink>>8)&255)-((paper>>8)&255))+Math.Abs(((ink>>16)&255)-((paper>>16)&255)));
                        centers[col]+=row*strength;
                        weights[col]+=strength;
                        total+=strength;
                        left=Math.Min(left,col);
                        right=Math.Max(right,col);
                        pixels[offset+col]=paper;
                    }
                }
            }
            if(right<left||total==0)return null;
            var visits=new int[pixels.Length];
            double sum=0;
            double feather=panel?.054:.028;
            for(int col=left;col<=right;col++)
            {
                if(weights[col]<=0)continue;
                double center=centers[col]/weights[col];
                double travel=(double)(col-left)/Math.Max(1,right-left);
                double covered=(sum+weights[col]*.5)/total;
                double timing=.62*travel+.38*covered+.023*Math.Sin(2*Math.PI*travel);
                sum+=weights[col];
                for(int row=0;row<height;row++)
                {
                    int index=row*width+col;
                    if(colors[index]==pixels[index])continue;
                    double distance=Math.Abs(row-center)/Math.Max(1,right-left);
                    double phase=(timing+Math.Min(.12,distance*.7))*.95;
                    int moment=(int)Math.Round(4095*(feather+(1-2*feather)*Math.Min(1,phase)));
                    visits[index]=moment|unchecked((int)0xff000000);
                }
            }
            return new InkMotion(new InkPlan(width,pixels,colors,visits,feather));
        }

        protected override void OnRender(DrawingContext context)
        {
            double progress=(double)GetValue(ProgressProperty);
            if(progress>=1&&Detail!=null){context.DrawImage(Detail,new Rect(RenderSize));return;}
            if(progress>=1||Source==null){base.OnRender(context);return;}
            bool panel=sourceKind==SwatchState.PanelCurrent||sourceKind==SwatchState.PanelStale||sourceKind==SwatchState.PanelUnverified;
            if(!analyzed&&Trial!=null)
            {
                motion=new InkMotion(Trial.Plan);
                analyzed=true;
            }
            else if(!analyzed&&(panel||sourceKind==SwatchState.Missing))
            {
                var image=(BitmapSource)Source;
                motion=panel?PanelMotion(image,true):SampleRoute.Replay(image)??PanelMotion(image,false);
                analyzed=true;
            }
            if(motion!=null)
            {
                context.DrawImage(motion.Frame(progress),new Rect(RenderSize));
                return;
            }
            double edge=progress*1.38;
            var fade=new LinearGradientBrush(Colors.Black,Colors.Transparent,new Point(edge-.38,0),new Point(edge,0));
            context.PushOpacityMask(fade);
            base.OnRender(context);
            context.Pop();
        }
    }
}
