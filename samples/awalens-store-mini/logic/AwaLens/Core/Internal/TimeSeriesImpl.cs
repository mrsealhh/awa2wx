using System;
using System.Collections.Generic;
using System.Globalization;

namespace AwaLens.Core;

internal static class TimeSeriesImpl
{
    private const long TicksPerMinute = TimeSpan.TicksPerMinute;
    private const long TicksPerHour = TimeSpan.TicksPerHour;
    private const long TicksPerDay = TimeSpan.TicksPerDay;

    // ---------------------------------------------------------------------
    // TryBuild
    // ---------------------------------------------------------------------

    public static bool TryBuild(
        LensDataset? data,
        string timeColumn,
        IReadOnlyList<string>? valueColumns,
        IReadOnlyList<FilterCondition>? filters,
        out TimeSeriesSource? source,
        out string? error)
    {
        source = null;
        error = null;

        if (data is null)
        {
            error = "时间列不存在或不是日期类型";
            return false;
        }
        int timeIdx = string.IsNullOrEmpty(timeColumn) ? -1 : data.ColumnIndex(timeColumn);
        if (timeIdx < 0 || timeIdx >= data.Kinds.Count || data.Kinds[timeIdx] != ColumnKind.Date)
        {
            error = "时间列不存在或不是日期类型";
            return false;
        }

        var names = new List<string>();
        var colIdxs = new List<int>();
        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        if (valueColumns is not null)
        {
            for (int i = 0; i < valueColumns.Count; i++)
            {
                string name = valueColumns[i] ?? string.Empty;
                if (name.Length == 0 || !seenNames.Add(name)) continue;
                int ci = data.ColumnIndex(name);
                if (ci < 0) continue;
                names.Add(name);
                colIdxs.Add(ci);
            }
        }
        if (names.Count == 0)
        {
            error = "未选择数值列";
            return false;
        }

        IReadOnlyList<int> rows = LensQuery.FilterRows(data, filters);
        int filtered = rows.Count;
        int colCount = names.Count;

        var tmpTicks = new long[filtered];
        var tmpValues = new double[colCount][];
        for (int c = 0; c < colCount; c++) tmpValues[c] = new double[filtered];

        int valid = 0;
        bool hasSubDay = false, hasSubHour = false;
        for (int k = 0; k < filtered; k++)
        {
            int r = rows[k];
            string timeRaw = data.GetRaw(r, timeIdx);
            if (!CellParsers.TryParseDate(timeRaw, out DateTime t)) continue;
            long tick = t.Ticks;
            if (tick % TicksPerDay != 0) hasSubDay = true;
            if (tick % TicksPerHour != 0) hasSubHour = true;
            tmpTicks[valid] = tick;
            for (int c = 0; c < colCount; c++)
            {
                string raw = data.GetRaw(r, colIdxs[c]);
                tmpValues[c][valid] = CellParsers.TryParseNumber(raw, out double v) ? v : double.NaN;
            }
            valid++;
        }

        if (valid == 0)
        {
            error = "没有可解析的时间数据";
            return false;
        }

        var order = new int[valid];
        for (int i = 0; i < valid; i++) order[i] = i;
        Array.Sort(tmpTicks, order, 0, valid);

        bool identity = valid == filtered;
        if (identity)
        {
            for (int i = 0; i < valid; i++)
            {
                if (order[i] != i)
                {
                    identity = false;
                    break;
                }
            }
        }

        long[] ticks;
        double[][] values;
        if (identity)
        {
            ticks = tmpTicks;
            values = tmpValues;
        }
        else
        {
            ticks = new long[valid];
            values = new double[colCount][];
            for (int c = 0; c < colCount; c++) values[c] = new double[valid];
            for (int i = 0; i < valid; i++)
            {
                ticks[i] = tmpTicks[i];
                int src = order[i];
                for (int c = 0; c < colCount; c++) values[c][i] = tmpValues[c][src];
            }
        }

        DateTime minTime = new(ticks[0]);
        DateTime maxTime = new(ticks[valid - 1]);

        double minStepMinutes = 0;
        bool hasStep = false;
        long prev = ticks[0];
        for (int i = 1; i < valid; i++)
        {
            long cur = ticks[i];
            if (cur == prev) continue;
            double gap = (cur - prev) / (double)TicksPerMinute;
            if (!hasStep || gap < minStepMinutes)
            {
                minStepMinutes = gap;
                hasStep = true;
            }
            prev = cur;
        }

        var result = new TimeSeriesSource();
        result.SetState(
            ticks,
            values,
            timeColumn,
            names.AsReadOnly(),
            minTime,
            maxTime,
            filtered,
            valid,
            hasSubDay,
            hasSubHour,
            minStepMinutes);
        source = result;
        return true;
    }

    // ---------------------------------------------------------------------
    // 粒度与桶辅助
    // ---------------------------------------------------------------------

    private static TimeGrain BaseGrain(double minStepMinutes)
    {
        if (minStepMinutes <= 45) return TimeGrain.Minute;
        if (minStepMinutes <= 240) return TimeGrain.Hour;
        if (minStepMinutes >= 20 * 1440) return TimeGrain.Month;
        if (minStepMinutes >= 6 * 1440) return TimeGrain.Week;
        return TimeGrain.Day;
    }

    private static TimeGrain NextGrain(TimeGrain grain) => grain switch
    {
        TimeGrain.Minute => TimeGrain.Hour,
        TimeGrain.Hour => TimeGrain.Day,
        TimeGrain.Day => TimeGrain.Week,
        TimeGrain.Week => TimeGrain.Month,
        _ => TimeGrain.Month,
    };

    private static long FloorToGrain(long ticks, TimeGrain grain)
    {
        switch (grain)
        {
            case TimeGrain.Minute:
                return ticks - ticks % TicksPerMinute;
            case TimeGrain.Hour:
                return ticks - ticks % TicksPerHour;
            case TimeGrain.Day:
                return ticks - ticks % TicksPerDay;
            case TimeGrain.Week:
            {
                DateTime d = new DateTime(ticks).Date;
                int offset = ((int)d.DayOfWeek + 6) % 7; // 周一为一周起点
                return d.AddDays(-offset).Ticks;
            }
            case TimeGrain.Month:
            {
                DateTime d = new DateTime(ticks);
                return new DateTime(d.Year, d.Month, 1).Ticks;
            }
            default:
                return ticks - ticks % TicksPerDay;
        }
    }

    private static long NextBucketTicks(long startTicks, TimeGrain grain)
    {
        switch (grain)
        {
            case TimeGrain.Minute:
                return startTicks + TicksPerMinute;
            case TimeGrain.Hour:
                return startTicks + TicksPerHour;
            case TimeGrain.Day:
                return startTicks + TicksPerDay;
            case TimeGrain.Week:
                return startTicks + 7 * TicksPerDay;
            case TimeGrain.Month:
            {
                DateTime d = new DateTime(startTicks);
                if (d.Year == 9999 && d.Month == 12) return long.MaxValue;
                return d.AddMonths(1).Ticks;
            }
            default:
                return startTicks + TicksPerDay;
        }
    }

    private static long EstimateBuckets(long startTicks, long endTicks, TimeGrain grain)
    {
        if (endTicks < startTicks) return 0;
        long first = FloorToGrain(startTicks, grain);
        long last = FloorToGrain(endTicks, grain);
        switch (grain)
        {
            case TimeGrain.Minute:
                return (last - first) / TicksPerMinute + 1;
            case TimeGrain.Hour:
                return (last - first) / TicksPerHour + 1;
            case TimeGrain.Day:
                return (last - first) / TicksPerDay + 1;
            case TimeGrain.Week:
                return (last - first) / (7 * TicksPerDay) + 1;
            case TimeGrain.Month:
            {
                DateTime a = new DateTime(first);
                DateTime b = new DateTime(last);
                return (long)(b.Year - a.Year) * 12L + (b.Month - a.Month) + 1L;
            }
            default:
                return (last - first) / TicksPerDay + 1;
        }
    }

    private static (TimeGrain Effective, bool Coarsened) ResolveGrain(
        TimeGrain baseGrain,
        TimeGrain requested,
        long spanStartTicks,
        long spanEndTicks,
        int maxBuckets,
        int maxAutoBuckets)
    {
        TimeGrain effective = requested == TimeGrain.Auto ? baseGrain : requested;
        long limit = requested == TimeGrain.Auto ? maxAutoBuckets : maxBuckets;
        bool coarsened = false;
        while (effective < TimeGrain.Month && EstimateBuckets(spanStartTicks, spanEndTicks, effective) > limit)
        {
            effective = NextGrain(effective);
            coarsened = true;
        }
        return (effective, coarsened);
    }

    private static int LowerBound(long[] ticks, long target)
    {
        int lo = 0, hi = ticks.Length;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (ticks[mid] < target) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    private static int UpperBound(long[] ticks, long target)
    {
        int lo = 0, hi = ticks.Length;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (ticks[mid] <= target) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    private static (double? Min, double? Max, double? Average) StatsOf(IReadOnlyList<double?> values)
    {
        double min = double.PositiveInfinity, max = double.NegativeInfinity, sum = 0;
        int n = 0;
        for (int i = 0; i < values.Count; i++)
        {
            double? nv = values[i];
            if (!nv.HasValue) continue;
            double v = nv.Value;
            if (double.IsNaN(v)) continue;
            n++;
            sum += v;
            if (v < min) min = v;
            if (v > max) max = v;
        }
        if (n == 0) return (null, null, null);
        return (min, max, sum / n);
    }

    private static double? AggregateValue(
        MeasureAggregate aggregate,
        double sum,
        int nonMissingCount,
        double min,
        double max,
        int rowCount)
    {
        switch (aggregate)
        {
            case MeasureAggregate.Sum:
                return nonMissingCount > 0 ? sum : 0d;
            case MeasureAggregate.Average:
                return nonMissingCount > 0 ? sum / nonMissingCount : null;
            case MeasureAggregate.Count:
                return rowCount;
            case MeasureAggregate.Min:
                return nonMissingCount > 0 ? min : null;
            case MeasureAggregate.Max:
                return nonMissingCount > 0 ? max : null;
            default:
                return nonMissingCount > 0 ? sum : 0d;
        }
    }

    private static string GrainUnit(TimeGrain grain) => grain switch
    {
        TimeGrain.Minute => "分钟",
        TimeGrain.Hour => "小时",
        TimeGrain.Day => "天",
        TimeGrain.Week => "周",
        TimeGrain.Month => "月",
        _ => "天",
    };

    private static string FormatBucketLabel(DateTime d, TimeGrain grain, TimeSpan span)
    {
        switch (grain)
        {
            case TimeGrain.Minute:
                return span.TotalDays <= 2d
                    ? d.ToString("HH:mm", CultureInfo.InvariantCulture)
                    : d.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
            case TimeGrain.Hour:
                return span.TotalDays <= 3d
                    ? d.ToString("HH:mm", CultureInfo.InvariantCulture)
                    : d.ToString("MM-dd HH时", CultureInfo.InvariantCulture);
            case TimeGrain.Day:
                return span.TotalDays <= 370d
                    ? d.ToString("MM-dd", CultureInfo.InvariantCulture)
                    : d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            case TimeGrain.Week:
                return d.ToString("MM-dd", CultureInfo.InvariantCulture);
            case TimeGrain.Month:
                return d.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            default:
                return d.ToString("MM-dd", CultureInfo.InvariantCulture);
        }
    }

    // ---------------------------------------------------------------------
    // Query
    // ---------------------------------------------------------------------

    private static List<int> ResolveQueryColumns(TimeSeriesSource source, IReadOnlyList<string>? requested)
    {
        var result = new List<int>();
        if (source.ValueColumns.Count == 0) return result;
        if (requested is null || requested.Count == 0)
        {
            for (int i = 0; i < source.ValueColumns.Count; i++) result.Add(i);
            return result;
        }
        var seen = new HashSet<int>();
        for (int k = 0; k < requested.Count; k++)
        {
            string name = requested[k] ?? string.Empty;
            for (int i = 0; i < source.ValueColumns.Count; i++)
            {
                if (!string.Equals(source.ValueColumns[i], name, StringComparison.Ordinal)) continue;
                if (seen.Add(i)) result.Add(i);
                break;
            }
        }
        return result;
    }

    public static TimeSeriesResult Query(
        TimeSeriesSource source,
        DateTime windowStart,
        DateTime windowEnd,
        TimeSeriesConfig config)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(config);

        int maxBuckets = Math.Max(50, config.MaxBuckets);
        int maxAutoBuckets = Math.Max(100, config.MaxAutoBuckets);
        TimeGrain baseGrain = BaseGrain(source.MinStepMinutes);
        long[] ticks = source.Ticks;

        long ws = windowStart.Ticks;
        long we = windowEnd.Ticks;
        int lo = LowerBound(ticks, ws);
        int hi = UpperBound(ticks, we) - 1;

        if (ticks.Length == 0 || lo > hi)
        {
            long wholeStart = source.MinTime.Ticks;
            long wholeEnd = source.MaxTime.Ticks;
            var (zeroGrain, zeroCoarsened) = ResolveGrain(baseGrain, config.Grain, wholeStart, wholeEnd, maxBuckets, maxAutoBuckets);
            return new TimeSeriesResult
            {
                TimeColumn = source.TimeColumn,
                RequestedGrain = config.Grain,
                Grain = zeroGrain,
                Coarsened = zeroCoarsened,
                Times = [],
                Labels = [],
                Lines = [],
                FilteredRows = source.FilteredRows,
                ValidRows = 0,
                MinTime = default,
                MaxTime = default,
            };
        }

        long clipStart = Math.Max(ws, source.MinTime.Ticks);
        long clipEnd = Math.Min(we, source.MaxTime.Ticks);
        var (grain, coarsened) = ResolveGrain(baseGrain, config.Grain, clipStart, clipEnd, maxBuckets, maxAutoBuckets);

        List<int> colIdxs = ResolveQueryColumns(source, config.ValueColumns);
        int colCount = colIdxs.Count;

        long firstFloor = FloorToGrain(ticks[lo], grain);
        long lastFloor = FloorToGrain(ticks[hi], grain);
        var starts = new List<long>();
        long cur = firstFloor;
        while (cur <= lastFloor)
        {
            starts.Add(cur);
            long next = NextBucketTicks(cur, grain);
            if (next <= cur) break;
            cur = next;
        }
        int bucketCount = starts.Count;

        var sums = new double[colCount][];
        var counts = new int[colCount][];
        var mins = new double[colCount][];
        var maxs = new double[colCount][];
        for (int c = 0; c < colCount; c++)
        {
            sums[c] = new double[bucketCount];
            counts[c] = new int[bucketCount];
            mins[c] = new double[bucketCount];
            maxs[c] = new double[bucketCount];
            for (int b = 0; b < bucketCount; b++)
            {
                mins[c][b] = double.PositiveInfinity;
                maxs[c][b] = double.NegativeInfinity;
            }
        }
        var rowCounts = new int[bucketCount];

        int bucket = 0;
        for (int r = lo; r <= hi; r++)
        {
            long floor = FloorToGrain(ticks[r], grain);
            while (bucket + 1 < bucketCount && starts[bucket + 1] <= floor) bucket++;
            rowCounts[bucket]++;
            for (int c = 0; c < colCount; c++)
            {
                double v = source.Values[colIdxs[c]][r];
                if (double.IsNaN(v)) continue;
                sums[c][bucket] += v;
                counts[c][bucket]++;
                if (v < mins[c][bucket]) mins[c][bucket] = v;
                if (v > maxs[c][bucket]) maxs[c][bucket] = v;
            }
        }

        TimeSpan span = TimeSpan.FromTicks(ticks[hi] - ticks[lo]);
        var times = new DateTime[bucketCount];
        var labels = new string[bucketCount];
        for (int b = 0; b < bucketCount; b++)
        {
            DateTime d = new DateTime(starts[b]);
            times[b] = d;
            labels[b] = FormatBucketLabel(d, grain, span);
        }

        var lines = new List<TimeSeriesLine>(colCount);
        for (int c = 0; c < colCount; c++)
        {
            var vals = new double?[bucketCount];
            for (int b = 0; b < bucketCount; b++)
            {
                vals[b] = AggregateValue(
                    config.Aggregate,
                    sums[c][b],
                    counts[c][b],
                    mins[c][b],
                    maxs[c][b],
                    rowCounts[b]);
            }
            var stats = StatsOf(vals);
            lines.Add(new TimeSeriesLine(
                source.ValueColumns[colIdxs[c]],
                vals,
                stats.Min,
                stats.Max,
                stats.Average));
        }

        return new TimeSeriesResult
        {
            TimeColumn = source.TimeColumn,
            RequestedGrain = config.Grain,
            Grain = grain,
            Coarsened = coarsened,
            Times = times,
            Labels = labels,
            Lines = lines,
            FilteredRows = source.FilteredRows,
            ValidRows = hi - lo + 1,
            MinTime = new DateTime(ticks[lo]),
            MaxTime = new DateTime(ticks[hi]),
        };
    }

    // ---------------------------------------------------------------------
    // ComparePeriods
    // ---------------------------------------------------------------------

    private readonly struct ParsedPeriod
    {
        public ParsedPeriod(string label, long startTicks, long endTicks)
        {
            Label = label;
            StartTicks = startTicks;
            EndTicks = endTicks;
        }

        public string Label { get; }
        public long StartTicks { get; }
        public long EndTicks { get; }
    }

    private static double?[] AggregateRange(
        TimeSeriesSource source,
        int colIdx,
        int lo,
        int hi,
        TimeGrain grain,
        MeasureAggregate aggregate)
    {
        long[] ticks = source.Ticks;
        long firstFloor = FloorToGrain(ticks[lo], grain);
        long lastFloor = FloorToGrain(ticks[hi], grain);
        var starts = new List<long>();
        long cur = firstFloor;
        while (cur <= lastFloor)
        {
            starts.Add(cur);
            long next = NextBucketTicks(cur, grain);
            if (next <= cur) break;
            cur = next;
        }
        int n = starts.Count;
        var sums = new double[n];
        var counts = new int[n];
        var mins = new double[n];
        var maxs = new double[n];
        var rowCounts = new int[n];
        for (int i = 0; i < n; i++)
        {
            mins[i] = double.PositiveInfinity;
            maxs[i] = double.NegativeInfinity;
        }

        int bucket = 0;
        for (int r = lo; r <= hi; r++)
        {
            long floor = FloorToGrain(ticks[r], grain);
            while (bucket + 1 < n && starts[bucket + 1] <= floor) bucket++;
            rowCounts[bucket]++;
            double v = source.Values[colIdx][r];
            if (double.IsNaN(v)) continue;
            sums[bucket] += v;
            counts[bucket]++;
            if (v < mins[bucket]) mins[bucket] = v;
            if (v > maxs[bucket]) maxs[bucket] = v;
        }

        var vals = new double?[n];
        for (int i = 0; i < n; i++)
        {
            vals[i] = AggregateValue(aggregate, sums[i], counts[i], mins[i], maxs[i], rowCounts[i]);
        }
        return vals;
    }

    public static PeriodComparisonResult ComparePeriods(
        TimeSeriesSource source,
        string valueColumn,
        IReadOnlyList<PeriodText>? periods,
        PeriodAlignMode align,
        TimeSeriesConfig config)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(config);

        int maxBuckets = Math.Max(50, config.MaxBuckets);
        int maxAutoBuckets = Math.Max(100, config.MaxAutoBuckets);
        TimeGrain baseGrain = BaseGrain(source.MinStepMinutes);
        var warnings = new List<string>();

        void AddWarning(string text)
        {
            if (!warnings.Contains(text)) warnings.Add(text);
        }

        int colIdx = -1;
        string wanted = valueColumn ?? string.Empty;
        for (int i = 0; i < source.ValueColumns.Count; i++)
        {
            if (string.Equals(source.ValueColumns[i], wanted, StringComparison.Ordinal))
            {
                colIdx = i;
                break;
            }
        }
        if (colIdx < 0)
        {
            AddWarning($"数值列“{wanted}”不存在，无法叠加对比");
            var (badGrain, badCoarsened) = ResolveGrain(baseGrain, config.Grain, source.MinTime.Ticks, source.MaxTime.Ticks, maxBuckets, maxAutoBuckets);
            return new PeriodComparisonResult
            {
                Aggregate = config.Aggregate,
                Align = align,
                RequestedGrain = config.Grain,
                Grain = badGrain,
                Coarsened = badCoarsened,
                Labels = [],
                Lines = [],
                Warnings = warnings,
                MinTime = source.MinTime,
                MaxTime = source.MaxTime,
            };
        }

        var validPeriods = new List<ParsedPeriod>();
        if (periods is not null)
        {
            for (int i = 0; i < periods.Count; i++)
            {
                PeriodText? p = periods[i];
                if (p is null) continue;
                string label = p.Label ?? string.Empty;
                if (!CellParsers.TryParseDate(p.StartText, out DateTime start) ||
                    !CellParsers.TryParseDate(p.EndText, out DateTime end))
                {
                    AddWarning($"时段 {label} 时间格式无法识别，已跳过");
                    continue;
                }

                string endRaw = (p.EndText ?? string.Empty).Trim();
                bool endDateOnly = endRaw.Length <= 10 || endRaw.IndexOf(':') < 0;
                if (endDateOnly)
                {
                    end = end.Date == DateTime.MaxValue.Date
                        ? DateTime.MaxValue
                        : end.Date.AddDays(1).AddTicks(-1);
                }

                if (end < start)
                {
                    AddWarning($"时段 {label} 结束早于开始，已跳过");
                    continue;
                }
                validPeriods.Add(new ParsedPeriod(label, start.Ticks, end.Ticks));
            }
        }

        if (validPeriods.Count == 0)
        {
            var (emptyGrain, emptyCoarsened) = ResolveGrain(baseGrain, config.Grain, source.MinTime.Ticks, source.MaxTime.Ticks, maxBuckets, maxAutoBuckets);
            return new PeriodComparisonResult
            {
                Aggregate = config.Aggregate,
                Align = align,
                RequestedGrain = config.Grain,
                Grain = emptyGrain,
                Coarsened = emptyCoarsened,
                Labels = [],
                Lines = [],
                Warnings = warnings,
                MinTime = source.MinTime,
                MaxTime = source.MaxTime,
            };
        }

        ParsedPeriod maxSpanPeriod = validPeriods[0];
        TimeSpan maxSpan = TimeSpan.FromTicks(maxSpanPeriod.EndTicks - maxSpanPeriod.StartTicks);
        for (int i = 1; i < validPeriods.Count; i++)
        {
            TimeSpan s = TimeSpan.FromTicks(validPeriods[i].EndTicks - validPeriods[i].StartTicks);
            if (s > maxSpan)
            {
                maxSpan = s;
                maxSpanPeriod = validPeriods[i];
            }
        }

        var (grain, coarsened) = ResolveGrain(baseGrain, config.Grain, maxSpanPeriod.StartTicks, maxSpanPeriod.EndTicks, maxBuckets, maxAutoBuckets);

        PeriodAlignMode effectiveAlign = align;
        if (align == PeriodAlignMode.Clock && (grain == TimeGrain.Minute || grain == TimeGrain.Week))
        {
            effectiveAlign = PeriodAlignMode.Relative;
            AddWarning("同钟点对齐仅支持小时 / 天 / 月粒度，已改用相对位置对齐");
        }

        long[] ticks = source.Ticks;
        var included = new List<(ParsedPeriod Period, int Lo, int Hi)>();
        for (int i = 0; i < validPeriods.Count; i++)
        {
            ParsedPeriod p = validPeriods[i];
            int lo = LowerBound(ticks, p.StartTicks);
            int hi = UpperBound(ticks, p.EndTicks) - 1;
            if (lo > hi)
            {
                AddWarning($"时段 {p.Label} 在所选窗口内没有数据，已跳过");
                continue;
            }
            included.Add((p, lo, hi));
        }

        if (included.Count == 0)
        {
            return new PeriodComparisonResult
            {
                Aggregate = config.Aggregate,
                Align = effectiveAlign,
                RequestedGrain = config.Grain,
                Grain = grain,
                Coarsened = coarsened,
                Labels = [],
                Lines = [],
                Warnings = warnings,
                MinTime = source.MinTime,
                MaxTime = source.MaxTime,
            };
        }

        var lines = new List<PeriodLine>(included.Count);
        IReadOnlyList<string> labels;

        if (effectiveAlign == PeriodAlignMode.Relative)
        {
            int maxLen = 0;
            var built = new List<(PeriodLine Line, int Length)>(included.Count);
            for (int k = 0; k < included.Count; k++)
            {
                var inc = included[k];
                double?[] vals = AggregateRange(source, colIdx, inc.Lo, inc.Hi, grain, config.Aggregate);
                if (vals.Length > maxLen) maxLen = vals.Length;
                var stats = StatsOf(vals);
                var line = new PeriodLine(
                    inc.Period.Label,
                    vals,
                    stats.Min,
                    stats.Max,
                    stats.Average,
                    inc.Hi - inc.Lo + 1,
                    new DateTime(ticks[inc.Lo]),
                    new DateTime(ticks[inc.Hi]));
                built.Add((line, vals.Length));
            }
            for (int k = 0; k < built.Count; k++) lines.Add(built[k].Line);

            string unit = GrainUnit(grain);
            var relLabels = new string[maxLen];
            for (int i = 0; i < maxLen; i++)
            {
                relLabels[i] = "第" + (i + 1).ToString(CultureInfo.InvariantCulture) + unit;
            }
            labels = relLabels;
        }
        else
        {
            // Clock：Hour / Day / Month
            var phaseLabels = new List<string>();
            Dictionary<int, int>? dayPhaseMap = null;
            int phaseCount;

            if (grain == TimeGrain.Hour)
            {
                phaseCount = 24;
                for (int h = 0; h < 24; h++) phaseLabels.Add(h.ToString(CultureInfo.InvariantCulture) + "时");
            }
            else if (grain == TimeGrain.Month)
            {
                phaseCount = 12;
                for (int m = 1; m <= 12; m++) phaseLabels.Add(m.ToString(CultureInfo.InvariantCulture) + "月");
            }
            else
            {
                // Day：排序各时段的月-日并集（按月份、日排序，跨年份合并）
                var keySet = new HashSet<int>();
                for (int k = 0; k < included.Count; k++)
                {
                    var inc = included[k];
                    for (int r = inc.Lo; r <= inc.Hi; r++)
                    {
                        DateTime d = new DateTime(ticks[r]);
                        keySet.Add(d.Month * 100 + d.Day);
                    }
                }
                var keys = new List<int>(keySet);
                keys.Sort();
                dayPhaseMap = new Dictionary<int, int>(keys.Count);
                for (int i = 0; i < keys.Count; i++)
                {
                    int key = keys[i];
                    dayPhaseMap[key] = i;
                    phaseLabels.Add((key / 100).ToString("00", CultureInfo.InvariantCulture) + "-" +
                                    (key % 100).ToString("00", CultureInfo.InvariantCulture));
                }
                phaseCount = keys.Count;
            }

            for (int k = 0; k < included.Count; k++)
            {
                var inc = included[k];
                var sums = new double[phaseCount];
                var counts = new int[phaseCount];
                var mins = new double[phaseCount];
                var maxs = new double[phaseCount];
                var rowCounts = new int[phaseCount];
                for (int i = 0; i < phaseCount; i++)
                {
                    mins[i] = double.PositiveInfinity;
                    maxs[i] = double.NegativeInfinity;
                }

                for (int r = inc.Lo; r <= inc.Hi; r++)
                {
                    DateTime d = new DateTime(ticks[r]);
                    int phase;
                    if (grain == TimeGrain.Hour) phase = d.Hour;
                    else if (grain == TimeGrain.Month) phase = d.Month - 1;
                    else phase = dayPhaseMap![d.Month * 100 + d.Day];

                    rowCounts[phase]++;
                    double v = source.Values[colIdx][r];
                    if (double.IsNaN(v)) continue;
                    sums[phase] += v;
                    counts[phase]++;
                    if (v < mins[phase]) mins[phase] = v;
                    if (v > maxs[phase]) maxs[phase] = v;
                }

                var vals = new double?[phaseCount];
                for (int i = 0; i < phaseCount; i++)
                {
                    vals[i] = AggregateValue(config.Aggregate, sums[i], counts[i], mins[i], maxs[i], rowCounts[i]);
                }
                var stats = StatsOf(vals);
                lines.Add(new PeriodLine(
                    inc.Period.Label,
                    vals,
                    stats.Min,
                    stats.Max,
                    stats.Average,
                    inc.Hi - inc.Lo + 1,
                    new DateTime(ticks[inc.Lo]),
                    new DateTime(ticks[inc.Hi])));
            }
            labels = phaseLabels;
        }

        return new PeriodComparisonResult
        {
            Aggregate = config.Aggregate,
            Align = effectiveAlign,
            RequestedGrain = config.Grain,
            Grain = grain,
            Coarsened = coarsened,
            Labels = labels,
            Lines = lines,
            Warnings = warnings,
            MinTime = source.MinTime,
            MaxTime = source.MaxTime,
        };
    }
}
