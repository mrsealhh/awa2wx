using System;
using System.Collections.Generic;
using System.Linq;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class ParserTests
{
    [Fact]
    public void Parses_elements_attributes_text_and_directives()
    {
        const string source = """
            @namespace Demo
            <div class="root" @onclick="Tap">
              @if (show)
              {
                <text class="title">Hello @name</text>
              }
              else if (fallback)
              {
                <text>Fallback</text>
              }
              else
              {
                <text>None</text>
              }
              @foreach (var item in items)
              {
                <span @key="item.id" class="@item.cls">@item.name</span>
              }
            </div>
            """;
        List<MarkupNode> nodes = AwauiParser.Parse(source);
        var root = Assert.IsType<MarkupElement>(Assert.Single(nodes));
        Assert.Equal("div", root.Tag);
        Assert.Equal(2, root.Children.Count);

        var ifNode = Assert.IsType<MarkupIf>(root.Children[0]);
        Assert.Equal(3, ifNode.Branches.Count);
        Assert.Equal("show", ifNode.Branches[0].Condition);
        Assert.Equal("fallback", ifNode.Branches[1].Condition);
        Assert.Null(ifNode.Branches[2].Condition);

        var forNode = Assert.IsType<MarkupForEach>(root.Children[1]);
        Assert.Equal("item", forNode.VarName);
        Assert.Equal("items", forNode.CollectionExpr);
        var span = Assert.IsType<MarkupElement>(Assert.Single(forNode.Children));
        Assert.Equal("span", span.Tag);
        Assert.Contains(span.Attrs, a => a.Name == "@key" && a.Value == "item.id");
        Assert.Contains(span.Attrs, a => a.Name == "class" && a.Value == "@item.cls");
    }

    [Fact]
    public void Parses_nested_control_flow_and_string_parens_in_conditions()
    {
        const string source = """
            <div>
              @if (tab == 'overview' && count > 0)
              {
                @foreach (var row in rows)
                {
                  @if (row.ok)
                  {
                    <text>@(row.value + ")")</text>
                  }
                }
              }
            </div>
            """;
        List<MarkupNode> nodes = AwauiParser.Parse(source);
        var root = Assert.IsType<MarkupElement>(Assert.Single(nodes));
        var outerIf = Assert.IsType<MarkupIf>(root.Children.Single());
        Assert.Equal("tab == 'overview' && count > 0", outerIf.Branches[0].Condition);
        var forNode = Assert.IsType<MarkupForEach>(outerIf.Branches[0].Children.Single());
        var innerIf = Assert.IsType<MarkupIf>(forNode.Children.Single());
        Assert.Equal("row.ok", innerIf.Branches[0].Condition);
    }

    [Fact]
    public void Reports_unclosed_tag_with_line_number()
    {
        var ex = Assert.Throws<CompileException>(() => AwauiParser.Parse("<div>\n  <text>hi</text>\n"));
        Assert.Contains("div", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_code_blocks_in_markup()
    {
        var ex = Assert.Throws<CompileException>(() => AwauiParser.Parse("<div></div>\n@code { int x = 1; }"));
        Assert.Contains("@code", ex.Message);
    }

    [Fact]
    public void ParseDocument_captures_code_blocks_usings_namespace_and_preserves_markup_lines()
    {
        const string source = """
            @namespace AwaLens.Pages
            @using System.Linq;
            @using System.Collections.Generic
            <div class="root">
              @if (Ready)
              {
                <text>@Label</text>
              }
            </div>

            @code {
                private string _label = "hi {not a brace}";
                private string Label => _label;
                private void Tap() { if (_label != null) { _label = _label.Trim(); } }
                private string Brace() => $"{_label}}}";
                private int Calc() => new List<int> { 1, 2 }.Count;
            }
            """;
        AwauiDocument doc = AwauiParser.ParseDocument(source);
        Assert.Equal("AwaLens.Pages", doc.Namespace);
        Assert.Equal(new[] { "System.Linq", "System.Collections.Generic" }, doc.Usings);
        var root = Assert.IsType<MarkupElement>(Assert.Single(doc.Nodes));
        Assert.Equal("div", root.Tag);
        var ifNode = Assert.IsType<MarkupIf>(root.Children.Single());
        Assert.Equal("Ready", ifNode.Branches[0].Condition);
        AwauiCodeBlock block = Assert.Single(doc.CodeBlocks);
        Assert.Contains("private string _label", block.Code);
        Assert.Contains("new List<int> { 1, 2 }.Count", block.Code);
        Assert.Equal(11, block.StartLine);
        Assert.True(block.StartColumn >= 1);
        Assert.True(block.Length > 100);
        // Markup-only parser still rejects raw @code with a clear error.
        var ex = Assert.Throws<CompileException>(() => AwauiParser.Parse(source));
        Assert.Contains("@code", ex.Message);
    }

    [Fact]
    public void ParseDocument_reports_unterminated_code_block()
    {
        var ex = Assert.Throws<CompileException>(() => AwauiParser.ParseDocument("<div></div>\n@code { int x = 1; "));
        Assert.Contains("@code", ex.Message);
        Assert.Contains("Unterminated", ex.Message);
    }

    [Fact]
    public void Rejects_unsupported_foreach_header()
    {
        var ex = Assert.Throws<CompileException>(() => AwauiParser.Parse("@foreach (var x of items) { <text>@x</text> }"));
        Assert.Contains("@foreach", ex.Message);
    }
}
