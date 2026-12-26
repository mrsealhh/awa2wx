using System;
using System.Globalization;

namespace AwaLens.Core;

internal static class LensTextImpl
{
    private const double Yi = 100_000_000d;
    private const double WanForNumber = 10_000_000d;
    private const double Wan = 10_000d;

    /// <summary>千分位数字；|x| ≥ 1 亿 → 「亿」，|x| ≥ 1000 万 → 「万」，其余使用 N2 并去掉多余的 0。</summary>
    public static string Number(double value)
    {
        if (double.IsNaN(value)) return "—";
        if (double.IsPositiveInfinity(value)) return "∞";
        if (double.IsNegativeInfinity(value)) return "-∞";

        double abs = Math.Abs(value);
        if (abs >= Yi)
        {
            return TrimZero((value / Yi).ToString("0.##", CultureInfo.InvariantCulture)) + "亿";
        }
        if (abs >= WanForNumber)
        {
            return TrimZero((value / Wan).ToString("0.##", CultureInfo.InvariantCulture)) + "万";
        }
        string text = value.ToString("N2", CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.');
        if (text == "-0" || text.Length == 0) return "0";
        return text;
    }

    /// <summary>紧凑数字：1.2万、3.45亿、128.5。</summary>
    public static string Compact(double value)
    {
        if (double.IsNaN(value)) return "—";
        if (double.IsPositiveInfinity(value)) return "∞";
        if (double.IsNegativeInfinity(value)) return "-∞";

        double abs = Math.Abs(value);
        if (abs >= Yi) return TrimZero((value / Yi).ToString("0.##", CultureInfo.InvariantCulture)) + "亿";
        if (abs >= Wan) return TrimZero((value / Wan).ToString("0.##", CultureInfo.InvariantCulture)) + "万";
        return TrimZero(value.ToString("0.##", CultureInfo.InvariantCulture));
    }

    /// <summary>比例转百分比文本，例如 0.1234 → 「12.3%」。</summary>
    public static string Percent(double ratio)
    {
        if (double.IsNaN(ratio)) return "—";
        if (double.IsPositiveInfinity(ratio)) return "∞";
        if (double.IsNegativeInfinity(ratio)) return "-∞";
        if (ratio == 0) return "0%";
        return TrimZero((ratio * 100d).ToString("0.#", CultureInfo.InvariantCulture)) + "%";
    }

    private static string TrimZero(string text)
    {
        if (text == "-0" || text.Length == 0) return "0";
        return text;
    }
}
