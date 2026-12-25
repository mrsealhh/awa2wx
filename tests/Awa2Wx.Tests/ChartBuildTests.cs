using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class ChartBuildTests : IDisposable
{
    private readonly string _tempDir;

    public ChartBuildTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-chart-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private static string RunNode(string workingDir, string script, params string[] args)
    {
        string scriptPath = Path.Combine(workingDir, "verify.js");
        File.WriteAllText(scriptPath, script, new UTF8Encoding(false));
        var psi = new ProcessStartInfo("node")
        {
            WorkingDirectory = workingDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("verify.js");
        foreach (string arg in args) psi.ArgumentList.Add(arg);
        using Process? process = Process.Start(psi);
        string stdout = process!.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit(20000);
        Assert.True(process.ExitCode == 0, $"Node failed ({process.ExitCode}):\n{stdout}\n{stderr}");
        return stdout.Trim();
    }

    private string WriteComponentProject(string markup, string? csharp = null, string? configJson = null)
    {
        string project = Path.Combine(_tempDir, "proj");
        if (Directory.Exists(project)) Directory.Delete(project, recursive: true);
        Directory.CreateDirectory(Path.Combine(project, "logic"));
        Directory.CreateDirectory(Path.Combine(project, "pages"));
        File.WriteAllText(Path.Combine(project, "pages", "Charts.awaui"), markup, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(project, "logic", "ChartPage.cs"), csharp ?? """
            using System.Collections.Generic;
            namespace Demo;
            public sealed class ChartPage
            {
                public sealed class SeriesView
                {
                    public string Name { get; set; } = "S";
                    public string Color { get; set; } = "#d97706";
                    public List<double> Values { get; set; } = new List<double> { 1, 2 };
                }
                public sealed class ChartPayload
                {
                    public string Kind { get; set; } = "bar";
                    public List<string> Categories { get; set; } = new List<string> { "A", "B" };
                    public List<SeriesView> Series { get; set; } = new List<SeriesView> { new SeriesView() };
                    public List<string> Labels { get; set; } = new List<string>();
                    public List<double> Values { get; set; } = new List<double>();
                    public bool ShowLegend { get; set; } = true;
                }
                public ChartPayload BarData { get; } = new ChartPayload();
                public ChartPayload LineData { get; } = new ChartPayload { Kind = "line" };
                public ChartPayload PieData { get; } = new ChartPayload
                {
                    Kind = "pie",
                    Labels = new List<string> { "A", "B" },
                    Values = new List<double> { 60, 40 }
                };
                public string Last { get; private set; } = "idle";
                public void OnTap() { Last = "tap"; }
            }
            """, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(project, "awa2wx.json"), configJson ?? """
            {
              "name": "chart-build",
              "preview": true,
              "csharp": { "sources": ["logic/ChartPage.cs"] },
              "pages": [
                { "name": "charts", "title": "Charts", "markup": "pages/Charts.awaui", "component": "Demo.ChartPage" }
              ]
            }
            """, new UTF8Encoding(false));
        return project;
    }

    [Fact]
    public void Builds_chart_component_emits_runtime_usingComponents_and_preview_assets()
    {
        const string markup = """
            <div class="root">
              <Chart Data="@BarData" Height="240" Kind="bar" @ontap="OnTap" />
              <Chart Data="LineData" Kind="line" />
              <Chart Data="@PieData" Height="180" Kind="pie" ShowLegend="false" />
            </div>
            """;
        string project = WriteComponentProject(markup);
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);

        PageBuildResult page = Assert.Single(result.Pages);
        Assert.Equal(3, page.Stats.Charts);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "charts", "charts.wxml"));
        Assert.Contains("<awa-chart chart-data=\"{{BarData}}\" height=\"{{240}}\" kind=\"bar\" show-legend=\"{{true}}\" bind:tap=\"OnTap\" style=\"display:block;width:100%;\"></awa-chart>", wxml);
        Assert.Contains("<awa-chart chart-data=\"{{LineData}}\" height=\"{{220}}\" kind=\"line\" show-legend=\"{{true}}\"", wxml);
        Assert.Contains("<awa-chart chart-data=\"{{PieData}}\" height=\"{{180}}\" kind=\"pie\" show-legend=\"{{false}}\"", wxml);
        Assert.DoesNotContain("@ontap", wxml);

        string pageJson = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "charts", "charts.json"));
        Assert.Contains("\"awa-chart\": \"../../components/awa-chart/awa-chart\"", pageJson);

        string chartDir = Path.Combine(result.MiniProgramDirectory, "components", "awa-chart");
        foreach (string file in new[] { "awa-chart.js", "awa-chart.wxml", "awa-chart.wxss", "awa-chart.json" })
        {
            Assert.True(File.Exists(Path.Combine(chartDir, file)), $"missing {file}");
        }
        string compJs = File.ReadAllText(Path.Combine(chartDir, "awa-chart.js"));
        Assert.Contains("Component({", compJs);
        Assert.Contains("require('../../runtime/awa2wx-canvas.js')", compJs);
        Assert.Contains("fields({ node: true, size: true", compJs);
        Assert.Contains("createSelectorQuery", compJs);
        string compWxml = File.ReadAllText(Path.Combine(chartDir, "awa-chart.wxml"));
        Assert.Contains("type=\"2d\"", compWxml);
        Assert.Contains("id=\"chart-canvas\"", compWxml);
        Assert.Contains("bind:tap=\"onTap\"", compWxml);
        string compJson = File.ReadAllText(Path.Combine(chartDir, "awa-chart.json"));
        Assert.Contains("\"component\": true", compJson);
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "runtime", "awa2wx-canvas.js")));
        Assert.Contains("Awa2WxCanvas", File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "runtime", "awa2wx-canvas.js")));

        // Preview carries the same renderer and shim handles <awa-chart>.
        Assert.NotNull(result.PreviewDirectory);
        string previewDir = result.PreviewDirectory!;
        string html = File.ReadAllText(Path.Combine(previewDir, "index.html"));
        Assert.Contains("awa2wx-canvas.js", html);
        Assert.True(File.Exists(Path.Combine(previewDir, "awa2wx-canvas.js")));
        Assert.Contains("awa-chart", File.ReadAllText(Path.Combine(previewDir, "wxml-shim.js")));
        Assert.Contains("awa-chart", File.ReadAllText(Path.Combine(previewDir, "templates.js")));
        Assert.Contains("Charts: 3", File.ReadAllText(result.ReportPath));
    }

    [Fact]
    public void Chart_works_inside_code_page_with_template_lowering()
    {
        const string markup = """
            @namespace Demo.Pages
            <div class="root">
              <Chart Data="@ChartData" Height="@ChartHeight" Kind="bar" @ontap="OnChartTap" />
              <Chart Data="@(ChartData)" Kind="line" ShowLegend="@LegendOn" />
              <Chart Data="@MakeData()" Height="160" Kind="pie" />
              <text class="status">@Status</text>
            </div>
            @code {
                public sealed class SeriesView { public string Name { get; set; } = "s"; public List<double> Values { get; set; } = new List<double> { 1, 2 }; }
                public sealed class Payload
                {
                    public string Kind { get; set; } = "bar";
                    public List<string> Categories { get; set; } = new List<string> { "A", "B" };
                    public List<SeriesView> Series { get; set; } = new List<SeriesView> { new SeriesView() };
                }
                public Payload ChartData { get; } = new Payload();
                public int ChartHeight => 260;
                public bool LegendOn => false;
                public string Status { get; private set; } = "idle";
                Payload MakeData() => new Payload { Kind = "bar" };
                void OnChartTap() { Status = "tapped"; }
            }
            """;
        string project = WriteComponentProject(markup, csharp: "", configJson: """
            {
              "name": "chart-code",
              "preview": true,
              "pages": [
                { "name": "charts", "title": "Charts", "markup": "pages/Charts.awaui" }
              ]
            }
            """);
        BuildResult result = Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out"));
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "charts", "charts.wxml"));
        Assert.Contains("chart-data=\"{{ChartData}}\"", wxml);
        Assert.Contains("height=\"{{ChartHeight}}\"", wxml);
        Assert.Contains("kind=\"bar\" show-legend=\"{{true}}\" bind:tap=\"OnChartTap\"", wxml);
        Assert.Contains("chart-data=\"{{ChartData}}\" height=\"{{220}}\" kind=\"line\" show-legend=\"{{LegendOn}}\"", wxml);
        Assert.Matches(@"chart-data=""\{\{__tpl_\d+\}\}"" height=""\{\{160\}\}"" kind=""pie""", wxml);
        Assert.Equal(3, Assert.Single(result.Pages).Stats.Charts);

        const string script = """
            const assert = require('assert');
            const path = require('path');
            const root = 'miniprogram';
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve(root, 'pages', 'charts', 'charts.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            assert.ok(Array.isArray(page.data.ChartData.Categories));
            const tplKey = Object.keys(page.data).find(k => k.startsWith('__tpl_'));
            assert.ok(tplKey, 'helper Data lowered to __tpl_N');
            assert.strictEqual(page.data[tplKey].Kind, 'bar');
            assert.strictEqual(page.data.ChartHeight, 260);
            assert.strictEqual(page.data.LegendOn, false);
            page.OnChartTap({});
            assert.strictEqual(page.data.Status, 'tapped');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Rejects_invalid_chart_markup_with_clear_line_errors()
    {
        static string Emit(string markup)
        {
            var stats = new CompileStats();
            return new WxmlEmitter(stats, new List<string>()).Emit(AwauiParser.Parse(markup));
        }

        var unknown = Assert.Throws<CompileException>(() => Emit("<Chart Data=\"ChartData\" Foo=\"1\" />"));
        Assert.Contains("Unsupported Chart attribute 'Foo'", unknown.Message);
        Assert.Contains("line 1", unknown.Message);

        var missing = Assert.Throws<CompileException>(() => Emit("<Chart Height=\"200\" />"));
        Assert.Contains("requires a Data attribute", missing.Message);
        Assert.Contains("line 1", missing.Message);

        var children = Assert.Throws<CompileException>(() => Emit("<Chart Data=\"ChartData\"><div>hi</div></Chart>"));
        Assert.Contains("cannot have children", children.Message);
        Assert.Contains("line 1", children.Message);

        var args = Assert.Throws<CompileException>(() => Emit("<Chart Data=\"ChartData\" @ontap=\"Tap(1)\" />"));
        Assert.Contains("method name only", args.Message);
        Assert.Contains("line 1", args.Message);

        var lambda = Assert.Throws<CompileException>(() => Emit("<Chart Data=\"ChartData\" @ontap=\"() => Tap()\" />"));
        Assert.Contains("method name only", lambda.Message);

        var wrongEvent = Assert.Throws<CompileException>(() => Emit("<Chart Data=\"ChartData\" @onclick=\"Tap\" />"));
        Assert.Contains("Unsupported Chart attribute '@onclick'", wrongEvent.Message);

        var badKind = Assert.Throws<CompileException>(() => Emit("<Chart Data=\"ChartData\" Kind=\"radar\" />"));
        Assert.Contains("Kind must be bar, line, pie or donut", badKind.Message);

        var badHeight = Assert.Throws<CompileException>(() => Emit("<Chart Data=\"ChartData\" Height=\"-5\" />"));
        Assert.Contains("Height must be a positive number", badHeight.Message);

        var badData = Assert.Throws<CompileException>(() => Emit("<Chart Data=\"a + b\" />"));
        Assert.Contains("Data must be a WXML-safe data path", badData.Message);

        var badLegend = Assert.Throws<CompileException>(() => Emit("<Chart Data=\"ChartData\" ShowLegend=\"yes\" />"));
        Assert.Contains("ShowLegend must be true, false or an @expression", badLegend.Message);

        // @code page rejects @ontap lambdas in template lowering (line is preserved).
        const string markup = """
            @namespace Demo.Pages
            <div>
              <Chart Data="@ChartData" @ontap="() => OnTap()" />
            </div>
            @code {
                public object ChartData => new object();
                void OnTap() { }
            }
            """;
        string project = WriteComponentProject(markup, csharp: "", configJson: """
            {
              "name": "chart-err",
              "pages": [ { "name": "charts", "markup": "pages/Charts.awaui" } ]
            }
            """);
        var codeErr = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Contains("pages/Charts.awaui:3", codeErr.Message.Replace('\\', '/'));
        Assert.Contains("method name only", codeErr.Message);
    }

    [Fact]
    public void Preview_shim_renders_chart_canvas_and_handles_tap_hit_testing()
    {
        const string markup = """
            <div class="root">
              <Chart Data="@BarData" Height="220" Kind="bar" @ontap="OnTap" />
            </div>
            """;
        string project = WriteComponentProject(markup);
        BuildResult result = Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out"));
        string previewDir = result.PreviewDirectory!;

        const string script = """
            const assert = require('assert');
            const path = require('path');
            const previewDir = process.argv[2];
            global.window = {};
            require(path.join(previewDir, 'templates.js'));
            const wxml = global.window.__WXML;
            const canvasLib = require(path.join(previewDir, 'awa2wx-canvas.js'));

            function FakeEl(tag) {
              this.tagName = tag.toUpperCase();
              this.nodeType = 1;
              this.childNodes = [];
              this.attributes = [];
              this._attrs = {};
              this.style = {};
              this.listeners = {};
              this.className = '';
              this.clientWidth = 320;
              this.clientHeight = 220;
              this._ctx = null;
            }
            FakeEl.prototype.setAttribute = function (name, value) {
              this._attrs[name] = String(value);
              if (!this.attributes.some(a => a.name === name)) this.attributes.push({ name: name, value: String(value) });
              else this.attributes.find(a => a.name === name).value = String(value);
            };
            FakeEl.prototype.getAttribute = function (name) { return Object.prototype.hasOwnProperty.call(this._attrs, name) ? this._attrs[name] : null; };
            FakeEl.prototype.hasAttribute = function (name) { return Object.prototype.hasOwnProperty.call(this._attrs, name); };
            FakeEl.prototype.appendChild = function (child) { this.childNodes.push(child); return child; };
            FakeEl.prototype.addEventListener = function (name, fn) { (this.listeners[name] = this.listeners[name] || []).push(fn); };
            FakeEl.prototype.getBoundingClientRect = function () { return { left: 0, top: 0, width: this.clientWidth, height: this.clientHeight }; };
            FakeEl.prototype.getContext = function (type) { return type === '2d' ? this._ctx : null; };
            function ctxRecorder(canvas) {
              const calls = [];
              const ctx = { calls, fillStyle: '', strokeStyle: '', lineWidth: 1, font: '', textAlign: 'left', textBaseline: 'alphabetic' };
              ['clearRect', 'beginPath', 'moveTo', 'lineTo', 'stroke', 'arc', 'closePath', 'fill', 'fillRect', 'fillText', 'setTransform', 'scale'].forEach(name => {
                ctx[name] = function () { calls.push([name].concat(Array.from(arguments))); };
              });
              ctx.measureText = t => ({ width: String(t).length * 6 });
              canvas._ctx = ctx;
              return ctx;
            }
            function createEl(tag) {
              const el = new FakeEl(tag);
              if (tag === 'canvas') ctxRecorder(el);
              return el;
            }
            function createText(value) { return { nodeType: 3, nodeValue: value }; }

            const templateRoot = new FakeEl('body');
            const stack = [templateRoot];
            const token = /<(\/?)([a-zA-Z0-9:-]+)([^>]*?)(\/?)>|([^<]+)/g;
            let m;
            while ((m = token.exec(wxml)) !== null) {
              if (m[5] !== undefined) {
                stack[stack.length - 1].childNodes.push(createText(m[5]));
                continue;
              }
              if (m[1] === '/') { stack.pop(); continue; }
              const el = new FakeEl(m[2]);
              const attrRe = /([^\s=]+)(?:="([^"]*)")?/g;
              let a;
              while ((a = attrRe.exec(m[3])) !== null) {
                if (a[1]) el.setAttribute(a[1], a[2] === undefined ? '' : a[2]);
              }
              stack[stack.length - 1].childNodes.push(el);
              if (m[4] !== '/') stack.push(el);
            }

            const rootEl = new FakeEl('div');
            Object.defineProperty(rootEl, 'innerHTML', { set() { rootEl.childNodes.length = 0; }, get() { return ''; } });

            global.window = {
              __WXML: wxml,
              devicePixelRatio: 1,
              requestAnimationFrame: fn => { fn(); return 1; },
              Awa2WxCanvas: canvasLib,
            };
            global.document = {
              activeElement: null,
              createElement: createEl,
              createTextNode: createText,
              getElementById: () => null,
            };
            global.DOMParser = function () {
              this.parseFromString = function () { return { body: templateRoot }; };
            };
            require(path.join(previewDir, 'wxml-shim.js'));

            let tapDetail = null;
            window.Page({
              data: {
                BarData: {
                  Kind: 'bar',
                  Categories: ['A', 'B'],
                  Series: [{ Name: 'S', Color: '#d97706', Values: [10, 20] }]
                }
              },
              OnTap(e) { tapDetail = e.detail; }
            });
            window.__AwauiPreview.start(wxml, rootEl, new URLSearchParams(''));
            assert.strictEqual(rootEl.childNodes.length, 1, 'preview rendered root view');
            const view = rootEl.childNodes[0];
            const host = view.childNodes.find(n => n.className === 'awa-chart');
            assert.ok(host, 'awa-chart host rendered');
            const canvas = host.childNodes.find(n => n.tagName === 'CANVAS');
            assert.ok(canvas, 'canvas element rendered');
            assert.strictEqual(canvas.width, 320);
            assert.strictEqual(canvas.height, 220);
            const ctx = canvas._ctx;
            const barCall = ctx.calls.find(c => c[0] === 'fillRect' && c[4] > 3);
            assert.ok(barCall, 'chart bars drawn in preview canvas');
            ctx.calls.length = 0;
            const click = canvas.listeners.click && canvas.listeners.click[0];
            assert.ok(click, 'canvas click handler wired');
            click({ clientX: barCall[1] + barCall[3] / 2, clientY: barCall[2] + barCall[4] / 2 });
            assert.ok(ctx.calls.some(c => c[0] === 'fillText' && String(c[1]).includes(':')), 'tooltip drawn after tap');
            assert.ok(tapDetail && tapDetail.hit, 'page @ontap handler invoked with hit detail');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script, previewDir));
    }
}
