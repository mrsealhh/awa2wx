using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AwaLens.Core;

internal static class QueryImpl
{
    private const int MaxPivotColumns = 24;

    private static readonly string[] MeasurePreferred =
    [
        "销售额", "MRR", "金额", "收入", "营收", "利润", "数量", "单价", "最高温", "最低温",
        "工单数", "新增客户", "流失客户", "首响分钟", "降水", "湿度", "NPS", "评分", "总值", "总额",
    ];

    private static readonly string[] RowPreferred =
    [
        "区域", "城市", "品类", "套餐", "地区", "天气", "渠道", "类别", "分类", "行业", "部门", "状态", "等级",
    ];

    // ---------------------------------------------------------------------
    // 过滤
    // ---------------------------------------------------------------------

    private enum FilterMode
    {
        AlwaysFalse,
        BlankEquals,   // Equals 空值：单元格为空
        BlankNotEquals,// NotEquals 空值：单元格非空
        Number,
        Date,
        Bool,
        Text,
    }

    private sealed class PreparedFilter
    {
        public int ColumnIndex;
        public ColumnKind Kind;
        public FilterOperator Operator;
        public FilterMode Mode;
        public string Value = "";
        public double NumberValue;
        public DateTime DateValue;
        public bool BoolValue;
    }

    public static IReadOnlyList<int> FilterRows(LensDataset data, IReadOnlyList<FilterCondition>? filters)
    {
        int n = data.RowCount;
        var all = new int[n];
        for (int i = 0; i < n; i++) all[i] = i;
        if (filters is null || filters.Count == 0) return all;

        var prepared = new List<PreparedFilter>(filters.Count);
        for (int i = 0; i < filters.Count; i++)
        {
            FilterCondition? f = filters[i];
            if (f is null) continue;
            if (string.IsNullOrEmpty(f.Column)) continue;
            int ci = data.ColumnIndex(f.Column);
            if (ci < 0) continue; // 未知列：忽略该条件
            PreparedFilter p = Prepare(data, ci, f.Operator, f.Value ?? "");
            if (p.Mode == FilterMode.AlwaysFalse) return [];
            prepared.Add(p);
        }
        if (prepared.Count == 0) return all;

        var result = new List<int>();
        for (int r = 0; r < n; r++)
        {
            bool ok = true;
            for (int k = 0; k < prepared.Count; k++)
            {
                if (!Matches(prepared[k], data, r))
                {
                    ok = false;
                    break;
                }
            }
            if (ok) result.Add(r);
        }
        return result;
    }

    private static PreparedFilter Prepare(LensDataset data, int ci, FilterOperator op, string value)
    {
        var p = new PreparedFilter
        {
            ColumnIndex = ci,
            Kind = data.Kinds[ci],
            Operator = op,
            Value = value,
        };

        if (op == FilterOperator.Contains)
        {
            // 任何列上的 Contains 都按原始文本做不区分大小写的子串匹配。
            p.Mode = FilterMode.Text;
            return p;
        }

        bool isNumeric = p.Kind == ColumnKind.Integer || p.Kind == ColumnKind.Decimal;
        string trimmed = value.Trim();

        if (op == FilterOperator.Equals || op == FilterOperator.NotEquals)
        {
            if (trimmed.Length == 0)
            {
                p.Mode = op == FilterOperator.Equals ? FilterMode.BlankEquals : FilterMode.BlankNotEquals;
                return p;
            }
            if (isNumeric)
            {
                if (!CellParsers.TryParseNumber(trimmed, out double num))
                {
                    p.Mode = FilterMode.AlwaysFalse;
                    return p;
                }
                p.NumberValue = num;
                p.Mode = FilterMode.Number;
                return p;
            }
            if (p.Kind == ColumnKind.Date)
            {
                if (!CellParsers.TryParseDate(trimmed, out DateTime d))
                {
                    p.Mode = FilterMode.AlwaysFalse;
                    return p;
                }
                p.DateValue = d;
                p.Mode = FilterMode.Date;
                return p;
            }
            p.Value = trimmed;
            p.Mode = FilterMode.Text;
            return p;
        }

        // 比较运算符：GreaterThan / GreaterOrEqual / LessThan / LessOrEqual
        if (isNumeric)
        {
            if (!CellParsers.TryParseNumber(trimmed, out double num))
            {
                p.Mode = FilterMode.AlwaysFalse;
                return p;
            }
            p.NumberValue = num;
            p.Mode = FilterMode.Number;
            return p;
        }
        if (p.Kind == ColumnKind.Date)
        {
            if (!CellParsers.TryParseDate(trimmed, out DateTime d))
            {
                p.Mode = FilterMode.AlwaysFalse;
                return p;
            }
            p.DateValue = d;
            p.Mode = FilterMode.Date;
            return p;
        }
        if (p.Kind == ColumnKind.Boolean)
        {
            if (!CellParsers.TryParseBoolFilter(trimmed, out bool b))
            {
                p.Mode = FilterMode.AlwaysFalse;
                return p;
            }
            p.BoolValue = b;
            p.Mode = FilterMode.Bool;
            return p;
        }
        p.Value = trimmed;
        p.Mode = FilterMode.Text;
        return p;
    }

    private static bool Matches(PreparedFilter p, LensDataset data, int row)
    {
        string raw = data.GetRaw(row, p.ColumnIndex);
        switch (p.Mode)
        {
            case FilterMode.AlwaysFalse:
                return false;
            case FilterMode.BlankEquals:
                return string.IsNullOrWhiteSpace(raw);
            case FilterMode.BlankNotEquals:
                return !string.IsNullOrWhiteSpace(raw);
            case FilterMode.Number:
            {
                bool blank = string.IsNullOrWhiteSpace(raw);
                if (p.Operator == FilterOperator.NotEquals)
                {
                    if (blank) return false;
                    if (!CellParsers.TryParseNumber(raw, out double cv)) return true; // 非空但不匹配类型
                    return cv != p.NumberValue;
                }
                if (!CellParsers.TryParseNumber(raw, out double v)) return false;
                return p.Operator switch
                {
                    FilterOperator.Equals => v == p.NumberValue,
                    FilterOperator.GreaterThan => v > p.NumberValue,
                    FilterOperator.GreaterOrEqual => v >= p.NumberValue,
                    FilterOperator.LessThan => v < p.NumberValue,
                    FilterOperator.LessOrEqual => v <= p.NumberValue,
                    _ => false,
                };
            }
            case FilterMode.Date:
            {
                bool blank = string.IsNullOrWhiteSpace(raw);
                if (p.Operator == FilterOperator.NotEquals)
                {
                    if (blank) return false;
                    if (!CellParsers.TryParseDate(raw, out DateTime cv)) return true;
                    return cv != p.DateValue;
                }
                if (!CellParsers.TryParseDate(raw, out DateTime v)) return false;
                return p.Operator switch
                {
                    FilterOperator.Equals => v == p.DateValue,
                    FilterOperator.GreaterThan => v > p.DateValue,
                    FilterOperator.GreaterOrEqual => v >= p.DateValue,
                    FilterOperator.LessThan => v < p.DateValue,
                    FilterOperator.LessOrEqual => v <= p.DateValue,
                    _ => false,
                };
            }
            case FilterMode.Bool:
            {
                if (!CellParsers.TryParseBoolFilter(raw, out bool v)) return false;
                int cmp = v.CompareTo(p.BoolValue); // false < true
                return p.Operator switch
                {
                    FilterOperator.Equals => v == p.BoolValue,
                    FilterOperator.NotEquals => v != p.BoolValue,
                    FilterOperator.GreaterThan => cmp > 0,
                    FilterOperator.GreaterOrEqual => cmp >= 0,
                    FilterOperator.LessThan => cmp < 0,
                    FilterOperator.LessOrEqual => cmp <= 0,
                    _ => false,
                };
            }
            case FilterMode.Text:
            {
                if (p.Operator == FilterOperator.Contains)
                {
                    if (string.IsNullOrEmpty(p.Value)) return true;
                    return raw.Contains(p.Value, StringComparison.OrdinalIgnoreCase);
                }
                bool blank = string.IsNullOrWhiteSpace(raw);
                int cmp = string.Compare(raw.Trim(), p.Value, StringComparison.OrdinalIgnoreCase);
                return p.Operator switch
                {
                    FilterOperator.Equals => !blank || p.Value.Length == 0 ? cmp == 0 : false,
                    FilterOperator.NotEquals => !blank && cmp != 0,
                    FilterOperator.GreaterThan => !blank && cmp > 0,
                    FilterOperator.GreaterOrEqual => !blank && cmp >= 0,
                    FilterOperator.LessThan => !blank && cmp < 0,
                    FilterOperator.LessOrEqual => !blank && cmp <= 0,
                    _ => false,
                };
            }
            default:
                return false;
        }
    }

    // ---------------------------------------------------------------------
    // 透视
    // ---------------------------------------------------------------------

    private sealed class Agg
    {
        public int Count;
        public double Sum;
        public double Min = double.PositiveInfinity;
        public double Max = double.NegativeInfinity;

        public void Add(double v)
        {
            Count++;
            Sum += v;
            if (v < Min) Min = v;
            if (v > Max) Max = v;
        }

        public void AddRow() => Count++;

        public double? Value(MeasureAggregate aggregate, bool countMode)
        {
            if (Count == 0) return null;
            if (countMode) return Count;
            return aggregate switch
            {
                MeasureAggregate.Sum => Sum,
                MeasureAggregate.Average => Sum / Count,
                MeasureAggregate.Min => Min,
                MeasureAggregate.Max => Max,
                MeasureAggregate.Count => Count,
                _ => Sum,
            };
        }
    }

    public static PivotResult Pivot(LensDataset data, IReadOnlyList<FilterCondition>? filters, PivotConfig config)
    {
        if (data is null || config is null) throw new ArgumentException("无效的透视配置");
        if (string.IsNullOrEmpty(config.RowColumn) || string.IsNullOrEmpty(config.MeasureColumn)) throw new ArgumentException("无效的透视配置");

        int rowIdx = data.ColumnIndex(config.RowColumn);
        if (rowIdx < 0) throw new ArgumentException($"无效的透视配置：未找到行维度列“{config.RowColumn}”");
        int measureIdx = data.ColumnIndex(config.MeasureColumn);
        if (measureIdx < 0) throw new ArgumentException($"无效的透视配置：未找到度量列“{config.MeasureColumn}”");
        int colIdx = -1;
        if (!string.IsNullOrEmpty(config.ColumnColumn))
        {
            colIdx = data.ColumnIndex(config.ColumnColumn);
            if (colIdx < 0) throw new ArgumentException($"无效的透视配置：未找到列维度列“{config.ColumnColumn}”");
        }

        ColumnKind rowKind = data.Kinds[rowIdx];
        ColumnKind measureKind = data.Kinds[measureIdx];
        ColumnKind colKind = colIdx >= 0 ? data.Kinds[colIdx] : ColumnKind.Text;

        bool measureIsNumeric = measureKind == ColumnKind.Integer || measureKind == ColumnKind.Decimal;
        bool countMode = config.Aggregate == MeasureAggregate.Count || !measureIsNumeric;
        MeasureAggregate aggregate = countMode ? MeasureAggregate.Count : config.Aggregate;

        bool rowIsDate = rowKind == ColumnKind.Date;
        bool colIsDate = colIdx >= 0 && colKind == ColumnKind.Date;
        DateGrain rowGrain = rowIsDate ? (config.RowGrain == DateGrain.None ? DateGrain.Month : config.RowGrain) : DateGrain.None;
        DateGrain colGrain = colIsDate ? (config.ColumnGrain == DateGrain.None ? DateGrain.Month : config.ColumnGrain) : DateGrain.None;

        var rowKeyCache = new Dictionary<string, string>(StringComparer.Ordinal);
        var colKeyCache = new Dictionary<string, string>(StringComparer.Ordinal);

        var rowAgg = new Dictionary<string, Agg>(StringComparer.Ordinal);
        var colAgg = new Dictionary<string, Agg>(StringComparer.Ordinal);
        var cellAgg = new Dictionary<string, Dictionary<string, Agg>>(StringComparer.Ordinal);
        var grand = new Agg();

        IReadOnlyList<int> indices = FilterRows(data, filters);
        for (int k = 0; k < indices.Count; k++)
        {
            int r = indices[k];
            string rk = KeyFor(data.GetRaw(r, rowIdx), rowKind, rowGrain, rowKeyCache);
            string ck = colIdx < 0 ? "" : KeyFor(data.GetRaw(r, colIdx), colKind, colGrain, colKeyCache);

            Apply(GetOrAdd(rowAgg, rk), data, r, measureIdx, measureKind, countMode);
            Apply(GetOrAdd(colAgg, ck), data, r, measureIdx, measureKind, countMode);
            var rowCells = GetOrAddRow(cellAgg, rk);
            Apply(GetOrAdd(rowCells, ck), data, r, measureIdx, measureKind, countMode);
            Apply(grand, data, r, measureIdx, measureKind, countMode);
        }

        int topN = Math.Clamp(config.TopN, 1, 50);
        int groupCount = rowAgg.Count;

        var allRowKeys = new List<string>(rowAgg.Keys);
        allRowKeys.Sort((a, b) => CompareAggDesc(rowAgg[a].Value(aggregate, countMode), rowAgg[b].Value(aggregate, countMode), a, b));
        var selectedRowKeys = new List<string>(Math.Min(topN, allRowKeys.Count));
        for (int i = 0; i < allRowKeys.Count && i < topN; i++) selectedRowKeys.Add(allRowKeys[i]);
        if (rowIsDate) selectedRowKeys.Sort(StringComparer.Ordinal);

        var columnKeys = new List<string>();
        int truncatedColumns = 0;
        if (colIdx < 0)
        {
            columnKeys.Add("");
        }
        else
        {
            var allColKeys = new List<string>(colAgg.Keys);
            if (colIsDate) allColKeys.Sort(StringComparer.Ordinal);
            else allColKeys.Sort((a, b) => CompareAggDesc(colAgg[a].Value(aggregate, countMode), colAgg[b].Value(aggregate, countMode), a, b));
            if (allColKeys.Count > MaxPivotColumns)
            {
                columnKeys.AddRange(allColKeys.GetRange(0, MaxPivotColumns));
                truncatedColumns = allColKeys.Count - MaxPivotColumns;
            }
            else
            {
                columnKeys.AddRange(allColKeys);
            }
        }

        var values = new List<IReadOnlyList<double?>>(selectedRowKeys.Count);
        var rowTotals = new List<double>(selectedRowKeys.Count);
        double maxCell = 0;
        for (int ri = 0; ri < selectedRowKeys.Count; ri++)
        {
            string rk = selectedRowKeys[ri];
            var rowVals = new double?[columnKeys.Count];
            cellAgg.TryGetValue(rk, out Dictionary<string, Agg>? rowCells);
            for (int ci = 0; ci < columnKeys.Count; ci++)
            {
                Agg? cell = null;
                if (rowCells is not null) rowCells.TryGetValue(columnKeys[ci], out cell);
                double? v = cell is null ? null : cell.Value(aggregate, countMode);
                rowVals[ci] = v;
                if (v.HasValue && v.Value > maxCell) maxCell = v.Value;
            }
            values.Add(rowVals);
            rowTotals.Add(rowAgg[rk].Value(aggregate, countMode) ?? 0d);
        }

        var columnTotals = new List<double>(columnKeys.Count);
        for (int ci = 0; ci < columnKeys.Count; ci++)
        {
            if (colIdx < 0)
            {
                columnTotals.Add(grand.Value(aggregate, countMode) ?? 0d);
            }
            else
            {
                columnTotals.Add(colAgg.TryGetValue(columnKeys[ci], out Agg? ca) ? ca.Value(aggregate, countMode) ?? 0d : 0d);
            }
        }

        return new PivotResult
        {
            Config = config,
            RowKeys = selectedRowKeys,
            ColumnKeys = columnKeys,
            HasColumnSplit = colIdx >= 0,
            Values = values,
            RowTotals = rowTotals,
            ColumnTotals = columnTotals,
            GrandTotal = grand.Value(aggregate, countMode) ?? 0d,
            MaxCell = maxCell,
            GroupCount = groupCount,
            TruncatedRows = groupCount - selectedRowKeys.Count,
            TruncatedColumns = truncatedColumns,
            FilteredRowCount = indices.Count,
        };
    }

    private static Agg GetOrAdd(Dictionary<string, Agg> map, string key)
    {
        if (map.TryGetValue(key, out Agg? agg)) return agg;
        agg = new Agg();
        map[key] = agg;
        return agg;
    }

    private static Dictionary<string, Agg> GetOrAddRow(Dictionary<string, Dictionary<string, Agg>> map, string key)
    {
        if (map.TryGetValue(key, out Dictionary<string, Agg>? row)) return row;
        row = new Dictionary<string, Agg>(StringComparer.Ordinal);
        map[key] = row;
        return row;
    }

    private static void Apply(Agg agg, LensDataset data, int row, int measureIdx, ColumnKind measureKind, bool countMode)
    {
        if (countMode)
        {
            agg.AddRow();
            return;
        }
        string raw = data.GetRaw(row, measureIdx);
        if (CellParsers.IsBlank(raw)) return;
        if (measureKind == ColumnKind.Integer)
        {
            if (CellParsers.TryParseInteger(raw, out long iv)) agg.Add(iv);
        }
        else if (CellParsers.TryParseNumber(raw, out double dv))
        {
            agg.Add(dv);
        }
    }

    private static int CompareAggDesc(double? x, double? y, string kx, string ky)
    {
        if (!x.HasValue && !y.HasValue) return string.CompareOrdinal(kx, ky);
        if (!x.HasValue) return 1;
        if (!y.HasValue) return -1;
        int c = y.Value.CompareTo(x.Value);
        return c != 0 ? c : string.CompareOrdinal(kx, ky);
    }

    private static string KeyFor(string raw, ColumnKind kind, DateGrain grain, Dictionary<string, string> cache)
    {
        if (kind != ColumnKind.Date) return raw;
        if (cache.TryGetValue(raw, out string? cached)) return cached;
        string key = CellParsers.TryParseDate(raw, out DateTime d) ? BucketLabel(d, grain) : "";
        cache[raw] = key;
        return key;
    }

    private static string BucketLabel(DateTime d, DateGrain grain)
    {
        switch (grain)
        {
            case DateGrain.Day:
                return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            case DateGrain.Week:
            {
                int offset = ((int)d.DayOfWeek + 6) % 7; // 周一为一周起点
                DateTime monday = d.Date.AddDays(-offset);
                return monday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            default:
                return d.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        }
    }

    // ---------------------------------------------------------------------
    // 导出
    // ---------------------------------------------------------------------

    public static string ExportRowsCsv(LensDataset data, IReadOnlyList<FilterCondition>? filters, int? limit = null)
    {
        var sb = new StringBuilder();
        for (int c = 0; c < data.ColumnCount; c++)
        {
            if (c > 0) sb.Append(',');
            sb.Append(EscapeCsv(data.Columns[c]));
        }
        sb.Append('\n');

        IReadOnlyList<int> rows = FilterRows(data, filters);
        int take = limit.HasValue ? Math.Clamp(limit.Value, 0, rows.Count) : rows.Count;
        for (int k = 0; k < take; k++)
        {
            string[] row = data.Rows[rows[k]];
            for (int c = 0; c < data.ColumnCount; c++)
            {
                if (c > 0) sb.Append(',');
                sb.Append(EscapeCsv(c < row.Length ? row[c] : ""));
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }

    public static string PivotToCsv(PivotResult pivot)
    {
        var sb = new StringBuilder();
        PivotConfig cfg = pivot.Config;
        sb.Append(EscapeCsv(cfg.RowColumn));
        if (pivot.HasColumnSplit)
        {
            for (int c = 0; c < pivot.ColumnKeys.Count; c++)
            {
                sb.Append(',');
                sb.Append(EscapeCsv(pivot.ColumnKeys[c]));
            }
        }
        else
        {
            sb.Append(',');
            sb.Append(EscapeCsv($"{LensText.AggregateLabel(cfg.Aggregate)}({cfg.MeasureColumn})"));
        }
        sb.Append(",合计\n");

        for (int r = 0; r < pivot.RowKeys.Count; r++)
        {
            sb.Append(EscapeCsv(pivot.RowKeys[r]));
            IReadOnlyList<double?> row = r < pivot.Values.Count ? pivot.Values[r] : [];
            for (int c = 0; c < pivot.ColumnKeys.Count; c++)
            {
                sb.Append(',');
                double? v = c < row.Count ? row[c] : null;
                if (v.HasValue) sb.Append(FormatCsvNumber(v.Value));
            }
            sb.Append(',');
            sb.Append(FormatCsvNumber(r < pivot.RowTotals.Count ? pivot.RowTotals[r] : 0d));
            sb.Append('\n');
        }

        sb.Append("合计");
        for (int c = 0; c < pivot.ColumnKeys.Count; c++)
        {
            sb.Append(',');
            sb.Append(FormatCsvNumber(c < pivot.ColumnTotals.Count ? pivot.ColumnTotals[c] : 0d));
        }
        sb.Append(',');
        sb.Append(FormatCsvNumber(pivot.GrandTotal));
        sb.Append('\n');
        return sb.ToString();
    }

    public static string PivotToJson(PivotResult pivot)
    {
        var sb = new StringBuilder(1024);
        PivotConfig cfg = pivot.Config;
        sb.Append("{\n");
        sb.Append("  \"config\": {\n");
        sb.Append("    \"rowColumn\": "); AppendJsonString(sb, cfg.RowColumn); sb.Append(",\n");
        sb.Append("    \"columnColumn\": ");
        if (pivot.HasColumnSplit) AppendJsonString(sb, cfg.ColumnColumn ?? "");
        else sb.Append("null");
        sb.Append(",\n");
        sb.Append("    \"measureColumn\": "); AppendJsonString(sb, cfg.MeasureColumn); sb.Append(",\n");
        sb.Append("    \"aggregate\": "); AppendJsonString(sb, cfg.Aggregate.ToString()); sb.Append(",\n");
        sb.Append("    \"rowGrain\": "); AppendJsonString(sb, cfg.RowGrain.ToString()); sb.Append(",\n");
        sb.Append("    \"columnGrain\": "); AppendJsonString(sb, cfg.ColumnGrain.ToString()); sb.Append('\n');
        sb.Append("  },\n");

        sb.Append("  \"columnKeys\": [");
        for (int c = 0; c < pivot.ColumnKeys.Count; c++)
        {
            if (c > 0) sb.Append(", ");
            AppendJsonString(sb, pivot.ColumnKeys[c]);
        }
        sb.Append("],\n");

        sb.Append("  \"rows\": [");
        if (pivot.RowKeys.Count > 0) sb.Append('\n');
        for (int r = 0; r < pivot.RowKeys.Count; r++)
        {
            sb.Append("    {\n");
            sb.Append("      \"key\": "); AppendJsonString(sb, pivot.RowKeys[r]); sb.Append(",\n");
            sb.Append("      \"values\": {");
            IReadOnlyList<double?> row = r < pivot.Values.Count ? pivot.Values[r] : [];
            for (int c = 0; c < pivot.ColumnKeys.Count; c++)
            {
                if (c > 0) sb.Append(", ");
                AppendJsonString(sb, pivot.ColumnKeys[c]);
                sb.Append(": ");
                double? v = c < row.Count ? row[c] : null;
                sb.Append(v.HasValue ? FormatJsonNumber(v.Value) : "null");
            }
            sb.Append("},\n");
            sb.Append("      \"total\": ");
            sb.Append(FormatJsonNumber(r < pivot.RowTotals.Count ? pivot.RowTotals[r] : 0d));
            sb.Append('\n');
            sb.Append("    }");
            if (r < pivot.RowKeys.Count - 1) sb.Append(',');
            sb.Append('\n');
        }
        if (pivot.RowKeys.Count > 0) sb.Append("  ");
        sb.Append("],\n");

        sb.Append("  \"columnTotals\": [");
        for (int c = 0; c < pivot.ColumnTotals.Count; c++)
        {
            if (c > 0) sb.Append(", ");
            sb.Append(FormatJsonNumber(pivot.ColumnTotals[c]));
        }
        sb.Append("],\n");
        sb.Append("  \"grandTotal\": "); sb.Append(FormatJsonNumber(pivot.GrandTotal)); sb.Append(",\n");
        sb.Append("  \"filteredRowCount\": "); sb.Append(pivot.FilteredRowCount.ToString(CultureInfo.InvariantCulture)); sb.Append(",\n");
        sb.Append("  \"groupCount\": "); sb.Append(pivot.GroupCount.ToString(CultureInfo.InvariantCulture)); sb.Append(",\n");
        sb.Append("  \"truncatedRows\": "); sb.Append(pivot.TruncatedRows.ToString(CultureInfo.InvariantCulture)); sb.Append('\n');
        sb.Append("}\n");
        return sb.ToString();
    }

    private static string EscapeCsv(string? field)
    {
        string s = field ?? "";
        bool needQuote = false;
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            if (ch == ',' || ch == '"' || ch == '\n' || ch == '\r')
            {
                needQuote = true;
                break;
            }
        }
        if (!needQuote) return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>CSV 中的机器可读数字：InvariantCulture，最多 2 位小数，去掉多余的 0。</summary>
    private static string FormatCsvNumber(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return "";
        double rounded = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        if (rounded == 0) return "0";
        return rounded.ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>JSON 中的数字：InvariantCulture，最多 2 位小数。</summary>
    private static string FormatJsonNumber(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return "null";
        double rounded = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        if (rounded == 0) return "0";
        return rounded.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static void AppendJsonString(StringBuilder sb, string? value)
    {
        sb.Append('"');
        if (value is not null)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 0x20)
                        {
                            sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(ch);
                        }
                        break;
                }
            }
        }
        sb.Append('"');
    }

    // ---------------------------------------------------------------------
    // 维度/度量建议
    // ---------------------------------------------------------------------

    public static IReadOnlyList<string> SuggestMeasureColumns(LensDataset data)
    {
        var items = new List<(int Rank, int Index, string Name)>();
        for (int c = 0; c < data.ColumnCount; c++)
        {
            ColumnKind kind = data.Kinds[c];
            if (kind != ColumnKind.Integer && kind != ColumnKind.Decimal) continue;
            string name = data.Columns[c];
            if (InsightsBuilder.IsIdLike(name)) continue;
            items.Add((KeywordRank(name, MeasurePreferred), c, name));
        }
        items.Sort(static (a, b) =>
        {
            int r = a.Rank.CompareTo(b.Rank);
            return r != 0 ? r : a.Index.CompareTo(b.Index);
        });
        var result = new List<string>(items.Count);
        for (int i = 0; i < items.Count; i++) result.Add(items[i].Name);
        return result;
    }

    public static IReadOnlyList<string> SuggestRowColumns(LensDataset data)
    {
        var result = new List<string>();
        int n = data.ColumnCount;

        // 1) 低/中基数类别列（2..30 个取值），按偏好关键词排序。
        var categorical = new List<(int Rank, int Index, string Name)>();
        for (int c = 0; c < n; c++)
        {
            ColumnKind kind = data.Kinds[c];
            if (kind == ColumnKind.Integer || kind == ColumnKind.Decimal) continue;
            string name = data.Columns[c];
            if (InsightsBuilder.IsIdLike(name)) continue;
            int unique = c < data.Profiles.Count ? data.Profiles[c].UniqueCount : 0;
            if (unique < 2 || unique > 30) continue;
            categorical.Add((KeywordRank(name, RowPreferred), c, name));
        }
        categorical.Sort(static (a, b) =>
        {
            int r = a.Rank.CompareTo(b.Rank);
            return r != 0 ? r : a.Index.CompareTo(b.Index);
        });

        var added = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < categorical.Count; i++)
        {
            if (added.Add(categorical[i].Name)) result.Add(categorical[i].Name);
        }

        // 2) 日期列。
        for (int c = 0; c < n; c++)
        {
            if (data.Kinds[c] != ColumnKind.Date) continue;
            string name = data.Columns[c];
            if (added.Add(name)) result.Add(name);
        }

        // 3) 其余非数值、非 ID 的列（高基数类别或常量列）。
        for (int c = 0; c < n; c++)
        {
            ColumnKind kind = data.Kinds[c];
            if (kind == ColumnKind.Integer || kind == ColumnKind.Decimal) continue;
            string name = data.Columns[c];
            if (InsightsBuilder.IsIdLike(name)) continue;
            if (added.Add(name)) result.Add(name);
        }

        return result;
    }

    private static int KeywordRank(string name, string[] keywords)
    {
        for (int k = 0; k < keywords.Length; k++)
        {
            if (name.Contains(keywords[k], StringComparison.OrdinalIgnoreCase)) return k;
        }
        return int.MaxValue;
    }
}
