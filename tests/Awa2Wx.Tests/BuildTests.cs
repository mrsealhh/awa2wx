using System;
using System.IO;
using System.Linq;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class BuildTests : IDisposable
{
    private readonly string _tempDir;

    public BuildTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "samples", "awalens-mini", "awa2wx.json"))) return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Cannot find awa2wx repo root from " + AppContext.BaseDirectory);
    }

    [Fact]
    public void Builds_the_awalens_sample_end_to_end()
    {
        string sample = Path.Combine(FindRepoRoot(), "samples", "awalens-mini");
        string outDir = Path.Combine(_tempDir, "out");

        BuildResult result = Awa2WxCompiler.Build(sample, outDir, "test-appid-not-real");

        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "app.json")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "app.wxss")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "project.config.json")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "pages", "overview", "overview.wxml")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "pages", "overview", "overview.wxss")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "pages", "overview", "overview.js")));
        Assert.NotNull(result.CSharp);
        Assert.Contains("AwaLensMini.OverviewPage", result.CSharp!.TypeNames);
        Assert.Contains("AwaLensMini.SnapshotData", result.CSharp.TypeNames);
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "generated", "csharp.js")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "runtime", "awa2wx-runtime.js")));
        Assert.False(File.Exists(Path.Combine(result.MiniProgramDirectory, "pages", "overview", "data.js")), "AwaLens sample data is compiled from C#");
        Assert.Contains("class OverviewPage", File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "generated", "csharp.js")));
        Assert.Contains("__rt.createPage(__component)", File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "overview", "overview.js")));
        Assert.NotNull(result.PreviewDirectory);
        Assert.True(File.Exists(Path.Combine(result.PreviewDirectory!, "index.html")));
        Assert.True(File.Exists(Path.Combine(result.PreviewDirectory!, "modules.js")));
        Assert.True(File.Exists(result.ReportPath));

        Assert.Equal("test-appid-not-real", result.AppId);
        Assert.Contains("test-appid-not-real", File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "project.config.json")));
        PageBuildResult page = Assert.Single(result.Pages);
        Assert.Equal("overview", page.Name);
        Assert.True(page.Stats.Elements > 100);
        Assert.Equal(8, page.Stats.ForEachBlocks);
        Assert.True(page.Stats.AppIcons > 20);
        Assert.NotNull(page.Css);
        Assert.True(page.Css!.KeptRules > 50);
        Assert.Contains(".insight-card", File.ReadAllText(page.WxssPath));
        Assert.Contains("--paper: #f7f4ee", File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "app.wxss")));
        Assert.DoesNotContain("@onclick", File.ReadAllText(page.WxmlPath));
        Assert.True(result.MiniProgramBytes > 100 * 1024 && result.MiniProgramBytes < 2 * 1024 * 1024);
        Assert.Contains("awa2wx build report", File.ReadAllText(result.ReportPath));
        Assert.Contains("preview", File.ReadAllText(Path.Combine(result.PreviewDirectory!, "preview-boot.js")));
    }

    [Fact]
    public void Overrides_preview_off()
    {
        string sample = Path.Combine(FindRepoRoot(), "samples", "awalens-mini");
        BuildResult result = Awa2WxCompiler.Build(sample, Path.Combine(_tempDir, "out"), previewOverride: false);
        Assert.Null(result.PreviewDirectory);
        Assert.False(Directory.Exists(Path.Combine(result.OutputDirectory, "preview")));
        Assert.True(File.Exists(result.ReportPath));
    }

    [Fact]
    public void Scaffold_creates_a_buildable_starter_without_runtime()
    {
        string projectDir = Path.Combine(_tempDir, "starter");
        string created = Awa2WxScaffold.Create(projectDir);
        Assert.Equal(Path.GetFullPath(projectDir), created);
        Assert.True(File.Exists(Path.Combine(projectDir, "awa2wx.json")));
        Assert.True(File.Exists(Path.Combine(projectDir, "pages", "Hello.awaui")));
        Assert.True(File.Exists(Path.Combine(projectDir, "behavior", "hello.page.js")));

        string outDir = Path.Combine(_tempDir, "starter-out");
        BuildResult result = Awa2WxCompiler.Build(projectDir, outDir);
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "pages", "hello", "hello.wxml")));
        Assert.False(Directory.Exists(Path.Combine(result.MiniProgramDirectory, "runtime")), "starter has no runtime");
        Assert.True(result.PreviewDirectory != null && File.Exists(Path.Combine(result.PreviewDirectory!, "index.html")));

        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "hello", "hello.wxml"));
        Assert.Contains("bindtap=\"Add\"", wxml);
        Assert.Contains("bindtap=\"ToggleTheme\"", wxml);
        Assert.Contains("wx:if=\"{{count >= 3}}\"", wxml);
        string appWxss = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "app.wxss"));
        Assert.Contains("--paper: #f7f4ee", appWxss);
        Assert.Contains(".root.dark", appWxss);
        Assert.Contains(".btn-primary", File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "hello", "hello.wxss")));
    }

    [Fact]
    public void Builds_todo_csharp_component_sample_with_generated_behavior()
    {
        string sample = Path.Combine(FindRepoRoot(), "samples", "todo-mini");
        string outDir = Path.Combine(_tempDir, "todo-out");
        BuildResult result = Awa2WxCompiler.Build(sample, outDir);

        Assert.NotNull(result.CSharp);
        Assert.Equal("generated/csharp.js", result.CSharpModulePath);
        Assert.Contains("TodoMini.TodoPage", result.CSharp!.TypeNames);
        string modulePath = Path.Combine(result.MiniProgramDirectory, "generated", "csharp.js");
        string runtimePath = Path.Combine(result.MiniProgramDirectory, "runtime", "awa2wx-runtime.js");
        Assert.True(File.Exists(modulePath));
        Assert.True(File.Exists(runtimePath));
        string generatedJs = File.ReadAllText(modulePath);
        Assert.Contains("class TodoPage", generatedJs);
        Assert.Contains("class TodoItem", generatedJs);
        Assert.Contains("__cs.linq", generatedJs);
        string pageJs = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "todo", "todo.js"));
        Assert.Contains("__rt.createPage(__component)", pageJs);
        Assert.Contains("generated/csharp.js", pageJs);
        string pageWxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "todo", "todo.wxml"));
        Assert.Contains("data-evt=\"ToggleTodo\" data-arg0=\"{{item.Id}}\"", pageWxml);
        Assert.Contains("bindinput=\"OnNewTitleInput\"", pageWxml);
        Assert.True(File.Exists(Path.Combine(result.PreviewDirectory!, "modules.js")));
        Assert.Contains("generated/csharp.js", File.ReadAllText(Path.Combine(result.PreviewDirectory!, "modules.js")));
        Assert.Contains("C# -> JS", File.ReadAllText(result.ReportPath));
    }

    [Fact]
    public void Rejects_component_without_csharp_sources_or_ctor()
    {
        string projectDir = Path.Combine(_tempDir, "bad-component");
        Directory.CreateDirectory(projectDir);
        File.WriteAllText(Path.Combine(projectDir, "p.awaui"), "<div><text>hi</text></div>");
        File.WriteAllText(Path.Combine(projectDir, "a.cs"), "namespace Demo; public class A { public A(int x) {} }");
        File.WriteAllText(Path.Combine(projectDir, "awa2wx.json"), """
            {
              "name": "bad-component",
              "pages": [ { "name": "p", "markup": "p.awaui", "component": "Demo.A" } ]
            }
            """);
        var ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(projectDir, Path.Combine(_tempDir, "bad-out")));
        Assert.Contains("csharp.sources", ex.Message);

        File.WriteAllText(Path.Combine(projectDir, "awa2wx.json"), """
            {
              "name": "bad-component",
              "csharp": { "sources": ["a.cs"] },
              "pages": [ { "name": "p", "markup": "p.awaui", "component": "Demo.A" } ]
            }
            """);
        var ctorEx = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(projectDir, Path.Combine(_tempDir, "bad-out")));
        Assert.Contains("parameterless constructor", ctorEx.Message);
    }

    [Fact]
    public void Scaffold_csharp_mode_creates_a_buildable_csharp_component_starter()
    {
        string projectDir = Path.Combine(_tempDir, "starter-cs");
        string created = Awa2WxScaffold.Create(projectDir, useCSharp: true);
        Assert.Equal(Path.GetFullPath(projectDir), created);
        Assert.True(File.Exists(Path.Combine(projectDir, "logic", "HelloPage.cs")));
        Assert.False(File.Exists(Path.Combine(projectDir, "behavior", "hello.page.js")));
        string config = File.ReadAllText(Path.Combine(projectDir, "awa2wx.json"));
        Assert.Contains("\"csharp\"", config);
        Assert.Contains("HelloMini.HelloPage", config);

        string outDir = Path.Combine(_tempDir, "starter-cs-out");
        BuildResult result = Awa2WxCompiler.Build(projectDir, outDir);
        Assert.NotNull(result.CSharp);
        Assert.Contains("HelloMini.HelloPage", result.CSharp!.TypeNames);
        string pageJs = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "hello", "hello.js"));
        Assert.Contains("__rt.createPage(__component)", pageJs);
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "generated", "csharp.js")));
        Assert.True(File.Exists(Path.Combine(result.PreviewDirectory!, "index.html")));
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "hello", "hello.wxml"));
        Assert.Contains("class=\"{{DarkClass}}\"", wxml);
        Assert.Contains("bindtap=\"Add\"", wxml);
    }

    [Fact]
    public void Builds_multiple_pages_with_per_page_previews()
    {
        string projectDir = Path.Combine(_tempDir, "multi");
        Directory.CreateDirectory(projectDir);
        File.WriteAllText(Path.Combine(projectDir, "a.awaui"), "<div class=\"page\"><text @onclick=\"Go\">A @name</text></div>");
        File.WriteAllText(Path.Combine(projectDir, "b.awaui"), "<div class=\"page\"><text>B @name</text></div>");
        File.WriteAllText(Path.Combine(projectDir, "a.js"), "Page({ data: { name: 'a' } });");
        File.WriteAllText(Path.Combine(projectDir, "b.js"), "Page({ data: { name: 'b' } });");
        File.WriteAllText(Path.Combine(projectDir, "awa2wx.json"), """
            {
              "name": "multi-demo",
              "preview": true,
              "pages": [
                { "name": "a", "title": "Page A", "markup": "a.awaui", "behavior": "a.js" },
                { "name": "b", "title": "Page B", "markup": "b.awaui", "behavior": "b.js" }
              ]
            }
            """);
        BuildResult result = Awa2WxCompiler.Build(projectDir, Path.Combine(_tempDir, "multi-out"));
        Assert.Equal(2, result.Pages.Count);
        string appJson = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "app.json"));
        Assert.Contains("pages/a/a", appJson);
        Assert.Contains("pages/b/b", appJson);
        Assert.NotNull(result.PreviewDirectory);
        Assert.True(File.Exists(Path.Combine(result.PreviewDirectory!, "index.html")));
        Assert.True(File.Exists(Path.Combine(result.PreviewDirectory!, "a", "index.html")));
        Assert.True(File.Exists(Path.Combine(result.PreviewDirectory!, "b", "index.html")));
        string landing = File.ReadAllText(Path.Combine(result.PreviewDirectory!, "index.html"));
        Assert.Contains("./a/index.html", landing);
        Assert.Contains("./b/index.html", landing);
        string boot = File.ReadAllText(Path.Combine(result.PreviewDirectory!, "b", "preview-boot.js"));
        Assert.Contains("pages/b/b.js", boot);
    }

    [Fact]
    public void Rejects_output_directory_equal_to_project_directory()
    {
        string sample = Path.Combine(FindRepoRoot(), "samples", "awalens-mini");
        var ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(sample, sample));
        Assert.Contains("must differ", ex.Message);
    }

    [Fact]
    public void Rejects_paths_escaping_project_directory()
    {
        string projectDir = Path.Combine(_tempDir, "proj");
        Directory.CreateDirectory(projectDir);
        File.WriteAllText(Path.Combine(projectDir, "awa2wx.json"), """
            {
              "name": "escape-test",
              "pages": [
                { "name": "p", "markup": "../outside.awaui", "behavior": "b.js", "runtime": "r.js" }
              ]
            }
            """);
        var ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(projectDir, Path.Combine(_tempDir, "out")));
        Assert.Contains("escapes the project directory", ex.Message);
    }

    [Fact]
    public void Copies_configured_assets_to_miniprogram_and_preview()
    {
        string projectDir = Path.Combine(_tempDir, "assets-proj");
        Directory.CreateDirectory(Path.Combine(projectDir, "pages"));
        Directory.CreateDirectory(Path.Combine(projectDir, "behavior"));
        Directory.CreateDirectory(Path.Combine(projectDir, "assets", "icons"));
        File.WriteAllText(Path.Combine(projectDir, "pages", "Home.awaui"), "<div class=\"root\"><image class=\"logo\" src=\"/assets/icons/pig.svg\" mode=\"aspectFit\" /></div>");
        File.WriteAllText(Path.Combine(projectDir, "behavior", "home.page.js"), "Page({ data: {} });");
        File.WriteAllText(Path.Combine(projectDir, "assets", "icons", "pig.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>");
        File.WriteAllText(Path.Combine(projectDir, "awa2wx.json"), """
            {
              "name": "assets-test",
              "assets": ["assets"],
              "pages": [
                { "name": "home", "markup": "pages/Home.awaui", "behavior": "behavior/home.page.js" }
              ]
            }
            """);
        string outDir = Path.Combine(_tempDir, "assets-out");
        BuildResult result = Awa2WxCompiler.Build(projectDir, outDir);
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "assets", "icons", "pig.svg")));
        Assert.True(File.Exists(Path.Combine(result.PreviewDirectory!, "assets", "icons", "pig.svg")));
        Assert.Contains("src=\"/assets/icons/pig.svg\"", File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "home", "home.wxml")));

        File.WriteAllText(Path.Combine(projectDir, "awa2wx.json"), """
            {
              "name": "assets-test",
              "assets": ["../outside"],
              "pages": [
                { "name": "home", "markup": "pages/Home.awaui", "behavior": "behavior/home.page.js" }
              ]
            }
            """);
        var ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(projectDir, Path.Combine(_tempDir, "assets-out2")));
        Assert.Contains("escapes the project directory", ex.Message);
    }

    [Fact]
    public void Builds_pigdesk_sample_with_assets_templates_and_preview_mappings()
    {
        string sample = Path.Combine(FindRepoRoot(), "samples", "pigdesk-mini");
        string outDir = Path.Combine(_tempDir, "pigdesk-out");
        BuildResult result = Awa2WxCompiler.Build(sample, outDir, "test-appid-not-real");

        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "pages", "desk", "desk.wxml")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "pages", "desk", "desk.wxss")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "assets", "desk.svg")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "assets", "Dishes", "cover.svg")));
        Assert.True(File.Exists(Path.Combine(result.PreviewDirectory!, "assets", "desk.svg")));
        Assert.NotNull(result.CSharp);
        Assert.Contains("PigDeskMini.DeskPage", result.CSharp!.TypeNames);
        Assert.Contains("PigDeskMini.Spending", result.CSharp.TypeNames);
        Assert.Contains("PigDeskMini.AnnualReport", result.CSharp.TypeNames);
        Assert.Contains("PigDeskMini.PigImport", result.CSharp.TypeNames);
        Assert.NotNull(result.Capabilities);
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "capabilities.json")));
        Assert.True(result.Capabilities!.Capabilities[CapabilityIds.ExportImage]);
        Assert.False(result.Capabilities.Capabilities[CapabilityIds.FloatingWindow]);
        Assert.Contains(result.Capabilities.Usages, u => u.Api == "Wx.ExportCardPng" && u.Status == "mapped");
        Assert.Contains(result.Capabilities.Usages, u => u.Api == "Wx.ChooseTextFile" && u.Status == "mapped");
        Assert.Contains("## Capabilities (`wechat`)", File.ReadAllText(result.ReportPath));
        PageBuildResult page = Assert.Single(result.Pages);
        Assert.Equal("desk", page.Name);
        Assert.True(page.Stats.TemplateExpressions > 100);
        Assert.True(page.Stats.ForEachBlocks >= 10);
        string wxml = File.ReadAllText(page.WxmlPath);
        Assert.Contains("bindtap=\"HomeApply\"", wxml);
        Assert.Contains("data-evt=\"OpenReceiptById\"", wxml);
        Assert.Contains("bindtap=\"ExportReceiptAsync\"", wxml);
        Assert.Contains("bindtap=\"ExportMemberCardAsync\"", wxml);
        Assert.Contains("bindtap=\"ExportAnnualAsync\"", wxml);
        Assert.Contains("bindtap=\"ImportFromFileAsync\"", wxml);
        Assert.DoesNotContain("@foreach", wxml);
        Assert.DoesNotContain("@onclick", wxml);
        Assert.True(result.MiniProgramBytes < 2 * 1024 * 1024);
        string previewCss = File.ReadAllText(Path.Combine(result.PreviewDirectory!, "preview.css"));
        Assert.Contains(".phone div {", previewCss);
        Assert.DoesNotContain(".phone view {", previewCss);
        string previewShim = File.ReadAllText(Path.Combine(result.PreviewDirectory!, "wxml-shim.js"));
        Assert.Contains("domEl = document.createElement('img')", previewShim);
    }

    [Fact]
    public void Reports_invalid_page_names_and_duplicates()
    {
        string projectDir = Path.Combine(_tempDir, "proj");
        Directory.CreateDirectory(projectDir);
        File.WriteAllText(Path.Combine(projectDir, "awa2wx.json"), """
            {
              "name": "bad-pages",
              "pages": [
                { "name": "BadName", "markup": "p.awaui", "behavior": "b.js", "runtime": "r.js" }
              ]
            }
            """);
        var ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(projectDir, Path.Combine(_tempDir, "out")));
        Assert.Contains("Invalid page name", ex.Message);
    }
}
