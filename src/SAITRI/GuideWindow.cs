using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace AtriKeys
{
    internal abstract partial class SaitriWindow
    {
        protected static readonly FontFamily QuickKeyFont = new FontFamily("Consolas, Segoe UI, Microsoft YaHei UI");

        protected static string QuickPageNumber(int page, int count)
        {
            return page.ToString("00") + " / " + count.ToString("00");
        }

        // Mouse, wheel and keyboard turns share a directional cue. Only the
        // number moves so paging buttons and pen selection slots stay fixed.
        protected static void PageCue(TextBlock number, int direction)
        {
            if (!MotionEnabled || !number.IsVisible) return;
            var offset = new TranslateTransform();
            number.RenderTransform = offset;
            offset.BeginAnimation(TranslateTransform.XProperty, Tween(5 * direction, 0, 155, false));
        }

        protected static Brush QuickSurface()
        {
            var wash = new LinearGradientBrush { EndPoint = new Point(0, 1.3) };
            foreach (var tone in new[] { Surface, Side })
            {
                var stop = new GradientStop { Offset = wash.GradientStops.Count };
                BindingOperations.SetBinding(stop, GradientStop.ColorProperty, new Binding("Color") { Source = tone });
                wash.GradientStops.Add(stop);
            }
            return wash;
        }
    }

    internal sealed partial class GuideWindow : SaitriWindow
    {
        private static void ApplyTheme(bool dark) { SetPalette(dark); }
        internal event Action WorkspaceRequested;
        private string activeApp=DrawingApps.Id;
        internal void RefreshGuide()
        {
            if(activeApp!=DrawingApps.Id)
            {
                activeApp=DrawingApps.Id;
                positionRestored=false;
                FinishPageSlide();
                SetGuideBrand();
                var saved=NavigationPosition.Read();
                search.Text=saved.Query;
                unfilteredPage=saved.UnfilteredPage;
                page=saved.Page;
                RefreshAfterEdit();
                positionRestored=true;
                return;
            }
            RefreshAfterEdit(); RememberPosition();
        }

        private void SetGuideBrand()
        {
            workspace.Text = DrawingApps.IsSai ? "SAI2" : DrawingApps.Current.Mark;
            workspace.ToolTip = DrawingApps.Name;
        }

        private const double SlideDistance = 24;
        private const double CardHeight = 61;
        private readonly Border outline;
        private readonly TranslateTransform panelOffset = new TranslateTransform();
        private int transitionVersion;
        private readonly Grid surface = new Grid();
        private readonly Grid hero = new Grid();
        private readonly StackPanel identity = new StackPanel { Orientation=Orientation.Horizontal,
            VerticalAlignment=VerticalAlignment.Center, Background=Transparent };
        private readonly TextBlock workspace = Label("",12,Muted,FontWeights.SemiBold);
        private UIElement wordmark;
        private readonly TextBox search = new TextBox();
        private readonly TextBlock placeholder = new TextBlock();
        private readonly TextBlock matchCount = new TextBlock();
        private readonly TextBlock pageNumber = new TextBlock();
        private readonly ScaleTransform pageMeter = new ScaleTransform(0,1);
        private StackPanel rows = new StackPanel();
        private ScrollViewer viewport;
        private readonly Button previous;
        private readonly Button next;
        private readonly Button clear;
        private List<ShortcutEntry> results = new List<ShortcutEntry>();
        private int page;
        private int pageSize = 4;
        private int unfilteredPage;
        private string activeQuery = "";
        private bool positionRestored;

        public event Action DismissRequested;

        public GuideWindow()
        {
            RefreshTheme();
            Width = 350;
            Height = 530;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = true;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = GuideTypography.Display;
            InstallToolTipStyle();
            InstallScrollBarStyle();
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);

            surface.Background = QuickSurface();
            var layers = new Grid { ClipToBounds = true };
            SequenceHost = layers;
            layers.Children.Add(surface);
            layers.Children.Add(pixi);
            outline = new Border {
                CornerRadius = new CornerRadius(9), BorderBrush = OutlineBrush,
                BorderThickness = new Thickness(1), Background = Surface, Child = layers,
                RenderTransform = panelOffset
            };
            Content = outline;
            SetTransitionHidden();
            layers.SizeChanged += delegate {
                layers.Clip = new RectangleGeometry(new Rect(layers.RenderSize), 8, 8);
            };
            surface.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            surface.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            surface.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            surface.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            BuildHeader();
            AddAt(surface, hero, 0);

            var searchGrid = new Grid();
            var searchBox = new Border {
                Height = 36, CornerRadius = new CornerRadius(5), Background = Subtle,
                BorderBrush = Transparent, BorderThickness = new Thickness(1), Child = searchGrid
            };
            searchBox.Margin = new Thickness(19, 3, 19, 8);
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(35) });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition());
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var lens = GuideIcons.Get("search", Muted, 16);
            Grid.SetColumn(lens, 0);
            searchGrid.Children.Add(lens);
            search.FontFamily = FontFamily;
            search.FontSize = 13;
            search.Foreground = Ink;
            search.Background = Brushes.Transparent;
            search.CaretBrush = Ink;
            search.SelectionBrush = Selection;
            search.BorderThickness = new Thickness(0);
            search.FocusVisualStyle = null;
            search.VerticalContentAlignment = VerticalAlignment.Center;
            search.Padding = new Thickness(0, 0, 4, 0);
            AutomationProperties.SetName(search, "搜索快捷键、工具或用途");
            Grid.SetColumn(search, 1);
            searchGrid.Children.Add(search);
            placeholder.Text = "搜索快捷键或用途";
            placeholder.Foreground = Muted;
            placeholder.FontSize = 13;
            placeholder.IsHitTestVisible = false;
            placeholder.TextTrimming = TextTrimming.CharacterEllipsis;
            placeholder.Margin = new Thickness(2,0,0,0);
            placeholder.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(placeholder, 1);
            searchGrid.Children.Add(placeholder);
            clear = MakeButton("清除搜索", GuideIcons.Get("close", Muted, 15),
                Brushes.Transparent, Hover, Brushes.Transparent, 27, 27);
            clear.Margin = new Thickness(1, 0, 6, 0);
            clear.Click += delegate { search.Clear(); FocusSearch(false); };
            Grid.SetColumn(clear, 2);
            searchGrid.Children.Add(clear);
            FieldMotion(searchBox,search);
            search.IsKeyboardFocusWithinChanged += delegate {
                FadeTo(lens, search.IsKeyboardFocusWithin ? 1 : .78);
            };
            search.TextChanged += delegate { SearchChanged(); };
            AddAt(surface, searchBox, 1);

            matchCount.FontSize = 11.5;
            matchCount.Foreground = Muted;
            matchCount.VerticalAlignment = VerticalAlignment.Center;
            matchCount.Margin = new Thickness(4, 0, 10, 0);
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(matchCount, 2);
            Grid.SetColumn(clear, 3);
            searchGrid.Children.Add(matchCount);
            var listFrame = new Border {
                Child = BuildPageStage(), Margin = new Thickness(19, 0, 19, 0)
            };
            AddAt(surface, listFrame, 2);

            var footer = new Grid { Margin = new Thickness(15, 7, 15, 7), Height = 32 };
            previous = PageButton(-1);
            next = PageButton(1);
            pageNumber.FontFamily = QuickKeyFont;
            pageNumber.FontSize = 12;
            pageNumber.Foreground = Muted;
            pageNumber.VerticalAlignment = VerticalAlignment.Center;
            pageNumber.HorizontalAlignment = HorizontalAlignment.Center;
            footer.Children.Add(previous);
            footer.Children.Add(pageNumber);
            footer.Children.Add(next);
            var footerBox = new Grid();
            footerBox.Children.Add(footer);
            var track = new Grid { VerticalAlignment = VerticalAlignment.Top, Height = 1,
                Margin = new Thickness(19,0,19,0), IsHitTestVisible = false, Background = Frame };
            track.Children.Add(new Border { Background = Accent, RenderTransform = pageMeter, Opacity = .55 });
            footerBox.Children.Add(track);
            AddAt(surface, footerBox, 3);

            PreviewKeyDown += HandleKeys;
            ConnectMotion();
            SizeChanged += delegate { FitPage(); };
            SearchChanged();
        }

        private Button PageButton(int direction)
        {
            bool back = direction < 0;
            var contents = new StackPanel { Orientation = Orientation.Horizontal };
            var arrow = GuideIcons.Get(back ? "chevron-left" : "chevron-right", Muted, 16);
            var caption = Label(back ? "PgUp" : "PgDn",12,Muted,FontWeights.Normal);
            caption.FontFamily = QuickKeyFont;
            caption.VerticalAlignment = VerticalAlignment.Center;
            if (back) contents.Children.Add(arrow);
            contents.Children.Add(caption);
            if (!back) contents.Children.Add(arrow);
            var button = MakeButton(back ? "上一页" : "下一页", contents, Transparent, Hover, Transparent, 58, 30);
            button.HorizontalAlignment = back ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            button.ToolTip = back ? "上一页   PgUp  或  Alt + `（数字 1 左侧）" : "下一页   PgDn  或  Alt + 1";
            ToolTipService.SetShowOnDisabled(button, true);
            button.Click += delegate { ChangePage(direction); FocusSearch(false); };
            return button;
        }

        private void BuildHeader()
        {
            hero.Height = 60;
            hero.ColumnDefinitions.Add(new ColumnDefinition());
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            identity.Margin = new Thickness(19,5,4,0);
            identity.Children.Add(GuideIcons.Get("mark", Accent, 25));
            wordmark = new Border { Margin = new Thickness(8,0,0,0), Child = GuideIcons.Wordmark(Accent, 89),
                VerticalAlignment = VerticalAlignment.Center };
            identity.Children.Add(wordmark);
            var title = Label("速查", 17, Ink, FontWeights.Normal);
            title.FontFamily = GuideTypography.Title;
            title.Margin = new Thickness(10,0,0,0);
            title.VerticalAlignment = VerticalAlignment.Center;
            identity.Children.Add(title);
            SetHotkeyLabel(NativeHost.PanelShortcut);
            hero.Children.Add(identity);

            SetGuideBrand();
            workspace.VerticalAlignment = VerticalAlignment.Center;
            workspace.Foreground = Accent;
            var badge = new Border { Child = workspace, Background = AccentSoft, CornerRadius = new CornerRadius(5),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,5,7,0), Padding = new Thickness(7,3,7,3) };
            Grid.SetColumn(badge, 1);
            hero.Children.Add(badge);

            var expand = MakeButton("打开主窗口", GuideIcons.Get("expand", Ink, 16),
                Transparent, Hover, Transparent, 29, 29);
            expand.Margin = new Thickness(0,5,1,0);
            expand.ToolTip = "打开主窗口";
            expand.Click += delegate {
                var handler = WorkspaceRequested;
                if (handler != null) handler();
            };
            Grid.SetColumn(expand, 2);
            hero.Children.Add(expand);

            var close = MakeButton("收起速查", GuideIcons.Get("close", Muted, 16),
                Transparent, Hover, Transparent, 29, 29);
            close.Margin = new Thickness(0,5,11,0);
            close.ToolTip = "收起速查   Esc";
            close.Click += delegate { RequestDismiss(); };
            Grid.SetColumn(close, 3);
            hero.Children.Add(close);
        }

        public void SetTransitionHidden()
        {
            transitionVersion++;
            SetTransitionPose(0);
        }

        internal void ConcealForStudio(Action hide)
        {
            // A layered HWND can present its last committed bitmap as soon as Show()
            // runs. Hiding in the same dispatcher turn would cache the opaque guide.
            IsHitTestVisible = false;
            SkipIntro();
            AnimateTransition(false,hide);
        }

        private void SetTransitionPose(double opacity)
        {
            panelTrack.Stop();
            outline.Opacity = opacity;
            panelOffset.X = SlideDistance * (1 - opacity);
        }

        // Rendering is raised before WPF sends this frame to the composition thread.
        // Run the continuation after that render pass, with the transparent pose still in place.
        private void AfterTransparentFrame(int version, Action continuation)
        {
            EventHandler rendered = null;
            rendered = delegate {
                CompositionTarget.Rendering -= rendered;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
                    if (version == transitionVersion) continuation();
                }));
            };
            CompositionTarget.Rendering += rendered;
        }

        internal void RevealAfterLayout()
        {
            int version = ++transitionVersion;
            AfterTransparentFrame(version, delegate { AnimateTransition(true, null); });
        }

        public void AnimateTransition(bool opening, Action completed)
        {
            int version = ++transitionVersion;
            double targetOpacity = opening ? 1 : 0;
            double targetX = opening ? 0 : SlideDistance;
            double fromOpacity = outline.Opacity;
            double fromX = panelOffset.X;
            double distance = Math.Max(Math.Abs(targetOpacity - fromOpacity),
                                       Math.Abs(targetX - fromX) / SlideDistance);
            Action finish = delegate {
                if (version != transitionVersion) return;
                SetTransitionPose(targetOpacity);
                if (opening) pixi.AllowInitialization();
                if (completed == null) return;
                if (opening) completed();
                else AfterTransparentFrame(version, completed);
            };
            if (distance < .001 || !MotionEnabled)
            {
                finish();
                return;
            }

            double milliseconds = Math.Max(48, (opening ? 265 : 181) * Math.Sqrt(distance));
            panelTrack.Play(milliseconds, progress=>{
                double portion=opening ? 1-progress : progress;
                double slide=opening ? 1-portion*portion*portion*portion : portion*portion*(1.4-.4*portion);
                double fade=opening ? 1-portion*portion : progress*progress*(3-2*progress);
                panelOffset.X=fromX+(targetX-fromX)*slide;
                outline.Opacity=fromOpacity+(targetOpacity-fromOpacity)*fade;
            },finish);
        }

        public void PrepareForShow()
        {
            RefreshTheme();
            if (!positionRestored)
            {
                var saved = NavigationPosition.Read();
                FitPage();
                search.Text = saved.Query;
                unfilteredPage = saved.UnfilteredPage;
                page = saved.Page;
                RefreshAfterEdit();
                positionRestored = true;
            }
            FocusSearch(search.Text.Length > 0);
        }

        internal void RememberPosition()
        {
            if (!positionRestored) return;
            new NavigationPosition { Query = search.Text, Page = page, UnfilteredPage = unfilteredPage }.Write();
        }

        public void SetHotkeyLabel(string value)
        {
            string shortcut = String.IsNullOrWhiteSpace(value) ? "双击托盘图标" : value;
            identity.ToolTip = shortcut == NativeHost.PanelShortcut
                ? "呼出或收起速查   " + shortcut + "（数字 1 左侧）" : shortcut + "打开速查";
            AutomationProperties.SetName(identity, "SAITRI 速查");
            AutomationProperties.SetAcceleratorKey(identity, shortcut);
        }

        internal void FocusSearch(bool selectAll)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate {
                if (!IsVisible || !IsActive || !IsHitTestVisible) return;
                search.Focus();
                Keyboard.Focus(search);
                if (selectAll) search.SelectAll();
            }));
        }

        private void HandleKeys(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            var modifiers = Keyboard.Modifiers;
            if (key == Key.Escape)
            {
                e.Handled = true;
                RequestDismiss();
            }
            else if (modifiers == ModifierKeys.Control && key == Key.F)
            {
                e.Handled = true;
                FocusSearch(true);
            }
            else
            {
                int delta = PageDirection(key, modifiers);
                if (delta == 0) return;
                e.Handled = true;
                // Releasing Ctrl first after toggling must not repeat Alt + ` into the guide.
                if (!e.IsRepeat || modifiers == ModifierKeys.None) ChangePage(delta);
            }
        }

        internal static int PageDirection(Key key, ModifierKeys modifiers)
        {
            if (modifiers == ModifierKeys.Alt)
                return key == Key.Oem3 ? -1 : key == Key.D1 ? 1 : 0;
            if (modifiers == ModifierKeys.None)
                return key == Key.PageUp ? -1 : key == Key.PageDown ? 1 : 0;
            return 0;
        }

        private void RequestDismiss()
        {
            var handler = DismissRequested;
            if (handler != null) handler();
        }

        private void FitPage()
        {
            double height = ActualHeight;
            if (height <= 0) return;
            hero.Height = height < 420 ? 44 : 60;
            wordmark.Visibility = ActualWidth < 321 ? Visibility.Collapsed : Visibility.Visible;
            // Allow for the search field, pager, outline and DPI rounding.
            int size = Math.Max(1, Math.Min(6, (int)((height - hero.Height - 98) / CardHeight)));
            if (size == pageSize) return;
            pageSize = size;
            RenderPage();
        }

        private void SearchChanged()
        {
            string query = search.Text.Trim();
            if (query != activeQuery)
            {
                if (activeQuery.Length == 0) unfilteredPage = page;
                page = query.Length == 0 ? unfilteredPage : 0;
                activeQuery = query;
            }
            RefreshAfterEdit();
            if(IsVisible && MotionEnabled && outline.Opacity>.98)
            {
                LaunchResults();
                if(motionActive && pixi.IsSceneActive)pixi.Play("search");
            }
        }

        private void RefreshAfterEdit()
        {
            results = GuideData.Search(activeQuery);
            bool hasInput = search.Text.Length > 0;
            placeholder.Visibility = hasInput ? Visibility.Collapsed : Visibility.Visible;
            clear.Visibility = hasInput ? Visibility.Visible : Visibility.Collapsed;
            matchCount.Text = results.Count + " 项";
            matchCount.Visibility = hasInput ? Visibility.Visible : Visibility.Collapsed;
            matchCount.Foreground = results.Count > 0 ? Accent : Muted;
            matchCount.Margin = new Thickness(4, 0, 3, 0);
            RenderPage();
        }

        private void ChangePage(int delta)
        {
            int updated = Math.Max(0, Math.Min(PageCount - 1, page + delta));
            if (updated == page) return;
            TurnToPage(updated);
            PageCue(pageNumber, delta);
            RememberPosition();
        }

        private int PageCount { get { return Math.Max(1, (results.Count + pageSize - 1) / pageSize); } }

        private void RenderPage()
        {
            FinishPageSlide();
            RenderPageContents();
        }

        private void RenderPageContents()
        {
            rows.Children.Clear();
            page = Math.Max(0, Math.Min(page, PageCount - 1));
            if (activeQuery.Length == 0) unfilteredPage = page;
            if (results.Count == 0)
            {
                var empty = new StackPanel { Margin = new Thickness(12, pageSize >= 4 ? 38 : 10, 12, 10) };
                if (pageSize >= 3)
                    empty.Children.Add(new Image { Source = Stationery.Plates[activeQuery.Length == 0 ? "keys" : "search"],
                        Width = 127, Height = 74, Margin = new Thickness(0, 0, 0, 12), IsHitTestVisible = false });
                var message = Label(activeQuery.Length == 0 ? "暂无快捷键" : "没有匹配的快捷键", 15, Ink, FontWeights.SemiBold);
                message.HorizontalAlignment = HorizontalAlignment.Center;
                empty.Children.Add(message);
                var reset = MakeButton("清除搜索", Label("清除搜索", 12, Ink, FontWeights.Medium),
                    Surface, Hover, Frame, 82, 29);
                reset.Margin = new Thickness(0, 11, 0, 0);
                reset.HorizontalAlignment = HorizontalAlignment.Center;
                reset.Click += delegate { search.Clear(); FocusSearch(false); };
                if (activeQuery.Length != 0) empty.Children.Add(reset);
                rows.Children.Add(empty);
            }
            int start = page * pageSize;
            int end = Math.Min(results.Count, start + pageSize);
            for (int i = start; i < end; i++) rows.Children.Add(MakeCard(results[i],i+1 < end));
            previous.IsEnabled = page > 0;
            next.IsEnabled = page + 1 < PageCount;
            pageNumber.Text = results.Count == 0 ? QuickPageNumber(0,0) : QuickPageNumber(page+1,PageCount);
            EaseGuide(pageMeter,ScaleTransform.ScaleXProperty,results.Count==0?0:(page+1.0)/PageCount,210);
            viewport.ScrollToTop();
        }

        private Border MakeCard(ShortcutEntry item,bool divider)
        {
            bool match = activeQuery.Length > 0 && (results.Count == 1 ||
                item.KeySearch == GuideData.Normalize(activeQuery).Replace(" ", ""));
            var body = new Grid();
            var card = new Border { Child = body, Height = CardHeight, Background = Transparent };
            if(divider)body.Children.Add(new Border{Height=1,VerticalAlignment=VerticalAlignment.Bottom,
                Background=Frame,Opacity=.5,Margin=new Thickness(10,0,9,0),IsHitTestVisible=false});
            var highlight = new Border {
                Background = AccentSoft, Opacity = match ? 1 : 0, CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(2,0,0,0), BorderBrush = Accent,
                Margin = new Thickness(0,1,0,1), IsHitTestVisible = false
            };
            body.Children.Add(highlight);
            var layout = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10,3,9,3) };
            layout.ColumnDefinitions.Add(new ColumnDefinition());
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = Label(item.Title, 14, match ? Accent : Ink, FontWeights.SemiBold);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.ToolTip = item.Title;
            text.Children.Add(name);
            var description = Label(GuideData.CardDetail(item.Detail), 12, Muted, FontWeights.Normal);
            description.ToolTip = item.Detail;
            if (String.IsNullOrWhiteSpace(description.Text)) description.Visibility = Visibility.Collapsed;
            description.Margin = new Thickness(0, 2, 0, 0);
            description.LineHeight = 16;
            description.MaxHeight = 32;
            description.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            description.TextTrimming = TextTrimming.CharacterEllipsis;
            description.TextWrapping = TextWrapping.Wrap;
            text.Children.Add(description);
            layout.Children.Add(text);

            var keycap = QuickChord(item.Keys);
            KeyState(keycap,match,false);
            Grid.SetColumn(keycap, 1);
            layout.Children.Add(keycap);
            body.Children.Add(layout);

            card.MouseEnter += delegate {
                if (!match)
                {
                    Tint(name, TextBlock.ForegroundProperty, Accent);
                    FadeTo(highlight, 1);
                }
                KeyState(keycap,true,true);
            };
            card.MouseLeave += delegate {
                if (!match)
                {
                    Tint(name, TextBlock.ForegroundProperty, Ink);
                    FadeTo(highlight, 0, 145);
                }
                KeyState(keycap,match,false);
            };
            AutomationProperties.SetName(card, item.Title + "，" + item.Keys + "，" + item.Detail);
            return card;
        }

    }
}
