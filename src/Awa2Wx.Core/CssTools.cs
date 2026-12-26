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
    /// <summary>Non-fatal CSS extraction diagnostics (e.g. unsupported at-rules that were skipped).</summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; init; } = Array.Empty<Diagnostic>();
}

/// <summary>
/// Small, dependency-free CSS tooling for the spike:
/// - audits the real AwaLens app.css
/// - extracts design tokens (:root / .lens-root / .lens-root.dark)
/// - flattens nested CSS rules and nested/top-level @media blocks into standard WXSS selectors
/// - extracts only the real rules whose classes are reachable from generated WXML
/// - keeps the keyframes referenced by those rules
/// </summary>
public static class CssTools
{
    public const string UnsupportedAtRuleDiagnosticCode = "css-unsupported-at-rule";

    private static readonly Regex CommentRegex = new(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex KeyframesHeaderRegex = new(@"^@(?:-webkit-)?keyframes\s+([A-Za-z_][A-Za-z0-9_-]*)", RegexOptions.Compiled);

    public static CssAnalysis Analyze(string css, HashSet<string> usedClasses)
    {
        string stripped = CommentRegex.Replace(css, string.Empty);
        var root = new CssRootBlock();
        ParseContent(stripped, 0, stripped.Length, root);

        var ctx = new AnalyzeContext(usedClasses);
        ctx.Outputs.AddRange(ProcessChildren(root, null, topLevel: true, ctx));

        int keyframesKept = 0;
        var keyframes = new StringBuilder();
        foreach (KeyframeEntry keyframe in ctx.Keyframes)
        {
            if (ctx.ReferencedAnimations.Contains(keyframe.Name))
            {
                keyframesKept++;
                keyframes.Append(keyframe.Raw).Append("\n\n");
            }
        }

        string sharedBody = string.Join("\n\n", ctx.Outputs.Select(o => RenderOutput(o, string.Empty)));

        return new CssAnalysis
        {
            TotalRules = ctx.TotalRules,
            KeptRules = ctx.KeptRules,
            TokenRules = ctx.TokenRules,
            KeyframesKept = keyframesKept,
            AtRuleCounts = ctx.AtRuleCounts,
            TokensCss = ctx.Tokens.ToString().TrimEnd(),
            SharedCss = (keyframes.ToString() + sharedBody).TrimEnd(),
            MatchedClasses = ctx.MatchedClasses,
            PxUnitCount = Regex.Matches(stripped, @"\dpx\b").Count,
            VarUsageCount = Regex.Matches(stripped, @"var\(--").Count,
            Diagnostics = ctx.Diagnostics,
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

    private static List<string> CombineSelectors(List<string> parents, List<string> children)
    {
        var combined = new List<string>();
        foreach (string rawChild in children)
        {
            string child = rawChild.Trim();
            if (child.Length == 0) continue;
            if (parents.Count == 0)
            {
                combined.Add(child);
                continue;
            }
            foreach (string rawParent in parents)
            {
                string parent = rawParent.Trim();
                if (parent.Length == 0) continue;
                if (child.Contains('&', StringComparison.Ordinal))
                {
                    combined.Add(child.Replace("&", parent, StringComparison.Ordinal));
                }
                else
                {
                    combined.Add(parent + " " + child);
                }
            }
        }
        return combined;
    }

    private static List<string> FilterSelectors(List<string> selectors, HashSet<string> usedClasses, HashSet<string> matchedClasses)
    {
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
        return keptSelectors;
    }

    private static void EmitTokens(StringBuilder tokens, string selectorList, string body)
    {
        var selectors = SplitSelectors(selectorList);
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
            tokens.Append(string.Join(",\n", transformed)).Append(" {\n").Append(IndentBody(body, string.Empty)).Append("\n}\n\n");
        }
    }

    private static string IndentBody(string body, string indent)
    {
        return string.Join("\n", body.Split('\n').Select(line => indent + "  " + line.Trim()));
    }

    private static List<CssOutput> ProcessChildren(CssBlock container, List<string>? parentSelectors, bool topLevel, AnalyzeContext ctx)
    {
        var outputs = new List<CssOutput>();
        foreach (CssNode child in container.Children)
        {
            if (child is CssStyleNode style)
            {
                outputs.AddRange(ProcessStyle(style, parentSelectors, topLevel, ctx));
                continue;
            }
            if (child is not CssAtNode at) continue;

            ctx.AtRuleCounts[at.Name] = ctx.AtRuleCounts.TryGetValue(at.Name, out int count) ? count + 1 : 1;
            if (at.Name == "@media")
            {
                if (!at.HasBlock) continue;
                List<CssOutput> mediaChildren = ProcessMedia(at, parentSelectors, ctx);
                if (mediaChildren.Count > 0)
                {
                    outputs.Add(new KeptMediaOutput(at.Header, mediaChildren));
                }
                continue;
            }
            if (at.Name == "@keyframes" || at.Name == "@-webkit-keyframes")
            {
                Match match = KeyframesHeaderRegex.Match(at.Header);
                if (match.Success)
                {
                    ctx.Keyframes.Add(new KeyframeEntry(match.Groups[1].Value, at.Raw));
                }
                continue;
            }

            string label = at.HasBlock ? at.Header : at.Raw.TrimEnd(';').Trim();
            ctx.Diagnostics.Add(new Diagnostic(
                "warning",
                UnsupportedAtRuleDiagnosticCode,
                $"Unsupported at-rule '{label}' was skipped; WXSS extraction supports nested style rules, @media and @keyframes."));
        }
        return outputs;
    }

    private static List<CssOutput> ProcessStyle(CssStyleNode style, List<string>? parentSelectors, bool topLevel, AnalyzeContext ctx)
    {
        var outputs = new List<CssOutput>();
        ctx.TotalRules++;
        List<string> rawSelectors = SplitSelectors(style.Selector);
        List<string> resolvedSelectors = parentSelectors == null ? rawSelectors : CombineSelectors(parentSelectors, rawSelectors);

        // Token rules remain top-level only, preserving existing flat CSS behavior.
        if (topLevel && parentSelectors == null && IsTokenRule(style.Declarations))
        {
            ctx.TokenRules++;
            EmitTokens(ctx.Tokens, style.Selector, style.Declarations);
            if (style.Children.Count > 0)
            {
                outputs.AddRange(ProcessChildren(style, resolvedSelectors, topLevel: false, ctx));
            }
            return outputs;
        }

        // Emit the parent rule only when it has direct declarations (or is a flat rule, preserving old output).
        if (style.Declarations.Length > 0 || style.Children.Count == 0)
        {
            List<string> keptSelectors = FilterSelectors(resolvedSelectors, ctx.UsedClasses, ctx.MatchedClasses);
            if (keptSelectors.Count > 0)
            {
                ctx.KeptRules++;
                outputs.Add(new KeptRuleOutput(keptSelectors, style.Declarations));
                ctx.CollectAnimationReferences(style.Declarations);
            }
        }

        if (style.Children.Count > 0)
        {
            outputs.AddRange(ProcessChildren(style, resolvedSelectors, topLevel: false, ctx));
        }
        return outputs;
    }

    private static List<CssOutput> ProcessMedia(CssAtNode at, List<string>? parentSelectors, AnalyzeContext ctx)
    {
        var outputs = new List<CssOutput>();
        if (at.Declarations.Length > 0 && parentSelectors != null && parentSelectors.Count > 0)
        {
            // Bare declarations inside a nested @media apply to the enclosing rule's selector.
            ctx.TotalRules++;
            List<string> keptSelectors = FilterSelectors(parentSelectors, ctx.UsedClasses, ctx.MatchedClasses);
            if (keptSelectors.Count > 0)
            {
                ctx.KeptRules++;
                outputs.Add(new KeptRuleOutput(keptSelectors, at.Declarations));
                ctx.CollectAnimationReferences(at.Declarations);
            }
        }
        if (at.Children.Count > 0)
        {
            outputs.AddRange(ProcessChildren(at, parentSelectors, topLevel: false, ctx));
        }
        return outputs;
    }

    private static string RenderOutput(CssOutput output, string indent)
    {
        if (output is KeptRuleOutput rule)
        {
            return RenderRule(rule.Selectors, rule.Body, indent);
        }
        var media = (KeptMediaOutput)output;
        var sb = new StringBuilder();
        sb.Append(indent).Append(media.Header).Append(" {\n");
        for (int i = 0; i < media.Children.Count; i++)
        {
            if (i > 0) sb.Append("\n\n");
            sb.Append(RenderOutput(media.Children[i], indent + "  "));
        }
        sb.Append('\n').Append(indent).Append('}');
        return sb.ToString();
    }

    private static string RenderRule(List<string> selectors, string body, string indent)
    {
        var sb = new StringBuilder();
        sb.Append(indent).Append(string.Join(",\n" + indent, selectors)).Append(" {\n");
        sb.Append(IndentBody(body, indent));
        sb.Append('\n').Append(indent).Append('}');
        return sb.ToString();
    }

    private static void ParseContent(string css, int start, int end, CssBlock container)
    {
        int i = start;
        while (i < end)
        {
            while (i < end && char.IsWhiteSpace(css[i])) i++;
            if (i >= end) break;

            if (css[i] == '@')
            {
                int nameStart = i + 1;
                int nameEnd = nameStart;
                while (nameEnd < end && (char.IsLetterOrDigit(css[nameEnd]) || css[nameEnd] == '-' || css[nameEnd] == '_')) nameEnd++;
                string name = "@" + css.Substring(nameStart, nameEnd - nameStart);
                int semicolon = FindDelimiter(css, nameEnd, end, ';');
                int brace = FindDelimiter(css, nameEnd, end, '{');
                if (semicolon >= 0 && (brace < 0 || semicolon < brace))
                {
                    string raw = css.Substring(i, semicolon - i + 1).Trim();
                    container.Children.Add(new CssAtNode
                    {
                        Name = name,
                        Header = raw.TrimEnd(';').Trim(),
                        Raw = raw,
                        HasBlock = false,
                    });
                    i = semicolon + 1;
                    continue;
                }
                if (brace < 0)
                {
                    string raw = css.Substring(i, end - i).Trim();
                    if (raw.Length > 0)
                    {
                        container.Children.Add(new CssAtNode
                        {
                            Name = name,
                            Header = raw,
                            Raw = raw,
                            HasBlock = false,
                        });
                    }
                    i = end;
                    break;
                }
                int close = FindMatchingBrace(css, brace);
                if (close < 0 || close >= end) break;
                var block = new CssAtNode
                {
                    Name = name,
                    Header = css.Substring(i, brace - i).Trim(),
                    Raw = css.Substring(i, close - i + 1),
                    HasBlock = true,
                };
                if (name == "@media")
                {
                    ParseContent(css, brace + 1, close, block);
                    block.Declarations = block.JoinDeclarations();
                }
                // @keyframes and unsupported at-rules are kept raw; their inner blocks are not parsed as style rules.
                container.Children.Add(block);
                i = close + 1;
                continue;
            }

            int openBrace = FindDelimiter(css, i, end, '{');
            int semi = FindDelimiter(css, i, end, ';');
            if (openBrace >= 0 && (semi < 0 || openBrace < semi))
            {
                string selector = css.Substring(i, openBrace - i).Trim();
                int close = FindMatchingBrace(css, openBrace);
                if (close < 0 || close >= end) break;
                var style = new CssStyleNode { Selector = selector };
                ParseContent(css, openBrace + 1, close, style);
                string rawBody = css.Substring(openBrace + 1, close - openBrace - 1);
                style.Declarations = style.Children.Count == 0 ? rawBody.Trim() : style.JoinDeclarations();
                container.Children.Add(style);
                i = close + 1;
                continue;
            }
            if (semi >= 0)
            {
                container.AddDeclaration(css.Substring(i, semi - i + 1));
                i = semi + 1;
                continue;
            }
            container.AddDeclaration(css.Substring(i, end - i));
            i = end;
        }
    }

    private static int FindDelimiter(string text, int start, int end, char target)
    {
        int depth = 0;
        char quote = '\0';
        for (int i = start; i < end; i++)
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
        // view/text/image (common in AwAUi-migrated stylesheets) applies to the preview DOM.
        preview = Regex.Replace(preview, @"(?<![-\w.#])scroll-view(?=\s*[,{.:>])", "div");
        preview = Regex.Replace(preview, @"(?<![-\w.#])view(?=\s*[,{.:>])", "div");
        preview = Regex.Replace(preview, @"(?<![-\w.#])text(?=\s*[,{.:>])", "span");
        preview = Regex.Replace(preview, @"(?<![-\w.#])image(?=\s*[,{.:>])", "img");
        return preview;
    }

    private abstract class CssNode
    {
    }

    private abstract class CssBlock : CssNode
    {
        private readonly List<string> _declarationChunks = new();

        public List<CssNode> Children { get; } = new();
        public string Declarations { get; set; } = string.Empty;

        public void AddDeclaration(string raw)
        {
            string trimmed = raw.Trim();
            if (trimmed.Length > 0) _declarationChunks.Add(trimmed);
        }

        public string JoinDeclarations() => string.Join("\n", _declarationChunks);
    }

    private sealed class CssStyleNode : CssBlock
    {
        public string Selector { get; set; } = string.Empty;
    }

    private sealed class CssAtNode : CssBlock
    {
        public string Name { get; set; } = string.Empty;
        public string Header { get; set; } = string.Empty;
        public string Raw { get; set; } = string.Empty;
        public bool HasBlock { get; set; }
    }

    private sealed class CssRootBlock : CssBlock
    {
    }

    private abstract record CssOutput;

    private sealed record KeptRuleOutput(List<string> Selectors, string Body) : CssOutput;

    private sealed record KeptMediaOutput(string Header, List<CssOutput> Children) : CssOutput;

    private sealed record KeyframeEntry(string Name, string Raw);

    private sealed class AnalyzeContext
    {
        public AnalyzeContext(HashSet<string> usedClasses)
        {
            UsedClasses = usedClasses;
        }

        public HashSet<string> UsedClasses { get; }
        public StringBuilder Tokens { get; } = new();
        public List<CssOutput> Outputs { get; } = new();
        public List<KeyframeEntry> Keyframes { get; } = new();
        public HashSet<string> ReferencedAnimations { get; } = new(StringComparer.Ordinal);
        public HashSet<string> MatchedClasses { get; } = new(StringComparer.Ordinal);
        public List<Diagnostic> Diagnostics { get; } = new();
        public Dictionary<string, int> AtRuleCounts { get; } = new(StringComparer.Ordinal);
        public int TotalRules { get; set; }
        public int KeptRules { get; set; }
        public int TokenRules { get; set; }

        public void CollectAnimationReferences(string body)
        {
            foreach (Match m in Regex.Matches(body, @"animation(?:-name)?\s*:\s*([^;]+)"))
            {
                foreach (string token in m.Groups[1].Value.Split(new[] { ' ', ',', '\t', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (Regex.IsMatch(token, @"^[A-Za-z_][A-Za-z0-9_-]*$") && token != "none" && !char.IsDigit(token[0]))
                    {
                        ReferencedAnimations.Add(token);
                    }
                }
            }
        }
    }
}
