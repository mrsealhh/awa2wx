using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class MarkupCodeBuildTests : IDisposable
{
    private readonly string _tempDir;

    public MarkupCodeBuildTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-markup-code-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private string WriteProject(string markup, string? configJson = null)
    {
        string project = Path.Combine(_tempDir, "proj");
        Directory.CreateDirectory(Path.Combine(project, "pages"));
        File.WriteAllText(Path.Combine(project, "awa2wx.json"), configJson ?? """
            {
              "name": "markup-code",
              "preview": true,
              "pages": [
                { "name": "counter", "title": "Counter", "markup": "pages/Counter.awaui" }
              ]
            }
            """, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(project, "pages", "Counter.awaui"), markup, new UTF8Encoding(false));
        return project;
    }

    private static string RunNode(string workingDir, string script)
    {
        string scriptPath = Path.Combine(workingDir, "verify.js");
        File.WriteAllText(scriptPath, script, new UTF8Encoding(false));
        var psi = new ProcessStartInfo("node", "verify.js")
        {
            WorkingDirectory = workingDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using Process? process = Process.Start(psi);
        string stdout = process!.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit(20000);
        Assert.True(process.ExitCode == 0, $"Node failed ({process.ExitCode}):\n{stdout}\n{stderr}");
        return stdout.Trim();
    }

    [Fact]
    public void Builds_page_from_markup_code_with_state_properties_nested_types_and_lifecycle()
    {
        const string markup = """
            @namespace Demo.Pages
            <div class="@RootClass">
              <text class="label">@Label</text>
              <div class="btn" @onclick="Add">+1</div>
              <div class="btn" @onclick="Reset">Reset</div>
              @if (ShowNote)
              {
                <text class="note">@Note</text>
              }
            </div>

            @code {
                sealed record Tag(string Name);
                enum UiMode { Idle, Busy }

                [State] int _count;

                public string RootClass => Mode == UiMode.Busy ? "root busy" : "root";
                public string Label => $"Count: {Count}";
                public string Note => Count >= 2 ? "clicked" : "";
                public bool ShowNote => Count >= 2;
                UiMode Mode => Count > 10 ? UiMode.Busy : UiMode.Idle;
                public string TagText => new Tag(Count % 2 == 0 ? "even" : "odd").Name;

                protected override void OnMount()
                {
                    base.OnMount();
                    Count = 1;
                }

                void Add() => Count++;
                void Reset() { Count = 0; }
            }
            """;
        string project = WriteProject(markup);
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);

        Assert.NotNull(result.CSharp);
        Assert.Contains("Demo.Pages.Counter", result.CSharp!.TypeNames);
        string csharpJs = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "generated", "csharp.js"));
        Assert.Contains("class Counter", csharpJs);
        Assert.Contains("Counter_Tag", csharpJs);
        Assert.Contains("Counter_UiMode", csharpJs);
        Assert.DoesNotContain("super.OnMount", csharpJs);
        Assert.DoesNotContain("extends AwAUI", csharpJs);
        string pageJs = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "counter", "counter.js"));
        Assert.Contains("Demo.Pages.Counter", pageJs);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "counter", "counter.wxml"));
        Assert.Contains("bindtap=\"Add\"", wxml);
        Assert.Contains("wx:if=\"{{ShowNote}}\"", wxml);

        const string script = """
            const assert = require('assert');
            const path = require('path');
            const root = path.resolve(process.argv[2] || 'miniprogram');
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.join(root, 'pages', 'counter', 'counter.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            assert.strictEqual(page.data.Count, 1, 'OnMount ran and set Count=1');
            assert.strictEqual(page.data.Label, 'Count: 1');
            assert.strictEqual(page.data.TagText, 'odd');
            assert.strictEqual(page.data.ShowNote, false);
            page.Add();
            assert.strictEqual(page.data.Count, 2);
            assert.strictEqual(page.data.Label, 'Count: 2');
            assert.strictEqual(page.data.TagText, 'even');
            assert.strictEqual(page.data.ShowNote, true);
            // Resetting through the [State] wrapper setter updates the backing field.
            page.Reset();
            assert.strictEqual(page.data.Count, 0);
            assert.strictEqual(page.data.Label, 'Count: 0');
            assert.strictEqual(page.data.ShowNote, false);
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Reports_misspelled_code_errors_at_awaui_file_and_line()
    {
        const string markup = """
            @namespace Demo.Pages
            <div>@Label</div>

            @code {
                public string Label => MissingSymbol;
            }
            """;
        string project = WriteProject(markup);
        var ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Contains("pages/Counter.awaui(5,", ex.Message.Replace('\\', '/'));
        Assert.Contains("MissingSymbol", ex.Message);
    }

    [Fact]
    public void Rejects_code_page_configuring_js_behavior()
    {
        const string markup = """
            @namespace Demo.Pages
            <div>hi</div>
            @code {
                public string Label => "x";
            }
            """;
        string project = WriteProject(markup, """
            {
              "name": "conflict",
              "pages": [
                { "name": "counter", "markup": "pages/Counter.awaui", "behavior": "pages/behavior.js" }
              ]
            }
            """);
        File.WriteAllText(Path.Combine(project, "pages", "behavior.js"), "Page({});", new UTF8Encoding(false));
        var ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Contains("@code", ex.Message);
        Assert.Contains("behavior", ex.Message);
    }
}
