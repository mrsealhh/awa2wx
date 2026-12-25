using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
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
    public List<string> CustomTags { get; init; } = new();
    public List<string> ClassNames { get; init; } = new();
    public int CSharpExpressions { get; init; }
    public int HelperCalls { get; init; }
    public string MigrationEstimate { get; set; } = "low";
    public List<string> MigrationNotes { get; set; } = new();
}

/// <summary>Machine-readable per-file audit entry emitted by <c>awa2wx analyze --json</c>.</summary>
public sealed class AuditFileEntry
{
    [JsonPropertyName("path")] public string Path { get; init; } = string.Empty;
    [JsonPropertyName("lines")] public int Lines { get; init; }
    [JsonPropertyName("elements")] public int Elements { get; init; }
    [JsonPropertyName("ifs")] public int Ifs { get; init; }
    [JsonPropertyName("foreaches")] public int Foreaches { get; init; }
    [JsonPropertyName("fors")] public int Fors { get; init; }
    [JsonPropertyName("events")] public int Events { get; init; }
    [JsonPropertyName("eventsByType")] public SortedDictionary<string, int> EventsByType { get; init; } = new(StringComparer.Ordinal);
    [JsonPropertyName("codeBlocks")] public int CodeBlocks { get; init; }
    [JsonPropertyName("keys")] public int Keys { get; init; }
    [JsonPropertyName("interpolations")] public int Interpolations { get; init; }
    [JsonPropertyName("csharpExpressions")] public int CSharpExpressions { get; init; }
    [JsonPropertyName("helperCalls")] public int HelperCalls { get; init; }
    [JsonPropertyName("lambdas")] public int Lambdas { get; init; }
    [JsonPropertyName("storeReferences")] public int StoreReferences { get; init; }
    [JsonPropertyName("lensTextReferences")] public int LensTextReferences { get; init; }
    [JsonPropertyName("tags")] public SortedDictionary<string, int> Tags { get; init; } = new(StringComparer.Ordinal);
    [JsonPropertyName("customTags")] public List<string> CustomTags { get; init; } = new();
    [JsonPropertyName("classNames")] public List<string> ClassNames { get; init; } = new();
    [JsonPropertyName("migrationEstimate")] public string MigrationEstimate { get; init; } = "low";
    [JsonPropertyName("migrationNotes")] public List<string> MigrationNotes { get; init; } = new();
}

public sealed class AuditSummary
{
    [JsonPropertyName("files")] public int Files { get; init; }
    [JsonPropertyName("lines")] public int Lines { get; init; }
    [JsonPropertyName("elements")] public int Elements { get; init; }
    [JsonPropertyName("ifs")] public int Ifs { get; init; }
    [JsonPropertyName("foreaches")] public int Foreaches { get; init; }
    [JsonPropertyName("fors")] public int Fors { get; init; }
    [JsonPropertyName("events")] public int Events { get; init; }
    [JsonPropertyName("codeBlocks")] public int CodeBlocks { get; init; }
    [JsonPropertyName("keys")] public int Keys { get; init; }
    [JsonPropertyName("interpolations")] public int Interpolations { get; init; }
    [JsonPropertyName("csharpExpressions")] public int CSharpExpressions { get; init; }
    [JsonPropertyName("helperCalls")] public int HelperCalls { get; init; }
    [JsonPropertyName("lambdas")] public int Lambdas { get; init; }
    [JsonPropertyName("storeReferences")] public int StoreReferences { get; init; }
    [JsonPropertyName("lensTextReferences")] public int LensTextReferences { get; init; }
    [JsonPropertyName("eventsByType")] public SortedDictionary<string, int> EventsByType { get; init; } = new(StringComparer.Ordinal);
    [JsonPropertyName("tags")] public SortedDictionary<string, int> Tags { get; init; } = new(StringComparer.Ordinal);
    [JsonPropertyName("customTags")] public List<string> CustomTags { get; init; } = new();
    [JsonPropertyName("classNames")] public List<string> ClassNames { get; init; } = new();
}

public sealed class AuditReport
{
    [JsonPropertyName("version")] public string Version { get; init; } = Awa2WxCompiler.Version;
    [JsonPropertyName("summary")] public AuditSummary Summary { get; init; } = new();
    [JsonPropertyName("files")] public List<AuditFileEntry> Files { get; init; } = new();
}

public static class ProjectAudit
{
    private static readonly Regex TagRegex = new(@"<([A-Za-z][A-Za-z0-9-]*)\b", RegexOptions.Compiled);
    private static readonly Regex ClassAttrRegex = new(@"class\s*=\s*(?:""([^""]*)""|'([^']*)')", RegexOptions.Compiled);
    private static readonly Regex HelperCallRegex = new(@"@([A-Za-z_][A-Za-z0-9_.]*)\s*\(", RegexOptions.Compiled);
    private static readonly HashSet<string> ControlDirectives = new(StringComparer.Ordinal)
    {
        "if", "else", "for", "foreach", "while", "switch", "code",
    };
    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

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

        var classNames = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Match match in ClassAttrRegex.Matches(markupOnly))
        {
            string raw = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
            // Skip dynamic class expressions (e.g. class="@(dark ? 'root dark' : 'root')").
            if (raw.IndexOfAny(new[] { '@', '{', '}', '(', ')', '?', '\'', ':' }) >= 0) continue;
            foreach (string token in raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                classNames.Add(token);
            }
        }

        int helperCalls = 0;
        foreach (Match match in HelperCallRegex.Matches(markupOnly))
        {
            if (ControlDirectives.Contains(match.Groups[1].Value)) continue;
            helperCalls++;
        }

        var audit = new MarkupAudit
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
            CustomTags = tags.Keys.Where(t => t.Length > 0 && char.IsUpper(t[0])).ToList(),
            ClassNames = classNames.ToList(),
            CSharpExpressions = Regex.Matches(markupOnly, @"@\(").Count,
            HelperCalls = helperCalls,
        };
        ApplyMigrationAssessment(audit);
        return audit;
    }

    private static void ApplyMigrationAssessment(MarkupAudit audit)
    {
        var notes = new List<string>();
        int score = 0;
        if (audit.Elements > 100) score += 2;
        else if (audit.Elements > 30) score += 1;
        int controls = audit.IfCount + audit.ForEachCount + audit.ForCount;
        if (controls > 15) score += 2;
        else if (controls > 0) score += 1;
        if (audit.CodeBlocks > 0)
        {
            score += 2;
            notes.Add("contains @code blocks; compile as a C# component (@namespace or explicit 'component').");
        }
        if (audit.Interpolations > 0)
        {
            notes.Add($"uses {audit.Interpolations} template expression site(s); C# pages require template lowering.");
        }
        if (audit.CSharpLambdaCount > 0)
        {
            score += 1;
            notes.Add($"contains {audit.CSharpLambdaCount} lambda(s); event lambdas lower to wrapper methods (some forms unsupported).");
        }
        if (audit.ForCount > 0)
        {
            score += 1;
            notes.Add($"uses @for {audit.ForCount} time(s); @for is unsupported in template lowering.");
        }
        if (audit.StoreReferences > 0)
        {
            score += 2;
            notes.Add($"references Store.* {audit.StoreReferences} time(s); needs data/state adaptation.");
        }
        if (audit.LensTextReferences > 0)
        {
            score += 2;
            notes.Add($"references LensText.* {audit.LensTextReferences} time(s); needs localization/text adaptation.");
        }
        if (audit.CustomTags.Count > 0)
        {
            notes.Add("uses custom component tag(s): " + string.Join(", ", audit.CustomTags) + ".");
        }
        if (notes.Count == 0)
        {
            notes.Add("no migration blockers detected by static signals.");
        }
        audit.MigrationNotes = notes;
        audit.MigrationEstimate = score >= 5 ? "high" : score >= 2 ? "medium" : "low";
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

    public static AuditFileEntry ToAuditEntry(string path, MarkupAudit audit)
    {
        return new AuditFileEntry
        {
            Path = path,
            Lines = audit.Lines,
            Elements = audit.Elements,
            Ifs = audit.IfCount,
            Foreaches = audit.ForEachCount,
            Fors = audit.ForCount,
            Events = audit.Events.Values.Sum(),
            EventsByType = new SortedDictionary<string, int>(audit.Events, StringComparer.Ordinal),
            CodeBlocks = audit.CodeBlocks,
            Keys = audit.KeyCount,
            Interpolations = audit.Interpolations,
            CSharpExpressions = audit.CSharpExpressions,
            HelperCalls = audit.HelperCalls,
            Lambdas = audit.CSharpLambdaCount,
            StoreReferences = audit.StoreReferences,
            LensTextReferences = audit.LensTextReferences,
            Tags = new SortedDictionary<string, int>(audit.Tags, StringComparer.Ordinal),
            CustomTags = new List<string>(audit.CustomTags),
            ClassNames = new List<string>(audit.ClassNames),
            MigrationEstimate = audit.MigrationEstimate,
            MigrationNotes = new List<string>(audit.MigrationNotes),
        };
    }

    public static AuditReport CreateReport(IEnumerable<(string Path, MarkupAudit Audit)> files)
    {
        var entries = new List<AuditFileEntry>();
        var tags = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var eventsByType = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var customTags = new SortedSet<string>(StringComparer.Ordinal);
        var classNames = new SortedSet<string>(StringComparer.Ordinal);
        int lines = 0, elements = 0, ifs = 0, foreaches = 0, fors = 0, events = 0, codeBlocks = 0, keys = 0, interpolations = 0;
        int csharpExpressions = 0, helperCalls = 0, lambdas = 0, storeReferences = 0, lensTextReferences = 0;
        foreach ((string path, MarkupAudit audit) in files)
        {
            AuditFileEntry entry = ToAuditEntry(path, audit);
            entries.Add(entry);
            lines += entry.Lines;
            elements += entry.Elements;
            ifs += entry.Ifs;
            foreaches += entry.Foreaches;
            fors += entry.Fors;
            events += entry.Events;
            codeBlocks += entry.CodeBlocks;
            keys += entry.Keys;
            interpolations += entry.Interpolations;
            csharpExpressions += entry.CSharpExpressions;
            helperCalls += entry.HelperCalls;
            lambdas += entry.Lambdas;
            storeReferences += entry.StoreReferences;
            lensTextReferences += entry.LensTextReferences;
            foreach (var pair in entry.Tags)
            {
                tags[pair.Key] = tags.TryGetValue(pair.Key, out int n) ? n + pair.Value : pair.Value;
            }
            foreach (var pair in entry.EventsByType)
            {
                eventsByType[pair.Key] = eventsByType.TryGetValue(pair.Key, out int n) ? n + pair.Value : pair.Value;
            }
            foreach (string tag in entry.CustomTags) customTags.Add(tag);
            foreach (string name in entry.ClassNames) classNames.Add(name);
        }
        return new AuditReport
        {
            Summary = new AuditSummary
            {
                Files = entries.Count,
                Lines = lines,
                Elements = elements,
                Ifs = ifs,
                Foreaches = foreaches,
                Fors = fors,
                Events = events,
                CodeBlocks = codeBlocks,
                Keys = keys,
                Interpolations = interpolations,
                CSharpExpressions = csharpExpressions,
                HelperCalls = helperCalls,
                Lambdas = lambdas,
                StoreReferences = storeReferences,
                LensTextReferences = lensTextReferences,
                EventsByType = eventsByType,
                Tags = tags,
                CustomTags = customTags.ToList(),
                ClassNames = classNames.ToList(),
            },
            Files = entries,
        };
    }

    public static string ToJson(AuditReport report)
    {
        return JsonSerializer.Serialize(report, ReportJsonOptions);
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
