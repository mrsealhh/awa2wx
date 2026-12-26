using System;
using System.Collections.Generic;

namespace AwaLens.Core;

/// <summary>趋势对比的时间桶粒度（Auto 会按数据分辨率与视窗跨度自动选择/细化）。</summary>
public enum TimeGrain
{
    Auto,
    Minute,
    Hour,
    Day,
    Week,
    Month,
}

/// <summary>曲线展示的数值变换方式（仅影响绘图，不改变原始统计与重合度口径）。</summary>
public enum SeriesNormalize
{
    Raw,
    MinMax,
    ZScore,
}

/// <summary>多时段对齐方式：Relative = 相对位置（第 N 个桶）；Clock = 同钟点 / 同历日 / 同月份。</summary>
public enum PeriodAlignMode
{
    Relative,
    Clock,
}

/// <summary>趋势查询配置。</summary>
public sealed record TimeSeriesConfig(
    string TimeColumn,
    IReadOnlyList<string> ValueColumns,
    TimeGrain Grain = TimeGrain.Auto,
    MeasureAggregate Aggregate = MeasureAggregate.Sum,
    int MaxBuckets = 4000,
    int MaxAutoBuckets = 2000);

/// <summary>单条趋势线：Values 与结果 Times 一一对应，缺失桶为 null（Sum / Count 的空桶按 0 计）。</summary>
public sealed record TimeSeriesLine(
    string Column,
    IReadOnlyList<double?> Values,
    double? Min,
    double? Max,
    double? Average);

/// <summary>同一时间轴上的多指标查询结果。</summary>
public sealed class TimeSeriesResult
{
    public string TimeColumn { get; init; } = string.Empty;
    public TimeGrain RequestedGrain { get; init; }
    public TimeGrain Grain { get; init; }
    /// <summary>Actual grain is coarser than the requested one (explicit grain overflow) or auto-coarsened.</summary>
    public bool Coarsened { get; init; }
    public IReadOnlyList<DateTime> Times { get; init; } = [];
    public IReadOnlyList<string> Labels { get; init; } = [];
    public IReadOnlyList<TimeSeriesLine> Lines { get; init; } = [];
    public int FilteredRows { get; init; }
    public int ValidRows { get; init; }
    public DateTime MinTime { get; init; }
    public DateTime MaxTime { get; init; }
}

/// <summary>一个可编辑的对比时段（起止文本由 CellParsers 的日期格式解析；仅写日期时结束含当日全天）。</summary>
public sealed record PeriodText(string Label, string StartText, string EndText);

/// <summary>时段叠加中的一条曲线（每个时段一条）。</summary>
public sealed record PeriodLine(
    string Label,
    IReadOnlyList<double?> Values,
    double? Min,
    double? Max,
    double? Average,
    int RowCount,
    DateTime? ActualStart,
    DateTime? ActualEnd);

/// <summary>多时段叠加对比结果。</summary>
public sealed class PeriodComparisonResult
{
    public MeasureAggregate Aggregate { get; init; }
    public PeriodAlignMode Align { get; init; }
    public TimeGrain RequestedGrain { get; init; }
    public TimeGrain Grain { get; init; }
    public bool Coarsened { get; init; }
    public IReadOnlyList<string> Labels { get; init; } = [];
    public IReadOnlyList<PeriodLine> Lines { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public DateTime MinTime { get; init; }
    public DateTime MaxTime { get; init; }
}

/// <summary>两条曲线的形态对比：Correlation = Pearson r（样本不足或方差为 0 时为 null）；Overlap = 0..1 的形态重合度。</summary>
public sealed record SimilarityEntry(string LabelA, string LabelB, double? Correlation, double Overlap, int SampleCount);

/// <summary>
/// 时间序列数据源：对筛选后的数据集一次性解析时间列与数值列并排序；
/// Query 按时间窗口 + 粒度 + 聚合做桶化（支持随缩放自动细化 LOD）；ComparePeriods 对齐多个时段。
/// </summary>
public sealed class TimeSeriesSource
{
    private long[] _ticks = [];
    private double[][] _values = [];

    public string TimeColumn { get; private set; } = string.Empty;
    public IReadOnlyList<string> ValueColumns { get; private set; } = [];
    public DateTime MinTime { get; private set; }
    public DateTime MaxTime { get; private set; }
    public int FilteredRows { get; private set; }
    public int ValidRows { get; private set; }
    public bool HasSubDayTimes { get; private set; }
    public bool HasSubHourTimes { get; private set; }
    /// <summary>相邻有效时间的最小正间隔（分钟）；不足两个不同时间时为 0。</summary>
    public double MinStepMinutes { get; private set; }

    internal long[] Ticks => _ticks;
    internal double[][] Values => _values;

    internal void SetState(
        long[] ticks,
        double[][] values,
        string timeColumn,
        IReadOnlyList<string> valueColumns,
        DateTime minTime,
        DateTime maxTime,
        int filteredRows,
        int validRows,
        bool hasSubDayTimes,
        bool hasSubHourTimes,
        double minStepMinutes)
    {
        _ticks = ticks;
        _values = values;
        TimeColumn = timeColumn;
        ValueColumns = valueColumns;
        MinTime = minTime;
        MaxTime = maxTime;
        FilteredRows = filteredRows;
        ValidRows = validRows;
        HasSubDayTimes = hasSubDayTimes;
        HasSubHourTimes = hasSubHourTimes;
        MinStepMinutes = minStepMinutes;
    }

    /// <summary>
    /// 构建数据源：timeColumn 必须是数据集中的日期列；valueColumns 为要解析的数值列（去重、忽略不存在的列）。
    /// 数据无有效时间行时返回 false 并给出中文错误。
    /// </summary>
    public static bool TryBuild(
        LensDataset data,
        string timeColumn,
        IReadOnlyList<string> valueColumns,
        IReadOnlyList<FilterCondition>? filters,
        out TimeSeriesSource? source,
        out string? error) => TimeSeriesImpl.TryBuild(data, timeColumn, valueColumns, filters, out source, out error);

    /// <summary>
    /// 在 [windowStart, windowEnd]（含端点）内按粒度聚合。
    /// Grain = Auto 时从数据分辨率推导最细自然粒度并按窗内桶数自动粗化；显式粒度超过 MaxBuckets 时也会粗化并置 Coarsened。
    /// 空桶：Sum / Count 记 0；Average / Min / Max 记 null。
    /// </summary>
    public TimeSeriesResult Query(DateTime windowStart, DateTime windowEnd, TimeSeriesConfig config) => TimeSeriesImpl.Query(this, windowStart, windowEnd, config);

    /// <summary>
    /// 多时段叠加：每个有效时段按 config.Aggregate 聚合一条曲线。
    /// Relative：按时间段内第 1..N 个桶对齐；Clock：Hour→0..23 时、Day→同月-日、Month→1..12 月（Minute / Week 退回 Relative 并给出提示）。
    /// </summary>
    public PeriodComparisonResult ComparePeriods(
        string valueColumn,
        IReadOnlyList<PeriodText> periods,
        PeriodAlignMode align,
        TimeSeriesConfig config) => TimeSeriesImpl.ComparePeriods(this, valueColumn, periods, align, config);
}

/// <summary>趋势归一化、相关性与形态重合度计算（纯函数，便于单测）。</summary>
public static class TimeSeriesMath
{
    /// <summary>
    /// 将原始值转换为绘图数值（缺失 null → double.NaN）。
    /// Raw：原值；MinMax：按非空值极值缩放到 0..100（常量→50）；ZScore：(x-mean)/std（总体标准差，std≈0→0）。
    /// </summary>
    public static double[] Normalize(IReadOnlyList<double?> values, SeriesNormalize mode) => TimeSeriesMathImpl.Normalize(values, mode);

    /// <summary>Pearson 相关系数（仅使用两侧都非空的配对样本；样本 &lt; 3 或任一方方差≈0 返回 null；结果夹在 -1..1）。</summary>
    public static double? Pearson(IReadOnlyList<double?> a, IReadOnlyList<double?> b, out int samples) => TimeSeriesMathImpl.Pearson(a, b, out samples);

    /// <summary>
    /// 形态重合度 0..1：在两侧非空配对样本上各自做 Min-Max 归一化后，overlap = clamp(1 - mean(|a'-b'|), 0, 1)。
    /// 若一方常量另一方有波动 → 0；两者都常量 → 1；样本不足 2 → 0。
    /// </summary>
    public static double Overlap(IReadOnlyList<double?> a, IReadOnlyList<double?> b, out int samples) => TimeSeriesMathImpl.Overlap(a, b, out samples);

    /// <summary>所有线对（i &lt; j）的 Pearson 与 Overlap，保持输入顺序。</summary>
    public static IReadOnlyList<SimilarityEntry> Compare(IReadOnlyList<(string Label, IReadOnlyList<double?> Values)> lines) => TimeSeriesMathImpl.Compare(lines);
}
