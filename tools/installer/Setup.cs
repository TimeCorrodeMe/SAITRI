using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;

namespace SaitriSetup
{
    internal static class Setup
    {
        [STAThread] public static void Main(string[] args)
        {
            try
            {
#if REMOVE
                // A running executable cannot remove itself. Open the confirmation
                // window from a temporary copy carrying the original location.
                string current=Assembly.GetExecutingAssembly().Location;
                var target=Deployment.Current(Deployment.RemovalFolder(args.Length==1?args[0]:current));
                if(String.Equals(current,target.Remover,StringComparison.OrdinalIgnoreCase))
                {
                    string tmp=Path.Combine(Path.GetTempPath(),"SAITRI-Uninstall-"+Guid.NewGuid().ToString("N")+".exe");
                    File.Copy(current,tmp);
                    Process.Start(tmp,"\""+current+"\"");
                    return;
                }
#else
                var target=Deployment.Current(null);
#endif
                var app=new Application();
                app.Run(new SetupWindow(target));
            }
            catch(Exception ex){MessageBox.Show(ex.GetBaseException().Message,Deployment.Title,MessageBoxButton.OK,MessageBoxImage.Error);}
        }
    }

    internal sealed class SetupWindow : Window,Forms.IWin32Window
    {
        IntPtr Forms.IWin32Window.Handle {get{return new System.Windows.Interop.WindowInteropHelper(this).Handle;}}
#if REMOVE
        readonly bool remove=true;
#else
        readonly bool remove=false;
#endif
        readonly Deployment target;
        readonly Grid root,body;
        readonly Nocturne scene;
        readonly ActionGlyph operationIcon;
        ActionGlyph command;
        readonly Button primary,dismiss;
        readonly CheckBox desktop;
        Image veil;
        readonly string verb;
        readonly bool update;
        bool motion=SystemParameters.ClientAreaAnimation;
        bool day,busy,done,closing,closed;
        readonly List<KeyValuePair<double,string>> stages=new List<KeyValuePair<double,string>>();
        static readonly DependencyProperty ProgressProperty=DependencyProperty.Register("Progress",typeof(double),typeof(SetupWindow),
            new PropertyMetadata(0d,(w,e)=>((SetupWindow)w).ProgressChanged((double)e.NewValue)));
        T Part<T>(string id) where T:FrameworkElement {return (T)root.FindName(id);}
        void ShowPart(string name,bool show){Part<FrameworkElement>(name).Visibility=show?Visibility.Visible:Visibility.Collapsed;}
        void Text(string id,string text){Part<TextBlock>(id).Text=text;}

        string Browse(string path)
        {
            using(var dialog=new Forms.FolderBrowserDialog())
            {
                dialog.Description="选择 SAITRI 的安装目录，建议使用专用文件夹。";
                dialog.SelectedPath=Directory.Exists(path)?path:Path.GetDirectoryName(target.Folder);
                return dialog.ShowDialog(this)==Forms.DialogResult.OK?dialog.SelectedPath:null;
            }
        }

        internal SetupWindow(Deployment target,Func<string,string> browse=null)
        {
            this.target=target;
            update=!remove&&target.Installed;
            verb=remove?"卸载":update?"更新":"安装";
            Title=remove?"卸载 SAITRI":"SAITRI 安装程序";
            WindowStyle=WindowStyle.None;
            AllowsTransparency=true;
            Background=Brushes.Transparent;
            ResizeMode=ResizeMode.CanMinimize;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            double fit=Math.Min(1,Math.Min((SystemParameters.WorkArea.Width-16)/764,(SystemParameters.WorkArea.Height-16)/480));
            Width=764*fit;Height=480*fit;
            var image=new BitmapImage();
            using(var input=Artwork.Resource("App.png")){
                image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=input;image.EndInit();
            }
            Icon=image;
            using(var input=Artwork.Resource("Setup.xaml"))root=(Grid)System.Windows.Markup.XamlReader.Load(input);
            Content=new Viewbox{Child=root};
            scene=new Nocturne(Part<Grid>("Garden"),remove);
            body=Part<Grid>("Body");
            primary=Part<Button>("Primary");dismiss=Part<Button>("Dismiss");
            desktop=Part<CheckBox>("Desktop");
            bool cued=false;
            Action cue=delegate{
                bool active=primary.IsMouseOver||primary.IsKeyboardFocused;
                if(active==cued||command==null)return;
                cued=active;
                command.Cue(active,motion);
            };
            primary.MouseEnter+=delegate{cue();};
            primary.MouseLeave+=delegate{cue();};
            primary.IsKeyboardFocusedChanged+=delegate{cue();};
            foreach(string id in new[]{"Primary","Cancel","Dismiss","Minimize","Help","Theme","Browse","DefaultPath"})Wire(Part<Button>(id));
            SetPalette(false);
            Artwork.Icon(dismiss,"close",18);Artwork.Icon(Part<Button>("Minimize"),"minimize",18);
            Artwork.Icon(Part<ContentControl>("DirIcon"),"folder",19);
            Artwork.Icon(Part<ContentControl>("KeysIcon"),"keyboard",22);
            Artwork.Icon(Part<ContentControl>("GuideIcon"),"book",17);
            Artwork.Icon(Part<ContentControl>("TryIcon"),"pen-contact",19);
            Artwork.Icon(Part<ContentControl>("ResetIcon"),"replay",15);
            string actionKind=remove?"remove":update?"sync":"setup";
            operationIcon=new ActionGlyph(Part<ContentControl>("OperationIcon"),actionKind,24);
            if(remove)Part<ContentControl>("OperationIcon").SetResourceReference(Control.ForegroundProperty,"Warning");
            Part<Grid>("Track").SizeChanged+=delegate{PositionSpark();};
            var folder=Part<TextBlock>("Folder");
            folder.Text=target.Folder;folder.ToolTip=target.Folder;
            ShowPart("Folder",remove||update);
            ShowPart("Choose",!remove&&!update);
            var path=Part<TextBox>("PathInput");
            string initial=target.Folder;
            path.Text=initial;
            var reset=Part<Button>("DefaultPath");
            reset.ToolTip="恢复到 "+initial;
            if(browse==null)browse=Browse;
            Action<string> useFolder=selected=>{
                path.Text=selected;
                path.CaretIndex=path.Text.Length;
                if(IsActive)path.Focus();
                if(motion)
                {
                    var folderIcon=Part<ContentControl>("DirIcon");
                    var turn=new RotateTransform(0,9,15);
                    folderIcon.RenderTransform=turn;
                    turn.BeginAnimation(RotateTransform.AngleProperty,Artwork.Ease(-18,0,265));
                }
            };
            reset.Click+=delegate{useFolder(initial);};
            Part<Button>("Browse").Click+=delegate{
                string selected=browse(path.Text.Trim());
                if(selected!=null)useFolder(selected);
            };
            bool? choice=remove?null:target.DesktopChoice();
            desktop.IsChecked=choice==true;
            desktop.Checked+=delegate {
                var tick=desktop.Template.FindName("mark",desktop) as System.Windows.Shapes.Path;
                if(tick!=null&&motion)tick.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty,Artwork.Ease(9,0,180));
            };
            ShowPart("Desktop",choice.HasValue);
            if(remove){
                ShowPart("Retention",true);
                new ActionGlyph(Part<ContentControl>("RemoveIcon"),"remove",18);
                Artwork.Icon(Part<ContentControl>("KeepIcon"),"ink-case",18);
            }
            string note=remove?"SAI2 和 Photoshop 中的画笔不会变动。":
                update?"请先从系统托盘退出旧版 SAITRI。":
                choice.HasValue?"可直接输入路径，建议使用可写的专用文件夹。":"保留现有桌面快捷方式，请从开始菜单打开 SAITRI。";
            Text("Note",note);
            path.TextChanged+=delegate{
                bool offer=!remove&&!update&&!String.Equals(initial,path.Text.Trim(),StringComparison.OrdinalIgnoreCase);
                if(offer&&reset.Visibility!=Visibility.Visible&&motion)
                    reset.BeginAnimation(OpacityProperty,Artwork.Ease(0,1,155));
                ShowPart("DefaultPath",offer);
                var hint=Part<TextBlock>("Note");
                hint.SetResourceReference(TextBlock.ForegroundProperty,"Quiet");
                hint.ToolTip=null;hint.Text=note;
            };
            Text("Version","v"+Build.Version.Split('+')[0]+(Build.Version.Contains("+dev.")?"  预览":""));
            Part<Border>("BuildTag").ToolTip=Build.Version;
            Text("Heading",verb+" SAITRI");
            Text("Caption",remove?"请先从系统托盘退出 SAITRI，再确认卸载。":
                update?"原位更新，保留你的画笔、快捷键、草稿和统计。":"管理 SAI2 和 Photoshop 画笔，随时速查快捷键。");
            ActionLabel(remove?"确认卸载":update?"立即更新":"立即安装",actionKind);
            if(remove)primary.SetResourceReference(Control.BackgroundProperty,"Warning");

            Part<Button>("Theme").Click+=delegate{day=!day;SetPalette(motion);};
            Part<Button>("Minimize").Click+=delegate{WindowState=WindowState.Minimized;};
            dismiss.Click+=delegate{Close();};
            Part<Button>("Cancel").Click+=delegate{Close();};
            Part<Button>("Help").Click+=delegate{Launch(target.Guide);};
            primary.Click+=delegate{
                if(closing||busy)return;
                if(!done)Start();
                else if(remove)Close();
                else Launch(target.Application);
            };
            foreach(var handle in new[]{Part<Grid>("Garden"),Part<Grid>("DragZone")})
                handle.MouseLeftButtonDown+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e){
                    if(!e.Handled&&e.LeftButton==System.Windows.Input.MouseButtonState.Pressed)DragMove();
                };
            PreviewKeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e){
                if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;if(!busy&&!closing)Close();}
            };
            Loaded+=delegate{
                if(!motion)return;
                scene.Wake();
                BeginAnimation(OpacityProperty,Artwork.Ease(0,1,175));
                Reveal();
            };
            Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
                if(closed)return;
                if(busy||closing){e.Cancel=true;return;}
                if(!motion||WindowState==WindowState.Minimized)return;
                e.Cancel=true;closing=true;
                root.IsHitTestVisible=false;
                var fade=Artwork.Ease(Opacity,0,180);
                fade.Completed+=delegate{closed=true;Close();};
                BeginAnimation(OpacityProperty,fade);
                var shrink=new ScaleTransform(1,1,382,240);
                root.RenderTransform=shrink;
                shrink.BeginAnimation(ScaleTransform.ScaleXProperty,Artwork.Ease(1,.976,190));
                shrink.BeginAnimation(ScaleTransform.ScaleYProperty,Artwork.Ease(1,.976,190));
            };
        }

        // Reveal matched foreground and background colors together. Cross-fading
        // opposite palettes would make text disappear midway through the change.
        void ClearVeil()
        {
            if(veil==null)return;
            root.Children.Remove(veil);
            veil=null;
        }

        void RevealPalette(Button origin)
        {
            if(root.ActualWidth==0||root.ActualHeight==0)return;
            var center=origin.TranslatePoint(new Point(origin.ActualWidth/2,origin.ActualHeight/2),root);
            var bounds=new Rect(root.RenderSize);
            var dpi=VisualTreeHelper.GetDpi(root);
            double scale=Math.Min(2,dpi.DpiScaleX);
            var frame=new RenderTargetBitmap((int)Math.Ceiling(bounds.Width*scale),(int)Math.Ceiling(bounds.Height*scale),
                96*scale,96*scale,PixelFormats.Pbgra32);
            frame.Render(root);
            frame.Freeze();
            ClearVeil();
            var aperture=new EllipseGeometry(center,0,0);
            var clip=new GeometryGroup{FillRule=FillRule.EvenOdd,Children={new RectangleGeometry(bounds),aperture}};
            var image=veil=new Image{Source=frame,Stretch=Stretch.Fill,Clip=clip,IsHitTestVisible=false};
            Grid.SetColumnSpan(image,2);
            root.Children.Add(image);
            double radius=Math.Sqrt(bounds.Width*bounds.Width+bounds.Height*bounds.Height);
            var open=Artwork.Ease(0,radius,390);
            open.EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseInOut};
            aperture.BeginAnimation(EllipseGeometry.RadiusXProperty,open);
            open.Completed+=delegate{if(veil==image)ClearVeil();};
            aperture.BeginAnimation(EllipseGeometry.RadiusYProperty,open);
        }

        void SetPalette(bool animate)
        {
            var theme=Part<Button>("Theme");
            if(animate)RevealPalette(theme);
            string[] keys={"Paper","Panel","Ink","Quiet","Edge","PathInk","Accent","OnAccent","Hover","KeyFace","Letter","Gold","Rim","Warning"};
            string[] dark={"162034","1D2C43","F0F5FB","ACBED3","34455D","D2E2F1","B7EAE3","133337","24A5CDDE","283B54","D2F5F0","FFE1A5","536C859D","FFB9AF"};
            string[] light={"FAFBFB","EFF5F5","162F3D","496373","D2E0E2","274856","23686A","FFFFFF","18165161","FFFFFF","174A50","9B6838","65A0B5B8","A23B38"};
            if(remove){
                dark=new[]{"281E30","36283E","FFF5F3","D8BDCA","574054","F6DBDD","FFC0A7","502130","27F0A9A4","44314B","FFE6CD","FFD4A1","53986A74","FFAF9E"};
                light=new[]{"FFFAF8","F9EDEA","392332","70505C","E7D4D5","593442","9B394A","FFFFFF","1D882E53","FFFFFF","672F44","9B5538","6FCE999D","962B3E"};
            }
            for(int i=0;i<keys.Length;i++)root.Resources[keys[i]]=Artwork.Brush((day?light:dark)[i]);
            scene.Theme(day);
            theme.SetResourceReference(Control.ForegroundProperty,day?"Accent":"Gold");
            Artwork.Icon(theme,day?"theme":"daylight",18);
            theme.ToolTip=day?"切换至深色":"切换至浅色";
            System.Windows.Automation.AutomationProperties.SetName(theme,(string)theme.ToolTip);
            if(animate){
                var rotate=new RotateTransform(0,9,9);
                ((FrameworkElement)theme.Content).RenderTransform=rotate;
                rotate.BeginAnimation(RotateTransform.AngleProperty,Artwork.Ease(day?-68:68,0,315));
            }
        }

        void Wire(Button button)
        {
            var scale=new ScaleTransform(1,1);
            button.RenderTransform=scale;
            Action hover=delegate{
                var surface=button.Template.FindName("hover",button) as Border;
                if(surface==null)return;
                double alpha=button.IsMouseOver?1:0;
                if(motion)surface.BeginAnimation(OpacityProperty,Artwork.Ease(surface.Opacity,alpha,160));
                else surface.Opacity=alpha;
            };
            button.MouseEnter+=delegate{hover();};button.MouseLeave+=delegate{hover();};
            var pressed=System.ComponentModel.DependencyPropertyDescriptor.FromProperty(ButtonBase.IsPressedProperty,typeof(Button));
            EventHandler change=delegate{
                if(!motion)return;
                var anim=Artwork.Ease(scale.ScaleX,button.IsPressed?.952:1,button.IsPressed?90:175);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,anim);scale.BeginAnimation(ScaleTransform.ScaleYProperty,anim);
            };
            pressed.AddValueChanged(button,change);
            Closed+=delegate{pressed.RemoveValueChanged(button,change);};
        }

        void Reveal()
        {
            if(!motion)return;
            var move=new TranslateTransform();
            body.RenderTransform=move;
            body.BeginAnimation(OpacityProperty,Artwork.Ease(0,1,245));
            move.BeginAnimation(TranslateTransform.YProperty,Artwork.Ease(13,0,340));
        }
        void ActionLabel(string label,string icon)
        {
            Text("CommandText",label);
            System.Windows.Automation.AutomationProperties.SetName(primary,label);
            command=new ActionGlyph(Part<ContentControl>("CommandIcon"),icon,icon=="setup"||icon=="remove"?21:18);
        }
        void Launch(string file)
        {
            try{
                Process.Start(new ProcessStartInfo(file){WorkingDirectory=target.Folder,UseShellExecute=true});
                if(file==target.Application)Close();
            }
            catch(Exception e){MessageBox.Show(this,e.GetBaseException().Message,Title,MessageBoxButton.OK,MessageBoxImage.Warning);}
        }

        void Start()
        {
            ClearVeil();
#if !REMOVE
            if(!update)
            {
                try{target.SelectFolder(Part<TextBox>("PathInput").Text);}
                catch(Exception e){Finish(e.GetBaseException().Message);return;}
            }
#endif
            busy=true;dismiss.IsEnabled=false;
            ShowPart("BuildTag",false);ShowPart("Details",false);ShowPart("Problem",false);
            ShowPart("Actions",false);ShowPart("Running",true);ShowPart("Wait",true);
            Text("Heading","正在"+verb+" SAITRI");
            Text("Caption",remove?"个人画笔、快捷键和统计会保留在本机。":"不会更改 SAI2 或 Photoshop 中的画笔。");
            Text("ProgressPath",target.Folder);
            Part<TextBlock>("ProgressPath").ToolTip=target.Folder;
            stages.Clear();
            BeginAnimation(ProgressProperty,null);ProgressChanged(0);
            if(motion){scene.Deploy();Reveal();}
            bool link=desktop.IsChecked==true;
            target.Progress=(position,action)=>Dispatcher.BeginInvoke(new Action(()=>Report(position,action)));
            // Keep shell shortcut COM work in an STA, off the window's dispatcher.
            var worker=new Thread(new ThreadStart(delegate{
                try{
#if REMOVE
                    target.Remove();
#else
                    target.Install(link);
#endif
                }
                catch(Exception e){Dispatcher.BeginInvoke(new Action(()=>Finish(e.GetBaseException().Message)));}
            }));
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        // Animate up to the most recent completed step. A fast install can finish in a single frame.
        void Report(double position,string action)
        {
            if(stages.Count==0||action!=stages[stages.Count-1].Value)
                stages.Add(new KeyValuePair<double,string>(position,action));
            if(!motion){
                ProgressChanged(position);
                if(position>=1)Finish(null);
                return;
            }
            if(position==0){ProgressChanged(0);return;}
            double current=(double)GetValue(ProgressProperty);
            var tween=Artwork.Ease(current,position,160+(position-current)*595);
            tween.EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseInOut};
            if(position>=1)tween.Completed+=delegate{Finish(null);};
            BeginAnimation(ProgressProperty,tween);
        }

        void ProgressChanged(double progress)
        {
            ((ScaleTransform)Part<Border>("Fill").RenderTransform).ScaleX=progress;
            PositionSpark();
            Text("Percent",Math.Floor(progress*100).ToString()+"%");
            string label=remove?"检查卸载位置":"检查安装位置";
            foreach(var stage in stages){if(stage.Key>progress)break;label=stage.Value;}
            var operation=Part<TextBlock>("Operation");
            if(operation.Text==label)return;
            operation.Text=label;
            if(motion)operation.BeginAnimation(OpacityProperty,Artwork.Ease(.66,1,120));
        }

        void PositionSpark()
        {
            double progress=((ScaleTransform)Part<Border>("Fill").RenderTransform).ScaleX;
            var spark=Part<Grid>("Spark");
            ((TranslateTransform)spark.RenderTransform).X=progress*Part<Grid>("Track").ActualWidth;
            if(motion)operationIcon.AtProgress(progress);
        }

        void Finish(string error)
        {
            ClearVeil();
            busy=false;dismiss.IsEnabled=true;
            target.Progress=null;
            ShowPart("BuildTag",true);
            ShowPart("Running",false);ShowPart("Wait",false);ShowPart("Actions",true);
            if(error!=null){
                BeginAnimation(ProgressProperty,null);
                Text("Heading","暂时无法"+verb);
                if(!remove&&!update)
                {
                    ShowPart("Details",true);
                    Text("Caption","请检查安装位置，或选择其他可写目录。");
                    var hint=Part<TextBlock>("Note");
                    hint.SetResourceReference(TextBlock.ForegroundProperty,"Warning");
                    hint.Text=error;hint.ToolTip=error;
                }
                else
                {
                    Text("Caption","请关闭占用文件的程序，确认目录可写后重试。");
                    Text("Reason",error);ShowPart("Problem",true);
                }
                ActionLabel("重试","replay");
                if(motion)scene.Restore();
            }else{
                done=true;
                Text("Heading",verb+"完成");ShowPart("Seal",true);
                Text("Caption",remove?"个人数据已保留。重新安装到同一位置即可继续使用。":
                    "从速查窗右上角进入画笔管理和绘画统计。");
                ShowPart("Details",remove);ShowPart("Ready",!remove);ShowPart("Help",!remove);
                ShowPart("Cancel",!remove);Part<Button>("Cancel").Content="关闭";
                if(remove){Text("Removed","已移除");Text("Retained","已保留");}
                primary.SetResourceReference(Control.BackgroundProperty,"Accent");
                ActionLabel(remove?"完成":"打开 SAITRI",remove?"done":"next");
                if(motion){
                    var tick=Part<System.Windows.Shapes.Path>("Tick");
                    tick.StrokeDashOffset=12;
                    tick.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty,Artwork.Ease(12,0,340,115));
                    if(!remove)
                    {
                        int delay=100;
                        foreach(UIElement item in Part<StackPanel>("Keys").Children)
                        {
                            if(!(item is Border))continue;
                            var shift=new TranslateTransform(0,6);
                            item.RenderTransform=shift;
                            shift.BeginAnimation(TranslateTransform.YProperty,Artwork.Ease(6,0,255,delay));
                            delay+=55;
                        }
                    }
                }
            }
            Reveal();
        }
    }
}
