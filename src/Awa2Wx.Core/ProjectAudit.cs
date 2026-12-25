using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Awa2Wx.Core;

public sealed class MarkupAudit
{
    public int Lines { get; init; }
    public int Elements { get; init; }
    public SortedDictionary<string, int> Tags { get; init; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> Events { get; init; } = new(StringComparer.Ordinal);
    public int IfCount { get; init; }
    public int ForEachCount { get; init; }
    public int ForCount { get; init; }
    public int CodeBlocks { get; init; }
    public int KeyCount { get; init; }
    public int Interpolations { get; init; }
    public int CSharpLambdaCount { get; init; }
    public int StoreReferences { get; init; }
    public int LensTextReferences { get; init; }
}

public static class ProjectAudit
{
    private static readonly Regex TagRegex = new(@"<([A-Za-z][A-Za-z0-9-]*)\b", RegexOptions.Compiled);

    public static MarkupAudit AnalyzeMarkup(string source)
    {
        string markupOnly = StripCodeBlock(source);
        var tags = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (Match match in TagRegex.Matches(markupOnly))
        {
            string tag = match.Groups[1].Value;
            if (tag == "if" || tag == "else" || tag == "foreach") continue;
            tags[tag] = tags.TryGetValue(tag, out int n) ? n + 1 : 1;
        }

        var events = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (Match match in Regex.Matches(markupOnly, @"@on([A-Za-z]+)"))
        {
            string key = "@on" + match.Groups[1].Value;
            events[key] = events.TryGetValue(key, out int n) ? n + 1 : 1;
        }

        return new MarkupAudit
        {
            Lines = source.Split('\n').Length,
            Elements = tags.Values.Sum(),
            Tags = tags,
            Events = events,
            IfCount = Regex.Matches(markupOnly, @"@if\s*\(").Count,
            ForEachCount = Regex.Matches(markupOnly, @"@foreach\s*\(").Count,
            ForCount = Regex.Matches(markupOnly, @"@for\s*\(").Count,
            CodeBlocks = Regex.Matches(source, @"@code\s*\{").Count,
            KeyCount = Regex.Matches(markupOnly, @"@key\s*=").Count,
            Interpolations = Regex.Matches(markupOnly, @"@(?:\(|[A-Za-z_])").Count,
            CSharpLambdaCount = Regex.Matches(source, @"=>").Count,
            StoreReferences = Regex.Matches(source, @"\bStore\.").Count,
            LensTextReferences = Regex.Matches(source, @"\bLensText\.").Count,
        };
    }

    private static string StripCodeBlock(string source)
    {
        Match match = Regex.Match(source, @"@code\s*\{");
        if (!match.Success) return source;
        int start = match.Index;
        int i = match.Index + match.Length - 1;
        int depth = 0;
        char quote = '\0';
        for (; i < source.Length; i++)
        {
            char c = source[i];
            if (quote != '\0')
            {
                if (c == '\\') { i++; continue; }
                if (c == quote) quote = '\0';
                continue;
            }
            if (c == '\'' || c == '"') { quote = c; continue; }
            if (c == '{') depth++;
            else if (c == '}')
            {
                depth--;
                if (depth == 0) { i++; break; }
            }
        }
        string removed = source.Substring(start, i - start);
        string blank = Regex.Replace(removed, @"[^\n]", " ");
        return source.Substring(0, start) + blank + source.Substring(Math.Min(i, source.Length));
    }

    public static string FormatMarkupAudit(string name, MarkupAudit a)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"- **{name}**：{a.Lines} 行，{a.Elements} 个元素；`@if` {a.IfCount}、`@foreach` {a.ForEachCount}、`@for` {a.ForCount}、`@code` 块 {a.CodeBlocks}、`@key` {a.KeyCount}、插值 {a.Interpolations}");
        sb.AppendLine("  - 标签：" + string.Join("、", a.Tags.Select(p => $"{p.Key}×{p.Value}")));
        sb.AppendLine("  - 事件：" + (a.Events.Count == 0 ? "无" : string.Join("、", a.Events.Select(p => $"{p.Key}×{p.Value}"))));
        sb.AppendLine($"  - C# 依赖信号：`Store.*` {a.StoreReferences} 处、`LensText.*` {a.LensTextReferences} 处、lambda `=>` {a.CSharpLambdaCount} 处");
        return sb.ToString();
    }

    public static Dictionary<string, int> CssFeatureCounts(string css)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["::-webkit-*"] = Regex.Matches(css, @"::-webkit-").Count,
            [":hover"] = Regex.Matches(css, @":hover\b").Count,
            [":root"] = Regex.Matches(css, @":root\b").Count,
            ["var(--*)"] = Regex.Matches(css, @"var\(--").Count,
            ["px"] = Regex.Matches(css, @"\dpx\b").Count,
            ["@import"] = Regex.Matches(css, @"@import\b").Count,
            ["@theme"] = Regex.Matches(css, @"@theme\b").Count,
            ["@media"] = Regex.Matches(css, @"@media\b").Count,
            ["@keyframes"] = Regex.Matches(css, @"@keyframes\b").Count,
            ["@container"] = Regex.Matches(css, @"@container\b").Count,
            ["grid-template"] = Regex.Matches(css, @"grid-template").Count,
            ["backdrop-filter"] = Regex.Matches(css, @"backdrop-filter").Count,
        };
        return counts;
    }
}
