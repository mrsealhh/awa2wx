using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Awa2Wx.Core;

/// <summary>Emits WeChat WXML from the parsed AwAUI markup AST.</summary>
public sealed class WxmlEmitter
{
    private static readonly Dictionary<string, string> TagMap = new(StringComparer.Ordinal)
    {
        ["div"] = "view",
        ["span"] = "text",
        ["text"] = "text",
        ["input"] = "input",
        ["scroll-view"] = "scroll-view",
        ["image"] = "image",
        ["button"] = "button",
    };

    private static readonly Dictionary<string, string> EventMap = new(StringComparer.Ordinal)
    {
        ["click"] = "tap",
        ["input"] = "input",
        ["change"] = "change",
        ["confirm"] = "confirm",
        ["blur"] = "blur",
        ["focus"] = "focus",
        ["longpress"] = "longpress",
        ["longtap"] = "longtap",
    };

    private static readonly HashSet<string> DroppedAttrs = new(StringComparer.Ordinal)
    {
        "role", "tabindex", "aria-label", "title", "alt", "loading", "decoding",
    };

    private static readonly HashSet<string> PassthroughAttrs = new(StringComparer.Ordinal)
    {
        "id", "placeholder", "value", "type", "maxlength", "disabled", "name", "password",
        "placeholder-class", "placeholder-style", "confirm-type", "scroll-x", "scroll-y",
        "enhanced", "show-scrollbar", "src", "mode",
    };

    private readonly CompileStats _stats;
    private readonly StringBuilder _sb = new();
    private readonly List<string> _warnings;

    public WxmlEmitter(CompileStats stats, List<string> warnings)
    {
        _stats = stats;
        _warnings = warnings;
    }

    public string Emit(List<MarkupNode> nodes)
    {
        EmitNodes(nodes, 0);
        return _sb.ToString().TrimEnd() + "\n";
    }

    private void EmitNodes(List<MarkupNode> nodes, int indent)
    {
        foreach (MarkupNode node in nodes)
        {
            switch (node)
            {
                case MarkupText text:
                    EmitText(text, indent);
                    break;
                case MarkupElement element:
                    EmitElement(element, indent);
                    break;
                case MarkupIf ifNode:
                    EmitIf(ifNode, indent);
                    break;
                case MarkupForEach forEach:
                    EmitForEach(forEach, indent);
                    break;
                default:
                    throw new CompileException($"Unsupported node type {node.GetType().Name}.");
            }
        }
    }

    private void EmitText(MarkupText text, int indent)
    {
        string raw = Regex.Replace(text.Raw, @"\s+", " ").Trim();
        if (raw.Length == 0) return;
        string converted = ConvertInterpolations(raw, text.Line, isAttribute: false);
        _sb.Append(' ', indent * 2).Append(converted).Append('\n');
        _stats.TextNodes++;
    }

    private void EmitElement(MarkupElement element, int indent)
    {
        _stats.Elements++;
        if (element.Tag == "AppIcon")
        {
            EmitAppIcon(element, indent);
            return;
        }
        if (!TagMap.TryGetValue(element.Tag, out string? wxmlTag))
        {
            throw new CompileException($"Unsupported element <{element.Tag}> at line {element.Line}. Supported tags: {string.Join(", ", TagMap.Keys)}.");
        }
        // WXML <text> is a leaf text container: only text/{{}} is allowed inside it.
        // AwAUI's <span> is a generic inline box, so lower spans with element children
        // (icon + label chips, dots, bars...) to <view>, which supports flex/width/height.
        if (element.Tag == "span")
        {
            bool hasElementChild = element.Children.Count == 0 || element.Children.Exists(c => c is not MarkupText);
            wxmlTag = hasElementChild ? "view" : "text";
        }

        var attrs = new List<string>();
        var eventAttrs = new List<string>();
        foreach (MarkupAttr attr in element.Attrs)
        {
            if (attr.Name == "@key")
            {
                continue;
            }
            if (attr.Name.StartsWith("@on", StringComparison.Ordinal))
            {
                EmitEvent(attr, element, eventAttrs);
                continue;
            }
            if (attr.Name.StartsWith("@", StringComparison.Ordinal))
            {
                throw new CompileException($"Unsupported directive attribute '{attr.Name}' on <{element.Tag}> at line {element.Line}.");
            }
            if (attr.Name == "class")
            {
                CollectClasses(attr.Value);
                attrs.Add($"class=\"{ConvertInterpolations(attr.Value, element.Line, isAttribute: true)}\"");
                continue;
            }
            if (attr.Name == "style")
            {
                attrs.Add($"style=\"{ConvertInterpolations(attr.Value, element.Line, isAttribute: true)}\"");
                continue;
            }
            if (DroppedAttrs.Contains(attr.Name))
            {
                if (attr.Name == "role" || attr.Name == "tabindex" || attr.Name.StartsWith("aria-", StringComparison.Ordinal))
                {
                    _stats.DroppedA11yAttrs++;
                }
                continue;
            }
            if (PassthroughAttrs.Contains(attr.Name))
            {
                if (!attr.HasValue)
                {
                    attrs.Add(attr.Name);
                }
                else
                {
                    attrs.Add($"{attr.Name}=\"{ConvertInterpolations(attr.Value, element.Line, isAttribute: true)}\"");
                }
                continue;
            }
            throw new CompileException($"Unsupported attribute '{attr.Name}' on <{element.Tag}> at line {element.Line}.");
        }

        string open = $"<{wxmlTag}";
        if (attrs.Count > 0) open += " " + string.Join(" ", attrs);
        if (eventAttrs.Count > 0) open += " " + string.Join(" ", eventAttrs);
        _sb.Append(' ', indent * 2).Append(open);

        if (wxmlTag == "input")
        {
            _sb.Append(" />\n");
            return;
        }

        if (element.Children.Count == 0)
        {
            _sb.Append("></").Append(wxmlTag).Append(">\n");
            return;
        }

        bool textOnly = true;
        foreach (MarkupNode child in element.Children)
        {
            if (child is not MarkupText) { textOnly = false; break; }
        }
        if (textOnly)
        {
            var raw = new StringBuilder();
            foreach (MarkupNode child in element.Children)
            {
                if (child is MarkupText t && raw.Length > 0) raw.Append(' ');
                if (child is MarkupText t2) raw.Append(t2.Raw);
            }
            string normalized = Regex.Replace(raw.ToString(), @"\s+", " ").Trim();
            if (normalized.Length == 0)
            {
                _sb.Append("></").Append(wxmlTag).Append(">\n");
            }
            else
            {
                string converted = ConvertInterpolations(normalized, element.Line, isAttribute: false);
                _sb.Append('>').Append(converted).Append("</").Append(wxmlTag).Append(">\n");
                _stats.TextNodes++;
            }
            return;
        }

        _sb.Append(">\n");
        EmitNodes(element.Children, indent + 1);
        _sb.Append(' ', indent * 2).Append("</").Append(wxmlTag).Append(">\n");
    }

    private void EmitAppIcon(MarkupElement element, int indent)
    {
        _stats.AppIcons++;
        string nameRaw = string.Empty;
        string classRaw = string.Empty;
        foreach (MarkupAttr attr in element.Attrs)
        {
            if (attr.Name == "Name") nameRaw = attr.Value;
            else if (attr.Name == "Class" || attr.Name == "class") classRaw = attr.Value;
            else throw new CompileException($"Unsupported AppIcon attribute '{attr.Name}' at line {element.Line}.");
        }
        if (string.IsNullOrWhiteSpace(nameRaw))
        {
            throw new CompileException($"AppIcon without Name at line {element.Line}.");
        }
        nameRaw = nameRaw.Trim();
        string namePart = nameRaw.StartsWith("@", StringComparison.Ordinal)
            ? ConvertInterpolations(nameRaw, element.Line, isAttribute: true)
            : EscapeAttr(nameRaw);
        CollectClasses(classRaw);
        CollectClassTokensFromRaw(nameRaw);

        string cls = $"app-icon ai ai-{namePart}";
        if (!string.IsNullOrWhiteSpace(classRaw))
        {
            string converted = ConvertInterpolations(classRaw.Trim(), element.Line, isAttribute: true);
            cls += " " + converted;
        }
        _sb.Append(' ', indent * 2).Append("<view class=\"").Append(cls).Append("\"></view>\n");
    }

    private void EmitEvent(MarkupAttr attr, MarkupElement element, List<string> eventAttrs)
    {
        string key = attr.Name[3..]; // after @on
        if (!EventMap.TryGetValue(key, out string? wxmlEvent))
        {
            throw new CompileException($"Unsupported event '{attr.Name}' at line {element.Line}. Supported: {string.Join(", ", EventMap.Keys.Select(k => "@on" + k))}.");
        }
        wxmlEvent ??= string.Empty;
        string handler = attr.Value.Trim();
        if (Regex.IsMatch(handler, @"^[A-Za-z_][A-Za-z0-9_]*$"))
        {
            _stats.EventHandlers.Add(handler);
            _stats.Events++;
            eventAttrs.Add($"bind{wxmlEvent}=\"{handler}\"");
            return;
        }
        var call = Regex.Match(handler, @"^([A-Za-z_][A-Za-z0-9_]*)\s*\((.*)\)$", RegexOptions.Singleline);
        if (call.Success)
        {
            string method = call.Groups[1].Value;
            var args = Expr.SplitArgs(call.Groups[2].Value);
            if (args.Count == 0)
            {
                _stats.EventHandlers.Add(method);
                _stats.Events++;
                eventAttrs.Add($"bind{wxmlEvent}=\"{method}\"");
                return;
            }
            if (args.Count > 4)
            {
                throw new CompileException($"Event call '{handler}' at line {element.Line} passes more than 4 arguments; the spike runtime supports up to 4.");
            }
            _stats.EventHandlers.Add(method + "(via __event)");
            _stats.Events++;
            var sb = new StringBuilder();
            sb.Append($"bind{wxmlEvent}=\"__event\" data-evt=\"{method}\"");
            for (int i = 0; i < args.Count; i++)
            {
                string argExpr = Expr.Validate(args[i], $"event {attr.Name} at line {element.Line}");
                sb.Append($" data-arg{i}=\"{{{{{argExpr}}}}}\"");
            }
            eventAttrs.Add(sb.ToString());
            return;
        }
        throw new CompileException($"Unsupported event expression '{attr.Name}=\"{handler}\"' at line {element.Line}. Only Method or Method(arg, ...) are supported; move lambdas into behavior JS.");
    }

    private void EmitIf(MarkupIf ifNode, int indent)
    {
        _stats.IfBlocks++;
        for (int i = 0; i < ifNode.Branches.Count; i++)
        {
            MarkupBranch branch = ifNode.Branches[i];
            string directive;
            if (i == 0)
            {
                if (branch.Condition == null) throw new CompileException($"@if without condition at line {branch.Line}.");
                directive = $"wx:if=\"{{{{{Expr.Validate(branch.Condition, $"@if at line {branch.Line}")}}}}}\"";
            }
            else if (branch.Condition != null)
            {
                directive = $"wx:elif=\"{{{{{Expr.Validate(branch.Condition, $"else if at line {branch.Line}")}}}}}\"";
            }
            else
            {
                directive = "wx:else";
            }
            _sb.Append(' ', indent * 2).Append("<block ").Append(directive).Append(">\n");
            EmitNodes(branch.Children, indent + 1);
            _sb.Append(' ', indent * 2).Append("</block>\n");
        }
    }

    private void EmitForEach(MarkupForEach forEach, int indent)
    {
        _stats.ForEachBlocks++;
        string expr = Expr.Validate(forEach.CollectionExpr, $"@foreach at line {forEach.Line}");
        string indexName = forEach.VarName + "Idx";
        string? keyAttr = DeriveKey(forEach);
        _sb.Append(' ', indent * 2)
            .Append("<block wx:for=\"{{").Append(expr).Append("}}\" wx:for-item=\"").Append(forEach.VarName)
            .Append("\" wx:for-index=\"").Append(indexName).Append('"');
        if (keyAttr != null) _sb.Append(" wx:key=\"").Append(keyAttr).Append('"');
        _sb.Append(">\n");
        EmitNodes(forEach.Children, indent + 1);
        _sb.Append(' ', indent * 2).Append("</block>\n");
    }

    private static string? DeriveKey(MarkupForEach forEach)
    {
        foreach (MarkupNode child in forEach.Children)
        {
            if (child is not MarkupElement element) continue;
            foreach (MarkupAttr attr in element.Attrs)
            {
                if (attr.Name != "@key") continue;
                string key = attr.Value.Trim();
                if (key == forEach.VarName) return "*this";
                var match = Regex.Match(key, "^" + Regex.Escape(forEach.VarName) + @"\.([A-Za-z_][A-Za-z0-9_]*)$");
                if (match.Success) return Expr.LowerFirst(match.Groups[1].Value);
            }
        }
        return null;
    }

    private string ConvertInterpolations(string raw, int line, bool isAttribute)
    {
        var sb = new StringBuilder();
        int i = 0;
        while (i < raw.Length)
        {
            char c = raw[i];
            if (c == '@' && i + 1 < raw.Length)
            {
                if (raw[i + 1] == '(')
                {
                    int start = i + 2;
                    int depth = 1;
                    char quote = '\0';
                    int j = start;
                    for (; j < raw.Length; j++)
                    {
                        char x = raw[j];
                        if (quote != '\0')
                        {
                            if (x == '\\') { j++; continue; }
                            if (x == quote) quote = '\0';
                            continue;
                        }
                        if (x == '\'' || x == '"') { quote = x; continue; }
                        if (x == '(') depth++;
                        else if (x == ')')
                        {
                            depth--;
                            if (depth == 0) break;
                        }
                    }
                    if (j >= raw.Length) throw new CompileException($"Unterminated '@(' expression at line {line}: '{raw}'");
                    string expr = Expr.Validate(raw.Substring(start, j - start), $"interpolation at line {line}");
                    sb.Append("{{").Append(expr).Append("}}");
                    i = j + 1;
                    continue;
                }
                if (char.IsLetter(raw[i + 1]) || raw[i + 1] == '_')
                {
                    int start = i + 1;
                    int j = start;
                    while (j < raw.Length && (char.IsLetterOrDigit(raw[j]) || raw[j] == '_' || raw[j] == '.')) j++;
                    string expr = Expr.Validate(raw.Substring(start, j - start), $"interpolation at line {line}");
                    sb.Append("{{").Append(expr).Append("}}");
                    i = j;
                    continue;
                }
            }
            if (isAttribute)
            {
                if (c == '"') sb.Append("&quot;");
                else if (c == '&') sb.Append("&amp;");
                else if (c == '<') sb.Append("&lt;");
                else if (c == '>') sb.Append("&gt;");
                else sb.Append(c);
            }
            else
            {
                if (c == '&') sb.Append("&amp;");
                else if (c == '<') sb.Append("&lt;");
                else if (c == '>') sb.Append("&gt;");
                else sb.Append(c);
            }
            i++;
        }
        return sb.ToString();
    }

    private static string EscapeAttr(string value)
    {
        return value.Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
    }

    private void CollectClasses(string raw)
    {
        foreach (Match match in Regex.Matches(raw, @"[A-Za-z_][A-Za-z0-9_-]*"))
        {
            _stats.UsedClasses.Add(match.Value);
        }
        foreach (Match match in Regex.Matches(raw, "'([^']*)'"))
        {
            foreach (Match token in Regex.Matches(match.Groups[1].Value, @"[A-Za-z_][A-Za-z0-9_-]*"))
            {
                _stats.UsedClasses.Add(token.Value);
            }
        }
    }

    private void CollectClassTokensFromRaw(string raw)
    {
        foreach (Match match in Regex.Matches(raw, @"[A-Za-z_][A-Za-z0-9_-]*"))
        {
            _stats.UsedClasses.Add("ai-" + match.Value);
        }
    }
}
