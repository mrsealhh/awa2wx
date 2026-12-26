using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class V014IconEventTests : IDisposable
{
    private readonly string _tempDir;

    public V014IconEventTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-v014-events-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private string WriteProject(Dictionary<string, string> files)
    {
        string project = Path.Combine(_tempDir, "proj-" + Guid.NewGuid().ToString("N"));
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

    private static readonly string[] AddedIcons =
    {
        "arrow-down-right",
        "arrow-up-right",
        "edit",
        "more",
        "sort",
        "trash",
    };

    [Fact]
    public void Added_icons_emit_wxss_masks_wxml_and_preview_markup()
    {
        foreach (string icon in AddedIcons)
        {
            Assert.Contains(icon, IconLibrary.Names);
        }

        var markup = new StringBuilder();
        markup.AppendLine("<div class=\"root\">");
        foreach (string icon in AddedIcons)
        {
            markup.Append("  <AppIcon Name=\"").Append(icon).AppendLine("\" />");
        }
        markup.AppendLine("</div>");

        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "icon-coverage",
                  "preview": true,
                  "pages": [
                    { "name": "icons", "title": "Icons", "markup": "pages/Icons.awaui", "behavior": "behavior/icons.js" }
                  ]
                }
                """,
            ["pages/Icons.awaui"] = markup.ToString(),
            ["behavior/icons.js"] = "Page({ data: {} });",
        });
        BuildResult result = Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out-icons"));

        string appWxss = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "app.wxss"));
        string wxml = ReadFile(result, "pages", "icons", "icons.wxml");
        string templates = File.ReadAllText(Path.Combine(result.PreviewDirectory!, "templates.js"));
        string previewCss = File.ReadAllText(Path.Combine(result.PreviewDirectory!, "preview.css"));

        foreach (string icon in AddedIcons)
        {
            Assert.Contains($"<view class=\"app-icon ai ai-{icon}\"></view>", wxml);
            Assert.Contains($"ai-{icon}", templates);
            Assert.Contains($".ai-{icon} ", appWxss);
            Assert.Contains($".ai-{icon} ", previewCss);

            Match rule = Regex.Match(appWxss, @".ai-" + Regex.Escape(icon) + @" \{ -webkit-mask-image: url\(""data:image/svg\+xml;base64,([^""]+)""\)");
            Assert.True(rule.Success, $"Missing CSS mask rule for icon '{icon}'.");
            string svg = Encoding.UTF8.GetString(Convert.FromBase64String(rule.Groups[1].Value));
            Assert.Contains("viewBox=\"0 0 24 24\"", svg);
            Assert.True(svg.Contains("<path", StringComparison.Ordinal) || svg.Contains("<circle", StringComparison.Ordinal) || svg.Contains("<rect", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Unknown_static_icon_name_fails_with_available_icons()
    {
        var stats = new CompileStats();
        var warnings = new List<string>();
        var ex = Assert.Throws<CompileException>(() =>
            new WxmlEmitter(stats, warnings).Emit(AwauiParser.Parse("""<div><AppIcon Name="does-not-exist" /></div>""")));
        Assert.Contains("Unknown AppIcon Name 'does-not-exist'", ex.Message);
        Assert.Contains("Available icons:", ex.Message);
        Assert.Contains("arrow-up-right", ex.Message);
    }

    [Fact]
    public void Dblclick_in_js_behavior_page_requires_two_taps_and_isolates_targets()
    {
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "js-dblclick",
                  "preview": false,
                  "pages": [
                    { "name": "page", "title": "Page", "markup": "pages/Page.awaui", "behavior": "behavior/page.js" }
                  ]
                }
                """,
            ["pages/Page.awaui"] = """
                <div class="root">
                  <div class="direct" @ondblclick="Handler">handler</div>
                  <div class="other" @ondblclick="Other">other</div>
                  @foreach (var s in samples)
                  {
                    <div @key="s.id" class="row" @ondblclick="Select(s.id)">@s.name</div>
                  }
                </div>
                """,
            ["behavior/page.js"] = """
                Page({
                  data: {
                    samples: [{ id: 'a', name: 'A' }, { id: 'b', name: 'B' }],
                    calls: [],
                    other: 0
                  },
                  Handler: function (e) {
                    this.setData({ calls: this.data.calls.concat(['Handler:' + (e && e.type) + ':' + (e && e.currentTarget && e.currentTarget.dataset && e.currentTarget.dataset.dblclick)]) });
                  },
                  Other: function () {
                    this.setData({ other: this.data.other + 1 });
                  },
                  Select: function (id) {
                    this.setData({ calls: this.data.calls.concat(['Select:' + id]) });
                  },
                  __event: function (e) {
                    var ds = e.currentTarget.dataset;
                    if (ds.evt === 'Select') this.Select(ds.arg0);
                    else if (ds.evt === 'Handler') this.Handler(e);
                  }
                });
                """,
        });
        BuildResult result = Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out-js-dblclick"));
        string wxml = ReadFile(result, "pages", "page", "page.wxml");
        Assert.Contains("bindtap=\"__awa2wx_dblclick\" data-dblclick=\"Handler\"", wxml);
        Assert.Contains("data-dblclick=\"__event\"", wxml);
        Assert.Contains("data-evt=\"Select\"", wxml);
        Assert.DoesNotContain("@ondblclick", wxml);

        const string script = """
            const assert = require('assert');
            const fs = require('fs');
            const path = require('path');
            const wxml = fs.readFileSync(path.join('miniprogram', 'pages', 'page', 'page.wxml'), 'utf8');
            assert(wxml.includes('bindtap="__awa2wx_dblclick" data-dblclick="Handler"'));
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve('miniprogram', 'pages', 'page', 'page.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            const tap = (dataset) => page.__awa2wx_dblclick({
              type: 'tap',
              currentTarget: { id: dataset.dblclickId || '', dataset },
              target: { id: dataset.dblclickId || '', dataset },
              detail: {}
            });
            const direct = { dblclick: 'Handler', dblclickId: 'dc1' };
            const other = { dblclick: 'Other', dblclickId: 'dc2' };
            const selectA = { dblclick: '__event', dblclickId: 'dc3', evt: 'Select', arg0: 'a' };
            const selectB = { dblclick: '__event', dblclickId: 'dc3', evt: 'Select', arg0: 'b' };
            (async () => {
              // Single tap never invokes the handler.
              tap(direct);
              assert.deepStrictEqual(page.data.calls, []);
              // Different handler/target must not combine into a double tap.
              tap(other);
              assert.strictEqual(page.data.other, 0);
              tap(direct);
              assert.deepStrictEqual(page.data.calls, []);
              // Second tap on the same handler within the window invokes once with a dblclick event.
              tap(direct);
              assert.deepStrictEqual(page.data.calls, ['Handler:dblclick:Handler']);
              assert.strictEqual(page.data.other, 0);
              // A tap whose pending window expired starts over instead of pairing with the next tap.
              await new Promise(resolve => setTimeout(resolve, 380));
              tap(direct);
              assert.strictEqual(page.data.calls.length, 1);
              await new Promise(resolve => setTimeout(resolve, 380));
              tap(direct);
              assert.strictEqual(page.data.calls.length, 1);
              // Parameterized targets use data-evt/arg dataset dispatch; different args do not cross-trigger.
              tap(selectA);
              assert.strictEqual(page.data.calls.length, 1);
              tap(selectB);
              assert.strictEqual(page.data.calls.length, 1);
              tap(selectB);
              assert.deepStrictEqual(page.data.calls, ['Handler:dblclick:Handler', 'Select:b']);
              console.log('ok');
            })().catch(err => { console.error(err); process.exit(1); });
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Dblclick_on_csharp_template_page_supports_method_group_and_plain_handlers()
    {
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "cs-dblclick",
                  "preview": false,
                  "pages": [
                    { "name": "page", "title": "Page", "markup": "pages/Page.awaui" }
                  ]
                }
                """,
            ["pages/Page.awaui"] = """
                @namespace Demo.IconsEvents
                <div class="root">
                  <div class="chart" @ondblclick="Store.TrendResetZoom">chart</div>
                  <div class="plain" @ondblclick="Bump">plain</div>
                  <text class="zoom">@Zoom</text>
                  <text class="count">@HitCount</text>
                </div>
                @code {
                    public sealed class StoreModel
                    {
                        public int Zoom { get; set; } = 5;
                        public void TrendResetZoom() { Zoom = 0; }
                    }
                    public StoreModel Store { get; } = new StoreModel();
                    [State] int _hits;
                    public int HitCount => _hits;
                    public int Zoom => Store.Zoom;
                    void Bump() { _hits = _hits + 7; }
                }
                """,
        });
        BuildResult result = Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out-cs-dblclick"));
        string wxml = ReadFile(result, "pages", "page", "page.wxml");
        Assert.Matches(@"class=""chart""[^>]*bindtap=""__awa2wx_dblclick""[^>]*data-dblclick=""__evt_\d+""", wxml);
        Assert.Matches(@"class=""plain""[^>]*bindtap=""__awa2wx_dblclick""[^>]*data-dblclick=""Bump""", wxml);
        Assert.DoesNotContain("@ondblclick", wxml);

        const string script = """
            const assert = require('assert');
            const fs = require('fs');
            const path = require('path');
            const wxml = fs.readFileSync(path.join('miniprogram', 'pages', 'page', 'page.wxml'), 'utf8');
            function datasetFor(cls) {
              const tag = new RegExp('<view class="' + cls + '"[^>]*>').exec(wxml);
              assert(tag, 'missing element for ' + cls + ' in:\n' + wxml);
              const ds = {};
              for (const m of tag[0].matchAll(/data-([a-z0-9-]+)="([^"]*)"/g)) {
                const key = m[1].replace(/-([a-z])/g, (_, c) => c.toUpperCase());
                ds[key] = m[2];
              }
              return ds;
            }
            function tap(dataset) {
              return page.__awa2wx_dblclick({
                type: 'tap',
                currentTarget: { id: dataset.dblclickId || '', dataset },
                target: { id: dataset.dblclickId || '', dataset },
                detail: {}
              });
            }
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve('miniprogram', 'pages', 'page', 'page.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            assert.strictEqual(page.data.Zoom, 5);
            assert.strictEqual(page.data.HitCount, 0);
            const chart = datasetFor('chart');
            const plain = datasetFor('plain');
            tap(chart);
            assert.strictEqual(page.data.Zoom, 5, 'single tap must not reset zoom');
            tap(plain);
            assert.strictEqual(page.data.HitCount, 0, 'different handler must not complete chart double tap');
            tap(chart);
            assert.strictEqual(page.data.Zoom, 5, 'chart tap after plain tap starts a fresh pending pair');
            tap(chart);
            assert.strictEqual(page.data.Zoom, 0, 'double tap on Store.TrendResetZoom method group resets zoom');
            assert.strictEqual(page.data.HitCount, 0);
            tap(plain);
            assert.strictEqual(page.data.HitCount, 0);
            tap(plain);
            assert.strictEqual(page.data.HitCount, 7, 'double tap on plain C# handler runs once');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Wheel_event_is_rejected_with_actionable_diagnostic()
    {
        var stats = new CompileStats();
        var warnings = new List<string>();
        var ex = Assert.Throws<CompileException>(() =>
            new WxmlEmitter(stats, warnings).Emit(AwauiParser.Parse("""<div class="chart" @onwheel="OnTrendWheel">chart</div>""")));
        Assert.Contains("Unsupported event '@onwheel'", ex.Message);
        Assert.Contains("WXML has no wheel event", ex.Message);
        Assert.Contains("Replace @onwheel", ex.Message);
        Assert.Contains("Supported events:", ex.Message);
        Assert.Contains("@ondblclick", ex.Message);
        Assert.Contains("@onclick", ex.Message);

        // Existing click events stay unchanged, and @ondblclick is accepted alongside them.
        var ok = new WxmlEmitter(new CompileStats(), new List<string>()).Emit(AwauiParser.Parse(
            """<div @onclick="Open" @ondblclick="Handler">x</div>"""));
        Assert.Contains("bindtap=\"Open\"", ok);
        Assert.Contains("bindtap=\"__awa2wx_dblclick\" data-dblclick=\"Handler\"", ok);

        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "wheel-reject",
                  "preview": false,
                  "pages": [
                    { "name": "page", "title": "Page", "markup": "pages/Page.awaui" }
                  ]
                }
                """,
            ["pages/Page.awaui"] = """
                @namespace Demo.IconsEvents
                <div class="chart" @onwheel="OnTrendWheel">chart</div>
                @code {
                    void OnTrendWheel() { }
                }
                """,
        });
        var buildEx = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out-wheel")));
        Assert.Contains("@onwheel", buildEx.Message);
        Assert.Contains("WXML has no wheel event", buildEx.Message);
    }
}
