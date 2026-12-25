// End-to-end regression for the component-mini sample (custom components via usingComponents).
//   node samples/component-mini/verify.js [generated-miniprogram-dir]
'use strict';

const assert = require('assert');
const fs = require('fs');
const path = require('path');
const { spawnSync } = require('child_process');

const root = path.resolve(process.argv[2] || path.join(__dirname, 'dist', 'miniprogram'));
const read = rel => fs.readFileSync(path.join(root, rel), 'utf8');

// --- static checks: page WXML/JSON + emitted component files ---
const wxml = read('pages/home/home.wxml');
const pageJson = JSON.parse(read('pages/home/home.json'));
assert.strictEqual(pageJson.usingComponents['stat-badge'], '../../components/stat-badge/stat-badge', 'page declares stat-badge');
assert.strictEqual(pageJson.usingComponents['filter-chip'], '../../components/filter-chip/filter-chip', 'page declares filter-chip');
assert.ok(wxml.includes('<stat-badge label="Apple" count="{{Apples}}" bind:pick="OnPick"></stat-badge>'), 'StatBadge dynamic count + event binding');
assert.ok(wxml.includes('<stat-badge label="Pear" count="{{5}}" bind:pick="OnPick">'), 'StatBadge static numeric count');
assert.ok(wxml.includes('<filter-chip label="All" selected="{{true}}" bind:select="OnChip">'), 'FilterChip bool property + event binding');
assert.ok(wxml.includes('<filter-chip label="Fresh" selected="{{false}}" bind:select="OnChip">'), 'FilterChip false bool property');
assert.ok(!wxml.includes('@on') && !wxml.includes('@('), 'no AwAUI directives survive in page WXML');

for (const kebab of ['stat-badge', 'filter-chip']) {
  for (const ext of ['wxml', 'wxss', 'js', 'json']) {
    assert.ok(fs.existsSync(path.join(root, 'components', kebab, kebab + '.' + ext)), `missing components/${kebab}/${kebab}.${ext}`);
  }
}
const badgeWxml = read('components/stat-badge/stat-badge.wxml');
assert.ok(badgeWxml.includes('class="stat-badge {{BadgeClass}}"'), 'component class interpolation');
assert.ok(badgeWxml.includes('bindtap="Tap"'), 'component internal click handler');
assert.ok(read('components/stat-badge/stat-badge.wxss').includes('.stat-badge'), 'component CSS extracted');
const badgeJson = JSON.parse(read('components/stat-badge/stat-badge.json'));
assert.strictEqual(badgeJson.component, true);
assert.strictEqual(badgeJson.styleIsolation, 'apply-shared');
assert.deepStrictEqual(badgeJson.usingComponents, {});

const badgeJs = read('components/stat-badge/stat-badge.js');
assert.ok(badgeJs.includes('Component(__rt.createComponent(new __types["ComponentMini.Components.StatBadge"]()))'), 'component JS uses createComponent');
const generatedCsharp = read('generated/csharp.js');
assert.ok(generatedCsharp.includes('StatBadge.__props = [{"name":"Label","type":"string"},{"name":"Count","type":"int"}]'), 'component props metadata');
assert.ok(generatedCsharp.includes('FilterChip.__props = [{"name":"Label","type":"string"},{"name":"Selected","type":"bool"}]'), 'bool prop metadata');
const previewDir = path.join(path.dirname(root), 'preview');
if (fs.existsSync(previewDir)) {
  assert.ok(fs.readFileSync(path.join(previewDir, 'templates.js'), 'utf8').includes('stat-badge'), 'preview carries page WXML with custom tag');
  assert.ok(fs.readFileSync(path.join(previewDir, 'wxml-shim.js'), 'utf8').includes('data-component'), 'preview shim renders component placeholder');
}

for (const rel of ['components/stat-badge/stat-badge.js', 'components/filter-chip/filter-chip.js', 'pages/home/home.js', 'generated/csharp.js', 'runtime/awa2wx-runtime.js']) {
  const res = spawnSync(process.execPath, ['--check', path.join(root, rel)], { encoding: 'utf8' });
  assert.strictEqual(res.status, 0, `node --check failed for ${rel}: ${res.stderr}`);
}

// --- execute generated parent page ---
let pageConfig = null;
global.Page = cfg => { pageConfig = cfg; };
require(path.join(root, 'pages', 'home', 'home.js'));
assert.ok(pageConfig, 'Page() registered');
const page = Object.create(pageConfig);
page.data = JSON.parse(JSON.stringify(pageConfig.data || {}));
page.setData = function (patch) { Object.assign(this.data, patch); };
page.onLoad({});
assert.strictEqual(page.data.Apples, 3);
assert.strictEqual(page.data.Picked, 'none');
assert.ok(page.data.Summary.includes('Apples 3'), 'computed page view property');
page.Increment();
assert.strictEqual(page.data.Apples, 4);
assert.ok(page.data.Summary.includes('Apples 4'));
page.OnPick({ detail: 'Apple' });
assert.strictEqual(page.data.Picked, 'Apple', 'component event detail string adapted to string param');
assert.ok(page.data.Summary.includes('Picked Apple'));
page.OnChip({ detail: 'All' });
assert.strictEqual(page.data.Picked, 'chip:All');

// --- execute emitted StatBadge component with Component() stub ---
let compConfig = null;
global.Component = cfg => { compConfig = cfg; };
require(path.join(root, 'components', 'stat-badge', 'stat-badge.js'));
assert.ok(compConfig, 'Component() registered');
assert.ok(compConfig.properties.label && compConfig.properties.count, 'component properties');
assert.strictEqual(compConfig.properties.count.type, null);
assert.strictEqual(typeof compConfig.properties.count.observer, 'function');

const events = [];
const inst = {
  data: JSON.parse(JSON.stringify(compConfig.data || {})),
  properties: { label: 'Apple', count: 3 },
  setData(patch) { Object.assign(this.data, patch); },
  triggerEvent(name, detail) {
    events.push([name, detail]);
    if (name === 'pick') page.OnPick({ detail });
    if (name === 'select') page.OnChip({ detail });
  }
};
Object.assign(inst, compConfig.methods);
compConfig.lifetimes.attached.call(inst);
compConfig.lifetimes.ready.call(inst);
assert.strictEqual(inst.data.Label, 'Apple', 'attached applies initial property values');
assert.strictEqual(inst.data.Count, 3);
assert.strictEqual(inst.data.BadgeClass, 'stat-badge-calm');
assert.strictEqual(inst.data.Text, 'Apple × 3');
let hintKey = Object.keys(inst.data).find(k => k.startsWith('__tpl_'));
assert.ok(hintKey, 'component template expression lowered to __tpl_N');
assert.strictEqual(inst.data[hintKey], '普通');

// property observer updates C# state + computed view data
compConfig.properties.count.observer.call(inst, 7);
assert.strictEqual(inst.data.Count, 7);
assert.strictEqual(inst.data.Text, 'Apple × 7');
assert.strictEqual(inst.data.BadgeClass, 'stat-badge-hot');
assert.strictEqual(inst.data[hintKey], '热门');

// component event handler calls TriggerEvent -> __cs.emit -> parent page handler
inst.Tap({});
assert.deepStrictEqual(events[0], ['pick', 'Apple']);
assert.strictEqual(page.data.Picked, 'Apple', 'component event reaches parent page');
compConfig.lifetimes.detached.call(inst);

// --- execute emitted FilterChip component with bool prop ---
compConfig = null;
require(path.join(root, 'components', 'filter-chip', 'filter-chip.js'));
assert.ok(compConfig && compConfig.properties.selected, 'FilterChip registered with bool property');
const chipEvents = [];
const chip = {
  data: JSON.parse(JSON.stringify(compConfig.data || {})),
  properties: { label: 'All', selected: true },
  setData(patch) { Object.assign(this.data, patch); },
  triggerEvent(name, detail) {
    chipEvents.push([name, detail]);
    if (name === 'select') page.OnChip({ detail });
  }
};
Object.assign(chip, compConfig.methods);
compConfig.lifetimes.attached.call(chip);
assert.strictEqual(chip.data.Selected, true);
assert.strictEqual(chip.data.SelectedClass, 'chip-on');
chip.Tap({});
assert.deepStrictEqual(chipEvents[0], ['select', 'All']);
assert.strictEqual(page.data.Picked, 'chip:All');

console.log('OK component-mini verify.js: custom components + props/events + createComponent + TriggerEvent passed');
console.log('  ' + JSON.stringify({ usingComponents: Object.keys(pageJson.usingComponents), statBadgeEvents: events.length }));
