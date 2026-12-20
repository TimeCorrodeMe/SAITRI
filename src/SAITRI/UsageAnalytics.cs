using System;
using System.Collections.Generic;
using System.Linq;

namespace AtriKeys
{
    internal enum UsagePeriod { Today, Week, Month, All }

    internal sealed class UsageKeyMetric
    {
        internal string Keys, Title, Category;
        internal decimal Count;
    }

    internal sealed class UsageCategoryMetric
    {
        internal string Name;
        internal decimal Count;
    }

    internal sealed class UsageTrendPoint
    {
        internal DateTime Start, End;
        internal decimal Count;
    }

    internal sealed class UsageSnapshot
    {
        internal DateTime Start, End;
        internal DateTime? PreviousStart, PreviousEnd, FirstActiveDay, PeakDay;
        internal decimal Total, PeakDayCount;
        internal decimal? PreviousTotal;
        internal int ActiveDays, CurrentStreak, LongestStreak;
        internal int DistinctKeys { get { return Ranking.Count; } }
        internal List<UsageKeyMetric> Ranking;
        internal List<UsageCategoryMetric> Categories;
        internal List<UsageTrendPoint> Trend, WeeklyTrend;
        internal readonly Dictionary<DateTime, decimal> Activity = new Dictionary<DateTime, decimal>();
    }

    internal sealed partial class ShortcutUsage
    {
        private readonly Dictionary<string, string> categories = new Dictionary<string, string>();
        private readonly Dictionary<UsagePeriod, UsageSnapshot> snapshots = new Dictionary<UsagePeriod, UsageSnapshot>();

        private IEnumerable<DateTime> RecordedDays(DateTime start, DateTime end)
        {
            return saved.Keys.Union(pending.Keys).Where(d => d >= start && d <= end).OrderBy(d => d);
        }

        // Use the same per-day saturation as the TSV writer when a chord has both saved and unsaved hits.
        private IEnumerable<UsageRow> DayRows(DateTime day)
        {
            Dictionary<string, UsageRow> onDisk, increments;
            if (!saved.TryGetValue(day, out onDisk)) return pending[day].Values;
            if (!pending.TryGetValue(day, out increments)) return onDisk.Values;
            var merged = new Dictionary<string, UsageRow>();
            Merge(merged, onDisk);
            Merge(merged, increments);
            return merged.Values;
        }

        private void AddKeyMetrics(Dictionary<string, UsageKeyMetric> totals, IEnumerable<UsageRow> rows)
        {
            foreach (var row in rows)
            {
                UsageKeyMetric metric;
                if (!totals.TryGetValue(row.Keys, out metric))
                {
                    string category;
                    if (!categories.TryGetValue(row.Keys, out category)) category = "未分类";
                    metric = new UsageKeyMetric { Keys = row.Keys, Category = category };
                    totals.Add(row.Keys, metric);
                }
                string title;
                metric.Title = titles.TryGetValue(row.Keys, out title) ? title : row.Title;
                metric.Count += row.Count;
            }
        }

        private static List<UsageKeyMetric> SortRanking(Dictionary<string, UsageKeyMetric> totals)
        {
            return totals.Values.OrderByDescending(row => row.Count).ThenBy(row => row.Keys, StringComparer.Ordinal).ToList();
        }

        internal List<UsageKeyMetric> GetRangeRanking(DateTime start, DateTime end)
        {
            lock (sync)
            {
                DateTime today = localDay().Date;
                var totals = new Dictionary<string, UsageKeyMetric>();
                foreach (DateTime day in RecordedDays(start.Date, end.Date < today ? end.Date : today))
                    AddKeyMetrics(totals, DayRows(day));
                return SortRanking(totals);
            }
        }

        private static DateTime DaysBefore(DateTime end, int days)
        {
            return end.AddDays(-Math.Min((end - DateTime.MinValue).Days, days));
        }

        // Past a month, use calendar weeks or months. Bound the number of plotted buckets even
        // when importing many years or a valid but unexpectedly early date in an old TSV.
        private static List<UsageTrendPoint> BuildTrend(DateTime start, DateTime end, bool weekly)
        {
            int span = (end - start).Days + 1;
            int lastMonth = (end.Year - 1) * 12 + end.Month - 1;
            int monthCount = lastMonth - ((start.Year - 1) * 12 + start.Month - 1) + 1;
            int monthsPerBucket = 1;
            if (!weekly && span > 7 * 30)
            {
                int[] strides = { 1, 2, 3, 6, 12, 24, 60, 120, 240, 600, 1200, 6000 };
                monthsPerBucket = strides.First(n => monthCount <= 30 * n);
            }
            var trend = new List<UsageTrendPoint>();
            DateTime cursor = start;
            while (true)
            {
                DateTime bucketEnd = cursor;
                if (weekly)
                {
                    // Day zero in the proleptic Gregorian calendar is a Monday.
                    int bucketDays = 7 * ((span + 209) / 210);
                    int dayNumber = (cursor - DateTime.MinValue).Days;
                    int remaining = bucketDays - 1 - dayNumber % bucketDays;
                    bucketEnd = cursor.AddDays(Math.Min(remaining, (end - cursor).Days));
                }
                else if (span > 7 * 30)
                {
                    int month = (cursor.Year - 1) * 12 + cursor.Month - 1;
                    int nextMonth = (month / monthsPerBucket + 1) * monthsPerBucket;
                    bucketEnd = nextMonth > lastMonth ? end :
                        new DateTime(nextMonth / 12 + 1, nextMonth % 12 + 1, 1).AddDays(-1);
                }
                else if (span > 31)
                {
                    int untilSunday = (7 - (int)cursor.DayOfWeek) % 7;
                    bucketEnd = cursor.AddDays(Math.Min(untilSunday, (end - cursor).Days));
                }
                trend.Add(new UsageTrendPoint { Start = cursor, End = bucketEnd });
                if (bucketEnd == end) break;
                cursor = bucketEnd.AddDays(1);
            }
            return trend;
        }

        internal List<UsageTrendPoint> GetTrend(UsagePeriod period, bool weekly)
        {
            var snapshot = GetSnapshot(period);
            return weekly ? snapshot.WeeklyTrend : snapshot.Trend;
        }

        internal Dictionary<DateTime, decimal> GetActivity(DateTime start, DateTime end)
        {
            lock (sync)
            {
                DateTime today = localDay().Date;
                return RecordedDays(start.Date, end.Date < today ? end.Date : today)
                    .ToDictionary(day => day, day => DayRows(day).Sum(row => (decimal)row.Count));
            }
        }

        // Each page keeps a readable number of bars. Calendar weeks always begin on Monday,
        // including when the first or last week only partly overlaps the selected period.
        internal List<UsageTrendPoint> GetTrendPage(UsagePeriod period, bool weekly, int pageFromLatest, out int pageCount)
        {
            lock (sync)
            {
                var snapshot = GetSnapshot(period);
                int firstDay = (snapshot.Start - DateTime.MinValue).Days;
                int lastDay = (snapshot.End - DateTime.MinValue).Days;
                int daysPerBar = weekly ? 7 : 1;
                int barsPerPage = weekly ? 30 : 31;
                int firstBar = firstDay / daysPerBar, lastBar = lastDay / daysPerBar;
                pageCount = (lastBar - firstBar) / barsPerPage + 1;
                int page = Math.Max(0, Math.Min(pageFromLatest, pageCount - 1));
                int endBar = lastBar - page * barsPerPage;
                int startBar = Math.Max(firstBar, endBar - barsPerPage + 1);
                int pageStart = Math.Max(firstDay, startBar * daysPerBar);
                int pageEnd = Math.Min(lastDay, (endBar + 1) * daysPerBar - 1);
                var start = DateTime.MinValue.AddDays(pageStart);
                var end = DateTime.MinValue.AddDays(pageEnd);
                var points = BuildTrend(start, end, weekly);
                foreach (var pair in GetActivity(start, end))
                {
                    int index = (pair.Key - DateTime.MinValue).Days / daysPerBar - startBar;
                    points[index].Count += pair.Value;
                }
                return points;
            }
        }

        internal UsageSnapshot GetSnapshot(UsagePeriod period)
        {
            lock (sync)
            {
                var today = localDay().Date;
                UsageSnapshot existing;
                if (snapshots.TryGetValue(period, out existing) && existing.End == today) return existing;

                var days = RecordedDays(DateTime.MinValue, today).ToList();
                var snapshot = new UsageSnapshot { End = today };
                if (days.Count > 0) snapshot.FirstActiveDay = days[0];
                int window;
                switch (period)
                {
                    case UsagePeriod.Today: window = 1; break;
                    case UsagePeriod.Week: window = 7; break;
                    case UsagePeriod.Month: window = 30; break;
                    case UsagePeriod.All: window = 0; break;
                    default: throw new ArgumentOutOfRangeException("period");
                }
                snapshot.Start = window == 0 ? snapshot.FirstActiveDay ?? today : DaysBefore(today, window - 1);
                if (window > 0 && (snapshot.Start - DateTime.MinValue).Days >= window)
                {
                    snapshot.PreviousStart = snapshot.Start.AddDays(-window);
                    snapshot.PreviousEnd = snapshot.Start.AddDays(-1);
                    // The old format only stores days with activity. Its first recorded day is the
                    // earliest known coverage; an earlier comparison would silently assume zeros.
                    if (snapshot.FirstActiveDay <= snapshot.PreviousStart) snapshot.PreviousTotal = 0;
                }
                snapshot.Trend = BuildTrend(snapshot.Start, today, false);
                snapshot.WeeklyTrend = BuildTrend(snapshot.Start, today, true);
                DateTime activityStart = DaysBefore(today, 364);
                int bucket = 0, weekBucket = 0, streak = 0;
                DateTime? previousDay = null;
                var totals = new Dictionary<string, UsageKeyMetric>();
                foreach (DateTime day in days)
                {
                    streak = previousDay.HasValue && (day - previousDay.Value).Days == 1 ? streak + 1 : 1;
                    snapshot.LongestStreak = Math.Max(snapshot.LongestStreak, streak);
                    previousDay = day;
                    bool comparison = snapshot.PreviousTotal.HasValue && day >= snapshot.PreviousStart && day <= snapshot.PreviousEnd;
                    if (day < activityStart && day < snapshot.Start && !comparison) continue;
                    var rows = DayRows(day);
                    decimal count = rows.Sum(row => (decimal)row.Count);
                    if (day >= activityStart) snapshot.Activity.Add(day, count);
                    if (comparison) snapshot.PreviousTotal += count;
                    if (day < snapshot.Start) continue;
                    AddKeyMetrics(totals, rows);
                    snapshot.Total += count;
                    if (count >= snapshot.PeakDayCount)
                    {
                        snapshot.PeakDayCount = count;
                        snapshot.PeakDay = day;
                    }
                    snapshot.ActiveDays++;
                    while (snapshot.Trend[bucket].End < day) bucket++;
                    snapshot.Trend[bucket].Count += count;
                    while (snapshot.WeeklyTrend[weekBucket].End < day) weekBucket++;
                    snapshot.WeeklyTrend[weekBucket].Count += count;
                }
                if (previousDay.HasValue && (today - previousDay.Value).Days <= 1) snapshot.CurrentStreak = streak;
                snapshot.Ranking = SortRanking(totals);
                snapshot.Categories = snapshot.Ranking.GroupBy(row => row.Category)
                    .Select(group => new UsageCategoryMetric { Name = group.Key, Count = group.Sum(row => row.Count) })
                    .OrderByDescending(row => row.Count).ThenBy(row => row.Name, StringComparer.Ordinal).ToList();
                snapshots[period] = snapshot;
                return snapshot;
            }
        }
    }
}
