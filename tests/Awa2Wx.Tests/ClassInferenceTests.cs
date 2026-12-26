using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class ClassInferenceTests : IDisposable
{
    private readonly string _tempDir;

    public ClassInferenceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-infer-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private string CreateProject(string name, Dictionary<string, string> files)
    {
        string dir = Path.Combine(_tempDir, name);
        Directory.CreateDirectory(dir);
        foreach (var pair in files)
        {
            string path = Path.Combine(dir, pair.Key.Replace('/', Path.DirectorySeparatorChar));
            string? parent = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            File.WriteAllText(path, pair.Value, new UTF8Encoding(false));
        }
        return dir;
    }

    private string OutDir(string name) => Path.Combine(_tempDir, name + "-out");

    [Fact]
    public void Extracts_class_selectors_from_top_level_and_nested_css_ignoring_values_and_strings()
    {
        const string css = """
            /* .commented-out { color: red; } */
            :root { --paper: #fff; }
            .tone-warning, .insight-card { color: red; }
            @media (max-width: 600px) {
              .tone-positive { color: green; }
            }
            .parent {
              color: blue;
              .nested-child { background: url(icon.svg); content: ".not-a-class"; }
              &[data-mode=".also-not"] { opacity: 0.5; }
            }
            .after { border: 1px solid #000; }
            """;

        HashSet<string> classes = ClassInference.ExtractStyleSheetClasses(css);

        Assert.Contains("tone-warning", classes);
        Assert.Contains("insight-card", classes);
        Assert.Contains("tone-positive", classes);
        Assert.Contains("parent", classes);
        Assert.Contains("nested-child", classes);
        Assert.Contains("after", classes);
        Assert.DoesNotContain("commented-out", classes);
        Assert.DoesNotContain("paper", classes);
        Assert.DoesNotContain("not-a-class", classes);
        Assert.DoesNotContain("also-not", classes);
        Assert.DoesNotContain("svg", classes);
    }

    [Fact]
    public void Extracts_javascript_literal_tokens_and_matches_only_style_sheet_classes()
    {
        const string js = """
            // "comment-class"
            /* 'block-comment-class' */
            const a = 'tone-warning insight-card';
            const b = "tone-positive";
            const c = `tone-neutral ${flag ? 'tone-warning' : "inner-class"} tail`;
            const d = `tone-${state}`;
            const re = /"not-from-regex"/g;
            const obj = { 'kind-chip': true, toneDirect: false };
            """;
        const string css = """
            .tone-warning { color: #d97706; }
            .insight-card { padding: 4px; }
            .tone-positive { color: #16a34a; }
            .tone-neutral { color: #666; }
            .kind-chip { border-radius: 4px; }
            .tail { display: none; }
            .comment-class { display: none; }
            .not-from-regex { display: none; }
            """;

        HashSet<string> tokens = ClassInference.ExtractJavaScriptClasses(js);
        Assert.Contains("tone-warning", tokens);
        Assert.Contains("insight-card", tokens);
        Assert.Contains("tone-positive", tokens);
        Assert.Contains("tone-neutral", tokens);
        Assert.Contains("inner-class", tokens);
        Assert.Contains("kind-chip", tokens);
        Assert.DoesNotContain("comment-class", tokens);
        Assert.DoesNotContain("block-comment-class", tokens);
        Assert.DoesNotContain("not-from-regex", tokens);
        Assert.DoesNotContain("toneDirect", tokens);

        IReadOnlyList<string> matched = ClassInference.InferClasses(css, jsSources: new[] { js });
        Assert.Equal(new[] { "insight-card", "kind-chip", "tail", "tone-neutral", "tone-positive", "tone-warning" }, matched);
    }

    [Fact]
    public void Extracts_csharp_literals_and_interpolation_chunks_without_joining_fragments()
    {
        const string csharp = """"
            namespace Fixture;
            public class Demo
            {
                // "comment-class"
                string a = "tone-warning insight-card";
                string b = @"tone-positive";
                string c = $"{state} tone-neutral {flag}";
                string d = """kind-chip""";
                string e = $"tone-{state}";
                string f = "ignored-token";
                string g = flag ? "inner-positive" : "other";
            }
            """";
        const string css = """
            .tone-warning { color: #d97706; }
            .insight-card { padding: 4px; }
            .tone-positive { color: #16a34a; }
            .tone-neutral { color: #666; }
            .inner-positive { color: #16a34a; }
            .kind-chip { border-radius: 4px; }
            .ignored-token { color: red; }
            .other { color: #999; }
            .comment-class { display: none; }
            .unused { display: none; }
            """;

        HashSet<string> tokens = ClassInference.ExtractCSharpClasses(csharp);
        Assert.Contains("tone-warning", tokens);
        Assert.Contains("insight-card", tokens);
        Assert.Contains("tone-positive", tokens);
        Assert.Contains("tone-neutral", tokens);
        Assert.Contains("inner-positive", tokens);
        Assert.Contains("kind-chip", tokens);
        Assert.DoesNotContain("comment-class", tokens);

        IReadOnlyList<string> matched = ClassInference.InferClasses(css, csharpSources: new[] { csharp });
        Assert.Equal(
            new[] { "ignored-token", "inner-positive", "insight-card", "kind-chip", "other", "tone-neutral", "tone-positive", "tone-warning" },
            matched);

        // Interpolation / concatenation fragments are never joined: "tone-" + state must not infer tone-warning.
        Assert.Empty(ClassInference.InferClasses(".tone-warning { color: red; }", csharpSources: new[] { "class X { string C = $\"tone-{state}\"; }" }));
        Assert.Empty(ClassInference.InferClasses(".tone-warning { color: red; }", jsSources: new[] { "const c = 'tone-' + state;" }));
    }

    [Fact]
    public void Infers_data_module_classes_and_keeps_only_matching_rules()
    {
        const string css = """
            .root { display: block; }
            .tone-warning { color: #d97706; }
            .tone-positive { color: #16a34a; }
            .unrelated { color: #999; }
            """;
        string project = CreateProject("data-infer", new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "data-infer",
                  "appId": "test-appid-not-real",
                  "preview": false,
                  "pages": [
                    {
                      "name": "home",
                      "markup": "pages/Home.awaui",
                      "styleSheet": "styles/app.css",
                      "behavior": "behavior/home.page.js",
                      "data": "data/home.js"
                    }
                  ]
                }
                """,
            ["pages/Home.awaui"] = "<div class=\"root\"><text>Hello</text></div>",
            ["behavior/home.page.js"] = "Page({ data: { tone: require('./data.js').tone } });\n",
            ["data/home.js"] = "module.exports = { tone: 'tone-warning' };\n",
            ["styles/app.css"] = css,
        });

        BuildResult result = Awa2WxCompiler.Build(project, OutDir("data-infer"), previewOverride: false);
        PageBuildResult page = Assert.Single(result.Pages);

        Assert.Equal(new[] { "tone-warning" }, page.InferredClasses);
        Assert.Contains("root", page.Stats.UsedClasses);
        Assert.Contains("tone-warning", page.Stats.UsedClasses);
        Assert.DoesNotContain("tone-positive", page.Stats.UsedClasses);
        Assert.DoesNotContain("unrelated", page.Stats.UsedClasses);
        Assert.Equal(4, page.Css!.TotalRules);
        Assert.Equal(2, page.Css.KeptRules);

        string wxss = File.ReadAllText(page.WxssPath);
        Assert.Contains(".root", wxss);
        Assert.Contains(".tone-warning", wxss);
        Assert.DoesNotContain(".tone-positive", wxss);
        Assert.DoesNotContain(".unrelated", wxss);

        string report = File.ReadAllText(result.ReportPath);
        Assert.Contains("- Inferred dynamic classes: tone-warning", report);
        Assert.Empty(result.ConfigWarnings);
        string warning = Assert.Single(result.InferenceWarnings);
        Assert.Contains("page 'home'", warning);
        Assert.Contains("tone-warning", warning);

        // Inference diagnostics are informational and never fail strict mode (only ConfigWarnings do).
        BuildResult strictResult = Awa2WxCompiler.Build(project, OutDir("data-infer-strict"), previewOverride: false, strict: true);
        Assert.Equal(new[] { "tone-warning" }, Assert.Single(strictResult.Pages).InferredClasses);
        Assert.Single(strictResult.InferenceWarnings);
    }

    [Fact]
    public void Infers_runtime_and_behavior_literals_and_respects_explicit_extra_classes()
    {
        const string css = """
            .root { display: block; }
            .manual-class { color: purple; }
            .insight-card { padding: 4px; }
            .tone-positive { color: #16a34a; }
            .tone-warning { color: #d97706; }
            .unrelated { color: #999; }
            """;
        string project = CreateProject("js-infer", new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "js-infer",
                  "appId": "test-appid-not-real",
                  "preview": false,
                  "pages": [
                    {
                      "name": "home",
                      "markup": "pages/Home.awaui",
                      "styleSheet": "styles/app.css",
                      "extraClasses": ["manual-class"],
                      "behavior": "behavior/home.page.js",
                      "runtime": "runtime/shared.js"
                    }
                  ]
                }
                """,
            ["pages/Home.awaui"] = "<div class=\"root\"><text>Hello</text></div>",
            ["behavior/home.page.js"] = "Page({ data: { cls: 'tone-positive' } });\n",
            ["runtime/shared.js"] = "module.exports = { card: 'insight-card' };\n",
            ["styles/app.css"] = css,
        });

        BuildResult result = Awa2WxCompiler.Build(project, OutDir("js-infer"), previewOverride: false);
        PageBuildResult page = Assert.Single(result.Pages);

        Assert.Equal(new[] { "insight-card", "tone-positive" }, page.InferredClasses);
        Assert.Equal(4, page.Css!.KeptRules);
        string wxss = File.ReadAllText(page.WxssPath);
        Assert.Contains(".root", wxss);
        Assert.Contains(".manual-class", wxss);
        Assert.Contains(".insight-card", wxss);
        Assert.Contains(".tone-positive", wxss);
        Assert.DoesNotContain(".tone-warning", wxss);
        Assert.DoesNotContain(".unrelated", wxss);
        Assert.Contains("- Inferred dynamic classes: insight-card, tone-positive", File.ReadAllText(result.ReportPath));
        Assert.DoesNotContain("manual-class", page.InferredClasses);
    }

    [Fact]
    public void Infers_component_csharp_source_literals_from_all_sources_sorted()
    {
        const string css = """
            .root { display: block; }
            .tone-positive { color: #16a34a; }
            .insight-card { padding: 4px; }
            .tone-warning { color: #d97706; }
            .kind-chip { border-radius: 4px; }
            .unused { color: red; }
            """;
        string project = CreateProject("cs-infer", new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "cs-infer",
                  "appId": "test-appid-not-real",
                  "preview": false,
                  "csharp": {
                    "sources": ["logic/Models.cs", "logic/HomePage.cs"],
                    "output": "generated/csharp.js"
                  },
                  "pages": [
                    {
                      "name": "home",
                      "markup": "pages/Home.awaui",
                      "styleSheet": "styles/app.css",
                      "component": "InferFixture.HomePage"
                    }
                  ]
                }
                """,
            ["pages/Home.awaui"] = "<div class=\"root\"><text>@Title</text></div>",
            ["logic/Models.cs"] = """
                namespace InferFixture;
                public class Model
                {
                    public string Class => "tone-positive";
                }
                """,
            ["logic/HomePage.cs"] = """
                namespace InferFixture;
                public class HomePage
                {
                    public string Title => "Home";
                    public string ToneClass => "tone-warning";
                    public string Combined => "kind-chip insight-card";
                    public string Fragment => $"tone-{Title}";
                }
                """,
            ["styles/app.css"] = css,
        });

        BuildResult result = Awa2WxCompiler.Build(project, OutDir("cs-infer"), previewOverride: false);
        PageBuildResult page = Assert.Single(result.Pages);

        Assert.Equal(new[] { "insight-card", "kind-chip", "tone-positive", "tone-warning" }, page.InferredClasses);
        string wxss = File.ReadAllText(page.WxssPath);
        Assert.Contains(".insight-card", wxss);
        Assert.Contains(".kind-chip", wxss);
        Assert.Contains(".tone-positive", wxss);
        Assert.Contains(".tone-warning", wxss);
        Assert.DoesNotContain(".unused", wxss);
        Assert.Contains("- Inferred dynamic classes: insight-card, kind-chip, tone-positive, tone-warning", File.ReadAllText(result.ReportPath));
    }

    [Fact]
    public void Infers_markup_code_block_literals_without_external_csharp_sources()
    {
        const string css = """
            .root { display: block; }
            .tone-warning { color: #d97706; }
            .insight-card { padding: 4px; }
            .tone-positive { color: #16a34a; }
            .unused { color: red; }
            """;
        string project = CreateProject("code-infer", new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "code-infer",
                  "appId": "test-appid-not-real",
                  "preview": false,
                  "pages": [
                    {
                      "name": "home",
                      "markup": "pages/Home.awaui",
                      "styleSheet": "styles/app.css"
                    }
                  ]
                }
                """,
            ["pages/Home.awaui"] = """
                @namespace CodeInfer
                <div class="@ToneClass"><text>@Label</text></div>

                @code {
                    public string Label => "Code";
                    public string ToneClass => "tone-warning insight-card";
                    public string Fragment(int n) => $"tone-{n}";
                }
                """,
            ["styles/app.css"] = css,
        });

        BuildResult result = Awa2WxCompiler.Build(project, OutDir("code-infer"), previewOverride: false);
        PageBuildResult page = Assert.Single(result.Pages);

        Assert.Equal(new[] { "insight-card", "tone-warning" }, page.InferredClasses);
        string wxss = File.ReadAllText(page.WxssPath);
        Assert.Contains(".insight-card", wxss);
        Assert.Contains(".tone-warning", wxss);
        Assert.DoesNotContain(".tone-positive", wxss);
        Assert.DoesNotContain(".unused", wxss);
        Assert.Contains("- Inferred dynamic classes: insight-card, tone-warning", File.ReadAllText(result.ReportPath));
    }

    [Fact]
    public void No_styleSheet_skips_inference_safely_and_reports_none()
    {
        string project = CreateProject("no-style-infer", new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "no-style-infer",
                  "appId": "test-appid-not-real",
                  "preview": false,
                  "pages": [
                    {
                      "name": "home",
                      "markup": "pages/Home.awaui",
                      "behavior": "behavior/home.page.js",
                      "data": "data/home.js"
                    }
                  ]
                }
                """,
            ["pages/Home.awaui"] = "<div class=\"root\"><text>Hello</text></div>",
            ["behavior/home.page.js"] = "Page({ data: { cls: 'tone-warning' } });\n",
            ["data/home.js"] = "module.exports = { cls: 'tone-warning' };\n",
        });

        BuildResult result = Awa2WxCompiler.Build(project, OutDir("no-style-infer"), previewOverride: false);
        PageBuildResult page = Assert.Single(result.Pages);

        Assert.Empty(page.InferredClasses);
        Assert.Null(page.Css);
        Assert.Empty(result.InferenceWarnings);
        Assert.Contains("- Inferred dynamic classes: none", File.ReadAllText(result.ReportPath));
    }

    [Fact]
    public void Matches_candidates_deterministically_sorted()
    {
        const string css = ".gamma { } .alpha { } .beta { } .delta { }";
        const string js = "const a = 'gamma beta'; const b = `alpha ${'delta'}`;";
        const string csharp = "class X { string A = \"beta alpha\"; }";

        IReadOnlyList<string> inferred = ClassInference.InferClasses(css, new[] { js }, new[] { csharp });

        Assert.Equal(new[] { "alpha", "beta", "delta", "gamma" }, inferred);
        Assert.Equal(inferred, ClassInference.InferClasses(css, new[] { js }, new[] { csharp }));
    }
}
