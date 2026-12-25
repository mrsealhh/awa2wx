using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class CanvasRuntimeTests : IDisposable
{
    private readonly string _tempDir;

    public CanvasRuntimeTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-canvas-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private string RunCanvasScript(string script)
    {
        File.WriteAllText(Path.Combine(_tempDir, "awa2wx-canvas.js"), TemplateAssets.Read("awa2wx-canvas.js"), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(_tempDir, "test.js"), script, new UTF8Encoding(false));
        var psi = new ProcessStartInfo("node", "test.js")
        {
            WorkingDirectory = _tempDir,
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
    public void Renders_bar_line_and_pie_payloads_and_supports_hit_testing()
    {
        const string script = """
            const assert = require('assert');
            const canvas = require('./awa2wx-canvas.js');
            function ctxRecorder() {
              const calls = [];
              const ctx = { calls, fillStyle: '', strokeStyle: '', lineWidth: 1, font: '', textAlign: 'left', textBaseline: 'alphabetic' };
              ['clearRect','beginPath','moveTo','lineTo','stroke','arc','closePath','fill','fillRect','fillText','save','restore'].forEach(name => {
                ctx[name] = function () { calls.push([name].concat(Array.from(arguments))); };
              });
              ctx.measureText = t => ({ width: String(t).length * 6 });
              return ctx;
            }

            // bar: grouped, 3 categories x 2 series = 6 bars
            const barPayload = {
              kind: 'bar',
              categories: ['一月', '二月', '三月'],
              series: [
                { name: '订单', color: '#d97706', values: [10, 25, 18] },
                { name: '退款', color: '#0f766e', values: [3, 5, 2] }
              ]
            };
            let ctx = ctxRecorder();
            const barStats = canvas.render(ctx, barPayload, 360, 240);
            assert.strictEqual(barStats.kind, 'bar');
            assert.strictEqual(barStats.bars, 6);
            assert.strictEqual(barStats.empty, false);
            assert.ok(ctx.calls.some(c => c[0] === 'fillRect'), 'bars drawn via fillRect');
            const layout = canvas.computeLayout(canvas.normalize(barPayload), 360, 240);
            assert.ok(layout.plot.w > 200 && layout.plot.h > 120);
            // hit test at the middle of the first plot's leftmost area by scanning: find a fillRect in the plot
            const firstBarCall = ctx.calls.find(c => c[0] === 'fillRect' && c[4] > 3);
            assert.ok(firstBarCall, 'has a real bar rect');
            const hit = canvas.hitTest(barPayload, firstBarCall[1] + firstBarCall[3] / 2, firstBarCall[2] + firstBarCall[4] / 2, 360, 240);
            assert.ok(hit, 'bar hit test');
            assert.strictEqual(hit.kind, 'bar');
            assert.ok(hit.label && hit.seriesName);
            assert.ok(canvas.tooltipText(hit).includes(':'));
            // tooltip draws a filled box
            const tip = ctxRecorder();
            canvas.drawTooltip(tip, canvas.tooltipText(hit), 30, 30, 360, 240);
            assert.ok(tip.calls.some(c => c[0] === 'fillRect') && tip.calls.some(c => c[0] === 'fillText'));

            // stacked bar still yields 6 bars
            const stacked = Object.assign({}, barPayload, { stacked: true });
            const stackedStats = canvas.render(ctxRecorder(), stacked, 360, 240);
            assert.strictEqual(stackedStats.bars, 6);

            // line: 2 series x 3 points
            const linePayload = {
              kind: 'line',
              categories: ['W1', 'W2', 'W3'],
              series: [
                { name: 'A', values: [1, 4, 2] },
                { name: 'B', values: [3, 2, 5] }
              ]
            };
            const lineCtx = ctxRecorder();
            const lineStats = canvas.render(lineCtx, linePayload, 320, 200);
            assert.strictEqual(lineStats.lines, 2);
            assert.strictEqual(lineStats.points, 6);
            const ptCalls = lineCtx.calls.filter(c => c[0] === 'arc' && Math.abs(c[3] - 2.5) < 0.01);
            assert.strictEqual(ptCalls.length, 6);
            // hit test at a recorded point
            const p0 = ptCalls[0];
            // determine series 0 index 0 point position: hitTest scans points and returns nearest within 24px
            const lineHit = canvas.hitTest(linePayload, p0[1], p0[2], 320, 200);
            assert.ok(lineHit && lineHit.kind === 'line', 'line point hit test');
            assert.ok(canvas.tooltipText(lineHit).length > 0);

            // pie + donut
            const piePayload = { kind: 'pie', labels: ['A', 'B', 'C'], values: [50, 30, 20] };
            const pieCtx = ctxRecorder();
            const pieStats = canvas.render(pieCtx, piePayload, 320, 240);
            assert.strictEqual(pieStats.slices, 3);
            assert.strictEqual(pieStats.total, 100);
            assert.ok(pieCtx.calls.filter(c => c[0] === 'arc').length >= 3);
            // center of first slice: angle mid of slice 0 (from -PI/2 to -PI/2 + PI)
            const norm = canvas.normalize(piePayload);
            const pLayout = canvas.computeLayout(norm, 320, 240);
            const cy = pLayout.plot.y + pLayout.plot.h / 2;
            const radius = Math.max(8, Math.min(pLayout.plot.w, pLayout.plot.h) * 0.42);
            const pieHit = canvas.hitTest(piePayload, 160 + radius * 0.6 * Math.cos(-Math.PI / 2 + Math.PI / 3), cy + radius * 0.6 * Math.sin(-Math.PI / 2 + Math.PI / 3), 320, 240);
            assert.ok(pieHit && pieHit.label === 'A', 'pie hit test first slice');
            const donutStats = canvas.render(ctxRecorder(), Object.assign({}, piePayload, { kind: 'donut' }), 320, 240);
            assert.strictEqual(donutStats.slices, 3);

            // empty / invalid payloads are safe no-ops with empty flag
            const empty = canvas.render(ctxRecorder(), { kind: 'bar', categories: [], series: [] }, 300, 180);
            assert.strictEqual(empty.empty, true);
            assert.strictEqual(empty.bars, 0);
            const emptyPie = canvas.render(ctxRecorder(), { kind: 'pie', values: [0, 0] }, 300, 180);
            assert.strictEqual(emptyPie.empty, true);
            const noCtx = canvas.render(null, barPayload, 300, 180);
            assert.strictEqual(noCtx.kind, 'bar');
            assert.strictEqual(noCtx.width, 300);
            assert.ok(!canvas.render(ctxRecorder(), { kind: 'unknown', categories: ['a'], series: [{ name: 's', values: [1] }] }, 300, 180).empty);
            console.log('ok');
            """;
        Assert.Equal("ok", RunCanvasScript(script));
    }
}
