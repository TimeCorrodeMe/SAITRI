using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class StudioWindow : SaitriWindow
    {
        // Each workspace owns its view and key handling. No management controls are
        // attached to the quick-guide window, even when the studio is hidden.
        private sealed class WorkspacePage
        {
            internal string Title;
            internal Button Navigation;
            internal FrameworkElement View;
            internal Func<FrameworkElement> Create;
            internal Func<Key, ModifierKeys, bool> KeyHandler;
            internal Action Refresh;
        }
        private readonly ShortcutUsage shortcutUsage;
        private readonly Func<bool> usageAvailable;
        private readonly StudioPreferences preferences = StudioPreferences.Current;
        private readonly Dictionary<string, WorkspacePage> sections = new Dictionary<string, WorkspacePage>();
        private readonly Dictionary<string, Button> appearanceOptions = new Dictionary<string, Button>();
        private readonly Grid shell = new Grid();
        private readonly Grid sideBar = new Grid();
        private readonly ColumnDefinition rail = new ColumnDefinition();
        private readonly Grid body = new Grid { ClipToBounds = true };
        private const double NormalWidth = 920, NormalHeight = 660;
        private const double WideRail = 216, SlimRail = 60, PageWidth = 680;
        private bool narrow, expandedWhileNarrow;
        private readonly TextBlock crumb = Label("", 13, Ink, FontWeights.Medium);
        private readonly List<FrameworkElement> sideLabels = new List<FrameworkElement>();
        private readonly DispatcherTimer heartbeat = new DispatcherTimer(DispatcherPriority.Background);
        private readonly StackPanel tabs = new StackPanel();
        private Button collapseButton, maximizeButton, themeButton;
        private FrameworkElement sideArtwork;
        private readonly RotateTransform themeTurn = new RotateTransform();
        private string currentPage;
        private string shortcutLabel = NativeHost.PanelShortcut;
        private TextBlock panelKeys,quickBrush;
        private TextBlock saveWarning;
        internal event Action QuickRequested;
        internal event Action HideRequested;

        internal StudioWindow(ShortcutUsage usage, Func<bool> available)
        {
            shortcutUsage = usage;
            usageAvailable = available;
            RefreshTheme();
            InstallToolTipStyle();
            InstallScrollBarStyle();
            FontFamily = GuideTypography.Display;
            FontSize = 13;
            Background = Paper;
            Foreground = Ink;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
            ResizeMode = ResizeMode.CanResize;
            Width = preferences.Width;
            Height = preferences.Height;
            MinWidth = NormalWidth;
            MinHeight = NormalHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowChrome.SetWindowChrome(this, new WindowChrome {
                CaptionHeight = 43, CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0),
                ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false
            });
            Content = shell;
            shell.Background = Paper;
            shell.ColumnDefinitions.Add(rail);
            shell.ColumnDefinitions.Add(new ColumnDefinition());
            SequenceHost = shell;
            BuildSelection();
            BuildSideBar();
            shell.SizeChanged += delegate { EndThemeWave(); FitWorkspace(); };
            var main = new Grid { Background = Paper };
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            main.RowDefinitions.Add(new RowDefinition());
            AddAt(main, BuildCaption(), 0);
            AddAt(main, body, 1);
            Grid.SetColumn(main, 1);
            shell.Children.Add(main);
            FitWorkspace();
            DrawingApps.Changed+=AppChanged;
            Closed+=delegate{ DrawingApps.Changed-=AppChanged; };
            RefreshAppSelector();
            Navigate(preferences.LastPage);
            AttachProfileUi();
            PreviewMouseWheel += ScrollStudio;
            PreviewMouseDown += delegate { StopScroll(); };
            Deactivated += delegate { if(orbitPage!=null){orbitPage.EndTrial();orbitPage.StopRecording();} EndCardTrial(); if (keySheet != null) keySheet.EndRecording(); };
            PreviewKeyDown += delegate { StopScroll(); };
            IsVisibleChanged += delegate { if(!IsVisible){StopScroll(); EndGlide(); RemoveDeparture(); EndThemeWave();} };
            PreviewKeyDown += StudioKeys;
            PreviewKeyUp += delegate(object sender,KeyEventArgs e){
                if(currentPage=="orbit"&&orbitPage!=null&&
                    orbitPage.TrialUp(e.Key==Key.System?e.SystemKey:e.Key))e.Handled=true;
            };
            StateChanged += delegate {
                if (WindowState != WindowState.Minimized)
                {
                    bool maximized = WindowState == WindowState.Maximized;
                    preferences.Maximized = maximized;
                    shell.Margin = maximized ? new Thickness(7) : new Thickness(0);
                    maximizeButton.Content = GuideIcons.Get(maximized ? "restore" : "maximize", Ink, 14);
                    string command = maximized ? "还原" : "最大化";
                    maximizeButton.ToolTip = command;
                    AutomationProperties.SetName(maximizeButton, command);
                }
                UpdateHeartbeat();
            };
            heartbeat.Interval = TimeSpan.FromSeconds(2);
            heartbeat.Tick += delegate { RefreshCurrentPage(); };
            IsVisibleChanged += delegate { if(!IsVisible && batchStop!=null)batchStop.Cancel(); UpdateHeartbeat(); };
            Activated += delegate {
                if (CatalogEditing) FocusCatalogEditor();
                if (keySheet != null) keySheet.Recheck();
            };
            Closed += delegate { heartbeat.Stop();foreach(var page in orbitEditors.Values)page.Leave(); };
        }

        // Preserve the normal window dimensions while a high-DPI monitor cannot
        // accommodate them. Recompute both limits when moving back to a larger one.
        internal void FitWorkArea(double width, double height)
        {
            if (width < NormalWidth && MinWidth == NormalWidth) preferences.Width = Width;
            if (height < NormalHeight && MinHeight == NormalHeight) preferences.Height = Height;
            double preferredWidth = MinWidth < NormalWidth ? preferences.Width : Width;
            double preferredHeight = MinHeight < NormalHeight ? preferences.Height : Height;
            MinWidth = Math.Min(NormalWidth, width);
            MinHeight = Math.Min(NormalHeight, height);
            Width = Math.Max(MinWidth, Math.Min(width, preferredWidth));
            Height = Math.Max(MinHeight, Math.Min(height, preferredHeight));
        }

        internal void SetShortcutLabel(string value)
        {
            shortcutLabel = value;
            if (panelKeys != null) panelKeys.Text = value;
        }

        private void UpdateHeartbeat()
        {
            heartbeat.IsEnabled = IsVisible && WindowState != WindowState.Minimized &&
                currentPage != null && sections[currentPage].Refresh != null;
            if (heartbeat.IsEnabled) RefreshCurrentPage();
        }

        private void RefreshCurrentPage()
        {
            if (currentPage == null) return;
            var page = sections[currentPage];
            if (page.Refresh != null) page.Refresh();
        }

        private void BuildSideBar()
        {
            var outer = new Border {
                Background = Side, BorderBrush = Frame, BorderThickness = new Thickness(0, 0, 1, 0),
                Child = sideBar, ClipToBounds = true
            };
            shell.Children.Add(outer);
            sideBar.RowDefinitions.Add(new RowDefinition { Height = new GridLength(70) });
            sideBar.RowDefinitions.Add(new RowDefinition());
            sideBar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var head = new Grid { Margin = new Thickness(12, 3, 12, 0) };
            var logo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 0, 0) };
            logo.Children.Add(IdentityTile());
            logo.Children.Add(GuideIcons.Wordmark(Accent, 96));
            head.Children.Add(logo);
            sideLabels.Add(logo);
            collapseButton = MakeButton("收起侧栏", GuideIcons.Get("sidebar", Muted, 19),
                Transparent, SideSelected, Transparent, 31, 31);
            WindowChrome.SetIsHitTestVisibleInChrome(collapseButton, true);
            collapseButton.Click += delegate {
                EndGlide();
                if (narrow) expandedWhileNarrow = !expandedWhileNarrow;
                else preferences.Collapsed = !preferences.Collapsed;
                FitWorkspace();
                if (MotionEnabled)
                {
                    bool collapsed = rail.Width.Value == SlimRail;
                    var drift = new TranslateTransform();
                    sideBar.RenderTransform = drift;
                    Ease(drift, TranslateTransform.XProperty, collapsed ? 7 : -11, 0, 240);
                    Appear(sideBar,200,.64);
                    AnimateBody(collapsed ? 1 : -1);
                }
                if (!narrow) preferences.Save();
            };
            head.Children.Add(collapseButton);
            AddAt(sideBar, head, 0);

            var nav = new StackPanel { Margin = new Thickness(10, 7, 10, 0) };
            var quick = RailButton("返回速查", "quick-guide", Muted);
            quick.ToolTip = "切换到右侧速查窗";
            quick.Click += delegate { SwitchToQuick(); };
            nav.Children.Add(quick);
            var sectionName = Label("绘画工具", 11.5, Muted, FontWeights.Medium);
            sectionName.Margin = new Thickness(12, 22, 0, 6);
            nav.Children.Add(sectionName);
            sideLabels.Add(sectionName);
            nav.Children.Add(tabs);
            RegisterPage(tabs, "brushes", "画笔管理", "brush", BuildBrushGallery, HandleBrushKeys, RefreshBrushManager);
            RegisterPage(tabs, "psbrushes", "画笔管理", "brush", BuildPsGallery, HandlePsKeys, null);
            RegisterPage(tabs, "orbit", "环形选笔", "orbit", BuildOrbitPage, HandleOrbitKey, null);
            RegisterPage(tabs, "workflow", "绘画流程", "book", BuildWorkflow, HandleWorkflowKey, RefreshWorkflow);
            RegisterPage(tabs, "lab", "画笔编辑器", "manage", BuildLab, HandleLabKey, null);
            RegisterPage(tabs, "materials", "素材库", "layers", BuildMaterialLibrary, HandleLibraryKey, null);
            RegisterPage(tabs, "catalog", "快捷键", "keyboard", BuildCatalogPage, HandleCatalogKey, null);
            RegisterPage(tabs, "stats", "使用统计", "stats", BuildStatisticsPage, HandleStatisticsKey, RefreshStatistics);
            var scroll = new ScrollViewer { Focusable = false, Content = nav,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            AddAt(sideBar, scroll, 1);

            var bottom = new StackPanel { Margin = new Thickness(10, 8, 10, 13) };
            var art=SideIllustration();
            sideArtwork = art;
            // Anchor the engraving to the rail. Crop in short windows instead of shrinking the art.
            var vignette = new Grid { ClipToBounds = true, IsHitTestVisible = false,
                Margin = new Thickness(-10, 0, -10, 0), Height = 164 };
            var fade = new LinearGradientBrush { StartPoint = new Point(0,0), EndPoint = new Point(0,1) };
            fade.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
            fade.GradientStops.Add(new GradientStop(Colors.Black, .22));
            fade.GradientStops.Add(new GradientStop(Colors.Black, .67));
            fade.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            vignette.OpacityMask = fade;
            vignette.Children.Add(new Viewbox { Child = art, Stretch = Stretch.UniformToFill, Width = 218,
                Height = 183, VerticalAlignment = VerticalAlignment.Bottom });
            sideBar.SizeChanged += delegate {
                double room = sideBar.ActualHeight - 586;
                vignette.Height = room < 60 ? 0 : Math.Min(183, room);
            };
            bottom.Children.Add(vignette);
            sideLabels.Add(vignette);
            var notice = new StackPanel();
            BuildProfileNotice(notice);
            bottom.Children.Add(notice);
            sideLabels.Add(notice);
            RegisterPage(bottom, "settings", "设置", "settings", BuildSettingsPage, null, null);
            AddAt(sideBar, bottom, 2);
        }

        private Button RailButton(string title, string icon, Brush color)
        {
            var line = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            var marker = new Border { Width=2, Height=26, CornerRadius=new CornerRadius(1), Background=Accent, Opacity=0 };
            line.Children.Add(marker);
            var symbol = new Grid { Width = 36 };
            symbol.Children.Add(GuideIcons.Get(icon, color, 19));
            line.Children.Add(symbol);
            if (icon=="quick-guide")
            {
                var hint = new Border { Child=Label("Esc",11,Muted,FontWeights.Medium), CornerRadius=new CornerRadius(5),
                    VerticalAlignment=VerticalAlignment.Center, Padding=new Thickness(5,1,5,1), Margin=new Thickness(0,0,11,0),
                    BorderThickness=new Thickness(1), BorderBrush=OutlineBrush };
                DockPanel.SetDock(hint,Dock.Right);
                line.Children.Add(hint);
                sideLabels.Add(hint);
            }
            var text = Label(title, 14, color, FontWeights.Normal);
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Margin = new Thickness(5, 0, 0, 0);
            line.Children.Add(text);
            sideLabels.Add(text);
            var control = MakeButton(title, line, Transparent, railHover, Transparent, Double.NaN, 39);
            control.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            control.BorderThickness = new Thickness(0);
            control.Margin = new Thickness(0, 2, 0, 2);
            bool active=false;
            railStyles[control]=selected=>{
                if(selected==active)return;
                active=selected;
                control.Background=selected?SideSelected:Transparent;
                Tint(text,TextBlock.ForegroundProperty,selected?Accent:color);
                text.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
                symbol.Children.Clear();
                symbol.Children.Add(GuideIcons.Get(icon,selected?Accent:color,19));
                FadeTo(marker,selected?1:0,125);
                if(selected&&control.IsVisible&&MotionEnabled)
                {
                    var grow=new ScaleTransform();
                    marker.RenderTransformOrigin=new Point(.5,.5);
                    marker.RenderTransform=grow;
                    Ease(grow,ScaleTransform.ScaleYProperty,.24,1,215);
                    Appear(symbol,170,.5);
                }
            };
            // The gear and keyboard have their own internal movement. Keep the
            // surrounding labels fixed so adjacent actions stay easy to target.
            control.ToolTip = title;
            ToolTipService.SetInitialShowDelay(control, 500);
            return control;
        }

        private void FitWorkspace()
        {
            // Keep controls at native size by folding the rail first. Only scale
            // the page if the user expands it again or the display is narrower.
            double width = shell.ActualWidth > 0 ? shell.ActualWidth : Width;
            narrow = width < WideRail + PageWidth;
            if (!narrow) expandedWhileNarrow = false;
            bool collapsed = narrow ? !expandedWhileNarrow : preferences.Collapsed;
            double sidebar = collapsed ? SlimRail : WideRail;
            double scale = Math.Min(1, Math.Max(1, width - sidebar) / PageWidth);
            if (body.LayoutTransform.Value.M11 != scale)
                body.LayoutTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);
            if (rail.Width.Value == sidebar) return;
            rail.Width = new GridLength(sidebar);
            foreach (FrameworkElement item in sideLabels)
                item.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            tabs.Margin = new Thickness(0, collapsed ? 16 : 0, 0, 0);
            collapseButton.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Right;
            string help = collapsed ? "展开侧栏" : "收起侧栏";
            collapseButton.ToolTip = help;
            AutomationProperties.SetName(collapseButton, help);
            RefreshProfileNotice();
        }

        private void RegisterPage(Panel container, string id, string title, string icon,
            Func<FrameworkElement> build, Func<Key, ModifierKeys, bool> handle, Action refresh)
        {
            var tab = RailButton(title, icon, Muted);
            sections.Add(id, new WorkspacePage { Title = title, Create = build, Navigation = tab, KeyHandler = handle, Refresh = refresh });
            tab.Click += delegate { Navigate(id); };
            container.Children.Add(tab);
        }

        private UIElement BuildCaption()
        {
            var bar = new Grid();
            var location = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(36, 0, 0, 0) };
            location.Children.Add(AppSelector());
            location.Children.Add(new Border { Child = GuideIcons.Get("chevron-right", Quiet, 13), Margin = new Thickness(7,0,7,0) });
            crumb.VerticalAlignment = VerticalAlignment.Center;
            location.Children.Add(crumb);
            bar.Children.Add(location);
            brushStatus=LiveBrushStrip();
            brushStatus.Margin = new Thickness(0,0,192,0);
            bar.Children.Add(brushStatus);
            SizeChangedEventHandler fitStatus=delegate{
                brushStatus.MaxWidth=Math.Max(0,bar.ActualWidth-location.ActualWidth-246);
            };
            bar.SizeChanged+=fitStatus;location.SizeChanged+=fitStatus;
            var controls = new StackPanel { Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            themeButton = CaptionButton("切换明暗主题", "theme");
            themeButton.Click += delegate { ChooseTheme(IsDark ? "light" : "dark"); };
            controls.Children.Add(themeButton);
            UpdateThemeHint();
            var min = CaptionButton("最小化", "minimize");
            min.Click += delegate { SystemCommands.MinimizeWindow(this); };
            maximizeButton = CaptionButton("最大化", "maximize");
            maximizeButton.Click += delegate {
                if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
                else SystemCommands.MaximizeWindow(this);
            };
            var close = CaptionButton("关闭主窗口", "close");
            close.Click += delegate { Close(); };
            controls.Children.Add(min);
            controls.Children.Add(maximizeButton);
            controls.Children.Add(close);
            bar.Children.Add(controls);
            return bar;
        }

        private Button CaptionButton(string name, string icon)
        {
            var glyph = GuideIcons.Get(icon, Ink, icon=="close" ? 18 : 14);
            var button = MakeButton(name, glyph, Transparent, icon=="close" ? AppRed : Hover, Transparent, 46, 36);
            button.ToolTip = name;
            button.BorderThickness = new Thickness(0);
            button.Cursor = Cursors.Arrow;
            WindowChrome.SetIsHitTestVisibleInChrome(button, true);
            if (icon=="close")
            {
                var white = GuideIcons.Get(icon,Brushes.White,18);
                var stack = new Grid();
                button.Content = stack;
                stack.Children.Add(glyph);
                stack.Children.Add(white);
                white.Opacity = 0;
                button.MouseEnter += delegate { FadeTo(white,1,105); };
                button.MouseLeave += delegate { FadeTo(white,0,145); };
            }
            return button;
        }

        private void Navigate(string page)
        {
            if (CatalogEditing) { FocusCatalogEditor(); return; }
            if(UpdatingLibrary)return;
            if(currentPage=="brushes"&&page!="brushes"&&maintenancePage!=null)CloseMaintenance();
            if(page=="workflow"&&!DrawingApps.IsSai)page="brushes";
            if(page=="brushes"||page=="psbrushes")
                page=DrawingApps.IsSai?"brushes":"psbrushes";
            if(currentPage=="lab"&&page!="lab")SaveDraft();
            WorkspacePage selected;
            if (!sections.TryGetValue(page, out selected)) return;
            if (currentPage == page) return;
            if(page!="materials"){pendingMaterial=null;materialRequest++;}
            if(orbitPage!=null&&currentPage=="orbit")orbitPage.Leave();
            StopScroll();
            brushStatus.Visibility=Visibility.Collapsed;
            if(batchStop!=null)batchStop.Cancel();
            if (selected.View == null) selected.View = selected.Create();
            bool animate = currentPage != null && IsVisible && MotionEnabled;
            if (animate) EndThemeWave();
            currentPage = page;
            if(page=="settings"&&quickBrush!=null)quickBrush.Text=BrushPicker.Shortcut;
            if(page=="orbit")orbitPage.Reload(false);
            if (page != "settings") preferences.LastPage = page;
            foreach (var pair in sections)
            {
                var tab = pair.Value.Navigation;
                railStyles[tab](pair.Key == page);
                AutomationProperties.SetItemStatus(tab, pair.Key == page ? "已选择" : "");
            }
            bool redirected = selection.IsVisible;
            int direction = MoveSelection(selected.Navigation,animate);
            PresentPage(selected.View,animate,direction,redirected);
            if (page == "brushes") RefreshBrushKeys();
            crumb.Text = selected.Title;
            RefreshProfileNotice();
            if (DrawingApps.IsSai&&(page == "settings" || page == "brushes" || page=="materials" || page=="workflow")) ProfileSync.CheckOnDemand();
            UpdateHeartbeat();
        }

        private void AnimateBody(int direction=0)
        {
            if (!MotionEnabled) return;
            if (direction==0) Rise(body,12,.64);
            else
            {
                var shift=new TranslateTransform();
                body.RenderTransform=shift;
                Ease(shift,TranslateTransform.XProperty,direction*23,0,268);
                Appear(body,205,.50);
            }
        }

        internal void Reveal()
        {
            CancelTuck();
            RefreshTheme();
            UpdateThemeHint();
            if (WindowState == WindowState.Minimized)
                WindowState = preferences.Maximized ? WindowState.Maximized : WindowState.Normal;
            if (!IsVisible)
            {
                if (preferences.Maximized) WindowState = WindowState.Maximized;
                Show();
                AnimateBody();
                if (sideArtwork.IsVisible) Rise(sideArtwork, 9, .55);
            }
            Activate();
            if (CatalogEditing) FocusCatalogEditor();
            if(quickBrush!=null)quickBrush.Text=BrushPicker.Shortcut;
            if(currentPage=="brushes"&&showCustom){RefreshCollections();UpdateRecentCards();}
            RefreshCurrentPage();
        }

        internal void SaveView()
        {
            if (!IsLoaded) return;
            SaveDraft();
            if (WindowState != WindowState.Minimized) preferences.Maximized = WindowState == WindowState.Maximized;
            Rect bounds = RestoreBounds;
            if (!bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0)
            {
                if (bounds.Width >= NormalWidth) preferences.Width = bounds.Width;
                if (bounds.Height >= NormalHeight) preferences.Height = bounds.Height;
            }
            preferences.Save();
        }

        private void SwitchToQuick()
        {
            if (QuickRequested != null) QuickRequested();
        }

        private void StudioKeys(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            // Holding the recorded chord must not submit the editor or
            // reactivate the recorder when Enter starts repeating.
            if (keySheet != null && e.IsRepeat && (key == Key.Enter || key == Key.Escape || key == Key.Space))
            {
                e.Handled = true;
                return;
            }
            if(key==Key.Escape&&activeTrial!=null)
            {
                EndCardTrial();
                e.Handled=true;
                return;
            }
            if(currentPage=="orbit"&&orbitPage!=null&&e.IsRepeat&&orbitPage.TrialRepeat(key))
            {e.Handled=true;return;}
            var page = sections[currentPage];
            if (page.KeyHandler != null && page.KeyHandler(key, Keyboard.Modifiers))
            {
                e.Handled = true;
                return;
            }
            if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                SwitchToQuick();
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (HideRequested != null && !Dispatcher.HasShutdownStarted)
            {
                e.Cancel = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate {
                    if (HideRequested != null && IsVisible) HideRequested();
                }));
            }
            base.OnClosing(e);
        }

        private FrameworkElement BuildSettingsPage()
        {
            var settings = new StackPanel { Margin = new Thickness(36,23,36,32), MaxWidth = 900 };
            settings.Children.Add(Label("设置", 25, Ink, FontWeights.SemiBold));
            var look = SettingsSection(settings, "外观");
            var choices = new StackPanel { Orientation = Orientation.Horizontal };
            AddAppearance(choices, "system", "跟随系统");
            AddAppearance(choices, "light", "浅色");
            AddAppearance(choices, "dark", "深色");
            var switcher = new Border { Background = Subtle, Child = choices, Padding = new Thickness(3), CornerRadius = new CornerRadius(6) };
            SettingsLine(look, "夜绽 · 主题", switcher);
            AddMotionPicker(look);
            var preview = MakeButton("预览启动与退出",Label("预览启动与退出",12.5,Accent,FontWeights.Medium),
                AccentSoft,Hover,Transparent,128,30);
            preview.Click += delegate { PreviewSequence(); };
            preview.ToolTip = "在当前窗口重播退出与启动动画，不退出程序";
            SettingsLine(look,"品牌动画",preview);
            Action updatePreview = delegate { preview.IsEnabled = MotionEnabled; };
            foreach (var button in motionOptions.Values) button.Click += delegate { updatePreview(); };
            updatePreview();
            UpdateAppearance();
            saveWarning = Label("", 12, Danger, FontWeights.Normal);
            saveWarning.Visibility = Visibility.Collapsed;
            saveWarning.Margin = new Thickness(0, 6, 0, 0);
            settings.Children.Add(saveWarning);

            AddAppSettings(settings);
            if(DrawingApps.IsSai)BuildProfileSection(settings);
            var keys = SettingsSection(settings, "快捷操作");
            panelKeys = Label(shortcutLabel, 13, Muted, FontWeights.Normal);
            if (!Program.IsPreview) panelKeys.ToolTip = "反引号位于主键盘数字 1 左侧";
            SettingsLine(keys, Program.IsPreview ? "呼出速查窗" : "呼出或收起速查窗", panelKeys);
            quickBrush=Label(BrushPicker.Shortcut,13,Muted,FontWeights.Normal);
            quickBrush.ToolTip="在画布按住组合键，移向画笔后松开。点这里设置选笔环和上一支的快捷键。";
            var editRing=MakeButton("设置环形选笔",quickBrush,AccentSoft,Hover,Transparent,double.NaN,31);
            editRing.Padding=new Thickness(12,0,12,0);
            editRing.Click+=delegate{Navigate("orbit");};
            SettingsLine(keys,"环形选笔",editRing);
            SettingsLine(keys,"保存本地画笔",Label("Ctrl + S",13,Muted,FontWeights.Normal));
            SettingsLine(keys, "速查窗翻页", Label("Alt + 反引号  /  Alt + 1", 13, Muted, FontWeights.Normal));
            SettingsLine(keys, "搜索快捷键", Label("Ctrl + F", 13, Muted, FontWeights.Normal));
            SettingsLine(keys, "保存编辑", Label("Ctrl + Enter", 13, Muted, FontWeights.Normal));
            SettingsLine(keys, "返回或收起", Label("Esc", 13, Muted, FontWeights.Normal));
            var about = SettingsSection(settings, "关于");
            AddUpdatePanel(about);
            var info = Label("每款软件的手册和本地画笔分开保存。个人运笔可跨软件使用。", 12.5, Muted, FontWeights.Normal);
            info.Margin = new Thickness(1, 13, 1, 0);
            info.TextWrapping = TextWrapping.Wrap;
            settings.Children.Add(info);
            return new ScrollViewer { Content = settings, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        }

        private static StackPanel SettingsSection(StackPanel parent, string title)
        {
            var caption = Label(title, 14, Accent, FontWeights.SemiBold);
            caption.Margin = new Thickness(0, 28, 0, 10);
            parent.Children.Add(caption);
            var group = new StackPanel();
            parent.Children.Add(new Border { Background = Surface, BorderBrush = Frame, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(16, 1, 16, 1), Child = group });
            return group;
        }

        private static void SettingsLine(StackPanel parent, string label, FrameworkElement control)
        {
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.VerticalAlignment = VerticalAlignment.Center;
            var grid = new DockPanel { MinHeight = 51 };
            DockPanel.SetDock(control, Dock.Right);
            grid.Children.Add(control);
            var caption = Label(label, 13.5, Ink, FontWeights.Normal);
            caption.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(caption);
            parent.Children.Add(new Border { BorderBrush = Frame, Child = grid,
                BorderThickness = new Thickness(0, parent.Children.Count == 0 ? 0 : 1, 0, 0) });
        }

        private void AddAppearance(Panel holder, string id, string text)
        {
            var pick = MakeButton("主题 " + text, Label(text, 12.5, Ink, FontWeights.Normal),
                Transparent, Hover, Transparent, id == "system" ? 80 : 59, 28);
            pick.Click += delegate { ChooseTheme(id); };
            appearanceOptions.Add(id, pick);
            holder.Children.Add(pick);
        }

        internal void UpdateThemeHint()
        {
            string state=IsDark?"深色":"浅色";
            if(currentPage=="orbit"&&orbitPage!=null)orbitPage.Palette();
            if(AutomationProperties.GetItemStatus(themeButton)==state)return;
            var glyph=GuideIcons.Get(IsDark?"daylight":"theme",IsDark?pollen:Accent,19);
            glyph.RenderTransformOrigin=new Point(.5,.5);
            glyph.RenderTransform=themeTurn;
            themeButton.Content=glyph;
            themeButton.ToolTip = IsDark ? "切换至浅色 · 夜绽" : "切换至深色 · 夜绽";
            AutomationProperties.SetItemStatus(themeButton,state);
        }

        private void ChooseTheme(string id)
        {
            if (preferences.Theme == id) return;
            bool before = IsDark;
            var cover = (id == "system" || (id == "dark") != before) ? CaptureTheme() : null;
            preferences.Theme = id;
            SetPreference(id);
            preferences.Save();
            if (saveWarning != null)
            {
                saveWarning.Text = "本次选择已应用，窗口设置暂时无法写入。";
                saveWarning.Visibility = preferences.SaveError ? Visibility.Visible : Visibility.Collapsed;
            }
            UpdateAppearance();
            UpdateThemeHint();
            if (before == IsDark || !MotionEnabled) return;
            RevealTheme(cover);
            Ease(themeTurn, RotateTransform.AngleProperty, IsDark ? -65 : 65, 0, 260);
            if (sideArtwork.IsVisible) Rise(sideArtwork, 8, .66);
        }

        private void UpdateAppearance()
        {
            UpdatePicker(appearanceOptions,preferences.Theme);
            UpdatePicker(motionOptions,preferences.Motion);
        }
    }
}
