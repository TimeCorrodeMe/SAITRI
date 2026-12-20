using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    internal static class BrushBatch
    {
        private static bool HasNativeSample(SaiProfile profile,SaiTool tool)
        {
            int index=MeasuredBrush.Match(profile,tool);
            return index>=0&&SaiPathTrial.Find(index)!=null;
        }

        private static bool NeedsSample(SaiProfile profile, SaiTool tool)
        {
            return tool != null && tool.IsBrush && !HasNativeSample(profile,tool) &&
                UserSwatch.Read(profile,tool,true)==null && MeasuredBrush.PersonalSignature(profile,tool)!=null;
        }

        private static byte[] Pixels(BitmapSource image)
        {
            int stride=(image.PixelWidth*image.Format.BitsPerPixel+7)/8;
            var buffer=new byte[stride*image.PixelHeight];
            image.CopyPixels(buffer,stride,0);
            return buffer;
        }

        private static bool Empty(byte[] pixels)
        {
            for(int index=0;index<pixels.Length;index+=3)
                if((pixels[index]!=255&&pixels[index]!=243)||pixels[index]!=pixels[index+1]||pixels[index]!=pixels[index+2])return false;
            return true;
        }

        private static BitmapSource SampleBlur(SaiGrid grid,SaiTool tool,byte[] original)
        {
            BitmapSource sample=null;
            for(int step=0;step<6;step++)
            {
                if(!grid.IsSelected(tool)||!SaiPanelCapture.CycleBackground(grid.MainWindow))break;
                Thread.Sleep(110);
                var image=SaiPanelCapture.ReadNativePreview(grid.MainWindow);
                if(image==null)break;
                var pixels=Pixels(image);
                if(original.SequenceEqual(pixels))return sample;
                if(sample==null && pixels.Distinct().Take(12).Count()>=12)sample=image;
            }
            throw new InvalidOperationException("请核对 SAI2 模糊笔的预览底色。");
        }

        private static bool SaveStable(SaiGrid grid,SaiProfile profile,SaiTool tool, CancellationToken stop,bool batch)
        {
            SaiPanelCapture.ReadNativePreview(grid.MainWindow);
            byte[] previous=null;
            for(int attempt=0;attempt<5;attempt++)
            {
                if(stop.WaitHandle.WaitOne(85)||!grid.IsSelected(tool))return false;
                var image=SaiPanelCapture.ReadNativePreview(grid.MainWindow);
                if(image==null)return false;
                var current=Pixels(image);
                if(previous!=null && previous.SequenceEqual(current))
                {
                    if(stop.IsCancellationRequested||profile.HasChanged()||!grid.IsSelected(tool))return false;
                    if(Empty(current))
                    {
                        if(!batch||tool.Kind!="blur")return false;
                        image=SampleBlur(grid,tool,current);
                        if(image==null||stop.IsCancellationRequested||!grid.IsSelected(tool)||profile.HasChanged())return false;
                    }
                    UserSwatch.ImportPanel(profile,tool,image);
                    return true;
                }
                previous=current;
            }
            return false;
        }

        internal static bool Matches(SaiProfile profile)
        {
            var profiles=SaiProfile.Detect();
            return profiles.Count==1 && String.Equals(profiles[0].SettingsPath,profile.SettingsPath,StringComparison.OrdinalIgnoreCase)
                && profiles[0].Fingerprint==profile.Fingerprint && !profile.HasChanged();
        }

        internal static SaiTool Observe(SaiProfile profile,SaiTool last,out bool saved)
        {
            saved=false;
            using(var grid=SaiGrid.Open(profile))
            {
                var tool=grid.Selected;
                if(tool==last||tool==null||!tool.IsBrush)return tool;
                if(!Matches(profile))return null;
                if(!NeedsSample(profile,tool))return tool;
                saved=SaveStable(grid,profile,tool,CancellationToken.None,false);
                return saved?tool:null;
            }
        }

        internal static string Run(SaiProfile profile,CancellationToken stop,Action<string> report)
        {
            if(!Matches(profile))return "请确认当前画笔库与 SAI2 的配置一致，再重试。";
            var pending=profile.Brushes.GroupBy(tool=>tool.TargetId).Select(group=>group.First())
                .Where(tool=>NeedsSample(profile,tool)).ToList();
            int saved=0;
            string reason="";
            if(pending.Count>0)using(var grid=SaiGrid.Open(profile))
            {
                if(!grid.Ready)return grid.Error;
                try
                {
                    int position=0;
                    foreach(var tool in pending)
                    {
                        if(stop.IsCancellationRequested)break;
                        if(profile.HasChanged()){reason="配置已变化，请刷新。";break;}
                        report((++position)+" / "+pending.Count+" · "+tool.Name);
                        if(!grid.Select(tool)){reason=grid.Error;break;}
                        if(SaveStable(grid,profile,tool,stop,true))saved++;
                        if(!grid.IsSelected(tool)){reason="选笔已改变。";break;}
                    }
                }
                finally { if(!grid.Restore())reason="请检查 SAI2 当前选笔。"; }
            }
            int covered=profile.Brushes.Count(tool=>HasNativeSample(profile,tool)||UserSwatch.Read(profile,tool,true)!=null);
            return (stop.IsCancellationRequested?"已停止 · ":"")+"新增 "+saved+" 张 · 已覆盖 "+covered+" / "+profile.Brushes.Count+"  "+reason;
        }
    }

    internal sealed partial class StudioWindow
    {
        private CancellationTokenSource batchStop;
        private TextBlock batchStatus;
        private SaiTool lastObserved;
        private bool observing;
        private DateTime nextObservation;
        private FrameworkElement BatchControls()
        {
            var controls=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,19,17,11)};
            batchStatus=Label("",12,Muted,FontWeights.Normal);
            batchStatus.MaxWidth=185;
            batchStatus.TextTrimming=TextTrimming.CharacterEllipsis;
            batchStatus.VerticalAlignment=VerticalAlignment.Center;
            batchStatus.Margin=new Thickness(0,0,9,0);
            controls.Children.Add(batchStatus);
            string caption=batchStop==null?"批量补图":"停止采集";
            var button=ProfileButton(caption,98,true,ToggleBatch);
            button.Content=BrushCommandLabel(batchStop==null?"measure-batch":"stop",caption,OnPrimary);
            button.ToolTip="依次切换 SAI2 画笔并保存原生面板预览。采集时请暂停绘画。";
            controls.Children.Add(button);
            return controls;
        }

        private void ReportBatch(string message)
        {
            if(batchStatus==null)return;
            batchStatus.Text=message;
            batchStatus.ToolTip=message;
        }

        private async void ToggleBatch()
        {
            if(batchStop!=null){batchStop.Cancel();return;}
            if(samplingBrush||galleryProfile==null||!BrushSwitch.TryReserve())return;
            var profile=galleryProfile;
            samplingBrush=true;
            batchStop=new CancellationTokenSource();
            var token=batchStop.Token;
            var active=batchStop;
            string result;
            try
            {
                RefreshCustomGallery();
                ReportBatch("正在检查画笔…");
                while(observing)await Task.Delay(50);
                result=await Task.Run(()=>BrushBatch.Run(profile,token,message=>Dispatcher.BeginInvoke(new Action(delegate{
                    if(batchStop==active)ReportBatch(message);
                }))));
            }
            catch(Exception error){result="采集未完成："+error.GetBaseException().Message;}
            finally {batchStop.Dispose();batchStop=null;samplingBrush=false;BrushSwitch.Release();}
            RefreshCustomGallery();
            if(profile==galleryProfile)ReportBatch(result);
        }

        private async void ObserveBrush()
        {
            if(observing||samplingBrush||BrushSwitch.Busy||CompareOpen||!showCustom||galleryProfile==null||DateTime.UtcNow<nextObservation)return;
            nextObservation=DateTime.UtcNow.AddSeconds(3);
            var profile=galleryProfile;
            observing=true;
            try
            {
                bool saved=false;
                var selected=await Task.Run(()=>BrushBatch.Observe(profile,lastObserved,out saved));
                if(!DrawingApps.IsSai||currentPage!="brushes"||galleryProfile!=profile||samplingBrush||BrushSwitch.Busy||CompareOpen)return;
                if(selected!=lastObserved&&selected!=null&&selected.IsBrush&&IsVisible&&showCustom)
                {
                    BrushShelf.Record(profile,selected);
                    RefreshCollections();
                    UpdateRecentCards();
                }
                MarkObservedBrush(selected);
                if(saved&&customDetail==null&&showCustom)RefreshCustomGallery();
            }
            catch(Exception){nextObservation=DateTime.UtcNow.AddSeconds(20);}
            finally {observing=false;}
        }
    }
}
