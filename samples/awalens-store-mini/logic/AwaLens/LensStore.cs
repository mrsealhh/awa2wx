using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using AwaLens.Core;
using AwAUI.Platform;
using AwAUI.UI;

namespace AwaLens;

public enum LensTab
{
    Overview,
    Table,
    Pivot,
    Trend,
}

public enum ChartKind
{
    Bar,
    Line,
    Pie,
}

/// <summary>保存视图时一并记录的趋势对比配置。</summary>
public sealed record TrendSavedConfig(
    TrendKind Mode,
    string TimeColumn,
    IReadOnlyList<string> ValueColumns,
    TimeGrain Grain,
    MeasureAggregate Aggregate,
    SeriesNormalize Normalize,
    string PeriodMeasure,
    PeriodAlignMode Align,
    IReadOnlyList<PeriodText> Periods,
    double ViewStart,
    double ViewEnd,
    int QuickDays);

/// <summary>已保存的视图（页签 / 筛选 / 透视配置 / 趋势配置，持久化到 Platform.Preferences）。</summary>
public sealed record SavedView(
    string Name,
    string DatasetId,
    LensTab Tab,
    ChartKind Chart,
    string RowColumn,
    string? ColumnColumn,
    string MeasureColumn,
    MeasureAggregate Aggregate,
    DateGrain RowGrain,
    DateGrain ColumnGrain,
    IReadOnlyList<FilterCondition> Filters,
    TrendSavedConfig? Trend = null);

/// <summary>数据表当前页快照。</summary>
public sealed record TablePage(
    IReadOnlyList<int> RowIndices,
    int TotalRows,
    int PageIndex,
    int PageCount,
    int StartOffset,
    int PageSize);

/// <summary>
/// AwaLens 的共享 UI 状态与命令面：数据集、当前 Tab、表格搜索/排序/分页、过滤、透视配置、
/// 图表类型、已保存视图与轻提示。所有连续/派生数值都通过 <see cref="State{T}"/> 发布，
/// <see cref="MainView"/> 只负责声明式渲染。
/// </summary>
public sealed partial class LensStore : IDisposable
{
    const string PrefDark = "awalens.dark.v1";
    const string PrefSample = "awalens.sample.v1";
    const string PrefViews = "awalens.views.v1";
    const int ImportedCacheMax = 6;

    public const int TablePageSize = 50;
    public const string AppVersion = "1.2.2";

    /// <summary>最近一次导入（文本或 Excel）的解析耗时展示，如「解析 37 ms」。</summary>
    public State<string> ParsePerf { get; } = new(string.Empty);
    /// <summary>最近一次透视计算的耗时展示，如「计算 2.3 ms」。</summary>
    public State<string> PivotPerf { get; } = new(string.Empty);
    /// <summary>最近一次趋势快照计算的耗时展示，如「计算 4.1 ms」。</summary>
    public State<string> TrendPerf { get; } = new(string.Empty);

    PreferencesStore? _prefs;
    readonly List<LensDataset> _importedCache = new();

    public static string FormatMs(double ms) => ms < 10d
        ? ms.ToString("0.0", CultureInfo.InvariantCulture) + " ms"
        : ms.ToString("0", CultureInfo.InvariantCulture) + " ms";

    public State<LensDataset> Data { get; }
    public State<LensTab> Tab { get; } = new(LensTab.Overview);
    public State<bool> Dark { get; } = new(false);
    public State<string> Search { get; } = new(string.Empty);
    public State<int> SortColumn { get; } = new(-1);
    public State<bool> SortDesc { get; } = new(true);
    public State<int> PageIndex { get; } = new(0);
    public State<IReadOnlyList<FilterCondition>> Filters { get; } = new(Array.Empty<FilterCondition>());
    public State<PivotConfig> PivotConfig { get; }
    public State<PivotResult> PivotData { get; } = new(new PivotResult());
    public State<ChartKind> Chart { get; } = new(ChartKind.Bar);
    public State<IReadOnlyList<SavedView>> SavedViews { get; } = new(Array.Empty<SavedView>());
    public State<string?> Toast { get; } = new((string?)null);
    public State<int> ToastKey { get; } = new(0);
    public State<string?> ImportError { get; } = new((string?)null);
    public State<string> ImportText { get; } = new(string.Empty);

    // 筛选草稿（数据表 / 透视页的 FilterBar 与总览页字段卡片共用）
    public State<string> DraftColumn { get; } = new(string.Empty);
    public State<FilterOperator> DraftOp { get; } = new(FilterOperator.Equals);
    public State<string> DraftValue { get; } = new(string.Empty);

    public LensStore()
    {
        var sw = Stopwatch.StartNew();
        var initial = LensCatalog.LoadSample(LensCatalog.OrdersId);
        sw.Stop();
        Data = new(initial);
        ParsePerf.Value = "解析 " + FormatMs(sw.Elapsed.TotalMilliseconds);
        PivotConfig = new(DefaultPivotFor(Data.Value));
        RefreshPivotCore(Data.Value);
        InitTrendFor(Data.Value);
    }

    // ------------------------------------------------------------------ lifecycle / preferences

    public void AttachPreferences(PreferencesStore? prefs)
    {
        if (prefs is null || ReferenceEquals(_prefs, prefs)) return;
        _prefs = prefs;
        bool dark = string.Equals(prefs.GetString(PrefDark, "false"), "true", StringComparison.OrdinalIgnoreCase);
        if (Dark.Value != dark)
        {
            Dark.Value = dark;
        }

        SavedViews.Value = DecodeViews(prefs.GetString(PrefViews, string.Empty) ?? string.Empty);

        string sampleId = prefs.GetString(PrefSample, string.Empty) ?? string.Empty;
        if (sampleId.Length > 0 && sampleId != Data.Value.Id && LensCatalog.Samples.Any(s => s.Id == sampleId))
        {
            try
            {
                // 恢复上次浏览的数据集时保持静默，不弹出提示；
                LoadSample(sampleId, announce: false);
            }
            catch
            {
                // 忽略损坏的首选项，保持默认示例数据。
            }
        }
    }

    public void Dispose()
    {
    }

    /// <summary>
    /// 启动参数（桌面端命令行 / 截图脚本使用）：
    /// --sample &lt;orders|saas|weather&gt; 初始数据集；--tab &lt;overview|table|pivot&gt; 初始页签；
    /// --dark / --light 初始主题；--topn &lt;n&gt; 初始 Top N。
    /// </summary>
    public void ApplyStartArgs(IReadOnlyList<string>? args)
    {
        if (args is null || args.Count == 0) return;

        string? sample = null;
        string? tab = null;
        string? chart = null;
        string? trendMode = null;
        string? trendGrain = null;
        string? trendNormalize = null;
        string? trendAlign = null;
        int? trendDays = null;
        bool? dark = null;
        int? topN = null;

        for (int i = 0; i < args.Count; i++)
        {
            string a = args[i] ?? string.Empty;
            string next = i + 1 < args.Count ? args[i + 1] ?? string.Empty : string.Empty;
            switch (a.ToLowerInvariant())
            {
                case "--sample":
                    if (next.Length > 0) { sample = next; i++; }
                    break;
                case "--tab":
                    if (next.Length > 0) { tab = next; i++; }
                    break;
                case "--chart":
                    if (next.Length > 0) { chart = next; i++; }
                    break;
                case "--trend-mode":
                    if (next.Length > 0) { trendMode = next; i++; }
                    break;
                case "--trend-grain":
                    if (next.Length > 0) { trendGrain = next; i++; }
                    break;
                case "--trend-normalize":
                    if (next.Length > 0) { trendNormalize = next; i++; }
                    break;
                case "--trend-align":
                    if (next.Length > 0) { trendAlign = next; i++; }
                    break;
                case "--trend-days":
                    if (int.TryParse(next, NumberStyles.Integer, CultureInfo.InvariantCulture, out int td)) { trendDays = td; i++; }
                    break;
                case "--dark":
                    dark = true;
                    break;
                case "--light":
                    dark = false;
                    break;
                case "--topn":
                    if (int.TryParse(next, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) { topN = n; i++; }
                    break;
            }
        }

        try
        {
            if (dark is not null) Dark.Value = dark.Value;
            if (sample is not null && LensCatalog.Samples.Any(s => s.Id == sample))
            {
                LoadSample(sample, announce: false);
            }
            if (topN is not null) SetTopN(topN.Value);
            if (chart is not null)
            {
                switch (chart.ToLowerInvariant())
                {
                    case "bar": Chart.Value = ChartKind.Bar; break;
                    case "line": Chart.Value = ChartKind.Line; break;
                    case "pie": Chart.Value = ChartKind.Pie; break;
                }
            }
            if (trendMode is not null)
            {
                SetTrendMode(trendMode.Equals("periods", StringComparison.OrdinalIgnoreCase) ? TrendKind.Periods : TrendKind.Metrics);
            }
            if (trendGrain is not null)
            {
                switch (trendGrain.ToLowerInvariant())
                {
                    case "auto": SetTrendGrain(TimeGrain.Auto); break;
                    case "minute": SetTrendGrain(TimeGrain.Minute); break;
                    case "hour": SetTrendGrain(TimeGrain.Hour); break;
                    case "day": SetTrendGrain(TimeGrain.Day); break;
                    case "week": SetTrendGrain(TimeGrain.Week); break;
                    case "month": SetTrendGrain(TimeGrain.Month); break;
                }
            }
            if (trendNormalize is not null)
            {
                switch (trendNormalize.ToLowerInvariant())
                {
                    case "raw": SetTrendNormalize(SeriesNormalize.Raw); break;
                    case "minmax": SetTrendNormalize(SeriesNormalize.MinMax); break;
                    case "zscore": SetTrendNormalize(SeriesNormalize.ZScore); break;
                }
            }
            if (trendAlign is not null)
            {
                SetTrendAlign(trendAlign.Equals("clock", StringComparison.OrdinalIgnoreCase) ? PeriodAlignMode.Clock : PeriodAlignMode.Relative);
            }
            if (trendDays is not null && TrendMode.Value == TrendKind.Metrics)
            {
                TrendQuickRange(trendDays.Value);
            }
            if (tab is not null)
            {
                switch (tab.ToLowerInvariant())
                {
                    case "overview": Tab.Value = LensTab.Overview; break;
                    case "table": Tab.Value = LensTab.Table; break;
                    case "pivot": Tab.Value = LensTab.Pivot; break;
                    case "trend": Tab.Value = LensTab.Trend; break;
                }
            }
        }
        catch
        {
            // 启动参数只影响初始视图，解析失败时保持默认状态即可。
        }
    }

    // ------------------------------------------------------------------ derived helpers

    public int RowCount => Data.Value.RowCount;
    public int ColumnCount => Data.Value.ColumnCount;
    public int QualityScore => Data.Value.QualityScore;
    public string QualityLabel => Data.Value.QualityLabel;
    public bool HasFilters => Filters.Value.Count > 0;

    public IReadOnlyList<Insight> Insights => Data.Value.Insights;
    public IReadOnlyList<ColumnProfile> Profiles => Data.Value.Profiles;

    public string FilterSummary => Filters.Value.Count == 0
        ? "全部数据"
        : string.Join(" 且 ", Filters.Value.Select(f =>
            $"{f.Column} {LensText.OperatorLabel(f.Operator)} {(f.Value.Length == 0 ? "（空）" : f.Value)}"));

    // ------------------------------------------------------------------ theme / tabs / toast

    public void ToggleDark()
    {
        Dark.Value = !Dark.Value;
        _prefs?.SetString(PrefDark, Dark.Value ? "true" : "false");
    }

    public void SetTab(LensTab tab) => Tab.Value = tab;

    public void ShowToast(string text)
    {
        Toast.Value = text;
        ToastKey.Value = ToastKey.Value + 1;
    }

    public void ClearToast() => Toast.Value = null;

    public void ClearImportError() => ImportError.Value = null;

    public void SetImportText(string text) => ImportText.Value = text ?? string.Empty;

    // ------------------------------------------------------------------ datasets / import

    public void LoadSample(string id)
    {
        LoadSample(id, true);
    }

    public void LoadSample(string id, bool announce)
    {
        var d = LensCatalog.LoadSample(id);
        ApplyDataset(d, isSample: true);
        if (announce)
        {
            ShowToast($"已载入示例「{d.Name}」· {d.RowCount} 行");
        }
    }

    static string NormalizeDatasetName(string? name)
    {
        string cleanName = string.IsNullOrWhiteSpace(name) ? "我的数据" : name.Trim();
        return cleanName.Length > 28 ? cleanName[..28] : cleanName;
    }

    public bool ImportCsv(string text, string name)
    {
        string cleanName = NormalizeDatasetName(name);
        try
        {
            var sw = Stopwatch.StartNew();
            var d = LensCsv.Parse(text, cleanName, "粘贴导入");
            sw.Stop();
            ImportError.Value = null;
            ImportText.Value = string.Empty;
            ApplyDataset(d, isSample: false);
            ParsePerf.Value = "解析 " + FormatMs(sw.Elapsed.TotalMilliseconds);
            ShowToast($"已解析「{d.Name}」· {d.RowCount} 行 × {d.ColumnCount} 列 · {FormatMs(sw.Elapsed.TotalMilliseconds)}");
            return true;
        }
        catch (CsvImportException ex)
        {
            ImportError.Value = ex.Message;
            return false;
        }
        catch (Exception ex)
        {
            ImportError.Value = "解析失败：" + ex.Message;
            return false;
        }
    }

    /// <summary>
    /// 统一文件导入入口（CSV / TSV / XLSX / XLS，按字节魔数识别）：
    /// 校验大小上限后交给 LensWorkbook 解析，替换当前数据集并记录解析耗时。
    /// </summary>
    public bool ImportBytes(byte[] bytes, string fileName, string name)
    {
        string cleanName = NormalizeDatasetName(name);
        string fileLabel = string.IsNullOrWhiteSpace(fileName) ? "上传文件" : fileName.Trim();
        try
        {
            if (bytes is null || bytes.Length == 0)
            {
                ImportError.Value = "文件内容为空，没有可解析的数据。";
                return false;
            }
            if (bytes.Length > LensWorkbook.MaxBytes)
            {
                ImportError.Value = $"文件超过 {LensWorkbook.MaxBytes / 1024 / 1024} MB 上限，请先在表格软件中拆分后再导入。";
                return false;
            }

            var sw = Stopwatch.StartNew();
            WorkbookFormat fmt = LensWorkbook.DetectFormat(bytes, fileLabel);
            string sourceLabel = fmt is WorkbookFormat.Xlsx or WorkbookFormat.Xls ? "Excel 导入" : "文件导入";
            var d = LensWorkbook.Parse(bytes, fileLabel, cleanName, sourceLabel);
            sw.Stop();

            ImportError.Value = null;
            ImportText.Value = string.Empty;
            ApplyDataset(d, isSample: false);
            ParsePerf.Value = "解析 " + FormatMs(sw.Elapsed.TotalMilliseconds);
            string kindLabel = fmt switch
            {
                WorkbookFormat.Xlsx => "XLSX",
                WorkbookFormat.Xls => "XLS",
                WorkbookFormat.Tsv => "TSV",
                _ => "CSV",
            };
            ShowToast($"已导入 {kindLabel}「{d.Name}」· {d.RowCount} 行 × {d.ColumnCount} 列 · {FormatMs(sw.Elapsed.TotalMilliseconds)}");
            return true;
        }
        catch (WorkbookImportException ex)
        {
            ImportError.Value = ex.Message;
            return false;
        }
        catch (CsvImportException ex)
        {
            ImportError.Value = ex.Message;
            return false;
        }
        catch (Exception ex)
        {
            ImportError.Value = "解析失败：" + ex.Message;
            return false;
        }
    }

    static LensDataset WithDatasetId(LensDataset d, string id)
    {
        if (string.Equals(d.Info.Id, id, StringComparison.Ordinal)) return d;
        return new LensDataset
        {
            Info = d.Info with { Id = id },
            Columns = d.Columns,
            Kinds = d.Kinds,
            Profiles = d.Profiles,
            Insights = d.Insights,
            Rows = d.Rows,
            ParseWarnings = d.ParseWarnings,
            DuplicateRowCount = d.DuplicateRowCount,
            QualityScore = d.QualityScore,
            ApproxBytes = d.ApproxBytes,
        };
    }

    void CacheImportedDataset(LensDataset d)
    {
        _importedCache.RemoveAll(x => x.Id == d.Id);
        _importedCache.Add(d);
        while (_importedCache.Count > ImportedCacheMax) _importedCache.RemoveAt(0);
    }

    LensDataset? FindCachedImportedDataset(string id)
    {
        foreach (var d in _importedCache)
        {
            if (string.Equals(d.Id, id, StringComparison.Ordinal)) return d;
        }
        return null;
    }

    static bool IsSampleDatasetId(string id) => LensCatalog.Samples.Any(s => s.Id == id);

    void ResetDraftFilter()
    {
        DraftColumn.Value = string.Empty;
        DraftOp.Value = FilterOperator.Equals;
        DraftValue.Value = string.Empty;
    }

    static bool ColumnsMatchView(LensDataset d, SavedView view)
        => ValidColumn(d, view.RowColumn) && ValidColumn(d, view.MeasureColumn) &&
           (view.ColumnColumn is null || ValidColumn(d, view.ColumnColumn)) &&
           view.Filters.All(f => ValidColumn(d, f.Column));

    void ApplyDataset(LensDataset d, bool isSample)
    {
        if (!isSample)
        {
            string id = "custom-" + Guid.NewGuid().ToString("N")[..8];
            d = WithDatasetId(d, id);
            CacheImportedDataset(d);
        }
        Reactive.Batch(() =>
        {
            Data.Value = d;
            Search.Value = string.Empty;
            SortColumn.Value = -1;
            SortDesc.Value = true;
            PageIndex.Value = 0;
            Filters.Value = Array.Empty<FilterCondition>();
            Tab.Value = LensTab.Overview;
            ImportError.Value = null;
            ResetDraftFilter();
            ResetPivotFor(d);
            ResetTrendFor(d);
        });
        if (isSample)
        {
            _prefs?.SetString(PrefSample, d.Id);
        }
    }

    // ------------------------------------------------------------------ pivot defaults

    public ColumnKind KindOf(string column)
    {
        int i = Data.Value.ColumnIndex(column);
        return i >= 0 && i < Data.Value.Kinds.Count ? Data.Value.Kinds[i] : ColumnKind.Text;
    }

    static MeasureAggregate DefaultAggregate(string measureColumn)
    {
        string n = measureColumn;
        if (n.Contains("温", StringComparison.Ordinal) || n.Contains("评分", StringComparison.Ordinal) ||
            n.Contains("首响", StringComparison.Ordinal) || n.Contains("NPS", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("湿度", StringComparison.Ordinal) || n.Contains("单价", StringComparison.Ordinal) ||
            n.Contains("率", StringComparison.Ordinal) || n.Contains("比", StringComparison.Ordinal) ||
            n.Contains("分钟", StringComparison.Ordinal))
        {
            return MeasureAggregate.Average;
        }
        return MeasureAggregate.Sum;
    }

    static DateGrain GrainFor(LensDataset d, string? column)
    {
        if (column is null) return DateGrain.None;
        int i = d.ColumnIndex(column);
        return i >= 0 && i < d.Kinds.Count && d.Kinds[i] == ColumnKind.Date ? DateGrain.Month : DateGrain.None;
    }

    PivotConfig DefaultPivotFor(LensDataset d)
    {
        var rowCols = LensQuery.SuggestRowColumns(d);
        var measures = LensQuery.SuggestMeasureColumns(d);

        string row = rowCols.Count > 0 ? rowCols[0] : d.Columns[d.Columns.Count > 0 ? 0 : 0];
        string? col = null;
        // 列维度优先选低基数的类别列（2–8 个取值），避免把 16 个城市铺成 16 个系列
        foreach (var c in rowCols)
        {
            if (c == row) continue;
            int idx = d.ColumnIndex(c);
            if (idx < 0 || d.Kinds[idx] == ColumnKind.Date) continue;
            int unique = d.Profiles[idx].UniqueCount;
            if (unique >= 2 && unique <= 8)
            {
                col = c;
                break;
            }
        }
        if (col is null)
        {
            foreach (var c in rowCols)
            {
                if (c == row) continue;
                int idx = d.ColumnIndex(c);
                if (idx < 0 || d.Kinds[idx] == ColumnKind.Date) continue;
                if (d.Profiles[idx].UniqueCount >= 2 && d.Profiles[idx].UniqueCount <= 24)
                {
                    col = c;
                    break;
                }
            }
        }

        string measure = measures.Count > 0 ? measures[0] : d.Columns[0];
        var agg = measures.Count == 0 ? MeasureAggregate.Count : DefaultAggregate(measure);
        if (!LensText.AggregatesFor(KindOfIn(d, measure)).Contains(agg)) agg = MeasureAggregate.Count;

        return new PivotConfig(row, col, measure, agg, GrainFor(d, row), GrainFor(d, col), 12);
    }

    static ColumnKind KindOfIn(LensDataset d, string column)
    {
        int i = d.ColumnIndex(column);
        return i >= 0 && i < d.Kinds.Count ? d.Kinds[i] : ColumnKind.Text;
    }

    static ChartKind RecommendChart(LensDataset d, PivotConfig cfg)
    {
        if (KindOfIn(d, cfg.RowColumn) == ColumnKind.Date) return ChartKind.Line;
        return ChartKind.Bar;
    }

    void ResetPivotFor(LensDataset d)
    {
        var cfg = DefaultPivotFor(d);
        PivotConfig.Value = NormalizeConfig(d, cfg, preserveAggregate: false);
        Chart.Value = RecommendChart(d, PivotConfig.Value);
        RefreshPivotCore(d);
    }

    PivotConfig NormalizeConfig(LensDataset d, PivotConfig cfg, bool preserveAggregate)
    {
        var rowCols = LensQuery.SuggestRowColumns(d);
        var measures = LensQuery.SuggestMeasureColumns(d);

        string row = ValidColumn(d, cfg.RowColumn) ? cfg.RowColumn : (rowCols.Count > 0 ? rowCols[0] : d.Columns[0]);
        string? col = cfg.ColumnColumn is not null && cfg.ColumnColumn != row && ValidColumn(d, cfg.ColumnColumn) ? cfg.ColumnColumn : null;
        string measure = ValidColumn(d, cfg.MeasureColumn) ? cfg.MeasureColumn : (measures.Count > 0 ? measures[0] : d.Columns[0]);

        var measureKind = KindOfIn(d, measure);
        var allowedAggs = LensText.AggregatesFor(measureKind);
        var agg = cfg.Aggregate;
        if (!preserveAggregate || !allowedAggs.Contains(agg))
        {
            agg = measureKind is ColumnKind.Integer or ColumnKind.Decimal ? DefaultAggregate(measure) : MeasureAggregate.Count;
            if (!allowedAggs.Contains(agg)) agg = allowedAggs[0];
        }

        DateGrain rowGrain = KindOfIn(d, row) == ColumnKind.Date
            ? (cfg.RowGrain == DateGrain.None ? DateGrain.Month : cfg.RowGrain)
            : DateGrain.None;
        DateGrain colGrain = col is not null && KindOfIn(d, col) == ColumnKind.Date
            ? (cfg.ColumnGrain == DateGrain.None ? DateGrain.Month : cfg.ColumnGrain)
            : DateGrain.None;

        int topN = Math.Clamp(cfg.TopN, 3, 50);
        return new PivotConfig(row, col, measure, agg, rowGrain, colGrain, topN);
    }

    static bool ValidColumn(LensDataset d, string? name)
        => !string.IsNullOrEmpty(name) && d.ColumnIndex(name!) >= 0;

    void RefreshPivotCore(LensDataset d)
    {
        var cfg = PivotConfig.Value;
        var sw = Stopwatch.StartNew();
        try
        {
            PivotData.Value = LensQuery.Pivot(d, Filters.Value, cfg);
            sw.Stop();
            PivotPerf.Value = "计算 " + FormatMs(sw.Elapsed.TotalMilliseconds);
        }
        catch
        {
            try
            {
                var fallback = DefaultPivotFor(d);
                PivotConfig.Value = fallback;
                Chart.Value = RecommendChart(d, fallback);
                sw.Restart();
                PivotData.Value = LensQuery.Pivot(d, Filters.Value, fallback);
                sw.Stop();
                PivotPerf.Value = "计算 " + FormatMs(sw.Elapsed.TotalMilliseconds);
            }
            catch
            {
                PivotData.Value = new PivotResult { Config = cfg };
                PivotPerf.Value = string.Empty;
            }
        }
    }

    void CommitPivot(Func<PivotConfig, PivotConfig> change)
    {
        var d = Data.Value;
        var next = NormalizeConfig(d, change(PivotConfig.Value), preserveAggregate: true);
        Reactive.Batch(() =>
        {
            PivotConfig.Value = next;
            Chart.Value = RecommendChart(d, next);
            RefreshPivotCore(d);
        });
    }

    // ------------------------------------------------------------------ pivot commands

    public void SetPivotRow(string column)
    {
        if (!ValidColumn(Data.Value, column)) return;
        var d = Data.Value;
        var current = PivotConfig.Value;
        CommitPivot(cfg =>
        {
            string? col = cfg.ColumnColumn;
            if (col == column)
            {
                col = LensQuery.SuggestRowColumns(d).FirstOrDefault(c => c != column);
            }
            return new PivotConfig(column, col, cfg.MeasureColumn, cfg.Aggregate, GrainFor(d, column), GrainFor(d, col), cfg.TopN);
        });
    }

    public void SetPivotColumn(string? column)
    {
        var d = Data.Value;
        if (column is not null && !ValidColumn(d, column)) return;
        if (column == PivotConfig.Value.RowColumn) return;
        CommitPivot(cfg => cfg with { ColumnColumn = column, ColumnGrain = GrainFor(d, column) });
    }

    public void SetPivotMeasure(string column)
    {
        if (!ValidColumn(Data.Value, column)) return;
        var d = Data.Value;
        CommitPivot(cfg =>
        {
            var kind = KindOfIn(d, column);
            var allowed = LensText.AggregatesFor(kind);
            var agg = cfg.Aggregate;
            if (!allowed.Contains(agg))
            {
                agg = kind is ColumnKind.Integer or ColumnKind.Decimal ? DefaultAggregate(column) : MeasureAggregate.Count;
                if (!allowed.Contains(agg)) agg = allowed[0];
            }
            return cfg with { MeasureColumn = column, Aggregate = agg, TopN = Math.Clamp(cfg.TopN, 3, 50) };
        });
    }

    public void SetPivotAggregate(MeasureAggregate agg)
    {
        if (!LensText.AggregatesFor(KindOf(PivotConfig.Value.MeasureColumn)).Contains(agg)) return;
        CommitPivot(cfg => cfg with { Aggregate = agg });
    }

    public void SetRowGrain(DateGrain grain)
    {
        if (KindOf(PivotConfig.Value.RowColumn) != ColumnKind.Date) return;
        CommitPivot(cfg => cfg with { RowGrain = grain == DateGrain.None ? DateGrain.Month : grain });
    }

    public void SetColumnGrain(DateGrain grain)
    {
        if (PivotConfig.Value.ColumnColumn is null || KindOf(PivotConfig.Value.ColumnColumn) != ColumnKind.Date) return;
        CommitPivot(cfg => cfg with { ColumnGrain = grain == DateGrain.None ? DateGrain.Month : grain });
    }

    public void SetTopN(int topN)
    {
        CommitPivot(cfg => cfg with { TopN = Math.Clamp(topN, 3, 50) });
    }

    public void SetChart(ChartKind kind) => Chart.Value = kind;

    // ------------------------------------------------------------------ filter draft

    /// <summary>当前筛选列可用的运算符（未选列时按文本列处理）。</summary>
    public IReadOnlyList<FilterOperator> DraftOps()
    {
        string col = DraftColumn.Value;
        return LensText.OperatorsFor(col.Length == 0 ? ColumnKind.Text : KindOf(col));
    }

    public void SetDraftColumn(string column)
    {
        if (!ValidColumn(Data.Value, column)) return;
        DraftColumn.Value = column;
        var ops = LensText.OperatorsFor(KindOf(column));
        if (!ops.Contains(DraftOp.Value))
        {
            DraftOp.Value = ops[0];
        }
        DraftValue.Value = string.Empty;
    }

    public void SetDraftOp(FilterOperator op)
    {
        if (DraftOps().Contains(op)) DraftOp.Value = op;
    }

    public void SetDraftValue(string value) => DraftValue.Value = value ?? string.Empty;

    public void SubmitDraftFilter()
    {
        if (DraftColumn.Value.Length == 0)
        {
            ShowToast("请先选择要筛选的列");
            return;
        }
        AddFilter(new FilterCondition(DraftColumn.Value, DraftOp.Value, DraftValue.Value.Trim()));
        DraftValue.Value = string.Empty;
    }

    /// <summary>从字段画像卡片发起筛选：带着列名跳到数据表页。</summary>
    public void StartFilterFor(string column)
    {
        SetDraftColumn(column);
        Tab.Value = LensTab.Table;
        ShowToast($"已选择列「{column}」，补上条件值后点「添加筛选」");
    }

    public void InvalidateTrendSource() => _trendSourceKey = string.Empty;

    // ------------------------------------------------------------------ filters

    public void AddFilter(FilterCondition filter)
    {
        var d = Data.Value;
        if (!ValidColumn(d, filter.Column)) return;
        Reactive.Batch(() =>
        {
            var list = new List<FilterCondition>(Filters.Value) { filter };
            Filters.Value = list;
            PageIndex.Value = 0;
            RefreshPivotCore(d);
            InvalidateTrendSource();
            RefreshTrend();
        });
        ShowToast($"已添加筛选：{filter.Column} {LensText.OperatorLabel(filter.Operator)} {(filter.Value.Length == 0 ? "（空）" : filter.Value)}");
    }

    public void RemoveFilter(int index)
    {
        if (index < 0 || index >= Filters.Value.Count) return;
        var d = Data.Value;
        Reactive.Batch(() =>
        {
            var list = new List<FilterCondition>(Filters.Value);
            list.RemoveAt(index);
            Filters.Value = list;
            PageIndex.Value = 0;
            RefreshPivotCore(d);
            InvalidateTrendSource();
            RefreshTrend();
        });
    }

    public void ClearFilters()
    {
        if (Filters.Value.Count == 0) return;
        var d = Data.Value;
        Reactive.Batch(() =>
        {
            Filters.Value = Array.Empty<FilterCondition>();
            PageIndex.Value = 0;
            RefreshPivotCore(d);
            InvalidateTrendSource();
            RefreshTrend();
        });
        ShowToast("已清除全部筛选条件");
    }

    // ------------------------------------------------------------------ table search / sort / paging

    public void SetSearch(string value)
    {
        string next = value ?? string.Empty;
        if (Search.Value == next) return;
        Reactive.Batch(() =>
        {
            Search.Value = next;
            PageIndex.Value = 0;
        });
    }

    public void ClearSearch() => SetSearch(string.Empty);

    public void ToggleSort(int column)
    {
        if (column < 0 || column >= Data.Value.ColumnCount) return;
        Reactive.Batch(() =>
        {
            if (SortColumn.Value == column)
            {
                SortDesc.Value = !SortDesc.Value;
            }
            else
            {
                SortColumn.Value = column;
                SortDesc.Value = true;
            }
            PageIndex.Value = 0;
        });
    }

    public void SetSort(int column, bool desc)
    {
        if (column < 0 || column >= Data.Value.ColumnCount) return;
        Reactive.Batch(() =>
        {
            SortColumn.Value = column;
            SortDesc.Value = desc;
            PageIndex.Value = 0;
        });
    }

    public void GoToPage(int page)
    {
        var snapshot = BuildTablePage();
        int clamped = Math.Clamp(page, 0, Math.Max(0, snapshot.PageCount - 1));
        if (clamped != PageIndex.Value) PageIndex.Value = clamped;
    }

    public void NextPage() => GoToPage(PageIndex.Value + 1);

    public void PreviousPage() => GoToPage(PageIndex.Value - 1);

    /// <summary>按筛选 + 搜索过滤后的行下标（升序）。</summary>
    IReadOnlyList<int> ComputeFilteredRows()
    {
        var d = Data.Value;
        IReadOnlyList<int> rows;
        try
        {
            rows = LensQuery.FilterRows(d, Filters.Value);
        }
        catch
        {
            rows = Enumerable.Range(0, d.RowCount).ToArray();
        }

        string q = Search.Value.Trim();
        if (q.Length == 0) return rows;

        var matched = new List<int>();
        for (int k = 0; k < rows.Count; k++)
        {
            int r = rows[k];
            var raw = d.Rows[r];
            for (int c = 0; c < d.ColumnCount && c < raw.Length; c++)
            {
                if (raw[c].Contains(q, StringComparison.OrdinalIgnoreCase))
                {
                    matched.Add(r);
                    break;
                }
            }
        }
        return matched;
    }

    /// <summary>生成当前页的数据表快照（过滤 → 搜索 → 排序 → 分页）。</summary>
    public TablePage BuildTablePage()
    {
        var d = Data.Value;
        var rows = ComputeFilteredRows();
        int sortCol = SortColumn.Value;
        bool desc = SortDesc.Value;

        List<int> ordered;
        if (sortCol < 0 || sortCol >= d.ColumnCount || rows.Count <= 1)
        {
            ordered = rows as List<int> ?? new List<int>(rows);
        }
        else
        {
            var kind = d.Kinds[sortCol];
            var items = new List<SortItem>(rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                int r = rows[i];
                string raw = d.GetRaw(r, sortCol).Trim();
                var item = new SortItem { Row = r, Missing = raw.Length == 0, Original = i, Text = raw };
                if (!item.Missing)
                {
                    if (kind is ColumnKind.Integer or ColumnKind.Decimal)
                    {
                        if (TryNumber(raw, out double num))
                        {
                            item.Number = num;
                            item.HasNumber = true;
                        }
                        else
                        {
                            item.Missing = true;
                        }
                    }
                    else if (kind == ColumnKind.Date)
                    {
                        if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var dt))
                        {
                            item.Ticks = dt.Ticks;
                            item.HasDate = true;
                        }
                        else
                        {
                            item.Missing = true;
                        }
                    }
                }
                items.Add(item);
            }

            items.Sort((a, b) =>
            {
                if (a.Missing != b.Missing) return a.Missing ? 1 : -1; // 缺失值永远排在最后
                int cmp;
                if (kind is ColumnKind.Integer or ColumnKind.Decimal && a.HasNumber && b.HasNumber)
                {
                    cmp = a.Number.CompareTo(b.Number);
                }
                else if (kind == ColumnKind.Date && a.HasDate && b.HasDate)
                {
                    cmp = a.Ticks.CompareTo(b.Ticks);
                }
                else
                {
                    cmp = string.Compare(a.Text, b.Text, StringComparison.OrdinalIgnoreCase);
                    if (cmp == 0) cmp = string.CompareOrdinal(a.Text, b.Text);
                }
                if (cmp == 0) cmp = a.Original.CompareTo(b.Original);
                return desc ? -cmp : cmp;
            });

            ordered = new List<int>(items.Count);
            for (int i = 0; i < items.Count; i++) ordered.Add(items[i].Row);
        }

        int total = ordered.Count;
        int pageCount = Math.Max(1, (total + TablePageSize - 1) / TablePageSize);
        int page = Math.Clamp(PageIndex.Value, 0, pageCount - 1);
        int start = page * TablePageSize;
        int take = Math.Max(0, Math.Min(TablePageSize, total - start));
        var slice = new List<int>(take);
        for (int i = 0; i < take; i++) slice.Add(ordered[start + i]);
        return new TablePage(slice, total, page, pageCount, total == 0 ? 0 : start + 1, TablePageSize);
    }

    static bool TryNumber(string raw, out double value)
    {
        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return true;
        string cleaned = raw.Replace(",", string.Empty, StringComparison.Ordinal)
            .Replace("¥", string.Empty, StringComparison.Ordinal)
            .Replace("￥", string.Empty, StringComparison.Ordinal)
            .Replace("$", string.Empty, StringComparison.Ordinal)
            .Trim();
        return double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    sealed class SortItem
    {
        public int Row;
        public bool Missing;
        public int Original;
        public string Text = string.Empty;
        public double Number;
        public bool HasNumber;
        public long Ticks;
        public bool HasDate;
    }

    /// <summary>筛选 + 搜索后的总行数（用于界面显示）。</summary>
    public int VisibleRowCount => BuildTablePage().TotalRows;

    // ------------------------------------------------------------------ number formatting

    public string FormatMeasure(double? value)
    {
        if (value is null || double.IsNaN(value.Value) || double.IsInfinity(value.Value)) return "—";
        double v = value.Value;
        var agg = PivotConfig.Value.Aggregate;
        if (agg == MeasureAggregate.Count) return v.ToString("N0", CultureInfo.InvariantCulture);
        double a = Math.Abs(v);
        if (a >= 100_000_000) return (v / 100_000_000).ToString("0.##", CultureInfo.InvariantCulture) + "亿";
        if (a >= 1_000_000) return (v / 10_000).ToString("0.#", CultureInfo.InvariantCulture) + "万";
        if (a >= 10_000) return v.ToString("N0", CultureInfo.InvariantCulture);
        if (Math.Abs(v - Math.Round(v)) < 0.005) return v.ToString("N0", CultureInfo.InvariantCulture);
        return v.ToString("N2", CultureInfo.InvariantCulture);
    }

    public string FormatCompact(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return "—";
        double a = Math.Abs(value);
        if (a >= 100_000_000) return (value / 100_000_000).ToString("0.##", CultureInfo.InvariantCulture) + "亿";
        if (a >= 10_000) return (value / 10_000).ToString("0.##", CultureInfo.InvariantCulture) + "万";
        if (a >= 100) return value.ToString("N0", CultureInfo.InvariantCulture);
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ exports

    public string BuildRowsCsv() => LensQuery.ExportRowsCsv(Data.Value, Filters.Value);

    public string BuildPivotCsv() => LensQuery.PivotToCsv(PivotData.Value);

    public string BuildPivotJson() => LensQuery.PivotToJson(PivotData.Value);

    // ------------------------------------------------------------------ saved views

    public void SaveView(string name)
    {
        var d = Data.Value;
        var cfg = PivotConfig.Value;
        string clean = string.IsNullOrWhiteSpace(name) ? $"视图 {SavedViews.Value.Count + 1}" : name.Trim();
        if (clean.Length > 24) clean = clean[..24];

        var trend = new TrendSavedConfig(
            TrendMode.Value, TrendTimeColumn.Value, TrendValueColumns.Value.ToArray(), TrendGrain.Value, TrendAggregate.Value,
            TrendNormalize.Value, PeriodMeasure.Value, TrendAlign.Value, TrendPeriods.Value.ToArray(),
            TrendViewStart.Value, TrendViewEnd.Value, TrendQuickDays.Value);

        var view = new SavedView(clean, d.Id, Tab.Value, Chart.Value, cfg.RowColumn, cfg.ColumnColumn, cfg.MeasureColumn,
            cfg.Aggregate, cfg.RowGrain, cfg.ColumnGrain, Filters.Value.ToArray(), trend);

        var list = SavedViews.Value.Where(v => !(v.Name == clean && v.DatasetId == d.Id)).ToList();
        list.Insert(0, view);
        if (list.Count > 12) list = list.Take(12).ToList();
        SavedViews.Value = list;
        PersistViews();
        ShowToast($"已保存视图「{clean}」");
    }

    public void ApplyView(SavedView view)
    {
        try
        {
            var current = Data.Value;
            bool matched = current.Id == view.DatasetId;

            if (!matched)
            {
                if (IsSampleDatasetId(view.DatasetId))
                {
                    var fresh = LensCatalog.LoadSample(view.DatasetId);
                    Reactive.Batch(() =>
                    {
                        Data.Value = fresh;
                        Search.Value = string.Empty;
                        SortColumn.Value = -1;
                        SortDesc.Value = true;
                        PageIndex.Value = 0;
                        Filters.Value = Array.Empty<FilterCondition>();
                        ResetDraftFilter();
                        ResetPivotFor(fresh);
                        ResetTrendFor(fresh);
                    });
                    matched = true;
                }
                else
                {
                    var cached = FindCachedImportedDataset(view.DatasetId);
                    if (cached is not null)
                    {
                        if (!ColumnsMatchView(cached, view))
                        {
                            ShowToast($"视图「{view.Name}」的列与当前数据集不匹配");
                            return;
                        }
                        Reactive.Batch(() =>
                        {
                            Data.Value = cached;
                            Search.Value = string.Empty;
                            SortColumn.Value = -1;
                            SortDesc.Value = true;
                            PageIndex.Value = 0;
                            Filters.Value = Array.Empty<FilterCondition>();
                            ResetDraftFilter();
                            ResetPivotFor(cached);
                            ResetTrendFor(cached);
                        });
                        matched = true;
                    }
                    else if (view.DatasetId == "custom" && !IsSampleDatasetId(current.Id))
                    {
                        // v1.2.1 及更早版本把所有导入数据集都存成 "custom"，允许在当前导入数据上按列校验后应用。
                        matched = true;
                    }
                    else
                    {
                        ShowToast($"视图「{view.Name}」对应的导入数据已不在当前会话，请重新导入原文件后再应用");
                        return;
                    }
                }
            }

            var d = Data.Value;
            bool columnsValid = ColumnsMatchView(d, view);
            if (!matched || !columnsValid)
            {
                ShowToast(columnsValid ? "该视图与当前数据集不匹配" : $"视图「{view.Name}」的列与当前数据集不匹配");
                return;
            }

            var cfg = NormalizeConfig(d, new PivotConfig(view.RowColumn, view.ColumnColumn, view.MeasureColumn,
                view.Aggregate, view.RowGrain, view.ColumnGrain, 12), preserveAggregate: true);
            Reactive.Batch(() =>
            {
                Filters.Value = view.Filters.ToArray();
                PivotConfig.Value = cfg;
                Chart.Value = Enum.IsDefined(typeof(ChartKind), view.Chart) ? view.Chart : RecommendChart(d, cfg);
                PageIndex.Value = 0;
                Tab.Value = view.Tab;
                RefreshPivotCore(d);
                if (view.Trend is { } savedTrend && TryApplyTrendConfig(d, savedTrend))
                {
                    RefreshTrend();
                }
            });
            ShowToast($"已应用视图「{view.Name}」");
        }
        catch
        {
            ShowToast("应用视图失败");
        }
    }

    bool TryApplyTrendConfig(LensDataset d, TrendSavedConfig ts)
    {
        if (!ValidColumn(d, ts.TimeColumn) || KindOf(ts.TimeColumn) != ColumnKind.Date) return false;
        var vals = ts.ValueColumns
            .Where(c => ValidColumn(d, c) && KindOf(c) is ColumnKind.Integer or ColumnKind.Decimal)
            .Distinct(StringComparer.Ordinal)
            .Take(8)
            .ToList();
        if (vals.Count == 0) vals = LensQuery.SuggestMeasureColumns(d).Take(2).ToList();
        if (vals.Count == 0) return false;
        string measure = ValidColumn(d, ts.PeriodMeasure) && KindOf(ts.PeriodMeasure) is ColumnKind.Integer or ColumnKind.Decimal
            ? ts.PeriodMeasure
            : vals[0];
        var periods = new List<PeriodText>();
        if (ts.Periods is not null)
        {
            foreach (var p in ts.Periods.Take(4))
            {
                if (p is null) continue;
                periods.Add(new PeriodText(p.Label, p.StartText ?? string.Empty, p.EndText ?? string.Empty));
            }
        }

        TrendMode.Value = ts.Mode;
        TrendTimeColumn.Value = ts.TimeColumn;
        TrendValueColumns.Value = vals;
        TrendGrain.Value = ts.Grain;
        TrendAggregate.Value = ts.Aggregate;
        TrendNormalize.Value = ts.Normalize;
        PeriodMeasure.Value = measure;
        TrendAlign.Value = ts.Align;
        TrendPeriods.Value = periods;
        double s = Math.Clamp(double.IsNaN(ts.ViewStart) ? 0d : ts.ViewStart, 0d, 1d);
        double e = Math.Clamp(double.IsNaN(ts.ViewEnd) ? 1d : ts.ViewEnd, 0d, 1d);
        if (e <= s) { s = 0d; e = 1d; }
        TrendViewStart.Value = s;
        TrendViewEnd.Value = e;
        TrendQuickDays.Value = Math.Max(0, ts.QuickDays);
        _trendSource = null;
        _trendSourceKey = string.Empty;
        _trendNormalizeTouched = true;
        return true;
    }

    public void DeleteView(SavedView view)
    {
        var list = SavedViews.Value.Where(v => !(v.Name == view.Name && v.DatasetId == view.DatasetId)).ToList();
        SavedViews.Value = list;
        PersistViews();
        ShowToast($"已删除视图「{view.Name}」");
    }

    void PersistViews()
    {
        _prefs?.SetString(PrefViews, EncodeViews(SavedViews.Value));
    }

    static string EncodeViews(IReadOnlyList<SavedView> views)
    {
        var lines = new List<string>(views.Count);
        foreach (var v in views)
        {
            var filters = new List<string>(v.Filters.Count);
            foreach (var f in v.Filters)
            {
                filters.Add($"{E(f.Column)},{E(((int)f.Operator).ToString(CultureInfo.InvariantCulture))},{E(f.Value)}");
            }
            string trendField = string.Empty;
            if (v.Trend is { } ts)
            {
                const string sep = "\u001f";
                const string psep = "\u001e";
                trendField = string.Join(",",
                    "1",
                    ((int)ts.Mode).ToString(CultureInfo.InvariantCulture),
                    E(ts.TimeColumn),
                    E(string.Join(sep, ts.ValueColumns ?? Array.Empty<string>())),
                    ((int)ts.Grain).ToString(CultureInfo.InvariantCulture),
                    ((int)ts.Aggregate).ToString(CultureInfo.InvariantCulture),
                    ((int)ts.Normalize).ToString(CultureInfo.InvariantCulture),
                    E(ts.PeriodMeasure ?? string.Empty),
                    ((int)ts.Align).ToString(CultureInfo.InvariantCulture),
                    ts.ViewStart.ToString("R", CultureInfo.InvariantCulture),
                    ts.ViewEnd.ToString("R", CultureInfo.InvariantCulture),
                    ts.QuickDays.ToString(CultureInfo.InvariantCulture),
                    string.Join(psep, (ts.Periods ?? Array.Empty<PeriodText>()).Select(p => $"{E(p.Label)},{E(p.StartText)},{E(p.EndText)}")));
            }
            lines.Add(string.Join("|",
                E(v.Name), E(v.DatasetId), ((int)v.Tab).ToString(CultureInfo.InvariantCulture),
                ((int)v.Chart).ToString(CultureInfo.InvariantCulture),
                E(v.RowColumn), E(v.ColumnColumn ?? string.Empty), E(v.MeasureColumn),
                ((int)v.Aggregate).ToString(CultureInfo.InvariantCulture),
                ((int)v.RowGrain).ToString(CultureInfo.InvariantCulture),
                ((int)v.ColumnGrain).ToString(CultureInfo.InvariantCulture),
                string.Join(";", filters),
                trendField));
        }
        return string.Join("\n", lines);
    }

    static List<SavedView> DecodeViews(string raw)
    {
        var list = new List<SavedView>();
        if (string.IsNullOrWhiteSpace(raw)) return list;
        try
        {
            foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split('|');
                if (parts.Length < 11) continue;
                string name = D(parts[0]);
                string ds = D(parts[1]);
                if (name.Length == 0 || ds.Length == 0) continue;
                if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int tab)) continue;
                if (!int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int chart)) continue;
                if (!int.TryParse(parts[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out int agg)) continue;
                if (!int.TryParse(parts[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rg)) continue;
                if (!int.TryParse(parts[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cg)) continue;
                string colCol = D(parts[5]);
                var filters = new List<FilterCondition>();
                foreach (var fp in parts[10].Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var f = fp.Split(',');
                    if (f.Length != 3) continue;
                    if (!int.TryParse(D(f[1]), NumberStyles.Integer, CultureInfo.InvariantCulture, out int op)) continue;
                    filters.Add(new FilterCondition(D(f[0]), (FilterOperator)op, D(f[2])));
                }
                TrendSavedConfig? trend = null;
                if (parts.Length >= 12 && parts[11].Length > 0)
                {
                    try
                    {
                        const string sep = "\u001f";
                        const string psep = "\u001e";
                        var tp = parts[11].Split(',');
                        if (tp.Length >= 13 && tp[0] == "1" &&
                            int.TryParse(tp[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int tmode) &&
                            int.TryParse(tp[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int tgrain) &&
                            int.TryParse(tp[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int tagg) &&
                            int.TryParse(tp[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out int tnorm) &&
                            int.TryParse(tp[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out int talign) &&
                            double.TryParse(tp[9], NumberStyles.Float, CultureInfo.InvariantCulture, out double tvs) &&
                            double.TryParse(tp[10], NumberStyles.Float, CultureInfo.InvariantCulture, out double tve) &&
                            int.TryParse(tp[11], NumberStyles.Integer, CultureInfo.InvariantCulture, out int tq))
                        {
                            var tcolumns = D(tp[3]).Split(sep, StringSplitOptions.RemoveEmptyEntries);
                            var tperiods = new List<PeriodText>();
                            foreach (var pp in tp[12].Split(psep, StringSplitOptions.RemoveEmptyEntries))
                            {
                                var pf = pp.Split(',');
                                if (pf.Length != 3) continue;
                                tperiods.Add(new PeriodText(D(pf[0]), D(pf[1]), D(pf[2])));
                            }
                            trend = new TrendSavedConfig(
                                (TrendKind)tmode, D(tp[2]), tcolumns, (TimeGrain)tgrain, (MeasureAggregate)tagg,
                                (SeriesNormalize)tnorm, D(tp[7]), (PeriodAlignMode)talign, tperiods, tvs, tve, tq);
                        }
                    }
                    catch
                    {
                        trend = null;
                    }
                }
                list.Add(new SavedView(name, ds, (LensTab)tab, (ChartKind)chart, D(parts[4]), colCol.Length == 0 ? null : colCol,
                    D(parts[6]), (MeasureAggregate)agg, (DateGrain)rg, (DateGrain)cg, filters, trend));
                if (list.Count >= 12) break;
            }
        }
        catch
        {
            return new List<SavedView>();
        }
        return list;
    }

    static string E(string s) => Uri.EscapeDataString(s ?? string.Empty);

    static string D(string s)
    {
        try
        {
            return Uri.UnescapeDataString(s ?? string.Empty);
        }
        catch
        {
            return string.Empty;
        }
    }
}
