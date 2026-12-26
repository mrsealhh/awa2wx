using System;
using System.Collections.Generic;
using System.Globalization;

namespace AwaLens.Core;

internal static class InsightsBuilder
{
    private const int MaxInsights = 5;

    // 洞察度量列优先关键词（按顺序匹配列名）。
    private static readonly string[] InsightMeasureKeywords = ["销售额", "金额", "MRR", "最高温", "降水"];

    private readonly struct Candidate
    {
        public Candidate(int priority, int order, Insight insight, int slots = 1)
        {
            Priority = priority;
            Order = order;
            Insight = insight;
            Slots = slots;
        }

        public int Priority { get; }
        public int Order { get; }
        public Insight Insight { get; }
        /// <summary>占用 5 条上限的槽位数；缺失+重复合并卡占 2 个槽位，避免低优先级洞察简单顶替重复卡。</summary>
        public int Slots { get; }
    }

    public static IReadOnlyList<Insight> Build(
        string[] columns,
        ColumnKind[] kinds,
        List<string[]> rows,
        ColumnProfile[] profiles,
        ColumnCache[] caches,
        int qualityScore,
        int duplicateCount,
        int parseWarnings)
    {
        int rowCount = rows.Count;
        int colCount = columns.Length;
        var candidates = new List<Candidate>(8);
        int measureCol = PickMeasureColumn(columns, kinds, profiles);
        int catCol = PickCategoryColumn(profiles);

        // 1) 缺失 / 质量（缺失与重复行同时存在时合并为一张卡）
        bool mergedMissingDuplicate = AddMissingOrQuality(candidates, profiles, qualityScore, duplicateCount, rowCount, parseWarnings);

        // 2) 时间趋势
        if (measureCol >= 0)
        {
            int dateCol = -1;
            for (int c = 0; c < colCount; c++)
            {
                if (kinds[c] == ColumnKind.Date) { dateCol = c; break; }
            }
            if (dateCol >= 0)
            {
                Insight? trend = BuildTrend(columns, profiles, caches, dateCol, measureCol);
                if (trend is not null) candidates.Add(new Candidate(90, candidates.Count, trend));
            }
        }

        // 3) 类别集中度
        if (catCol >= 0 && measureCol >= 0)
        {
            Insight? conc = BuildConcentration(columns, kinds, rows, profiles, caches, catCol, measureCol);
            if (conc is not null) candidates.Add(new Candidate(88, candidates.Count, conc));
        }

        // 4) 离群值
        Insight? outliers = BuildOutliers(columns, kinds, profiles, caches);
        if (outliers is not null) candidates.Add(new Candidate(85, candidates.Count, outliers));

        // 5) 重复行（已并入缺失/质量卡时不再单独出卡）
        if (duplicateCount > 0 && !mergedMissingDuplicate)
        {
            double ratio = rowCount > 0 ? duplicateCount / (double)rowCount : 0d;
            var dup = new Insight(
                "duplicate",
                $"发现 {duplicateCount.ToString(CultureInfo.InvariantCulture)} 行重复记录",
                $"完全重复的行占 {LensText.Percent(ratio)}（{duplicateCount.ToString(CultureInfo.InvariantCulture)}/{rowCount.ToString(CultureInfo.InvariantCulture)} 行），建议分析前先去重以免重复计数。",
                InsightTone.Warning,
                "layers");
            candidates.Add(new Candidate(80, candidates.Count, dup));
        }

        // 6) 相关性
        Insight? corr = BuildCorrelation(columns, kinds, caches);
        if (corr is not null) candidates.Add(new Candidate(78, candidates.Count, corr));

        candidates.Sort(static (a, b) =>
        {
            int c = b.Priority.CompareTo(a.Priority);
            return c != 0 ? c : a.Order.CompareTo(b.Order);
        });

        var result = new List<Insight>(MaxInsights);
        int usedSlots = 0;
        for (int i = 0; i < candidates.Count; i++)
        {
            Candidate candidate = candidates[i];
            if (usedSlots + candidate.Slots > MaxInsights) break;
            result.Add(candidate.Insight);
            usedSlots += candidate.Slots;
        }

        Insight summary = BuildSummary(columns, kinds, rowCount);
        if (result.Count == 0)
        {
            result.Add(new Insight(
                "clean",
                "数据干净、无明显异常",
                $"共 {rowCount.ToString(CultureInfo.InvariantCulture)} 行 × {colCount.ToString(CultureInfo.InvariantCulture)} 列，未发现缺失、重复或异常模式，可直接开始探索。",
                InsightTone.Neutral,
                "sparkle"));
            result.Add(summary);
        }
        else if (result.Count == 1 && result[0].Id != "summary")
        {
            result.Add(summary);
        }
        return result;
    }

    private static int PickMeasureColumn(string[] columns, ColumnKind[] kinds, ColumnProfile[] profiles)
    {
        for (int k = 0; k < InsightMeasureKeywords.Length; k++)
        {
            string keyword = InsightMeasureKeywords[k];
            for (int c = 0; c < columns.Length; c++)
            {
                if (!IsNumeric(kinds[c]) || IsIdLike(columns[c])) continue;
                if (columns[c].Contains(keyword, StringComparison.OrdinalIgnoreCase)) return c;
            }
        }
        for (int c = 0; c < columns.Length; c++)
        {
            if (IsNumeric(kinds[c]) && !IsIdLike(columns[c])) return c;
        }
        return -1;
    }

    private static int PickCategoryColumn(ColumnProfile[] profiles)
    {
        for (int c = 0; c < profiles.Length; c++)
        {
            ColumnProfile p = profiles[c];
            if (p.Kind == ColumnKind.Text && p.UniqueCount >= 2 && p.UniqueCount <= 30) return c;
        }
        return -1;
    }

    /// <summary>添加缺失/质量洞察；返回 true 表示缺失与重复行已合并到同一张卡，调用方不应再单独添加重复行洞察。</summary>
    private static bool AddMissingOrQuality(
        List<Candidate> candidates,
        ColumnProfile[] profiles,
        int qualityScore,
        int duplicateCount,
        int rowCount,
        int parseWarnings)
    {
        int missingCols = 0;
        ColumnProfile? worst = null;
        int mixedCols = 0, constantCols = 0;
        for (int i = 0; i < profiles.Length; i++)
        {
            ColumnProfile p = profiles[i];
            if (p.MissingRate >= 0.05)
            {
                missingCols++;
                if (worst is null || p.MissingRate > worst.MissingRate) worst = p;
            }
            for (int f = 0; f < p.Flags.Count; f++)
            {
                if (p.Flags[f] == "混合类型") mixedCols++;
                else if (p.Flags[f] == "常量列") constantCols++;
            }
        }

        if (missingCols > 0 && worst is not null)
        {
            if (duplicateCount > 0)
            {
                int missingPct = (int)Math.Round(worst.MissingRate * 100d, MidpointRounding.AwayFromZero);
                double dupRatio = rowCount > 0 ? duplicateCount / (double)rowCount : 0d;
                string dupText = duplicateCount.ToString(CultureInfo.InvariantCulture);
                var merged = new Insight(
                    "missing",
                    $"{worst.Name}缺失 {missingPct.ToString(CultureInfo.InvariantCulture)}%，另有 {dupText} 行重复",
                    $"“{worst.Name}”缺失最严重：缺失 {worst.MissingCount.ToString(CultureInfo.InvariantCulture)} 行（{LensText.Percent(worst.MissingRate)}，共 {rowCount.ToString(CultureInfo.InvariantCulture)} 行），另有 {dupText} 行完全重复（占 {LensText.Percent(dupRatio)}）；建议先补全缺失值并去重后再分析，缺失值在统计与聚合时已自动跳过。",
                    InsightTone.Warning,
                    "shield");
                candidates.Add(new Candidate(100, candidates.Count, merged, slots: 2));
                return true;
            }

            var insight = new Insight(
                "missing",
                $"{missingCols.ToString(CultureInfo.InvariantCulture)} 列存在缺失",
                $"“{worst.Name}”缺失最严重：缺失 {worst.MissingCount.ToString(CultureInfo.InvariantCulture)} 行（{LensText.Percent(worst.MissingRate)}，共 {rowCount.ToString(CultureInfo.InvariantCulture)} 行）；缺失值在统计与聚合时已自动跳过。",
                InsightTone.Warning,
                "shield");
            candidates.Add(new Candidate(100, candidates.Count, insight));
        }
        else if (qualityScore < 75)
        {
            var insight = new Insight(
                "quality",
                $"数据质量评分 {qualityScore.ToString(CultureInfo.InvariantCulture)} 分",
                $"发现 {mixedCols.ToString(CultureInfo.InvariantCulture)} 个混合类型列、{constantCols.ToString(CultureInfo.InvariantCulture)} 个常量列、{duplicateCount.ToString(CultureInfo.InvariantCulture)} 行重复记录与 {parseWarnings.ToString(CultureInfo.InvariantCulture)} 处解析修复，建议先清洗再分析。",
                InsightTone.Warning,
                "shield");
            candidates.Add(new Candidate(95, candidates.Count, insight));
        }
        return false;
    }

    private static Insight? BuildConcentration(
        string[] columns,
        ColumnKind[] kinds,
        List<string[]> rows,
        ColumnProfile[] profiles,
        ColumnCache[] caches,
        int catCol,
        int measureCol)
    {
        double[]? numbers = caches[measureCol].Numbers;
        if (numbers is null) return null;

        var sums = new Dictionary<string, double>(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        int catIdx = catCol;
        for (int r = 0; r < rows.Count; r++)
        {
            double v = numbers[r];
            if (double.IsNaN(v)) continue;
            string key = rows[r][catIdx];
            if (string.IsNullOrWhiteSpace(key)) continue;
            if (sums.TryGetValue(key, out double s)) { sums[key] = s + v; counts[key] = counts[key] + 1; }
            else { sums[key] = v; counts[key] = 1; }
        }
        if (sums.Count < 2) return null;

        var groups = new List<KeyValuePair<string, double>>(sums);
        groups.Sort(static (a, b) =>
        {
            int c = b.Value.CompareTo(a.Value);
            return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key);
        });

        double total = 0;
        for (int i = 0; i < groups.Count; i++) total += groups[i].Value;
        if (total <= 0) return null;

        double topSum = groups[0].Value;
        double share = topSum / total;
        if (share < 0.25) return null;

        string measureName = columns[measureCol];
        string catName = columns[catCol];
        string topKey = groups[0].Key;
        int pct = (int)Math.Round(share * 100d, MidpointRounding.AwayFromZero);
        string title = $"{topKey}贡献了 {pct.ToString(CultureInfo.InvariantCulture)}% 的{measureName}";

        string detail;
        if (groups.Count >= 2)
        {
            string secondKey = groups[1].Key;
            double secondSum = groups[1].Value;
            int secondPct = (int)Math.Round(secondSum / total * 100d, MidpointRounding.AwayFromZero);
            if (secondSum > 0)
            {
                double ratio = topSum / secondSum;
                detail = $"第二名 {secondKey} 占 {secondPct.ToString(CultureInfo.InvariantCulture)}%，第一名为其 {ratio.ToString("0.0", CultureInfo.InvariantCulture)} 倍；口径：按{measureName}求和，共 {groups.Count.ToString(CultureInfo.InvariantCulture)} 个{catName}分组。";
            }
            else
            {
                detail = $"第二名 {secondKey} 占 {secondPct.ToString(CultureInfo.InvariantCulture)}%；口径：按{measureName}求和，共 {groups.Count.ToString(CultureInfo.InvariantCulture)} 个{catName}分组。";
            }
        }
        else
        {
            detail = $"口径：按{measureName}求和，共 1 个{catName}分组。";
        }

        return new Insight("concentration", title, detail, InsightTone.Positive, "pie");
    }

    private static Insight? BuildTrend(string[] columns, ColumnProfile[] profiles, ColumnCache[] caches, int dateCol, int measureCol)
    {
        DateTime[]? dates = caches[dateCol].Dates;
        double[]? numbers = caches[measureCol].Numbers;
        if (dates is null || numbers is null) return null;

        DateTime minDate = DateTime.MaxValue, maxDate = DateTime.MinValue;
        for (int r = 0; r < dates.Length; r++)
        {
            DateTime d = dates[r];
            if (d == default) continue;
            if (d < minDate) minDate = d;
            if (d > maxDate) maxDate = d;
        }
        if (minDate == DateTime.MaxValue) return null;

        bool useMonth = (maxDate - minDate).TotalDays > 60d;
        var sums = new Dictionary<long, double>();
        var metaYear = new HashSet<int>();
        for (int r = 0; r < dates.Length; r++)
        {
            DateTime d = dates[r];
            if (d == default) continue;
            double v = numbers[r];
            if (double.IsNaN(v)) continue;
            long key = useMonth ? (long)d.Year * 100L + d.Month : d.Date.Ticks / TimeSpan.TicksPerDay;
            if (sums.TryGetValue(key, out double s)) sums[key] = s + v;
            else sums[key] = v;
            metaYear.Add(d.Year);
        }
        if (sums.Count < 2) return null;

        var keys = new List<long>(sums.Keys);
        keys.Sort();
        bool singleYear = metaYear.Count <= 1;

        double bestAbs = -1;
        double bestChange = 0;
        double bestPrev = 0, bestCur = 0;
        int bestIndex = -1;
        for (int i = 1; i < keys.Count; i++)
        {
            double prev = sums[keys[i - 1]];
            double cur = sums[keys[i]];
            if (prev == 0) continue;
            double change = (cur - prev) / Math.Abs(prev);
            if (Math.Abs(change) > bestAbs)
            {
                bestAbs = Math.Abs(change);
                bestChange = change;
                bestPrev = prev;
                bestCur = cur;
                bestIndex = i;
            }
        }
        if (bestIndex < 0 || bestAbs < 0.08) return null;

        string measureName = columns[measureCol];
        string prevLabel = BucketLabel(keys[bestIndex - 1], useMonth, singleYear);
        string curLabel = BucketLabel(keys[bestIndex], useMonth, singleYear);
        bool up = bestChange > 0;
        string dir = up ? "增长" : "下降";
        int pct = (int)Math.Round(bestAbs * 100d, MidpointRounding.AwayFromZero);
        string period = useMonth ? "月" : "日";

        bool latinMeasure = measureName.Length > 0 && char.IsAsciiLetter(measureName[0]);
        string title = latinMeasure
            ? $"{curLabel} {measureName} 较 {prevLabel}{dir} {pct.ToString(CultureInfo.InvariantCulture)}%"
            : $"{curLabel}{measureName}较 {prevLabel}{dir} {pct.ToString(CultureInfo.InvariantCulture)}%";
        string detail = $"{curLabel}合计 {LensText.Number(bestCur)}，{prevLabel}为 {LensText.Number(bestPrev)}，环比{(up ? "+" : "-")}{pct.ToString(CultureInfo.InvariantCulture)}%；口径：按{measureName}求和对比相邻{period}区间。";
        return new Insight("trend", title, detail, up ? InsightTone.Positive : InsightTone.Warning, up ? "trend-up" : "trend-down");
    }

    private static string BucketLabel(long key, bool useMonth, bool singleYear)
    {
        if (useMonth)
        {
            int year = (int)(key / 100);
            int month = (int)(key % 100);
            return singleYear
                ? $"{month.ToString(CultureInfo.InvariantCulture)} 月"
                : $"{year.ToString(CultureInfo.InvariantCulture)}-{month.ToString("00", CultureInfo.InvariantCulture)}";
        }
        var d = new DateTime(key * TimeSpan.TicksPerDay);
        return singleYear
            ? $"{d.Month.ToString(CultureInfo.InvariantCulture)} 月 {d.Day.ToString(CultureInfo.InvariantCulture)} 日"
            : d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static Insight? BuildOutliers(string[] columns, ColumnKind[] kinds, ColumnProfile[] profiles, ColumnCache[] caches)
    {
        int bestCol = -1;
        int bestCount = 0;
        double bestMax = 0, bestMedian = 0;
        int bestValid = 0;

        for (int c = 0; c < columns.Length; c++)
        {
            if (!IsNumeric(kinds[c]) || IsIdLike(columns[c])) continue;
            double[]? arr = caches[c].Numbers;
            if (arr is null) continue;
            var vals = new List<double>(arr.Length);
            for (int r = 0; r < arr.Length; r++)
            {
                if (!double.IsNaN(arr[r])) vals.Add(arr[r]);
            }
            if (vals.Count < 4) continue;
            vals.Sort();
            double q1 = Percentile(vals, 0.25);
            double q3 = Percentile(vals, 0.75);
            double iqr = q3 - q1;
            double lower = q1 - 1.5 * iqr;
            double upper = q3 + 1.5 * iqr;
            int count = 0;
            for (int i = 0; i < vals.Count; i++)
            {
                if (vals[i] < lower || vals[i] > upper) count++;
            }
            double max = vals[^1];
            if (count > bestCount && max > 0)
            {
                bestCount = count;
                bestCol = c;
                bestMax = max;
                bestMedian = MedianOfSorted(vals);
                bestValid = vals.Count;
            }
        }
        if (bestCol < 0 || bestCount <= 0) return null;

        string colName = columns[bestCol];
        string title = $"{colName}有 {bestCount.ToString(CultureInfo.InvariantCulture)} 个离群值";
        string detail;
        if (bestMedian > 0)
        {
            double ratio = bestMax / bestMedian;
            detail = $"最高为 {LensText.Number(bestMax)}，约为中位数的 {ratio.ToString("0.#", CultureInfo.InvariantCulture)} 倍；共 {bestCount.ToString(CultureInfo.InvariantCulture)} 个值落在 1.5×IQR 围栏之外。";
        }
        else
        {
            detail = $"最高为 {LensText.Number(bestMax)}，共 {bestCount.ToString(CultureInfo.InvariantCulture)} 个值落在 1.5×IQR 围栏之外（中位数为 0，未计算倍数）。";
        }
        InsightTone tone = bestCount / (double)bestValid > 0.10 ? InsightTone.Warning : InsightTone.Neutral;
        return new Insight("outliers", title, detail, tone, "alert");
    }

    private static double Percentile(List<double> sorted, double p)
    {
        int n = sorted.Count;
        if (n == 0) return 0;
        if (n == 1) return sorted[0];
        double pos = p * (n - 1);
        int lo = (int)Math.Floor(pos);
        int hi = (int)Math.Ceiling(pos);
        if (lo == hi) return sorted[lo];
        double frac = pos - lo;
        return sorted[lo] + (sorted[hi] - sorted[lo]) * frac;
    }

    private static double MedianOfSorted(List<double> sorted)
    {
        int n = sorted.Count;
        if (n == 0) return 0;
        int mid = n / 2;
        return (n & 1) == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2d;
    }

    private static Insight? BuildCorrelation(string[] columns, ColumnKind[] kinds, ColumnCache[] caches)
    {
        var numeric = new List<int>(4);
        for (int c = 0; c < columns.Length; c++)
        {
            if (IsNumeric(kinds[c]) && !IsIdLike(columns[c]) && caches[c].Numbers is not null) numeric.Add(c);
        }
        if (numeric.Count < 2) return null;

        int bestA = -1, bestB = -1, bestN = 0;
        double bestR = 0, bestAbs = 0.7;
        for (int i = 0; i < numeric.Count; i++)
        {
            double[] a = caches[numeric[i]].Numbers!;
            for (int j = i + 1; j < numeric.Count; j++)
            {
                double[] b = caches[numeric[j]].Numbers!;
                int n = 0;
                double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0;
                int len = Math.Min(a.Length, b.Length);
                for (int r = 0; r < len; r++)
                {
                    double x = a[r], y = b[r];
                    if (double.IsNaN(x) || double.IsNaN(y)) continue;
                    n++;
                    sx += x;
                    sy += y;
                    sxx += x * x;
                    syy += y * y;
                    sxy += x * y;
                }
                if (n < 10) continue;
                double dx = n * sxx - sx * sx;
                double dy = n * syy - sy * sy;
                if (dx <= 0 || dy <= 0) continue;
                double corr = (n * sxy - sx * sy) / Math.Sqrt(dx * dy);
                if (double.IsNaN(corr)) continue;
                if (corr > 1) corr = 1;
                else if (corr < -1) corr = -1;
                if (Math.Abs(corr) > bestAbs)
                {
                    bestAbs = Math.Abs(corr);
                    bestR = corr;
                    bestA = numeric[i];
                    bestB = numeric[j];
                    bestN = n;
                }
            }
        }
        if (bestA < 0) return null;

        string xName = columns[bestA];
        string yName = columns[bestB];
        string rText = bestR.ToString("0.00", CultureInfo.InvariantCulture);
        string title = $"{xName} 与 {yName} 高度相关 (r={rText})";
        string detail = $"基于 {bestN.ToString(CultureInfo.InvariantCulture)} 组有效数值计算皮尔逊相关系数（r={rText}），两者{(bestR >= 0 ? "同向" : "反向")}变化，可作为联动指标参考。";
        return new Insight("correlation", title, detail, InsightTone.Neutral, "sparkle");
    }

    private static Insight BuildSummary(string[] columns, ColumnKind[] kinds, int rowCount)
    {
        int numeric = 0, date = 0, other = 0;
        for (int c = 0; c < kinds.Length; c++)
        {
            if (IsNumeric(kinds[c])) numeric++;
            else if (kinds[c] == ColumnKind.Date) date++;
            else other++;
        }
        return new Insight(
            "summary",
            $"共 {rowCount.ToString(CultureInfo.InvariantCulture)} 行 × {columns.Length.ToString(CultureInfo.InvariantCulture)} 列",
            $"包含 {numeric.ToString(CultureInfo.InvariantCulture)} 个数值列、{date.ToString(CultureInfo.InvariantCulture)} 个日期列、{other.ToString(CultureInfo.InvariantCulture)} 个文本/布尔列；已为 {columns.Length.ToString(CultureInfo.InvariantCulture)} 列生成画像。",
            InsightTone.Neutral,
            "layers");
    }

    internal static bool IsNumeric(ColumnKind kind) => kind == ColumnKind.Integer || kind == ColumnKind.Decimal;

    internal static bool IsIdLike(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (name.EndsWith("号", StringComparison.Ordinal)) return true;
        if (name.Equals("ID", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.EndsWith("ID", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.EndsWith("_id", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
