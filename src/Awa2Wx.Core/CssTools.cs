using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Awa2Wx.Core;

public sealed record CssRule(string Selector, string Body);

public sealed record AtRule(string Header, string Raw);

public sealed class CssAnalysis
{
    public int TotalRules { get; init; }
    public int KeptRules { get; init; }
    public int TokenRules { get; init; }
    public int KeyframesKept { get; init; }
    public Dictionary<string, int> AtRuleCounts { get; init; } = new(StringComparer.Ordinal);
    public string TokensCss { get; init; } = string.Empty;
    public string SharedCss { get; init; } = string.Empty;
    public HashSet<string> MatchedClasses { get; init; } = new(StringComparer.Ordinal);
    public int PxUnitCount { get; init; }
    public int VarUsageCount { get; init; }
}

/// <summary>
/// Small, dependency-free CSS tooling for the spike:
/// - audits the real AwaLens app.css
/// - extracts design tokens (:root / .lens-root / .lens-root.dark)
/// - extracts only the real rules whose classes are reachable from generated WXML
/// - keeps the keyframes referenced by those rules
/// </summary>
public static class CssTools
{
    private static readonly Regex CommentRegex = new(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.Compiled);

    public static CssAnalysis Analyze(string css, HashSet<string> usedClasses)
    {
        string stripped = CommentRegex.Replace(css, string.Empty);
        var rules = new List<CssRule>();
        var atRules = new List<AtRule>();
        var atCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        int i = 0;
        while (i < stripped.Length)
        {
            while (i < stripped.Length && char.IsWhiteSpace(stripped[i])) i++;
            if (i >= stripped.Length) break;
            if (stripped[i] == '@')
            {
                int start = i;
                int nameEnd = i + 1;
                while (nameEnd < stripped.Length && (char.IsLetterOrDigit(stripped[nameEnd]) || stripped[nameEnd] == '-')) nameEnd++;
                string name = "@" + stripped.Substring(i + 1, nameEnd - i - 1);
                atCounts[name] = atCounts.TryGetValue(name, out int count) ? count + 1 : 1;
                int semicolon = FindTopLevel(stripped, i, ';');
                int brace = FindTopLevel(stripped, i, '{');
                if (semicolon >= 0 && (brace < 0 || semicolon < brace))
                {
                    i = semicolon + 1;
                    continue;
                }
                if (brace < 0) break;
                int close = FindMatchingBrace(stripped, brace);
                if (close < 0) break;
                atRules.Add(new AtRule(stripped.Substring(start, brace - start).Trim(), stripped.Substring(start, close - start + 1)));
                i = close + 1;
                continue;
            }
            int open = FindTopLevel(stripped, i, '{');
            if (open < 0) break;
            string selector = stripped.Substring(i, open - i).Trim();
            int end = FindMatchingBrace(stripped, open);
            if (end < 0) break;
            string body = stripped.Substring(open + 1, end - open - 1).Trim();
            rules.Add(new CssRule(selector, body));
            i = end + 1;
        }

        var tokens = new StringBuilder();
        var shared = new StringBuilder();
        var matchedClasses = new HashSet<string>(StringComparer.Ordinal);
        int tokenRules = 0;
        int keptRules = 0;
        var referencedAnimations = new HashSet<string>(StringComparer.Ordinal);

        foreach (CssRule rule in rules)
        {
            var selectors = SplitSelectors(rule.Selector);
            bool isTokenRule = IsTokenRule(rule.Body);
            if (isTokenRule)
            {
                tokenRules++;
                var transformed = new List<string>();
                foreach (string sel in selectors)
                {
                    string s = sel.Trim();
                    if (s.Length == 0 || s == "*" || s.Contains("::-webkit", StringComparison.Ordinal)) continue;
                    if (s == ":root") transformed.Add("page");
                    else if (!s.StartsWith("html", StringComparison.Ordinal) && !s.StartsWith("body", StringComparison.Ordinal)) transformed.Add(s);
                }
                if (transformed.Count > 0)
                {
                    tokens.Append(string.Join(",\n", transformed)).Append(" {\n").Append(IndentBody(rule.Body)).Append("\n}\n\n");
                }
                continue;
            }

            var keptSelectors = new List<string>();
            foreach (string rawSel in selectors)
            {
                string sel = rawSel.Trim();
                if (sel.Length == 0 || sel == "*" || sel.Contains("::-webkit", StringComparison.Ordinal)) continue;
                if (sel.Contains(":root", StringComparison.Ordinal)) continue;
                if (sel.StartsWith("html", StringComparison.Ordinal) || sel.StartsWith("body", StringComparison.Ordinal)) continue;
                var classes = Regex.Matches(sel, @"\.([A-Za-z_][A-Za-z0-9_-]*)").Select(m => m.Groups[1].Value).ToList();
                if (classes.Count == 0) continue;
                if (classes.Any(usedClasses.Contains))
                {
                    keptSelectors.Add(sel);
                    foreach (string c in classes) matchedClasses.Add(c);
                }
            }
            if (keptSelectors.Count == 0) continue;

            keptRules++;
            shared.Append(string.Join(",\n", keptSelectors)).Append(" {\n").Append(IndentBody(rule.Body)).Append("\n}\n\n");
            foreach (Match m in Regex.Matches(rule.Body, @"animation(?:-name)?\s*:\s*([^;]+)"))
            {
                foreach (string token in m.Groups[1].Value.Split(new[] { ' ', ',', '\t', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (Regex.IsMatch(token, @"^[A-Za-z_][A-Za-z0-9_-]*$") && token != "none" && !char.IsDigit(token[0]))
                    {
                        referencedAnimations.Add(token);
                    }
                }
            }
        }

        int keyframesKept = 0;
        var keyframes = new StringBuilder();
        foreach (AtRule at in atRules)
        {
            var match = Regex.Match(at.Header, @"^@(?:-webkit-)?keyframes\s+([A-Za-z_][A-Za-z0-9_-]*)");
            if (match.Success && referencedAnimations.Contains(match.Groups[1].Value))
            {
                keyframesKept++;
                keyframes.Append(at.Raw).Append("\n\n");
            }
        }

        return new CssAnalysis
        {
            TotalRules = rules.Count,
            KeptRules = keptRules,
            TokenRules = tokenRules,
            KeyframesKept = keyframesKept,
            AtRuleCounts = atCounts,
            TokensCss = tokens.ToString().TrimEnd(),
            SharedCss = (keyframes.ToString() + shared.ToString()).TrimEnd(),
            MatchedClasses = matchedClasses,
            PxUnitCount = Regex.Matches(stripped, @"\dpx\b").Count,
            VarUsageCount = Regex.Matches(stripped, @"var\(--").Count,
        };
    }

    /// <summary>
    /// A token rule is a top-level rule whose declarations are all CSS custom properties
    /// (e.g. <c>:root { --paper: ... }</c> or <c>.theme.dark { --paper: ... }</c>).
    /// These blocks are global design tokens and are emitted into app.wxss.
    /// </summary>
    private static bool IsTokenRule(string body)
    {
        bool any = false;
        foreach (string declaration in body.Split(';'))
        {
            string trimmed = declaration.Trim();
            if (trimmed.Length == 0) continue;
            any = true;
            if (!trimmed.StartsWith("--", StringComparison.Ordinal)) return false;
            if (trimmed.IndexOf(':') < 0) return false;
        }
        return any;
    }

    private static List<string> SplitSelectors(string selectorList)
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        int depth = 0;
        char quote = '\0';
        foreach (char c in selectorList)
        {
            if (quote != '\0')
            {
                sb.Append(c);
                if (c == quote) quote = '\0';
                continue;
            }
            if (c == '\'' || c == '"') { quote = c; sb.Append(c); continue; }
            if (c == '(' || c == '[') depth++;
            else if (c == ')' || c == ']') depth--;
            if (c == ',' && depth == 0)
            {
                list.Add(sb.ToString().Trim());
                sb.Clear();
                continue;
            }
            sb.Append(c);
        }
        if (sb.Length > 0) list.Add(sb.ToString().Trim());
        return list;
    }

    private static string IndentBody(string body)
    {
        return string.Join("\n", body.Split('\n').Select(line => "  " + line.Trim()));
    }

    private static int FindTopLevel(string text, int start, char target)
    {
        int depth = 0;
        char quote = '\0';
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0')
            {
                if (c == '\\') { i++; continue; }
                if (c == quote) quote = '\0';
                continue;
            }
            if (c == '\'' || c == '"') { quote = c; continue; }
            if (c == '(' || c == '[') depth++;
            else if (c == ')' || c == ']') depth--;
            else if (c == target && depth == 0) return i;
        }
        return -1;
    }

    private static int FindMatchingBrace(string text, int openIndex)
    {
        int depth = 0;
        char quote = '\0';
        for (int i = openIndex; i < text.Length; i++)
        {
            char c = text[i];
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
                if (depth == 0) return i;
            }
        }
        return -1;
    }

    public static string ToPreviewCss(string wxss)
    {
        // WXSS uses the page type selector; the browser preview maps it to body.
        string preview = Regex.Replace(wxss, @"(?<![-\w.#])page(?=\s*[,{])", "body");
        // The preview shim renders WXML components as standard HTML (view->div, text->span,
        // image->img, scroll-view->div). Map component type selectors too so CSS that styles
        // view/text/image (common in AwAUI-migrated stylesheets) applies to the preview DOM.
        preview = Regex.Replace(preview, @"(?<![-\w.#])scroll-view(?=\s*[,{.:>])", "div");
        preview = Regex.Replace(preview, @"(?<![-\w.#])view(?=\s*[,{.:>])", "div");
        preview = Regex.Replace(preview, @"(?<![-\w.#])text(?=\s*[,{.:>])", "span");
        preview = Regex.Replace(preview, @"(?<![-\w.#])image(?=\s*[,{.:>])", "img");
        return preview;
    }
}
