using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
        private ScrollViewer usageScroll;
        private StackPanel usageBody, usageRows, usageTop, annualPanel, usageBottom;
        private TextBlock usageStatus, usageTitle, usageRangeLabel, usageTotal, detailTotals;
        private TextBox rankSearch;
        private Button usageBack;
        private Border periodSelector;
        private readonly Dictionary<UsagePeriod, Button> usagePeriods = new Dictionary<UsagePeriod, Button>();
        private UsagePeriod usagePeriod = UsagePeriod.Week;
        private UsageSnapshot displayedUsage;
        private string usageApp;
        private bool usageDetails;
        private enum ActivityView { Daily, Weekly, Cumulative, Calendar }
        private ActivityView activityView = ActivityView.Daily;
        private int trendPage;
        private DateTime? usageMonth, detailStart, detailEnd;
        private string detailCategory, detailQuery = "";
        private double overviewOffset;
        private List<UsageKeyMetric> detailMetrics;
        private bool animateUsage;
        private readonly MotionTrack metricRoll = new MotionTrack();
        private readonly TextBlock[] metricLabels = new TextBlock[5];
        private readonly decimal[] metricTargets = new decimal[5], metricValues = new decimal[5];
        private static readonly Brush[] categoryColors = {
            Accent, ThemeBrush("#557192", "#8EADD7"), ThemeBrush("#716493", "#C3B5E2"),
            ThemeBrush("#995F37", "#DEBC94"), ThemeBrush("#7A8360", "#A9C494")
        };

        private FrameworkElement BuildStatisticsPage()
        {
            if (usageScroll != null) return usageScroll;
            var root = new StackPanel { MaxWidth = 1120, Margin = new Thickness(36, 23, 36, 28) };
            usageScroll = new ScrollViewer {
                Content = root, Focusable = false, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            usageScroll.IsVisibleChanged += delegate { if (!usageScroll.IsVisible) FinishMetrics(); };
            var header = new DockPanel();
            var periods = new StackPanel { Orientation = Orientation.Horizontal };
            AddUsagePeriod(periods, UsagePeriod.Today, "今天", "查看今日统计", 51);
            AddUsagePeriod(periods, UsagePeriod.Week, "近 7 天", "查看最近 7 天统计", 65);
            AddUsagePeriod(periods, UsagePeriod.Month, "近 30 天", "查看最近 30 天统计", 71);
            AddUsagePeriod(periods, UsagePeriod.All, "全部", "查看累计统计", 51);
            periodSelector = new Border { Child = periods, Background = Subtle, CornerRadius = new CornerRadius(6),
                Padding = new Thickness(3), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(periodSelector, Dock.Right);
            header.Children.Add(periodSelector);
            usageBack = MakeButton("返回使用统计", GuideIcons.Get("back", Ink, 20), Brushes.Transparent,
                Hover, Brushes.Transparent, 32, 32);
            usageBack.Margin = new Thickness(-6, 0, 6, 0);
            usageBack.ToolTip = "返回使用统计  Esc";
            usageBack.Click += delegate { CloseUsageDetails(); };
            DockPanel.SetDock(usageBack, Dock.Left);
            header.Children.Add(usageBack);
            usageTitle = Label("使用统计", 25, Ink, FontWeights.SemiBold);
            usageTitle.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(usageTitle);
            root.Children.Add(header);
            usageRangeLabel = UsageText("", 12.5, Muted);
            usageRangeLabel.Margin = new Thickness(0, 5, 0, 17);
            root.Children.Add(usageRangeLabel);
            usageBody = new StackPanel();
            // Keep the rolling year mounted between the two period-specific sections.
            usageBody.Children.Add(usageTop = new StackPanel());
            usageBody.Children.Add(annualPanel = new StackPanel());
            usageBody.Children.Add(usageBottom = new StackPanel());
            root.Children.Add(usageBody);
            usageStatus = UsageText("", 12, Muted);
            usageStatus.Margin = new Thickness(0, 22, 0, 0);
            usageStatus.TextWrapping = TextWrapping.Wrap;
            root.Children.Add(usageStatus);
            StyleUsagePeriods();
            RefreshStatistics();
            return usageScroll;
        }

        private static TextBlock UsageText(string value, double size, Brush color)
        {
            var text = Label(value, size, color, FontWeights.Normal);
            text.VerticalAlignment = VerticalAlignment.Center;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            return text;
        }

        private static Button UsageTextButton(string name, string caption, double width)
        {
            var text = Label(caption, 12.5, Muted, FontWeights.Normal);
            text.Margin = new Thickness(6, 0, 6, 0);
            return MakeButton(name, text, Brushes.Transparent, Hover, Brushes.Transparent, width, 28);
        }

        private void AddUsagePeriod(Panel parent, UsagePeriod period, string caption, string name, double width)
        {
            var button = UsageTextButton(name, caption, width);
            button.Click += delegate {
                if (period == usagePeriod) return;
                usagePeriod = period;
                trendPage = 0;
                usageMonth = null;
                displayedUsage = null;
                StyleUsagePeriods();
                RefreshStatistics();
                usageScroll.ScrollToTop();
            };
            usagePeriods.Add(period, button);
            parent.Children.Add(button);
        }

        private void StyleUsagePeriods()
        {
            foreach (var item in usagePeriods)
            {
                bool selected = item.Key == usagePeriod;
                var button = item.Value;
                Tint(button, Control.BackgroundProperty, selected ? SideSelected : Transparent);
                button.BorderBrush = Brushes.Transparent;
                Tint((TextBlock)button.Content, TextBlock.ForegroundProperty, selected ? Accent : Muted);
                ((TextBlock)button.Content).FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
                AutomationProperties.SetItemStatus(button, selected ? "已选择" : "");
            }
        }

        private void RefreshStatistics()
        {
            if (usageScroll == null) return;
            if (usageApp!=DrawingApps.Id)
            {
                Array.Clear(metricValues, 0, metricValues.Length);
                usageApp=DrawingApps.Id;
                annualRows = null;
                usageDetails=false;
                detailStart=detailEnd=usageMonth=null;
                detailCategory=null;
                detailQuery="";
                trendPage=0;
                overviewOffset=0;
                detailMetrics=null;
                rankSearch=null;
                displayedUsage=null;
                usageScroll.ScrollToTop();
            }
            bool tracking = SaiShortcutInput.CanTrack;
            var ok = tracking && usageAvailable != null && usageAvailable();
            var status = Program.IsPreview ? "预览窗口仅展示本地记录，不重复统计快捷键。" :
                !tracking ? "暂时无法确认画布焦点，仅显示已有记录。" :
                DrawingApps.IsPhotoshop ? (ok ? "仅统计 Photoshop 文档画布中收录的快捷键。文字输入、弹窗和无法确认的操作会跳过。" :
                    "暂时无法确认 Photoshop 的画布焦点，已暂停计数。") :
                ok ? "仅统计 SAI2 画布中已收录的快捷键，长按计一次。" : "暂时无法记录 SAI2 画布中的按键。";
            if (shortcutUsage != null && shortcutUsage.SaveFailed) status += "  统计文件读写异常。";
            usageStatus.Foreground = (Program.IsPreview || !tracking || ok) && (shortcutUsage == null || !shortcutUsage.SaveFailed) ? Muted : Danger;
            if (usageStatus.Text != status)
            {
                usageStatus.Text = status;
                // A page of zeroes is misleading while collection is disabled.
                // Keep that explanation above the charts, including on compact displays.
                bool notice=DrawingApps.IsPhotoshop || !ok || (shortcutUsage!=null && shortcutUsage.SaveFailed);
                var root=(StackPanel)usageScroll.Content;
                root.Children.Remove(usageStatus);
                if (notice) root.Children.Insert(root.Children.IndexOf(usageBody),usageStatus);
                else root.Children.Add(usageStatus);
                usageStatus.Margin=notice ? new Thickness(0,-8,0,14) : new Thickness(0,22,0,0);
            }
            if (shortcutUsage == null) return;
            var snapshot = shortcutUsage.GetSnapshot(usagePeriod);
            if (Object.ReferenceEquals(snapshot, displayedUsage)) return;
            animateUsage = MotionEnabled && displayedUsage == null;
            displayedUsage = snapshot;
            if (usageDetails && rankSearch != null)
            {
                // Keep the same text input, selection and IME composition during a live refresh.
                SetUsageHeading();
                UpdateDetailMetrics();
            }
            else RenderUsage();
        }

        private void SetUsageHeading()
        {
            usageTitle.Text = usageDetails ? "快捷键排行" : "使用统计";
            usageBack.Visibility = usageDetails ? Visibility.Visible : Visibility.Collapsed;
            periodSelector.Visibility = usageDetails ? Visibility.Collapsed : Visibility.Visible;
            var range = UsageRange(detailStart ?? displayedUsage.Start, detailEnd ?? displayedUsage.End);
            if (usageDetails && detailCategory != null) range += "  ·  " + detailCategory;
            else if (!usageDetails && usagePeriod != UsagePeriod.All && displayedUsage.PreviousTotal.HasValue)
                range += "    " + UsageComparison();
            usageRangeLabel.Text = range;
            usageRangeLabel.ToolTip = !usageDetails && displayedUsage.PreviousStart.HasValue &&
                displayedUsage.PreviousEnd.HasValue && displayedUsage.PreviousTotal.HasValue
                ? "对比时段  " + UsageRange(displayedUsage.PreviousStart.Value, displayedUsage.PreviousEnd.Value)
                : range;
        }

        private void RenderUsage()
        {
            metricRoll.Stop();
            SetUsageHeading();
            usageTop.Children.Clear();
            usageBottom.Children.Clear();
            annualPanel.Visibility = usageDetails ? Visibility.Collapsed : Visibility.Visible;
            rankSearch = null;
            usageRows = null;
            detailMetrics = null;
            if (usageDetails) { BuildUsageDetails(); return; }

            var summary = new Grid();
            summary.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.65, GridUnitType.Star) });
            for (int i = 1; i < 5; i++) summary.ColumnDefinitions.Add(new ColumnDefinition());
            string top = displayedUsage.Ranking.Count == 0 ? "当前时段没有记录" :
                "最常用  " + displayedUsage.Ranking[0].Title + " · " + displayedUsage.Ranking[0].Keys;
            usageTotal = AddUsageMetric(summary, 0, "按键次数", displayedUsage.Total, top);
            AddUsageMetric(summary, 1, "已用键位", displayedUsage.DistinctKeys, "该时段使用过的不同快捷键数量");
            AddUsageMetric(summary, 2, "活跃天数", displayedUsage.ActiveDays, "该时段内有按键记录的天数");
            AddUsageMetric(summary, 3, "单日峰值", displayedUsage.PeakDayCount, displayedUsage.PeakDay.HasValue
                ? displayedUsage.PeakDay.Value.ToString("yyyy 年 M 月 d 日") + "  ·  并列时显示最近一天" : "当前时段没有记录");
            AddUsageMetric(summary, 4, "当前连续天数", displayedUsage.CurrentStreak,
                "历史最长 " + displayedUsage.LongestStreak + " 天。今天尚无记录时，连续天数保留至昨天。");
            if (animateUsage && !metricValues.SequenceEqual(metricTargets)) summary.Loaded += BeginMetrics;
            else FinishMetrics();
            usageTop.Children.Add(new Border { Child = summary, BorderBrush = Frame, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7), Background = Surface });
            chartPanel = new StackPanel();
            usageTop.Children.Add(new Border { Child = chartPanel, BorderBrush = Frame, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(18, 13, 18, 14),
                Margin = new Thickness(0, 14, 0, 0), Background = Surface });
            DrawChart();
            RefreshAnnualActivity();
            if (displayedUsage.Ranking.Count == 0) return;

            var bottom = new Grid { Margin = new Thickness(0, 21, 0, 0) };
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var leaders = new StackPanel();
            var all = UsageTextButton("查看全部快捷键排行", "查看全部", Double.NaN);
            ((TextBlock)all.Content).Foreground = Accent;
            all.Margin = new Thickness(0, 0, -6, 0);
            all.Click += delegate { OpenUsageDetails(null, null, null); };
            leaders.Children.Add(UsageSection("快捷键排行", all, "keyboard"));
            AddRankTable(leaders, displayedUsage.Ranking.Take(5), displayedUsage.Total, false);
            bottom.Children.Add(leaders);
            var categories = new StackPanel();
            categories.Children.Add(UsageSection("分类分布", null, "layers"));
            BuildUsageCategories(categories);
            Grid.SetColumn(categories, 2);
            bottom.Children.Add(categories);
            usageBottom.Children.Add(bottom);
        }

        private TextBlock AddUsageMetric(Grid grid, int col, string name, decimal value, string hint)
        {
            bool primary = col == 0;
            var line = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var caption = UsageText(name, 12.5, primary ? Accent : Muted);
            caption.Margin = new Thickness(0, 0, 0, 3);
            caption.TextAlignment = primary ? TextAlignment.Left : TextAlignment.Center;
            line.Children.Add(caption);
            var count = Label(value.ToString("N0"), primary ? 27 : 24, primary ? Accent : Ink, FontWeights.SemiBold);
            metricLabels[col] = count;
            metricTargets[col] = value;
            AutomationProperties.SetName(count, count.Text);
            count.ToolTip = hint;
            line.Children.Add(new Viewbox { Child = count, Height = 34, Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = primary ? HorizontalAlignment.Left : HorizontalAlignment.Center });
            var layout = new DockPanel();
            if (primary)
            {
                var spark = SummaryTrend();
                int digits = count.Text.Length;
                DockPanel.SetDock(spark, Dock.Right);
                layout.Children.Add(spark);
                layout.SizeChanged += delegate {
                    spark.Visibility = layout.ActualWidth >= Math.Max(105, digits * 16 + 60)
                        ? Visibility.Visible : Visibility.Collapsed;
                };
            }
            layout.Children.Add(line);
            var box = new Border { Child = layout, Background = primary ? AccentSoft : Brushes.Transparent,
                Margin = primary ? new Thickness(6) : new Thickness(0),
                CornerRadius = new CornerRadius(5), Padding = primary ? new Thickness(13, 9, 13, 9) : new Thickness(5, 15, 5, 15),
                ToolTip = hint };
            Grid.SetColumn(box, col);
            grid.Children.Add(box);
            if (col > 1)
            {
                var rule = new Border { Background = Frame, Width = 1, Height = 34, HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
                Grid.SetColumn(rule, col);
                grid.Children.Add(rule);
            }
            return count;
        }

        // All five counters share a single render callback. Rapid period changes start
        // from the numbers actually visible on the last frame, not the previous goals.
        private void BeginMetrics(object sender, RoutedEventArgs e)
        {
            var summary = (Grid)sender;
            summary.Loaded -= BeginMetrics;
            if (!summary.IsVisible) return;
            if (!MotionEnabled) { FinishMetrics(); return; }
            var from = (decimal[])metricValues.Clone();
            for (int i = 0; i < from.Length; i++) metricLabels[i].Text = from[i].ToString("N0");
            metricRoll.Play(520, delegate(double time) {
                for (int i = 0; i < from.Length; i++)
                {
                    double p = Math.Max(0, Math.Min(1, (time * 520 - i * 15) / 460));
                    decimal weight = (decimal)(1 - (1 - p) * (1 - p) * (1 - p));
                    decimal value = Decimal.Round(from[i] + (metricTargets[i] - from[i]) * weight);
                    if (metricValues[i] == value) continue;
                    metricValues[i] = value;
                    metricLabels[i].Text = value.ToString("N0");
                }
            }, FinishMetrics);
        }

        private void FinishMetrics()
        {
            metricRoll.Stop();
            for (int i = 0; i < metricLabels.Length; i++)
            {
                metricValues[i] = metricTargets[i];
                if (metricLabels[i] != null) metricLabels[i].Text = metricValues[i].ToString("N0");
            }
        }

        private static void UsageGrow(FrameworkElement element, bool horizontal, int delay, int duration)
        {
            if (!MotionEnabled) return;
            var transform = new ScaleTransform();
            element.RenderTransformOrigin = new Point(0, 1);
            element.RenderTransform = transform;
            UsageIntro(element, transform, horizontal ? ScaleTransform.ScaleXProperty : ScaleTransform.ScaleYProperty, delay, duration);
        }

        private static void UsageIntro(FrameworkElement element, IAnimatable target, DependencyProperty property, int delay, int duration)
        {
            RoutedEventHandler start = null;
            start = delegate {
                element.Loaded -= start;
                if (!MotionEnabled) return;
                var motion = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                motion.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                if (delay > 0) motion.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
                motion.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + duration)),
                    new CubicEase { EasingMode = EasingMode.EaseOut }));
                target.BeginAnimation(property, motion);
            };
            element.Loaded += start;
        }

        private static DockPanel UsageSection(string title, UIElement right, string icon)
        {
            var section = new DockPanel { MinHeight = 29, Margin = new Thickness(0, 0, 0, 9) };
            if (right != null) { DockPanel.SetDock(right, Dock.Right); section.Children.Add(right); }
            section.Children.Add(new Border { Child = GuideIcons.Get(icon, Accent, 19),
                Margin = new Thickness(0,0,8,0), VerticalAlignment = VerticalAlignment.Center });
            var name = Label(title, 16, Ink, FontWeights.SemiBold);
            name.VerticalAlignment = VerticalAlignment.Center;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            section.Children.Add(name);
            return section;
        }

        private string UsageComparison()
        {
            var prior = displayedUsage.PreviousTotal.Value;
            var change = displayedUsage.Total - prior;
            var label = usagePeriod == UsagePeriod.Today ? "昨天" : usagePeriod == UsagePeriod.Week ? "前 7 天" : "前 30 天";
            if (change == 0) return "与" + label + "持平";
            return "较" + label + (change > 0 ? "增加 " : "减少 ") + Math.Abs(change).ToString("N0") +
                " 次" + (prior == 0 ? "" : "（" + Share(Math.Abs(change), prior) + "）");
        }

        private static string UsageRange(DateTime start, DateTime end)
        {
            return start.ToString("yyyy 年 M 月 d 日") + (start == end ? "" :
                " – " + end.ToString(start.Year == end.Year ? "M 月 d 日" : "yyyy 年 M 月 d 日"));
        }

        private static string Share(decimal value, decimal total)
        {
            return total <= 0 ? "0%" : (value / total).ToString("0.#%", CultureInfo.InvariantCulture);
        }

        // Share the templates across cells. Bars and annual squares highlight the
        // data itself, while the month grid keeps its intensity scale visible.
        private static class UsageTemplates
        {
            internal static readonly ControlTemplate Trend = UsageCellTemplate(5, Transparent);
            internal static readonly ControlTemplate Calendar = UsageCellTemplate(6, ThemeBrush("#1C266668", "#20C3ECEB"));
            internal static readonly ControlTemplate Category = UsageCellTemplate(7, Hover);
        }

        private static Button UsageCell(string name, UIElement content, ControlTemplate template)
        {
            var button = new Button { Content = content, Background = Brushes.Transparent, Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent, Template = template,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
            AutomationProperties.SetName(button, name);
            ToolTipService.SetInitialShowDelay(button, 125);
            return button;
        }

        private static ControlTemplate UsageCellTemplate(double radius, Brush hotBrush)
        {
            var hit = new FrameworkElementFactory(typeof(Border));
            hit.SetValue(Border.BackgroundProperty, Transparent);
            var shell = new FrameworkElementFactory(typeof(ControlFace), "Chrome");
            shell.SetValue(ControlFace.HotBrushProperty, hotBrush);
            shell.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            shell.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            shell.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            shell.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            shell.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            hit.AppendChild(shell);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = hit };
            SetButtonStates(template);
            return template;
        }

        private void BuildUsageCategories(Panel parent)
        {
            int category = 0;
            foreach (var item in displayedUsage.Categories)
            {
                var row = new StackPanel { Margin = new Thickness(4, 5, 4, 6) };
                var line = new DockPanel();
                string number = item.Count.ToString("N0") + "  ·  " + Share(item.Count, displayedUsage.Total);
                var value = UsageText(number, 12, Muted);
                value.MaxWidth = 120;
                DockPanel.SetDock(value, Dock.Right);
                line.Children.Add(value);
                var title = UsageText(item.Name, 13, Ink);
                title.Margin = new Thickness(0, 0, 8, 0);
                line.Children.Add(title);
                row.Children.Add(line);
                double share = displayedUsage.Total > 0 ? (double)(item.Count / displayedUsage.Total) : 0;
                var rail = new Grid { Height = 6, Margin = new Thickness(0, 6, 0, 0) };
                rail.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
                rail.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
                var track = new Border { Background = Subtle, CornerRadius = new CornerRadius(3) };
                Grid.SetColumnSpan(track, 2);
                rail.Children.Add(track);
                var fill = new Border { Background = categoryColors[category % categoryColors.Length], CornerRadius = new CornerRadius(3) };
                if (animateUsage) UsageGrow(fill, true, 65 + Math.Min(category * 24, 100), 330);
                category++;
                rail.Children.Add(fill);
                row.Children.Add(rail);
                var button = UsageCell("查看" + item.Name + "类快捷键", row, UsageTemplates.Category);
                button.Margin = new Thickness(-5, 0, -5, 1);
                button.ToolTip = item.Name + "  ·  " + number;
                button.Click += delegate { OpenUsageDetails(null, null, item.Name); };
                parent.Children.Add(button);
            }
        }

        private void OpenUsageDetails(DateTime? start, DateTime? end, string category)
        {
            overviewOffset = usageScroll.VerticalOffset;
            usageDetails = true;
            detailStart = start;
            detailEnd = end;
            detailCategory = category;
            detailQuery = "";
            animateUsage = false;
            RenderUsage();
            Rise(usageBody, 6, .76);
            usageScroll.ScrollToTop();
            usageBack.Focus();
        }

        private void CloseUsageDetails()
        {
            if (!usageDetails) return;
            usageDetails = false;
            detailStart = detailEnd = null;
            detailCategory = null;
            detailQuery = "";
            RenderUsage();
            Rise(usageBody, -5, .78);
            usagePeriods[usagePeriod].Focus();
            usageScroll.ScrollToVerticalOffset(overviewOffset);
        }

        private bool HandleStatisticsKey(Key key, ModifierKeys modifiers)
        {
            if (key == Key.Escape && usageDetails)
            {
                if (rankSearch != null && rankSearch.IsKeyboardFocusWithin && rankSearch.Text.Length > 0)
                    rankSearch.Clear();
                else CloseUsageDetails();
                return true;
            }
            if (modifiers == ModifierKeys.Control && key == Key.F && displayedUsage != null)
            {
                if (!usageDetails) OpenUsageDetails(null, null, null);
                rankSearch.Focus();
                rankSearch.SelectAll();
                return true;
            }
            return false;
        }

        private void BuildUsageDetails()
        {
            var strip = new DockPanel { Margin = new Thickness(0, 1, 0, 18) };
            var field = new Grid();
            var searchMark = GuideIcons.Get("search", Muted, 18);
            var mark = new Border { Child = searchMark, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(9, 0, 0, 0) };
            field.Children.Add(mark);
            var query = new TextBox { Text = detailQuery, Foreground = Ink, Background = Brushes.Transparent,
                FontSize = 13, BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0), CaretBrush = Ink, SelectionBrush = Selection, Margin = new Thickness(32, 0, 30, 0),
                FocusVisualStyle = null };
            rankSearch = query;
            AutomationProperties.SetName(query, "搜索用途或键位");
            var prompt = UsageText("搜索用途或键位", 13, Muted);
            prompt.Margin = new Thickness(34, 0, 0, 0);
            prompt.IsHitTestVisible = false;
            field.Children.Add(query);
            field.Children.Add(prompt);
            var clear = MakeButton("清除排行搜索", GuideIcons.Get("close", Muted, 14), Brushes.Transparent, Hover, Brushes.Transparent, 23, 23);
            clear.Margin = new Thickness(0, 0, 4, 0);
            clear.HorizontalAlignment = HorizontalAlignment.Right;
            clear.Click += delegate { query.Clear(); query.Focus(); };
            clear.Visibility = Visibility.Collapsed;
            field.Children.Add(clear);
            var shell = new Border { Child = field, Background = Surface, BorderBrush = Frame, Width = 248,
                Height = 35, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1) };
            FieldMotion(shell, query);
            DockPanel.SetDock(shell, Dock.Right);
            strip.Children.Add(shell);
            detailTotals = UsageText("", 14, Ink);
            strip.Children.Add(detailTotals);
            usageTop.Children.Add(strip);
            usageRows = new StackPanel();
            usageTop.Children.Add(usageRows);
            query.TextChanged += delegate {
                detailQuery = query.Text;
                prompt.Visibility = detailQuery.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                clear.Visibility = detailQuery.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                RenderDetailRows();
            };
            UpdateDetailMetrics();
        }

        private void UpdateDetailMetrics()
        {
            var metrics = detailStart.HasValue && detailEnd.HasValue
                ? shortcutUsage.GetRangeRanking(detailStart.Value, detailEnd.Value) : displayedUsage.Ranking;
            detailMetrics = metrics.Where(row => detailCategory == null || row.Category == detailCategory).ToList();
            RenderDetailRows();
        }

        private void RenderDetailRows()
        {
            var total = detailMetrics.Sum(x => x.Count);
            var visible = FilterRanking(detailMetrics, detailQuery);
            detailTotals.Text = total.ToString("N0") + " 次操作  ·  " + detailMetrics.Count.ToString("N0") + " 个键位" +
                (visible.Count == detailMetrics.Count ? "" : "  ·  匹配 " + visible.Count.ToString("N0") + " 项");
            usageRows.Children.Clear();
            if (visible.Count == 0)
            {
                var empty = UsageText(detailMetrics.Count == 0 ? "该时段没有按键记录。" : "没有匹配的快捷键。", 14, Muted);
                empty.Margin = new Thickness(0, 58, 0, 0);
                empty.TextAlignment = TextAlignment.Center;
                usageRows.Children.Add(empty);
                return;
            }
            AddRankTable(usageRows, visible, total, true);
        }

        private static List<UsageKeyMetric> FilterRanking(List<UsageKeyMetric> rows, string query)
        {
            string filter = GuideData.Normalize(query);
            if (filter.Length == 0) return rows;
            int chord;
            if (ShortcutUsage.TryParseCombination(filter, out chord))
            {
                // Historical rows remain searchable after the guide entry is deleted.
                string key = ShortcutUsage.DisplayKeys(chord);
                var exact = rows.Where(row => row.Keys == key).ToList();
                if (exact.Count > 0 || filter.EndsWith("+", StringComparison.Ordinal)) return exact;
            }
            var matches = new HashSet<string>();
            foreach (var entry in GuideData.Search(filter))
            {
                if (entry.Chord != 0) matches.Add(ShortcutUsage.DisplayKeys(entry.Chord));
            }
            var compact = filter.Replace(" ", "");
            return rows.Where(row => matches.Contains(row.Keys) ||
                GuideData.Normalize(row.Keys).Replace(" ", "").Contains(compact) ||
                GuideData.Normalize(row.Title).Contains(filter) || GuideData.Normalize(row.Category).Contains(filter)).ToList();
        }

        private static Grid RankColumns(bool full)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(.72, GridUnitType.Star), MaxWidth = 150 });
            if (full) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(.85, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(full ? 105 : 62) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(full ? 84 : 58) });
            return row;
        }

        private static void AddRankTable(Panel parent, IEnumerable<UsageKeyMetric> rows, decimal total, bool full)
        {
            var columns = RankColumns(full);
            columns.Height = full ? 33 : 24;
            int i = 0;
            foreach (var text in full ? new[] { "名称", "快捷键", "分类", "次数", "占比" } : new[] { "名称", "快捷键", "次数", "占比" })
            {
                var heading = UsageText(text, 12, Muted);
                heading.TextAlignment = i >= columns.ColumnDefinitions.Count - 2 ? TextAlignment.Right : TextAlignment.Left;
                Grid.SetColumn(heading, i++);
                columns.Children.Add(heading);
            }
            parent.Children.Add(columns);
            foreach (var entry in rows)
            {
                var row = RankColumns(full);
                row.Height = full ? 49 : 38;
                var title = UsageText(entry.Title, 13, Ink);
                title.Margin = new Thickness(0, 0, 6, 0);
                row.Children.Add(title);
                var key = UsageText(entry.Keys, 12, Ink);
                var badge = new Border { Child = key, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
                    Background = Subtle, Margin = new Thickness(0, 0, 3, 0), Padding = new Thickness(6, 2, 6, 2),
                    MinWidth = 23, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), BorderBrush = Frame };
                key.TextAlignment = TextAlignment.Center;
                Grid.SetColumn(badge, 1);
                row.Children.Add(badge);
                if (full)
                {
                    var category = UsageText(entry.Category, 13, Muted);
                    Grid.SetColumn(category, 2);
                    row.Children.Add(category);
                }
                var value = UsageText(entry.Count.ToString("N0"), 13, Ink);
                value.TextAlignment = TextAlignment.Right;
                Grid.SetColumn(value, row.ColumnDefinitions.Count - 2);
                row.Children.Add(value);
                var percent = UsageText(Share(entry.Count, total), 12.5, Muted);
                percent.TextAlignment = TextAlignment.Right;
                Grid.SetColumn(percent, row.ColumnDefinitions.Count - 1);
                row.Children.Add(percent);
                row.ToolTip = entry.Title + "  ·  " + entry.Keys + "  ·  " + entry.Category + "  ·  " + value.Text + " 次";
                row.Background = Brushes.Transparent;
                row.MouseEnter += delegate { Tint(row, Panel.BackgroundProperty, Subtle); };
                row.MouseLeave += delegate { Tint(row, Panel.BackgroundProperty, Transparent); };
                parent.Children.Add(new Border { Child = row, BorderBrush = Frame, BorderThickness = new Thickness(0, 0, 0, 1) });
            }
        }
    }
}
