using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class CssNestedTests
{
    [Fact]
    public void Flattens_nested_selectors_and_keeps_parent_declarations()
    {
        string css = """
            .card {
              padding: 12px;
              .title { color: red; }
              &:hover { color: blue; }
              & > .icon { width: 10px; }
              .dark & { background: #000; }
              &.active { border: 1px solid; }
              & + & { margin-top: 8px; }
              margin: 4px;
            }
            """;
        var used = new HashSet<string> { "card", "title", "icon", "dark", "active" };
        CssAnalysis result = CssTools.Analyze(css, used);

        Assert.Contains(".card {\n  padding: 12px;\n  margin: 4px;\n}", result.SharedCss);
        Assert.Contains(".card .title {\n  color: red;\n}", result.SharedCss);
        Assert.Contains(".card:hover {\n  color: blue;\n}", result.SharedCss);
        Assert.Contains(".card > .icon {\n  width: 10px;\n}", result.SharedCss);
        Assert.Contains(".dark .card {\n  background: #000;\n}", result.SharedCss);
        Assert.Contains(".card.active {\n  border: 1px solid;\n}", result.SharedCss);
        Assert.Contains(".card + .card {\n  margin-top: 8px;\n}", result.SharedCss);
        Assert.DoesNotContain("&", result.SharedCss);
        Assert.Equal(7, result.TotalRules);
        Assert.Equal(7, result.KeptRules);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void Flattens_selector_lists_and_arbitrarily_deep_nesting()
    {
        string css = """
            .a, .b {
              & > .c, .x { color: red; }
            }
            .outer {
              .mid {
                .inner { color: blue; }
              }
            }
            """;
        var used = new HashSet<string> { "a", "b", "c", "x", "outer", "mid", "inner" };
        CssAnalysis result = CssTools.Analyze(css, used);

        Assert.Contains(".a > .c,\n.b > .c,\n.a .x,\n.b .x {\n  color: red;\n}", result.SharedCss);
        Assert.Contains(".outer .mid .inner {\n  color: blue;\n}", result.SharedCss);
        Assert.Equal(2, result.KeptRules);
        Assert.Equal(5, result.TotalRules);
    }

    [Fact]
    public void Flattens_nested_media_inside_rule_and_filters_inner_rules()
    {
        string css = """
            .card {
              padding: 12px;
              @media (min-width: 600px) {
                padding: 20px;
                .title { font-size: 18px; }
                &:hover { color: red; }
              }
            }
            @media (max-width: 600px) {
              .card { padding: 8px; }
              .unused { color: gray; }
              div { padding: 0; }
            }
            @media (max-width: 900px) {
              .nobody { color: blue; }
            }
            """;
        var used = new HashSet<string> { "card", "title" };
        CssAnalysis result = CssTools.Analyze(css, used);

        Assert.Contains(".card {\n  padding: 12px;\n}", result.SharedCss);
        Assert.Contains(
            "@media (min-width: 600px) {\n  .card {\n    padding: 20px;\n  }\n\n  .card .title {\n    font-size: 18px;\n  }\n\n  .card:hover {\n    color: red;\n  }\n}",
            result.SharedCss);
        Assert.Contains("@media (max-width: 600px) {\n  .card {\n    padding: 8px;\n  }\n}", result.SharedCss);
        Assert.DoesNotContain(".unused", result.SharedCss);
        Assert.DoesNotContain("div {", result.SharedCss);
        Assert.DoesNotContain("@media (max-width: 900px)", result.SharedCss);
        Assert.DoesNotContain(".nobody", result.SharedCss);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void Keeps_top_level_media_only_when_a_class_is_reachable()
    {
        string css = """
            @media (max-width: 600px) {
              .card { padding: 8px; }
              .unused { color: red; }
            }
            @media (min-width: 601px) {
              .other { color: blue; }
            }
            """;
        CssAnalysis kept = CssTools.Analyze(css, new HashSet<string> { "card" });
        Assert.Contains("@media (max-width: 600px)", kept.SharedCss);
        Assert.Contains(".card {", kept.SharedCss);
        Assert.DoesNotContain(".unused", kept.SharedCss);
        Assert.DoesNotContain("@media (min-width: 601px)", kept.SharedCss);
        Assert.Contains("card", kept.MatchedClasses);
        Assert.Equal(1, kept.KeptRules);
        Assert.Equal(3, kept.TotalRules);

        CssAnalysis dropped = CssTools.Analyze(css, new HashSet<string> { "nothing" });
        Assert.Equal(string.Empty, dropped.SharedCss);
        Assert.Equal(0, dropped.KeptRules);
        Assert.Equal(3, dropped.TotalRules);
    }

    [Fact]
    public void Preserves_tokens_and_referenced_keyframes_including_nested_media_keyframes()
    {
        string css = """
            :root, .theme { --paper: #fff; --ink: #111; }
            .theme.dark { --paper: #000; }
            .card {
              padding: 12px;
              animation: rise 0.2s ease;
              .title { animation: fade 0.3s ease; }
              @media (min-width: 600px) {
                animation-name: pulse;
                @keyframes pulse { from { opacity: 0; } to { opacity: 1; } }
              }
            }
            @keyframes rise { from { opacity: 0; } to { opacity: 1; } }
            @keyframes fade { from { opacity: 0; } to { opacity: 1; } }
            @keyframes unused { from { opacity: 0; } to { opacity: 1; } }
            """;
        CssAnalysis result = CssTools.Analyze(css, new HashSet<string> { "card", "title" });

        Assert.Contains("page,", result.TokensCss);
        Assert.Contains(".theme {", result.TokensCss);
        Assert.Contains("--paper: #fff;", result.TokensCss);
        Assert.Contains(".theme.dark {", result.TokensCss);
        Assert.Contains("--paper: #000;", result.TokensCss);
        Assert.Equal(2, result.TokenRules);
        Assert.Contains("@keyframes rise", result.SharedCss);
        Assert.Contains("@keyframes fade", result.SharedCss);
        Assert.Contains("@keyframes pulse", result.SharedCss);
        Assert.Contains("@media (min-width: 600px)", result.SharedCss);
        Assert.Contains(".card {\n    animation-name: pulse;\n  }", result.SharedCss);
        Assert.DoesNotContain("@keyframes unused", result.SharedCss);
        Assert.Equal(3, result.KeyframesKept);
    }

    [Fact]
    public void Records_diagnostics_for_unsupported_at_rules_and_skips_them_safely()
    {
        string css = """
            @import "tailwindcss";
            @theme inline { --color-primary: red; }
            @supports (display: grid) { .card { display: grid; } }
            @layer components { .card { color: red; } }
            @container (min-width: 400px) { .card { color: blue; } }
            .card {
              color: green;
              @supports (display: flex) { display: flex; }
            }
            """;
        CssAnalysis result = CssTools.Analyze(css, new HashSet<string> { "card" });

        Assert.Contains(".card {\n  color: green;\n}", result.SharedCss);
        Assert.DoesNotContain("@import", result.SharedCss);
        Assert.DoesNotContain("@theme", result.SharedCss);
        Assert.DoesNotContain("@supports", result.SharedCss);
        Assert.DoesNotContain("@layer", result.SharedCss);
        Assert.DoesNotContain("@container", result.SharedCss);
        Assert.DoesNotContain("display: grid", result.SharedCss);
        Assert.DoesNotContain("display: flex", result.SharedCss);
        Assert.DoesNotContain("color: red", result.SharedCss);
        Assert.DoesNotContain("color: blue", result.SharedCss);

        Assert.Equal(6, result.Diagnostics.Count);
        Assert.All(result.Diagnostics, d =>
        {
            Assert.Equal("warning", d.Severity);
            Assert.Equal(CssTools.UnsupportedAtRuleDiagnosticCode, d.Code);
        });
        Assert.Contains(result.Diagnostics, d => d.Message.Contains("@import", StringComparison.Ordinal));
        Assert.Contains(result.Diagnostics, d => d.Message.Contains("@theme", StringComparison.Ordinal));
        Assert.Equal(2, result.Diagnostics.Count(d => d.Message.Contains("@supports", StringComparison.Ordinal)));
        Assert.Contains(result.Diagnostics, d => d.Message.Contains("@layer", StringComparison.Ordinal));
        Assert.Contains(result.Diagnostics, d => d.Message.Contains("@container", StringComparison.Ordinal));
        Assert.Equal(2, result.AtRuleCounts["@supports"]);
    }

    [Fact]
    public void Preserves_flat_css_output_byte_for_byte()
    {
        string css = """
            :root, .root { --paper: #fff; }
            .root.dark { --paper: #111; }
            .card { padding: 12px; background: var(--paper); animation: rise 0.2s ease; }
            .unused { color: red; }
            @keyframes rise { from { opacity: 0; } to { opacity: 1; } }
            """;
        CssAnalysis result = CssTools.Analyze(css, new HashSet<string> { "root", "card" });

        Assert.Equal(
            "page,\n.root {\n  --paper: #fff;\n}\n\n.root.dark {\n  --paper: #111;\n}",
            result.TokensCss);
        Assert.Equal(
            "@keyframes rise { from { opacity: 0; } to { opacity: 1; } }\n\n.card {\n  padding: 12px; background: var(--paper); animation: rise 0.2s ease;\n}",
            result.SharedCss);
        Assert.Equal(4, result.TotalRules);
        Assert.Equal(1, result.KeptRules);
    }

    [Fact]
    public void Preview_conversion_handles_media_and_flattened_wxml_type_selectors()
    {
        string wxss = "@media (min-width: 600px) {\n  page {\n    color: red;\n  }\n\n  .card view {\n    display: flex;\n  }\n}";
        string preview = CssTools.ToPreviewCss(wxss);

        Assert.Contains("@media (min-width: 600px)", preview);
        Assert.Contains("body {\n    color: red;", preview);
        Assert.Contains(".card div {\n    display: flex;", preview);
        Assert.DoesNotContain("page {", preview);
        Assert.DoesNotContain("view {", preview);
    }

    [Fact]
    public void Builds_project_with_nested_css_media_and_reports_diagnostics()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-css-nested-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(tempDir, "pages"));
            Directory.CreateDirectory(Path.Combine(tempDir, "behavior"));
            Directory.CreateDirectory(Path.Combine(tempDir, "styles"));
            File.WriteAllText(Path.Combine(tempDir, "pages", "Home.awaui"), "<div class=\"card\"><text class=\"title\">Hi</text><div class=\"icon\"></div></div>");
            File.WriteAllText(Path.Combine(tempDir, "behavior", "home.page.js"), "Page({ data: {} });");
            File.WriteAllText(Path.Combine(tempDir, "styles", "app.css"), """
                @import "tailwindcss";
                :root, .theme { --paper: #f7f4ee; }
                .card {
                  padding: 12px;
                  .title { font-size: 18px; }
                  &:hover { color: red; }
                  @media (min-width: 600px) {
                    padding: 20px;
                    .icon { width: 16px; }
                  }
                }
                @supports (display: grid) { .card { display: grid; } }
                """);
            File.WriteAllText(Path.Combine(tempDir, "awa2wx.json"), """
                {
                  "name": "css-nested-demo",
                  "pages": [
                    { "name": "home", "title": "Home", "markup": "pages/Home.awaui", "styleSheet": "styles/app.css", "behavior": "behavior/home.page.js" }
                  ]
                }
                """);

            BuildResult result = Awa2WxCompiler.Build(tempDir, Path.Combine(tempDir, "out"), "test-appid-not-real");
            string pageWxss = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "home", "home.wxss"));
            Assert.Contains(".card {\n  padding: 12px;\n}", pageWxss);
            Assert.Contains(".card .title {\n  font-size: 18px;\n}", pageWxss);
            Assert.Contains(".card:hover {\n  color: red;\n}", pageWxss);
            Assert.Contains("@media (min-width: 600px)", pageWxss);
            Assert.Contains(".card .icon {\n    width: 16px;\n  }", pageWxss);
            Assert.Contains("padding: 20px;", pageWxss);
            Assert.DoesNotContain("@supports", pageWxss);
            Assert.DoesNotContain("@import", pageWxss);
            Assert.DoesNotContain("&", pageWxss);

            string appWxss = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "app.wxss"));
            Assert.Contains("page,", appWxss);
            Assert.Contains("--paper: #f7f4ee", appWxss);

            PageBuildResult page = Assert.Single(result.Pages);
            Assert.NotNull(page.Css);
            Assert.Contains(page.Css!.Diagnostics, d => d.Message.Contains("@supports", StringComparison.Ordinal));
            Assert.Contains(page.Css.Diagnostics, d => d.Message.Contains("@import", StringComparison.Ordinal));

            string report = File.ReadAllText(result.ReportPath);
            Assert.Contains("## CSS diagnostics", report);
            Assert.Contains(CssTools.UnsupportedAtRuleDiagnosticCode, report);
            Assert.Contains("@supports", report);

            string previewCss = File.ReadAllText(Path.Combine(result.PreviewDirectory!, "preview.css"));
            Assert.Contains("@media (min-width: 600px)", previewCss);
            Assert.Contains(".card .title {", previewCss);
            Assert.Contains("body,", previewCss);
            Assert.DoesNotContain("@supports", previewCss);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* best effort */ }
        }
    }
}
