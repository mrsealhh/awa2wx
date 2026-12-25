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

    private AwauiParser(string source)
    {
        _source = source;
    }

    public static List<MarkupNode> Parse(string source)
    {
        // Strip @* ... *@ comments but keep newlines for accurate line numbers.
        string cleaned = CommentRegex.Replace(source, m => new string('\n', CountNewlines(m.Value)));
        var parser = new AwauiParser(cleaned);
        parser.SkipProlog();
        var nodes = parser.ParseNodes(stopAtBrace: false, closingTag: null);
        parser.SkipWhitespace();
        if (parser._pos < parser._source.Length)
        {
            throw new CompileException($"Unexpected trailing content at line {parser.LineAt(parser._pos)}: '{parser.Preview(parser._pos)}'");
        }
        return nodes;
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
        // Skip @namespace / @using lines before the first element.
        while (true)
        {
            SkipWhitespace();
            if (StartsWith("@namespace") || StartsWith("@using"))
            {
                while (_pos < _source.Length && _source[_pos] != '\n') _pos++;
                continue;
            }
            break;
        }
    }

    private List<MarkupNode> ParseNodes(bool stopAtBrace, string? closingTag)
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
                if (IsDirective("@code") || IsDirective("@inject"))
                {
                    throw new CompileException($"'{ReadDirectiveWord()}' blocks are not supported by the mini-program subset at line {LineAt(_pos)}. Move logic into page behavior JS.");
                }
                if (IsDirective("@for") || IsDirective("@while") || IsDirective("@switch"))
                {
                    throw new CompileException($"'{ReadDirectiveWord()}' is not supported by the mini-program subset at line {LineAt(_pos)}. Use @foreach or precompute data in JS.");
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
        _ => 0,
    };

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
                while (_pos < _source.Length && _source[_pos] != quote) _pos++;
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
            children = ParseNodes(stopAtBrace: false, closingTag: tag);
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

    private List<MarkupNode> ParseBlock()
    {
        SkipWhitespace();
        if (_pos >= _source.Length || _source[_pos] != '{')
        {
            throw new CompileException($"Expected '{{' at line {LineAt(_pos)}.");
        }
        int openLine = LineAt(_pos);
        _pos++;
        var children = ParseNodes(stopAtBrace: true, closingTag: null);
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
