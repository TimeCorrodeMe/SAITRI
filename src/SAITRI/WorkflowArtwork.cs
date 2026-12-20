using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Xml;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        // Only the moving mask needs bitmaps. Retain at most two plates per
        // window so replay and adjacent steps can reuse the same rendering.
        private sealed class WorkflowPlates
        {
            private readonly DrawingImage[] pages=new DrawingImage[2];
            private readonly BitmapSource[] plates=new BitmapSource[2];
            private readonly Rect[] regions=new Rect[2];

            internal BitmapSource Get(DrawingImage[] frames,int step,Rect region,double scale)
            {
                // Neighbouring steps always have opposite parity, even in reverse.
                int slot=step%2;
                int width=Math.Max(1,Math.Min(1440,(int)Math.Ceiling(region.Width*scale)));
                int height=Math.Max(1,Math.Min(688,(int)Math.Ceiling(region.Height*scale)));
                if(pages[slot]==frames[step]&&regions[slot]==region&&
                    plates[slot].PixelWidth==width&&plates[slot].PixelHeight==height)return plates[slot];
                var visual=new DrawingVisual();
                using(var ink=visual.RenderOpen())
                {
                    ink.PushTransform(new TranslateTransform(-region.X,-region.Y));
                    ink.DrawDrawing(frames[step].Drawing);
                    ink.Pop();
                }
                var bitmap=new RenderTargetBitmap(width,height,96*width/region.Width,96*height/region.Height,PixelFormats.Pbgra32);
                bitmap.Render(visual);
                bitmap.Freeze();
                pages[slot]=frames[step];
                regions[slot]=region;
                plates[slot]=bitmap;
                return bitmap;
            }
        }

        // These are Illustrator layer studies, never brush samples. Keep the
        // lessons separate from InkPlan, the user's previews and the importer.
        private sealed class WorkflowArtwork : Image
        {
            private static readonly Rect board=new Rect(0,0,720,344);
            private static readonly Lazy<DrawingImage[]> portrait=
                new Lazy<DrawingImage[]>(()=>Read("Moonbell",12));
            private static readonly Lazy<DrawingImage[]> blossom=
                new Lazy<DrawingImage[]>(()=>Read("Blossom",7));
            private readonly DrawingImage[] frames;
            private readonly WorkflowPlates plates;
            private readonly int stage,study;
            internal readonly Brush BackgroundInk;
            internal bool Before {get;private set;}

            internal WorkflowArtwork(DrawingStep step,int position,bool practice,WorkflowPlates cache)
            {
                plates=cache;
                study=step.Study;
                stage=position+1;
                frames=practice?blossom.Value:portrait.Value;
                BackgroundInk=ColorBrush(practice?0xFCF8EF:0xFCF6E9);
                Source=frames[stage];
                Stretch=Stretch.Uniform;
                AutomationProperties.SetName(this,(practice?"花枝与缎带":"角色插画")+" · "+step.Title+"分层示意");
                IsVisibleChanged+=delegate{
                    if(!IsVisible)ShowStage(Before,false);
                };
            }

            // Layer order determines occlusion. The number in the layer name
            // is the step at which the layer first appears, not the z-order.
            private static DrawingImage[] Read(string key,int count)
            {
                var svg=new XmlDocument();
                using(var stream=typeof(StudioWindow).Assembly.GetManifestResourceStream("AtriKeys.nocturne."+key+".svg"))
                    svg.Load(stream);
                var layers=new List<KeyValuePair<int,Drawing>>();
                foreach(XmlElement group in svg.DocumentElement.ChildNodes)
                {
                    int first=XmlConvert.ToInt32(group.GetAttribute("id").Substring(5,2));
                    layers.Add(new KeyValuePair<int,Drawing>(first,PlateLayer(group,720,344).Drawing));
                }
                var pages=new DrawingImage[count+1];
                for(int step=0;step<=count;step++)
                {
                    var page=new DrawingGroup{ClipGeometry=new RectangleGeometry(new Rect(0,0,720,344))};
                    using(var dc=page.Open())
                    {
                        foreach(var pair in layers)
                        {
                            if(pair.Key>step||(pair.Key==1&&step>2))continue;
                            bool sketch=pair.Key==1&&step==2;
                            if(sketch)dc.PushOpacity(.17);
                            dc.DrawDrawing(pair.Value);
                            if(sketch)dc.Pop();
                        }
                    }
                    pages[step]=new DrawingImage(page);
                    pages[step].Freeze();
                }
                return pages;
            }

            // Map the visible portion back to the artboard. At 8x, rendering
            // the whole sheet first loses detail even in a small viewport.
            private Rect Region(SampleLens lens,out double scale)
            {
                double dpi=VisualTreeHelper.GetDpi(this).DpiScaleX;
                scale=Math.Max(1,Math.Min(2,Math.Ceiling(4*ActualWidth*dpi/board.Width)/4));
                if(lens==null||!lens.Enlarged||!lens.Settled||!IsVisible)return board;
                Rect image=TransformToAncestor(lens).TransformBounds(new Rect(RenderSize));
                if(image.Width<=0||image.Height<=0)return board;
                double factor=board.Width/image.Width;
                var visible=new Rect(-image.X*factor,-image.Y*factor,lens.ActualWidth*factor,lens.ActualHeight*factor);
                // Include the neighbouring pixels used for bilinear filtering.
                visible.Inflate(2*factor,2*factor);
                visible.Intersect(board);
                if(visible.IsEmpty||visible.Width<=0||visible.Height<=0)return board;
                scale=dpi/factor;
                return visible;
            }

            internal ImageSource Plate(bool before,bool moving,SampleLens lens=null)
            {
                int index=before?stage-1:stage;
                if(!moving)return frames[index];
                double scale;
                var region=Region(lens,out scale);
                var bitmap=plates.Get(frames,index,region,scale);
                if(region==board)return bitmap;
                var crop=new DrawingGroup();
                using(var dc=crop.Open())
                {
                    dc.DrawRectangle(Brushes.Transparent,null,board);
                    dc.DrawImage(bitmap,region);
                }
                var result=new DrawingImage(crop);
                result.Freeze();
                return result;
            }

            internal void ShowStage(bool before,bool reveal,SampleLens lens=null)
            {
                Before=before;
                var result=frames[before?stage-1:stage];
                if(before||!reveal||!IsVisible){Source=result;return;}
                // Sweep once across the change between the adjacent plates.
                // Replace the animated drawing with a frozen page on completion.
                var shift=new TranslateTransform(.61,0);
                var mask=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0),RelativeTransform=shift};
                mask.GradientStops.Add(new GradientStop(Colors.Black,.4));
                mask.GradientStops.Add(new GradientStop(Colors.Transparent,.6));
                double scale;
                var bounds=Region(lens,out scale);
                var both=new DrawingGroup();
                using(var dc=both.Open())
                {
                    dc.DrawRectangle(Brushes.Transparent,null,board);
                    dc.DrawImage(plates.Get(frames,stage-1,bounds,scale),bounds);
                    dc.PushOpacityMask(mask);
                    dc.DrawImage(plates.Get(frames,stage,bounds,scale),bounds);
                    dc.Pop();
                }
                var moving=new DrawingImage(both);
                Source=moving;
                var animation=new DoubleAnimation(-.61,.61,TimeSpan.FromMilliseconds(850)){
                    EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop};
                animation.Completed+=delegate{if(Source==moving)Source=result;};
                shift.BeginAnimation(TranslateTransform.XProperty,animation);
            }

            internal void Inspect(SampleLens lens)
            {
                double x=359,y=155,zoom=1.65;
                switch(study)
                {
                    case 15: x=351;y=178;zoom=2.6;break;
                    case 17: case 18: x=336;y=254;zoom=2.1;break;
                    case 19: case 20: case 21: x=368;y=196;zoom=3.1;break;
                    case 22: x=200;y=228;zoom=1.95;break;
                    case 23: x=347;y=81;zoom=2.1;break;
                    case 24: x=389;y=166;zoom=4.3;break;
                    case 25: case 26: case 27: x=242;y=172;zoom=1.9;break;
                    case 28: case 29: x=351;y=130;zoom=2.35;break;
                    case 30: x=484;y=268;zoom=2.9;break;
                    case 31: x=266;y=241;zoom=2.8;break;
                }
                lens.Inspect(new Point(x/720,y/344),zoom);
            }
        }
    }
}
