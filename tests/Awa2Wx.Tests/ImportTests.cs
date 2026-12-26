using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Awa2Wx.Core;
using Awa2Wx.Core.Import;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class ImportTests : IDisposable
{
    private readonly string _tempDir;

    public ImportTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-import-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private static void Write(string dir, string rel, string content)
    {
        string full = Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(false));
    }

    private string CreateFixture(string name = "fixture")
    {
        string src = Path.Combine(_tempDir, name);
        Write(src, "styles/app.css", ":root { --paper: #ffffff; }\n.home { color: var(--paper); padding: 12px; }\n");
        Write(src, "Pages/Home.awaui",
            "<div class=\"home\">\n" +
            "  <text class=\"title\">@Title</text>\n" +
            "  <div class=\"btn\" @onclick=\"Save\">Save</div>\n" +
            "</div>\n");
        Write(src, "Pages/About.awaui",
            "<div class=\"home\">\n" +
            "  <text>About page</text>\n" +
            "</div>\n");
        Write(src, "Pages/Legacy.awaui",
            "<div class=\"home\">\n" +
            "  <text>Legacy page</text>\n" +
            "</div>\n" +
            "@code {\n" +
            "    private int _count;\n" +
            "    public void Inc() => _count++;\n" +
            "}\n");
        Write(src, "Pages/CodePage.awaui",
            "@namespace Demo.Pages\n" +
            "<div class=\"code\">\n" +
            "  <text class=\"count\">@Counter</text>\n" +
            "  <div class=\"btn\" @onclick=\"Inc\">+</div>\n" +
            "</div>\n" +
            "@code {\n" +
            "    [State] int _counter = 2;\n" +
            "    void Inc() => Counter++;\n" +
            "}\n");
        Write(src, "_Imports.awaui", "@using System.Linq\n@using System.Collections.Generic\n");
        Write(src, "HomePage.cs",
            "namespace Demo;\n\n" +
            "public class HomePage\n" +
            "{\n" +
            "    public string Title { get; set; } = \"Imported\";\n" +
            "    public void Save() { }\n" +
            "}\n");
        Write(src, "App.cs", "namespace Demo;\npublic class App { }\n");
        Write(src, "bin/Debug/Generated.cs", "namespace Demo; public class Generated { }\n");
        Write(src, "tests/BrokenTest.cs", "this is not csharp\n");
        Write(src, "README.txt", "not scanned as relevant\n");
        return src;
    }

    [Fact]
    public void Imports_synthetic_awaui_project_and_builds_skeleton()
    {
        string src = CreateFixture();
        string outDir = Path.Combine(_tempDir, "out", "imported");

        ImportResult result = ProjectImporter.Import(src, outDir, "demo-import");

        Assert.Equal("demo-import", result.ProjectName);
        Assert.True(File.Exists(Path.Combine(outDir, "awa2wx.json")));
        Assert.True(File.Exists(Path.Combine(outDir, "IMPORT_REPORT.md")));
        Assert.True(File.Exists(Path.Combine(outDir, "import-manifest.json")));
        Assert.True(File.Exists(Path.Combine(outDir, "pages", "Home.awaui")));
        Assert.True(File.Exists(Path.Combine(outDir, "pages", "About.awaui")));
        Assert.True(File.Exists(Path.Combine(outDir, "pages", "Legacy.awaui")));
        Assert.True(File.Exists(Path.Combine(outDir, "logic", "HomePage.cs")));
        Assert.True(File.Exists(Path.Combine(outDir, "styles", "app.css")));
        Assert.True(File.Exists(Path.Combine(outDir, "behavior", "about.page.js")));
        Assert.True(File.Exists(Path.Combine(outDir, "behavior", "legacy.page.js")));

        // Excluded directories/files were not copied.
        Assert.False(File.Exists(Path.Combine(outDir, "logic", "App.cs")));
        Assert.False(Directory.Exists(Path.Combine(outDir, "logic", "bin")));
        Assert.False(Directory.Exists(Path.Combine(outDir, "logic", "tests")));
        Assert.False(File.Exists(Path.Combine(outDir, "pages", "BrokenTest.cs")));

        ImportedPage home = Assert.Single(result.Pages, p => p.Name == "home");
        Assert.True(home.PreflightOk);
        Assert.True(home.Active);
        Assert.Equal("Demo.HomePage", home.ComponentClass);
        Assert.False(home.PlaceholderBehavior);

        ImportedPage about = Assert.Single(result.Pages, p => p.Name == "about");
        Assert.True(about.Active);
        Assert.Null(about.ComponentClass);
        Assert.True(about.PlaceholderBehavior);
        Assert.Equal("behavior/about.page.js", about.BehaviorPath);

        ImportedPage legacy = Assert.Single(result.Pages, p => p.Name == "legacy");
        Assert.False(legacy.PreflightOk);
        Assert.False(legacy.Active);
        Assert.NotNull(legacy.PreflightError);
        Assert.True(legacy.PlaceholderBehavior);

        ImportedPage codePage = Assert.Single(result.Pages, p => p.Name == "codepage");
        Assert.True(codePage.PreflightOk);
        Assert.True(codePage.Active);
        Assert.Equal("Demo.Pages.CodePage", codePage.ComponentClass);
        Assert.False(codePage.PlaceholderBehavior);
        Assert.Null(codePage.BehaviorPath);
        Assert.True(result.BuildSucceeded, "build error: " + result.BuildError);

        Assert.Equal("styles/app.css", result.Styles.StyleSheet);
        Assert.Equal(2, result.Features.CodeBlocks);

        string config = File.ReadAllText(Path.Combine(outDir, "awa2wx.json"));
        Assert.Contains("\"name\": \"demo-import\"", config);
        Assert.Contains("\"component\": \"Demo.HomePage\"", config);
        Assert.Contains("\"component\": \"Demo.Pages.CodePage\"", config);
        Assert.Contains("\"behavior\": \"behavior/about.page.js\"", config);
        Assert.Contains("\"styleSheet\": \"styles/app.css\"", config);
        Assert.Contains("\"markup\"", config);
        Assert.Contains("components/_Imports.awaui", config);
        Assert.DoesNotContain("\"legacy\"", config);

        string report = File.ReadAllText(Path.Combine(outDir, "IMPORT_REPORT.md"));
        Assert.Contains("@code", report);
        Assert.Contains("Issue #10", report);
        Assert.Contains("IMPORT_REPORT", report);
        Assert.Contains("自动构建尝试", report);
        Assert.Contains("成功", report);
        Assert.Contains("placeholder", report.ToLowerInvariant());
        Assert.Contains("awa2wx build", report);
        Assert.Contains("Demo.HomePage", report);

        string manifest = File.ReadAllText(Path.Combine(outDir, "import-manifest.json"));
        Assert.Contains("\"schemaVersion\": 1", manifest);
        Assert.Contains("\"build\"", manifest);
        Assert.Contains("\"succeeded\": true", manifest);
        Assert.Contains("\"placeholderBehavior\": true", manifest);
        Assert.Contains("awaui-code-blocks", manifest);

        Assert.True(result.BuildAttempted);
        Assert.True(result.BuildSucceeded);
        Assert.Null(result.BuildError);
        Assert.Contains("home", result.BuiltPageNames);
        Assert.Contains("about", result.BuiltPageNames);

        // Simple importable project has no v0.13/v0.14 external-core, wheel or double-click gaps.
        Assert.Equal(0, result.Features.OnDblClickEvents);
        Assert.Equal(0, result.Features.OnWheelEvents);
        Assert.Equal(0, result.Features.ExternalCoreReferences);
        Assert.Empty(result.Features.ExternalCoreNamespaces);
        Assert.Empty(result.ExternalCoreProjects);
        Assert.DoesNotContain(result.Blockers, b => b.Id == "external-core-dependencies");
        Assert.DoesNotContain(result.Blockers, b => b.Id == "onwheel-event");
        Assert.Contains("按参数个数", report);
        Assert.Contains("v0.13", report);
        Assert.DoesNotContain("真实 AwaLens / LensStore 建议路径", report);

        // The emitted skeleton builds directly with the compiler (C# component + JS stub).
        string buildOut = Path.Combine(_tempDir, "build-out");
        BuildResult build = Awa2WxCompiler.Build(outDir, buildOut, previewOverride: false);
        Assert.Contains(build.Pages, p => p.Name == "home");
        Assert.Contains(build.Pages, p => p.Name == "about");
        Assert.True(File.Exists(Path.Combine(build.MiniProgramDirectory, "generated", "csharp.js")));
        Assert.True(File.Exists(Path.Combine(build.MiniProgramDirectory, "pages", "home", "home.wxml")));
        Assert.True(File.Exists(Path.Combine(build.MiniProgramDirectory, "pages", "about", "about.wxml")));
    }

    [Fact]
    public void Imports_awalens_reference_project_with_gap_report()
    {
        const string awalens = @"F:\gitlab\awa-lens";
        if (!Directory.Exists(awalens)) return;
        string outDir = Path.Combine(_tempDir, "awalens-out");

        ImportResult result = ProjectImporter.Import(awalens, outDir, "awalens-import");

        Assert.True(File.Exists(result.ReportPath));
        Assert.True(File.Exists(result.ManifestPath));
        Assert.True(File.Exists(Path.Combine(outDir, "awa2wx.json")));
        Assert.True(result.FilesScanned > 0);

        // UI markup/logic/styles copied; platform/update/core project files skipped.
        Assert.True(File.Exists(Path.Combine(outDir, "pages", "MainView.awaui")));
        Assert.True(File.Exists(Path.Combine(outDir, "logic", "LensStore.cs")));
        Assert.True(File.Exists(Path.Combine(outDir, "styles", "app.css")));
        Assert.Equal("styles/app.css", result.Styles.StyleSheet);
        Assert.False(File.Exists(Path.Combine(outDir, "logic", "App.cs")));
        Assert.False(Directory.Exists(Path.Combine(outDir, "logic", "Updates")));
        Assert.DoesNotContain(result.LogicFiles, f => f.RelativePath.Contains("AwaLens.Core"));
        Assert.Contains(result.SkippedFiles, s => s.Path.EndsWith("App.cs", StringComparison.Ordinal));
        Assert.Contains(result.SkippedFiles, s => s.Path.EndsWith("MainPage.cs", StringComparison.Ordinal));
        Assert.Contains(result.Components, c => c.SourcePath.EndsWith("FilterBar.awaui", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Pages, p => p.SourcePath.EndsWith("FilterBar.awaui", StringComparison.Ordinal));

        // Feature detection + blockers.
        Assert.True(result.Features.CodeBlocks > 0);
        Assert.True(result.Features.StoreReferences > 0);
        Assert.True(result.Features.PlatformReferences > 0);
        Assert.True(result.Features.ChartReferences > 0);
        Assert.True(result.Features.TemplateCSharpExpressions > 0 || result.Features.TemplateHelperCalls > 0);
        Assert.True(result.Features.EventLambdas > 0);
        Assert.True(result.Features.StateGenericReferences > 0);
        Assert.True(result.Features.CustomTags.ContainsKey("FilterBar"));
        Assert.True(result.Features.CustomTags.ContainsKey("LineChart"));
        Assert.Equal(1, result.Features.OnDblClickEvents);
        Assert.Equal(1, result.Features.OnWheelEvents);
        Assert.True(result.Features.ExternalCoreReferences >= 2);
        Assert.Contains("AwaLens.Core", result.Features.ExternalCoreNamespaces);
        Assert.Contains("src/AwaLens.Core", result.ExternalCoreProjects);

        string report = File.ReadAllText(result.ReportPath);
        Assert.Contains("@code", report);
        Assert.Contains("Issue #10", report);
        Assert.Contains("Platform", report);
        Assert.Contains("LineChart", report);
        Assert.Contains("Issue #5", report);
        Assert.Contains("Issue #9", report);
        Assert.Contains("Issue #11", report);
        Assert.Contains("自动构建尝试", report);
        Assert.Contains("LensStore", report);
        Assert.Contains("samples/awalens-store-mini", report);
        Assert.Contains("真实 AwaLens / LensStore 建议路径", report);
        Assert.Contains("按参数个数", report);
        Assert.Contains("__tpl_*", report);
        Assert.Contains("嵌套引号", report);
        Assert.Contains("@ondblclick", report);
        Assert.Contains("@onwheel", report);
        Assert.Contains("v0.14", report);
        Assert.Contains("外部 Core 依赖", report);

        ImportedPage mainView = Assert.Single(result.Pages, p => p.SourcePath.EndsWith("MainView.awaui", StringComparison.Ordinal) || p.Name == "mainview");
        // Since v0.8 template lowering supports @for/@while/@switch, MainView now passes markup preflight
        // and becomes an active @code C# component page (the build attempt still reports remaining gaps such as custom chart components).
        Assert.True(mainView.PreflightOk);
        Assert.True(mainView.Active);
        Assert.Null(mainView.PreflightError);
        Assert.Equal("AwaLens.Pages.MainView", mainView.ComponentClass);
        Assert.False(mainView.PlaceholderBehavior);
        Assert.Null(mainView.BehaviorPath);

        Assert.False(result.PlaceholderPageEmitted);
        Assert.Contains(result.Blockers, b => b.Id == "awaui-code-blocks");
        Assert.Contains(result.Blockers, b => b.Id == "template-csharp-expressions");
        Assert.Contains(result.Blockers, b => b.Id == "charts-canvas");
        Assert.Contains(result.Blockers, b => b.Id == "platform-services");
        Assert.Contains(result.Blockers, b => b.Id == "onwheel-event" && b.Count == 1);
        Assert.Contains(result.Blockers, b => b.Id == "external-core-dependencies" && b.Count >= 2);
        Assert.Equal("partial", Assert.Single(result.Blockers, b => b.Id == "reactive-state-and-store").Status);
        Assert.DoesNotContain(result.Blockers, b => b.Id == "ondblclick-event");

        // Build attempt is always recorded; failure must be reported, never hidden.
        Assert.True(result.BuildAttempted);
        Assert.True(result.BuildSucceeded || !string.IsNullOrWhiteSpace(result.BuildError));
        if (!result.BuildSucceeded)
        {
            Assert.Contains(result.BuildError!, report);
            Assert.Contains(result.Blockers, b => b.Id == "build-failed");
        }
        string manifest = File.ReadAllText(result.ManifestPath);
        Assert.Contains("\"attempted\": true", manifest);
        Assert.Contains("\"codeBlocks\"", manifest);
        Assert.Contains("\"onDblClickEvents\": 1", manifest);
        Assert.Contains("\"onWheelEvents\": 1", manifest);
        Assert.Contains("\"externalCoreProjects\"", manifest);
        Assert.Contains("src/AwaLens.Core", manifest);
        Assert.Contains("\"externalCoreNamespaces\"", manifest);
        Assert.Contains("\"external-core-dependencies\"", manifest);
        Assert.Contains("\"onwheel-event\"", manifest);
    }

    [Fact]
    public void Import_report_reflects_v013_v014_capabilities_and_blockers()
    {
        string src = Path.Combine(_tempDir, "awalens-synthetic");
        Write(src, "src/AwaLens/AwaLens.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        Write(src, "src/AwaLens/Styles/app.css", ":root { --paper: #ffffff; }\n.home { color: var(--paper); padding: 12px; }\n");
        Write(src, "src/AwaLens/Components/FilterBar.awaui",
            "<div class=\"filter-bar\">\n" +
            "  <text>@Store.DraftColumn.Value</text>\n" +
            "</div>\n" +
            "@code {\n" +
            "    public object Store { get; set; } = null!;\n" +
            "}\n");
        Write(src, "src/AwaLens/Pages/MainView.awaui",
            "@namespace AwaLens.Pages\n" +
            "<div class=\"@PickerClass(\"col\")\" @ondblclick=\"Store.TrendResetZoom\" @onwheel=\"OnTrendWheel\">\n" +
            "  <FilterBar Store=\"Store\" />\n" +
            "  <text class=\"count\">@Store.SavedViews.Value.Count</text>\n" +
            "  <text class=\"fmt\">@(Rows.ToString(\"N0\", Invariant))</text>\n" +
            "  <LineChart Data=\"TrendData\" />\n" +
            "</div>\n" +
            "@code {\n" +
            "    public sealed class StoreModel\n" +
            "    {\n" +
            "        public int Count { get; set; }\n" +
            "        public void TrendResetZoom() { }\n" +
            "    }\n" +
            "    public StoreModel Store { get; } = new StoreModel();\n" +
            "    [State] int _hits;\n" +
            "    int Rows => 10;\n" +
            "    string PickerClass(string id) => id;\n" +
            "    void OnTrendWheel() { }\n" +
            "}\n");
        Write(src, "src/AwaLens/LensStore.cs",
            "using System;\n" +
            "using AwAUI.UI;\n" +
            "using AwaLens.Core;\n\n" +
            "namespace AwaLens;\n\n" +
            "public sealed partial class LensStore : IDisposable\n" +
            "{\n" +
            "    public State<int> PageIndex { get; } = new(0);\n" +
            "    public void LoadSample(string id) { LoadSample(id, true); }\n" +
            "    public void LoadSample(string id, bool announce) { }\n" +
            "    public ChartSeries BuildSeries() => new ChartSeries();\n" +
            "    public void Dispose() { }\n" +
            "}\n");
        Write(src, "src/AwaLens.Core/AwaLens.Core.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        Write(src, "src/AwaLens.Core/Contracts.cs", "namespace AwaLens.Core;\npublic sealed class ChartSeries { }\n");

        string outDir = Path.Combine(_tempDir, "awalens-synthetic-out");
        ImportResult result = ProjectImporter.Import(src, outDir, "awalens-synthetic");

        Assert.Equal(1, result.Features.OnDblClickEvents);
        Assert.Equal(1, result.Features.OnWheelEvents);
        Assert.True(result.Features.TemplateCSharpExpressions > 0);
        Assert.True(result.Features.TemplateHelperCalls > 0);
        Assert.True(result.Features.StoreReferences > 0);
        Assert.True(result.Features.StateGenericReferences > 0);
        Assert.True(result.Features.ChartReferences > 0);
        Assert.True(result.Features.ExternalCoreReferences >= 1);
        Assert.Contains("AwaLens.Core", result.Features.ExternalCoreNamespaces);
        Assert.Contains("src/AwaLens.Core", result.ExternalCoreProjects);
        Assert.True(result.Features.CustomTags.ContainsKey("FilterBar"));
        Assert.True(result.Features.CustomTags.ContainsKey("LineChart"));
        Assert.True(File.Exists(Path.Combine(outDir, "logic", "LensStore.cs")));
        Assert.False(Directory.Exists(Path.Combine(outDir, "logic", "AwaLens.Core")));
        Assert.Contains(result.SkippedFiles, s => s.Path.StartsWith("src/AwaLens.Core/", StringComparison.Ordinal));

        Assert.False(result.BuildSucceeded);
        Assert.False(string.IsNullOrWhiteSpace(result.BuildError));
        Assert.Contains(result.Blockers, b => b.Id == "template-csharp-expressions" && b.Status == "partial");
        Assert.Contains(result.Blockers, b => b.Id == "reactive-state-and-store" && b.Status == "partial");
        Assert.Contains(result.Blockers, b => b.Id == "charts-canvas");
        Assert.Contains(result.Blockers, b => b.Id == "custom-components");
        Assert.Contains(result.Blockers, b => b.Id == "onwheel-event" && b.Count == 1);
        Assert.Contains(result.Blockers, b => b.Id == "external-core-dependencies" && b.Count >= 1);
        Assert.Contains(result.Blockers, b => b.Id == "build-failed");
        Assert.DoesNotContain(result.Blockers, b => b.Id == "ondblclick-event");

        string report = File.ReadAllText(result.ReportPath);
        Assert.Contains("samples/awalens-store-mini", report);
        Assert.Contains("真实 AwaLens / LensStore 建议路径", report);
        Assert.Contains("FilterBar", report);
        Assert.Contains("MainView", report);
        Assert.Contains("Issue #13", report);
        Assert.Contains("按参数个数", report);
        Assert.Contains("LoadSample(string, bool)", report);
        Assert.Contains("嵌套引号", report);
        Assert.Contains("__tpl_*", report);
        Assert.Contains("@ondblclick", report);
        Assert.Contains("double-tap", report);
        Assert.Contains("@onwheel", report);
        Assert.Contains("WXML 没有滚轮事件", report);
        Assert.Contains("内建 `<Chart>`", report);
        Assert.Contains("StubWorkbook.cs", report);
        Assert.Contains("LensStorePage.cs", report);
        Assert.Contains("上游 Core", report);

        string manifest = File.ReadAllText(result.ManifestPath);
        Assert.Contains("\"schemaVersion\": 1", manifest);
        Assert.Contains("\"onDblClickEvents\": 1", manifest);
        Assert.Contains("\"onWheelEvents\": 1", manifest);
        Assert.Contains("\"externalCoreReferences\"", manifest);
        Assert.Contains("\"externalCoreNamespaces\"", manifest);
        Assert.Contains("\"externalCoreProjects\"", manifest);
        Assert.Contains("src/AwaLens.Core", manifest);
        Assert.Contains("\"onwheel-event\"", manifest);
        Assert.Contains("\"external-core-dependencies\"", manifest);
    }

    [Fact]
    public void Rejects_non_empty_target_without_force_and_force_overwrites_generated_files()
    {
        string src = CreateFixture("force-fixture");
        string outDir = Path.Combine(_tempDir, "force-out");
        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, "keep-me.txt"), "user file");

        CompileException ex = Assert.Throws<CompileException>(() => ProjectImporter.Import(src, outDir, "force-out"));
        Assert.Contains("not empty", ex.Message);
        Assert.Contains("--force", ex.Message);
        Assert.False(File.Exists(Path.Combine(outDir, "awa2wx.json")));

        // Prepare stale generated content and re-import with force.
        string out2 = Path.Combine(_tempDir, "force-out2");
        ImportResult first = ProjectImporter.Import(src, out2, "force-out");
        Assert.True(first.BuildSucceeded);
        File.WriteAllText(Path.Combine(out2, "pages", "Home.awaui"), "STALE CONTENT");
        File.WriteAllText(Path.Combine(out2, "behavior", "stale.page.js"), "STALE");
        File.WriteAllText(Path.Combine(out2, "keep-me.txt"), "user file");

        Assert.Throws<CompileException>(() => ProjectImporter.Import(src, out2, "force-out"));
        ImportResult second = ProjectImporter.Import(src, out2, "force-out", force: true);

        Assert.True(second.BuildSucceeded);
        Assert.DoesNotContain("STALE", File.ReadAllText(Path.Combine(out2, "pages", "Home.awaui")));
        Assert.False(File.Exists(Path.Combine(out2, "behavior", "stale.page.js")));
        Assert.True(File.Exists(Path.Combine(out2, "keep-me.txt")), "--force overwrites generated entries without deleting unrelated user files");
        Assert.True(File.Exists(Path.Combine(out2, "awa2wx.json")));
    }

    [Fact]
    public void Output_is_deterministic_for_same_source_and_target()
    {
        string src = CreateFixture("determinism-fixture");
        string outDir = Path.Combine(_tempDir, "determinism-out");

        ImportResult first = ProjectImporter.Import(src, outDir, "det-import");
        Dictionary<string, byte[]> firstFiles = SnapshotFiles(outDir);
        ImportResult second = ProjectImporter.Import(src, outDir, "det-import", force: true);
        Dictionary<string, byte[]> secondFiles = SnapshotFiles(outDir);

        Assert.Equal(first.BuildSucceeded, second.BuildSucceeded);
        Assert.Equal(firstFiles.Keys.OrderBy(k => k, StringComparer.Ordinal), secondFiles.Keys.OrderBy(k => k, StringComparer.Ordinal));
        foreach (string rel in firstFiles.Keys)
        {
            Assert.True(firstFiles[rel].SequenceEqual(secondFiles[rel]), "Non-deterministic output: " + rel);
        }
        Assert.Equal(first.Blockers.Select(b => b.Id), second.Blockers.Select(b => b.Id));
        Assert.Equal(first.Pages.Select(p => p.Name), second.Pages.Select(p => p.Name));
    }

    private static Dictionary<string, byte[]> SnapshotFiles(string dir)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string full in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(dir, full).Replace('\\', '/');
            files[rel] = File.ReadAllBytes(full);
        }
        return files;
    }
}
