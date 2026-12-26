using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AwaLens.Core;

internal sealed class ColumnCache
{
    public double[]? Numbers { get; init; }
    public DateTime[]? Dates { get; init; }
    public sbyte[]? Bools { get; init; } // -1 缺失/无效，0 false，1 true
}

internal static class DatasetBuilder
{
    public static LensDataset Build(DatasetInfo info, string[] columns, List<string[]> rows, int parseWarnings)
    {
        int colCount = columns.Length;
        int rowCount = rows.Count;
        var kinds = new ColumnKind[colCount];
        var profiles = new ColumnProfile[colCount];
        var caches = new ColumnCache[colCount];

        for (int c = 0; c < colCount; c++)
        {
            kinds[c] = InferKind(rows, c);
            profiles[c] = BuildProfile(columns[c], c, kinds[c], rows, rowCount, out ColumnCache cache);
            caches[c] = cache;
        }

        int duplicateCount = CountDuplicates(rows);
        int quality = ComputeQuality(profiles, duplicateCount, rowCount, parseWarnings);
        IReadOnlyList<Insight> insights = InsightsBuilder.Build(columns, kinds, rows, profiles, caches, quality, duplicateCount, parseWarnings);

        long approxBytes = 0;
        for (int c = 0; c < colCount; c++) approxBytes += (long)columns[c].Length * 2;
        for (int r = 0; r < rowCount; r++)
        {
            string[] row = rows[r];
            for (int c = 0; c < row.Length; c++) approxBytes += (long)(row[c]?.Length ?? 0) * 2;
        }

        return new LensDataset
        {
            Info = info,
            Columns = columns,
            Kinds = kinds,
            Profiles = profiles,
            Insights = insights,
            Rows = rows,
            ParseWarnings = parseWarnings,
            DuplicateRowCount = duplicateCount,
            QualityScore = quality,
            ApproxBytes = approxBytes,
        };
    }

    /// <summary>用前 200 个非空单元格推断列类型：某类型占比 ≥ 80% 即采用（布尔 → 整数 → 小数 → 日期 → 文本）。</summary>
    public static ColumnKind InferKind(List<string[]> rows, int col)
    {
        int sampleCount = 0, boolCount = 0, intCount = 0, decCount = 0, dateCount = 0;
        for (int r = 0; r < rows.Count && sampleCount < 200; r++)
        {
            string raw = rows[r][col];
            if (string.IsNullOrWhiteSpace(raw)) continue;
            sampleCount++;
            if (CellParsers.TryParseBool(raw, out _)) boolCount++;
            if (CellParsers.TryParseInteger(raw, out _)) intCount++;
            if (CellParsers.TryParseNumber(raw, out _)) decCount++;
            if (CellParsers.TryParseDate(raw, out _)) dateCount++;
        }
        if (sampleCount == 0) return ColumnKind.Text;

        int threshold = sampleCount * 4; // count / sample >= 0.8  ⇔  count * 5 >= sample * 4
        if (boolCount * 5 >= threshold) return ColumnKind.Boolean;
        if (intCount * 5 >= threshold) return ColumnKind.Integer;
        if (decCount * 5 >= threshold) return ColumnKind.Decimal;
        if (dateCount * 5 >= threshold) return ColumnKind.Date;
        return ColumnKind.Text;
    }

    private static ColumnProfile BuildProfile(string name, int index, ColumnKind kind, List<string[]> rows, int rowCount, out ColumnCache cache)
    {
        int missing = 0;
        var freq = new Dictionary<string, int>(StringComparer.Ordinal);
        double[]? numbers = null;
        DateTime[]? dates = null;
        sbyte[]? bools = null;
        var validNums = new List<double>();
        var validDates = new List<DateTime>();
        bool mixed = false;

        if (kind == ColumnKind.Integer || kind == ColumnKind.Decimal)
        {
            numbers = new double[rowCount];
            for (int r = 0; r < rowCount; r++)
            {
                string raw = rows[r][index];
                if (string.IsNullOrWhiteSpace(raw))
                {
                    missing++;
                    numbers[r] = double.NaN;
                    continue;
                }
                Increment(freq, raw);
                double v = CellParsers.ParseNumericCell(kind, raw, out bool ok);
                if (ok)
                {
                    numbers[r] = v;
                    validNums.Add(v);
                }
                else
                {
                    numbers[r] = double.NaN;
                    mixed = true;
                }
            }
        }
        else if (kind == ColumnKind.Date)
        {
            dates = new DateTime[rowCount];
            for (int r = 0; r < rowCount; r++)
            {
                string raw = rows[r][index];
                if (string.IsNullOrWhiteSpace(raw))
                {
                    missing++;
                    dates[r] = default;
                    continue;
                }
                Increment(freq, raw);
                if (CellParsers.TryParseDate(raw, out DateTime d))
                {
                    dates[r] = d;
                    validDates.Add(d);
                }
                else
                {
                    dates[r] = default;
                    mixed = true;
                }
            }
        }
        else if (kind == ColumnKind.Boolean)
        {
            bools = new sbyte[rowCount];
            for (int r = 0; r < rowCount; r++)
            {
                string raw = rows[r][index];
                if (string.IsNullOrWhiteSpace(raw))
                {
                    missing++;
                    bools[r] = -1;
                    continue;
                }
                Increment(freq, raw);
                if (CellParsers.TryParseBool(raw, out bool b))
                {
                    bools[r] = b ? (sbyte)1 : (sbyte)0;
                }
                else
                {
                    bools[r] = -1;
                    mixed = true;
                }
            }
        }
        else
        {
            for (int r = 0; r < rowCount; r++)
            {
                string raw = rows[r][index];
                if (string.IsNullOrWhiteSpace(raw))
                {
                    missing++;
                    continue;
                }
                Increment(freq, raw);
            }
        }

        int unique = freq.Count;
        double missingRate = rowCount > 0 ? missing / (double)rowCount : 0d;

        // Top 值：频次降序，其次按值升序（Ordinal，确定性）。
        var sortedFreq = new List<KeyValuePair<string, int>>(freq);
        sortedFreq.Sort(CompareFreq);
        var topValues = new List<CategoryCount>(Math.Min(6, sortedFreq.Count));
        for (int i = 0; i < sortedFreq.Count && i < 6; i++)
        {
            topValues.Add(new CategoryCount(sortedFreq[i].Key, sortedFreq[i].Value));
        }

        // 直方图（始终 12 桶，归一化到 0..1，非零柱不低于 0.08）。
        double[] histogram = kind switch
        {
            ColumnKind.Integer or ColumnKind.Decimal => BuildNumericHistogram(validNums),
            ColumnKind.Date => BuildDateHistogram(validDates),
            _ => BuildCategoryHistogram(sortedFreq),
        };

        // 数值统计。
        double? numMin = null, numMax = null, numAvg = null, numMedian = null;
        if ((kind == ColumnKind.Integer || kind == ColumnKind.Decimal) && validNums.Count > 0)
        {
            double[] sorted = validNums.ToArray();
            Array.Sort(sorted);
            double min = sorted[0];
            double max = sorted[^1];
            double sum = 0;
            for (int i = 0; i < sorted.Length; i++) sum += sorted[i];
            double avg = sum / sorted.Length;
            double median = MedianOfSorted(sorted);
            numMin = min;
            numMax = max;
            numAvg = avg;
            numMedian = median;
        }

        string? rangeText = null;
        string? statsText = null;
        if (kind == ColumnKind.Integer || kind == ColumnKind.Decimal)
        {
            if (numMin.HasValue && numMax.HasValue && numAvg.HasValue && numMedian.HasValue)
            {
                rangeText = $"{LensText.Number(numMin.Value)} – {LensText.Number(numMax.Value)}";
                statsText = $"均值 {LensText.Number(numAvg.Value)} · 中位 {LensText.Number(numMedian.Value)}";
            }
        }
        else if (kind == ColumnKind.Date)
        {
            if (validDates.Count > 0)
            {
                DateTime minDate = validDates[0];
                DateTime maxDate = validDates[0];
                var distinct = new HashSet<DateTime>();
                for (int i = 0; i < validDates.Count; i++)
                {
                    DateTime d = validDates[i];
                    if (d < minDate) minDate = d;
                    if (d > maxDate) maxDate = d;
                    distinct.Add(d);
                }
                rangeText = $"{minDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} → {maxDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
                statsText = $"{distinct.Count.ToString(CultureInfo.InvariantCulture)} 个不同日期";
            }
            else
            {
                statsText = "0 个不同日期";
            }
        }
        else if (kind == ColumnKind.Boolean)
        {
            if (sortedFreq.Count >= 2)
            {
                statsText = $"{sortedFreq[0].Key} {sortedFreq[0].Value} · {sortedFreq[1].Key} {sortedFreq[1].Value}";
            }
            else if (sortedFreq.Count == 1)
            {
                statsText = $"{sortedFreq[0].Key} {sortedFreq[0].Value}";
            }
            else
            {
                statsText = "暂无有效取值";
            }
        }
        else
        {
            statsText = $"{unique.ToString(CultureInfo.InvariantCulture)} 个取值";
        }

        // 质量标记。
        var flags = new List<string>(4);
        if (missingRate >= 0.05)
        {
            int pct = (int)Math.Round(missingRate * 100d, MidpointRounding.AwayFromZero);
            flags.Add($"缺失 {pct.ToString(CultureInfo.InvariantCulture)}%");
        }
        if (unique <= 1 && rowCount > 1) flags.Add("常量列");
        if (mixed) flags.Add("混合类型");
        if (kind == ColumnKind.Text && rowCount > 20 && unique > Math.Max(20, rowCount * 0.5)) flags.Add("高基数");

        cache = new ColumnCache { Numbers = numbers, Dates = dates, Bools = bools };

        return new ColumnProfile
        {
            Index = index,
            Name = name,
            Kind = kind,
            MissingCount = missing,
            MissingRate = missingRate,
            UniqueCount = unique,
            TopValues = topValues,
            Histogram = histogram,
            RangeText = rangeText,
            StatsText = statsText,
            Flags = flags,
            NumericMin = numMin,
            NumericMax = numMax,
            NumericAverage = numAvg,
            NumericMedian = numMedian,
        };
    }

    private static void Increment(Dictionary<string, int> freq, string key)
    {
        if (freq.TryGetValue(key, out int count)) freq[key] = count + 1;
        else freq[key] = 1;
    }

    private static int CompareFreq(KeyValuePair<string, int> a, KeyValuePair<string, int> b)
    {
        int c = b.Value.CompareTo(a.Value);
        if (c != 0) return c;
        return string.CompareOrdinal(a.Key, b.Key);
    }

    private static double MedianOfSorted(double[] sorted)
    {
        int n = sorted.Length;
        if (n == 0) return 0;
        int mid = n / 2;
        return (n & 1) == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2d;
    }

    private static double[] BuildNumericHistogram(List<double> values)
    {
        var hist = new double[12];
        if (values.Count == 0) return hist;
        double min = double.PositiveInfinity, max = double.NegativeInfinity;
        for (int i = 0; i < values.Count; i++)
        {
            double v = values[i];
            if (v < min) min = v;
            if (v > max) max = v;
        }
        var counts = new int[12];
        double span = max - min;
        if (span <= 0)
        {
            counts[0] = values.Count;
        }
        else
        {
            for (int i = 0; i < values.Count; i++)
            {
                int bin = (int)((values[i] - min) / span * 12d);
                if (bin < 0) bin = 0;
                if (bin > 11) bin = 11;
                counts[bin]++;
            }
        }
        return NormalizeBars(counts);
    }

    private static double[] BuildDateHistogram(List<DateTime> values)
    {
        var hist = new double[12];
        if (values.Count == 0) return hist;
        DateTime min = values[0], max = values[0];
        for (int i = 0; i < values.Count; i++)
        {
            DateTime d = values[i];
            if (d < min) min = d;
            if (d > max) max = d;
        }
        var counts = new int[12];
        double span = (max - min).TotalMilliseconds;
        if (span <= 0)
        {
            counts[0] = values.Count;
        }
        else
        {
            for (int i = 0; i < values.Count; i++)
            {
                int bin = (int)((values[i] - min).TotalMilliseconds / span * 12d);
                if (bin < 0) bin = 0;
                if (bin > 11) bin = 11;
                counts[bin]++;
            }
        }
        return NormalizeBars(counts);
    }

    private static double[] BuildCategoryHistogram(List<KeyValuePair<string, int>> sortedFreq)
    {
        var counts = new int[12];
        int k = Math.Min(12, sortedFreq.Count);
        int maxCount = 0;
        for (int i = 0; i < k; i++)
        {
            counts[i] = sortedFreq[i].Value;
            if (counts[i] > maxCount) maxCount = counts[i];
        }
        return NormalizeBars(counts);
    }

    private static double[] NormalizeBars(int[] counts)
    {
        var hist = new double[12];
        int maxCount = 0;
        for (int i = 0; i < 12; i++)
        {
            if (counts[i] > maxCount) maxCount = counts[i];
        }
        if (maxCount <= 0) return hist;
        for (int i = 0; i < 12; i++)
        {
            if (counts[i] <= 0) continue;
            double ratio = counts[i] / (double)maxCount;
            if (ratio < 0.08) ratio = 0.08;
            hist[i] = Math.Round(ratio, 4);
        }
        return hist;
    }

    private static int CountDuplicates(List<string[]> rows)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var sb = new StringBuilder();
        int duplicates = 0;
        for (int r = 0; r < rows.Count; r++)
        {
            string[] row = rows[r];
            sb.Clear();
            for (int c = 0; c < row.Length; c++)
            {
                if (c > 0) sb.Append('\u001F');
                string v = row[c] ?? "";
                sb.Append(v.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(v);
            }
            if (!seen.Add(sb.ToString())) duplicates++;
        }
        return duplicates;
    }

    private static int ComputeQuality(ColumnProfile[] profiles, int duplicateCount, int rowCount, int parseWarnings)
    {
        double penalty = 0;

        double missingPenalty = 0;
        int mixedCols = 0;
        int constantCols = 0;
        for (int i = 0; i < profiles.Length; i++)
        {
            ColumnProfile p = profiles[i];
            int per = (int)Math.Round(p.MissingRate * 15d, MidpointRounding.AwayFromZero);
            if (per > 12) per = 12;
            missingPenalty += per;
            for (int f = 0; f < p.Flags.Count; f++)
            {
                if (p.Flags[f] == "混合类型") mixedCols++;
                else if (p.Flags[f] == "常量列") constantCols++;
            }
        }
        if (missingPenalty > 30) missingPenalty = 30;
        penalty += missingPenalty;

        double dupRatio = rowCount > 0 ? duplicateCount / (double)rowCount : 0d;
        penalty += Math.Round(dupRatio * 20d, MidpointRounding.AwayFromZero);
        penalty += mixedCols * 4;
        penalty += constantCols * 2;
        penalty += Math.Min(parseWarnings, 5);

        int score = 100 - (int)Math.Round(penalty, MidpointRounding.AwayFromZero);
        return Math.Clamp(score, 0, 100);
    }
}
