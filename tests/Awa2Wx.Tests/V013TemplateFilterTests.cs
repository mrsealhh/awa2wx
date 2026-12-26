using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class V013TemplateFilterTests : IDisposable
{
    private readonly string _tempDir;

    public V013TemplateFilterTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-v013-filter-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private string WriteProject(Dictionary<string, string> files)
    {
        string project = Path.Combine(_tempDir, "proj");
        if (Directory.Exists(project)) Directory.Delete(project, recursive: true);
        Directory.CreateDirectory(project);
        foreach (var pair in files)
        {
            string path = Path.Combine(project, pair.Key.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, pair.Value, new UTF8Encoding(false));
        }
        return project;
    }

    private static string ReadFile(BuildResult result, params string[] parts)
    {
        string path = Path.Combine(result.MiniProgramDirectory, Path.Combine(parts));
        return File.ReadAllText(path);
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
    public void Lowers_shorthand_method_calls_with_nested_quotes_in_attributes()
    {
        const string markup = """
            @namespace Demo.Templates
            <div class="root">
              <div class="@PickerClass("col")" @onclick="Toggle">col</div>
              <div class='@PickerClass("col")' id="@(Picker == "col" ? "a" : "b")">quoted</div>
              <text class="state">@Picker</text>
            </div>
            @code {
                [State] string _picker = "";
                string PickerClass(string id) => _picker == id ? "picker-btn filter-picker open" : "picker-btn filter-picker";
                void Toggle() { _picker = _picker == "col" ? "" : "col"; }
            }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "shorthand-quotes",
                  "preview": false,
                  "pages": [ { "name": "counter", "markup": "pages/Counter.awaui" } ]
                }
                """,
            ["pages/Counter.awaui"] = markup,
        });
        string outDir = Path.Combine(_tempDir, "out-shorthand");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = ReadFile(result, "pages", "counter", "counter.wxml");
        Assert.Matches(@"class=""\{\{__tpl_\d+\}\}"" bindtap=""Toggle""", wxml);
        Assert.Matches(@"id=""\{\{__tpl_\d+\}\}""", wxml);
        Assert.DoesNotContain("PickerClass", wxml);

        const string script = """
            const assert = require('assert');
            const fs = require('fs');
            const path = require('path');
            const root = 'miniprogram';
            const wxml = fs.readFileSync(path.join(root, 'pages', 'counter', 'counter.wxml'), 'utf8');
            const classes = [...wxml.matchAll(/class="\{\{([^}]+)\}\}"/g)].map(m => m[1]);
            assert(classes.length >= 2, 'expected two computed class expressions in:\n' + wxml);
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve(root, 'pages', 'counter', 'counter.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            for (const key of classes) {
              assert.strictEqual(page.data[key], 'picker-btn filter-picker');
            }
            page.Toggle();
            assert.strictEqual(page.data.Picker, 'col');
            for (const key of classes) {
              assert.strictEqual(page.data[key], 'picker-btn filter-picker open');
            }
            const modeKey = /id="\{\{([^}]+)\}\}"/.exec(wxml)[1];
            assert.strictEqual(page.data[modeKey], 'a');
            page.Toggle();
            assert.strictEqual(page.data.Picker, '');
            assert.strictEqual(page.data[modeKey], 'b');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Wraps_forbidden_simple_view_paths_in_getters()
    {
        const string markup = """
            @namespace Demo.Templates
            @using AwAUI.UI
            <div class="root">
              <input class="filter-input" value="@Store.DraftValue.Value" />
              <text class="paren">@(Store.DraftValue.Value)</text>
              <text class="caption">@LensText.Caption</text>
              <text class="inv">@Invariant</text>
              @if (Store.Enabled)
              {
                <text class="enabled">on</text>
              }
              @foreach (var row in Rows())
              {
                <text class="row">@Store.DraftValue.Value</text>
              }
              <div class="change" @onclick="Change">change</div>
            </div>
            @code {
                public sealed class DraftState
                {
                    public State<string> DraftValue { get; set; } = new State<string>("initial");
                    public bool Enabled => true;
                }
                public sealed class TextModel
                {
                    public string Caption => "cap";
                }
                public DraftState Store { get; set; } = new DraftState();
                public TextModel LensText { get; } = new TextModel();
                public bool Invariant => true;
                List<string> Rows() => new List<string> { "r" };
                void Change() { Store.DraftValue.Value = "changed"; }
            }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "forbidden-simple-paths",
                  "preview": false,
                  "pages": [ { "name": "counter", "markup": "pages/Counter.awaui" } ]
                }
                """,
            ["pages/Counter.awaui"] = markup,
        });
        string outDir = Path.Combine(_tempDir, "out-forbidden");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = ReadFile(result, "pages", "counter", "counter.wxml");
        string csharpJs = ReadFile(result, "generated", "csharp.js");
        Assert.DoesNotContain("Store.", wxml);
        Assert.DoesNotContain("LensText.", wxml);
        Assert.DoesNotContain("Invariant", wxml);
        Assert.Matches(@"value=""\{\{__tpl_\d+\}\}""", wxml);
        Assert.Matches(@"class=""paren"">\{\{__tpl_\d+\}\}", wxml);
        Assert.Matches(@"class=""caption"">\{\{__tpl_\d+\}\}", wxml);
        Assert.Matches(@"class=""inv"">\{\{__tpl_\d+\}\}", wxml);
        Assert.Matches(@"wx:if=""\{\{__tpl_cond_\d+\}\}""", wxml);
        Assert.Matches(@"class=""row"">\{\{row\.__tpl_\d+\}\}", wxml);
        Assert.Contains("Store.DraftValue.Value", csharpJs);
        Assert.Contains("LensText.Caption", csharpJs);

        const string script = """
            const assert = require('assert');
            const fs = require('fs');
            const path = require('path');
            const root = 'miniprogram';
            const wxml = fs.readFileSync(path.join(root, 'pages', 'counter', 'counter.wxml'), 'utf8');
            function keyFor(re) {
              const m = re.exec(wxml);
              assert(m, 'missing ' + re + ' in:\n' + wxml);
              return m[1];
            }
            const valueKey = keyFor(/value="\{\{([^}]+)\}\}"/);
            const parenKey = keyFor(/class="paren">\{\{([^}]+)\}\}/);
            const captionKey = keyFor(/class="caption">\{\{([^}]+)\}\}/);
            const invKey = keyFor(/class="inv">\{\{([^}]+)\}\}/);
            const condKey = keyFor(/wx:if="\{\{([^}]+)\}\}"/);
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve(root, 'pages', 'counter', 'counter.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            assert.strictEqual(page.data[valueKey], 'initial');
            assert.strictEqual(page.data[parenKey], 'initial');
            assert.strictEqual(page.data[captionKey], 'cap');
            assert.strictEqual(page.data[invKey], true);
            assert.strictEqual(page.data[condKey], true);
            const rows = page.data.__loop_0;
            assert(Array.isArray(rows), '__loop_0 should be an array');
            assert.strictEqual(rows.length, 1);
            const rowKey = Object.keys(rows[0]).find(k => k.startsWith('__tpl_'));
            assert(rowKey, 'row wrapper should expose a computed getter');
            assert.strictEqual(rows[0][rowKey], 'initial');
            page.Change();
            assert.strictEqual(page.data[valueKey], 'changed');
            assert.strictEqual(page.data[parenKey], 'changed');
            assert.strictEqual(page.data.__loop_0[0][rowKey], 'changed');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Raw_templates_still_reject_forbidden_store_tokens()
    {
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "raw-forbidden",
                  "preview": false,
                  "pages": [ { "name": "home", "markup": "pages/Home.awaui", "behavior": "pages/Home.js" } ]
                }
                """,
            ["pages/Home.awaui"] = """
                <div>
                  <text>@(Store.DraftValue.Value)</text>
                </div>
                """,
            ["pages/Home.js"] = "Page({});",
        });
        var ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out-raw")));
        Assert.Contains("Unsupported C# construct 'Store.'", ex.Message);
        Assert.Contains("interpolation at line 2", ex.Message);
    }
}
