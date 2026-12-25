// End-to-end regression for the chart-mini sample (C# component + <Chart> + awa-chart Canvas 2D).
//   node samples/chart-mini/verify.js [generated-miniprogram-dir]
'use strict';

const assert = require('assert');
const fs = require('fs');
const path = require('path');
const { spawnSync } = require('child_process');

const root = path.resolve(process.argv[2] || path.join(__dirname, 'dist', 'miniprogram'));
const read = rel => fs.readFileSync(path.join(root, rel), 'utf8');

// --- static checks: page WXML / JSON / emitted component ---
const wxml = read('pages/charts/charts.wxml');
const pageJson = JSON.parse(read('pages/charts/charts.json'));
const chartCount = (wxml.match(/<awa-chart\b/g) || []).length;
assert.strictEqual(chartCount, 3, 'three <Chart> tags lowered');
assert.ok(wxml.includes('<awa-chart chart-data="{{BarData}}" height="{{220}}" kind="bar" show-legend="{{true}}" bind:tap="OnTap" style="display:block;width:100%;"></awa-chart>'), 'bar chart attrs');
assert.ok(wxml.includes('<awa-chart chart-data="{{LineData}}" height="{{200}}" kind="line" show-legend="{{true}}"'), 'line chart attrs (bare Data path)');
assert.ok(wxml.includes('<awa-chart chart-data="{{PieData}}" height="{{220}}" kind="pie" show-legend="{{false}}"'), 'pie chart attrs');
assert.strictEqual(pageJson.usingComponents['awa-chart'], '../../components/awa-chart/awa-chart', 'page declares awa-chart component');

const componentWxml = read('components/awa-chart/awa-chart.wxml');
const componentWxss = read('components/awa-chart/awa-chart.wxss');
const componentJson = JSON.parse(read('components/awa-chart/awa-chart.json'));
assert.ok(componentWxml.includes('id="chart-canvas"') && componentWxml.includes('type="2d"') && componentWxml.includes('bind:tap="onTap"'), 'component canvas markup');
assert.ok(componentWxss.includes('.awa-chart-canvas') && componentWxss.includes('width: 100%'), 'component styling');
assert.strictEqual(componentJson.component, true, 'component json');

const appWxss = read('app.wxss');
const pageWxss = read('pages/charts/charts.wxss');
assert.ok(appWxss.includes('--amber: #d97706'), 'theme tokens extracted');
assert.ok(pageWxss.includes('.card-title') && pageWxss.includes('width: 100%;'), 'page styles + overrides');
assert.ok(!wxml.includes('@ontap') && !wxml.includes('@('), 'no directives survive');

// node syntax check on emitted component JS + canvas runtime
for (const rel of ['components/awa-chart/awa-chart.js', 'runtime/awa2wx-canvas.js']) {
  const res = spawnSync(process.execPath, ['--check', path.join(root, rel)], { encoding: 'utf8' });
  assert.strictEqual(res.status, 0, `node --check failed for ${rel}: ${res.stderr}`);
}

// --- execute generated C# page to get payloads ---
let config = null;
global.Page = cfg => { config = cfg; };
require(path.join(root, 'pages', 'charts', 'charts.js'));
assert.ok(config, 'Page() registered');
const page = Object.create(config);
page.data = JSON.parse(JSON.stringify(config.data || {}));
page.setData = function (patch) { Object.assign(this.data, patch); };
page.onLoad({});
assert.strictEqual(page.data.Summary, '3 张图表 · 共享 Canvas 2D 渲染器');
assert.strictEqual(page.data.BarData.Series.length, 2);
assert.strictEqual(page.data.LineData.Categories.length, 6);
assert.strictEqual(page.data.PieData.Values.length, 4);

// --- renderer sanity using the generated runtime copy ---
const canvasLib = require(path.join(root, 'runtime', 'awa2wx-canvas.js'));
function ctxRecorder() {
  const calls = [];
  const ctx = { calls, fillStyle: '', strokeStyle: '', lineWidth: 1, font: '', textAlign: 'left', textBaseline: 'alphabetic' };
  ['clearRect', 'beginPath', 'moveTo', 'lineTo', 'stroke', 'arc', 'closePath', 'fill', 'fillRect', 'fillText', 'setTransform', 'scale'].forEach(name => {
    ctx[name] = function () { calls.push([name].concat(Array.from(arguments))); };
  });
  ctx.measureText = t => ({ width: String(t).length * 6 });
  return ctx;
}
const barCtx = ctxRecorder();
const barStats = canvasLib.render(barCtx, page.data.BarData, 360, 220);
assert.strictEqual(barStats.bars, 10, '5 categories x 2 series');
const lineStats = canvasLib.render(ctxRecorder(), page.data.LineData, 360, 200);
assert.strictEqual(lineStats.lines, 2);
assert.strictEqual(lineStats.points, 12);
const pieStats = canvasLib.render(ctxRecorder(), page.data.PieData, 360, 220);
assert.strictEqual(pieStats.slices, 4);
assert.strictEqual(pieStats.total, 100);

// --- execute emitted awa-chart component with stubbed Component/wx/selector query ---
let compConfig = null;
global.Component = cfg => { compConfig = cfg; };
require(path.join(root, 'components', 'awa-chart', 'awa-chart.js'));
assert.ok(compConfig, 'Component() registered');
assert.ok(compConfig.properties.chartData && compConfig.properties.height && compConfig.properties.kind && compConfig.properties.showLegend, 'component properties');
assert.strictEqual(compConfig.properties.height.value, 220);
assert.strictEqual(compConfig.properties.showLegend.value, true);

const compCtx = ctxRecorder();
const canvasNode = { width: 0, height: 0, getContext: type => (type === '2d' ? compCtx : null) };
const triggered = [];
const inst = Object.assign({
  data: { chartData: page.data.BarData, height: 220, kind: 'bar', showLegend: true },
  createSelectorQuery() {
    return {
      select(selector) {
        assert.strictEqual(selector, '#chart-canvas');
        return {
          fields(opts) {
            assert.strictEqual(opts.node, true);
            return { exec(cb) { cb([{ node: canvasNode, width: 360, height: 220, left: 10, top: 20 }]); } };
          }
        };
      }
    };
  },
  triggerEvent(name, detail) { triggered.push({ name, detail }); }
}, compConfig.methods);

inst.paint = inst.paint;
inst.draw();
assert.strictEqual(canvasNode.width, 360, 'canvas backing store width');
assert.strictEqual(canvasNode.height, 220, 'canvas backing store height');
assert.ok(compCtx.calls.some(c => c[0] === 'fillRect' && c[4] > 3), 'component drew bars');
const barRect = compCtx.calls.find(c => c[0] === 'fillRect' && c[4] > 3);
assert.ok(barRect, 'recorded bar rect');
const hitX = barRect[1] + barRect[3] / 2 + 10;
const hitY = barRect[2] + barRect[4] / 2 + 20;
compCtx.calls.length = 0;
inst.onTap({ detail: { x: hitX, y: hitY } });
assert.ok(triggered.length === 1 && triggered[0].name === 'tap' && triggered[0].detail.hit, 'onTap hit-tests and triggers tap event');
assert.ok(compCtx.calls.some(c => c[0] === 'fillText' && String(c[1]).includes(':')), 'tooltip text drawn on hit');
page.OnTap({ detail: triggered[0].detail });
assert.ok(page.data.LastTap.includes('已点选图表'), 'page handler updates bound state');

console.log('OK chart-mini verify.js: <Chart> tag + awa-chart Canvas 2D component + C# payloads passed');
console.log('  ' + JSON.stringify({ charts: chartCount, barBars: barStats.bars, linePoints: lineStats.points, pieSlices: pieStats.slices }));
