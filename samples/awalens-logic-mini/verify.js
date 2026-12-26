// End-to-end parity regression for the real AwaLens.Core logic sample.
// Compiles copied AwaLens.Core sources + LensLogicPage.cs with awa2wx, executes the generated
// page through a Page() stub, and compares every scenario against expected.json produced by
// running the SAME LensLogicPage.cs against the upstream AwaLens.Core project on .NET.
//   node samples/awalens-logic-mini/verify.js [generated-miniprogram-dir]
'use strict';

const assert = require('assert');
const fs = require('fs');
const path = require('path');
const { spawnSync } = require('child_process');

const root = path.resolve(process.argv[2] || path.join(__dirname, 'dist', 'miniprogram'));
const read = rel => fs.readFileSync(path.join(root, rel), 'utf8');

// --- static checks: generated artifacts ---
const wxml = read('pages/logic/logic.wxml');
const pageJs = read('pages/logic/logic.js');
const csharpJs = read('generated/csharp.js');
const pageJson = JSON.parse(read('pages/logic/logic.json'));
const appWxss = read('app.wxss');
const pageWxss = read('pages/logic/logic.wxss');

assert.ok(pageJs.includes('new __types["AwaLensLogic.LensLogicPage"]'), 'page JS binds generated C# component');
assert.ok(pageJs.includes('__rt.createPage'), 'page JS uses runtime createPage');
assert.ok(wxml.includes('bindtap="ShowOrders"') && wxml.includes('bindtap="ShowSaas"'), 'sample switch events');
assert.ok(wxml.includes('bindtap="NextAggregate"') && wxml.includes('bindtap="ClearFilter"'), 'aggregate/filter events');
assert.ok(wxml.includes('bindtap="__event" data-evt="SelectRegion" data-arg0="{{region}}"'), 'region loop arg event dispatch');
assert.ok(wxml.includes('wx:for="{{Pivot.Rows}}"') && wxml.includes('wx:for="{{row.Cells}}"'), 'nested pivot table loops');
assert.ok(wxml.includes('wx:for="{{InsightCards}}"') && wxml.includes('wx:for="{{ColumnCards}}"'), 'insight/column loops');
assert.strictEqual((wxml.match(/<awa-chart\b/g) || []).length, 3, 'pivot bar + column pie + trend line charts lowered');
assert.ok(wxml.includes('<awa-chart chart-data="{{PivotChart}}" height="{{200}}" kind="bar" show-legend="{{false}}"'), 'pivot bar chart attrs');
assert.ok(wxml.includes('<awa-chart chart-data="{{ColumnChart}}" height="{{200}}" kind="pie" show-legend="{{true}}"'), 'column pie chart attrs');
assert.ok(wxml.includes('<awa-chart chart-data="{{TrendChart}}" height="{{220}}" kind="line" show-legend="{{true}}"'), 'trend line chart attrs');
assert.ok(!wxml.includes('@onclick') && !wxml.includes('@foreach') && !wxml.includes('@('), 'no AwAUI directives survive');
assert.strictEqual(pageJson.usingComponents['awa-chart'], '../../components/awa-chart/awa-chart', 'awa-chart registered');
assert.ok(appWxss.includes('--amber: #d97706'), 'theme tokens extracted');
assert.ok(pageWxss.includes('.pivot-table') && pageWxss.includes('white-space: pre-wrap'), 'page styles kept');
assert.ok(pageWxss.includes('.chip.active') && pageWxss.includes('.insight.tone-Warning'), 'extraClasses keep dynamic styling rules');

// Real upstream C# types must be present as compiled exports (no handwritten JS logic in the sample).
const requiredExports = [
  'AwaLens.Core.CsvParser',
  'AwaLens.Core.CellParsers',
  'AwaLens.Core.CsvImportImpl',
  'AwaLens.Core.DatasetBuilder',
  'AwaLens.Core.InsightsBuilder',
  'AwaLens.Core.QueryImpl',
  'AwaLens.Core.LensTextImpl',
  'AwaLens.Core.TimeSeriesImpl',
  'AwaLens.Core.TimeSeriesMathImpl',
  'AwaLens.Core.LensCatalog',
  'AwaLens.Core.LensCsv',
  'AwaLens.Core.LensQuery',
  'AwaLens.Core.LensText',
  'AwaLens.Core.TimeSeriesSource',
  'AwaLens.Core.TimeSeriesMath',
  'AwaLensLogic.LensLogicPage',
];
for (const name of requiredExports) {
  assert.ok(csharpJs.includes('__exports["' + name + '"]'), 'compiled module exports ' + name);
}
// No hand-written page logic in the sample folder (only verify.js itself is JS).
const sampleJs = [];
(function walk(dir) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    if (entry.name === 'node_modules' || entry.name === 'dist' || entry.name === 'artifacts') continue;
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) walk(full);
    else if (entry.name.endsWith('.js')) sampleJs.push(path.relative(__dirname, full));
  }
})(__dirname);
assert.deepStrictEqual(sampleJs, ['verify.js'], 'sample contains no handwritten JS behavior/runtime');
assert.ok(!fs.existsSync(path.join(__dirname, 'behavior')), 'no behavior folder');

// Generated JS syntax check.
for (const rel of ['pages/logic/logic.js', 'generated/csharp.js', 'runtime/awa2wx-runtime.js', 'components/awa-chart/awa-chart.js']) {
  const res = spawnSync(process.execPath, ['--check', path.join(root, rel)], { encoding: 'utf8' });
  assert.strictEqual(res.status, 0, `node --check failed for ${rel}: ${res.stderr}`);
}

// --- direct exported type checks + parser smoke ---
const mod = require(path.join(root, 'generated', 'csharp.js'));
for (const name of requiredExports) assert.ok(mod[name], 'export present at runtime: ' + name);
assert.strictEqual(typeof mod['AwaLens.Core.CsvParser'].ParseTable, 'function', 'CsvParser.ParseTable exported');
assert.strictEqual(typeof mod['AwaLens.Core.LensQuery'].Pivot, 'function', 'LensQuery.Pivot exported');
assert.strictEqual(typeof mod['AwaLens.Core.TimeSeriesMath'].Pearson, 'function', 'TimeSeriesMath.Pearson exported');
const table = mod['AwaLens.Core.CsvParser'].ParseTable('name;qty\n"Alpha; Inc.";3\nBeta;4\n', 100);
assert.deepStrictEqual(Array.from(table.Columns), ['name', 'qty'], 'real CsvParser detects ";" delimiter');
assert.strictEqual(table.Rows.Count, 2, 'real CsvParser parses quoted semicolon row count');
assert.strictEqual(table.Rows.GetItem(0)[0], 'Alpha; Inc.', 'quoted field preserved by real CsvParser');

// --- execute generated page ---
let config = null;
global.Page = cfg => { config = cfg; };
require(path.join(root, 'pages', 'logic', 'logic.js'));
assert.ok(config, 'Page() registered');
const page = Object.create(config);
page.data = JSON.parse(JSON.stringify(config.data || {}));
page.setData = function (patch) { Object.assign(this.data, patch); };
page.onLoad({});

const expected = JSON.parse(fs.readFileSync(path.join(__dirname, 'expected.json'), 'utf8'));
assert.strictEqual(expected.upstreamCommit, '0744bff2ccee1da334dd51e5c79a1b310fc5b189', 'fixture records upstream commit');
const scenarios = {};
function snap(name) {
  assert.ok(expected.scenarios[name], 'fixture has scenario ' + name);
  const exp = expected.scenarios[name];
  const actual = {};
  for (const key of Object.keys(exp)) {
    assert.ok(Object.prototype.hasOwnProperty.call(page.data, key), `page.data missing view member ${key} in ${name}`);
    actual[key] = page.data[key];
  }
  assert.deepStrictEqual(actual, exp, `parity mismatch in scenario ${name}`);
  scenarios[name] = actual;
}

// -- initial orders state --
snap('initialOrders');
assert.strictEqual(page.data.ActiveSample, 'orders');
assert.strictEqual(page.data.RowCount, 620);
assert.strictEqual(page.data.QualityScore, 85);
assert.ok(page.data.InsightCards.length >= 3 && page.data.InsightCards[0].Id === 'missing', 'auto insights generated');
assert.strictEqual(page.data.InsightCards[0].Tone, 'Warning');
assert.ok(page.data.Pivot.RowKeys.includes('华东') && page.data.Pivot.ColumnKeys.includes('数码'));
assert.strictEqual(page.data.PivotCsv.split('\n')[0], '区域,数码,家居,服饰,美妆,食品,合计');
assert.ok(page.data.PivotJson.includes('"grandTotal"') && page.data.PivotJson.includes('"filteredRowCount": 620'));
assert.ok(page.data.Trend.Labels.length === 13 && page.data.Trend.Labels[0] === '06-01');
assert.ok(page.data.Trend.PeriodSummary.includes('5月: 行 104'), 'ComparePeriods date-only end includes full day');
assert.ok(page.data.TrendChart.Series.length === 2 && page.data.TrendChart.Kind === 'line');
assert.strictEqual(page.data.ImportSummary, '导入测试 · 3 行 × 3 列 · 列类型 文本/整数/小数 · 质量 95 分 · 缺失 1');
assert.strictEqual(page.data.ImportError, 'CSV 内容为空，请粘贴或导入包含表头的数据。');
assert.ok(page.data.TextSamples.includes('Number=1,234,567.89') && page.data.TextSamples.includes('Percent=12.3%'));

// -- event: SelectRegion("华东") dispatched like WXML dataset event --
page.__event({ currentTarget: { dataset: { evt: 'SelectRegion', arg0: '华东' } }, detail: {} });
snap('ordersEast');
assert.strictEqual(page.data.ActiveRegion, '华东');
assert.strictEqual(page.data.Pivot.RowKeys.length, 1);
assert.strictEqual(page.data.ExportPreview.split('\n').filter(line => line.length > 0).length, 4, 'ExportRowsCsv limit=3 rows + header');
assert.ok(page.data.PivotCsv.startsWith('区域,数码,家居,服饰,美妆,食品,合计\n华东,'));

// -- events: clear filter + cycle aggregate to Average --
page.ClearFilter({});
page.NextAggregate({});
snap('ordersAverage');
assert.strictEqual(page.data.ActiveAggregate, 'Average');
assert.strictEqual(page.data.ActiveAggregateLabel, '平均');
assert.strictEqual(page.data.RegionOptions.length, 5);
assert.ok(page.data.Pivot.Title.includes('平均(销售额)'));

// -- event: switch to saas sample (resets filter + aggregate) --
page.ShowSaas({});
snap('saas');
assert.strictEqual(page.data.ActiveSample, 'saas');
assert.strictEqual(page.data.RowCount, 72);
assert.strictEqual(page.data.ActiveAggregate, 'Sum');
assert.ok(page.data.Trend.Grain.startsWith('Month'));
assert.strictEqual(page.data.Trend.Labels.join(','), '2025-01,2025-02,2025-03,2025-04,2025-05,2025-06');

// -- events: region filter + aggregate cycle on saas --
page.__event({ currentTarget: { dataset: { evt: 'SelectRegion', arg0: '华东' } }, detail: {} });
page.NextAggregate({});
snap('saasEastAverage');
assert.strictEqual(page.data.ActiveRegion, '华东');
assert.strictEqual(page.data.Pivot.RowKeys.join(','), '华东');
assert.strictEqual(page.data.InsightCards[0].Id, 'missing');

// -- event: switch back to orders --
page.ShowOrders({});
snap('backToOrders');
assert.strictEqual(page.data.ActiveSample, 'orders');
assert.strictEqual(page.data.ActiveRegion, '全部');
assert.strictEqual(page.data.LastAction, '切换到 orders（电商订单）示例');
assert.deepStrictEqual(page.data.Trend, scenarios.initialOrders.Trend, 'ShowOrders restores identical trend data');

// --- chart payload sanity through the generated canvas renderer ---
const canvasLib = require(path.join(root, 'runtime', 'awa2wx-canvas.js'));
function recorder() {
  const ctx = { calls: [], fillStyle: '', strokeStyle: '', lineWidth: 1, font: '', textAlign: 'left', textBaseline: 'alphabetic' };
  ['clearRect', 'beginPath', 'moveTo', 'lineTo', 'stroke', 'arc', 'closePath', 'fill', 'fillRect', 'fillText', 'setTransform', 'scale'].forEach(name => {
    ctx[name] = function () { ctx.calls.push([name].concat(Array.from(arguments))); };
  });
  ctx.measureText = t => ({ width: String(t).length * 6 });
  return ctx;
}
const barStats = canvasLib.render(recorder(), config.data.PivotChart, 360, 200);
assert.strictEqual(barStats.bars, 5, 'pivot bar chart renders one bar per region');
const pieStats = canvasLib.render(recorder(), config.data.ColumnChart, 360, 200);
assert.strictEqual(pieStats.slices, 5, 'column pie chart renders one slice per category');
const lineStats = canvasLib.render(recorder(), config.data.TrendChart, 360, 220);
assert.strictEqual(lineStats.lines, 2, 'trend chart renders two metric lines');
assert.strictEqual(lineStats.points, 26, 'trend line has 13 daily buckets x 2 lines');

console.log('OK awalens-logic-mini verify.js: real AwaLens.Core sources match .NET fixture across ' + expected.order.length + ' scenarios');
console.log('  ' + JSON.stringify({
  scenarios: expected.order.length,
  viewMembers: Object.keys(expected.scenarios.initialOrders).length,
  ordersRows: config.data.RowCount,
  insights: config.data.InsightCards.length,
  pivotRows: config.data.Pivot.RowKeys.length,
  trendLabels: config.data.Trend.Labels.length,
  charts: { barBars: barStats.bars, pieSlices: pieStats.slices, linePoints: lineStats.points },
}));
