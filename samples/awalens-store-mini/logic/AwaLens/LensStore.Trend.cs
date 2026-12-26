using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AwaLens.Core;
using AwAUI.UI;

namespace AwaLens;

/// <summary>趋势对比的两种模式：多指标同轴 / 多时段叠加。</summary>
public enum TrendKind
{
    Metrics,
    Periods,
}

/// <summary>趋势图中一条线的绘图视图（Values 为当前展示变换后的数值，NaN 已替换为 0）。</summary>
public sealed record TrendLineView(
    int ColorIndex,
    string Name,
    IReadOnlyList<double> Values,
    string StatText,
    double? RawMin,
    double? RawMax,
    double? RawAverage);

/// <summary>重合度卡片视图。</summary>
public sealed record TrendSimilarityView(
    string RowKey,
    string LabelA,
    string LabelB,
    string Verdict,
    string OverlapText,
    string CorrelationText,
    double BarWidth,
    string BarColor,
    string Detail,
    int SampleCount);

/// <summary>趋势页一次计算后的完整展示快照（UI 只读渲染）。</summary>
public sealed record TrendSnapshot
{
    public TrendKind Mode { get; init; }
    public bool HasData { get; init; }
    public string EmptyTitle { get; init; } = string.Empty;
    public string EmptyDesc { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string FootHint { get; init; } = string.Empty;
    public string WindowLabel { get; init; } = string.Empty;
    public string? Notice { get; init; }
    public IReadOnlyList<string> Labels { get; init; } = [];
    /// <summary>已抽稀的 X 轴刻度文本（避免 72 个小时标签挤在轴上），Labels 保留完整标签。</summary>
    public IReadOnlyList<string> AxisLabels { get; init; } = [];
    public IReadOnlyList<TrendLineView> Lines { get; init; } = [];
    public IReadOnlyList<TrendSimilarityView> Similarities { get; init; } = [];
    public int SimilarityTotal { get; init; }
    public double? AverageCorrelation { get; init; }
    public double? AverageOverlap { get; init; }
    public string OverallText { get; init; } = string.Empty;
    public TimeGrain EffectiveGrain { get; init; }
    public double ViewStart { get; init; }
    public double ViewEnd { get; init; } = 1d;
    public bool IsZoomed => ViewStart > 0.0005 || ViewEnd < 0.9995;
    public int LineCount => Lines.Count;
    public int PointCount => Labels.Count;

    public static TrendSnapshot Empty(string title, string desc, string window = "", TrendKind mode = TrendKind.Metrics) => new()
    {
        HasData = false,
        EmptyTitle = title,
        EmptyDesc = desc,
        WindowLabel = window,
        Mode = mode,
        ViewStart = 0d,
        ViewEnd = 1d,
    };
}

public sealed partial class LensStore
{
    const int TrendMaxBuckets = 4000;
    const int TrendAutoMaxBuckets = 1800;
    const int TrendAutoMaxZoomDays = 1;

    TimeSeriesSource? _trendSource;
    string _trendSourceKey = string.Empty;
    string _trendSourceError = string.Empty;
    bool _trendNormalizeTouched;

    // ------------------------------------------------------------------ reactive trend state

    public State<TrendKind> TrendMode { get; } = new(TrendKind.Metrics);
    public State<string> TrendTimeColumn { get; } = new(string.Empty);
    public State<IReadOnlyList<string>> TrendValueColumns { get; } = new(Array.Empty<string>());
    public State<TimeGrain> TrendGrain { get; } = new(TimeGrain.Auto);
    public State<MeasureAggregate> TrendAggregate { get; } = new(MeasureAggregate.Sum);
    public State<SeriesNormalize> TrendNormalize { get; } = new(SeriesNormalize.Raw);
    public State<string> PeriodMeasure { get; } = new(string.Empty);
    public State<IReadOnlyList<PeriodText>> TrendPeriods { get; } = new(Array.Empty<PeriodText>());
    public State<PeriodAlignMode> TrendAlign { get; } = new(PeriodAlignMode.Relative);
    public State<double> TrendViewStart { get; } = new(0d);
    public State<double> TrendViewEnd { get; } = new(1d);
    public State<int> TrendQuickDays { get; } = new(0);
    public State<TrendSnapshot> TrendResult { get; } = new(TrendSnapshot.Empty("趋势对比", string.Empty));

    // ------------------------------------------------------------------ dataset setup / reset

    void InitTrendFor(LensDataset d) => ResetTrendFor(d);

    void ResetTrendFor(LensDataset d)
    {
        _trendSource = null;
        _trendSourceKey = string.Empty;
        _trendSourceError = string.Empty;
        _trendNormalizeTouched = false;

        string dateCol = string.Empty;
        for (int i = 0; i < d.ColumnCount; i++)
        {
            if (d.Kinds[i] == ColumnKind.Date)
            {
                dateCol = d.Columns[i];
                break;
            }
        }

        var numeric = NumericColumns(d, suggestedFirst: true);
        var picks = new List<string>();
        foreach (var c in numeric)
        {
            if (picks.Count >= 3) break;
            if (!IsRateLikeMetric(c)) picks.Add(c);
        }
        foreach (var c in numeric)
        {
            if (picks.Count >= 2) break;
            if (!picks.Contains(c)) picks.Add(c);
        }
        if (picks.Count == 0) picks = numeric.Take(2).ToList();

        TrendMode.Value = TrendKind.Metrics;
        TrendTimeColumn.Value = dateCol;
        TrendValueColumns.Value = picks;
        TrendGrain.Value = TimeGrain.Auto;
        TrendAggregate.Value = picks.Count > 0 ? DefaultAggregate(picks[0]) : MeasureAggregate.Sum;
        TrendNormalize.Value = picks.Count > 1 ? SeriesNormalize.MinMax : SeriesNormalize.Raw;
        TrendViewStart.Value = 0d;
        TrendViewEnd.Value = 1d;
        TrendQuickDays.Value = 0;
        PeriodMeasure.Value = picks.Count > 0 ? picks[0] : string.Empty;
        TrendPeriods.Value = Array.Empty<PeriodText>();
        TrendAlign.Value = PeriodAlignMode.Relative;
        RefreshTrend();
    }

    /// <summary>数值列（建议度量优先），供 UI 渲染指标选择芯片。</summary>
    public IReadOnlyList<string> TrendNumericColumns()
    {
        var d = Data.Value;
        var suggested = LensQuery.SuggestMeasureColumns(d);
        var list = new List<string>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in suggested)
        {
            if (used.Add(s)) list.Add(s);
        }
        for (int i = 0; i < d.ColumnCount; i++)
        {
            if (d.Kinds[i] is ColumnKind.Integer or ColumnKind.Decimal && used.Add(d.Columns[i]))
            {
                list.Add(d.Columns[i]);
            }
        }
        return list;
    }

    public IReadOnlyList<string> TrendDateColumns()
    {
        var d = Data.Value;
        var list = new List<string>();
        for (int i = 0; i < d.ColumnCount; i++)
        {
            if (d.Kinds[i] == ColumnKind.Date) list.Add(d.Columns[i]);
        }
        return list;
    }

    static List<string> NumericColumns(LensDataset d, bool suggestedFirst)
        => LensQuery.SuggestMeasureColumns(d).ToList();

    static bool IsRateLikeMetric(string name)
        => name.Contains("单价", StringComparison.Ordinal) || name.Contains("均价", StringComparison.Ordinal) ||
           name.Contains("价格", StringComparison.Ordinal) || name.Contains("评分", StringComparison.Ordinal) ||
           name.Contains("NPS", StringComparison.OrdinalIgnoreCase) || name.Contains("温", StringComparison.Ordinal) ||
           name.Contains("湿度", StringComparison.Ordinal) || name.Contains("首响", StringComparison.Ordinal) ||
           name.Contains("率", StringComparison.Ordinal) || name.Contains("分钟", StringComparison.Ordinal) ||
           name.Contains("时长", StringComparison.Ordinal) || name.Contains("占比", StringComparison.Ordinal);

    // ------------------------------------------------------------------ source cache

    void EnsureTrendSource()
    {
        var d = Data.Value;
        string timeCol = TrendTimeColumn.Value;
        if (timeCol.Length == 0 || d.ColumnIndex(timeCol) < 0 || KindOf(timeCol) != ColumnKind.Date)
        {
            _trendSource = null;
            _trendSourceError = "当前数据集没有可识别的时间列。请导入包含时间列（如 2025-06-18 10:30）的 CSV。";
            return;
        }

        List<string> cols;
        if (TrendMode.Value == TrendKind.Metrics)
        {
            cols = TrendValueColumns.Value.Where(c => ValidColumn(d, c) && KindOf(c) is ColumnKind.Integer or ColumnKind.Decimal).ToList();
            if (cols.Count == 0)
            {
                _trendSource = null;
                _trendSourceError = "请至少选择一个数值指标。";
                return;
            }
        }
        else
        {
            string measure = PeriodMeasure.Value;
            if (measure.Length == 0 || !ValidColumn(d, measure) || KindOf(measure) is not (ColumnKind.Integer or ColumnKind.Decimal))
            {
                _trendSource = null;
                _trendSourceError = "请选择一个数值度量列。";
                return;
            }
            cols = [measure];
        }

        string key = d.Id + "\u001e" + d.Name + "\u001e" + d.RowCount + "\u001e" + timeCol + "\u001e" +
                     string.Join("\u001f", cols) + "\u001e" + FilterSummary;
        if (_trendSource is not null && key == _trendSourceKey) return;

        _trendSourceKey = key;
        try
        {
            if (TimeSeriesSource.TryBuild(d, timeCol, cols, Filters.Value, out var src, out var err) && src is not null)
            {
                _trendSource = src;
                _trendSourceError = string.Empty;
            }
            else
            {
                _trendSource = null;
                _trendSourceError = err ?? "无法解析时间列数据。";
            }
        }
        catch (Exception ex)
        {
            _trendSource = null;
            _trendSourceError = "读取时间序列失败：" + ex.Message;
        }
    }

    // ------------------------------------------------------------------ compute

    /// <summary>重新计算趋势快照（所有趋势配置/缩放/筛选变化的统一出口）。</summary>
    public void RefreshTrend()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            TrendResult.Value = ComputeTrend();
        }
        catch (Exception ex)
        {
            TrendResult.Value = TrendSnapshot.Empty("趋势计算失败", ex.Message, string.Empty, TrendMode.Value);
        }
        finally
        {
            sw.Stop();
            TrendPerf.Value = "计算 " + FormatMs(sw.Elapsed.TotalMilliseconds);
        }
    }

    TrendSnapshot ComputeTrend()
    {
        TrendKind mode = TrendMode.Value;
        var d = Data.Value;
        string timeCol = TrendTimeColumn.Value;
        if (timeCol.Length == 0 || !ValidColumn(d, timeCol) || KindOf(timeCol) != ColumnKind.Date)
        {
            return TrendSnapshot.Empty("没有可用的时间列",
                "当前数据集没有识别到日期 / 时间列。导入包含时间列（如 2025-06-18 10:30）的 CSV 后即可使用趋势对比。",
                string.Empty, mode);
        }

        EnsureTrendSource();
        if (_trendSource is null)
        {
            return TrendSnapshot.Empty(mode == TrendKind.Metrics ? "无法绘制趋势" : "无法叠加时段",
                string.IsNullOrEmpty(_trendSourceError) ? "没有可用的时间数据。" : _trendSourceError, string.Empty, mode);
        }

        double vs = Math.Clamp(TrendViewStart.Value, 0d, 1d);
        double ve = Math.Clamp(TrendViewEnd.Value, 0d, 1d);
        if (ve < vs) (vs, ve) = (ve, vs);
        if (ve - vs < 0.0008)
        {
            ve = Math.Min(1d, vs + 0.0008);
            vs = Math.Max(0d, ve - 0.0008);
        }

        return mode == TrendKind.Metrics
            ? ComputeMetricTrend(_trendSource, vs, ve)
            : ComputePeriodTrend(_trendSource, vs, ve);
    }

    TrendSnapshot ComputeMetricTrend(TimeSeriesSource source, double vs, double ve)
    {
        string timeCol = TrendTimeColumn.Value;
        var cols = TrendValueColumns.Value.ToList();
        long span = source.MaxTime.Ticks - source.MinTime.Ticks;
        DateTime winStart;
        DateTime winEnd;
        if (span <= 0)
        {
            winStart = source.MinTime.AddSeconds(-1);
            winEnd = source.MaxTime.AddSeconds(1);
        }
        else
        {
            winStart = new DateTime(source.MinTime.Ticks + (long)Math.Floor(span * vs));
            winEnd = new DateTime(source.MinTime.Ticks + (long)Math.Ceiling(span * ve));
            if (winEnd < winStart) winEnd = winStart;
        }

        var cfg = new TimeSeriesConfig(timeCol, cols, TrendGrain.Value, TrendAggregate.Value, TrendMaxBuckets, TrendAutoMaxBuckets);
        TimeSeriesResult res = source.Query(winStart, winEnd, cfg);
        string rangeText = FormatTimeRange(winStart, winEnd, source.HasSubDayTimes);
        string grainName = GrainUnit(res.Grain);
        string grainInfo = TrendGrain.Value == TimeGrain.Auto
            ? $"自动粒度：按{grainName}"
            : $"粒度：按{grainName}";
        if (res.Times.Count == 0 || res.Lines.Count == 0 || res.Lines.All(l => l.Values.All(v => v is null)))
        {
            return TrendSnapshot.Empty("当前视窗内没有数据",
                "这个时间范围内没有可聚合的数值。缩小视窗或点击「重置」回到完整范围再试。",
                $"视窗：{rangeText} · {res.Lines.Count} 条线", TrendKind.Metrics)
                with { ViewStart = vs, ViewEnd = ve, EffectiveGrain = res.Grain };
        }

        SeriesNormalize norm = EffectiveNormalize(res.Lines.Count);
        var rawTuples = res.Lines.Select(l => (Label: l.Column, Values: l.Values)).ToList();
        var simEntries = TimeSeriesMath.Compare(rawTuples);
        var lines = BuildLineViews(rawTuples, norm, i => rawTuples[i].Label);

        var notices = new List<string>();
        if (res.Coarsened)
        {
            notices.Add(TrendGrain.Value == TimeGrain.Auto
                ? $"时间跨度较大，已自动合并为按{grainName}显示；缩放后按视窗自动细化到分钟 / 小时。"
                : $"所选粒度下桶数超过上限，已自动合并为按{grainName}显示。");
        }

        var (simViews, totalPairs, avgR, avgO) = BuildSimilarityViews(simEntries);
        string overall = BuildOverallText(avgO, avgR, totalPairs, simViews.Count);
        string aggLabel = LensText.AggregateLabel(TrendAggregate.Value);
        string title = $"多指标趋势 · 按{grainName}";
        string subtitle = $"{string.Join(" / ", cols)} · 每{grainName}{aggLabel} · {res.Times.Count} 个时间点 · {res.Times[0]:yyyy-MM-dd HH:mm} → {res.Times[^1]:yyyy-MM-dd HH:mm}";
        if (!source.HasSubDayTimes)
        {
            subtitle = $"{string.Join(" / ", cols)} · 每{grainName}{aggLabel} · {res.Times.Count} 个时间点 · {res.Times[0]:yyyy-MM-dd} → {res.Times[^1]:yyyy-MM-dd}";
        }
        string windowLabel = $"视窗：{rangeText} · {grainInfo} · {res.Times.Count} 个时间点";
        if (vs > 0.0005d || ve < 0.9995d)
        {
            windowLabel += $" · 缩放至 {vs * 100:0.#}%–{ve * 100:0.#}%";
        }

        return new TrendSnapshot
        {
            Mode = TrendKind.Metrics,
            HasData = true,
            Title = title,
            Subtitle = subtitle,
            FootHint = NormalizeHint(norm),
            WindowLabel = windowLabel,
            Notice = notices.Count > 0 ? string.Join(" ", notices) : null,
            Labels = res.Labels,
            AxisLabels = MakeAxisLabels(res.Labels),
            Lines = lines,
            Similarities = simViews,
            SimilarityTotal = totalPairs,
            AverageCorrelation = avgR,
            AverageOverlap = avgO,
            OverallText = overall,
            EffectiveGrain = res.Grain,
            ViewStart = vs,
            ViewEnd = ve,
        };
    }

    TrendSnapshot ComputePeriodTrend(TimeSeriesSource source, double vs, double ve)
    {
        string timeCol = TrendTimeColumn.Value;
        string measure = PeriodMeasure.Value;
        if (TrendPeriods.Value.Count == 0)
        {
            TrendPeriods.Value = DefaultPeriods(source);
        }

        var cfg = new TimeSeriesConfig(timeCol, [measure], TrendGrain.Value, TrendAggregate.Value, TrendMaxBuckets, TrendAutoMaxBuckets);
        PeriodComparisonResult res = source.ComparePeriods(measure, TrendPeriods.Value, TrendAlign.Value, cfg);
        string grainName = GrainUnit(res.Grain);
        string alignLabel = PeriodAlignLabel(res.Align, res.Grain);
        string aggLabel = LensText.AggregateLabel(TrendAggregate.Value);

        if (res.Lines.Count == 0 || res.Labels.Count == 0)
        {
            string reason = res.Warnings.Count > 0 ? string.Join("；", res.Warnings.Take(3)) : "请在下方填写有效的时段起止时间（例如 2025-03-01 至 2025-03-31）。";
            return TrendSnapshot.Empty("没有可比较的时段数据", reason,
                $"粒度：按{grainName} · {alignLabel}", TrendKind.Periods)
                with { ViewStart = vs, ViewEnd = ve, EffectiveGrain = res.Grain };
        }

        int total = res.Labels.Count;
        int sIdx = Math.Clamp((int)Math.Floor(vs * total), 0, total - 1);
        int eIdx = Math.Clamp((int)Math.Ceiling(ve * total), sIdx + 1, total);
        var visibleLabels = new List<string>(eIdx - sIdx);
        for (int i = sIdx; i < eIdx; i++) visibleLabels.Add(res.Labels[i]);

        string Prefix(string label) => label.StartsWith("时段", StringComparison.Ordinal) ? label : "时段 " + label;
        var rawTuples = new List<(string Label, IReadOnlyList<double?> Values)>();
        foreach (var line in res.Lines)
        {
            var sliced = SliceValues(line.Values, sIdx, eIdx);
            rawTuples.Add((Prefix(line.Label), sliced));
        }

        SeriesNormalize norm = EffectiveNormalize(rawTuples.Count);
        var lines = BuildLineViews(rawTuples, norm, i => rawTuples[i].Label);
        var simEntries = TimeSeriesMath.Compare(rawTuples);
        var (simViews, totalPairs, avgR, avgO) = BuildSimilarityViews(simEntries);
        string overall = BuildOverallText(avgO, avgR, totalPairs, simViews.Count);

        var notices = new List<string>(res.Warnings);
        if (res.Coarsened) notices.Add(TrendGrain.Value == TimeGrain.Auto ? $"时间跨度较大，已自动合并为按{grainName}对齐。" : $"所选粒度下对齐点超过上限，已自动合并为按{grainName}对齐。");
        if (res.Lines.Count == 1 && TrendPeriods.Value.Count > 1)
        {
            notices.Add("当前只有 1 个时段解析成功，再补充一个时段即可查看重合度。");
        }

        string windowLabel = total == 0
            ? $"粒度：按{grainName}"
            : $"视窗：第 {sIdx + 1}–{eIdx} 位 / 共 {total} 个对齐点 · 粒度：按{grainName} · {res.Lines.Count} 个时段";
        if (vs > 0.0005d || ve < 0.9995d)
        {
            windowLabel += $" · 缩放至 {vs * 100:0.#}%–{ve * 100:0.#}%";
        }

        return new TrendSnapshot
        {
            Mode = TrendKind.Periods,
            HasData = true,
            Title = $"时段叠加 · {measure}（{aggLabel}）",
            Subtitle = $"{alignLabel} · 按{grainName}对齐 · {res.Lines.Count} 个时段 · {visibleLabels.Count} 个对齐点",
            FootHint = NormalizeHint(norm),
            WindowLabel = windowLabel,
            Notice = notices.Count > 0 ? string.Join("  ", notices.Distinct()) : null,
            Labels = visibleLabels,
            AxisLabels = MakeAxisLabels(visibleLabels),
            Lines = lines,
            Similarities = simViews,
            SimilarityTotal = totalPairs,
            AverageCorrelation = avgR,
            AverageOverlap = avgO,
            OverallText = overall,
            EffectiveGrain = res.Grain,
            ViewStart = vs,
            ViewEnd = ve,
        };
    }

    static IReadOnlyList<string> MakeAxisLabels(IReadOnlyList<string> labels, int maxTicks = 8)
    {
        int n = labels.Count;
        if (n == 0) return Array.Empty<string>();
        if (n <= maxTicks) return labels.ToArray();
        var arr = new string[n];
        int step = (int)Math.Ceiling(n / (double)maxTicks);
        for (int i = 0; i < n; i++)
        {
            arr[i] = (i % step == 0) ? labels[i] : string.Empty;
        }
        int lastShown = ((n - 1) / step) * step;
        if (lastShown != n - 1)
        {
            if (n - 1 - lastShown < Math.Max(1, step / 2)) arr[lastShown] = string.Empty;
            arr[n - 1] = labels[n - 1];
        }
        return arr;
    }

    SeriesNormalize EffectiveNormalize(int lineCount)
    {
        SeriesNormalize norm = TrendNormalize.Value;
        if (!_trendNormalizeTouched && lineCount > 1 && norm == SeriesNormalize.Raw && TrendMode.Value == TrendKind.Periods)
        {
            return SeriesNormalize.MinMax;
        }
        return norm;
    }

    static IReadOnlyList<double?> SliceValues(IReadOnlyList<double?> source, int start, int end)
    {
        if (source.Count == 0 || start >= source.Count) return Array.Empty<double?>();
        int realEnd = Math.Min(end, source.Count);
        int count = Math.Max(0, realEnd - start);
        var arr = new double?[count];
        for (int i = 0; i < count; i++) arr[i] = source[start + i];
        return arr;
    }

    List<TrendLineView> BuildLineViews(
        IReadOnlyList<(string Label, IReadOnlyList<double?> Values)> raw,
        SeriesNormalize norm,
        Func<int, string> nameFor)
    {
        var list = new List<TrendLineView>(raw.Count);
        for (int i = 0; i < raw.Count; i++)
        {
            var values = raw[i].Values;
            double[] normalized = TimeSeriesMath.Normalize(values, norm);
            var chart = new double[normalized.Length];
            for (int k = 0; k < normalized.Length; k++)
            {
                chart[k] = double.IsNaN(normalized[k]) || double.IsInfinity(normalized[k]) ? 0d : normalized[k];
            }
            double? min = null, max = null, avg = null;
            double sum = 0;
            int cnt = 0;
            for (int k = 0; k < values.Count; k++)
            {
                if (values[k] is not { } v || double.IsNaN(v) || double.IsInfinity(v)) continue;
                min = min is null ? v : Math.Min(min.Value, v);
                max = max is null ? v : Math.Max(max.Value, v);
                sum += v;
                cnt++;
            }
            if (cnt > 0)
            {
                avg = sum / cnt;
                list.Add(new TrendLineView(i, nameFor(i), chart,
                    $"均值 {FmtStat(avg)} · 区间 {FmtStat(min)}–{FmtStat(max)}", min, max, avg));
            }
            else
            {
                list.Add(new TrendLineView(i, nameFor(i), chart, "区间内无有效数值", null, null, null));
            }
        }
        return list;
    }

    string FmtStat(double? value)
    {
        if (value is null || double.IsNaN(value.Value) || double.IsInfinity(value.Value)) return "—";
        double a = Math.Abs(value.Value);
        if (a >= 100_000_000) return (value.Value / 100_000_000).ToString("0.##", CultureInfo.InvariantCulture) + "亿";
        if (a >= 10_000) return (value.Value / 10_000).ToString("0.##", CultureInfo.InvariantCulture) + "万";
        if (a >= 100) return value.Value.ToString("N0", CultureInfo.InvariantCulture);
        return value.Value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    static string NormalizeHint(SeriesNormalize norm) => norm switch
    {
        SeriesNormalize.MinMax => "已按当前视窗极值归一化到 0–100：只比较波动形态与节奏，不比较绝对量级。",
        SeriesNormalize.ZScore => "已按当前视窗均值 / 标准差做 Z-Score 标准化：0 为均值线，±2 约等于 95% 波动范围。",
        _ => "原始数值：不同量纲并排时高处会压扁低处的线，可切换「归一化」或「Z-Score」看形态。",
    };

    (IReadOnlyList<TrendSimilarityView> Views, int TotalPairs, double? AvgR, double? AvgOverlap) BuildSimilarityViews(
        IReadOnlyList<SimilarityEntry> entries)
    {
        if (entries.Count == 0) return (Array.Empty<TrendSimilarityView>(), 0, null, null);

        double sumO = 0;
        double sumR = 0;
        int cntO = 0;
        int cntR = 0;
        foreach (var e in entries)
        {
            if (e.SampleCount <= 0) continue;
            sumO += Math.Clamp(e.Overlap, 0d, 1d);
            cntO++;
            if (e.Correlation is { } r && !double.IsNaN(r))
            {
                sumR += r;
                cntR++;
            }
        }

        double? avgO = cntO > 0 ? sumO / cntO : null;
        double? avgR = cntR > 0 ? sumR / cntR : null;

        var sorted = entries.OrderByDescending(e => e.Overlap).ThenByDescending(e => e.Correlation ?? -2d).ToList();
        var views = new List<TrendSimilarityView>();
        foreach (var e in sorted.Take(8))
        {
            if (e.SampleCount <= 0) continue;
            double ov = Math.Clamp(e.Overlap, 0d, 1d);
            double? r2 = e.Correlation;
            string verdict;
            string color;
            string detail;
            if (r2 is < -0.35)
            {
                verdict = "反向背离";
                color = "#B94A3D";
                detail = "一条线走高时另一条倾向于走低";
            }
            else if (ov >= 0.82)
            {
                verdict = "高度重合";
                color = "#3F7D4E";
                detail = "涨跌节奏与相对形态高度一致";
            }
            else if (ov >= 0.65)
            {
                verdict = "较为同步";
                color = "#0F766E";
                detail = "大方向一致，局部波峰波谷有先后或幅度差";
            }
            else if (ov >= 0.42)
            {
                verdict = "部分相似";
                color = "#D97706";
                detail = "部分时段同向，但峰谷位置或振幅差异明显";
            }
            else
            {
                verdict = "走势分化";
                color = "#B94A3D";
                detail = "形态重合较少，可能受不同因素驱动";
            }

            string corrText = r2 is { } rr ? rr.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) : "—";
            views.Add(new TrendSimilarityView(
                RowKey: e.LabelA + "|" + e.LabelB,
                LabelA: e.LabelA,
                LabelB: e.LabelB,
                Verdict: verdict,
                OverlapText: (ov * 100).ToString("0", CultureInfo.InvariantCulture) + "%",
                CorrelationText: corrText,
                BarWidth: Math.Max(3, Math.Round(ov * 100, 0)),
                BarColor: color,
                Detail: detail,
                SampleCount: e.SampleCount));
        }
        return (views, entries.Count, avgR, avgO);
    }

    static string BuildOverallText(double? avgOverlap, double? avgCorrelation, int totalPairs, int shownPairs)
    {
        if (avgOverlap is null || totalPairs == 0) return string.Empty;
        string text = $"综合重合度 {(avgOverlap.Value * 100).ToString("0", CultureInfo.InvariantCulture)}%";
        if (avgCorrelation is { } r) text += $" · 平均相关系数 {r.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture)}";
        text += $" · 共 {totalPairs} 对线" + (shownPairs < totalPairs ? $"（展示重合度最高 / 最低前 {shownPairs} 对）" : string.Empty);
        return text;
    }

    static string GrainUnit(TimeGrain grain) => grain switch
    {
        TimeGrain.Minute => "分钟",
        TimeGrain.Hour => "小时",
        TimeGrain.Day => "天",
        TimeGrain.Week => "周",
        TimeGrain.Month => "月",
        _ => "天",
    };

    static string PeriodAlignLabel(PeriodAlignMode align, TimeGrain grain) => align == PeriodAlignMode.Clock
        ? grain switch
        {
            TimeGrain.Hour => "同钟点对齐（0–23 时）",
            TimeGrain.Day => "同历日对齐（月-日）",
            TimeGrain.Month => "同月份对齐（1–12 月）",
            _ => "相对位置对齐",
        }
        : "相对位置对齐（第 N 个时间桶）";

    string FormatTimeRange(DateTime start, DateTime end, bool withTime)
    {
        string fmt = withTime ? "yyyy-MM-dd HH:mm" : "yyyy-MM-dd";
        return start.ToString(fmt, CultureInfo.InvariantCulture) + " → " + end.ToString(fmt, CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ period defaults & helpers

    static string FormatBound(DateTime t, bool withTime) => withTime ? t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    static IReadOnlyList<PeriodText> DefaultPeriods(TimeSeriesSource source)
    {
        DateTime min = source.MinTime;
        DateTime max = source.MaxTime;
        bool dateOnly = !source.HasSubDayTimes && (max.Date - min.Date).TotalDays >= 2;
        if (dateOnly)
        {
            DateTime d0 = min.Date;
            DateTime d1 = max.Date;
            int totalDays = Math.Max(2, (int)(d1 - d0).TotalDays + 1);
            int half = totalDays / 2;
            if (half < 1) half = 1;
            DateTime aEnd = d0.AddDays(half - 1);
            DateTime bStart = d0.AddDays(half);
            if (bStart > d1) bStart = d1;
            return
            [
                new PeriodText("1", FormatBound(d0, false), FormatBound(aEnd, false)),
                new PeriodText("2", FormatBound(bStart, false), FormatBound(d1, false)),
            ];
        }

        long span = max.Ticks - min.Ticks;
        if (span < TimeSpan.TicksPerMinute) span = TimeSpan.TicksPerMinute;
        DateTime mid = new DateTime(min.Ticks + span / 2);
        return
        [
            new PeriodText("1", FormatBound(min, true), FormatBound(mid, true)),
            new PeriodText("2", FormatBound(mid, true), FormatBound(max, true)),
        ];
    }

    static bool TryParseBound(string? text, bool isEnd, out DateTime value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string raw = text.Trim();
        var styles = DateTimeStyles.AllowWhiteSpaces;
        if (!DateTime.TryParse(raw, CultureInfo.InvariantCulture, styles, out value)) return false;
        if (isEnd && !raw.Contains(':', StringComparison.Ordinal))
        {
            value = value.Date.AddDays(1).AddTicks(-1);
        }
        return true;
    }

    static string NextPeriodLabel(IReadOnlyList<PeriodText> periods)
    {
        for (int n = 1; n <= 9; n++)
        {
            string candidate = n.ToString(CultureInfo.InvariantCulture);
            if (!periods.Any(p => p.Label == candidate)) return candidate;
        }
        return (periods.Count + 1).ToString(CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ trend commands

    public void SetTrendMode(TrendKind mode)
    {
        if (TrendMode.Value == mode) return;
        Reactive.Batch(() =>
        {
            TrendMode.Value = mode;
            TrendViewStart.Value = 0d;
            TrendViewEnd.Value = 1d;
            TrendQuickDays.Value = 0;
            RefreshTrend();
        });
    }

    public void SetTrendTimeColumn(string column)
    {
        if (!ValidColumn(Data.Value, column) || KindOf(column) != ColumnKind.Date) return;
        if (TrendTimeColumn.Value == column) return;
        Reactive.Batch(() =>
        {
            TrendTimeColumn.Value = column;
            TrendPeriods.Value = Array.Empty<PeriodText>();
            _trendSource = null;
            _trendSourceKey = string.Empty;
            TrendViewStart.Value = 0d;
            TrendViewEnd.Value = 1d;
            TrendQuickDays.Value = 0;
            RefreshTrend();
        });
    }

    public void SetTrendGrain(TimeGrain grain)
    {
        if (TrendGrain.Value == grain) return;
        Reactive.Batch(() =>
        {
            TrendGrain.Value = grain;
            TrendViewStart.Value = 0d;
            TrendViewEnd.Value = 1d;
            TrendQuickDays.Value = 0;
            RefreshTrend();
        });
    }

    public void SetTrendAggregate(MeasureAggregate agg)
    {
        if (TrendAggregate.Value == agg) return;
        Reactive.Batch(() =>
        {
            TrendAggregate.Value = agg;
            RefreshTrend();
        });
    }

    public void SetTrendNormalize(SeriesNormalize norm)
    {
        _trendNormalizeTouched = true;
        if (TrendNormalize.Value == norm) return;
        Reactive.Batch(() =>
        {
            TrendNormalize.Value = norm;
            RefreshTrend();
        });
    }

    public void ToggleTrendValueColumn(string column)
    {
        var d = Data.Value;
        if (!ValidColumn(d, column) || KindOf(column) is not (ColumnKind.Integer or ColumnKind.Decimal)) return;
        var current = TrendValueColumns.Value.ToList();
        if (current.Contains(column))
        {
            if (current.Count <= 1)
            {
                ShowToast("至少保留一个数值指标");
                return;
            }
            current.RemoveAll(c => c == column);
        }
        else
        {
            if (current.Count >= 8)
            {
                ShowToast("最多同时对比 8 个指标，先取消一个再看");
                return;
            }
            current.Add(column);
            // 按列顺序排序，保证每条线颜色稳定
            current = current.OrderBy(c => d.ColumnIndex(c)).ToList();
        }
        Reactive.Batch(() =>
        {
            TrendValueColumns.Value = current;
            _trendSource = null;
            _trendSourceKey = string.Empty;
            RefreshTrend();
        });
    }

    public void SetTrendPeriodMeasure(string column)
    {
        var d = Data.Value;
        if (!ValidColumn(d, column) || KindOf(column) is not (ColumnKind.Integer or ColumnKind.Decimal)) return;
        if (PeriodMeasure.Value == column) return;
        Reactive.Batch(() =>
        {
            PeriodMeasure.Value = column;
            _trendSource = null;
            _trendSourceKey = string.Empty;
            RefreshTrend();
        });
    }

    public void SetTrendAlign(PeriodAlignMode align)
    {
        if (TrendAlign.Value == align) return;
        Reactive.Batch(() =>
        {
            TrendAlign.Value = align;
            TrendViewStart.Value = 0d;
            TrendViewEnd.Value = 1d;
            TrendQuickDays.Value = 0;
            RefreshTrend();
        });
    }

    public void TrendAddPeriod()
    {
        var periods = TrendPeriods.Value.ToList();
        if (periods.Count >= 4)
        {
            ShowToast("最多同时叠加 4 个时段");
            return;
        }

        // 新时段默认放在最早时段之前，长度沿用上一个时段；解析不了就给空白模板让用户填写
        DateTime earliest = DateTime.MaxValue;
        bool found = false;
        double durationDays = 30;
        foreach (var p in periods)
        {
            if (TryParseBound(p.StartText, false, out var s))
            {
                if (p.EndText is not null && TryParseBound(p.EndText, true, out var e))
                {
                    if (s < earliest) earliest = s;
                    double days = (e - s).TotalDays;
                    if (!found && days > 0) durationDays = days;
                    found = true;
                }
            }
        }

        string label = NextPeriodLabel(periods);
        PeriodText next;
        if (found)
        {
            DateTime end = earliest.AddTicks(-1);
            DateTime start = end - TimeSpan.FromDays(Math.Max(1, Math.Round(durationDays)));
            bool withTime = periods.Any(p => p.StartText.Contains(':', StringComparison.Ordinal) || p.EndText.Contains(':', StringComparison.Ordinal));
            next = new PeriodText(label, FormatBound(start, withTime), FormatBound(end, withTime));
        }
        else
        {
            next = new PeriodText(label, string.Empty, string.Empty);
        }
        periods.Add(next);
        Reactive.Batch(() =>
        {
            TrendPeriods.Value = periods;
            RefreshTrend();
        });
    }

    public void TrendRemovePeriod(int index)
    {
        var periods = TrendPeriods.Value.ToList();
        if (index < 0 || index >= periods.Count) return;
        if (periods.Count <= 1)
        {
            ShowToast("至少保留一个对比时段");
            return;
        }
        periods.RemoveAt(index);
        Reactive.Batch(() =>
        {
            TrendPeriods.Value = periods;
            RefreshTrend();
        });
    }

    public void TrendSetPeriodBound(int index, bool isStart, string text)
    {
        var periods = TrendPeriods.Value.ToList();
        if (index < 0 || index >= periods.Count) return;
        var current = periods[index];
        string value = text ?? string.Empty;
        periods[index] = isStart
            ? new PeriodText(current.Label, value, current.EndText)
            : new PeriodText(current.Label, current.StartText, value);
        Reactive.Batch(() =>
        {
            TrendPeriods.Value = periods;
            RefreshTrend();
        });
    }

    // ------------------------------------------------------------------ zoom / pan

    static (double Start, double End) NormalizeTrendWindow(double start, double end)
    {
        double s = Math.Clamp(start, 0d, 1d);
        double e = Math.Clamp(end, 0d, 1d);
        if (e < s) (s, e) = (e, s);
        const double minSpan = 0.001d;
        double span = e - s;
        if (span < minSpan)
        {
            double c = (s + e) / 2d;
            s = Math.Clamp(c - minSpan / 2d, 0d, 1d - minSpan);
            e = s + minSpan;
        }
        if (e > 1d)
        {
            e = 1d;
            s = Math.Max(0d, e - Math.Max(minSpan, span));
        }
        if (s < 0d)
        {
            s = 0d;
            e = Math.Min(1d, Math.Max(minSpan, span));
        }
        return (Math.Round(s, 5), Math.Round(e, 5));
    }

    /// <summary>
    /// 统一落盘趋势视窗 + 快捷天数：同一批次内更新三个状态，窗口真正变化时只重算一次快照。
    /// force 用于调用方明确要求重新计算；窗口与快捷天数均未变化时直接返回（重复点击同一芯片不抖动）。
    /// </summary>
    void ApplyTrendWindow(double start, double end, int quickDays, bool force = false)
    {
        var (s, e) = NormalizeTrendWindow(start, end);
        int qd = Math.Max(0, quickDays);
        bool windowChanged = Math.Abs(s - TrendViewStart.Value) >= 0.0002 || Math.Abs(e - TrendViewEnd.Value) >= 0.0002;
        bool quickChanged = TrendQuickDays.Value != qd;
        if (!force && !windowChanged && !quickChanged) return;
        Reactive.Batch(() =>
        {
            TrendViewStart.Value = s;
            TrendViewEnd.Value = e;
            TrendQuickDays.Value = qd;
            if (windowChanged || force) RefreshTrend();
        });
    }

    public void TrendSetWindow(double start, double end) => ApplyTrendWindow(start, end, 0);

    public void TrendZoomIn()
    {
        var (s, e) = CurrentTrendView();
        double c = (s + e) / 2d;
        double half = (e - s) / 4d;
        TrendSetWindow(c - half, c + half);
    }

    public void TrendZoomOut()
    {
        var (s, e) = CurrentTrendView();
        double c = (s + e) / 2d;
        double half = (e - s);
        TrendSetWindow(c - half, c + half);
    }

    public void TrendPanLeft()
    {
        var (s, e) = CurrentTrendView();
        double d = Math.Min((e - s) * 0.3d, s);
        if (d <= 0.0001d) return;
        TrendSetWindow(s - d, e - d);
    }

    public void TrendPanRight()
    {
        var (s, e) = CurrentTrendView();
        double d = Math.Min((e - s) * 0.3d, 1d - e);
        if (d <= 0.0001d) return;
        TrendSetWindow(s + d, e + d);
    }

    public void TrendPanByFraction(double deltaFraction)
    {
        var (s, e) = CurrentTrendView();
        double span = e - s;
        double ns = s + deltaFraction;
        double ne = e + deltaFraction;
        if (ns < 0d)
        {
            ne -= ns;
            ns = 0d;
        }
        if (ne > 1d)
        {
            ns -= ne - 1d;
            ne = 1d;
        }
        if (ns < 0d) ns = 0d;
        TrendSetWindow(ns, ne);
    }

    public void TrendResetZoom() => TrendSetWindow(0d, 1d);

    /// <summary>少量放大的步长（供滚轮 / 快捷键）：factor &lt; 1 放大，&gt; 1 缩小。</summary>
    public void TrendZoomBy(double factor)
    {
        var (s, e) = CurrentTrendView();
        double c = (s + e) / 2d;
        double half = Math.Clamp((e - s) * factor / 2d, 0.0005d, 0.5d);
        TrendSetWindow(c - half, c + half);
    }

    /// <summary>单指标模式：把视窗设为最近 N 天（N &lt;= 0 或超过全部范围时重置为全部）。</summary>
    public void TrendQuickRange(int days)
    {
        if (days <= 0)
        {
            // 「全部」：回到完整视窗并清除快捷选中；窗口未变时也确保 QuickDays 归零。
            ApplyTrendWindow(0d, 1d, 0);
            return;
        }
        EnsureTrendSource();
        if (_trendSource is null)
        {
            ApplyTrendWindow(0d, 1d, days);
            return;
        }
        long span = _trendSource.MaxTime.Ticks - _trendSource.MinTime.Ticks;
        long want = TimeSpan.FromDays(days).Ticks;
        // 数据总跨度不超过 N 天：视窗就是完整范围，但仍保留被点击芯片的选中态。
        if (span <= 0 || want >= span)
        {
            ApplyTrendWindow(0d, 1d, days);
            return;
        }
        double fraction = (double)want / span;
        ApplyTrendWindow(1d - fraction, 1d, days);
    }

    (double Start, double End) CurrentTrendView()
    {
        double s = Math.Clamp(TrendViewStart.Value, 0d, 1d);
        double e = Math.Clamp(TrendViewEnd.Value, 0d, 1d);
        if (e < s) (s, e) = (e, s);
        return (s, e);
    }
}
