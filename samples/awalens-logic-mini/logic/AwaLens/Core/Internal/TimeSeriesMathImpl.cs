using System;
using System.Collections.Generic;

namespace AwaLens.Core;

internal static class TimeSeriesMathImpl
{
    private const double Eps = 1e-12;

    private static bool TryValue(double? maybe, out double value)
    {
        if (maybe.HasValue && !double.IsNaN(maybe.Value))
        {
            value = maybe.Value;
            return true;
        }
        value = 0;
        return false;
    }

    public static double[] Normalize(IReadOnlyList<double?> values, SeriesNormalize mode)
    {
        if (values is null || values.Count == 0) return [];
        int n = values.Count;
        var result = new double[n];

        if (mode == SeriesNormalize.Raw)
        {
            for (int i = 0; i < n; i++) result[i] = values[i] ?? double.NaN;
            return result;
        }

        int count = 0;
        double sum = 0, min = double.PositiveInfinity, max = double.NegativeInfinity;
        for (int i = 0; i < n; i++)
        {
            if (!TryValue(values[i], out double v)) continue;
            count++;
            sum += v;
            if (v < min) min = v;
            if (v > max) max = v;
        }

        if (count == 0)
        {
            for (int i = 0; i < n; i++) result[i] = double.NaN;
            return result;
        }

        if (mode == SeriesNormalize.MinMax)
        {
            double range = max - min;
            bool constant = range <= Eps;
            for (int i = 0; i < n; i++)
            {
                if (!TryValue(values[i], out double v))
                {
                    result[i] = double.NaN;
                    continue;
                }
                result[i] = constant ? 50d : (v - min) / range * 100d;
            }
            return result;
        }

        // ZScore：总体标准差。
        double mean = sum / count;
        double sq = 0;
        for (int i = 0; i < n; i++)
        {
            if (!TryValue(values[i], out double v)) continue;
            double d = v - mean;
            sq += d * d;
        }
        double std = Math.Sqrt(sq / count);
        bool zeroStd = std <= Eps;
        for (int i = 0; i < n; i++)
        {
            if (!TryValue(values[i], out double v))
            {
                result[i] = double.NaN;
                continue;
            }
            result[i] = zeroStd ? 0d : (v - mean) / std;
        }
        return result;
    }

    public static double? Pearson(IReadOnlyList<double?> a, IReadOnlyList<double?> b, out int samples)
    {
        samples = 0;
        if (a is null || b is null) return null;
        int len = Math.Min(a.Count, b.Count);
        if (len <= 0) return null;

        int n = 0;
        double sx = 0, sy = 0;
        for (int i = 0; i < len; i++)
        {
            if (!TryValue(a[i], out double x) || !TryValue(b[i], out double y)) continue;
            n++;
            sx += x;
            sy += y;
        }
        samples = n;
        if (n < 3) return null;

        double mx = sx / n;
        double my = sy / n;
        double sxx = 0, syy = 0, sxy = 0;
        for (int i = 0; i < len; i++)
        {
            if (!TryValue(a[i], out double x) || !TryValue(b[i], out double y)) continue;
            double dx = x - mx;
            double dy = y - my;
            sxx += dx * dx;
            syy += dy * dy;
            sxy += dx * dy;
        }
        double denom = Math.Sqrt(sxx * syy);
        if (double.IsNaN(denom) || denom <= Eps) return null;
        double r = sxy / denom;
        if (double.IsNaN(r)) return null;
        if (r > 1d) r = 1d;
        else if (r < -1d) r = -1d;
        return r;
    }

    public static double Overlap(IReadOnlyList<double?> a, IReadOnlyList<double?> b, out int samples)
    {
        samples = 0;
        if (a is null || b is null) return 0d;
        int len = Math.Min(a.Count, b.Count);
        if (len <= 0) return 0d;

        int n = 0;
        double minA = double.PositiveInfinity, maxA = double.NegativeInfinity;
        double minB = double.PositiveInfinity, maxB = double.NegativeInfinity;
        for (int i = 0; i < len; i++)
        {
            if (!TryValue(a[i], out double x) || !TryValue(b[i], out double y)) continue;
            n++;
            if (x < minA) minA = x;
            if (x > maxA) maxA = x;
            if (y < minB) minB = y;
            if (y > maxB) maxB = y;
        }
        samples = n;
        if (n < 2) return 0d;

        double rangeA = maxA - minA;
        double rangeB = maxB - minB;
        bool constA = rangeA <= Eps;
        bool constB = rangeB <= Eps;
        if (constA && constB) return 1d;
        if (constA || constB) return 0d;

        double sumDiff = 0;
        for (int i = 0; i < len; i++)
        {
            if (!TryValue(a[i], out double x) || !TryValue(b[i], out double y)) continue;
            double pa = (x - minA) / rangeA;
            double pb = (y - minB) / rangeB;
            sumDiff += Math.Abs(pa - pb);
        }
        double overlap = 1d - sumDiff / n;
        if (overlap < 0d) overlap = 0d;
        else if (overlap > 1d) overlap = 1d;
        return overlap;
    }

    public static IReadOnlyList<SimilarityEntry> Compare(IReadOnlyList<(string Label, IReadOnlyList<double?> Values)> lines)
    {
        if (lines is null || lines.Count < 2) return [];
        var result = new List<SimilarityEntry>();
        for (int i = 0; i < lines.Count; i++)
        {
            IReadOnlyList<double?> a = lines[i].Values ?? Array.Empty<double?>();
            for (int j = i + 1; j < lines.Count; j++)
            {
                IReadOnlyList<double?> b = lines[j].Values ?? Array.Empty<double?>();
                double? corr = Pearson(a, b, out int samples);
                double overlap = Overlap(a, b, out _);
                result.Add(new SimilarityEntry(
                    lines[i].Label ?? string.Empty,
                    lines[j].Label ?? string.Empty,
                    corr,
                    overlap,
                    samples));
            }
        }
        return result;
    }
}
