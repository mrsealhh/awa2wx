using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AwaLens.Core;

internal sealed class ParsedTable
{
    public string[] Columns { get; init; } = [];
    public List<string[]> Rows { get; init; } = [];
    public int ParseWarnings { get; init; }
}

/// <summary>RFC 4180 容错 CSV 解析：引号字段、"" 转义、嵌入换行、CRLF/LF/CR、分隔符自动识别。</summary>
internal static class CsvParser
{
    private static readonly char[] Candidates = [',', '\t', ';', '|'];

    public static ParsedTable ParseTable(string text, int maxRows)
    {
        char delimiter = DetectDelimiter(text);
        var records = Tokenize(text, delimiter);
        return ParseRecords(records, maxRows);
    }

    /// <summary>把已解析的原始记录（工作簿网格 / CSV 记录）按统一规则生成表头与数据行。</summary>
    public static ParsedTable ParseRecords(IReadOnlyList<string[]> records, int maxRows)
    {
        int headerIndex = -1;
        for (int i = 0; i < records.Count; i++)
        {
            if (!IsAllEmpty(records[i]))
            {
                headerIndex = i;
                break;
            }
        }
        if (headerIndex < 0)
        {
            throw new CsvImportException("没有可解析的内容，请确认第一行是表头、其后至少包含一行数据。");
        }

        string[] columns = BuildHeaders(records[headerIndex]);
        int colCount = columns.Length;
        var rows = new List<string[]>();
        int warnings = 0;

        for (int i = headerIndex + 1; i < records.Count; i++)
        {
            string[] rec = records[i];
            if (IsAllEmpty(rec)) continue;
            if (rec.Length > colCount) warnings++;
            else if (rec.Length < colCount) warnings++;

            var row = new string[colCount];
            for (int c = 0; c < colCount; c++)
            {
                row[c] = c < rec.Length ? rec[c] : "";
            }
            rows.Add(row);
            if (rows.Count > maxRows)
            {
                throw new CsvImportException($"数据行数超过 20万行 上限（最多 {maxRows.ToString("N0", CultureInfo.InvariantCulture)} 行，即 200000 行），请先筛选或拆分后再导入。");
            }
        }

        if (rows.Count == 0)
        {
            throw new CsvImportException("没有找到数据行，请确认第一行是表头、其后至少包含一行数据。");
        }

        return new ParsedTable { Columns = columns, Rows = rows, ParseWarnings = warnings };
    }

    private static bool IsAllEmpty(string[] record)
    {
        for (int i = 0; i < record.Length; i++)
        {
            if (!string.IsNullOrWhiteSpace(record[i])) return false;
        }
        return true;
    }

    private static string[] BuildHeaders(string[] raw)
    {
        int n = raw.Length;
        var headers = new string[n];
        var used = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < n; i++)
        {
            string baseName = (raw[i] ?? "").Trim();
            if (baseName.Length == 0)
            {
                baseName = "列" + (i + 1).ToString(CultureInfo.InvariantCulture);
            }
            string candidate = baseName;
            int suffix = 2;
            while (!used.Add(candidate))
            {
                candidate = baseName + "_" + suffix.ToString(CultureInfo.InvariantCulture);
                suffix++;
            }
            headers[i] = candidate;
        }
        return headers;
    }

    /// <summary>统计前 ~20 行（引号外）各候选分隔符出现情况，选「出现行数最多，其次总次数最多」者。</summary>
    public static char DetectDelimiter(string text)
    {
        const int maxLines = 20;
        var linesWith = new int[Candidates.Length];
        var totals = new int[Candidates.Length];
        var current = new int[Candidates.Length];
        int lines = 0;
        bool inQuotes = false;
        bool hasContent = false;

        void FinishLine()
        {
            for (int k = 0; k < Candidates.Length; k++)
            {
                if (current[k] > 0)
                {
                    linesWith[k]++;
                    totals[k] += current[k];
                }
                current[k] = 0;
            }
            lines++;
            hasContent = false;
        }

        for (int i = 0; i < text.Length && lines < maxLines; i++)
        {
            char c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') i++;
                    else inQuotes = false;
                }
                continue;
            }
            if (c == '"')
            {
                inQuotes = true;
                hasContent = true;
                continue;
            }
            if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                FinishLine();
                continue;
            }
            hasContent = true;
            for (int k = 0; k < Candidates.Length; k++)
            {
                if (c == Candidates[k])
                {
                    current[k]++;
                    break;
                }
            }
        }
        if (hasContent && lines < maxLines) FinishLine();

        int best = 0;
        for (int k = 1; k < Candidates.Length; k++)
        {
            if (linesWith[k] > linesWith[best] || (linesWith[k] == linesWith[best] && totals[k] > totals[best]))
            {
                best = k;
            }
        }
        return Candidates[best];
    }

    private static List<string[]> Tokenize(string text, char delimiter)
    {
        var records = new List<string[]>();
        var fields = new List<string>();
        int i = 0;
        int n = text.Length;

        if (n == 0) return records;

        while (true)
        {
            // 字段前允许有空格（不跳过制表符 —— 制表符可能是分隔符）。
            int j = i;
            while (j < n && text[j] == ' ' && delimiter != ' ') j++;

            if (j < n && text[j] == '"')
            {
                i = j + 1;
                var sb = new StringBuilder();
                while (i < n)
                {
                    char c = text[i];
                    if (c == '"')
                    {
                        if (i + 1 < n && text[i + 1] == '"')
                        {
                            sb.Append('"');
                            i += 2;
                            continue;
                        }
                        i++; // 结束引号
                        break;
                    }
                    sb.Append(c);
                    i++;
                }
                // 结束引号后到分隔符/换行之间的杂散字符保留（容错），但忽略空格。
                while (i < n && text[i] != delimiter && text[i] != '\r' && text[i] != '\n')
                {
                    if (text[i] != ' ') sb.Append(text[i]);
                    i++;
                }
                fields.Add(sb.ToString());
            }
            else
            {
                i = j;
                int start = i;
                while (i < n && text[i] != delimiter && text[i] != '\r' && text[i] != '\n') i++;
                fields.Add(text.Substring(start, i - start).Trim());
            }

            if (i < n && text[i] == delimiter)
            {
                i++;
                continue;
            }

            records.Add(fields.ToArray());
            fields.Clear();

            if (i >= n) break;
            if (text[i] == '\r')
            {
                i++;
                if (i < n && text[i] == '\n') i++;
            }
            else if (text[i] == '\n')
            {
                i++;
            }
            if (i >= n) break;
        }

        return records;
    }
}
