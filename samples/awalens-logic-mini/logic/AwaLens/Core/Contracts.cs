using System;
using System.Collections.Generic;

namespace AwaLens.Core;

/// <summary>列的数据类型（自动推断）。</summary>
public enum ColumnKind
{
    Text,
    Integer,
    Decimal,
    Date,
    Boolean,
}

/// <summary>透视度量聚合方式。</summary>
public enum MeasureAggregate
{
    Sum,
    Average,
    Count,
    Min,
    Max,
}

/// <summary>过滤条件运算符。</summary>
public enum FilterOperator
{
    Equals,
    NotEquals,
    Contains,
    GreaterThan,
    GreaterOrEqual,
    LessThan,
    LessOrEqual,
}

/// <summary>日期维度的聚合粒度。</summary>
public enum DateGrain
{
    None,
    Day,
    Week,
    Month,
}

/// <summary>洞察卡片语气。</summary>
public enum InsightTone
{
    Neutral,
    Positive,
    Warning,
}

/// <summary>类别频次（Top 值）。</summary>
public sealed record CategoryCount(string Value, int Count);

/// <summary>数据概览中的一条自动洞察。</summary>
/// <param name="Id">稳定标识（便于测试与去重）。</param>
/// <param name="Title">短标题，例如「华东贡献了 46% 的销售额」。</param>
/// <param name="Detail">一句解释，包含口径与数字。</param>
/// <param name="Tone">语气。</param>
/// <param name="Icon">图标键：pie / trend-up / trend-down / alert / sparkle / shield / layers。</param>
public sealed record Insight(string Id, string Title, string Detail, InsightTone Tone, string Icon);

/// <summary>单列画像：总览页的列卡片与过滤/透视配置都依赖它。</summary>
public sealed class ColumnProfile
{
    public int Index { get; init; }
    public string Name { get; init; } = "";
    public ColumnKind Kind { get; init; }
    public int MissingCount { get; init; }
    public double MissingRate { get; init; }
    public int UniqueCount { get; init; }

    /// <summary>Top 类别/高频值（最多 6 个，按频次降序）。数值列可为空。</summary>
    public IReadOnlyList<CategoryCount> TopValues { get; init; } = [];

    /// <summary>12 桶分布直方图，取值归一化到 0..1（最小非零柱不低于 0.08，便于绘制）。</summary>
    public IReadOnlyList<double> Histogram { get; init; } = [];

    /// <summary>区间说明，例如「¥ 12.50 – ¥ 8,999.00」或「2025-01-03 → 2025-06-30」。</summary>
    public string? RangeText { get; init; }

    /// <summary>核心统计说明，例如「均值 128.4 · 中位 99」或「5 种取值」。</summary>
    public string? StatsText { get; init; }

    /// <summary>质量标记，例如「缺失 12%」「常量列」「混合类型」「高基数」。</summary>
    public IReadOnlyList<string> Flags { get; init; } = [];

    public double? NumericMin { get; init; }
    public double? NumericMax { get; init; }
    public double? NumericAverage { get; init; }
    public double? NumericMedian { get; init; }

    public bool IsNumeric => Kind is ColumnKind.Integer or ColumnKind.Decimal;
    public bool IsDate => Kind == ColumnKind.Date;
    public bool HasIssues => Flags.Count > 0;
}

/// <summary>示例数据集的目录信息（用于侧栏/首页卡片，不加载数据本体）。</summary>
public sealed record DatasetInfo(
    string Id,
    string Name,
    string Subtitle,
    string Description,
    string Badge,
    int Rows,
    int Columns,
    string AccentHex);

/// <summary>已解析完成、带画像与洞察的数据集。</summary>
public sealed class LensDataset
{
    public DatasetInfo Info { get; init; } = new("custom", "我的数据", "", "", "导入", 0, 0, "#D97706");
    public string Id => Info.Id;
    public string Name => Info.Name;

    public IReadOnlyList<string> Columns { get; init; } = [];
    public IReadOnlyList<ColumnKind> Kinds { get; init; } = [];

    /// <summary>与 Columns 一一对应的列画像。</summary>
    public IReadOnlyList<ColumnProfile> Profiles { get; init; } = [];

    /// <summary>自动洞察（最多 5 条，按重要性排序）。</summary>
    public IReadOnlyList<Insight> Insights { get; init; } = [];

    /// <summary>原始行数据：行优先，缺失值统一为空字符串 ""。</summary>
    public IReadOnlyList<string[]> Rows { get; init; } = [];

    /// <summary>解析阶段被修正/跳过的异常行数量（0 表示干净）。</summary>
    public int ParseWarnings { get; init; }

    /// <summary>完全重复的行数。</summary>
    public int DuplicateRowCount { get; init; }

    /// <summary>数据质量评分：0–100 的整数。</summary>
    public int QualityScore { get; init; }

    /// <summary>数据集在内存中的估算字节数（原始字符串体积）。</summary>
    public long ApproxBytes { get; init; }

    public int RowCount => Rows.Count;
    public int ColumnCount => Columns.Count;

    public string QualityLabel => QualityScore >= 90 ? "优秀" : QualityScore >= 75 ? "良好" : QualityScore >= 60 ? "一般" : "需清洗";

    public int ColumnIndex(string name)
    {
        for (int i = 0; i < Columns.Count; i++)
        {
            if (string.Equals(Columns[i], name, StringComparison.Ordinal)) return i;
        }
        return -1;
    }

    /// <summary>取单元格显示文本；缺失值返回 ""。</summary>
    public string GetRaw(int row, int column)
    {
        if (row < 0 || row >= Rows.Count) return "";
        var r = Rows[row];
        if (column < 0 || column >= r.Length) return "";
        return r[column] ?? "";
    }

    public bool IsMissing(int row, int column) => string.IsNullOrWhiteSpace(GetRaw(row, column));
}

/// <summary>一条过滤条件（UI 以列 + 运算符 + 值构建，多个条件为 AND 关系）。</summary>
public sealed record FilterCondition(string Column, FilterOperator Operator, string Value);

/// <summary>透视配置：1 个行维度 + 可选 1 个列维度 + 1 个度量。</summary>
public sealed record PivotConfig(
    string RowColumn,
    string? ColumnColumn,
    string MeasureColumn,
    MeasureAggregate Aggregate = MeasureAggregate.Sum,
    DateGrain RowGrain = DateGrain.None,
    DateGrain ColumnGrain = DateGrain.None,
    int TopN = 12);

/// <summary>透视结果矩阵（行维度 × 列维度）。</summary>
public sealed class PivotResult
{
    public PivotConfig Config { get; init; } = new("", null, "");
    public IReadOnlyList<string> RowKeys { get; init; } = [];

    /// <summary>列维度键；没有列维度时为只含一个 "" 的列表。</summary>
    public IReadOnlyList<string> ColumnKeys { get; init; } = [""];
    public bool HasColumnSplit { get; init; }

    /// <summary>[rowIndex][columnIndex]；无数据的交叉格为 null。</summary>
    public IReadOnlyList<IReadOnlyList<double?>> Values { get; init; } = [];

    /// <summary>每行在筛选后全部数据上的聚合值（不是格值的简单相加，Average/Min/Max 也正确）。</summary>
    public IReadOnlyList<double> RowTotals { get; init; } = [];

    /// <summary>每列在筛选后全部数据上的聚合值。</summary>
    public IReadOnlyList<double> ColumnTotals { get; init; } = [];

    public double GrandTotal { get; init; }

    /// <summary>矩阵中最大的非负格值，用于热力着色；全为空或负时为 0。</summary>
    public double MaxCell { get; init; }

    /// <summary>截取 TopN 之前的分组总数。</summary>
    public int GroupCount { get; init; }
    public int TruncatedRows { get; init; }

    /// <summary>列维度超过上限被折叠的列数（0 表示未折叠）。</summary>
    public int TruncatedColumns { get; init; }

    /// <summary>命中的筛选后行数。</summary>
    public int FilteredRowCount { get; init; }
}

/// <summary>示例数据目录：orders / saas / weather / live。</summary>
public static class LensCatalog
{
    public const string OrdersId = "orders";
    public const string SaasId = "saas";
    public const string WeatherId = "weather";
    public const string LiveId = "live";

    /// <summary>内置示例数据集目录（4 个）。</summary>
    public static IReadOnlyList<DatasetInfo> Samples => SampleCatalog.Samples;

    public static DatasetInfo SampleInfo(string id) => SampleCatalog.SampleInfo(id);

    /// <summary>按 ID 加载内置示例数据集（重复调用返回新实例）。</summary>
    public static LensDataset LoadSample(string id) => SampleCatalog.LoadSample(id);
}

/// <summary>CSV 导入。</summary>
public static class LensCsv
{
    /// <summary>允许的最大文本长度（字符），超出抛 <see cref="CsvImportException"/>。</summary>
    public const int MaxChars = 16 * 1024 * 1024;
    public const int MaxRows = 200_000;

    /// <summary>
    /// 解析 CSV/TSV 文本并完成类型推断、列画像、质量评分与洞察。
    /// 自动识别分隔符（, \t ; |）、BOM、双引号转义与嵌入换行；异常行会修复并计入 ParseWarnings。
    /// 空文本或无数据行时抛出带中文提示的 <see cref="CsvImportException"/>。
    /// </summary>
    public static LensDataset Parse(string csvText, string name = "我的数据", string sourceLabel = "导入数据") => CsvImportImpl.Parse(csvText, name, sourceLabel);
}

/// <summary>CSV 导入失败的友好异常。</summary>
public sealed class CsvImportException : Exception
{
    public CsvImportException(string message) : base(message) { }
}

/// <summary>过滤 / 透视 / 导出查询。</summary>
public static class LensQuery
{
    /// <summary>按过滤条件（AND）返回命中的行下标（升序）。filters 为 null 或空表示全部行。</summary>
    public static IReadOnlyList<int> FilterRows(LensDataset data, IReadOnlyList<FilterCondition>? filters) => QueryImpl.FilterRows(data, filters);

    /// <summary>
    /// 执行透视：按筛选后数据分组聚合，行键按行总计降序取 TopN（时间维度则保持时间升序）；
    /// 列键按列总计降序；无列维度时 ColumnKeys = [""]。
    /// </summary>
    public static PivotResult Pivot(LensDataset data, IReadOnlyList<FilterCondition>? filters, PivotConfig config) => QueryImpl.Pivot(data, filters, config);

    /// <summary>导出筛选后的原始行（包含表头）为 RFC 4180 CSV；limit 限制数据行数（不含表头）。</summary>
    public static string ExportRowsCsv(LensDataset data, IReadOnlyList<FilterCondition>? filters, int? limit = null) => QueryImpl.ExportRowsCsv(data, filters, limit);

    /// <summary>把透视结果导出为矩阵 CSV（表头 + 行键 + 值列 + 合计）。</summary>
    public static string PivotToCsv(PivotResult pivot) => QueryImpl.PivotToCsv(pivot);

    /// <summary>把透视结果导出为格式化 JSON（带 columns / rows / values / totals 的结构）。</summary>
    public static string PivotToJson(PivotResult pivot) => QueryImpl.PivotToJson(pivot);

    /// <summary>适合作为行维度的列（除度量候选外：低/中基数类别或日期列优先）。</summary>
    public static IReadOnlyList<string> SuggestRowColumns(LensDataset data) => QueryImpl.SuggestRowColumns(data);

    /// <summary>适合作为度量的数值列（Integer / Decimal）。</summary>
    public static IReadOnlyList<string> SuggestMeasureColumns(LensDataset data) => QueryImpl.SuggestMeasureColumns(data);
}

/// <summary>数字与枚举的中文展示辅助（UI 与导出共用）。</summary>
public static class LensText
{
    public static string KindLabel(ColumnKind kind) => kind switch
    {
        ColumnKind.Text => "文本",
        ColumnKind.Integer => "整数",
        ColumnKind.Decimal => "小数",
        ColumnKind.Date => "日期",
        ColumnKind.Boolean => "布尔",
        _ => "文本",
    };

    public static string AggregateLabel(MeasureAggregate agg) => agg switch
    {
        MeasureAggregate.Sum => "求和",
        MeasureAggregate.Average => "平均",
        MeasureAggregate.Count => "计数",
        MeasureAggregate.Min => "最小",
        MeasureAggregate.Max => "最大",
        _ => "求和",
    };

    public static string OperatorLabel(FilterOperator op) => op switch
    {
        FilterOperator.Equals => "等于",
        FilterOperator.NotEquals => "不等于",
        FilterOperator.Contains => "包含",
        FilterOperator.GreaterThan => "大于",
        FilterOperator.GreaterOrEqual => "大于等于",
        FilterOperator.LessThan => "小于",
        FilterOperator.LessOrEqual => "小于等于",
        _ => "等于",
    };

    public static string GrainLabel(DateGrain grain) => grain switch
    {
        DateGrain.None => "原始值",
        DateGrain.Day => "按日",
        DateGrain.Week => "按周",
        DateGrain.Month => "按月",
        _ => "原始值",
    };

    /// <summary>千分位数字：最多 2 位小数（去掉多余的 .00），大数用「万 / 亿」压缩到 2 位小数。</summary>
    public static string Number(double value) => LensTextImpl.Number(value);

    /// <summary>坐标轴/热力格用的紧凑数字：1.2万、3.45亿、128.5。</summary>
    public static string Compact(double value) => LensTextImpl.Compact(value);

    public static string Percent(double ratio) => LensTextImpl.Percent(ratio);

    /// <summary>给定列类型可用的过滤运算符。</summary>
    public static IReadOnlyList<FilterOperator> OperatorsFor(ColumnKind kind) => kind switch
    {
        ColumnKind.Integer or ColumnKind.Decimal => [FilterOperator.Equals, FilterOperator.NotEquals, FilterOperator.GreaterThan, FilterOperator.GreaterOrEqual, FilterOperator.LessThan, FilterOperator.LessOrEqual],
        ColumnKind.Date => [FilterOperator.Equals, FilterOperator.NotEquals, FilterOperator.GreaterThan, FilterOperator.LessThan, FilterOperator.GreaterOrEqual, FilterOperator.LessOrEqual],
        _ => [FilterOperator.Equals, FilterOperator.NotEquals, FilterOperator.Contains],
    };

    /// <summary>给定度量列类型可用的聚合方式（文本列仅计数）。</summary>
    public static IReadOnlyList<MeasureAggregate> AggregatesFor(ColumnKind kind) => kind switch
    {
        ColumnKind.Integer or ColumnKind.Decimal => [MeasureAggregate.Sum, MeasureAggregate.Average, MeasureAggregate.Count, MeasureAggregate.Min, MeasureAggregate.Max],
        _ => [MeasureAggregate.Count],
    };
}
