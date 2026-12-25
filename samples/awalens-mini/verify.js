// End-to-end regression for the AwaLens C# -> JS sample.
// Executes the generated page (createPage + generated/csharp.js from OverviewPage.cs/LensModels.cs/SnapshotData.cs)
// with a Page() stub. There is no handwritten JS behavior in this sample.
//   node samples/awalens-mini/verify.js [generated-miniprogram-dir]
'use strict';

const assert = require('assert');
const fs = require('fs');
const path = require('path');

const root = path.resolve(process.argv[2] || path.join(__dirname, 'dist', 'miniprogram'));
const read = rel => fs.readFileSync(path.join(root, rel), 'utf8');

// --- static checks ---
const wxml = read('pages/overview/overview.wxml');
const wxss = read('pages/overview/overview.wxss');
const appWxss = read('app.wxss');
const appJson = JSON.parse(read('app.json'));
const pageJs = read('pages/overview/overview.js');
const csharpJs = read('generated/csharp.js');

assert.ok(wxml.includes('class="{{DarkClass}}"'), 'root uses C# computed property');
assert.ok(wxml.includes('wx:for="{{Samples}}"') && wxml.includes('wx:for-item="s"'), 'foreach compiles to wx:for');
assert.ok(wxml.includes('wx:key="Id"'), 'wx:key preserves PascalCase property');
assert.ok(wxml.includes("wx:if=\"{{Tab == 'overview'}}\"") && wxml.includes('wx:elif='), '@if/else if compiles');
assert.ok(wxml.includes('bindtap="__event" data-evt="SelectSample" data-arg0="{{s.Id}}"'), 'event args compile to dataset');
assert.ok(wxml.includes('bindinput="OnSearchInput"'), 'input event compiles');
assert.ok(wxml.includes('<scroll-view scroll-x="true" class="mp-table-scroll">'), 'table uses scroll-view');
assert.ok(wxml.includes('class="app-icon ai ai-lens ic brand-ico"'), 'AppIcon lowers to CSS mask view');
assert.ok(!wxml.includes('@onclick') && !wxml.includes('@('), 'no uncompiled directives survive');
assert.ok(csharpJs.includes('class OverviewPage') && csharpJs.includes('class DatasetView') && csharpJs.includes('class SnapshotData'), 'C# models/controller compiled to JS');
assert.ok(pageJs.includes('__rt.createPage(__component)'), 'Page behavior generated from C# component');
assert.ok(!fs.existsSync(path.join(__dirname, 'behavior')), 'sample has no handwritten JS behavior');
assert.ok(!fs.existsSync(path.join(__dirname, 'runtime')), 'sample has no handwritten JS runtime');
assert.ok(!fs.existsSync(path.join(__dirname, 'data')), 'sample data is C# (SnapshotData.cs), not JS data module');
assert.ok(!wxss.includes('@import') && !wxss.includes('@theme'), 'tailwind-only at-rules dropped');
assert.ok(wxss.includes('.insight-card') && wxss.includes('.profile-card'), 'real AwaLens component rules were extracted');
assert.ok(appWxss.includes('--paper: #f7f4ee') && appWxss.includes('.lens-root.dark'), 'design tokens extracted');
assert.deepStrictEqual(appJson.pages, ['pages/overview/overview']);

// --- execute generated page (C# controller via compiled JS) ---
const domData = [];
let config = null;
global.Page = cfg => { config = cfg; };
require(path.join(root, 'pages', 'overview', 'overview.js'));
assert.ok(config, 'Page() was registered');
const page = Object.create(config);
page.data = JSON.parse(JSON.stringify(config.data || {}));
page.setData = function (patch) {
  Object.assign(this.data, patch);
  domData.push(JSON.parse(JSON.stringify(patch)));
};
page.onLoad();

function data() { return page.data; }
function evt(name, arg0) {
  page.__event({ currentTarget: { dataset: { evt: name, arg0 } }, detail: {} });
}

// initial state computed by C# getters
assert.strictEqual(data().ActiveId, 'orders');
assert.strictEqual(data().Tab, 'overview');
assert.strictEqual(data().Dark, false);
assert.strictEqual(data().Samples.length, 4);
assert.strictEqual(data().Samples.filter(s => s.ChipClass.includes('active')).length, 1);
assert.ok(data().Active.Name.includes('电商订单'), 'real dataset from SnapshotData.cs');
assert.ok(data().Active.Insights.length >= 3, 'real insights');
assert.ok(data().Active.Profiles.length >= 8, 'real profiles');
assert.strictEqual(data().Profiles.length, 4, 'first page shows 4 profiles');
assert.ok(data().Profiles[0].Bars.length === 12, 'bar styles computed by C# ProfileView.Bars');
assert.ok(data().Profiles[0].Bars[0].Style.includes('height:'), 'bar style present');
assert.strictEqual(data().Table.Rows.length, 50);
assert.ok(data().Table.Summary.includes('快照 400 行'));
assert.ok(!('Rows' in data().Active), 'internal dataset Rows excluded from view data');
const payloadBytes = Buffer.byteLength(JSON.stringify(data()));
assert.ok(payloadBytes < 150 * 1024, 'initial view payload should stay reasonable, got ' + payloadBytes);

// sample switch (dataset lookup + samples chipClass recompute)
evt('SelectSample', 'saas');
assert.strictEqual(data().ActiveId, 'saas');
assert.ok(data().Active.Name.includes('SaaS'));
assert.strictEqual(data().Profiles.length, 4);
assert.strictEqual(data().Samples.filter(s => s.ChipClass.includes('active')).length, 1);

// profile pagination
const initialMore = data().CanShowMore;
if (initialMore) {
  page.ShowMoreProfiles({});
  assert.ok(data().Profiles.length > 4, 'more profiles shown');
  assert.ok(data().CanCollapse);
  page.CollapseProfiles({});
  assert.strictEqual(data().Profiles.length, 4);
}

// theme
page.ToggleTheme({});
assert.strictEqual(data().Dark, true);
assert.ok(data().DarkClass.includes('dark'));
page.ToggleTheme({});
assert.strictEqual(data().Dark, false);

// tabs + table search (C# BuildTable / string methods / LINQ)
evt('SwitchTab', 'table');
assert.strictEqual(data().Tab, 'table');
assert.strictEqual(data().Table.Rows.length, 50);
page.OnSearchInput({ detail: { value: '华东' } });
assert.strictEqual(data().Search, '华东');
assert.ok(data().Table.Rows.length > 0, 'search matches rows');
assert.ok(/匹配 \d+ 行/.test(data().Table.Summary));
const matchedRows = data().Table.Rows.length;
page.OnSearchInput({ detail: { value: '不存在的关键词-zzz' } });
assert.strictEqual(data().Table.Rows.length, 0, 'empty state path');
assert.ok(data().Table.Summary.includes('0 行'));
page.ClearSearch({});
assert.strictEqual(data().Search, '');
assert.strictEqual(data().Table.Rows.length, 50);

evt('SwitchTab', 'pivot');
assert.strictEqual(data().Tab, 'pivot');
evt('SwitchTab', 'trend');
assert.strictEqual(data().Tab, 'trend');
evt('SwitchTab', 'overview');
assert.strictEqual(data().Tab, 'overview');

// switch to live sample and confirm table/summary rebuild
evt('SelectSample', 'live');
assert.strictEqual(data().ActiveId, 'live');
assert.ok(data().Active.Name.includes('门店流水'));
assert.strictEqual(data().Profiles.length, 4);
assert.ok(data().Table.Summary.includes('快照'));

console.log('OK awalens-mini verify.js: C# -> JS AwaLens controller regression passed');
console.log('  ' + JSON.stringify({
  samples: data().Samples.length,
  dataset: data().ActiveId,
  insights: data().Active.Insights.length,
  profiles: data().Active.Profiles.length,
  tableRows: data().Table.Rows.length,
  matchedRows,
  initialPayloadBytes: payloadBytes,
  setDataCalls: domData.length,
}));
