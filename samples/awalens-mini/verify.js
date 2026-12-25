// Logic + static regression for the generated AwaLens sample mini program.
// Runs in plain Node (no DevTools required):
//   node samples/awalens-mini/verify.js [generated-miniprogram-dir]
'use strict';

const assert = require('assert');
const fs = require('fs');
const path = require('path');

const root = path.resolve(process.argv[2] || path.join(__dirname, 'dist', 'miniprogram'));

function read(rel) {
  return fs.readFileSync(path.join(root, rel), 'utf8');
}

// --- static checks on generated WXML / WXSS / app config ---
const wxml = read('pages/overview/overview.wxml');
const wxss = read('pages/overview/overview.wxss');
const appWxss = read('app.wxss');
const appJson = JSON.parse(read('app.json'));

assert.ok(wxml.includes("<view class=\"{{dark ? 'lens-root mp-root dark' : 'lens-root mp-root'}}\">"), 'root view is lowered from div with dynamic theme class');
assert.ok(wxml.includes('wx:for="{{samples}}"') && wxml.includes('wx:for-item="s"'), 'foreach compiles to wx:for');
assert.ok(wxml.includes('wx:if="{{tab == \'overview\'}}"') && wxml.includes('wx:elif='), '@if / else if compiles to block wx:if/elif');
assert.ok(wxml.includes('bindtap="__event" data-evt="SelectSample" data-arg0="{{s.id}}"'), 'event args compile to dataset');
assert.ok(wxml.includes('bindinput="OnSearchInput"'), 'input event compiles');
assert.ok(wxml.includes('<scroll-view scroll-x="true" class="mp-table-scroll">'), 'horizontal table uses scroll-view');
assert.ok(wxml.includes('class="app-icon ai ai-lens ic brand-ico"'), 'AppIcon lowers to CSS-mask view');
assert.ok(!wxml.includes('@onclick') && !wxml.includes('@('), 'no uncompiled directives survive in WXML');
assert.ok(!wxml.includes('Store.'), 'WXML must not contain C# Store references');
assert.ok(!wxss.includes('@import') && !wxss.includes('@theme'), 'tailwind-only at-rules are not emitted');
assert.ok(wxss.includes('.insight-card') && wxss.includes('.profile-card'), 'real AwaLens component rules were extracted');
assert.ok(appWxss.includes('--paper: #f7f4ee') && appWxss.includes('.lens-root.dark'), 'design tokens are extracted');
assert.deepStrictEqual(appJson.pages, ['pages/overview/overview']);

// --- execute generated Page code ---
let config = null;
global.Page = function (cfg) { config = cfg; };
require(path.join(root, 'pages', 'overview', 'overview.js'));
assert.ok(config, 'Page() was registered');

const page = Object.create(config);
page.data = JSON.parse(JSON.stringify(config.data || {}));
page.setData = function (patch) {
  Object.assign(this.data, patch);
};

function fire(evt, args, extraDataset) {
  const dataset = Object.assign({ evt }, args || {}, extraDataset || {});
  page.__event({ currentTarget: { dataset }, detail: {} });
}

page.onLoad();
let d = page.data;
assert.strictEqual(d.activeId, 'orders');
assert.strictEqual(d.samples.length, 4);
assert.ok(d.active.name.includes('电商订单'), 'real dataset from AwaLens.Core');
assert.ok(d.active.insights.length >= 3, 'real insights');
assert.ok(d.active.profiles.length >= 4, 'real column profiles');
assert.strictEqual(d.profiles.length, 4, 'first page shows 4 profiles');
assert.ok(d.table.rows.length > 0 && d.table.rows.length <= 50);
assert.ok(d.active.histogram === undefined && d.active.rows === undefined, 'large rows are stripped from active view payload');
const payloadBytes = Buffer.byteLength(JSON.stringify(d));
assert.ok(payloadBytes < 120 * 1024, 'setData payload should stay small, got ' + payloadBytes);

// sample switch
fire('SelectSample', { arg0: 'saas' });
d = page.data;
assert.strictEqual(d.activeId, 'saas');
assert.strictEqual(d.profiles.length, 4);
assert.strictEqual(d.samples.filter(s => s.chipClass.includes('active')).length, 1);
assert.ok(d.active.name.includes('SaaS'));

// profile expand / collapse
fire('ShowMoreProfiles');
d = page.data;
assert.ok(d.profiles.length > 4 || d.profiles.length === d.active.profiles.length, 'more profiles or all');
if (d.canCollapse) {
  fire('CollapseProfiles');
  assert.strictEqual(page.data.profiles.length, 4);
}

// theme toggle
fire('ToggleTheme');
assert.strictEqual(page.data.dark, true);
assert.ok(page.data.active.ringClass.startsWith('ring-wrap'));
fire('ToggleTheme');
assert.strictEqual(page.data.dark, false);

// tabs + table search
fire('SwitchTab', { arg0: 'table' });
assert.strictEqual(page.data.tab, 'table');
const totalRows = page.data.table.rows.length;
assert.ok(totalRows > 0);
page.OnSearchInput({ detail: { value: '华东' } });
d = page.data;
assert.strictEqual(d.search, '华东');
assert.ok(d.table.rows.length > 0, 'search finds rows in the orders sample');
assert.ok(/匹配 \d+ 行/.test(d.tableSummary));
page.OnSearchInput({ detail: { value: '不存在的关键词-zzz' } });
assert.strictEqual(page.data.table.rows.length, 0, 'empty state path');
assert.ok(page.data.tableSummary.includes('0 行'));
page.ClearSearch();
assert.strictEqual(page.data.search, '');
assert.strictEqual(page.data.table.rows.length, totalRows);

// pivot / trend boundary placeholders still switch tabs
fire('SwitchTab', { arg0: 'pivot' });
assert.strictEqual(page.data.tab, 'pivot');
fire('SwitchTab', { arg0: 'trend' });
assert.strictEqual(page.data.tab, 'trend');
fire('SwitchTab', { arg0: 'overview' });
assert.strictEqual(page.data.tab, 'overview');

// back to a different sample from overview
fire('SelectSample', { arg0: 'live' });
assert.strictEqual(page.data.activeId, 'live');
assert.ok(page.data.active.name.includes('门店流水'));
assert.strictEqual(page.data.profiles.length, 4);

console.log('OK verify.js: WXML/WXSS static checks + page logic regression passed');
console.log('  samples=' + page.data.samples.length
  + ', dataset=' + page.data.activeId
  + ', insights=' + page.data.active.insights.length
  + ', profiles=' + page.data.active.profiles.length
  + ', table snapshot rows=' + page.data.snapshotRows
  + ', initial setData payload=' + payloadBytes + ' B');
