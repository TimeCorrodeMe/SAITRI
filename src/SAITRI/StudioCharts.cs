using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private FrameworkElement SummaryTrend()
        {
            var cells = displayedUsage.Trend;
            if (cells.Count < 2 || displayedUsage.Total == 0)
                return new Border { Child = GuideIcons.Get("keyboard", Accent, 24), Width = 30, Opacity = .7 };
            var panel = new Canvas { Width = 54, Height = 28, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 5, 0, 0), IsHitTestVisible = false };
            decimal peak = cells.Max(cell => cell.Count);
            var points = new PointCollection();
            for (int index = 0; index < cells.Count; index++)
                points.Add(new Point(index * 52.0 / (cells.Count - 1), 25 - 23 * (double)(cells[index].Count / peak)));
            var end = points.Last();
            var band = new PointCollection(points);
            band.Add(new Point(end.X, 28));
            band.Add(new Point(0, 28));
            panel.Children.Add(new Polygon { Points = band, Fill = Accent, Opacity = .10 });
            panel.Children.Add(new Polyline { Stroke = Accent, StrokeThickness = 1.6, Points = points,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round });
            var marker = new Ellipse { Fill = Accent, Width = 5, Height = 5 };
            Canvas.SetLeft(marker, end.X - 2.5);
            Canvas.SetTop(marker, end.Y - 2.5);
            panel.Children.Add(marker);
            if (animateUsage) RevealTrend(panel, 420);
            return panel;
        }

        private static void RevealTrend(FrameworkElement plot, int milliseconds)
        {
            if (!MotionEnabled) return;
            RoutedEventHandler reveal = null;
            reveal = delegate {
                plot.Loaded -= reveal;
                if (!MotionEnabled || plot.ActualWidth <= 0) return;
                var target = new Rect(-4, -5, plot.ActualWidth + 8, plot.ActualHeight + 10);
                var mask = new RectangleGeometry(target);
                var move = new RectAnimation(new Rect(-4, -5, 0, target.Height), target, TimeSpan.FromMilliseconds(milliseconds)) {
                    FillBehavior = FillBehavior.Stop, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                };
                plot.Clip = mask;
                move.Completed += delegate { if (plot.Clip == mask) plot.Clip = null; };
                mask.BeginAnimation(RectangleGeometry.RectProperty, move);
            };
            plot.Loaded += reveal;
        }

        // Moving the pointer off a chart restores the keyboard user's readout.
        private sealed class ChartHint<T> where T : class
        {
            private T hovered, focused;
            internal T Current { get { return hovered ?? focused; } }

            internal void Update(T item, FrameworkElement view)
            {
                if (view.IsMouseOver) hovered = item;
                else if (hovered == item) hovered = null;
                if (view.IsKeyboardFocused) focused = item;
                else if (focused == item) focused = null;
            }

            internal void Remove(T item)
            {
                if (hovered == item) hovered = null;
                if (focused == item) focused = null;
            }
        }

        private static void WatchUsageCell(FrameworkElement view, Action update)
        {
            MouseEventHandler hover = delegate { update(); };
            view.MouseEnter += hover;
            view.MouseLeave += hover;
            if (view is Button) view.IsKeyboardFocusedChanged += delegate { update(); };
        }

        private static int ActivityShade(decimal value, decimal max)
        {
            if (value <= 0 || max <= 0) return 0;
            return Math.Min(4, (int)Math.Ceiling(4 * Math.Sqrt((double)(value / max))));
        }

        private static StackPanel ActivityLegend()
        {
            var legend = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            legend.Children.Add(UsageText("少  ", 11.5, Muted));
            foreach (var fill in ActivityShades)
                legend.Children.Add(new Border { Width = 11, Height = 11, Background = fill,
                    CornerRadius = new CornerRadius(2.5), Margin = new Thickness(1.5, 0, 1.5, 0) });
            legend.Children.Add(UsageText("  多", 11.5, Muted));
            return legend;
        }

        private sealed class AnnualDay
        {
            internal DateTime Date;
            internal int Slot;
            internal decimal Count;
            internal Border Square;
            internal FrameworkElement View;
        }

        private Grid annualRows;
        private TextBlock annualInfo;
        private AnnualDay[] annualDays;
        private ChartHint<AnnualDay> annualHint;
        private decimal annualPeak;

        // Today's date and workspace define the rolling year. Range changes still update
        // the trend and rankings, but normally leave every day of the heatmap untouched.
        private void RefreshAnnualActivity()
        {
            var days = displayedUsage.Activity;
            decimal peak = days.Count == 0 ? 0 : days.Values.Max();
            if (annualRows == null || annualDays[annualDays.Length - 1].Date != displayedUsage.End)
            {
                annualPanel.Children.Clear();
                annualHint = new ChartHint<AnnualDay>();
                BuildAnnualActivity();
            }
            foreach (var day in annualDays)
            {
                decimal count;
                days.TryGetValue(day.Date, out count);
                bool changed = day.View == null || day.Count != count;
                if (changed)
                {
                    if (day.View == null || (count > 0) != (day.Count > 0))
                        CreateAnnualCell(day, count);
                    day.Count = count;
                    string note = UsageRange(day.Date, day.Date) + "  ·  " + count.ToString("N0") + " 次";
                    day.View.ToolTip = note;
                    if (count > 0) AutomationProperties.SetName(day.View, note);
                }
                if (changed || (annualPeak != peak && count > 0))
                    day.Square.Background = ActivityShades[ActivityShade(count, peak)];
            }
            RefreshAnnualHint();
            annualPeak = peak;
        }

        private string AnnualRecord() { return "最长连续 " + displayedUsage.LongestStreak + " 天"; }

        private void RefreshAnnualHint()
        {
            var day = annualHint.Current;
            annualInfo.Text = day == null ? AnnualRecord()
                : day.Date.ToString("M 月 d 日") + "  ·  " + day.Count.ToString("N0") + " 次";
        }

        // The square is already the animated face. Keep a fixed button hit area,
        // without instantiating the menu/button chrome again for every active date.
        private sealed class DayButton : Button
        {
            private static readonly ControlTemplate DayTemplate = new ControlTemplate(typeof(Button)) {
                VisualTree = new FrameworkElementFactory(typeof(ContentPresenter))
            };

            internal DayButton(ControlFace tile)
            {
                Template = DayTemplate;
                Cursor = Cursors.Hand;
                Content = tile;
            }

            protected override void OnRender(DrawingContext dc)
            {
                dc.DrawRectangle(Transparent,null,new Rect(RenderSize));
            }

            protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
            {
                base.OnIsPressedChanged(e);
                ((ControlFace)Content).SetValue(ControlFace.DownProperty,e.NewValue);
            }
        }

        // Empty days have no button. Only a change between empty and active replaces
        // the control, preserving keyboard focus as the active day's total grows.
        private void CreateAnnualCell(AnnualDay day, decimal count)
        {
            if (day.View != null)
            {
                annualRows.Children.Remove(day.View);
                annualHint.Remove(day);
            }
            bool today = day.Date == displayedUsage.End;
            var tile = count > 0 ? new ControlFace() : null;
            var square = day.Square = tile ?? new Border();
            square.CornerRadius = new CornerRadius(2.5);
            square.Margin = new Thickness(1.25);
            square.BorderBrush = today ? Accent : Transparent;
            square.BorderThickness = new Thickness(today ? 1 : 0);
            FrameworkElement el = square;
            if (count > 0)
            {
                var button = new DayButton(tile);
                button.Click += delegate { OpenUsageDetails(day.Date, day.Date, null); };
                el = button;
            }
            ToolTipService.SetInitialShowDelay(el, 90);
            ToolTipService.SetBetweenShowDelay(el, 200);
            WatchUsageCell(el, delegate {
                annualHint.Update(day, el);
                RefreshAnnualHint();
                if (tile != null) tile.SetValue(ControlFace.FocusedProperty,el.IsKeyboardFocused);
                FadeTo(square, el.IsKeyboardFocused ? .55 : el.IsMouseOver ? .6 : 1);
            });
            Grid.SetColumn(el, 1 + day.Slot / 7);
            Grid.SetRow(el, day.Slot % 7);
            annualRows.Children.Add(el);
            day.View = el;
        }

        private void BuildAnnualActivity()
        {
            var end = displayedUsage.End;
            var first = end.AddDays(-Math.Min(364, (end - DateTime.MinValue).Days));
            int span = (end - first).Days + 1;
            int offset = ((int)first.DayOfWeek + 6) % 7;
            int weeks = (span + offset + 6) / 7;
            var legend = ActivityLegend();
            legend.Margin = new Thickness(16, 0, 0, 0);
            annualInfo = UsageText(AnnualRecord(), 12, Muted);
            var info = new StackPanel { Orientation = Orientation.Horizontal };
            info.Children.Add(annualInfo);
            info.Children.Add(legend);
            var title = UsageSection("近一年活动", info, "calendar");
            title.Margin = new Thickness(0, 17, 0, 8);
            title.ToolTip = UsageRange(first, end);
            annualPanel.Children.Add(title);

            var rows = annualRows = new Grid { Height = 108 };
            rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            for (int i = 0; i < weeks; i++) rows.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 7; i++) rows.RowDefinitions.Add(new RowDefinition());
            rows.SizeChanged += delegate {
                double width = (rows.ActualWidth - 28) / weeks;
                double target = Math.Min(119, Math.Max(78, Math.Round(width) * 7));
                if (rows.Height != target) rows.Height = target;
            };
            KeyboardNavigation.SetTabNavigation(rows, KeyboardNavigationMode.Once);
            KeyboardNavigation.SetDirectionalNavigation(rows, KeyboardNavigationMode.Contained);
            foreach (int i in new[] { 0, 2, 4, 6 })
            {
                var label = UsageText("周" + "一二三四五六日"[i], 10.5, Muted);
                Grid.SetRow(label, i);
                rows.Children.Add(label);
            }
            var months = new Grid { Margin = new Thickness(28, 5, 0, 0) };
            for (int i = 0; i < weeks; i++) months.ColumnDefinitions.Add(new ColumnDefinition());
            var monthLabels = new List<KeyValuePair<int, DateTime>>();
            annualDays = new AnnualDay[span];
            for (int day = 0; day < span; day++)
            {
                var date = first.AddDays(day);
                int col = (offset + day) / 7;
                if (date.Day == 1 || day == 0) monthLabels.Add(new KeyValuePair<int, DateTime>(col, date));
                annualDays[day] = new AnnualDay { Date = date, Slot = offset + day };
            }
            for (int i = 0; i < monthLabels.Count; i++)
            {
                var mark = monthLabels[i];
                int remaining = (i + 1 == monthLabels.Count ? weeks : monthLabels[i + 1].Key) - mark.Key;
                if (remaining < 3) continue;
                var text = UsageText(mark.Value.ToString("M 月"), 11, Muted);
                text.Margin = new Thickness(1, 0, 0, 0);
                Grid.SetColumn(text, mark.Key);
                Grid.SetColumnSpan(text, remaining);
                months.Children.Add(text);
            }
            annualPanel.Children.Add(rows);
            annualPanel.Children.Add(months);
        }

        private void BuildUsageActivity()
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (ActivityView view in Enum.GetValues(typeof(ActivityView)))
            {
                var caption = view == ActivityView.Daily ? "每日" : view == ActivityView.Weekly ? "每周" :
                    view == ActivityView.Cumulative ? "累计" : "日历";
                var button = UsageTextButton("查看活动" + caption, caption, 48);
                if (view == activityView)
                {
                    button.Background = AccentSoft;
                    ((TextBlock)button.Content).Foreground = Accent;
                    ((TextBlock)button.Content).FontWeight = FontWeights.SemiBold;
                    AutomationProperties.SetItemStatus(button, "已选择");
                }
                button.Click += delegate {
                    if (view == activityView) return;
                    activityView = view;
                    trendPage = 0;
                    animateUsage = MotionEnabled;
                    DrawChart();
                    FocusChartAction("查看活动" + caption, null);
                };
                buttons.Children.Add(button);
            }
            var title = UsageSection("快捷键活动", buttons, "activity");
            title.Margin = new Thickness(0, 0, 0, 12);
            chartPanel.Children.Add(title);
            if (activityView == ActivityView.Calendar) BuildUsageCalendar();
            else
            {
                var hint = UsageText("", 12, Muted);
                hint.Margin = new Thickness(13, 0, 8, 0);
                title.Children.Add(hint);
                BuildUsageTrend(hint);
            }
        }

        private StackPanel chartPanel;
        private void DrawChart()
        {
            chartPanel.Children.Clear();
            BuildUsageActivity();
        }

        private void FocusChartAction(string name, string alternative)
        {
            Button selected = null;
            foreach (var element in ChartControls(chartPanel))
            {
                if (!element.IsEnabled) continue;
                var caption = AutomationProperties.GetName(element);
                if (caption == name) { selected = element; break; }
                if (caption == alternative) selected = element;
            }
            if (selected != null) selected.Focus();
        }

        private static IEnumerable<Button> ChartControls(DependencyObject item)
        {
            if (item is Button) { yield return (Button)item; yield break; }
            foreach (var sub in LogicalTreeHelper.GetChildren(item).OfType<DependencyObject>())
                foreach (var button in ChartControls(sub)) yield return button;
        }

        private static string ScaleLabel(decimal value)
        {
            if (value < 10000) return value.ToString("N0");
            if (value < 100000000) return (value / 10000).ToString("0.#") + "万";
            if (value < 1000000000000m) return (value / 100000000).ToString("0.#") + "亿";
            return value.ToString("0.#E+0");
        }

        private static decimal MajorStep(decimal peak)
        {
            if (peak <= 4) return 1;
            decimal magnitude = 1;
            while (magnitude * 10 <= peak / 4) magnitude *= 10;
            foreach (var factor in new[] { 1m, 1.25m, 1.5m, 2m, 2.5m, 3m, 4m, 5m, 6m, 8m, 10m })
                if (magnitude * factor * 4 >= peak) return Math.Ceiling(magnitude * factor);
            return Math.Ceiling(peak / 4);
        }

        private void BuildUsageTrend(TextBlock hint)
        {
            var weekly = activityView == ActivityView.Weekly;
            var cumulative = activityView == ActivityView.Cumulative;
            int pageCount = 1;
            var points = cumulative ? displayedUsage.Trend : shortcutUsage.GetTrendPage(usagePeriod, weekly, trendPage, out pageCount);
            trendPage = Math.Min(trendPage, pageCount - 1);
            if (points.Count == 0) return;
            if (pageCount > 1)
            {
                var legend = UsageText(UsageRange(points[0].Start, points[points.Count - 1].End), 12, Muted);
                chartPanel.Children.Add(ChartPager(legend, "查看更早活动", "查看更近活动", trendPage < pageCount - 1, trendPage > 0,
                    step => trendPage -= step));
            }

            decimal peak = cumulative ? displayedUsage.Total : points.Max(p => p.Count);
            if (peak == 0)
            {
                var empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                empty.Children.Add(new Border { Child = GuideIcons.Get("activity", Accent, 23), Width = 40, Height = 40,
                    Background = AccentSoft, CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Center });
                var headline = Label("暂无按键记录", 15, Ink, FontWeights.SemiBold);
                headline.HorizontalAlignment = HorizontalAlignment.Center;
                headline.Margin = new Thickness(0, 10, 0, 5);
                empty.Children.Add(headline);
                var prompt = UsageText(displayedUsage.FirstActiveDay.HasValue ?
                    "这一时段没有活动，可切换日期范围。" : "在 " + DrawingApps.Name + " 画布使用已收录的快捷键，统计会自动更新。", 13, Muted);
                prompt.HorizontalAlignment = HorizontalAlignment.Center;
                empty.Children.Add(prompt);
                chartPanel.Children.Add(new Border { Child = empty, Height = 151 });
                return;
            }
            decimal stepSize = MajorStep(peak);
            int lines = Math.Min(4, (int)Math.Ceiling(peak / stepSize));
            decimal top = stepSize * lines;
            const double plotHeight = 115;
            var chart = new Grid { Height = plotHeight + 34, Margin = new Thickness(0, !cumulative && points.Count <= 8 ? 13 : 2, 0, 0) };
            chart.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(peak >= 10000 ? 56 : 37) });
            chart.ColumnDefinitions.Add(new ColumnDefinition());
            for (int index = 0; index <= lines; index++)
            {
                double y = 8 + plotHeight * (lines - index) / lines;
                var tick = UsageText(ScaleLabel(index * stepSize), 11, Muted);
                tick.TextAlignment = TextAlignment.Right;
                tick.ToolTip = (index * stepSize).ToString("N0");
                tick.Height = 16;
                tick.VerticalAlignment = VerticalAlignment.Top;
                tick.Margin = new Thickness(0, y - 8, 10, 0);
                chart.Children.Add(tick);
                var rule = new Rectangle { Height = 1, Stroke = Frame, StrokeThickness = 1, VerticalAlignment = VerticalAlignment.Top,
                    StrokeDashArray = index == 0 ? null : new DoubleCollection { 3, 4 }, Margin = new Thickness(0, y, 0, 0) };
                Grid.SetColumn(rule, 1);
                chart.Children.Add(rule);
            }
            var area = new Grid { VerticalAlignment = VerticalAlignment.Top, Height = plotHeight,
                Margin = new Thickness(0, 8, 0, 0) };
            var bars = new UniformGrid { Rows = 1, Columns = points.Count };
            KeyboardNavigation.SetTabNavigation(bars, KeyboardNavigationMode.Once);
            KeyboardNavigation.SetDirectionalNavigation(bars, KeyboardNavigationMode.Contained);
            area.Children.Add(bars);
            Grid.SetColumn(area, 1);
            chart.Children.Add(area);
            var baseline = new Grid { Height = 18, Margin = new Thickness(0, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom };
            Grid.SetColumn(baseline, 1);
            chart.Children.Add(baseline);
            for (int n = 0; n < points.Count; n++) baseline.ColumnDefinitions.Add(new ColumnDefinition());
            decimal running = 0;
            var heights = new List<double>();
            int stride = Math.Max(1, (int)Math.Ceiling((points.Count - 1) / 6.0));
            bool monthly = cumulative && points.Any(bucket => (bucket.End - bucket.Start).TotalDays > 20);
            var trendHint = new ChartHint<string>();
            for (int i = 0; i < points.Count; i++)
            {
                var point = points[i];
                running += point.Count;
                decimal count = cumulative ? running : point.Count;
                DateTime from = cumulative ? displayedUsage.Start : point.Start;
                string note = UsageRange(from, point.End) + (cumulative ? "  ·  累计 " : "  ·  ") + count.ToString("N0") + " 次";
                double h = (double)(count / top) * plotHeight;
                heights.Add(h);
                bool high = count == peak;
                var column = new Grid();
                var bar = new Border { Height = count == 0 || cumulative ? 0 : Math.Max(2, h),
                    VerticalAlignment = VerticalAlignment.Bottom, MaxWidth = points.Count <= 8 ? 42 : 20,
                    Margin = new Thickness(2, 0, 2, 0), CornerRadius = new CornerRadius(3, 3, 1, 1),
                    Background = Accent, Opacity = high ? 1 : .64 };
                if (!cumulative && count > 0)
                {
                    column.Children.Add(bar);
                    int delay = i * 128 / points.Count;
                    if (animateUsage) UsageGrow(bar, false, delay, 355);
                    if (points.Count <= 8)
                    {
                        var number = UsageText(ScaleLabel(count), 11.5, high ? Accent : Muted);
                        number.FontWeight = high ? FontWeights.SemiBold : FontWeights.Normal;
                        number.HorizontalAlignment = HorizontalAlignment.Center;
                        number.VerticalAlignment = VerticalAlignment.Bottom;
                        number.Margin = new Thickness(0, -24, 0, h + 3);
                        if (animateUsage) UsageIntro(number, number, OpacityProperty, delay + 165, 170);
                        column.Children.Add(number);
                    }
                }
                var button = UsageCell(note, column, UsageTemplates.Trend);
                button.ToolTip = note;
                button.BorderThickness = new Thickness(0);
                WatchUsageCell(button, delegate {
                    bool selected = button.IsMouseOver || button.IsKeyboardFocused;
                    Tint(button, Control.BackgroundProperty, selected ? AccentSoft : Transparent);
                    trendHint.Update(note, button);
                    hint.Text = trendHint.Current ?? "";
                    if (!cumulative && !high && count > 0) FadeTo(bar, selected ? 1 : .64);
                });
                button.Click += delegate { OpenUsageDetails(from, point.End, null); };
                bars.Children.Add(button);

                bool last = i == points.Count - 1;
                if (i != 0 && !last && (i % stride != 0 || points.Count - i - 1 < stride * .7)) continue;
                DateTime date = cumulative ? point.End : point.Start;
                string label = monthly ? date.ToString("yy/M") : date.ToString("M/d");
                var text = UsageText(label, 11.5, Muted);
                text.ToolTip = note;
                text.TextAlignment = TextAlignment.Center;
                int spread = points.Count >= 16 ? 2 : points.Count >= 10 ? 1 : 0;
                if (spread > 0 && (i == 0 || last)) text.TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Right;
                int begin = Math.Max(0, i - spread);
                Grid.SetColumn(text, begin);
                Grid.SetColumnSpan(text, Math.Min(points.Count, i + spread + 1) - begin);
                baseline.Children.Add(text);
            }
            if (cumulative) DrawCumulativeLine(area, heights);
            chartPanel.Children.Add(chart);
        }

        private void DrawCumulativeLine(Grid area, List<double> values)
        {
            var overlay = new Canvas { IsHitTestVisible = false };
            var curve = new Polyline { Stroke = Accent, StrokeThickness = 2.25, StrokeLineJoin = PenLineJoin.Round };
            var wash = new Polygon { Fill = Accent, Opacity = .13, OpacityMask = new LinearGradientBrush(
                Colors.Black, Colors.Transparent, new Point(0, 0), new Point(0, 1)) };
            overlay.Children.Add(wash);
            overlay.Children.Add(curve);
            var markers = new List<Ellipse>();
            for (int i = 0; i < values.Count; i++)
            {
                var point = new Ellipse { Width = 7, Height = 7, Stroke = Surface, StrokeThickness = 1.5, Fill = Accent };
                overlay.Children.Add(point);
                markers.Add(point);
            }
            area.Children.Add(overlay);
            if (animateUsage) RevealTrend(overlay, 485);
            overlay.SizeChanged += delegate {
                var line = new PointCollection();
                for (int i = 0; i < values.Count; i++)
                {
                    var p = new Point((i + .5) * overlay.ActualWidth / values.Count, overlay.ActualHeight - values[i]);
                    line.Add(p);
                    Canvas.SetLeft(markers[i], p.X - 3.5);
                    Canvas.SetTop(markers[i], p.Y - 3.5);
                }
                curve.Points = line;
                var areaPoints = new PointCollection(line);
                areaPoints.Add(new Point(line.Last().X, overlay.ActualHeight));
                areaPoints.Add(new Point(line.First().X, overlay.ActualHeight));
                wash.Points = areaPoints;
            };
        }

        private DockPanel ChartPager(FrameworkElement caption, string previousName, string nextName,
            bool canGoBack, bool canGoForward, Action<int> action)
        {
            var pager = new DockPanel { Margin = new Thickness(0, -3, 0, 7) };
            var arrows = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (int step in new[] { -1, 1 })
            {
                string name = step < 0 ? previousName : nextName;
                var move = MakeButton(name, GuideIcons.Get(step < 0 ? "chevron-left" : "chevron-right", Ink, 15),
                    Brushes.Transparent, Hover, Brushes.Transparent, 26, 24);
                move.IsEnabled = step < 0 ? canGoBack : canGoForward;
                move.ToolTip = name;
                move.Click += delegate {
                    action(step);
                    animateUsage = MotionEnabled;
                    DrawChart();
                    FocusChartAction(name, step < 0 ? nextName : previousName);
                };
                arrows.Children.Add(move);
            }
            DockPanel.SetDock(arrows, Dock.Right);
            pager.Children.Add(arrows);
            pager.Children.Add(caption);
            return pager;
        }

        private void BuildUsageCalendar()
        {
            DateTime first = displayedUsage.Start, last = displayedUsage.End;
            var firstMonth = new DateTime(first.Year, first.Month, 1);
            var lastMonth = new DateTime(last.Year, last.Month, 1);
            var month = usageMonth ?? lastMonth;
            if (month < firstMonth) month = firstMonth;
            if (month > lastMonth) month = lastMonth;
            usageMonth = month;
            var title = UsageText(month.ToString("yyyy 年 M 月"), 13, Ink);
            chartPanel.Children.Add(ChartPager(title, "上个月", "下个月", month > firstMonth, month < lastMonth,
                step => usageMonth = month.AddMonths(step)));
            var dates = new UniformGrid { Columns = 7 };
            KeyboardNavigation.SetTabNavigation(dates, KeyboardNavigationMode.Once);
            KeyboardNavigation.SetDirectionalNavigation(dates, KeyboardNavigationMode.Contained);
            foreach (var name in "一二三四五六日")
            {
                var weekDay = UsageText("周" + name, 11.5, Muted);
                weekDay.TextAlignment = TextAlignment.Center;
                dates.Children.Add(weekDay);
            }
            int offset = ((int)month.DayOfWeek + 6) % 7;
            for (int i = 0; i < offset; i++) dates.Children.Add(new Border());
            int days = DateTime.DaysInMonth(month.Year, month.Month);
            var data = shortcutUsage.GetActivity(month, new DateTime(month.Year, month.Month, days));
            for (int day = 1; day <= days; day++)
            {
                var date = new DateTime(month.Year, month.Month, day);
                decimal count;
                data.TryGetValue(date, out count);
                int shade = ActivityShade(count, displayedUsage.PeakDayCount);
                bool active = date >= first && date <= last;
                var label = UsageText(day.ToString(), 12.5, active ? (shade >= 4 ? OnPrimary : Ink) : Muted);
                label.TextAlignment = TextAlignment.Center;
                if (!active) { label.Opacity = .45; dates.Children.Add(label); continue; }
                string note = UsageRange(date, date) + "  ·  " + count.ToString("N0") + " 次";
                var cell = UsageCell(note, label, UsageTemplates.Calendar);
                cell.Height = 30;
                cell.Background = ActivityShades[shade];
                cell.Margin = new Thickness(2);
                cell.ToolTip = note;
                cell.Click += delegate { OpenUsageDetails(date, date, null); };
                dates.Children.Add(cell);
            }
            if (animateUsage) RevealTrend(dates, 330);
            chartPanel.Children.Add(dates);
        }
    }
}
