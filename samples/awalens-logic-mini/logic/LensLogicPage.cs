using System;
using System.Collections.Generic;
using System.Globalization;
using AwaLens.Core;

namespace AwaLensLogic;

/// <summary>Column profile card view (plain data for WXML).</summary>
public sealed class ColumnCard
{
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Stats { get; init; } = "";
    public string Range { get; init; } = "";
    public string Top { get; init; } = "";
    public string Flags { get; init; } = "";
    public List<double> Histogram { get; init; } = new List<double>();
}

/// <summary>Insight card view (plain data for WXML).</summary>
public sealed class InsightCard
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Tone { get; init; } = "";
    public string ToneLabel { get; init; } = "";
    public string Icon { get; init; } = "";
}

public sealed class PivotRowView
{
    public string Key { get; init; } = "";
    public List<string> Cells { get; init; } = new List<string>();
    public string Total { get; init; } = "";
}

/// <summary>Formatted pivot matrix view built from the real QueryImpl.Pivot result.</summary>
public sealed class PivotView
{
    public string Title { get; init; } = "";
    public List<string> RowKeys { get; init; } = new List<string>();
    public List<string> ColumnKeys { get; init; } = new List<string>();
    public List<PivotRowView> Rows { get; init; } = new List<PivotRowView>();
    public List<string> ColumnTotals { get; init; } = new List<string>();
    public string GrandTotal { get; init; } = "";
    public string Footer { get; init; } = "";
}

/// <summary>Time-series query + math view built from TimeSeriesImpl / TimeSeriesMathImpl.</summary>
public sealed class TrendView
{
    public string Title { get; init; } = "";
    public string Grain { get; init; } = "";
    public List<string> Labels { get; init; } = new List<string>();
    public List<string> SeriesStats { get; init; } = new List<string>();
    public List<string> NormalizedFirst { get; init; } = new List<string>();
    public string Similarity { get; init; } = "";
    public string PeriodSummary { get; init; } = "";
}

public sealed class ChartSeriesView
{
    public string Name { get; init; } = "";
    public string Color { get; init; } = "";
    public List<double> Values { get; init; } = new List<double>();
}

/// <summary>Plain chart payload consumed by &lt;Chart&gt; (same shape as chart-mini).</summary>
public sealed class ChartPayload
{
    public string Kind { get; init; } = "bar";
    public List<string> Categories { get; init; } = new List<string>();
    public List<ChartSeriesView> Series { get; init; } = new List<ChartSeriesView>();
    public List<string> Labels { get; init; } = new List<string>();
    public List<double> Values { get; init; } = new List<double>();
    public bool ShowLegend { get; init; } = true;
}

/// <summary>
/// Page controller for the "real AwaLens.Core logic" sample.
/// Every data path below calls into unmodified upstream AwaLens.Core sources (CSV parsing,
/// dataset building, profiling, insights, filtering, pivoting, exports, time-series + math).
/// </summary>
public sealed class LensLogicPage
{
    private readonly LensDataset _orders;
    private readonly LensDataset _saas;

    private string _activeId = LensCatalog.OrdersId;
    private string _region = "";
    private MeasureAggregate _aggregate = MeasureAggregate.Sum;
    private string _lastAction = "已加载 AwaLens.Core 示例数据（orders + saas）";

    private readonly string _importSummary;
    private readonly string _importError;

    public LensLogicPage()
    {
        _orders = LensCatalog.LoadSample(LensCatalog.OrdersId);
        _saas = LensCatalog.LoadSample(LensCatalog.SaasId);

        // Real LensCsv.Parse path (quoted field, missing numeric cell, mixed text/number).
        LensDataset imported = LensCsv.Parse(
            "名称,数量,金额\n\"Alpha, Inc.\",12,1234.5\nBeta,3,99.25\nGamma,,45\n",
            "导入测试",
            "粘贴文本");
        _importSummary = $"{imported.Info.Name} · {imported.RowCount} 行 × {imported.ColumnCount} 列"
            + $" · 列类型 {LensText.KindLabel(imported.Kinds[0])}/{LensText.KindLabel(imported.Kinds[1])}/{LensText.KindLabel(imported.Kinds[2])}"
            + $" · 质量 {imported.QualityScore} 分 · 缺失 {imported.Profiles[1].MissingCount}";

        // Real CsvImportException subclass (thrown by CsvParser/CsvImportImpl on empty input).
        try
        {
            LensCsv.Parse("   ", "空数据");
            _importError = "(expected failure)";
        }
        catch (CsvImportException ex)
        {
            _importError = ex.Message;
        }
    }

    private LensDataset Active => _activeId == LensCatalog.SaasId ? _saas : _orders;

    // ------------------------------------------------------------------
    // Basic view properties
    // ------------------------------------------------------------------

    public string ActiveSample => _activeId;
    public string SampleTitle => Active.Info.Name;
    public string SampleSubtitle => Active.Info.Subtitle;
    public string SampleDescription => Active.Info.Description;
    public string SampleBadge => Active.Info.Badge;
    public int RowCount => Active.RowCount;
    public int ColumnCount => Active.ColumnCount;
    public int QualityScore => Active.QualityScore;
    public string QualityLabel => Active.QualityLabel;
    public int DuplicateRows => Active.DuplicateRowCount;
    public int ParseWarnings => Active.ParseWarnings;
    public long ApproxBytes => Active.ApproxBytes;

    public string RowSummary =>
        $"{RowCount} 行 × {ColumnCount} 列 · 质量 {QualityScore} 分（{QualityLabel}） · 重复 {DuplicateRows} 行 · 解析修复 {ParseWarnings} 处";

    public string ActiveRegion => _region.Length == 0 ? "全部" : _region;
    public string ActiveAggregate => _aggregate.ToString();
    public string ActiveAggregateLabel => LensText.AggregateLabel(_aggregate);
    public string LastAction => _lastAction;

    public string ImportSummary => _importSummary;
    public string ImportError => _importError;

    public string TextSamples
    {
        get
        {
            IReadOnlyList<FilterOperator> ops = LensText.OperatorsFor(ColumnKind.Text);
            IReadOnlyList<MeasureAggregate> aggs = LensText.AggregatesFor(ColumnKind.Integer);
            return "Number=" + LensText.Number(1234567.89)
                + " | Compact=" + LensText.Compact(128500)
                + " | Percent=" + LensText.Percent(0.1234)
                + " | " + LensText.KindLabel(ColumnKind.Decimal)
                + "/" + LensText.AggregateLabel(MeasureAggregate.Average)
                + "/" + LensText.OperatorLabel(FilterOperator.GreaterOrEqual)
                + "/" + LensText.GrainLabel(DateGrain.Week)
                + " | ops=" + ops.Count + " aggs=" + aggs.Count;
        }
    }

    public List<ColumnCard> ColumnCards
    {
        get
        {
            var list = new List<ColumnCard>();
            LensDataset data = Active;
            for (int c = 0; c < data.Columns.Count; c++)
            {
                ColumnProfile p = data.Profiles[c];
                var top = new List<string>();
                for (int k = 0; k < p.TopValues.Count && k < 4; k++)
                {
                    top.Add(p.TopValues[k].Value + " " + p.TopValues[k].Count);
                }
                var hist = new List<double>();
                for (int b = 0; b < p.Histogram.Count; b++) hist.Add(p.Histogram[b]);
                var flags = new List<string>();
                for (int f = 0; f < p.Flags.Count; f++) flags.Add(p.Flags[f]);
                list.Add(new ColumnCard
                {
                    Name = p.Name,
                    Kind = LensText.KindLabel(p.Kind),
                    Stats = p.StatsText ?? "",
                    Range = p.RangeText ?? "",
                    Top = string.Join(" · ", top),
                    Flags = string.Join(" / ", flags),
                    Histogram = hist,
                });
            }
            return list;
        }
    }

    public List<InsightCard> InsightCards
    {
        get
        {
            var list = new List<InsightCard>();
            IReadOnlyList<Insight> insights = Active.Insights;
            for (int i = 0; i < insights.Count; i++)
            {
                Insight ins = insights[i];
                string tone = ins.Tone.ToString();
                list.Add(new InsightCard
                {
                    Id = ins.Id,
                    Title = ins.Title,
                    Detail = ins.Detail,
                    Tone = tone,
                    ToneLabel = tone == "Warning" ? "警示" : tone == "Positive" ? "积极" : "中性",
                    Icon = ins.Icon,
                });
            }
            return list;
        }
    }

    public List<string> RegionOptions
    {
        get
        {
            var list = new List<string>();
            LensDataset data = Active;
            string col = RegionColumn();
            int idx = data.ColumnIndex(col);
            if (idx >= 0)
            {
                ColumnProfile p = data.Profiles[idx];
                for (int i = 0; i < p.TopValues.Count; i++) list.Add(p.TopValues[i].Value);
            }
            return list;
        }
    }

    public List<string> Suggestions
    {
        get
        {
            var list = new List<string>();
            IReadOnlyList<string> rows = LensQuery.SuggestRowColumns(Active);
            IReadOnlyList<string> measures = LensQuery.SuggestMeasureColumns(Active);
            var rowNames = new List<string>();
            for (int i = 0; i < rows.Count; i++) rowNames.Add(rows[i]);
            var measureNames = new List<string>();
            for (int i = 0; i < measures.Count; i++) measureNames.Add(measures[i]);
            list.Add("行维度: " + string.Join(", ", rowNames));
            list.Add("度量: " + string.Join(", ", measureNames));
            IReadOnlyList<int> filtered = LensQuery.FilterRows(Active, BuildFilters());
            list.Add("筛选命中: " + filtered.Count + " / " + Active.RowCount + " 行");
            return list;
        }
    }

    // ------------------------------------------------------------------
    // Pivot + exports (QueryImpl)
    // ------------------------------------------------------------------

    public PivotView Pivot => BuildPivotView();

    public string PivotCsv => LensQuery.PivotToCsv(LensQuery.Pivot(Active, BuildFilters(), BuildConfig()));

    public string PivotJson => LensQuery.PivotToJson(LensQuery.Pivot(Active, BuildFilters(), BuildConfig()));

    public string ExportPreview => LensQuery.ExportRowsCsv(Active, BuildFilters(), 3);

    public ChartPayload PivotChart
    {
        get
        {
            PivotResult p = LensQuery.Pivot(Active, BuildFilters(), BuildConfig());
            var categories = new List<string>();
            var values = new List<double>();
            for (int r = 0; r < p.RowKeys.Count; r++)
            {
                categories.Add(p.RowKeys[r]);
                values.Add(Math.Round(p.RowTotals[r], 2));
            }
            var series = new List<ChartSeriesView>();
            series.Add(new ChartSeriesView
            {
                Name = LensText.AggregateLabel(_aggregate) + "(" + p.Config.MeasureColumn + ")",
                Color = "#d97706",
                Values = values,
            });
            return new ChartPayload
            {
                Kind = "bar",
                Categories = categories,
                Series = series,
                ShowLegend = false,
            };
        }
    }

    public ChartPayload ColumnChart
    {
        get
        {
            PivotResult p = LensQuery.Pivot(Active, BuildFilters(), BuildConfig());
            var labels = new List<string>();
            var values = new List<double>();
            for (int c = 0; c < p.ColumnKeys.Count; c++)
            {
                labels.Add(p.ColumnKeys[c].Length == 0 ? p.Config.MeasureColumn : p.ColumnKeys[c]);
                values.Add(Math.Round(p.ColumnTotals[c], 2));
            }
            return new ChartPayload
            {
                Kind = "pie",
                Labels = labels,
                Values = values,
                ShowLegend = true,
            };
        }
    }

    // ------------------------------------------------------------------
    // Time series + math (TimeSeriesImpl / TimeSeriesMathImpl)
    // ------------------------------------------------------------------

    public TrendView Trend => BuildTrendView();

    public ChartPayload TrendChart
    {
        get
        {
            TrendBuild build = BuildTrend();
            var series = new List<ChartSeriesView>();
            if (build.Result != null)
            {
                TimeSeriesResult result = build.Result;
                string[] colors = ["#d97706", "#0f766e"];
                for (int i = 0; i < result.Lines.Count; i++)
                {
                    TimeSeriesLine line = result.Lines[i];
                    var vals = new List<double>();
                    for (int b = 0; b < line.Values.Count; b++)
                    {
                        double? v = line.Values[b];
                        vals.Add(v.HasValue ? Math.Round(v.Value, 2) : 0d);
                    }
                    series.Add(new ChartSeriesView
                    {
                        Name = line.Column,
                        Color = colors[i % colors.Length],
                        Values = vals,
                    });
                }
                var cats = new List<string>();
                for (int b = 0; b < result.Labels.Count; b++) cats.Add(result.Labels[b]);
                return new ChartPayload
                {
                    Kind = "line",
                    Categories = cats,
                    Series = series,
                    ShowLegend = true,
                };
            }
            return new ChartPayload { Kind = "line" };
        }
    }

    // ------------------------------------------------------------------
    // Event handlers
    // ------------------------------------------------------------------

    public void ShowOrders()
    {
        _activeId = LensCatalog.OrdersId;
        _region = "";
        _aggregate = MeasureAggregate.Sum;
        _lastAction = "切换到 orders（电商订单）示例";
    }

    public void ShowSaas()
    {
        _activeId = LensCatalog.SaasId;
        _region = "";
        _aggregate = MeasureAggregate.Sum;
        _lastAction = "切换到 saas（SaaS 订阅）示例";
    }

    public void SelectRegion(string region)
    {
        _region = region ?? "";
        _lastAction = _region.Length == 0 ? "清除区域筛选" : "按区域筛选：" + _region;
    }

    public void ClearFilter()
    {
        _region = "";
        _lastAction = "清除区域筛选";
    }

    public void NextAggregate()
    {
        if (_aggregate == MeasureAggregate.Sum) _aggregate = MeasureAggregate.Average;
        else if (_aggregate == MeasureAggregate.Average) _aggregate = MeasureAggregate.Count;
        else if (_aggregate == MeasureAggregate.Count) _aggregate = MeasureAggregate.Min;
        else if (_aggregate == MeasureAggregate.Min) _aggregate = MeasureAggregate.Max;
        else _aggregate = MeasureAggregate.Sum;
        _lastAction = "切换聚合方式：" + LensText.AggregateLabel(_aggregate);
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private string RegionColumn() => _activeId == LensCatalog.OrdersId ? "区域" : "地区";

    private string MeasureColumn() => _activeId == LensCatalog.OrdersId ? "销售额" : "MRR";

    private List<FilterCondition> BuildFilters()
    {
        var list = new List<FilterCondition>();
        if (_region.Length > 0)
        {
            list.Add(new FilterCondition(RegionColumn(), FilterOperator.Equals, _region));
        }
        return list;
    }

    private PivotConfig BuildConfig()
    {
        if (_activeId == LensCatalog.OrdersId)
        {
            return new PivotConfig("区域", "品类", "销售额", _aggregate);
        }
        return new PivotConfig("地区", "套餐", "MRR", _aggregate);
    }

    private PivotView BuildPivotView()
    {
        PivotConfig cfg = BuildConfig();
        PivotResult p = LensQuery.Pivot(Active, BuildFilters(), cfg);
        var rows = new List<PivotRowView>();
        for (int r = 0; r < p.RowKeys.Count; r++)
        {
            var cells = new List<string>();
            IReadOnlyList<double?> rowValues = p.Values[r];
            for (int c = 0; c < p.ColumnKeys.Count; c++)
            {
                double? v = rowValues[c];
                cells.Add(v.HasValue ? LensText.Number(v.Value) : "—");
            }
            rows.Add(new PivotRowView
            {
                Key = p.RowKeys[r],
                Cells = cells,
                Total = LensText.Number(p.RowTotals[r]),
            });
        }
        var colTotals = new List<string>();
        for (int c = 0; c < p.ColumnTotals.Count; c++) colTotals.Add(LensText.Number(p.ColumnTotals[c]));
        var colKeys = new List<string>();
        for (int c = 0; c < p.ColumnKeys.Count; c++)
        {
            colKeys.Add(p.ColumnKeys[c].Length == 0 ? cfg.MeasureColumn : p.ColumnKeys[c]);
        }
        var rowKeys = new List<string>();
        for (int r = 0; r < p.RowKeys.Count; r++) rowKeys.Add(p.RowKeys[r]);

        string title = cfg.RowColumn + " × " + (cfg.ColumnColumn ?? "") + " · "
            + LensText.AggregateLabel(_aggregate) + "(" + cfg.MeasureColumn + ")";
        string footer = "筛选 " + p.FilteredRowCount + " 行 · 分组 " + p.GroupCount
            + " · 截断 行 " + p.TruncatedRows + " / 列 " + p.TruncatedColumns
            + " · 最大格 " + LensText.Number(p.MaxCell);

        return new PivotView
        {
            Title = title,
            RowKeys = rowKeys,
            ColumnKeys = colKeys,
            Rows = rows,
            ColumnTotals = colTotals,
            GrandTotal = LensText.Number(p.GrandTotal),
            Footer = footer,
        };
    }

    private TrendBuild BuildTrend()
    {
        LensDataset data = Active;
        bool isOrders = _activeId == LensCatalog.OrdersId;
        string timeCol = isOrders ? "下单日期" : "月份";
        var valueCols = new List<string>();
        if (isOrders)
        {
            valueCols.Add("销售额");
            valueCols.Add("数量");
        }
        else
        {
            valueCols.Add("MRR");
            valueCols.Add("新增客户");
        }

        TimeSeriesSource? source;
        string? error;
        bool ok = TimeSeriesSource.TryBuild(data, timeCol, valueCols, BuildFilters(), out source, out error);
        if (!ok || source == null)
        {
            return new TrendBuild { Error = error ?? "unknown error" };
        }

        DateTime start = isOrders ? new DateTime(2025, 6, 1) : new DateTime(2025, 1, 1);
        DateTime end = isOrders ? new DateTime(2025, 6, 13) : new DateTime(2025, 6, 30);
        TimeGrain grain = isOrders ? TimeGrain.Day : TimeGrain.Auto;
        var cfg = new TimeSeriesConfig(timeCol, valueCols, grain, MeasureAggregate.Sum);
        TimeSeriesResult result = source.Query(start, end, cfg);
        string periodSummary = BuildPeriodSummary(source, isOrders);
        return new TrendBuild { Result = result, Source = source, PeriodSummary = periodSummary };
    }

    private string BuildPeriodSummary(TimeSeriesSource source, bool isOrders)
    {
        string valueCol = MeasureColumn();
        var periods = new List<PeriodText>();
        if (isOrders)
        {
            periods.Add(new PeriodText("5月", "2025-05-01", "2025-05-31"));
            periods.Add(new PeriodText("6月", "2025-06-01", "2025-06-13"));
        }
        else
        {
            periods.Add(new PeriodText("Q1", "2025-01-01", "2025-03-31"));
            periods.Add(new PeriodText("Q2", "2025-04-01", "2025-06-30"));
        }
        TimeGrain grain = isOrders ? TimeGrain.Day : TimeGrain.Month;
        var cfg = new TimeSeriesConfig(isOrders ? "下单日期" : "月份", new List<string> { valueCol }, grain, MeasureAggregate.Sum);
        PeriodComparisonResult cmp = source.ComparePeriods(valueCol, periods, PeriodAlignMode.Relative, cfg);
        var labelList = new List<string>();
        for (int i = 0; i < cmp.Labels.Count; i++) labelList.Add(cmp.Labels[i]);
        string text = "对齐 " + cmp.Align.ToString() + " · 粒度 " + cmp.Grain.ToString()
            + "（请求 " + cmp.RequestedGrain.ToString() + "）· " + labelList.Count + " 桶";
        for (int i = 0; i < cmp.Lines.Count; i++)
        {
            PeriodLine line = cmp.Lines[i];
            text += " | " + line.Label + ": 行 " + line.RowCount
                + " · avg " + (line.Average.HasValue ? LensText.Number(line.Average.Value) : "—")
                + " · max " + (line.Max.HasValue ? LensText.Number(line.Max.Value) : "—");
        }
        for (int i = 0; i < cmp.Warnings.Count; i++) text += " | warn: " + cmp.Warnings[i];
        return text;
    }

    private TrendView BuildTrendView()
    {
        TrendBuild build = BuildTrend();
        if (build.Result == null || build.Source == null)
        {
            return new TrendView { Title = "趋势不可用: " + build.Error };
        }
        TimeSeriesResult result = build.Result;
        var labels = new List<string>();
        for (int i = 0; i < result.Labels.Count; i++) labels.Add(result.Labels[i]);

        var stats = new List<string>();
        for (int i = 0; i < result.Lines.Count; i++)
        {
            TimeSeriesLine line = result.Lines[i];
            stats.Add(line.Column + ": min " + (line.Min.HasValue ? LensText.Number(line.Min.Value) : "—")
                + " · max " + (line.Max.HasValue ? LensText.Number(line.Max.Value) : "—")
                + " · avg " + (line.Average.HasValue ? LensText.Number(line.Average.Value) : "—"));
        }

        var normalized = new List<string>();
        if (result.Lines.Count > 0)
        {
            double[] norm = TimeSeriesMath.Normalize(result.Lines[0].Values, SeriesNormalize.MinMax);
            for (int i = 0; i < norm.Length; i++)
            {
                normalized.Add(double.IsNaN(norm[i]) ? "—" : norm[i].ToString("0.#", CultureInfo.InvariantCulture));
            }
        }

        string similarity = "样本不足";
        if (result.Lines.Count >= 2)
        {
            TimeSeriesLine a = result.Lines[0];
            TimeSeriesLine b = result.Lines[1];
            int samples;
            double? r = TimeSeriesMath.Pearson(a.Values, b.Values, out samples);
            int overlapSamples;
            double overlap = TimeSeriesMath.Overlap(a.Values, b.Values, out overlapSamples);
            string rText = r.HasValue ? r.Value.ToString("0.###", CultureInfo.InvariantCulture) : "null";
            similarity = a.Column + " × " + b.Column + ": r=" + rText + " (n=" + samples + ")"
                + " · overlap=" + overlap.ToString("0.###", CultureInfo.InvariantCulture) + " (n=" + overlapSamples + ")";
            var pairs = new List<(string Label, IReadOnlyList<double?> Values)>();
            pairs.Add((a.Column, a.Values));
            pairs.Add((b.Column, b.Values));
            IReadOnlyList<SimilarityEntry> entries = TimeSeriesMath.Compare(pairs);
            if (entries.Count > 0)
            {
                SimilarityEntry e = entries[0];
                similarity += " · Compare " + e.LabelA + "/" + e.LabelB + " overlap="
                    + e.Overlap.ToString("0.###", CultureInfo.InvariantCulture);
            }
        }

        string grainText = result.Grain.ToString() + "（请求 " + result.RequestedGrain.ToString()
            + "，粗化 " + (result.Coarsened ? "是" : "否") + "）";
        string title = result.TimeColumn + " · 有效 " + result.ValidRows + " / 筛选 " + result.FilteredRows + " 行"
            + " · " + result.MinTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            + " ~ " + result.MaxTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        return new TrendView
        {
            Title = title,
            Grain = grainText,
            Labels = labels,
            SeriesStats = stats,
            NormalizedFirst = normalized,
            Similarity = similarity,
            PeriodSummary = build.PeriodSummary,
        };
    }

    private sealed class TrendBuild
    {
        public TimeSeriesResult? Result { get; init; }
        public TimeSeriesSource? Source { get; init; }
        public string PeriodSummary { get; init; } = "";
        public string Error { get; init; } = "";
    }
}
