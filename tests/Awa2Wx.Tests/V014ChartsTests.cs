using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class V014ChartsTests : IDisposable
{
    private readonly string _tempDir;

    public V014ChartsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-v014-charts-" + Guid.NewGuid().ToString("N"));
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

    private string WriteProject(string markup, string configJson)
    {
        string project = Path.Combine(_tempDir, "proj");
        if (Directory.Exists(project)) Directory.Delete(project, recursive: true);
        Directory.CreateDirectory(Path.Combine(project, "pages"));
        Directory.CreateDirectory(Path.Combine(project, "logic"));
        File.WriteAllText(Path.Combine(project, "pages", "Charts.awaui"), markup, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(project, "awa2wx.json"), configJson, new UTF8Encoding(false));
        return project;
    }

    private const string ChartsPageMarkup = """
        @namespace Demo.Pages
        <div class="root">
          <PieChart Slices="@BuildPieSlices()" Width="520" Height="320" InnerRadiusRatio="0.58f" ShowSliceLabels="false" ShowLegend="true" UsePortalTooltip="true" Padding="@(new ChartPadding(10f))" @ontap="OnChartTap" />
          <LineChart Series="@BuildLineSeries()" XLabels="@Labels" Width="620" Height="320" Smooth="false" ShowGridLines="true" ShowCrosshair="true" UsePortalTooltip="true" />
          <BarChart Series="@BuildBarSeries()" Categories="@Labels" Width="620" Height="320" ShowGridLines="true" ShowValueLabels="false" UsePortalTooltip="true" CornerRadius="3f" />
          <LineChart Series="@BuildTrendSeries()" XLabels="@TrendLabels" Width="1040" Height="356" Smooth="false" ShowGridLines="true" ShowCrosshair="true" UsePortalTooltip="true" ShowLegend="false" MaxRenderPoints="1600" />
          <text class="status">@Status</text>
        </div>
        @code {
            static readonly Color[] Palette = new Color[]
            {
                Color.FromRgb(217, 119, 6),
                Color.FromRgb(15, 118, 110),
                Color.FromRgb(37, 99, 235)
            };

            public IReadOnlyList<string> Labels => new List<string> { "A", "B", "C" };
            public IReadOnlyList<string> TrendLabels => new List<string> { "T1", "T2", "T3", "T4" };

            IReadOnlyList<PieSlice> BuildPieSlices()
            {
                var positives = new List<PieSlice>();
                var rows = new List<double> { 60, 30, 10 };
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] > 0) positives.Add(new PieSlice("S" + i, rows[i], Palette[i % Palette.Length]));
                }
                var sorted = new List<PieSlice>(positives);
                sorted.Sort((a, b) => b.Value.CompareTo(a.Value));
                return sorted;
            }

            IReadOnlyList<ChartSeries> BuildBarSeries()
            {
                var series = new List<ChartSeries>(2);
                for (int c = 0; c < 2; c++)
                {
                    var values = new List<double> { 10 + c, 20 + c, 5 + c };
                    series.Add(new ChartSeries(c == 0 ? "Orders" : "Refunds", values, Palette[c % Palette.Length]) { ShowMarkers = false });
                }
                return series;
            }

            IReadOnlyList<ChartSeries> BuildLineSeries()
            {
                var values = new List<double> { 1, 3, 2 };
                var series = new List<ChartSeries>();
                series.Add(new ChartSeries("Trend", values, Palette[2])
                {
                    StrokeWidth = 2.4f,
                    ShowArea = true,
                    AreaOpacity = 0.16f,
                    ShowMarkers = true,
                    MarkerRadius = 3.2f
                });
                return series;
            }

            IReadOnlyList<ChartSeries> BuildTrendSeries()
            {
                var list = new List<ChartSeries>();
                list.Add(new ChartSeries("T", new List<double> { 2, 4, 6, 8 }, Palette[0])
                {
                    StrokeWidth = 2.3f,
                    ShowMarkers = true,
                    MarkerRadius = 3f,
                    ShowArea = true,
                    AreaOpacity = 0.14f
                });
                return list.ToArray().ToList();
            }

            public string Status { get; private set; } = "idle";

            void OnChartTap() { Status = "chart-tap"; }
        }
        """;

    private const string ChartsPageConfig = """
        {
          "name": "v014-charts",
          "preview": true,
          "pages": [
            { "name": "charts", "title": "Charts", "markup": "pages/Charts.awaui" }
          ]
        }
        """;

    [Fact]
    public void Compiles_awaui_chart_tags_with_model_builders_and_renders_payloads()
    {
        string project = WriteProject(ChartsPageMarkup, ChartsPageConfig);
        BuildResult result = Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out"));

        PageBuildResult page = Assert.Single(result.Pages);
        Assert.Equal(4, page.Stats.Charts);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "charts", "charts.wxml"));
        string pageJson = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "charts", "charts.json"));
        Assert.Equal(4, Regex.Matches(wxml, "<awa-chart\\b").Count);
        Assert.Contains("\"awa-chart\": \"../../components/awa-chart/awa-chart\"", pageJson);
        Assert.DoesNotContain("PieChart", pageJson);
        Assert.DoesNotContain("LineChart", pageJson);
        Assert.DoesNotContain("BarChart", pageJson);
        Assert.DoesNotContain("@ontap", wxml);
        Assert.DoesNotContain("@(", wxml);

        Assert.Contains("kind=\"donut\"", wxml);
        Assert.Contains("height=\"{{320}}\"", wxml);
        Assert.Contains("slices=\"{{__tpl_", wxml);
        Assert.Contains("inner-radius-ratio=\"{{0.58}}\"", wxml);
        Assert.Contains("show-slice-labels=\"{{false}}\"", wxml);
        Assert.Contains("padding=\"{{__tpl_", wxml);
        Assert.Contains("use-portal-tooltip=\"{{true}}\"", wxml);
        Assert.Contains("bind:tap=\"OnChartTap\"", wxml);
        Assert.Contains("kind=\"line\"", wxml);
        Assert.Contains("series=\"{{__tpl_", wxml);
        Assert.Contains("x-labels=\"{{Labels}}\"", wxml);
        Assert.Contains("categories=\"{{Labels}}\"", wxml);
        Assert.Contains("smooth=\"{{false}}\"", wxml);
        Assert.Contains("show-grid-lines=\"{{true}}\"", wxml);
        Assert.Contains("show-crosshair=\"{{true}}\"", wxml);
        Assert.Contains("max-render-points=\"{{1600}}\"", wxml);
        Assert.Contains("corner-radius=\"{{3}}\"", wxml);
        Assert.Contains("show-value-labels=\"{{false}}\"", wxml);
        Assert.Contains("show-legend=\"{{false}}\"", wxml);
        Assert.Contains("style=\"display:block;width:100%;\"", wxml);
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "components", "awa-chart", "awa-chart.js")));
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "runtime", "awa2wx-canvas.js")));

        const string script = """
            const assert = require('assert');
            const fs = require('fs');
            const path = require('path');
            const root = 'miniprogram';
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve(root, 'pages', 'charts', 'charts.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});

            const wxml = fs.readFileSync(path.join(root, 'pages', 'charts', 'charts.wxml'), 'utf8');
            const pieKey = wxml.match(/slices="\{\{([^}]+)\}\}"/)[1];
            const paddingKey = wxml.match(/padding="\{\{([^}]+)\}\}"/)[1];
            const seriesKeys = Array.from(wxml.matchAll(/series="\{\{([^}]+)\}\}"/g)).map(m => m[1]);
            assert.strictEqual(seriesKeys.length, 3);
            const xLabelsKeys = Array.from(wxml.matchAll(/x-labels="\{\{([^}]+)\}\}"/g)).map(m => m[1]);
            assert.strictEqual(xLabelsKeys.length, 2);
            const xLabelsKey = xLabelsKeys[0];
            const trendLabelsKey = xLabelsKeys[1];
            const categoriesKey = wxml.match(/categories="\{\{([^}]+)\}\}"/)[1];

            const slices = page.data[pieKey];
            assert.ok(Array.isArray(slices) && slices.length === 3, 'pie slices serialized');
            assert.deepStrictEqual(slices.map(s => s.Label), ['S0', 'S1', 'S2']);
            assert.deepStrictEqual(slices.map(s => s.Value), [60, 30, 10]);
            assert.deepStrictEqual(slices.map(s => s.Color), ['#d97706', '#0f766e', '#2563eb']);
            const padding = page.data[paddingKey];
            assert.deepStrictEqual(padding, { Left: 10, Top: 10, Right: 10, Bottom: 10 });

            const barSeries = page.data[seriesKeys[1]];
            assert.ok(Array.isArray(barSeries) && barSeries.length === 2, 'bar multi-series serialized');
            assert.deepStrictEqual(barSeries.map(s => s.Name), ['Orders', 'Refunds']);
            assert.deepStrictEqual(barSeries.map(s => s.Color), ['#d97706', '#0f766e']);
            assert.ok(barSeries.every(s => s.Points.length === 3 && s.Points[1].Y === (s === barSeries[0] ? 20 : 21)));
            assert.strictEqual(barSeries[0].ShowMarkers, false);

            const lineSeries = page.data[seriesKeys[0]];
            assert.strictEqual(lineSeries.length, 1);
            assert.strictEqual(lineSeries[0].Name, 'Trend');
            assert.strictEqual(lineSeries[0].Color, '#2563eb');
            assert.strictEqual(lineSeries[0].Points.length, 3);
            assert.strictEqual(lineSeries[0].ShowArea, true);
            assert.strictEqual(lineSeries[0].StrokeWidth, 2.4);

            const trendSeries = page.data[seriesKeys[2]];
            assert.strictEqual(trendSeries.length, 1);
            assert.strictEqual(trendSeries[0].Points.length, 4);
            assert.deepStrictEqual(page.data[xLabelsKey], ['A', 'B', 'C']);
            assert.deepStrictEqual(page.data[trendLabelsKey], ['T1', 'T2', 'T3', 'T4']);
            assert.deepStrictEqual(page.data[categoriesKey], ['A', 'B', 'C']);

            page.OnChartTap({});
            assert.strictEqual(page.data.Status, 'chart-tap');

            const canvas = require(path.resolve(root, 'runtime', 'awa2wx-canvas.js'));
            function recorder() {
              const calls = [];
              const ctx = { calls, fillStyle: '', strokeStyle: '', lineWidth: 1, font: '', textAlign: 'left', textBaseline: 'alphabetic' };
              ['clearRect', 'beginPath', 'moveTo', 'lineTo', 'stroke', 'arc', 'arcTo', 'closePath', 'fill', 'fillRect', 'fillText', 'setTransform', 'scale'].forEach(name => {
                ctx[name] = function () {
                  calls.push({ name, args: Array.from(arguments), fill: ctx.fillStyle, stroke: ctx.strokeStyle });
                };
              });
              ctx.measureText = t => ({ width: String(t).length * 6 });
              return ctx;
            }

            // Pie/donut: slices, colors, inner radius ratio, padding and hit-testing.
            const piePayload = {
              kind: 'donut',
              slices,
              innerRadiusRatio: 0.58,
              showLegend: true,
              padding
            };
            const pieNorm = canvas.normalize(piePayload);
            assert.deepStrictEqual(pieNorm.categories, ['S0', 'S1', 'S2']);
            assert.deepStrictEqual(pieNorm.sliceColors, ['#d97706', '#0f766e', '#2563eb']);
            assert.strictEqual(pieNorm.innerRadiusRatio, 0.58);
            assert.strictEqual(pieNorm.padding.left, 10);
            const pieCtx = recorder();
            const pieStats = canvas.render(pieCtx, piePayload, 360, 320);
            assert.strictEqual(pieStats.slices, 3);
            assert.strictEqual(pieStats.total, 100);
            const pieFills = pieCtx.calls.filter(c => c.name === 'fill').map(c => c.fill);
            assert.ok(pieFills.includes('#d97706') && pieFills.includes('#0f766e') && pieFills.includes('#2563eb'));
            const pieTexts = pieCtx.calls.filter(c => c.name === 'fillText').map(c => String(c.args[0]));
            assert.ok(pieTexts.includes('S0') && pieTexts.includes('S1') && pieTexts.includes('S2'), 'pie legend labels drawn');
            const layout = canvas.computeLayout(pieNorm, 360, 320);
            assert.strictEqual(layout.legend.entries.length, 3);
            assert.deepStrictEqual(layout.legend.entries.map(e => e.color), ['#d97706', '#0f766e', '#2563eb']);
            const cy = layout.plot.y + layout.plot.h / 2;
            const radius = Math.max(8, Math.min(layout.plot.w, layout.plot.h) * 0.42);
            assert.ok(canvas.hitTest(piePayload, 180 + radius * 0.75 * Math.cos(-Math.PI / 2 + Math.PI * 0.3), cy + radius * 0.75 * Math.sin(-Math.PI / 2 + Math.PI * 0.3), 360, 320), 'donut outer ring hit');
            assert.strictEqual(canvas.hitTest(piePayload, 180, cy, 360, 320), null, 'donut center hole not hit');

            // Bar: two series, colors, corner radius and value labels disabled.
            const barPayload = { kind: 'bar', series: barSeries, categories: page.data[categoriesKey], cornerRadius: 3, showLegend: true };
            const barCtx = recorder();
            const barStats = canvas.render(barCtx, barPayload, 360, 320);
            assert.strictEqual(barStats.bars, 6);
            assert.ok(barCtx.calls.some(c => c.name === 'fill' && c.fill === '#d97706'));
            assert.ok(barCtx.calls.some(c => c.name === 'fill' && c.fill === '#0f766e'));
            const barNorm = canvas.normalize(barPayload);
            const barLayout = canvas.computeLayout(barNorm, 360, 320);
            assert.strictEqual(barLayout.legend.entries.length, 2);
            assert.deepStrictEqual(barLayout.legend.entries.map(e => e.label), ['Orders', 'Refunds']);
            assert.deepStrictEqual(barLayout.legend.entries.map(e => e.color), ['#d97706', '#0f766e']);
            assert.ok(barLayout.plot.w > 200 && barLayout.plot.h > 150);
            const barTexts = barCtx.calls.filter(c => c.name === 'fillText').map(c => String(c.args[0]));
            assert.ok(barTexts.includes('Orders') && barTexts.includes('Refunds'), 'bar legend labels drawn');
            // Recompute geometry via hit scan through the chart's exported layout helpers is private; hit test a known bar center.
            const range = { min: 0, max: 22 };
            const hit = canvas.hitTest(barPayload, 40 + 28, 320 - 24 - 5, 360, 320);
            assert.ok(hit && hit.kind === 'bar' && hit.seriesName === 'Orders', 'bar hit test');
            assert.ok(canvas.tooltipText(hit).includes('Orders'));

            // Line: Points normalized to values, labels from xLabels, multi/trend series render.
            const linePayload = { kind: 'line', series: lineSeries, xLabels: page.data[xLabelsKey], showGridLines: true };
            const lineCtx = recorder();
            const lineStats = canvas.render(lineCtx, linePayload, 360, 320);
            assert.strictEqual(lineStats.lines, 1);
            assert.strictEqual(lineStats.points, 3);
            assert.ok(lineCtx.calls.some(c => c.name === 'stroke' && c.stroke === '#2563eb'));
            const trendPayload = { kind: 'line', series: trendSeries, xLabels: page.data[trendLabelsKey], showLegend: false, showCrosshair: true, maxRenderPoints: 1600 };
            const trendStats = canvas.render(recorder(), trendPayload, 360, 356);
            assert.strictEqual(trendStats.lines, 1);
            assert.strictEqual(trendStats.points, 4);
            const noGridCtx = recorder();
            canvas.render(noGridCtx, Object.assign({}, linePayload, { showGridLines: false }), 360, 320);
            assert.strictEqual(noGridCtx.calls.filter(c => c.name === 'stroke').length, 1, 'only line stroke, no grid strokes');

            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Awaui_chart_tags_support_simple_paths_and_pie_without_inner_radius()
    {
        const string markup = """
            <div class="root">
              <text>@Title</text>
              <PieChart Slices="Slices" Height="200" ShowLegend="false" />
              <LineChart Series="Series" XLabels="Labels" Height="220" />
              <BarChart Series="Series" Categories="Labels" CornerRadius="0" ShowValueLabels="true" />
            </div>
            """;
        string project = WriteProject(markup, """
            {
              "name": "v014-chart-js",
              "pages": [ { "name": "charts", "markup": "pages/Charts.awaui", "behavior": "pages/charts.behavior.js" } ]
            }
            """);
        File.WriteAllText(Path.Combine(project, "pages", "charts.behavior.js"), """
            Page({
              data: {
                Title: 'Charts',
                Slices: [{ Label: 'A', Value: 2, Color: '#d97706' }, { Label: 'B', Value: 1, Color: '#0f766e' }],
                Series: [{ Name: 'S', Color: '#2563eb', Points: [{ X: 0, Y: 1 }, { X: 1, Y: 2 }] }],
                Labels: ['X', 'Y']
              }
            });
            """, new UTF8Encoding(false));
        BuildResult result = Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out-js"));
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "charts", "charts.wxml"));
        Assert.Contains("kind=\"pie\"", wxml);
        Assert.Contains("slices=\"{{Slices}}\"", wxml);
        Assert.Contains("height=\"{{200}}\"", wxml);
        Assert.Contains("show-legend=\"{{false}}\"", wxml);
        Assert.DoesNotContain("inner-radius-ratio", wxml);
        Assert.Contains("kind=\"line\"", wxml);
        Assert.Contains("series=\"{{Series}}\"", wxml);
        Assert.Contains("x-labels=\"{{Labels}}\"", wxml);
        Assert.Contains("height=\"{{220}}\"", wxml);
        Assert.Contains("categories=\"{{Labels}}\"", wxml);
        Assert.Contains("corner-radius=\"{{0}}\"", wxml);
        Assert.Contains("show-value-labels=\"{{true}}\"", wxml);
        Assert.Equal(3, Assert.Single(result.Pages).Stats.Charts);
    }

    [Fact]
    public void Rejects_invalid_awaui_chart_tags_and_attributes_with_clear_errors()
    {
        static string Emit(string markup)
        {
            var stats = new CompileStats();
            return new WxmlEmitter(stats, new List<string>()).Emit(AwauiParser.Parse(markup));
        }

        var missingSlices = Assert.Throws<CompileException>(() => Emit("<PieChart Height=\"200\" />"));
        Assert.Contains("requires a Slices attribute", missingSlices.Message);
        Assert.Contains("line 1", missingSlices.Message);

        var missingSeries = Assert.Throws<CompileException>(() => Emit("<LineChart Height=\"200\" />"));
        Assert.Contains("requires a Series attribute", missingSeries.Message);

        var missingCategories = Assert.Throws<CompileException>(() => Emit("<BarChart Series=\"S\" />"));
        Assert.Contains("requires a Categories attribute", missingCategories.Message);

        var unknownAttr = Assert.Throws<CompileException>(() => Emit("<PieChart Slices=\"S\" Foo=\"1\" />"));
        Assert.Contains("Unsupported PieChart attribute 'Foo'", unknownAttr.Message);
        Assert.Contains("line 1", unknownAttr.Message);

        var wrongEvent = Assert.Throws<CompileException>(() => Emit("<PieChart Slices=\"S\" @onclick=\"Tap\" />"));
        Assert.Contains("Unsupported PieChart attribute '@onclick'", wrongEvent.Message);

        var argsEvent = Assert.Throws<CompileException>(() => Emit("<LineChart Series=\"S\" @ontap=\"Tap(1)\" />"));
        Assert.Contains("method name only", argsEvent.Message);

        var children = Assert.Throws<CompileException>(() => Emit("<BarChart Series=\"S\" Categories=\"C\"><div>hi</div></BarChart>"));
        Assert.Contains("cannot have children", children.Message);

        var badBool = Assert.Throws<CompileException>(() => Emit("<LineChart Series=\"S\" Smooth=\"yes\" />"));
        Assert.Contains("Smooth must be true, false or an @expression", badBool.Message);

        var badHeight = Assert.Throws<CompileException>(() => Emit("<BarChart Series=\"S\" Categories=\"C\" Height=\"-5\" />"));
        Assert.Contains("Height must not be negative", badHeight.Message);

        var badRatio = Assert.Throws<CompileException>(() => Emit("<PieChart Slices=\"S\" InnerRadiusRatio=\"abc\" />"));
        Assert.Contains("InnerRadiusRatio must be a number", badRatio.Message);

        var badBinding = Assert.Throws<CompileException>(() => Emit("<PieChart Slices=\"Build(1)\" />"));
        Assert.Contains("WXML-safe data path", badBinding.Message);

        var unknownTag = Assert.Throws<CompileException>(() => Emit("<RadarChart Series=\"S\" />"));
        Assert.Contains("Unsupported AwAUI chart tag <RadarChart>", unknownTag.Message);
        Assert.Contains("Supported chart tags: Chart, PieChart, LineChart, BarChart", unknownTag.Message);

        var donutTag = Assert.Throws<CompileException>(() => Emit("<DonutChart Slices=\"S\" />"));
        Assert.Contains("Unsupported AwAUI chart tag <DonutChart>", donutTag.Message);
        Assert.Contains("Use <PieChart InnerRadiusRatio", donutTag.Message);

        // Existing plain <Chart> emission is unchanged.
        const string plain = "<Chart Data=\"ChartData\" Height=\"240\" Kind=\"bar\" ShowLegend=\"true\" @ontap=\"OnTap\" />";
        Assert.Equal(
            "<awa-chart chart-data=\"{{ChartData}}\" height=\"{{240}}\" kind=\"bar\" show-legend=\"{{true}}\" bind:tap=\"OnTap\" style=\"display:block;width:100%;\"></awa-chart>",
            Emit(plain).Trim());
    }

    [Fact]
    public void Compiles_chart_tags_inside_statement_blocks_if_branches_and_loop_locals()
    {
        const string markup = """
            @namespace Demo.Pages
            <div>
              @{ var pv = Data; }
              @if (pv.HasData)
              {
                <PieChart Slices="@BuildPieSlices(pv)" Width="520" Height="320" InnerRadiusRatio="0.58f" ShowSliceLabels="false" ShowLegend="true" UsePortalTooltip="true" Padding="@(new ChartPadding(10f))" />
                <LineChart Series="@BuildLineSeries(pv)" XLabels="@ChartCategories(pv)" Width="620" Height="320" Smooth="false" ShowGridLines="true" ShowCrosshair="true" UsePortalTooltip="true" />
                <BarChart Series="@BuildBarSeries(pv)" Categories="@ChartCategories(pv)" Width="620" Height="320" ShowGridLines="true" ShowValueLabels="false" UsePortalTooltip="true" CornerRadius="3f" />
              }
              @{ var tr = TrendData; }
              @if (tr.HasData)
              {
                <LineChart Series="@BuildTrendSeries(tr)" XLabels="@tr.AxisLabels" Width="1040" Height="356" Smooth="false" ShowGridLines="true" ShowCrosshair="true" UsePortalTooltip="true" ShowLegend="false" MaxRenderPoints="1600" />
              }
            </div>
            @code {
                public sealed class Pivot
                {
                    public bool HasData { get; set; } = true;
                    public IReadOnlyList<string> RowKeys { get; set; } = new List<string> { "A", "B" };
                    public IReadOnlyList<double> RowTotals { get; set; } = new List<double> { 7, 3 };
                }
                public sealed class Trend
                {
                    public bool HasData { get; set; } = true;
                    public IReadOnlyList<string> AxisLabels { get; set; } = new List<string> { "T1", "T2", "T3" };
                    public IReadOnlyList<double> Values { get; set; } = new List<double> { 1, 2, 3 };
                }
                public Pivot Data { get; } = new Pivot();
                public Trend TrendData { get; } = new Trend();
                static readonly Color[] Palette = new Color[] { Color.FromRgb(217, 119, 6), Color.FromRgb(15, 118, 110) };
                IReadOnlyList<PieSlice> BuildPieSlices(Pivot pv)
                {
                    var list = new List<PieSlice>();
                    for (int i = 0; i < pv.RowKeys.Count; i++) list.Add(new PieSlice(pv.RowKeys[i], pv.RowTotals[i], Palette[i % Palette.Length]));
                    return list;
                }
                IReadOnlyList<string> ChartCategories(Pivot pv) => pv.RowKeys;
                IReadOnlyList<ChartSeries> BuildBarSeries(Pivot pv)
                {
                    var list = new List<ChartSeries>();
                    list.Add(new ChartSeries("Orders", pv.RowTotals, Palette[0]) { ShowMarkers = false });
                    return list;
                }
                IReadOnlyList<ChartSeries> BuildLineSeries(Pivot pv)
                {
                    var list = new List<ChartSeries>();
                    list.Add(new ChartSeries("Line", pv.RowTotals, Palette[1]) { StrokeWidth = 2.4f, ShowArea = true, AreaOpacity = 0.16f });
                    return list;
                }
                IReadOnlyList<ChartSeries> BuildTrendSeries(Trend tr)
                {
                    var list = new List<ChartSeries>();
                    list.Add(new ChartSeries("Trend", tr.Values, Palette[0]) { StrokeWidth = 2.3f, ShowMarkers = true, MarkerRadius = 3f });
                    return list;
                }
            }
            """;
        string project = WriteProject(markup, ChartsPageConfig);
        BuildResult result = Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out-locals"));
        PageBuildResult page = Assert.Single(result.Pages);
        Assert.Equal(4, page.Stats.Charts);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "charts", "charts.wxml"));
        Assert.Equal(4, Regex.Matches(wxml, "<awa-chart\\b").Count);
        Assert.Contains("kind=\"donut\"", wxml);
        Assert.Contains("inner-radius-ratio=\"{{0.58}}\"", wxml);
        Assert.Contains("show-legend=\"{{false}}\"", wxml);
        Assert.DoesNotContain("@(", wxml);

        const string script = """
            const assert = require('assert');
            const fs = require('fs');
            const path = require('path');
            const root = 'miniprogram';
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve(root, 'pages', 'charts', 'charts.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            const wxml = fs.readFileSync(path.join(root, 'pages', 'charts', 'charts.wxml'), 'utf8');
            const keys = Array.from(wxml.matchAll(/(?:slices|series|categories|x-labels)="\{\{([^}]+)\}\}"/g)).map(m => m[1]);
            assert.ok(keys.length >= 7, 'chart bindings present');
            const sliceKey = wxml.match(/slices="\{\{([^}]+)\}\}"/)[1];
            const slices = page.data[sliceKey];
            assert.ok(Array.isArray(slices) && slices.length === 2, 'local pv pie slices resolved');
            assert.deepStrictEqual(slices.map(s => s.Label), ['A', 'B']);
            const seriesKeys = Array.from(wxml.matchAll(/series="\{\{([^}]+)\}\}"/g)).map(m => m[1]);
            // First series key is line, second is bar, third is trend.
            assert.strictEqual(page.data[seriesKeys[0]][0].Name, 'Line');
            assert.strictEqual(page.data[seriesKeys[1]][0].Name, 'Orders');
            assert.strictEqual(page.data[seriesKeys[2]][0].Points.length, 3, 'tr values resolved');
            const trendLabelsKey = Array.from(wxml.matchAll(/x-labels="\{\{([^}]+)\}\}"/g)).map(m => m[1])[1];
            assert.deepStrictEqual(page.data[trendLabelsKey], ['T1', 'T2', 'T3']);
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Reports_line_mapped_errors_for_unresolved_expressions_and_unknown_chart_tag()
    {
        const string unresolvedMarkup = """
            @namespace Demo.Pages
            <div>
              <PieChart Slices="@BuildMissing()" Height="200" />
            </div>
            @code {
            }
            """;
        string project = WriteProject(unresolvedMarkup, ChartsPageConfig);
        var unresolved = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out-unresolved")));
        Assert.Contains("Charts.awaui", unresolved.Message);
        Assert.Contains("BuildMissing", unresolved.Message);

        const string unknownMarkup = """
            @namespace Demo.Pages
            <div>
              <RadarChart Series="@Series" />
            </div>
            @code {
                public object Series => new object();
            }
            """;
        string project2 = WriteProject(unknownMarkup, ChartsPageConfig);
        var unknown = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project2, Path.Combine(_tempDir, "out-unknown")));
        Assert.Contains("pages/Charts.awaui:3", unknown.Message.Replace('\\', '/'));
        Assert.Contains("Unsupported AwAUI chart tag <RadarChart>", unknown.Message);
    }
}
