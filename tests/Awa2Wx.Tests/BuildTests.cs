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

        BuildResult result = Awa2WxCompiler.Build(sample, outDir, "wx1234567890abcdef");

        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "app.json")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "app.wxss")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "project.config.json")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "pages", "overview", "overview.wxml")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "pages", "overview", "overview.wxss")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "pages", "overview", "overview.js")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "pages", "overview", "data.js")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "runtime", "awaui-mp-runtime.js")));
        Assert.NotNull(result.PreviewDirectory);
        Assert.True(File.Exists(Path.Combine(result.PreviewDirectory!, "index.html")));
        Assert.True(File.Exists(Path.Combine(result.PreviewDirectory!, "modules.js")));
        Assert.True(File.Exists(result.ReportPath));

        Assert.Equal("wx1234567890abcdef", result.AppId);
        Assert.Contains("wx1234567890abcdef", File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "project.config.json")));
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
