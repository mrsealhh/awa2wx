using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Awa2Wx.Core;

/// <summary>
/// Heuristic dynamic class inference (v0.12): collects class-like tokens from configured page
/// data/runtime/behavior JavaScript literals and component C# string literals (including @code
/// markup blocks), then matches them against class selectors in the page styleSheet so runtime
/// generated classes keep their shared CSS rules without a hand-written <c>extraClasses</c> list.
/// The inference never executes project code and never joins interpolated/concatenated fragments.
/// </summary>
public static class ClassInference
{
    /// <summary>
    /// Extracts class-like tokens (whitespace-delimited, valid <c>[A-Za-z_][A-Za-z0-9_-]*</c>)
    /// from JavaScript string/template literals. Comments and regular expressions are ignored;
    /// unquoted object keys are not inspected (quoted keys are string literals).
    /// </summary>
    public static HashSet<string> ExtractJavaScriptClasses(string? js)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(js)) return tokens;
        int i = 0;
        ScanJsCode(js!, ref i, stopAtBrace: false, tokens);
        return tokens;
    }

    /// <summary>
    /// Extracts class-like tokens from C# string literals (regular, verbatim, raw, UTF-8) and
    /// the literal text chunks of interpolated strings. Comments and identifiers are ignored.
    /// Interpolation holes and concatenated string expressions are scanned separately, so partial
    /// fragments are never joined into a class name.
    /// </summary>
    public static HashSet<string> ExtractCSharpClasses(string? source)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(source)) return tokens;
        SyntaxNode root = CSharpSyntaxTree.ParseText(source!, CSharp.CSharpTranspiler.ParseOptions).GetRoot();
        foreach (SyntaxNode node in root.DescendantNodes())
        {
            switch (node)
            {
                case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) || literal.IsKind(SyntaxKind.Utf8StringLiteralExpression):
                    AddLiteralTokens(literal.Token.ValueText, tokens);
                    break;
                case InterpolatedStringTextSyntax text:
                    AddLiteralTokens(text.TextToken.ValueText, tokens);
                    break;
            }
        }
        return tokens;
    }

    /// <summary>
    /// Extracts CSS class selector names (including those inside nested rules / at-rule blocks)
    /// from a styleSheet. Declaration values, strings and comments are ignored so arbitrary dot
    /// fragments in URLs/content cannot be mistaken for class selectors.
    /// </summary>
    public static HashSet<string> ExtractStyleSheetClasses(string? css)
    {
        var classes = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(css)) return classes;
        var prelude = new StringBuilder();
        int i = 0;
        string text = css!;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/')) i++;
                i = Math.Min(text.Length, i + 2);
                continue;
            }
            if (c == '\'' || c == '"')
            {
                i = SkipCssString(text, i);
                prelude.Append(' ');
                continue;
            }
            if (c == '{')
            {
                string selector = prelude.ToString().Trim();
                if (selector.Length > 0 && selector[0] != '@')
                {
                    AddCssSelectorClasses(selector, classes);
                }
                prelude.Clear();
                i++;
                continue;
            }
            if (c == '}' || c == ';')
            {
                prelude.Clear();
                i++;
                continue;
            }
            prelude.Append(c);
            i++;
        }
        return classes;
    }

    /// <summary>
    /// Adds whitespace-delimited valid class-name tokens from a literal string chunk.
    /// </summary>
    public static void AddLiteralTokens(string? literal, ISet<string> target)
    {
        if (string.IsNullOrEmpty(literal)) return;
        string text = literal!;
        int i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            int start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i])) i++;
            if (i > start)
            {
                string token = text.Substring(start, i - start);
                if (IsValidClassName(token)) target.Add(token);
            }
        }
    }

    /// <summary>
    /// Returns the candidate tokens that actually exist as class selectors in the styleSheet,
    /// sorted deterministically (ordinal).
    /// </summary>
    public static IReadOnlyList<string> MatchClasses(IEnumerable<string> candidateTokens, ISet<string> styleSheetClasses)
    {
        var matched = new HashSet<string>(StringComparer.Ordinal);
        foreach (string token in candidateTokens)
        {
            if (styleSheetClasses.Contains(token)) matched.Add(token);
        }
        var sorted = new List<string>(matched);
        sorted.Sort(StringComparer.Ordinal);
        return sorted;
    }

    /// <summary>
    /// Convenience composition of <see cref="ExtractJavaScriptClasses"/>,
    /// <see cref="ExtractCSharpClasses"/> and <see cref="MatchClasses"/>.
    /// </summary>
    public static IReadOnlyList<string> InferClasses(string? css, IEnumerable<string>? jsSources = null, IEnumerable<string>? csharpSources = null)
    {
        HashSet<string> styleClasses = ExtractStyleSheetClasses(css);
        if (styleClasses.Count == 0) return Array.Empty<string>();
        var candidates = new HashSet<string>(StringComparer.Ordinal);
        if (jsSources != null)
        {
            foreach (string js in jsSources)
            {
                if (!string.IsNullOrEmpty(js)) candidates.UnionWith(ExtractJavaScriptClasses(js));
            }
        }
        if (csharpSources != null)
        {
            foreach (string source in csharpSources)
            {
                if (!string.IsNullOrEmpty(source)) candidates.UnionWith(ExtractCSharpClasses(source));
            }
        }
        return MatchClasses(candidates, styleClasses);
    }

    private static bool IsValidClassName(string token)
    {
        if (token.Length == 0) return false;
        if (!IsAsciiLetter(token[0]) && token[0] != '_') return false;
        for (int i = 1; i < token.Length; i++)
        {
            char c = token[i];
            if (!IsAsciiLetter(c) && !(c >= '0' && c <= '9') && c != '_' && c != '-') return false;
        }
        return true;
    }

    private static bool IsAsciiLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

    private static void AddCssSelectorClasses(string selector, ISet<string> classes)
    {
        int i = 0;
        while (i < selector.Length)
        {
            if (selector[i] == '.' && i + 1 < selector.Length && (IsAsciiLetter(selector[i + 1]) || selector[i + 1] == '_'))
            {
                int start = i + 1;
                int j = start + 1;
                while (j < selector.Length)
                {
                    char c = selector[j];
                    if (!IsAsciiLetter(c) && !(c >= '0' && c <= '9') && c != '_' && c != '-') break;
                    j++;
                }
                classes.Add(selector.Substring(start, j - start));
                i = j;
                continue;
            }
            i++;
        }
    }

    private static int SkipCssString(string css, int quoteIndex)
    {
        char quote = css[quoteIndex];
        int i = quoteIndex + 1;
        while (i < css.Length)
        {
            char c = css[i];
            if (c == '\\') { i += 2; continue; }
            if (c == quote) return i + 1;
            if (c == '\n' || c == '\r') return i;
            i++;
        }
        return i;
    }

    private static void ScanJsCode(string js, ref int i, bool stopAtBrace, HashSet<string> tokens)
    {
        int braceDepth = 0;
        while (i < js.Length)
        {
            char c = js[i];
            if (stopAtBrace)
            {
                if (c == '{') { braceDepth++; i++; continue; }
                if (c == '}')
                {
                    if (braceDepth == 0) { i++; return; }
                    braceDepth--;
                    i++;
                    continue;
                }
            }
            if (c == '/' && i + 1 < js.Length)
            {
                char next = js[i + 1];
                if (next == '/')
                {
                    i += 2;
                    while (i < js.Length && js[i] != '\n' && js[i] != '\r') i++;
                    continue;
                }
                if (next == '*')
                {
                    i += 2;
                    while (i + 1 < js.Length && !(js[i] == '*' && js[i + 1] == '/')) i++;
                    i = Math.Min(js.Length, i + 2);
                    continue;
                }
                if (LooksLikeJsRegexStart(js, i))
                {
                    i = SkipJsRegex(js, i);
                    continue;
                }
            }
            if (c == '\'' || c == '"')
            {
                string value = ReadJsString(js, ref i, c);
                AddLiteralTokens(value, tokens);
                continue;
            }
            if (c == '`')
            {
                i++;
                ReadJsTemplate(js, ref i, tokens);
                continue;
            }
            i++;
        }
    }

    private static bool LooksLikeJsRegexStart(string js, int slashIndex)
    {
        int j = slashIndex - 1;
        while (j >= 0 && char.IsWhiteSpace(js[j])) j--;
        if (j < 0) return true;
        char prev = js[j];
        if (prev is '=' or '(' or ',' or ':' or '[' or '!' or '&' or '|' or '?' or '{' or '}' or ';' or '+' or '-' or '*' or '%' or '~' or '^' or '<' or '>') return true;
        if (char.IsLetterOrDigit(prev) || prev == '_' || prev == '$')
        {
            int end = j + 1;
            while (j >= 0 && (char.IsLetterOrDigit(js[j]) || js[j] == '_' || js[j] == '$')) j--;
            string word = js.Substring(j + 1, end - j - 1);
            return word is "return" or "case" or "throw" or "typeof" or "void" or "delete" or "in" or "of" or "new" or "else" or "do" or "yield" or "await";
        }
        return false;
    }

    private static int SkipJsRegex(string js, int slashIndex)
    {
        int i = slashIndex + 1;
        bool inClass = false;
        while (i < js.Length)
        {
            char c = js[i];
            if (c == '\\') { i += 2; continue; }
            if (c == '[') inClass = true;
            else if (c == ']') inClass = false;
            else if (c == '/' && !inClass)
            {
                i++;
                while (i < js.Length && char.IsLetter(js[i])) i++;
                return i;
            }
            else if (c == '\n' || c == '\r') return i;
            i++;
        }
        return i;
    }

    private static string ReadJsString(string js, ref int i, char quote)
    {
        var sb = new StringBuilder();
        i++;
        while (i < js.Length)
        {
            char c = js[i];
            if (c == '\\')
            {
                i++;
                if (i < js.Length) AppendJsEscape(js, ref i, sb);
                continue;
            }
            if (c == quote) { i++; break; }
            if (c == '\n' || c == '\r') break;
            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    private static void ReadJsTemplate(string js, ref int i, HashSet<string> tokens)
    {
        var chunk = new StringBuilder();
        void Flush()
        {
            if (chunk.Length == 0) return;
            AddLiteralTokens(chunk.ToString(), tokens);
            chunk.Clear();
        }
        while (i < js.Length)
        {
            char c = js[i];
            if (c == '\\')
            {
                i++;
                if (i < js.Length) AppendJsEscape(js, ref i, chunk);
                continue;
            }
            if (c == '`')
            {
                i++;
                Flush();
                return;
            }
            if (c == '$' && i + 1 < js.Length && js[i + 1] == '{')
            {
                Flush();
                i += 2;
                ScanJsCode(js, ref i, stopAtBrace: true, tokens);
                continue;
            }
            chunk.Append(c);
            i++;
        }
        Flush();
    }

    private static void AppendJsEscape(string js, ref int i, StringBuilder sb)
    {
        char c = js[i++];
        switch (c)
        {
            case 'n': sb.Append('\n'); return;
            case 'r': sb.Append('\r'); return;
            case 't': sb.Append('\t'); return;
            case 'b': sb.Append('\b'); return;
            case 'f': sb.Append('\f'); return;
            case 'v': sb.Append('\v'); return;
            case '0': sb.Append('\0'); return;
            case '\r': if (i < js.Length && js[i] == '\n') i++; return;
            case '\n': return;
            case 'x':
                if (i + 1 < js.Length && TryParseHex(js, i, 2, out int x))
                {
                    sb.Append((char)x);
                    i += 2;
                }
                else sb.Append('x');
                return;
            case 'u':
                if (i < js.Length && js[i] == '{')
                {
                    int end = js.IndexOf('}', i + 1);
                    if (end > i + 1 && int.TryParse(js.AsSpan(i + 1, end - i - 1), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out int cp) && cp >= 0 && cp <= 0x10FFFF)
                    {
                        sb.Append(char.ConvertFromUtf32(cp));
                        i = end + 1;
                        return;
                    }
                }
                else if (i + 3 < js.Length && TryParseHex(js, i, 4, out int u))
                {
                    sb.Append((char)u);
                    i += 4;
                    return;
                }
                sb.Append('u');
                return;
            default:
                sb.Append(c);
                return;
        }
    }

    private static bool TryParseHex(string text, int start, int length, out int value)
    {
        value = 0;
        if (start + length > text.Length) return false;
        for (int i = 0; i < length; i++)
        {
            char c = text[start + i];
            int digit = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
            if (digit < 0) return false;
            value = (value << 4) | digit;
        }
        return true;
    }
}
