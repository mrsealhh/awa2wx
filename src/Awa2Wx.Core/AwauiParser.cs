using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Awa2Wx.Core;

/// <summary>
/// Subset parser for AwAUI declarative markup (.awaui):
/// elements, attributes, @if / else if / else, @foreach and text interpolation.
/// It intentionally does not try to parse arbitrary C# @code blocks.
/// </summary>
public sealed class AwauiParser
{
    private static readonly Regex CommentRegex = new("@\\*.*?\\*@", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly HashSet<string> VoidTags = new(StringComparer.Ordinal) { "input", "img", "br", "hr" };

    private readonly string _source;
    private int _pos;
    private string? _namespaceName;
    private readonly List<string> _usings = new();

    private AwauiParser(string source)
    {
        _source = source;
    }

    public static List<MarkupNode> Parse(string source)
    {
        AwauiDocument document = ParseDocument(source);
        if (document.CodeBlocks.Count > 0)
        {
            throw new CompileException($"'@code' blocks are not supported by the markup-only parser at line {document.CodeBlocks[0].StartLine}. Move logic into page behavior JS, or use ParseDocument/AwaUI C# component mode.");
        }
        return document.Nodes;
    }

    /// <summary>
    /// Parses markup and captures top-level <c>@code { ... }</c> blocks, <c>@namespace</c> and <c>@using</c>
    /// directives. Line numbers in the markup AST stay identical to the original file.
    /// </summary>
    public static AwauiDocument ParseDocument(string source)
    {
        // Strip @* ... *@ comments but keep newlines for accurate line numbers.
        string cleaned = CommentRegex.Replace(source, m => new string('\n', CountNewlines(m.Value)));
        var codeBlocks = new List<AwauiCodeBlock>();
        string markupOnly = ExtractCodeBlocks(cleaned, codeBlocks);
        var parser = new AwauiParser(markupOnly);
        parser.SkipProlog();
        var nodes = parser.ParseNodes(stopAtBrace: false, closingTag: null, stopAtSwitchLabel: false);
        parser.SkipWhitespace();
        if (parser._pos < parser._source.Length)
        {
            throw new CompileException($"Unexpected trailing content at line {parser.LineAt(parser._pos)}: '{parser.Preview(parser._pos)}'");
        }
        return new AwauiDocument(parser._namespaceName, parser._usings, nodes, codeBlocks);
    }

    private static string ExtractCodeBlocks(string source, List<AwauiCodeBlock> blocks)
    {
        var chars = source.ToCharArray();
        int i = 0;
        while (i < source.Length)
        {
            if (source[i] == '@' && IsDirectiveAt(source, i, "@code"))
            {
                int k = i + "@code".Length;
                while (k < source.Length && char.IsWhiteSpace(source[k])) k++;
                if (k < source.Length && source[k] == '{')
                {
                    int closeIndex = FindMatchingBrace(source, k);
                    if (closeIndex < 0)
                    {
                        throw new CompileException($"Unterminated @code block starting at line {LineOf(source, i)}.");
                    }
                    int contentStart = k + 1;
                    int contentLength = closeIndex - contentStart;
                    string code = source.Substring(contentStart, contentLength);
                    blocks.Add(new AwauiCodeBlock(code, LineOf(source, contentStart), ColumnOf(source, contentStart), contentStart, contentLength));
                    // Blank out the block while preserving newlines so downstream line numbers do not shift.
                    for (int p = i; p <= closeIndex; p++)
                    {
                        if (chars[p] != '\n' && chars[p] != '\r') chars[p] = ' ';
                    }
                    i = closeIndex + 1;
                    continue;
                }
            }
            i++;
        }
        return new string(chars);
    }

    private static bool IsDirectiveAt(string source, int index, string keyword)
    {
        if (index + keyword.Length > source.Length) return false;
        if (string.CompareOrdinal(source, index, keyword, 0, keyword.Length) != 0) return false;
        if (index > 0 && (char.IsLetterOrDigit(source[index - 1]) || source[index - 1] == '_')) return false;
        int end = index + keyword.Length;
        return end >= source.Length || !(char.IsLetterOrDigit(source[end]) || source[end] == '_');
    }

    /// <summary>Finds the closing brace matching the opening brace at <paramref name="openIndex"/>, aware of C# strings and comments.</summary>
    internal static int FindMatchingBrace(string source, int openIndex)
    {
        int depth = 0;
        int i = openIndex;
        while (i < source.Length)
        {
            char c = source[i];
            if (c == '/' && i + 1 < source.Length && source[i + 1] == '/')
            {
                while (i < source.Length && source[i] != '\n') i++;
                continue;
            }
            if (c == '/' && i + 1 < source.Length && source[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < source.Length && !(source[i] == '*' && source[i + 1] == '/')) i++;
                i = Math.Min(source.Length, i + 2);
                continue;
            }
            if (c == '@' && i + 1 < source.Length && source[i + 1] == '"')
            {
                // Verbatim string: "" escapes a quote.
                i += 2;
                while (i < source.Length)
                {
                    if (source[i] == '"')
                    {
                        if (i + 1 < source.Length && source[i + 1] == '"') { i += 2; continue; }
                        i++;
                        break;
                    }
                    i++;
                }
                continue;
            }
            if ((c == '$' && i + 2 < source.Length && source[i + 1] == '@' && source[i + 2] == '"')
                || (c == '@' && i + 2 < source.Length && source[i + 1] == '$' && source[i + 2] == '"'))
            {
                i = SkipInterpolatedString(source, i + 3, verbatim: true);
                continue;
            }
            if (c == '$' && i + 1 < source.Length && source[i + 1] == '"')
            {
                i = SkipInterpolatedString(source, i + 2, verbatim: false);
                continue;
            }
            if (c == '"')
            {
                int quotes = 1;
                while (i + quotes < source.Length && source[i + quotes] == '"') quotes++;
                if (quotes >= 3)
                {
                    // Raw string literal (possibly interpolated with leading $ handled below).
                    string fence = new string('"', quotes);
                    int end = source.IndexOf(fence, i + quotes, StringComparison.Ordinal);
                    if (end < 0) return -1;
                    i = end + quotes;
                    continue;
                }
                i = SkipRegularString(source, i + 1);
                continue;
            }
            if (c == '\'')
            {
                i++;
                while (i < source.Length)
                {
                    if (source[i] == '\\') { i += 2; continue; }
                    if (source[i] == '\'') { i++; break; }
                    i++;
                }
                continue;
            }
            if (c == '{') depth++;
            else if (c == '}')
            {
                depth--;
                if (depth == 0) return i;
            }
            i++;
        }
        return -1;
    }

    /// <summary>Skips a shorthand template expression such as <c>@PickerClass("col")</c> or <c>@Foo.Bar('x')</c>.</summary>
    private static int SkipShorthandExpression(string source, int identifierStart, string attrName, string tag, int line)
    {
        int j = identifierStart;
        ConsumeIdentifier(source, ref j);
        while (j < source.Length)
        {
            if (source[j] == '.' && j + 1 < source.Length && (char.IsLetter(source[j + 1]) || source[j + 1] == '_'))
            {
                j++;
                ConsumeIdentifier(source, ref j);
                continue;
            }
            if (source[j] == '?' && j + 2 < source.Length && source[j + 1] == '.' && (char.IsLetter(source[j + 2]) || source[j + 2] == '_'))
            {
                j += 2;
                ConsumeIdentifier(source, ref j);
                continue;
            }
            if (source[j] == '(')
            {
                int closeParen = FindMatchingParenSimple(source, j);
                if (closeParen < 0)
                {
                    throw new CompileException($"Unterminated method call in template expression in attribute {attrName} on <{tag}> (line {line}).");
                }
                j = closeParen + 1;
                continue;
            }
            break;
        }
        return j;
    }

    private static void ConsumeIdentifier(string source, ref int index)
    {
        while (index < source.Length && (char.IsLetterOrDigit(source[index]) || source[index] == '_')) index++;
    }

    private static int FindMatchingParenSimple(string source, int openIndex)
    {
        int depth = 0;
        int i = openIndex;
        while (i < source.Length)
        {
            char c = source[i];
            if (c == '"')
            {
                i++;
                while (i < source.Length)
                {
                    if (source[i] == '\\') { i += 2; continue; }
                    if (source[i] == '"') { i++; break; }
                    i++;
                }
                continue;
            }
            if (c == '@' && i + 1 < source.Length && source[i + 1] == '"')
            {
                i += 2;
                while (i < source.Length)
                {
                    if (source[i] == '"')
                    {
                        if (i + 1 < source.Length && source[i + 1] == '"') { i += 2; continue; }
                        i++;
                        break;
                    }
                    i++;
                }
                continue;
            }
            if (c == '\'')
            {
                i++;
                while (i < source.Length)
                {
                    if (source[i] == '\\') { i += 2; continue; }
                    if (source[i] == '\'') { i++; break; }
                    i++;
                }
                continue;
            }
            if (c == '(') depth++;
            else if (c == ')')
            {
                depth--;
                if (depth == 0) return i;
            }
            i++;
        }
        return -1;
    }

    private static int SkipRegularString(string source, int i)
    {
        while (i < source.Length)
        {
            if (source[i] == '\\') { i += 2; continue; }
            if (source[i] == '"') return i + 1;
            i++;
        }
        return i;
    }

    private static int SkipInterpolatedString(string source, int i, bool verbatim)
    {
        while (i < source.Length)
        {
            char c = source[i];
            if (!verbatim && c == '\\') { i += 2; continue; }
            if (c == '"')
            {
                if (verbatim && i + 1 < source.Length && source[i + 1] == '"') { i += 2; continue; }
                return i + 1;
            }
            if (c == '{')
            {
                if (i + 1 < source.Length && source[i + 1] == '{') { i += 2; continue; }
                // Interpolation hole: may contain nested strings/braces.
                int depth = 1;
                i++;
                while (i < source.Length && depth > 0)
                {
                    char h = source[i];
                    if (h == '"') { i = SkipRegularString(source, i + 1); continue; }
                    if (h == '\'')
                    {
                        i++;
                        while (i < source.Length) { if (source[i] == '\\') { i += 2; continue; } if (source[i] == '\'') { i++; break; } i++; }
                        continue;
                    }
                    if (h == '{') depth++;
                    else if (h == '}') depth--;
                    i++;
                }
                continue;
            }
            if (c == '}' && i + 1 < source.Length && source[i + 1] == '}') { i += 2; continue; }
            i++;
        }
        return i;
    }

    private static int LineOf(string source, int position)
    {
        int line = 1;
        int limit = Math.Min(position, source.Length);
        for (int i = 0; i < limit; i++)
        {
            if (source[i] == '\n') line++;
        }
        return line;
    }

    private static int ColumnOf(string source, int position)
    {
        int lineStart = position;
        while (lineStart > 0 && source[lineStart - 1] != '\n') lineStart--;
        return position - lineStart + 1;
    }

    private static int CountNewlines(string value)
    {
        int n = 0;
        foreach (char c in value)
        {
            if (c == '\n') n++;
        }
        return n;
    }

    private void SkipProlog()
    {
        // Capture @namespace / @using lines before the first element.
        while (true)
        {
            SkipWhitespace();
            if (StartsWith("@namespace") || StartsWith("@using"))
            {
                int start = _pos;
                while (_pos < _source.Length && _source[_pos] != '\n') _pos++;
                string line = _source.Substring(start, _pos - start).Trim();
                if (line.StartsWith("@namespace", StringComparison.Ordinal))
                {
                    string value = line["@namespace".Length..].Trim().TrimEnd(';').Trim();
                    if (value.Length > 0) _namespaceName = value;
                }
                else
                {
                    string value = line["@using".Length..].Trim().TrimEnd(';').Trim();
                    if (value.Length > 0) _usings.Add(value);
                }
                continue;
            }
            break;
        }
    }

    private List<MarkupNode> ParseNodes(bool stopAtBrace, string? closingTag, bool stopAtSwitchLabel)
    {
        var nodes = new List<MarkupNode>();
        var text = new StringBuilder();
        int textLine = LineAt(_pos);

        void FlushText()
        {
            if (text.Length > 0 && text.ToString().Trim().Length > 0)
            {
                nodes.Add(new MarkupText(text.ToString(), textLine));
            }
            text.Clear();
            textLine = LineAt(_pos);
        }

        while (_pos < _source.Length)
        {
            char c = _source[_pos];

            if (stopAtBrace && c == '}')
            {
                FlushText();
                return nodes;
            }
            if (stopAtSwitchLabel && (c == 'c' || c == 'd') && AtSwitchSectionLabel())
            {
                FlushText();
                return nodes;
            }

            if (closingTag != null && StartsWith("</"))
            {
                FlushText();
                return nodes;
            }

            if (c == '<' && _pos + 1 < _source.Length && char.IsLetter(_source[_pos + 1]))
            {
                FlushText();
                nodes.Add(ParseElement());
                textLine = LineAt(_pos);
                continue;
            }

            if (c == '@')
            {
                if (IsDirective("@if"))
                {
                    FlushText();
                    nodes.Add(ParseIf());
                    textLine = LineAt(_pos);
                    continue;
                }
                if (IsDirective("@foreach"))
                {
                    FlushText();
                    nodes.Add(ParseForEach());
                    textLine = LineAt(_pos);
                    continue;
                }
                if (IsDirective("@for"))
                {
                    FlushText();
                    nodes.Add(ParseFor());
                    textLine = LineAt(_pos);
                    continue;
                }
                if (IsDirective("@while"))
                {
                    FlushText();
                    nodes.Add(ParseWhile());
                    textLine = LineAt(_pos);
                    continue;
                }
                if (IsDirective("@switch"))
                {
                    FlushText();
                    nodes.Add(ParseSwitch());
                    textLine = LineAt(_pos);
                    continue;
                }
                if (_pos + 1 < _source.Length && _source[_pos + 1] == '{')
                {
                    FlushText();
                    nodes.Add(ParseStatementBlock());
                    textLine = LineAt(_pos);
                    continue;
                }
                if (IsDirective("@code") || IsDirective("@inject"))
                {
                    throw new CompileException($"'{ReadDirectiveWord()}' blocks are not supported by the mini-program subset at line {LineAt(_pos)}. Move logic into page behavior JS.");
                }
            }

            if (text.Length == 0)
            {
                textLine = LineAt(_pos);
            }
            text.Append(c);
            _pos++;
        }

        FlushText();
        if (closingTag != null)
        {
            throw new CompileException($"Missing closing tag </{closingTag}> (opened near line {(nodes.Count > 0 ? NodeLine(nodes[^1]) : textLine)}).");
        }
        if (stopAtBrace)
        {
            throw new CompileException("Missing closing '}' for block.");
        }
        return nodes;
    }

    private static int NodeLine(MarkupNode node) => node switch
    {
        MarkupElement e => e.Line,
        MarkupText t => t.Line,
        MarkupIf i => i.Line,
        MarkupForEach f => f.Line,
        MarkupFor f => f.Line,
        MarkupWhile w => w.Line,
        MarkupSwitch s => s.Line,
        MarkupStatementBlock s => s.Line,
        _ => 0,
    };

    private MarkupStatementBlock ParseStatementBlock()
    {
        int line = LineAt(_pos);
        int open = _pos + 1;
        int close = FindMatchingBrace(_source, open);
        if (close < 0)
        {
            throw new CompileException($"Unterminated '@{{ ... }}' statement block starting at line {line}.");
        }
        string code = _source.Substring(open + 1, close - open - 1);
        _pos = close + 1;
        return new MarkupStatementBlock(code, line);
    }

    private MarkupElement ParseElement()
    {
        int line = LineAt(_pos);
        _pos++; // '<'
        string tag = ReadName();
        var attrs = new List<MarkupAttr>();
        bool selfClosing = false;

        while (true)
        {
            SkipWhitespace();
            if (_pos >= _source.Length) throw new CompileException($"Unexpected end of file in <{tag}> at line {line}.");
            if (StartsWith("/>"))
            {
                _pos += 2;
                selfClosing = true;
                break;
            }
            if (_source[_pos] == '>')
            {
                _pos++;
                break;
            }

            string attrName = ReadAttrName();
            if (attrName.Length == 0)
            {
                throw new CompileException($"Invalid attribute near line {LineAt(_pos)} in <{tag}>: '{Preview(_pos)}'");
            }
            SkipWhitespace();
            if (_pos < _source.Length && _source[_pos] == '=')
            {
                _pos++;
                SkipWhitespace();
                if (_pos >= _source.Length || (_source[_pos] != '"' && _source[_pos] != '\''))
                {
                    throw new CompileException($"Attribute {attrName} on <{tag}> must be quoted (line {LineAt(_pos)}).");
                }
                char quote = _source[_pos++];
                int start = _pos;
                while (_pos < _source.Length && _source[_pos] != quote)
                {
                    // Inside attribute values, @( ... ) can contain C# string literals using the attribute quote.
                    if (_source[_pos] == '@' && _pos + 1 < _source.Length && _source[_pos + 1] == '(')
                    {
                        int closeParen = FindMatchingParenSimple(_source, _pos + 1);
                        if (closeParen < 0)
                        {
                            throw new CompileException($"Unterminated '@(' expression in attribute {attrName} on <{tag}> (line {line}).");
                        }
                        _pos = closeParen + 1;
                        continue;
                    }
                    // Shorthand @Identifier / @Identifier(...) calls can also contain C# string literals using the attribute quote.
                    if (_source[_pos] == '@' && _pos + 1 < _source.Length && (char.IsLetter(_source[_pos + 1]) || _source[_pos + 1] == '_'))
                    {
                        _pos = SkipShorthandExpression(_source, _pos + 1, attrName, tag, line);
                        continue;
                    }
                    _pos++;
                }
                if (_pos >= _source.Length) throw new CompileException($"Unterminated attribute value for {attrName} on <{tag}> (line {line}).");
                string value = _source.Substring(start, _pos - start);
                _pos++; // closing quote
                attrs.Add(new MarkupAttr(attrName, value, true));
            }
            else
            {
                attrs.Add(new MarkupAttr(attrName, string.Empty, false));
            }
        }

        var children = new List<MarkupNode>();
        if (!selfClosing && !VoidTags.Contains(tag))
        {
            children = ParseNodes(stopAtBrace: false, closingTag: tag, stopAtSwitchLabel: false);
            SkipWhitespace();
            if (!StartsWith("</"))
            {
                throw new CompileException($"Expected </{tag}> at line {LineAt(_pos)}.");
            }
            _pos += 2;
            string closeName = ReadName();
            if (!string.Equals(closeName, tag, StringComparison.Ordinal))
            {
                throw new CompileException($"Mismatched closing tag </{closeName}> for <{tag}> at line {LineAt(_pos)}.");
            }
            SkipWhitespace();
            if (_pos >= _source.Length || _source[_pos] != '>')
            {
                throw new CompileException($"Expected '>' after </{closeName}> at line {LineAt(_pos)}.");
            }
            _pos++;
        }

        return new MarkupElement(tag, attrs, children, line);
    }

    private MarkupIf ParseIf()
    {
        int line = LineAt(_pos);
        var branches = new List<MarkupBranch>();
        string cond = ParseParenGroupAfterKeyword("@if");
        branches.Add(new MarkupBranch(RequireExpression(cond, line), ParseBlock(), line));

        while (true)
        {
            int save = _pos;
            SkipWhitespace();
            if (!StartsWith("else"))
            {
                _pos = save;
                break;
            }
            int elseLine = LineAt(_pos);
            _pos += 4;
            SkipWhitespace();
            if (StartsWith("if") && _pos + 2 < _source.Length && (_source[_pos + 2] == '(' || char.IsWhiteSpace(_source[_pos + 2])))
            {
                _pos += 2;
                SkipWhitespace();
                string elseCond = RequireExpression(ParseParenGroup(), elseLine);
                branches.Add(new MarkupBranch(elseCond, ParseBlock(), elseLine));
                continue;
            }
            if (_pos < _source.Length && _source[_pos] == '{')
            {
                branches.Add(new MarkupBranch(null, ParseBlock(), elseLine));
            }
            else
            {
                throw new CompileException($"Expected '{{' after else at line {elseLine}.");
            }
            break;
        }

        return new MarkupIf(branches, line);
    }

    private MarkupForEach ParseForEach()
    {
        int line = LineAt(_pos);
        string header = ParseParenGroupAfterKeyword("@foreach");
        var match = Regex.Match(header, @"^\s*(?:var\s+)?([A-Za-z_][A-Za-z0-9_]*)\s+in\s+(.+)$", RegexOptions.Singleline);
        if (!match.Success)
        {
            throw new CompileException($"Unsupported @foreach header at line {line}: '({header})'. Expected '@foreach (var item in items)'.");
        }
        string varName = match.Groups[1].Value.Trim();
        string expr = RequireExpression(match.Groups[2].Value.Trim(), line);
        return new MarkupForEach(varName, expr, ParseBlock(), line);
    }

    private MarkupFor ParseFor()
    {
        int line = LineAt(_pos);
        string header = ParseParenGroupAfterKeyword("@for");
        List<string> parts = SplitTopLevel(header, ';');
        if (parts.Count != 3)
        {
            throw new CompileException($"Unsupported @for header at line {line}: '({header})'. Expected '@for (var i = 0; i < count; i++)'.");
        }
        string declaration = parts[0].Trim();
        string condition = RequireExpression(parts[1], line);
        string incrementor = RequireExpression(parts[2], line);
        Match decl = Regex.Match(declaration, @"^(?:var\s+)?(?<type>[A-Za-z_][A-Za-z0-9_\.]*(?:\s*<[^;=]+>)?(?:\s*\[\s*\])?\??)\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*(?<init>.+)$", RegexOptions.Singleline);
        if (!decl.Success)
        {
            throw new CompileException($"Unsupported @for initializer at line {line}: '{declaration}'. Declare a single loop variable, e.g. 'var i = 0'.");
        }
        string varName = decl.Groups["name"].Value;
        return new MarkupFor(varName, declaration, condition, incrementor, ParseBlock(), line);
    }

    private MarkupWhile ParseWhile()
    {
        int line = LineAt(_pos);
        string condition = ParseParenGroupAfterKeyword("@while");
        return new MarkupWhile(RequireExpression(condition, line), ParseBlock(), line);
    }

    private MarkupSwitch ParseSwitch()
    {
        int line = LineAt(_pos);
        string expression = ParseParenGroupAfterKeyword("@switch");
        RequireExpression(expression, line);
        SkipWhitespace();
        if (_pos >= _source.Length || _source[_pos] != '{')
        {
            throw new CompileException($"Expected '{{' after @switch (...) at line {LineAt(_pos)}.");
        }
        _pos++;
        var sections = new List<MarkupSwitchSection>();
        while (true)
        {
            SkipWhitespace();
            if (_pos >= _source.Length)
            {
                throw new CompileException($"Missing closing '}}' for @switch opened at line {line}.");
            }
            if (_source[_pos] == '}')
            {
                _pos++;
                break;
            }
            int sectionLine = LineAt(_pos);
            bool isDefault = false;
            string? label = null;
            if (IsWordAt(_pos, "case"))
            {
                _pos += 4;
                while (_pos < _source.Length && (_source[_pos] == ' ' || _source[_pos] == '\t')) _pos++;
                label = ReadCaseLabel(sectionLine);
                if (label.Length == 0)
                {
                    throw new CompileException($"Empty case label in @switch at line {sectionLine}.");
                }
            }
            else if (IsWordAt(_pos, "default"))
            {
                _pos += 7;
                while (_pos < _source.Length && (_source[_pos] == ' ' || _source[_pos] == '\t')) _pos++;
                if (_pos >= _source.Length || _source[_pos] != ':')
                {
                    throw new CompileException($"Expected ':' after 'default' in @switch at line {sectionLine}.");
                }
                _pos++;
                isDefault = true;
            }
            else
            {
                throw new CompileException($"Expected 'case <label>:' or 'default:' in @switch at line {LineAt(_pos)}.");
            }
            List<MarkupNode> children = ParseNodes(stopAtBrace: true, closingTag: null, stopAtSwitchLabel: true);
            children = StripBreakLines(children);
            sections.Add(new MarkupSwitchSection(label, isDefault, children, sectionLine));
        }
        return new MarkupSwitch(expression.Trim(), sections, line);
    }

    private string ReadCaseLabel(int sectionLine)
    {
        int start = _pos;
        int paren = 0;
        int bracket = 0;
        char quote = '\0';
        while (_pos < _source.Length)
        {
            char c = _source[_pos];
            if (quote != '\0')
            {
                if (c == '\\') { _pos += 2; continue; }
                if (c == quote) quote = '\0';
                _pos++;
                continue;
            }
            if (c == '\n' || c == '\r')
            {
                throw new CompileException($"Expected ':' after 'case' label in @switch at line {sectionLine}.");
            }
            if (c == '\'' || c == '"') { quote = c; _pos++; continue; }
            if (c == '(') paren++;
            else if (c == ')') paren--;
            else if (c == '[') bracket++;
            else if (c == ']') bracket--;
            else if (c == ':' && paren == 0 && bracket == 0)
            {
                string label = _source.Substring(start, _pos - start).Trim();
                _pos++;
                return label;
            }
            _pos++;
        }
        throw new CompileException($"Expected ':' after 'case' label in @switch at line {sectionLine}.");
    }

    private static List<string> SplitTopLevel(string text, char separator)
    {
        var parts = new List<string>();
        int start = 0;
        int paren = 0;
        int bracket = 0;
        char quote = '\0';
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0')
            {
                if (c == '\\') { i++; continue; }
                if (c == quote) quote = '\0';
                continue;
            }
            if (c == '\'' || c == '"') { quote = c; continue; }
            if (c == '(') paren++;
            else if (c == ')') paren--;
            else if (c == '[') bracket++;
            else if (c == ']') bracket--;
            else if (c == separator && paren == 0 && bracket == 0)
            {
                parts.Add(text.Substring(start, i - start));
                start = i + 1;
            }
        }
        parts.Add(text.Substring(start));
        return parts;
    }

    private static List<MarkupNode> StripBreakLines(List<MarkupNode> nodes)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            if (nodes[i] is not MarkupText text) continue;
            string[] lines = text.Raw.Split('\n');
            var kept = new List<string>(lines.Length);
            bool changed = false;
            foreach (string line in lines)
            {
                if (Regex.IsMatch(line, @"^\s*break\s*;\s*$"))
                {
                    changed = true;
                    continue;
                }
                kept.Add(line);
            }
            if (changed)
            {
                nodes[i] = new MarkupText(string.Join("\n", kept), text.Line);
            }
        }
        return nodes;
    }

    private bool IsWordAt(int position, string word)
    {
        if (position < 0 || position + word.Length > _source.Length) return false;
        if (string.CompareOrdinal(_source, position, word, 0, word.Length) != 0) return false;
        int end = position + word.Length;
        return end >= _source.Length || !(char.IsLetterOrDigit(_source[end]) || _source[end] == '_');
    }

    private bool AtSwitchSectionLabel()
    {
        if (!IsWordAt(_pos, "case") && !IsWordAt(_pos, "default")) return false;
        int p = _pos - 1;
        while (p >= 0 && (_source[p] == ' ' || _source[p] == '\t' || _source[p] == '\r')) p--;
        if (p >= 0 && _source[p] != '\n' && _source[p] != '}' && _source[p] != ';' && _source[p] != '{') return false;
        // Require a ':' before the end of the line so ordinary prose like "case closed" is not split.
        int q = _pos;
        char quote = '\0';
        int paren = 0;
        while (q < _source.Length && _source[q] != '\n' && _source[q] != '\r')
        {
            char c = _source[q];
            if (quote != '\0')
            {
                if (c == '\\') { q += 2; continue; }
                if (c == quote) quote = '\0';
                q++;
                continue;
            }
            if (c == '\'' || c == '"') { quote = c; q++; continue; }
            if (c == '(') paren++;
            else if (c == ')') paren--;
            else if (c == ':' && paren == 0) return true;
            q++;
        }
        return false;
    }

    private List<MarkupNode> ParseBlock()
    {
        SkipWhitespace();
        if (_pos >= _source.Length || _source[_pos] != '{')
        {
            throw new CompileException($"Expected '{{' at line {LineAt(_pos)}.");
        }
        int openLine = LineAt(_pos);
        _pos++;
        var children = ParseNodes(stopAtBrace: true, closingTag: null, stopAtSwitchLabel: false);
        if (_pos >= _source.Length || _source[_pos] != '}')
        {
            throw new CompileException($"Missing '}}' for block opened at line {openLine}.");
        }
        _pos++;
        return children;
    }

    private string ParseParenGroupAfterKeyword(string keyword)
    {
        if (!StartsWith(keyword)) throw new CompileException($"Expected {keyword} at line {LineAt(_pos)}.");
        _pos += keyword.Length;
        SkipWhitespace();
        return ParseParenGroup();
    }

    private string ParseParenGroup()
    {
        if (_pos >= _source.Length || _source[_pos] != '(')
        {
            throw new CompileException($"Expected '(' at line {LineAt(_pos)}.");
        }
        int start = ++_pos;
        int depth = 1;
        char quote = '\0';
        while (_pos < _source.Length)
        {
            char c = _source[_pos];
            if (quote != '\0')
            {
                if (c == '\\') { _pos += 2; continue; }
                if (c == quote) quote = '\0';
                _pos++;
                continue;
            }
            if (c == '\'' || c == '"') { quote = c; _pos++; continue; }
            if (c == '(') depth++;
            else if (c == ')')
            {
                depth--;
                if (depth == 0)
                {
                    string result = _source.Substring(start, _pos - start);
                    _pos++;
                    return result;
                }
            }
            _pos++;
        }
        throw new CompileException("Unterminated '('.");
    }

    private static string RequireExpression(string expr, int line)
    {
        if (string.IsNullOrWhiteSpace(expr))
        {
            throw new CompileException($"Empty expression at line {line}.");
        }
        return expr.Trim();
    }

    private string ReadName()
    {
        int start = _pos;
        while (_pos < _source.Length && (char.IsLetterOrDigit(_source[_pos]) || _source[_pos] == '_' || _source[_pos] == '-' || _source[_pos] == '.'))
        {
            _pos++;
        }
        return _source.Substring(start, _pos - start);
    }

    private string ReadAttrName()
    {
        int start = _pos;
        while (_pos < _source.Length)
        {
            char c = _source[_pos];
            if (char.IsWhiteSpace(c) || c == '=' || c == '>' || c == '/') break;
            _pos++;
        }
        return _source.Substring(start, _pos - start);
    }

    private string ReadDirectiveWord()
    {
        int save = _pos;
        _pos++;
        int start = _pos;
        while (_pos < _source.Length && char.IsLetter(_source[_pos])) _pos++;
        string word = "@" + _source.Substring(start, _pos - start);
        _pos = save;
        return word;
    }

    private bool IsDirective(string keyword)
    {
        if (!StartsWith(keyword)) return false;
        int end = _pos + keyword.Length;
        return end <= _source.Length && (end == _source.Length || !(char.IsLetterOrDigit(_source[end]) || _source[end] == '_'));
    }

    private bool StartsWith(string value)
    {
        if (_pos + value.Length > _source.Length) return false;
        return string.CompareOrdinal(_source, _pos, value, 0, value.Length) == 0;
    }

    private void SkipWhitespace()
    {
        while (_pos < _source.Length && char.IsWhiteSpace(_source[_pos])) _pos++;
    }

    private int LineAt(int position)
    {
        int line = 1;
        int limit = Math.Min(position, _source.Length);
        for (int i = 0; i < limit; i++)
        {
            if (_source[i] == '\n') line++;
        }
        return line;
    }

    private string Preview(int position)
    {
        int len = Math.Min(30, _source.Length - position);
        return _source.Substring(position, len).Replace("\r", "").Replace("\n", "\\n");
    }
}
