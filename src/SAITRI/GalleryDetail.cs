using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        // Scan the live rows only, after layout and wheel travel settle. There is
        // no queue of old cards to drain and no second cache of full-size images.
        private DispatcherTimer detailDelay;
        private readonly HashSet<SwatchImage> refining=new HashSet<SwatchImage>();

        private void QueueDetail()
        {
            if(detailDelay==null)
            {
                detailDelay=new DispatcherTimer(DispatcherPriority.Background,Dispatcher){
                    Interval=TimeSpan.FromMilliseconds(115)};
                detailDelay.Tick+=delegate{detailDelay.Stop();RefineVisible();};
                Closed+=delegate{detailDelay.Stop();};
            }
            detailDelay.Stop();detailDelay.Start();
        }

        private void DetailWhenLarge(SwatchImage image,int limit,Func<BitmapSource> read)
        {
            var bitmap=image.Source as BitmapSource;
            var crop=bitmap as CroppedBitmap;
            var full=crop==null?bitmap:crop.Source;
            if(full==null||Math.Max(full.PixelWidth,full.PixelHeight)<limit)return;
            image.ReadDetail=read;
            QueueDetail();
        }

        private void RefineVisible()
        {
            if(!IsVisible)return;
            if(IsScrolling){QueueDetail();return;}
            var display=PresentationSource.FromVisual(this);
            double dpi=display==null?1:display.CompositionTarget.TransformToDevice.M11;
            if(psScroll!=null&&psScroll.IsVisible)
                foreach(var tile in psVisible.Values)RefineCard(tile.Sample,psScroll,dpi);
            if(customScroll!=null&&customScroll.IsVisible)
                foreach(var holder in customPreviews.Values)RefineCard(holder.Child as SwatchImage,customScroll,dpi);
        }

        private async void RefineCard(SwatchImage image,ScrollViewer scroll,double dpi)
        {
            if(image==null||image.ReadDetail==null)return;
            var bitmap=(BitmapSource)image.Source;
            if(!InkClock.InView(image,scroll)||image.ActualWidth*dpi<=bitmap.PixelWidth*1.03)
            {
                image.DisplayDetail(null);
                return;
            }
            if(image.Detail!=null||refining.Count>=2||!refining.Add(image))return;
            var load=image.ReadDetail;
            try
            {
                var sharp=await Task.Run(()=>DetailFrame(bitmap,load()));
                if(image.ReadDetail!=load||!image.IsVisible)return;
                if(sharp==null){image.ReadDetail=null;return;}
                if(!IsScrolling&&InkClock.InView(image,scroll)&&image.ActualWidth*dpi>bitmap.PixelWidth)
                    image.DisplayDetail(sharp);
            }
            catch(Exception ex)
            {
                if(!UserSwatch.ImageError(ex))throw;
                if(image.ReadDetail==load)image.ReadDetail=null;
            }
            finally
            {
                refining.Remove(image);
                if(IsVisible&&refining.Count==0)QueueDetail();
            }
        }

        private static BitmapSource DetailFrame(BitmapSource thumbnail,BitmapSource original)
        {
            if(original==null)return null;
            var crop=thumbnail as CroppedBitmap;
            var frame=crop==null?thumbnail:crop.Source;
            if(original.PixelWidth<=frame.PixelWidth)return null;
            // Use the exact crop chosen by the thumbnail. Running the whitespace
            // detector twice can shift very pale tips at the end of a replay.
            if(crop==null)return original;
            var r=crop.SourceRect;
            int x=(int)Math.Round(r.X*(double)original.PixelWidth/frame.PixelWidth);
            int y=(int)Math.Round(r.Y*(double)original.PixelHeight/frame.PixelHeight);
            var detail=new CroppedBitmap(original,new Int32Rect(x,y,original.PixelWidth-2*x,original.PixelHeight-2*y));
            detail.Freeze();
            return detail;
        }
    }
}
