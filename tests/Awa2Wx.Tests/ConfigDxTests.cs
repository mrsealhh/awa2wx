using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class ConfigDxTests : IDisposable
{
    private readonly string _tempDir;

    public ConfigDxTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-config-dx-tests-" + Guid.NewGuid().ToString("N"));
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

    private static void WriteFile(string dir, string relativePath, string content)
    {
        string full = Path.Combine(dir, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(false));
    }

    private string CreateProject(string configJson, params (string Path, string Content)[] files)
    {
        string dir = Path.Combine(_tempDir, "proj-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        WriteFile(dir, "awa2wx.json", configJson);
        foreach ((string path, string content) in files)
        {
            WriteFile(dir, path, content);
        }
        return dir;
    }

    private static void AssertPropertiesKnown(JsonElement obj, JsonElement schemaProperties, string context, params string[] required)
    {
        foreach (JsonProperty property in obj.EnumerateObject())
        {
            Assert.True(schemaProperties.TryGetProperty(property.Name, out _), $"{context}: schema is missing property '{property.Name}'");
        }
        foreach (string req in required)
        {
            Assert.True(obj.TryGetProperty(req, out _), $"{context}: missing required property '{req}'");
        }
    }

    [Fact]
    public void Schema_file_parses_and_covers_current_config_fields()
    {
        string repoRoot = FindRepoRoot();
        string schemaPath = Path.Combine(repoRoot, "schema", "awa2wx.schema.json");
        Assert.True(File.Exists(schemaPath), "schema/awa2wx.schema.json should exist");
        using JsonDocument schemaDoc = JsonDocument.Parse(File.ReadAllText(schemaPath));
        JsonElement root = schemaDoc.RootElement;
        Assert.Equal("https://json-schema.org/draft/2020-12/schema", root.GetProperty("$schema").GetString());
        JsonElement properties = root.GetProperty("properties");
        foreach (string name in new[] { "$schema", "name", "appId", "target", "capabilities", "preview", "window", "pages", "components", "csharp", "markup", "assets" })
        {
            Assert.True(properties.TryGetProperty(name, out _), $"schema missing top-level property '{name}'");
        }
        string[] required = root.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Contains("name", required);
        Assert.Contains("pages", required);
        Assert.Equal("boolean", properties.GetProperty("preview").GetProperty("type").GetString());
        Assert.Equal("^[A-Za-z0-9][A-Za-z0-9._-]*$", properties.GetProperty("name").GetProperty("pattern").GetString());

        JsonElement defs = root.GetProperty("$defs");
        foreach (string def in new[] { "window", "page", "component", "csharp", "markup" })
        {
            Assert.True(defs.TryGetProperty(def, out _), $"schema missing $defs.{def}");
        }
        JsonElement pageProps = defs.GetProperty("page").GetProperty("properties");
        foreach (string field in new[] { "name", "title", "markup", "styleSheet", "extraClasses", "pageWxss", "behavior", "component", "csharpTemplates", "runtime", "data" })
        {
            Assert.True(pageProps.TryGetProperty(field, out _), $"schema page missing '{field}'");
        }
        Assert.Equal("^[a-z][a-z0-9-]*$", pageProps.GetProperty("name").GetProperty("pattern").GetString());
        string[] pageRequired = defs.GetProperty("page").GetProperty("required").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Contains("name", pageRequired);
        Assert.Contains("markup", pageRequired);

        JsonElement componentProps = defs.GetProperty("component").GetProperty("properties");
        foreach (string field in new[] { "tag", "markup", "component", "styleSheet", "pageWxss", "csharpTemplates" })
        {
            Assert.True(componentProps.TryGetProperty(field, out _), $"schema component missing '{field}'");
        }
        JsonElement csharpProps = defs.GetProperty("csharp").GetProperty("properties");
        foreach (string field in new[] { "sources", "output", "usings" })
        {
            Assert.True(csharpProps.TryGetProperty(field, out _), $"schema csharp missing '{field}'");
        }
        Assert.True(defs.GetProperty("markup").GetProperty("properties").TryGetProperty("imports", out _));
        JsonElement windowProps = defs.GetProperty("window").GetProperty("properties");
        foreach (string field in new[] { "navigationBarTitleText", "navigationBarBackgroundColor", "navigationBarTextStyle", "backgroundColor", "backgroundTextStyle" })
        {
            Assert.True(windowProps.TryGetProperty(field, out _), $"schema window missing '{field}'");
        }
        Assert.Equal("black", windowProps.GetProperty("navigationBarTextStyle").GetProperty("enum")[0].GetString());

        // Every key used by the shipped samples must be described by the schema.
        foreach (string sampleConfig in Directory.EnumerateFiles(Path.Combine(repoRoot, "samples"), "awa2wx.json", SearchOption.AllDirectories))
        {
            string context = Path.GetRelativePath(repoRoot, sampleConfig);
            using JsonDocument sample = JsonDocument.Parse(File.ReadAllText(sampleConfig));
            JsonElement obj = sample.RootElement;
            AssertPropertiesKnown(obj, properties, context, "name", "pages");
            if (obj.TryGetProperty("window", out JsonElement window))
            {
                AssertPropertiesKnown(window, defs.GetProperty("window").GetProperty("properties"), context + ".window");
            }
            if (obj.TryGetProperty("csharp", out JsonElement csharp))
            {
                AssertPropertiesKnown(csharp, defs.GetProperty("csharp").GetProperty("properties"), context + ".csharp");
            }
            if (obj.TryGetProperty("markup", out JsonElement markup))
            {
                AssertPropertiesKnown(markup, defs.GetProperty("markup").GetProperty("properties"), context + ".markup");
            }
            if (obj.TryGetProperty("pages", out JsonElement pages))
            {
                foreach (JsonElement page in pages.EnumerateArray())
                {
                    AssertPropertiesKnown(page, defs.GetProperty("page").GetProperty("properties"), context + ".pages[]", "name", "markup");
                }
            }
            if (obj.TryGetProperty("components", out JsonElement components))
            {
                foreach (JsonElement component in components.EnumerateArray())
                {
                    AssertPropertiesKnown(component, defs.GetProperty("component").GetProperty("properties"), context + ".components[]", "markup");
                }
            }
        }
    }

    [Fact]
    public void Load_reports_unknown_keys_with_paths_and_suggestions()
    {
        string dir = CreateProject("""
            {
              "$schema": "./schema/awa2wx.schema.json",
              "name": "dx-test",
              "appId": "touristappid",
              "nmae": "typo",
              "window": { "navigationBarTitleText": "Hi", "navigationBarTitleTxt": "typo" },
              "csharp": { "sources": ["logic.cs"], "sourcesx": [] },
              "markup": { "imports": [], "importz": [] },
              "pages": [
                { "name": "home", "markup": "home.awaui", "behavior": "home.js", "markupx": "typo", "behavour": "typo" }
              ],
              "components": [
                { "tag": "Badge", "markup": "Badge.awaui", "tage": "typo" }
              ]
            }
            """);

        Awa2WxProject project = Awa2WxProject.Load(dir);

        var warnings = project.Warnings.ToDictionary(w => w.Path, w => w.Message);
        Assert.Equal(7, warnings.Count);
        Assert.Contains("name", warnings["nmae"], StringComparison.Ordinal);
        Assert.Contains("Did you mean 'name'", warnings["nmae"]);
        Assert.Contains("navigationBarTitleText", warnings["window.navigationBarTitleTxt"]);
        Assert.Contains("Did you mean 'sources'", warnings["csharp.sourcesx"]);
        Assert.Contains("Did you mean 'imports'", warnings["markup.importz"]);
        Assert.Contains("Did you mean 'markup'", warnings["pages[0].markupx"]);
        Assert.Contains("Did you mean 'behavior'", warnings["pages[0].behavour"]);
        Assert.Contains("Did you mean 'tag'", warnings["components[0].tage"]);
        Assert.DoesNotContain("$schema", warnings.Keys);
        Assert.DoesNotContain(project.Warnings, w => w.Path == "name");
    }

    [Fact]
    public void Valid_config_with_schema_key_loads_and_builds_without_warnings()
    {
        string dir = CreateProject("""
            {
              "$schema": "./schema/awa2wx.schema.json",
              "name": "clean-demo",
              "appId": "touristappid",
              "preview": true,
              "window": {
                "navigationBarTitleText": "Clean",
                "navigationBarBackgroundColor": "#ffffff",
                "navigationBarTextStyle": "black",
                "backgroundColor": "#ffffff",
                "backgroundTextStyle": "light"
              },
              "markup": { "imports": [] },
              "assets": [],
              "pages": [
                { "name": "home", "title": "Home", "markup": "pages/Home.awaui", "behavior": "behavior/home.js" }
              ]
            }
            """,
            ("pages/Home.awaui", "<div class=\"page\"><text>@msg</text></div>"),
            ("behavior/home.js", "Page({ data: { msg: 'hi' } });"));

        Awa2WxProject loaded = Awa2WxProject.Load(dir, strict: true);
        Assert.Empty(loaded.Warnings);

        string outDir = Path.Combine(_tempDir, "clean-out");
        BuildResult result = Awa2WxCompiler.Build(dir, outDir, strict: true);
        Assert.Empty(result.ConfigWarnings);
        Assert.DoesNotContain("## Config warnings", File.ReadAllText(result.ReportPath));
    }

    [Fact]
    public void Build_exposes_warnings_and_strict_mode_rejects_them()
    {
        string dir = CreateProject("""
            {
              "name": "warn-demo",
              "extras": true,
              "pages": [
                { "name": "home", "markup": "pages/Home.awaui", "behavior": "behavior/home.js", "markupx": "pages/Home.awaui" }
              ]
            }
            """,
            ("pages/Home.awaui", "<div class=\"page\"><text>hi</text></div>"),
            ("behavior/home.js", "Page({ data: {} });"));

        string outDir = Path.Combine(_tempDir, "warn-out");
        BuildResult result = Awa2WxCompiler.Build(dir, outDir);
        var paths = result.ConfigWarnings.Select(w => w.Path).ToList();
        Assert.Contains("extras", paths);
        Assert.Contains("pages[0].markupx", paths);
        string report = File.ReadAllText(result.ReportPath);
        Assert.Contains("## Config warnings", report);
        Assert.Contains("pages[0].markupx", report);
        Assert.Contains("Did you mean 'markup'", report);

        var loadEx = Assert.Throws<CompileException>(() => Awa2WxProject.Load(dir, strict: true));
        Assert.Contains("strict mode", loadEx.Message);
        Assert.Contains("pages[0].markupx", loadEx.Message);
        Assert.Contains("extras", loadEx.Message);

        var buildEx = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(dir, Path.Combine(_tempDir, "warn-out-strict"), strict: true));
        Assert.Contains("pages[0].markupx", buildEx.Message);
        Assert.Contains("extras", buildEx.Message);
    }

    [Fact]
    public void Load_warns_when_csharp_sources_is_empty()
    {
        string dir = CreateProject("""
            {
              "name": "empty-csharp",
              "csharp": { "sources": [] },
              "pages": [
                { "name": "home", "markup": "pages/Home.awaui", "behavior": "behavior/home.js" }
              ]
            }
            """,
            ("pages/Home.awaui", "<div class=\"page\"><text>hi</text></div>"),
            ("behavior/home.js", "Page({ data: {} });"));

        Awa2WxProject project = Awa2WxProject.Load(dir);
        ConfigWarning warning = Assert.Single(project.Warnings);
        Assert.Equal("csharp.sources", warning.Path);
        Assert.Contains("empty", warning.Message);

        BuildResult result = Awa2WxCompiler.Build(dir, Path.Combine(_tempDir, "empty-csharp-out"));
        Assert.Contains(result.ConfigWarnings, w => w.Path == "csharp.sources");
        Assert.Contains("## Config warnings", File.ReadAllText(result.ReportPath));

        var ex = Assert.Throws<CompileException>(() => Awa2WxProject.Load(dir, strict: true));
        Assert.Contains("csharp.sources", ex.Message);
    }

    [Fact]
    public void Analyze_report_serializes_valid_json_with_expected_counts_and_summary()
    {
        string markup = """
            <div class="page main">
              <StatBadge Label="Hi" @onpick="OnPick" />
              @if (show)
              {
                <text class="title">@Title</text>
              }
              @foreach (var item in items)
              {
                <div class="row" @onclick="Select(item)">@Format(item)</div>
              }
              <text class="count">@(Count + 1)</text>
            </div>
            @code {
              int _count = 0;
            }
            """;
        MarkupAudit audit = ProjectAudit.AnalyzeMarkup(markup);
        Assert.Equal(5, audit.Elements);
        Assert.Equal(1, audit.IfCount);
        Assert.Equal(1, audit.ForEachCount);
        Assert.Equal(1, audit.CodeBlocks);
        Assert.Equal(1, audit.CSharpExpressions);
        Assert.Equal(1, audit.HelperCalls);
        Assert.Equal(new[] { "StatBadge" }, audit.CustomTags);
        Assert.Equal(new[] { "count", "main", "page", "row", "title" }, audit.ClassNames);

        MarkupAudit second = ProjectAudit.AnalyzeMarkup("<div class=\"page\"><text>Hello</text></div>");
        AuditReport report = ProjectAudit.CreateReport(new[]
        {
            ("Pages/Fixture.awaui", audit),
            ("Pages/Second.awaui", second),
        });
        string json = ProjectAudit.ToJson(report);
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        Assert.True(root.TryGetProperty("version", out _));
        JsonElement summary = root.GetProperty("summary");
        Assert.Equal(2, summary.GetProperty("files").GetInt32());
        Assert.Equal(7, summary.GetProperty("elements").GetInt32());
        Assert.Equal(1, summary.GetProperty("ifs").GetInt32());
        Assert.Equal(1, summary.GetProperty("foreaches").GetInt32());
        Assert.Equal(0, summary.GetProperty("fors").GetInt32());
        Assert.Equal(2, summary.GetProperty("events").GetInt32());
        Assert.Equal(1, summary.GetProperty("codeBlocks").GetInt32());
        Assert.Equal(1, summary.GetProperty("csharpExpressions").GetInt32());
        Assert.Equal(1, summary.GetProperty("helperCalls").GetInt32());
        Assert.Equal(1, summary.GetProperty("eventsByType").GetProperty("@onclick").GetInt32());
        Assert.Equal(1, summary.GetProperty("eventsByType").GetProperty("@onpick").GetInt32());
        Assert.Equal("StatBadge", Assert.Single(summary.GetProperty("customTags").EnumerateArray()).GetString());

        JsonElement files = root.GetProperty("files");
        Assert.Equal(2, files.GetArrayLength());
        JsonElement first = files[0];
        Assert.Equal("Pages/Fixture.awaui", first.GetProperty("path").GetString());
        Assert.Equal(5, first.GetProperty("elements").GetInt32());
        Assert.Equal(1, first.GetProperty("ifs").GetInt32());
        Assert.Equal(1, first.GetProperty("foreaches").GetInt32());
        Assert.Equal(2, first.GetProperty("events").GetInt32());
        Assert.Equal(1, first.GetProperty("eventsByType").GetProperty("@onclick").GetInt32());
        Assert.Equal(1, first.GetProperty("codeBlocks").GetInt32());
        Assert.Equal(1, first.GetProperty("csharpExpressions").GetInt32());
        Assert.Equal(1, first.GetProperty("helperCalls").GetInt32());
        Assert.Equal(2, first.GetProperty("tags").GetProperty("div").GetInt32());
        Assert.Equal(1, first.GetProperty("tags").GetProperty("StatBadge").GetInt32());
        Assert.Equal("StatBadge", Assert.Single(first.GetProperty("customTags").EnumerateArray()).GetString());
        Assert.Equal(new[] { "count", "main", "page", "row", "title" },
            first.GetProperty("classNames").EnumerateArray().Select(e => e.GetString()!).ToArray());
        Assert.Contains(first.GetProperty("migrationEstimate").GetString(), new[] { "low", "medium", "high" });
        Assert.True(first.GetProperty("migrationNotes").GetArrayLength() > 0);
        Assert.Equal(audit.Lines, first.GetProperty("lines").GetInt32());
    }
}
