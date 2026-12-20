using System;
using System.IO;
using System.Linq;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private Grid catalogLayer, catalogContent, editorPanel;
        private Border editorShade;
        private TextBlock catalogCount, editorError;
        private TextBox catalogSearch, entryTitle, entryKeys, entryDetail, entryCategory, entryAliases;
        private WrapPanel categoryChoices;
        private StackPanel catalogRows;
        private EmptyState catalogEmpty;
        private ScrollViewer catalogScroll;
        private string catalogCategory;
        private bool updatingCatalog, confirmingDelete;
        private ShortcutEntry editedEntry;
        private UIElement editorFocus, catalogOrigin;
        private static readonly Brush CatalogDrawing = ThemeBrush("#436889", "#A3BDDF");
        private static readonly Brush CatalogSelection = ThemeBrush("#277471", "#96D9CE");
        private static readonly Brush CatalogFill = ThemeBrush("#915F2D", "#EAC59B");
        private static readonly Brush CatalogSeparator = ThemeBrush("#E4ECEC", "#32435B");

        private bool CatalogEditing { get { return editorPanel != null; } }

        private FrameworkElement BuildCatalogPage()
        {
            if (catalogLayer != null) return catalogLayer;
            catalogLayer = new Grid { Background = Paper };
            catalogContent = new Grid {
                MaxWidth = 1120, Margin = new Thickness(36, 23, 36, 0)
            };
            catalogLayer.Children.Add(catalogContent);
            // The dimmer can finish fading after the editor releases keyboard
            // focus. It must never intercept input or hold a second dialog.
            editorShade = new Border { IsHitTestVisible = false, Background = Transparent };
            catalogLayer.Children.Add(editorShade);
            for (int i = 0; i < 3; i++)
                catalogContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            catalogContent.RowDefinitions.Add(new RowDefinition());

            var heading = new DockPanel();
            var addContent = new StackPanel { Orientation = Orientation.Horizontal };
            addContent.Children.Add(GuideIcons.Get("add", OnPrimary, 17));
            var addCaption = Label("新增快捷键", 13, OnPrimary, FontWeights.Medium);
            addCaption.Margin = new Thickness(5, 0, 0, 0);
            addContent.Children.Add(addCaption);
            var add = MakeButton("新增快捷键", addContent, Primary, PrimaryHover, Brushes.Transparent, 119, 36);
            add.Click += delegate { OpenEntryEditor(null, false, add); };
            DockPanel.SetDock(add, Dock.Right);
            heading.Children.Add(add);
            var sync = BuildSaiKeyButton();
            DockPanel.SetDock(sync,Dock.Right);
            heading.Children.Add(sync);
            var searchBox = CatalogSearchBox();
            heading.SizeChanged += delegate {
                searchBox.Width = Math.Max(116,Math.Min(252,heading.ActualWidth-(DrawingApps.IsSai ? 398 : 272)));
            };
            DockPanel.SetDock(searchBox, Dock.Right);
            heading.Children.Add(searchBox);
            var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            title.Children.Add(Label("快捷键", 25, Ink, FontWeights.SemiBold));
            catalogCount = Label("", 13, Muted, FontWeights.Normal);
            title.Children.Add(CountTag(catalogCount));
            heading.Children.Add(title);
            AddAt(catalogContent, heading, 0);

            categoryChoices = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            var choices = new ScrollViewer {
                Content = categoryChoices, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = 76,
                VerticalAlignment = VerticalAlignment.Center, Focusable = false, Margin = new Thickness(0, 17, 0, 13)
            };
            AddAt(catalogContent, choices, 1);

            var labels = CatalogColumns();
            labels.Height = 37;
            string[] columns = { "名称", "快捷键", "用途", "分类" };
            for (int i = 0; i < columns.Length; i++)
                CatalogCell(labels, i, Label(columns[i], 12, Muted, FontWeights.Medium));
            var header = new Border {
                Child = labels, Background = Subtle, CornerRadius = new CornerRadius(5)
            };
            AddAt(catalogContent, header, 2);
            catalogRows = new StackPanel { Margin = new Thickness(0, 0, 0, 24) };
            catalogEmpty = new EmptyState { Margin = new Thickness(0,54,0,34) };
            catalogScroll = new ScrollViewer {
                Content = catalogRows, Focusable = false, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, -16, 0)
            };
            // The list's scrollbar has its own gutter so filtering cannot shift the column headings.
            catalogScroll.ScrollChanged += delegate {
                double right = Math.Max(0, catalogScroll.ViewportWidth - catalogContent.ActualWidth);
                if (Math.Abs(catalogRows.Margin.Right - right) > .5)
                    catalogRows.Margin = new Thickness(0, 0, right, 24);
            };
            AddAt(catalogContent, catalogScroll, 3);
            RebuildCatalogCategories();
            RenderCatalog(true, null);
            return catalogLayer;
        }

        private FrameworkElement CatalogSearchBox()
        {
            var field = new Grid();
            field.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            field.ColumnDefinitions.Add(new ColumnDefinition());
            field.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            field.Children.Add(GuideIcons.Get("search", Muted, 18));
            catalogSearch = CatalogTextBox("搜索快捷键、工具或用途", "");
            catalogSearch.Padding = new Thickness(0);
            Grid.SetColumn(catalogSearch, 1);
            field.Children.Add(catalogSearch);
            var hint = Label("搜索名称、键位或用途", 12.5, Muted, FontWeights.Normal);
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.IsHitTestVisible = false;
            Grid.SetColumn(hint, 1);
            field.Children.Add(hint);
            var keyHint = new Border { Child = Label("Ctrl+F", 11, Muted, FontWeights.Medium),
                Background = Subtle, BorderBrush = Frame, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5), Padding = new Thickness(5, 1, 5, 2),
                Margin = new Thickness(5, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false };
            Grid.SetColumn(keyHint, 2);
            field.Children.Add(keyHint);
            var clear = MakeButton("清除搜索", GuideIcons.Get("close", Muted, 15),
                Brushes.Transparent, Hover, Brushes.Transparent, 26, 26);
            clear.ToolTip = "清除搜索";
            clear.Visibility = Visibility.Collapsed;
            clear.Margin = new Thickness(2, 0, 4, 0);
            clear.Click += delegate { catalogSearch.Clear(); catalogSearch.Focus(); };
            Grid.SetColumn(clear, 2);
            field.Children.Add(clear);
            var shell = new Border {
                Background = Surface, BorderBrush = Frame, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5), Width = 252, Height = 36, Margin = new Thickness(10, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center, Child = field
            };
            shell.MouseLeftButtonDown += delegate { catalogSearch.Focus(); };
            FieldMotion(shell,catalogSearch);
            catalogSearch.TextChanged += delegate {
                bool empty = catalogSearch.Text.Length == 0;
                clear.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                hint.Visibility = keyHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                if (!updatingCatalog && catalogRows != null) RenderCatalog(true, null);
            };
            return shell;
        }

        private void RebuildCatalogCategories()
        {
            var groups = GuideData.Search("").GroupBy(entry => entry.Category).ToList();
            var counts = groups.ToDictionary(group => group.Key, group => group.Count());
            var choices = groups.Select(group => group.Key).ToList();
            if (catalogCategory != null && !choices.Contains(catalogCategory)) catalogCategory = null;
            categoryChoices.Children.Clear();
            choices.Insert(0, null);
            foreach (string category in choices)
            {
                var caption = Label(category ?? "全部", 13, Muted, FontWeights.Normal);
                caption.TextTrimming = TextTrimming.CharacterEllipsis;
                caption.MaxWidth = 122;
                caption.VerticalAlignment = VerticalAlignment.Center;
                var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 12, 0) };
                line.Children.Add(caption);
                if (category != null)
                {
                    var total = Label(counts[category].ToString(), 11.5, Quiet, FontWeights.Medium);
                    total.Margin = new Thickness(6, 1, 0, 0);
                    total.VerticalAlignment = VerticalAlignment.Center;
                    line.Children.Add(total);
                }
                var choice = MakeButton(category == null ? "全部分类" : "筛选" + category + "分类",
                    line, Brushes.Transparent, Hover, Brushes.Transparent, Double.NaN, 31);
                choice.Tag = category;
                choice.Margin = new Thickness(0, 2, 3, 2);
                if (category != null && category.Length > 8) choice.ToolTip = category;
                choice.Click += delegate {
                    if (catalogCategory == category) return;
                    catalogCategory = category;
                    StyleCatalogCategories();
                    RenderCatalog(true, null);
                    CatalogEntrance(catalogRows, 5, 150);
                };
                categoryChoices.Children.Add(choice);
            }
            StyleCatalogCategories();
        }

        private void StyleCatalogCategories()
        {
            foreach (Button b in categoryChoices.Children)
            {
                bool selected = (string)b.Tag == catalogCategory;
                Tint(b, Control.BackgroundProperty, selected ? AccentSoft : Transparent);
                var line = (StackPanel)b.Content;
                var caption = (TextBlock)line.Children[0];
                Tint(caption, TextBlock.ForegroundProperty, selected ? Accent : Muted);
                if (line.Children.Count > 1)
                    Tint((TextBlock)line.Children[1], TextBlock.ForegroundProperty, selected ? Accent : Quiet);
                caption.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
                AutomationProperties.SetItemStatus(b, selected ? "已选择" : "");
            }
        }

        private static Grid CatalogColumns()
        {
            var grid = new Grid { Margin = new Thickness(15, 0, 9, 0) };
            foreach (double weight in new[] { 20d, 18d, 49d, 13d })
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
            grid.ColumnDefinitions[0].MinWidth = 116;
            grid.ColumnDefinitions[1].MinWidth = 108;
            grid.ColumnDefinitions[3].MinWidth = 71;
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            return grid;
        }

        private static void CatalogCell(Grid grid, int column, FrameworkElement content)
        {
            var cell = new Border { Child = content, VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0, 0, column == 4 ? 0 : 10, 0) };
            Grid.SetColumn(cell, column);
            grid.Children.Add(cell);
        }

        private static TextBlock CatalogText(string text, Brush foreground, FontWeight weight)
        {
            var body = Label(text, 13.5, foreground, weight);
            body.TextTrimming = TextTrimming.CharacterEllipsis;
            body.ToolTip = text;
            return body;
        }

        private static FrameworkElement CatalogKeycap(string value)
        {
            var keys = value.Split('+').Select(key => key.Trim()).ToArray();
            if (keys.Length > 4 || keys.Any(key => key.Length == 0 || key.Length > 8)) keys = new[] { value };
            var chord = new WrapPanel { ToolTip = value, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 4) };
            AutomationProperties.SetName(chord, value);
            foreach (string part in keys)
            {
                if (chord.Children.Count > 0)
                {
                    var separator = Label("+", 12, Quiet, FontWeights.Normal);
                    separator.Margin = new Thickness(4, 0, 4, 0);
                    separator.VerticalAlignment = VerticalAlignment.Center;
                    chord.Children.Add(separator);
                }
                var key = Label(part, 12.5, Accent, FontWeights.SemiBold);
                key.TextTrimming = TextTrimming.CharacterEllipsis;
                key.HorizontalAlignment = HorizontalAlignment.Center;
                key.VerticalAlignment = VerticalAlignment.Center;
                chord.Children.Add(new Border { Background = Subtle, BorderBrush = Frame,
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(7, 0, 7, 1), Margin = new Thickness(0, 2, 0, 2),
                    MinWidth = 28, Height = 27, Child = key });
            }
            return chord;
        }

        private static FrameworkElement CatalogTag(string name)
        {
            var color = name == "绘画" ? CatalogDrawing : name == "选区" ? CatalogSelection :
                name == "填色" ? CatalogFill : Quiet;
            var tag = new DockPanel { ToolTip = name };
            tag.Children.Add(new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3),
                Background = color, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
            var text = CatalogText(name, Muted, FontWeights.Normal);
            text.FontSize = 12.5;
            tag.Children.Add(text);
            return tag;
        }

        private static void CatalogEntrance(FrameworkElement view, double distance, int milliseconds)
        {
            if (!MotionEnabled) return;
            var translate = new TranslateTransform();
            view.RenderTransform = translate;
            var duration = TimeSpan.FromMilliseconds(milliseconds);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(distance, 0, duration) {
                EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            view.BeginAnimation(OpacityProperty, new DoubleAnimation(.55, 1, duration) {
                EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        }

        private Border CatalogItemRow(ShortcutEntry item, bool saved)
        {
            var cells = CatalogColumns();
            cells.MinHeight = 52;
            CatalogCell(cells, 0, CatalogText(item.Title, Ink, FontWeights.SemiBold));
            var keycap = CatalogKeycap(item.Keys);
            if (DrawingApps.IsSai)
            {
                keycap.ToolTip = item.Keys + " · 点击设置 SAI2 键位";
                keycap.Cursor = Cursors.Hand;
                keycap.MouseLeftButtonUp += delegate(object sender,MouseButtonEventArgs e) {
                    e.Handled = true;
                    OpenSaiKeys(item,keycap);
                };
            }
            CatalogCell(cells, 1, keycap);
            var description = CatalogText(item.Detail.Length == 0 ? "—" : item.Detail, Muted, FontWeights.Normal);
            description.FontSize = 13;
            description.TextWrapping = TextWrapping.Wrap;
            description.LineHeight = 18;
            description.MaxHeight = 36;
            description.Margin = new Thickness(0, 8, 8, 8);
            var compact = GuideData.CardDetail(item.Detail);
            if (item.Detail.Length > 0 && compact != item.Detail)
            {
                description.SizeChanged += delegate(object sender, SizeChangedEventArgs args) {
                    if (args.WidthChanged) description.Text = args.NewSize.Width < 300 ? compact : item.Detail;
                };
            }
            CatalogCell(cells, 2, description);
            CatalogCell(cells, 3, CatalogTag(item.Category));
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Opacity = 0 };
            var edit = MakeButton("编辑 " + item.Title, GuideIcons.Get("edit", Ink, 17),
                Brushes.Transparent, Hover, Brushes.Transparent, 30, 30);
            var remove = MakeButton("删除 " + item.Title, GuideIcons.Get("delete", Muted, 17),
                Brushes.Transparent, Hover, Brushes.Transparent, 30, 30);
            edit.ToolTip = "编辑 " + item.Title;
            remove.ToolTip = "删除 " + item.Title;
            if (item.Mapping != null)
            {
                remove.Visibility = Visibility.Collapsed;
                edit.ToolTip = "修改或移除命令映射";
            }
            remove.Margin = new Thickness(3, 0, 0, 0);
            edit.Click += delegate { OpenEntryEditor(item, false, edit); };
            remove.Click += delegate { OpenEntryEditor(item, true, remove); };
            actions.Children.Add(edit);
            actions.Children.Add(remove);
            CatalogCell(cells, 4, actions);
            var over = new Grid { Background = Brushes.Transparent };
            var shade = new Border { Background = AccentSoft, CornerRadius = new CornerRadius(5), Opacity = 0,
                Margin = new Thickness(0, 2, 0, 2), IsHitTestVisible = false };
            over.Children.Add(shade);
            over.Children.Add(cells);
            Action refresh = delegate {
                bool reveal = over.IsMouseOver || over.IsKeyboardFocusWithin;
                FadeTo(actions, reveal ? 1 : 0, reveal ? 96 : 130);
                FadeTo(shade, reveal ? 1 : 0, reveal ? 96 : 130);
            };
            over.MouseEnter += delegate { refresh(); };
            over.MouseLeave += delegate { refresh(); };
            over.IsKeyboardFocusWithinChanged += delegate { refresh(); };
            over.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                if (e.ClickCount != 2 || actions.IsMouseOver) return;
                e.Handled = true;
                OpenEntryEditor(item, false, edit);
            };
            var row = new Border { Child = over, BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = CatalogSeparator };
            if (saved)
            {
                RoutedEventHandler show = null;
                show = delegate {
                    row.Loaded -= show;
                    if (!row.IsVisible) return;
                    row.BringIntoView();
                    if (!MotionEnabled || over.IsMouseOver || over.IsKeyboardFocusWithin) return;
                    shade.Opacity = 1;
                    FadeTo(shade, 0, 740);
                };
                row.Loaded += show;
            }
            AutomationProperties.SetName(row, item.Title + "，" + item.Keys + "，" + item.Category);
            return row;
        }

        private void RenderCatalog(bool resetScroll, ShortcutEntry reveal)
        {
            var all = GuideData.Search("");
            var matches = GuideData.Search(catalogSearch.Text);
            if (catalogCategory != null) matches.RemoveAll(entry => entry.Category != catalogCategory);
            bool filtered = catalogCategory != null || !String.IsNullOrWhiteSpace(catalogSearch.Text);
            catalogCount.Text = filtered ? matches.Count + " / " + all.Count : all.Count + " 项";
            if (matches.Count == 0)
            {
                if (!catalogRows.Children.Contains(catalogEmpty))
                {
                    catalogRows.Children.Clear();
                    catalogRows.Children.Add(catalogEmpty);
                }
                if (filtered)
                    catalogEmpty.Show("search", "没有匹配的快捷键", "试试名称、组合键或用途。", "清除筛选", delegate {
                        catalogCategory = null;
                        StyleCatalogCategories();
                        if (catalogSearch.Text.Length > 0) catalogSearch.Clear();
                        else RenderCatalog(true, null);
                        catalogSearch.Focus();
                    });
                else
                    catalogEmpty.Show("keys", "还没有快捷键", "添加后即可在速查窗里查阅。", "新增快捷键",
                        delegate { OpenEntryEditor(null, false, catalogSearch); });
            }
            else catalogRows.Children.Clear();
            foreach (var item in matches)
                catalogRows.Children.Add(CatalogItemRow(item, item == reveal));
            if (resetScroll) catalogScroll.ScrollToTop();
        }

        private void OpenEntryEditor(ShortcutEntry item, bool deleting, UIElement origin)
        {
            if (CatalogEditing || SaiKeySync.Writing) return;
            if (item != null && item.Mapping != null) { OpenSaiKeys(item,origin); return; }
            ProfileSync.Editing = true;
            editedEntry = item;
            confirmingDelete = deleting;
            catalogOrigin = origin;
            catalogContent.IsEnabled = false;
            editorPanel = new Grid { Background = Transparent };
            KeyboardNavigation.SetTabNavigation(editorPanel, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetControlTabNavigation(editorPanel, KeyboardNavigationMode.Cycle);
            catalogLayer.Children.Add(editorPanel);

            var dialog = new Grid { Margin = new Thickness(22, 19, 22, 20) };
            dialog.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            dialog.RowDefinitions.Add(new RowDefinition());
            dialog.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            dialog.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            string heading = deleting ? "删除快捷键" : item == null ? "新增快捷键" : "编辑快捷键";
            var titleBar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var close = MakeButton("关闭对话框", GuideIcons.Get("close", Muted, 18), Brushes.Transparent, Hover,
                Brushes.Transparent, 28, 28);
            close.ToolTip = "关闭  Esc";
            close.Click += delegate { CloseEntryEditor(false, null); };
            DockPanel.SetDock(close, Dock.Right);
            titleBar.Children.Add(close);
            titleBar.Children.Add(new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(5),
                Child = GuideIcons.Get(deleting ? "delete" : "keyboard", deleting ? Danger : Accent, 19),
                Background = deleting ? Subtle : AccentSoft, Margin = new Thickness(0, 0, 10, 0) });
            var editorTitle = Label(heading, 18, Ink, FontWeights.SemiBold);
            editorTitle.VerticalAlignment = VerticalAlignment.Center;
            titleBar.Children.Add(editorTitle);
            AddAt(dialog, titleBar, 0);

            var fields = new StackPanel();
            if (deleting)
            {
                var prompt = Label("从手册中删除「" + item.Title + "」？", 14, Ink, FontWeights.Normal);
                prompt.TextWrapping = TextWrapping.Wrap;
                prompt.Margin = new Thickness(0, 5, 0, 8);
                fields.Children.Add(prompt);
                var info = Label(item.Sources != null ? "这条工具键将在本配置中隐藏。SAI2 设置和历史统计会保留。" :
                    "已记录的使用次数会保留，"+DrawingApps.Name+" 里的按键设置也不会改变。", 13, Muted, FontWeights.Normal);
                info.TextWrapping = TextWrapping.Wrap;
                fields.Children.Add(info);
            }
            else
            {
                var firstRow = new Grid();
                firstRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
                firstRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
                var nameColumn = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
                var keyColumn = new StackPanel();
                firstRow.Children.Add(nameColumn);
                Grid.SetColumn(keyColumn, 1);
                firstRow.Children.Add(keyColumn);
                fields.Children.Add(firstRow);
                entryTitle = AddEntryField(nameColumn, "名称", "名称", item == null ? "" : item.Title);
                entryKeys = AddEntryField(keyColumn, "快捷键", "快捷键", item == null ? "" : item.Keys);
                entryKeys.IsReadOnly = item != null && item.Synced;
                entryDetail = AddEntryField(fields, "用途", "用途", item == null ? "" : item.Detail);
                entryDetail.TextWrapping = TextWrapping.Wrap;
                entryDetail.MinHeight = 61;
                entryDetail.MaxHeight = 92;
                entryDetail.VerticalContentAlignment = VerticalAlignment.Top;
                entryDetail.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                entryCategory = AddEntryField(fields, "分类", "分类", item == null ? catalogCategory ?? "自定义" : item.Category);
                entryAliases = AddEntryField(fields, "搜索别名（选填）", "搜索别名", item == null ? "" : item.Aliases);
                var hint = Label(DrawingApps.IsSai ? (entryKeys.IsReadOnly ?
                    "这个按键已同步。点「SAI2 键位」改键，点「保存」更新手册说明。" :
                    "保存只更新手册。点「SAI2 键位」修改工具键或设置命令映射。") :
                    "仅更新本机手册。实际键位请在 "+DrawingApps.Name+" 中设置。", 12, Muted, FontWeights.Normal);
                hint.Margin = new Thickness(0, 9, 0, 0);
                hint.TextWrapping = TextWrapping.Wrap;
                fields.Children.Add(hint);
            }
            var scroller = new ScrollViewer {
                Content = fields, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false
            };
            AddAt(dialog, scroller, 1);
            editorError = Label("", 12.5, Danger, FontWeights.Medium);
            editorError.TextWrapping = TextWrapping.Wrap;
            editorError.Margin = new Thickness(0, 10, 0, 0);
            editorError.Visibility = Visibility.Collapsed;
            AddAt(dialog, editorError, 2);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 20, 0, 0) };
            var cancel = MakeButton(deleting ? "取消删除" : "取消编辑", Label("取消", 13, Ink, FontWeights.Medium),
                Surface, Hover, Frame, 70, 34);
            var accept = MakeButton(deleting ? "确认删除" : "保存快捷键",
                Label(deleting ? "删除" : "保存", 13, deleting ? Brushes.White : OnPrimary, FontWeights.SemiBold),
                deleting ? Brushes.Firebrick : Primary, deleting ? Brushes.DarkRed : PrimaryHover, Brushes.Transparent, 76, 34);
            cancel.ToolTip = "Esc";
            if (!deleting) accept.ToolTip = "Ctrl + Enter";
            accept.Margin = new Thickness(8, 0, 0, 0);
            cancel.Click += delegate { CloseEntryEditor(false, null); };
            accept.Click += delegate { CommitEntryEdit(); };
            if (!deleting && DrawingApps.IsSai)
            {
                var setupKeys = ProfileButton("设置 SAI2 键位",111,false,delegate {
                    int key;
                    if (item == null || !ShortcutUsage.TryParseChord(entryKeys.Text,out key) || key == item.Chord) key = 0;
                    CloseEntryEditor(false,null);
                    OpenSaiKeys(item,origin,key);
                });
                setupKeys.Margin = new Thickness(0,0,12,0);
                Action update = delegate {
                    int key;
                    setupKeys.IsEnabled = entryTitle.Text == (item == null ? "" : item.Title) &&
                        entryDetail.Text == (item == null ? "" : item.Detail) &&
                        entryAliases.Text == (item == null ? "" : item.Aliases) &&
                        entryCategory.Text == (item == null ? catalogCategory ?? "自定义" : item.Category) &&
                        (item != null ? ShortcutUsage.TryParseChord(entryKeys.Text,out key) : entryKeys.Text.Length == 0);
                    setupKeys.ToolTip = setupKeys.IsEnabled ? "打开 SAI2 键位设置" : "请先保存手册中的改动，再点击键帽设置 SAI2 键位。";
                };
                foreach (var input in new[] { entryTitle,entryDetail,entryAliases,entryCategory,entryKeys })
                    input.TextChanged += delegate { update(); };
                ToolTipService.SetShowOnDisabled(setupKeys,true);
                buttons.Children.Add(setupKeys);
            }
            buttons.Children.Add(cancel);
            buttons.Children.Add(accept);
            AddAt(dialog, buttons, 3);

            var shell = new Border { Child = dialog, Background = Surface, BorderBrush = Frame, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9), MaxWidth = deleting ? 414 : 498, Margin = new Thickness(24),
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(shell, heading);
            editorPanel.Children.Add(shell);
            editorPanel.GotKeyboardFocus += delegate(object sender, KeyboardFocusChangedEventArgs e) {
                if (e.NewFocus is UIElement) editorFocus = (UIElement)e.NewFocus;
            };
            Tint(editorShade, Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(82, 15, 23, 43)), 135);
            CatalogEntrance(shell, 10, 185);
            editorFocus = deleting ? (UIElement)cancel : entryTitle;
            FocusCatalogEditor();
        }

        private static TextBox CatalogTextBox(string name, string content)
        {
            var text = new TextBox {
                Text = content ?? "", FontSize = 13.5, Foreground = Ink, Background = Brushes.Transparent,
                BorderThickness = new Thickness(0), Padding = new Thickness(9, 6, 9, 6),
                MinHeight = 33, VerticalContentAlignment = VerticalAlignment.Center, CaretBrush = Ink,
                SelectionBrush = Selection, FocusVisualStyle = null
            };
            AutomationProperties.SetName(text, name);
            return text;
        }

        private static TextBox AddEntryField(Panel fields, string caption, string name, string value)
        {
            var label = Label(caption, 12.5, Ink, FontWeights.Medium);
            label.Margin = new Thickness(0, 10, 0, 5);
            fields.Children.Add(label);
            var field = CatalogTextBox(name, value);
            var shell = new Border { Child = field, Background = Paper, BorderBrush = Frame,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5) };
            FieldMotion(shell,field);
            fields.Children.Add(shell);
            return field;
        }

        private void FocusCatalogEditor()
        {
            if (!CatalogEditing || editorFocus == null || editorPanel.IsKeyboardFocusWithin) return;
            if (editorFocus.IsVisible && editorFocus.Focus()) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate {
                if (CatalogEditing && editorPanel.IsVisible && editorFocus != null && !editorPanel.IsKeyboardFocusWithin)
                    editorFocus.Focus();
            }));
        }

        private bool HandleCatalogKey(Key key, ModifierKeys modifiers)
        {
            if (keySheet != null) return keySheet.Handle(key,modifiers);
            if (CatalogEditing)
            {
                if (key == Key.Escape) { CloseEntryEditor(false, null); return true; }
                if (!confirmingDelete && key == Key.Enter && modifiers == ModifierKeys.Control)
                {
                    CommitEntryEdit();
                    return true;
                }
                return false;
            }
            if (modifiers == ModifierKeys.Control && key == Key.F)
            {
                catalogSearch.Focus();
                catalogSearch.SelectAll();
                return true;
            }
            if (key == Key.Escape && catalogSearch.Text.Length > 0)
            {
                catalogSearch.Clear();
                catalogSearch.Focus();
                return true;
            }
            if (key == Key.Escape && catalogCategory != null)
            {
                catalogCategory = null;
                StyleCatalogCategories();
                RenderCatalog(true, null);
                return true;
            }
            return false;
        }

        private void CommitEntryEdit()
        {
            if (!CatalogEditing || keySheet != null) return;
            ShortcutEntry changed = null;
            try
            {
                if (confirmingDelete)
                    GuideData.DeleteEntry(editedEntry);
                else
                    changed = GuideData.SaveEntry(editedEntry, entryCategory.Text, entryKeys.Text, entryTitle.Text,
                        entryDetail.Text, entryAliases.Text);
            }
            catch (Exception ex)
            {
                if (!(ex is ArgumentException || ex is InvalidOperationException || ex is IOException ||
                      ex is UnauthorizedAccessException || ex is SecurityException)) throw;
                editorError.Text = ex.Message;
                editorError.Visibility = Visibility.Visible;
                CatalogEntrance(editorError, 3, 110);
                if (!confirmingDelete && String.IsNullOrWhiteSpace(entryTitle.Text)) entryTitle.Focus();
                else if (!confirmingDelete && String.IsNullOrWhiteSpace(entryKeys.Text)) entryKeys.Focus();
                return;
            }
            CloseEntryEditor(true, changed);
        }

        private void CloseEntryEditor(bool committed, ShortcutEntry changed)
        {
            if (!CatalogEditing) return;
            bool refresh = committed || editorError.Visibility == Visibility.Visible;
            var origin = catalogOrigin;
            catalogLayer.Children.Remove(editorPanel);
            Tint(editorShade, Border.BackgroundProperty, Transparent, 120);
            catalogContent.IsEnabled = true;
            editorPanel = null;
            ProfileSync.Editing = false;
            editorFocus = catalogOrigin = null;
            editedEntry = null;
            entryTitle = entryKeys = entryDetail = entryCategory = entryAliases = null;
            editorError = null;
            if (refresh)
            {
                updatingCatalog = true;
                try
                {
                    // Keep the user's filter when the saved shortcut is still in its results.
                    if (changed != null)
                    {
                        if (catalogCategory != null && catalogCategory != changed.Category)
                            catalogCategory = changed.Category;
                        if (!GuideData.Search(catalogSearch.Text).Contains(changed)) catalogSearch.Clear();
                    }
                    RebuildCatalogCategories();
                }
                finally { updatingCatalog = false; }
                RenderCatalog(false, changed);
            }
            if (!refresh && origin != null && origin.IsVisible) origin.Focus();
            else catalogSearch.Focus();
        }
    }
}
