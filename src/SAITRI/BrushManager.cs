using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private Button libraryPicker;
        private bool checkingBrushFiles, samplingBrush;
        private DateTime nextBrushCheck;
        private bool readingLivePreview;
        private Image personalLiveImage;
        private Border brushStatus;

        private Border LiveBrushStrip()
        {
            var row = new DockPanel();
            row.Children.Add(new Border { Child=GuideIcons.Get("brush",Accent,16),Margin=new Thickness(9,0,0,0) });
            var caption = Label("SAI2 当前画笔",12,Muted,FontWeights.Medium);
            caption.VerticalAlignment = VerticalAlignment.Center;
            caption.Margin = new Thickness(7,0,11,0);
            row.Children.Add(caption);
            var sample = new Image { Height=26, MaxWidth=154, Stretch=System.Windows.Media.Stretch.Uniform,
                HorizontalAlignment=HorizontalAlignment.Left, Margin=new Thickness(0,2,4,2) };
            row.Children.Add(sample);
            personalLiveImage = sample;
            sample.SizeChanged+=delegate{sample.Clip=new System.Windows.Media.RectangleGeometry(new Rect(sample.RenderSize),3,3);};
            return new Border { Child=row, BorderThickness=new Thickness(1), BorderBrush=Frame,
                Background=Subtle, CornerRadius=new CornerRadius(4), Margin=new Thickness(0,0,160,0),
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,
                ToolTip="切换 SAI2 中的画笔或颜色，这里会同步显示原生面板的笔迹。",
                Visibility=Visibility.Collapsed };
        }

        private void UpdateLiveBrush()
        {
            if (!DrawingApps.IsSai || readingLivePreview || samplingBrush || currentPage != "brushes" || !IsVisible) return;
            readingLivePreview = true;
            var ui = Dispatcher;
            Task.Run(() => SaiPanelCapture.ReadCurrentPreview()).ContinueWith(task => {
                var error = task.Exception;
                if (ui.HasShutdownStarted) return;
                ui.BeginInvoke(new Action(delegate {
                    readingLivePreview = false;
                    var bitmap = error == null ? task.Result : null;
                    if(!DrawingApps.IsSai||currentPage!="brushes"||!IsVisible)return;
                    if(bitmap!=null&&brushDetail==null&&customDetail==null)ObserveBrush();
                    bool reveal=brushStatus.Visibility!=Visibility.Visible;
                    personalLiveImage.Source=bitmap;
                    brushStatus.Visibility=bitmap==null?Visibility.Collapsed:Visibility.Visible;
                    if(reveal&&bitmap!=null)Appear(brushStatus,180,.58);
                }));
            });
        }

        private SaiProfile GallerySource()
        {
            return BrushPicker.Library();
        }

        private void RefreshBrushManager()
        {
            if(UpdatingLibrary)return;
            UpdateLiveBrush();
            var profile = galleryProfile;
            if (profile == null || checkingBrushFiles || samplingBrush || ProfileSync.Busy ||
                DateTime.UtcNow < nextBrushCheck) return;
            checkingBrushFiles = true;
            nextBrushCheck = DateTime.UtcNow.AddSeconds(3);
            bool browsing = !ProfileSync.Linked;
            var ui = Dispatcher;
            Task.Run(() => {
                var latest = browsing && profile.HasChanged() ? SaiProfile.Load(profile.SettingsPath) : profile;
                return Tuple.Create(latest,SaiTrialCapture.Collect(latest));
            }).ContinueWith(task => {
                var error = task.Exception;
                if (ui.HasShutdownStarted) return;
                ui.BeginInvoke(new Action(delegate {
                    checkingBrushFiles = false;
                    if (error != null) return;
                    if (!DrawingApps.IsSai || currentPage!="brushes" || galleryProfile != profile || ProfileSync.Busy || samplingBrush) return;
                    var latest = task.Result.Item1;
                    if (latest != profile && !ProfileSync.Linked)
                    {
                        int index = ProfileSync.Candidates.IndexOf(profile);
                        if (index < 0) return;
                        ProfileSync.Candidates[index] = latest;
                        RefreshCustomGallery();
                    }
                    else if (galleryProfile == latest && task.Result.Item2 > 0) RefreshCustomGallery();
                }));
            });
        }

        private static bool CurrentSample(SwatchState state)
        {
            return state == SwatchState.Current || state == SwatchState.PanelCurrent;
        }

        private static string SampleCaption(SwatchState state)
        {
            switch (state)
            {
                case SwatchState.Current: return "个人实测图";
                case SwatchState.PanelCurrent: return "SAI2 面板预览";
                case SwatchState.PanelStale: return "旧面板图 · 参数已改";
                case SwatchState.Stale: return "旧实测图 · 参数已改";
                case SwatchState.PanelUnverified: return "面板图 · 待核对";
                case SwatchState.Unverified: return "实测图 · 待核对";
                default: return "参数模拟";
            }
        }

        private static string SampleDescription(SwatchState state)
        {
            switch (state)
            {
                case SwatchState.Current: return "已保存的个人试笔样张。";
                case SwatchState.PanelCurrent: return "取自 SAI2 的原生画笔预览面板。";
                case SwatchState.Stale:
                case SwatchState.PanelStale: return "笔刷参数或素材已改变。可重新取样，更新这张预览。";
                default: return "这张图片的笔刷参数有待核对。可重新取样。";
            }
        }

        private void AddCaptureActions(Panel parent, SaiTool tool, TextBlock status)
        {
            var row = new WrapPanel { Margin = new Thickness(0,12,0,4) };
            var panel = ProfileButton("从 SAI2 面板取样",137,true,delegate { TakePanelSample(tool,status); });
            panel.Content=BrushCommandLabel("panel-sample","SAI2 面板取样",OnPrimary);
            panel.ToolTip = "读取当前原生预览，核对画笔后存入卡片";
            var trial = ProfileButton("在 SAI2 试画",120,false,delegate { StartTrial(tool,status); });
            trial.Content=BrushCommandLabel("canvas-trial","在 SAI2 试画",Ink);
            var import = ProfileButton("导入实测图",110,false,delegate { ChooseSwatch(tool,status); });
            import.Content=BrushCommandLabel("import","导入实测图",Ink);
            foreach (var button in new[] { panel,trial,import })
            {
                button.Margin = new Thickness(0,0,8,6);
                row.Children.Add(button);
            }
            parent.Children.Add(row);
        }

        private ContextMenu CardCaptureMenu(SaiTool tool)
        {
            var menu = ThemedMenu();
            var panel = new MenuItem { Header = "从 SAI2 面板取样" };
            var trial = new MenuItem { Header = "在 SAI2 试画" };
            panel.Click += delegate { TakePanelSample(tool,null); };
            trial.Click += delegate { StartTrial(tool,null); };
            menu.Items.Add(panel);
            menu.Items.Add(trial);
            return menu;
        }

        private void SampleNotice(TextBlock status, string message)
        {
            if (status != null && status.IsVisible) status.Text = message;
            else MessageBox.Show(this,message,"SAITRI",MessageBoxButton.OK,MessageBoxImage.Information);
        }

        private async void TakePanelSample(SaiTool tool, TextBlock status)
        {
            if (samplingBrush) return;
            samplingBrush = true;
            var profile = galleryProfile;
            try
            {
                var pixels = SaiPanelCapture.Capture(this,tool.Group+" · "+tool.Name+" · "+ToolSize(tool));
                if (pixels == null || GallerySource() != profile) return;
                await Task.Run(() => UserSwatch.ImportPanel(profile,tool,pixels));
                if (profile == galleryProfile) RefreshCustomGallery();
            }
            catch (Exception ex)
            {
                if (!UserSwatch.ImageError(ex) && !(ex is Win32Exception)) throw;
                SampleNotice(status,"面板取样未保存。" + ex.GetBaseException().Message);
            }
            finally { samplingBrush = false; }
        }

        private async void StartTrial(SaiTool tool, TextBlock status)
        {
            if (samplingBrush) return;
            samplingBrush = true;
            var profile = galleryProfile;
            try
            {
                string path = await Task.Run(() => SaiTrialCapture.FindSaiExecutable());
                if (profile != galleryProfile) return;
                if (path == null)
                {
                    var pick = new OpenFileDialog { Title="选择已安装的 PaintTool SAI 2 程序",
                        Filter="SAI2 程序 (*.exe)|*.exe", FileName="sai2.exe",CheckFileExists=true };
                    if (pick.ShowDialog(this) != true) return;
                    path = pick.FileName;
                }
                if (profile != galleryProfile) return;
                string instruction = "在 SAI2 选择「"+tool.Group+" · "+tool.Name+"」，在专用画布上试画并按 Ctrl+S。返回画笔管理即可看到样张。";
                if (status == null) SampleNotice(null,instruction);
                else status.Text = instruction;
                await Task.Run(() => SaiTrialCapture.Open(profile,tool,path));
            }
            catch (Exception ex)
            {
                if (!UserSwatch.ImageError(ex) && !(ex is Win32Exception)) throw;
                SampleNotice(status,"无法打开试笔画布。"+ex.GetBaseException().Message);
            }
            finally { samplingBrush = false; }
        }
    }
}
