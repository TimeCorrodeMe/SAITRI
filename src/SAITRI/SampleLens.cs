using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        // Transform only the non-interactive reference. Replay and the full
        // resolution image stay on the same paper, including during a zoom.
        private sealed class SampleLens : Grid
        {
            internal readonly StackPanel Tools;
            private readonly Button minus, plus, fit;
            private readonly TextBlock factor;
            private readonly ScaleTransform scale=new ScaleTransform();
            private readonly TranslateTransform pan=new TranslateTransform();
            private Point last;
            private double zoom=1;
            internal event Action<bool> ZoomChanged;
            internal event Action ViewChanging;
            internal bool Enlarged {get{return zoom>1;}}
            internal bool Settled {get{return Math.Abs(scale.ScaleX-zoom)<.001;}}

            internal SampleLens(Border paper)
            {
                ClipToBounds=true;
                Background=Brushes.White;
                Children.Add(paper);
                paper.RenderTransformOrigin=new Point(.5,.5);
                paper.RenderTransform=new TransformGroup{Children={scale,pan}};
                Tools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                minus=Step("缩小样张","zoom-out",.5);
                plus=Step("放大样张","zoom-in",2);
                factor=Label("适应",12.5,Accent,FontWeights.SemiBold);
                fit=MakeButton("还原样张大小",factor,AccentSoft,Hover,Transparent,51,28);
                fit.Click+=delegate{Reset();};
                fit.ToolTip="适应窗口  ·  双击样张也可还原";
                Tools.Children.Add(minus);Tools.Children.Add(fit);Tools.Children.Add(plus);
                SizeChanged+=delegate{Move(pan.X,pan.Y,false);};
                MouseWheel+=delegate(object sender,MouseWheelEventArgs e){
                    if(Keyboard.Modifiers!=ModifierKeys.Control)return;
                    ZoomAt(zoom*Math.Pow(1.25,e.Delta/120.0),e.GetPosition(this));
                    e.Handled=true;
                };
                MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                    last=e.GetPosition(this);
                    if(e.ClickCount==2)ZoomAt(zoom>1?1:2,last);
                    else if(zoom>1){CaptureMouse();Cursor=Cursors.SizeAll;}
                    e.Handled=true;
                };
                MouseMove+=delegate(object sender,MouseEventArgs e){
                    if(!IsMouseCaptured)return;
                    var p=e.GetPosition(this);
                    Move(pan.X+p.X-last.X,pan.Y+p.Y-last.Y,false);
                    last=p;
                    e.Handled=true;
                };
                MouseLeftButtonUp+=delegate{if(IsMouseCaptured)ReleaseMouseCapture();};
                LostMouseCapture+=delegate{Cursor=zoom>1?Cursors.Hand:Cursors.Arrow;};
                Reset();
            }

            private Button Step(string label,string glyph,double step)
            {
                var button=MakeButton(label,GuideIcons.Get(glyph,Ink,16),Transparent,Hover,Transparent,30,28);
                button.Click+=delegate{ZoomAt(zoom*step,new Point(ActualWidth*.5,ActualHeight*.5));};
                button.ToolTip=label+"  ·  Ctrl + 滚轮，放大后拖动";
                return button;
            }

            internal void Reset() { ZoomAt(1,new Point()); }

            // Zoom to a point on a centered reference, even when it has been
            // letterboxed or panned. Preserve this view for before/after toggles.
            internal void Inspect(Point point,double factor)
            {
                var image=((Border)Children[0]).Child as Image;
                if(image==null||image.ActualWidth<=0||image.ActualHeight<=0)return;
                ZoomAt(factor,new Point(),new Vector((.5-point.X)*image.ActualWidth,(.5-point.Y)*image.ActualHeight));
            }

            private void ZoomAt(double desired,Point pivot,Vector? center=null)
            {
                double before=scale.ScaleX;
                zoom=Math.Max(1,Math.Min(8,desired));
                var delta=pivot-new Point(ActualWidth*.5,ActualHeight*.5);
                double ratio=zoom/before;
                double x=delta.X-(delta.X-pan.X)*ratio;
                double y=delta.Y-(delta.Y-pan.Y)*ratio;
                if(center.HasValue){x=center.Value.X*zoom;y=center.Value.Y*zoom;}
                bool animate=MotionEnabled&&IsVisible&&Math.Abs(zoom-before)>.001;
                scale.ScaleX=scale.ScaleY=zoom;
                if(animate)
                {
                    Ease(scale,ScaleTransform.ScaleXProperty,before,zoom,152);
                    Ease(scale,ScaleTransform.ScaleYProperty,before,zoom,152);
                }
                else
                {
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
                }
                Move(x,y,animate);
                minus.IsEnabled=zoom>1;
                plus.IsEnabled=zoom<8;
                factor.Text=zoom>1?zoom.ToString("0.##")+"×":"适应";
                Cursor=zoom>1?Cursors.Hand:Cursors.Arrow;
                if(ZoomChanged!=null)ZoomChanged(Enlarged);
            }

            private void Move(double x,double y,bool animate)
            {
                if(ViewChanging!=null)ViewChanging();
                double w=ActualWidth*(zoom-1)*.5,h=ActualHeight*(zoom-1)*.5;
                var paper=(Border)Children[0];
                var image=paper.Child as Image;
                if(image!=null && image.Source!=null && image.ActualWidth>0 && image.ActualHeight>0)
                {
                    // SAI panel strips are very wide. Never drag all their ink
                    // off screen just because the white frame has a taller aspect.
                    w=Math.Max(0,(image.ActualWidth*zoom-ActualWidth)*.5);
                    h=Math.Max(0,(image.ActualHeight*zoom-ActualHeight)*.5);
                }
                x=Math.Max(-w,Math.Min(w,x));y=Math.Max(-h,Math.Min(h,y));
                double oldX=pan.X,oldY=pan.Y;
                pan.X=x;pan.Y=y;
                if(animate)
                {
                    Ease(pan,TranslateTransform.XProperty,oldX,x,152);
                    Ease(pan,TranslateTransform.YProperty,oldY,y,152);
                }
                else
                {
                    pan.BeginAnimation(TranslateTransform.XProperty,null);
                    pan.BeginAnimation(TranslateTransform.YProperty,null);
                }
            }
        }

        // Trim only contiguous pure white margins from a measured thumbnail.
        // No colour threshold, resampling or changes to stored images. Preserve
        // room for tapered tips, very thin lines and pale edge pixels.
        private static BitmapSource FrameStroke(BitmapSource image)
        {
            int width=image.PixelWidth,height=image.PixelHeight;
            var data=InkPlan.Pixels(image);
            int left=width,top=height,right=-1,bottom=-1;
            for(int y=0;y<height;y++)
            for(int x=0;x<width;x++)
            {
                if(data[y*width+x]==-1)continue;
                if(x<left)left=x;
                if(x>right)right=x;
                if(y<top)top=y;
                if(y>bottom)bottom=y;
            }
            if(right<0)return image;
            int margin=Math.Max(4,(right-left+1)/12);
            int dx=Math.Min(width/4,Math.Min(left,width-1-right)-margin);
            int dy=Math.Min(height/4,Math.Min(top,height-1-bottom)-margin/2);
            if(dx<=0&&dy<=0)return image;
            dx=Math.Max(0,dx);dy=Math.Max(0,dy);
            var cropped=new CroppedBitmap(image,new Int32Rect(dx,dy,width-2*dx,height-2*dy));
            cropped.Freeze();
            return cropped;
        }
    }
}
