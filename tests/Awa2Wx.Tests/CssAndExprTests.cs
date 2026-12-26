using System.Collections.Generic;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class CssAndExprTests
{
    private const string Css = """
        @import "tailwindcss";
        @theme inline { --color-primary: red; }
        :root, .lens-root { --paper: #f7f4ee; --ink: #1b1a17; }
        .lens-root.dark { --paper: #141413; }
        .theme.dark { --paper: #101010; }
        .lens-root { display: flex; width: 100%; }
        .card { padding: 12px; background: var(--paper); animation: rise 0.2s ease; }
        .unused { color: red; }
        @keyframes rise { from { opacity: 0; } to { opacity: 1; } }
        ::-webkit-scrollbar { width: 4px; }
        @media (max-width: 600px) { .card { padding: 8px; } }
        """;

    [Fact]
    public void Extracts_tokens_shared_rules_and_referenced_keyframes()
    {
        var used = new HashSet<string> { "lens-root", "dark", "card" };
        CssAnalysis result = CssTools.Analyze(Css, used);

        Assert.Contains("page,", result.TokensCss);
        Assert.Contains(".lens-root {", result.TokensCss);
        Assert.Contains(".lens-root.dark {", result.TokensCss);
        Assert.Contains("--paper: #141413", result.TokensCss);
        Assert.Contains(".theme.dark {", result.TokensCss);
        Assert.Contains(".card {", result.SharedCss);
        Assert.Contains("var(--paper)", result.SharedCss);
        Assert.Contains("@keyframes rise", result.SharedCss);
        Assert.DoesNotContain(".unused", result.SharedCss);
        Assert.DoesNotContain("@import", result.SharedCss);
        Assert.DoesNotContain("@theme", result.SharedCss);
        Assert.DoesNotContain("::-webkit-scrollbar", result.SharedCss);
        Assert.Contains("@media (max-width: 600px)", result.SharedCss);
        Assert.Contains("padding: 8px;", result.SharedCss);
        Assert.Equal(1, result.KeyframesKept);
        Assert.Contains(result.Diagnostics, d => d.Code == CssTools.UnsupportedAtRuleDiagnosticCode && d.Message.Contains("@import"));
        Assert.Contains(result.Diagnostics, d => d.Code == CssTools.UnsupportedAtRuleDiagnosticCode && d.Message.Contains("@theme"));
    }

    [Fact]
    public void Maps_page_selector_to_body_for_preview_only()
    {
        string css = "page, .lens-root { --x: 1; }\n.page { color: red; }\n.x { background: url(page); }";
        string preview = CssTools.ToPreviewCss(css);
        Assert.Contains("body, .lens-root", preview);
        Assert.Contains(".page {", preview);
        Assert.Contains("url(page)", preview);
    }

    [Fact]
    public void Maps_wxml_type_selectors_for_browser_preview_only()
    {
        string css = "view, text, span, input, scroll-view { box-sizing: border-box; }\n.phone view { display: flex; }\n.phone text { display: block; }\n.phone image { flex-shrink: 0; }\n.hero { background-image: url(hero.png); text-align: center; }\nscroll-view.scroll { overflow: auto; }";
        string preview = CssTools.ToPreviewCss(css);
        Assert.Contains("div, span, span, input, div {", preview);
        Assert.Contains(".phone div { display: flex; }", preview);
        Assert.Contains(".phone span { display: block; }", preview);
        Assert.Contains(".phone img { flex-shrink: 0; }", preview);
        Assert.Contains("background-image: url(hero.png)", preview);
        Assert.Contains("text-align: center", preview);
        Assert.Contains("div.scroll { overflow: auto; }", preview);
        Assert.DoesNotContain("scroll-view", preview);
    }

    [Fact]
    public void Splits_event_args_at_top_level()
    {
        List<string> args = Expr.SplitArgs("s.id, fn(a, b), 'x, y'");
        Assert.Equal(3, args.Count);
        Assert.Equal("s.id", args[0]);
        Assert.Equal("fn(a, b)", args[1]);
        Assert.Equal("'x, y'", args[2]);
    }

    [Theory]
    [InlineData("Store.Data.Value.Name", "Store.")]
    [InlineData("items.Select(x => x.Name)", "=>")]
    [InlineData("x = 1", "Assignment")]
    [InlineData("new Foo()", "new")]
    public void Rejects_csharp_only_or_unsafe_expressions(string expr, string expected)
    {
        var ex = Assert.Throws<CompileException>(() => Expr.Validate(expr, "test"));
        Assert.Contains(expected, ex.Message, System.StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Accepts_js_compatible_expressions()
    {
        Assert.Equal("dark ? 'a' : 'b'", Expr.Validate(" dark ? 'a' : 'b' ", "test"));
        Assert.Equal("items.length > 0 && ready", Expr.Validate("items.length > 0 && ready", "test"));
    }
}
