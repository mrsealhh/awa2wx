// End-to-end regression for the component-mini sample (custom components M3:
// per-instance state, async/parameterized event lambdas, slot fallback, dynamic CSS classes, stateful preview).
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
assert.ok(wxml.includes('<stat-badge label="Apple" count="{{Apples}}" bind:pick="__evt_c0">'), 'StatBadge zero-arg lambda event lowered to wrapper binding');
assert.ok(wxml.includes('<text class="badge-note">slot child · {{Picked}}</text>'), 'parent children passed into StatBadge slot');
assert.ok(wxml.includes('<stat-badge label="Pear" count="{{5}}" bind:pick="__evt_c1">'), 'StatBadge parameterized lambda wrapper with inferred detail');
assert.ok(wxml.includes('<filter-chip label="All" selected="{{true}}" bind:select="OnChip">'), 'FilterChip bool property + event binding');
assert.ok(wxml.includes('<filter-chip label="Fresh" selected="{{false}}" bind:select="OnChip">'), 'FilterChip false bool property');
assert.ok(wxml.includes('<filter-chip label="Refresh" selected="{{false}}" bind:select="__evt_c2">'), 'FilterChip async lambda wrapper binding');
assert.ok(wxml.includes('<filter-chip label="Refresh2" selected="{{false}}" bind:select="__evt_c3">'), 'FilterChip async block lambda wrapper binding');
assert.ok(!wxml.includes('@on') && !wxml.includes('@('), 'no AwAUI directives survive in page WXML');

for (const kebab of ['stat-badge', 'filter-chip']) {
  for (const ext of ['wxml', 'wxss', 'js', 'json']) {
    assert.ok(fs.existsSync(path.join(root, 'components', kebab, kebab + '.' + ext)), `missing components/${kebab}/${kebab}.${ext}`);
  }
}
const badgeWxml = read('components/stat-badge/stat-badge.wxml');
assert.ok(badgeWxml.includes('class="stat-badge {{BadgeClass}}"'), 'component class interpolation');
assert.ok(badgeWxml.includes('<slot>') && badgeWxml.includes('</slot>'), 'component default slot emitted');
assert.ok(badgeWxml.includes('<text class="stat-empty">暂无备注</text>'), 'slot fallback markup emitted');
assert.ok(badgeWxml.includes('bindtap="Tap"'), 'component internal click handler');
const badgeWxss = read('components/stat-badge/stat-badge.wxss');
assert.ok(badgeWxss.includes('.stat-badge'), 'component CSS extracted');
assert.ok(badgeWxss.includes('.stat-badge-hot') && badgeWxss.includes('.stat-badge-calm'), 'dynamic class literals from component C# keep CSS rules');
assert.ok(badgeWxss.includes('.stat-empty'), 'fallback markup classes keep CSS rules');
assert.ok(!badgeWxss.includes('.slot'), 'slot tag is not treated as a CSS class');
const chipWxss = read('components/filter-chip/filter-chip.wxss');
assert.ok(chipWxss.includes('.chip-on') && chipWxss.includes('.chip-off'), 'dynamic chip class literals keep CSS rules');
const badgeJson = JSON.parse(read('components/stat-badge/stat-badge.json'));
assert.strictEqual(badgeJson.component, true);
assert.strictEqual(badgeJson.styleIsolation, 'apply-shared');
assert.deepStrictEqual(badgeJson.usingComponents, {});
assert.strictEqual(badgeJson.options, undefined, 'default-slot-only component keeps plain JSON');

const badgeJs = read('components/stat-badge/stat-badge.js');
assert.ok(badgeJs.includes('Component(__rt.createComponent(() => new __types["ComponentMini.Components.StatBadge"]()))'), 'component JS uses per-instance createComponent factory');
const generatedCsharp = read('generated/csharp.js');
assert.ok(generatedCsharp.includes('StatBadge.__props = [{"name":"Label","type":"string"},{"name":"Count","type":"int"}]'), 'component props metadata');
assert.ok(generatedCsharp.includes('FilterChip.__props = [{"name":"Label","type":"string"},{"name":"Selected","type":"bool"}]'), 'bool prop metadata');
assert.ok(generatedCsharp.includes('"__evt_c0":[]'), 'zero-arg component event lambda wrapper registered in __bindings');
assert.ok(generatedCsharp.includes('"__evt_c1":["string"]'), 'parameterized component event lambda wrapper registered with inferred string param');
assert.ok(generatedCsharp.includes('"__evt_c2":[]'), 'async component event lambda wrapper registered in __bindings');
assert.ok(generatedCsharp.includes('"__evt_c3":[]'), 'async block component event lambda wrapper registered in __bindings');
const previewDir = path.join(path.dirname(root), 'preview');
if (fs.existsSync(previewDir)) {
  const templates = fs.readFileSync(path.join(previewDir, 'templates.js'), 'utf8');
  assert.ok(templates.includes('__AWUI_COMPONENT_DEFS') && templates.includes('stat-badge'), 'preview carries component definitions/WXML');
  assert.ok(templates.includes('stat-empty'), 'preview component WXML includes slot fallback markup');
  const modules = fs.readFileSync(path.join(previewDir, 'modules.js'), 'utf8');
  assert.ok(modules.includes('components/stat-badge/stat-badge.js'), 'preview bundles component module');
  assert.ok(modules.includes('__previewRequireFresh'), 'preview loader supports fresh component instance evaluation');
  assert.ok(fs.readFileSync(path.join(previewDir, 'preview.css'), 'utf8').includes('.stat-badge'), 'preview CSS includes component WXSS');
}

for (const rel of ['components/stat-badge/stat-badge.js', 'components/filter-chip/filter-chip.js', 'pages/home/home.js', 'generated/csharp.js', 'runtime/awa2wx-runtime.js']) {
  const res = spawnSync(process.execPath, ['--check', path.join(root, rel)], { encoding: 'utf8' });
  assert.strictEqual(res.status, 0, `node --check failed for ${rel}: ${res.stderr}`);
}

async function main() {
  // --- execute generated parent page ---
  let pageConfig = null;
  global.Page = cfg => { pageConfig = cfg; };
  delete require.cache[require.resolve(path.join(root, 'pages', 'home', 'home.js'))];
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
  page.__evt_c0({});
  assert.strictEqual(page.data.Picked, 'stat', 'component event lambda wrapper calls OnPick with constant arg');
  page.__evt_c1({ detail: 'Pear' });
  assert.strictEqual(page.data.Picked, 'Pear', 'parameterized component event lambda receives inferred string detail');
  page.OnChip({ detail: 'All' });
  assert.strictEqual(page.data.Picked, 'chip:All');
  const pending = page.__evt_c2({});
  assert.ok(pending && typeof pending.then === 'function', 'async component event lambda wrapper returns a Promise');
  await pending;
  assert.strictEqual(page.data.Refreshes, 1, 'async wrapper awaits RefreshAsync and syncs view');
  const pendingBlock = page.__evt_c3({});
  assert.ok(pendingBlock && typeof pendingBlock.then === 'function', 'async block component event lambda returns a Promise');
  await pendingBlock;
  assert.strictEqual(page.data.Refreshes, 2, 'async block lambda awaits Task.Delay then RefreshAsync');
  assert.ok(page.data.Summary.includes('Refreshes 2'));

  // --- execute emitted StatBadge component with Component() stub (two isolated instances) ---
  let compConfig = null;
  global.Component = cfg => { compConfig = cfg; };
  delete require.cache[require.resolve(path.join(root, 'components', 'stat-badge', 'stat-badge.js'))];
  require(path.join(root, 'components', 'stat-badge', 'stat-badge.js'));
  assert.ok(compConfig, 'Component() registered');
  assert.ok(compConfig.properties.label && compConfig.properties.count, 'component properties');
  assert.strictEqual(compConfig.properties.count.type, null);
  assert.strictEqual(typeof compConfig.properties.count.observer, 'function');

  function makeBadge(label, count, events) {
    const inst = {
      data: JSON.parse(JSON.stringify(compConfig.data || {})),
      properties: { label, count },
      setData(patch) { Object.assign(this.data, patch); },
      triggerEvent(name, detail) { events.push([name, detail]); }
    };
    Object.assign(inst, compConfig.methods);
    compConfig.lifetimes.attached.call(inst);
    compConfig.lifetimes.ready.call(inst);
    return inst;
  }
  const appleEvents = [];
  const pearEvents = [];
  const apple = makeBadge('Apple', 3, appleEvents);
  const pear = makeBadge('Pear', 5, pearEvents);
  assert.strictEqual(apple.data.Label, 'Apple', 'attached applies initial property values');
  assert.strictEqual(apple.data.Count, 3);
  assert.strictEqual(pear.data.Label, 'Pear', 'second instance has its own props');
  assert.strictEqual(pear.data.Count, 5);
  assert.strictEqual(apple.data.BadgeClass, 'stat-badge-calm');
  assert.strictEqual(apple.data.Text, 'Apple × 3');
  assert.strictEqual(pear.data.BadgeClass, 'stat-badge-hot');
  assert.strictEqual(pear.data.Text, 'Pear × 5');
  const hintKey = Object.keys(apple.data).find(k => k.startsWith('__tpl_'));
  assert.ok(hintKey, 'component template expression lowered to __tpl_N');
  assert.strictEqual(apple.data[hintKey], '普通');
  assert.strictEqual(pear.data[hintKey], '热门');
  assert.strictEqual(apple.data.Taps, 0);
  assert.strictEqual(pear.data.Taps, 0);

  // property observer updates only the targeted instance's C# state + computed view data
  compConfig.properties.count.observer.call(apple, 7);
  assert.strictEqual(apple.data.Count, 7);
  assert.strictEqual(apple.data.Text, 'Apple × 7');
  assert.strictEqual(apple.data.BadgeClass, 'stat-badge-hot');
  assert.strictEqual(apple.data[hintKey], '热门');
  assert.strictEqual(pear.data.Count, 5, 'observer on Apple leaves Pear untouched');
  assert.strictEqual(pear.data.Text, 'Pear × 5');

  // component event handler calls TriggerEvent -> __cs.emit -> parent page handler
  apple.Tap({});
  assert.strictEqual(apple.data.Taps, 1, 'first instance C# counter increments');
  assert.strictEqual(pear.data.Taps, 0, 'second instance counter stays isolated');
  assert.deepStrictEqual(appleEvents, [['pick', 'Apple']]);
  compConfig.lifetimes.detached.call(apple);
  pear.Tap({});
  assert.strictEqual(pear.data.Taps, 1, 'Pear increments independently after Apple detached');
  assert.deepStrictEqual(pearEvents, [['pick', 'Pear']]);
  assert.strictEqual(appleEvents.length, 1, 'Pear triggerEvent does not leak into Apple');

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
  chip.Tap.call(chip, {});
  assert.deepStrictEqual(chipEvents[0], ['select', 'All']);
  assert.strictEqual(page.data.Picked, 'chip:All');

  // --- stateful browser preview smoke test with a minimal fake DOM ---
  if (fs.existsSync(previewDir)) {
    runPreviewSmoke(previewDir);
  }

  console.log('OK component-mini verify.js: per-instance state + async/parameterized lambdas + slot fallback + preview passed');
  console.log('  ' + JSON.stringify({ usingComponents: Object.keys(pageJson.usingComponents), statBadgeEvents: appleEvents.length + pearEvents.length }));
}

function runPreviewSmoke(previewDir) {
  function FakeEl(tag) {
    this.tagName = String(tag).toUpperCase();
    this.nodeType = 1;
    this.childNodes = [];
    this.attributes = [];
    this._attrs = {};
    this.className = '';
    this.textContent = '';
    this.listeners = {};
    this.style = {};
    this.id = '';
    this.value = '';
  }
  FakeEl.prototype.setAttribute = function (name, value) {
    this._attrs[name] = String(value);
    if (!this.attributes.some(a => a.name === name)) this.attributes.push({ name, value: String(value) });
    else this.attributes.find(a => a.name === name).value = String(value);
    if (name === 'id') this.id = String(value);
  };
  FakeEl.prototype.getAttribute = function (name) { return Object.prototype.hasOwnProperty.call(this._attrs, name) ? this._attrs[name] : null; };
  FakeEl.prototype.hasAttribute = function (name) { return Object.prototype.hasOwnProperty.call(this._attrs, name); };
  FakeEl.prototype.appendChild = function (child) { this.childNodes.push(child); return child; };
  FakeEl.prototype.addEventListener = function (name, fn) { (this.listeners[name] = this.listeners[name] || []).push(fn); };
  FakeEl.prototype.getBoundingClientRect = function () { return { left: 0, top: 0, width: 320, height: 200 }; };
  FakeEl.prototype.getContext = function () { return null; };
  Object.defineProperty(FakeEl.prototype, 'innerHTML', {
    set() { this.childNodes.length = 0; },
    get() { return ''; }
  });
  const createText = value => ({ nodeType: 3, nodeValue: value });
  function parseWxml(wxml) {
    const body = new FakeEl('body');
    const stack = [body];
    const token = /<(\/?)([a-zA-Z0-9:-]+)([^>]*?)(\/?)>|([^<]+)/g;
    let m;
    while ((m = token.exec(wxml)) !== null) {
      if (m[5] !== undefined) {
        if (/\S/.test(m[5])) stack[stack.length - 1].childNodes.push(createText(m[5]));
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
    return body;
  }
  function walk(el, out) {
    for (const child of el.childNodes || []) {
      if (child.nodeType === 1) { out.push(child); walk(child, out); }
    }
    return out;
  }
  const hasClass = (el, cls) => (' ' + el.className + ' ').includes(' ' + cls + ' ');
  const textOf = (el, cls) => walk(el, []).filter(n => hasClass(n, cls))
    .map(n => (n.childNodes || []).filter(c => c.nodeType === 3).map(c => c.nodeValue).join('')).join('|');

  const rootEl = new FakeEl('div');
  global.window = global;
  window.devicePixelRatio = 1;
  window.requestAnimationFrame = fn => { fn(); return 1; };
  window.Awa2WxCanvas = null;
  window.location = { search: '' };
  global.document = {
    activeElement: null,
    createElement: tag => new FakeEl(tag),
    createTextNode: createText,
    getElementById: () => null
  };
  global.DOMParser = function () {
    this.parseFromString = function (input) {
      const body = parseWxml(String(input).replace(/^<body>/, '').replace(/<\/body>$/, ''));
      return { body };
    };
  };

  require(path.join(previewDir, 'modules.js'));
  delete require.cache[require.resolve(path.join(previewDir, 'templates.js'))];
  delete require.cache[require.resolve(path.join(previewDir, 'wxml-shim.js'))];
  require(path.join(previewDir, 'templates.js'));
  require(path.join(previewDir, 'wxml-shim.js'));
  window.__previewRequire('pages/home/home.js');
  window.__AwauiPreview.start(window.__WXML, rootEl, new URLSearchParams(''));

  const hosts = () => walk(rootEl, []).filter(n => n.getAttribute('data-component') === 'stat-badge');
  assert.strictEqual(hosts().length, 2, 'preview renders both custom component instances with real markup');
  let apple = hosts()[0];
  let pear = hosts()[1];
  assert.ok(hasClass(apple, 'awa-component'), 'component host class');
  assert.strictEqual(textOf(apple, 'stat-label'), 'Apple', 'component prop Label rendered from literal');
  assert.strictEqual(textOf(apple, 'stat-count'), '3', 'component prop Count bound from page state');
  assert.strictEqual(textOf(apple, 'stat-text'), 'Apple × 3');
  assert.strictEqual(textOf(apple, 'stat-hint'), '普通', 'component template expression rendered');
  assert.ok(textOf(apple, 'badge-note').includes('slot child · none'), 'slot child rendered with parent scope: ' + textOf(apple, 'badge-note'));
  assert.strictEqual(textOf(apple, 'stat-empty'), '', 'slot fallback not rendered when parent supplies children');

  assert.strictEqual(textOf(pear, 'stat-label'), 'Pear', 'second instance renders its own prop');
  assert.strictEqual(textOf(pear, 'stat-hint'), '热门');
  assert.strictEqual(textOf(pear, 'badge-note'), '', 'second instance has no parent slot child');
  assert.strictEqual(textOf(pear, 'stat-empty'), '暂无备注', 'slot fallback rendered when parent passes no children');

  const findBadgeRoot = host => walk(host, []).find(n => hasClass(n, 'stat-badge'));
  findBadgeRoot(apple).listeners.click[0]({ stopPropagation() {} });
  assert.strictEqual(window.__awauiPage.data.Picked, 'stat', 'clicking Apple triggers TriggerEvent -> parent lambda wrapper');
  apple = hosts()[0];
  pear = hosts()[1];
  assert.ok(textOf(apple, 'badge-note').includes('slot child · stat'), 'slot content updated after parent state sync');
  assert.strictEqual(textOf(apple, 'stat-taps'), '1', 'Apple instance internal state incremented');
  assert.strictEqual(textOf(pear, 'stat-taps'), '0', 'Pear instance internal state is isolated');
  assert.strictEqual(textOf(pear, 'stat-empty'), '暂无备注', 'Pear keeps rendering fallback after parent re-render');

  findBadgeRoot(pear).listeners.click[0]({ stopPropagation() {} });
  assert.strictEqual(window.__awauiPage.data.Picked, 'Pear', 'clicking Pear triggers parameterized lambda with detail');
  apple = hosts()[0];
  pear = hosts()[1];
  assert.strictEqual(textOf(apple, 'stat-taps'), '1', 'Apple state unchanged by Pear click');
  assert.strictEqual(textOf(pear, 'stat-taps'), '1', 'Pear state incremented independently');

  window.__awauiPage.Increment({});
  apple = hosts()[0];
  assert.strictEqual(textOf(apple, 'stat-count'), '4', 'component props update when parent state changes');
  assert.strictEqual(textOf(apple, 'stat-text'), 'Apple × 4');
  assert.strictEqual(textOf(hosts()[1], 'stat-empty'), '暂无备注', 'fallback content survives prop-driven re-render');
}

main().catch(err => { console.error(err); process.exit(1); });
