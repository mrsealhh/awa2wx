using System;
using System.Globalization;

namespace AwaLens.Core;

/// <summary>单元格文本的类型解析辅助（全部使用 InvariantCulture，无异常抛出）。</summary>
internal static class CellParsers
{
    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd",
        "yyyy/M/d",
        "yyyy-M-d",
        "yyyy-MM-dd HH:mm",
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-dd HH:mm:ss.fff",
        "yyyy-MM-ddTHH:mm",
        "yyyy-MM-ddTHH:mm:ss",
        "yyyy-MM-ddTHH:mm:ss.fff",
        "yyyy-MM-ddTHH:mmZ",
        "yyyy-MM-ddTHH:mm:ssZ",
        "yyyy-MM-ddTHH:mm:ss.fffZ",
        "yyyy-M-d H:mm",
        "yyyy-M-d H:mm:ss",
        "yyyy-M-d HH:mm",
        "yyyy-M-d HH:mm:ss",
        "yyyy/M/d H:mm",
        "yyyy/M/d H:mm:ss",
        "yyyy/M/d HH:mm",
        "yyyy/M/d HH:mm:ss",
        "yyyy年M月d日",
        "yyyy年M月d日 H:mm",
        "yyyy年M月d日 HH:mm",
        "yyyy年M月d日 HH:mm:ss",
        // 扩展：2 个日期部分的年月（例如 2025-01），用于月度报表列。
        "yyyy-MM",
    ];

    public static bool IsBlank(string? raw) => string.IsNullOrWhiteSpace(raw);

    public static bool TryParseBool(string? raw, out bool value)
    {
        value = false;
        if (raw is null) return false;
        string s = raw.Trim();
        if (s.Length == 0) return false;
        if (s.Equals("true", StringComparison.OrdinalIgnoreCase) || s.Equals("yes", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("y", StringComparison.OrdinalIgnoreCase) || s == "是")
        {
            value = true;
            return true;
        }
        if (s.Equals("false", StringComparison.OrdinalIgnoreCase) || s.Equals("no", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("n", StringComparison.OrdinalIgnoreCase) || s == "否")
        {
            value = false;
            return true;
        }
        return false;
    }

    /// <summary>过滤值场景下的布尔解析：额外接受 1 / 0。</summary>
    public static bool TryParseBoolFilter(string? raw, out bool value)
    {
        if (TryParseBool(raw, out value)) return true;
        value = false;
        if (raw is null) return false;
        string s = raw.Trim();
        if (s == "1") { value = true; return true; }
        if (s == "0") { value = false; return true; }
        return false;
    }

    public static bool TryParseInteger(string? raw, out long value)
    {
        value = 0;
        if (raw is null) return false;
        string s = raw.Trim();
        if (s.Length == 0) return false;
        return long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    public static bool TryParseNumber(string? raw, out double value)
    {
        value = 0;
        if (raw is null) return false;
        string s = raw.Trim();
        if (s.Length == 0) return false;

        bool negative = false;
        if (s[0] == '+' || s[0] == '-')
        {
            negative = s[0] == '-';
            s = s.Substring(1).TrimStart();
        }
        if (s.Length > 0 && (s[0] == '¥' || s[0] == '￥' || s[0] == '$'))
        {
            s = s.Substring(1).TrimStart();
            if (s.Length > 0 && (s[0] == '+' || s[0] == '-'))
            {
                if (s[0] == '-') negative = !negative;
                s = s.Substring(1).TrimStart();
            }
        }
        if (s.Length == 0) return false;

        NumberStyles style = s.IndexOf(',') >= 0
            ? NumberStyles.Float | NumberStyles.AllowThousands
            : NumberStyles.Float;
        if (!double.TryParse(s, style, CultureInfo.InvariantCulture, out double parsed)) return false;
        if (double.IsNaN(parsed) || double.IsInfinity(parsed)) return false;
        value = negative ? -parsed : parsed;
        if (value == 0) value = 0; // 归一化 -0
        return true;
    }

    public static bool TryParseDate(string? raw, out DateTime value)
    {
        value = default;
        if (raw is null) return false;
        string s = raw.Trim();
        if (s.Length < 6) return false;
        // 必须存在日期分隔符，且至少包含 2 段数字（年月 / 月日），避免把普通数字误判为日期。
        if (s.IndexOf('-') < 0 && s.IndexOf('/') < 0 && s.IndexOf('年') < 0) return false;
        if (CountLeadingDigitGroups(s) < 2) return false;
        // AssumeUniversal + AdjustToUniversal：不做本地时区换算（带 Z 的文本也按字面时间解析）。
        return DateTime.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out value);
    }

    public static double ParseNumericCell(ColumnKind kind, string raw, out bool ok)
    {
        if (kind == ColumnKind.Integer)
        {
            if (TryParseInteger(raw, out long iv)) { ok = true; return iv; }
            ok = false;
            return double.NaN;
        }
        if (TryParseNumber(raw, out double dv)) { ok = true; return dv; }
        ok = false;
        return double.NaN;
    }

    public static bool MatchesKind(ColumnKind kind, string raw) => kind switch
    {
        ColumnKind.Integer => TryParseInteger(raw, out _),
        ColumnKind.Decimal => TryParseNumber(raw, out _),
        ColumnKind.Date => TryParseDate(raw, out _),
        ColumnKind.Boolean => TryParseBool(raw, out _),
        _ => true,
    };

    private static int CountLeadingDigitGroups(string s)
    {
        int groups = 0;
        bool inDigit = false;
        for (int i = 0; i < s.Length; i++)
        {
            if (char.IsAsciiDigit(s[i]))
            {
                if (!inDigit)
                {
                    groups++;
                    inDigit = true;
                    if (groups >= 2) return groups;
                }
            }
            else
            {
                inDigit = false;
            }
        }
        return groups;
    }
}
