// End-to-end regression for the @code C# component sample (Notes.awaui).
// Executes the generated page (generated/csharp.js + awa2wx-runtime.js) with a Page() stub.
//   node samples/notes-mini/verify.js [generated-miniprogram-dir]
'use strict';

const assert = require('assert');
const fs = require('fs');
const path = require('path');

const root = path.resolve(process.argv[2] || path.join(__dirname, 'dist', 'miniprogram'));
const read = rel => fs.readFileSync(path.join(root, rel), 'utf8');

// --- static checks ---
const wxml = read('pages/notes/notes.wxml');
const pageJs = read('pages/notes/notes.js');
const csharpJs = read('generated/csharp.js');
assert.ok(wxml.includes('bindtap="Add"'), 'click binds C# @code handler');
assert.ok(wxml.includes('bindtap="ClearDone"'), 'click binds private async handler');
assert.ok(wxml.includes('bindinput="OnDraftInput"'), 'input binds handler');
assert.ok(wxml.includes('data-evt="Toggle" data-arg0="{{n.Id}}"'), 'loop event passes item id');
assert.ok(wxml.includes('data-evt="SetFilter" data-arg0="{{f.Kind}}"'), 'loop lambda lowers to __event dispatch');
assert.ok(wxml.includes('wx:for="{{__loop_0}}"') && wxml.includes('wx:for="{{__loop_1}}"'), 'C# foreach loops lowered to wrapper lists');
assert.ok(/wx:if="\{\{__tpl_cond_\d+\}\}"/.test(wxml), 'C# @if condition lowered to computed property');
assert.ok(/\{\{f\.__tpl_\d+\}\}/.test(wxml) && /\{\{n\.__tpl_\d+\}\}/.test(wxml), 'loop helper calls lowered to per-item computed fields');
assert.ok(wxml.includes('wx:key="Id"'), 'wx:key preserved');
assert.ok(!wxml.includes('@onclick') && !wxml.includes('@('), 'no directives survive');
assert.ok(pageJs.includes('__rt.createPage(__component)'), 'page behavior generated from @code component');
assert.ok(csharpJs.includes('__exports["NotesMini.Pages.Notes"]'), '@code page component exported');
assert.ok(csharpJs.includes('class Notes_NoteView'), 'nested class emitted');
assert.ok(csharpJs.includes('class Notes_FilterView'), 'nested record emitted');
assert.ok(csharpJs.includes('class Notes'), 'component class emitted');
assert.ok(!fs.existsSync(path.join(__dirname, 'behavior')) && !fs.existsSync(path.join(__dirname, 'logic')), 'sample is pure @code markup, no separate JS/C# files');
assert.ok(csharpJs.includes('__view') && csharpJs.includes('"HasNotes"'), '@code public members exposed to view');

// --- deterministic wx storage stub so persistence can be asserted ---
const store = {};
global.wx = {
  setStorage(opts) { store[opts.key] = opts.data; if (opts.success) opts.success(); if (opts.complete) opts.complete(); },
  getStorage(opts) { if (Object.prototype.hasOwnProperty.call(store, opts.key)) { if (opts.success) opts.success({ data: store[opts.key] }); } else if (opts.fail) opts.fail({}); if (opts.complete) opts.complete(); },
  showToast(opts) { if (opts.complete) opts.complete(); },
};

let config = null;
global.Page = cfg => { config = cfg; };
require(path.join(root, 'pages', 'notes', 'notes.js'));
assert.ok(config, 'Page() registered');
const page = Object.create(config);
page.data = JSON.parse(JSON.stringify(config.data || {}));
page.setData = function (patch) { Object.assign(this.data, patch); };

const tick = () => new Promise(resolve => setTimeout(resolve, 0));

// Resolve the generated __tpl_N key bound to an element with the given class + direct interpolation.
function tplForClass(cls) {
  const re = new RegExp('class="' + cls + '"[^>]*>\\{\\{([^}]+)\\}\\}');
  const m = re.exec(wxml);
  assert.ok(m, 'missing template binding for .' + cls);
  return m[1];
}
const summaryKey = tplForClass('summary');
const condKey = /wx:if="\{\{([^}]+)\}\}"/.exec(wxml)[1];
const summary = () => page.data[summaryKey];

(async () => {
  page.onLoad({});
  await tick(); // let OnMount -> RestoreAsync settle

  assert.strictEqual(page.data.Title, 'Field Notes');
  assert.strictEqual(summary(), '0 条记录 · 0 条未完成');
  assert.strictEqual(page.data[condKey], true);
  assert.strictEqual(page.data.HasNotes, false);
  assert.deepStrictEqual(page.data.VisibleNotes, []);
  assert.strictEqual(page.data.Filters.length, 4);
  assert.strictEqual(page.data.__loop_0.length, 4);
  assert.strictEqual(page.data.__loop_0[0].Kind, 0);
  assert.ok(page.data.__loop_0[0].__tpl_3 === 'chip active', 'per-item helper class computed in C#');
  assert.strictEqual(page.data.__loop_0[0].__tpl_6, '全部 (0)');
  assert.deepStrictEqual(page.data.__loop_1, []);
  assert.ok(/^启动于 \d\d:\d\d:\d\d · 当前筛选：全部$/.test(page.data.Footer), 'DateTime formatting in C#: ' + page.data.Footer);
  assert.ok(page.data.Filters[0].Label === '全部' && page.data.Filters[2].Label === '缺陷');
  assert.ok(store['notes-mini.v1'] === undefined, 'nothing persisted before first note');

  // input -> [State] Draft wrapper
  page.OnDraftInput({ detail: { value: '修图表 #bug !2' } });
  assert.strictEqual(page.data.Draft, '修图表 #bug !2');

  // async Add: Regex + int.TryParse(out var) + record result + StringBuilder + Wx.SetStorage
  await page.Add({});
  assert.strictEqual(page.data.Draft, '');
  assert.strictEqual(page.data.HasNotes, true);
  assert.strictEqual(page.data.VisibleNotes.length, 1);
  const first = page.data.VisibleNotes[0];
  assert.strictEqual(first.Id, 1);
  assert.strictEqual(first.Title, '修图表 #bug');
  assert.strictEqual(first.Priority, 2);
  assert.strictEqual(first.Kind, 2);
  assert.strictEqual(first.Done, false);
  assert.ok(/^#1 · \d\d:\d\d:\d\d$/.test(first.Meta), 'Meta timestamp: ' + first.Meta);
  assert.strictEqual(summary(), '1 条记录 · 1 条未完成');
  assert.strictEqual(page.data[condKey], false);
  assert.strictEqual(page.data.Filters[0].Count, 1);
  assert.strictEqual(page.data.Filters[2].Count, 1);
  // lowered loop wrapper for notes: copied Id/Title/member + per-item computed fields
  assert.strictEqual(page.data.__loop_1.length, 1);
  const w = page.data.__loop_1[0];
  assert.strictEqual(w.Id, 1);
  assert.strictEqual(w.Title, '修图表 #bug');
  const vals = Object.keys(w).filter(k => k.startsWith('__tpl_')).map(k => w[k]);
  assert.ok(vals.includes('note'), 'row helper computed on loop wrapper');
  assert.ok(vals.includes('priority p2'), 'priority class helper computed on loop wrapper');
  assert.ok(vals.some(v => v === true), 'per-item @if condition computed on loop wrapper');
  assert.ok(store['notes-mini.v1'].includes('1|2|2|0|修图表 #bug'), 'persisted note format');

  // blank input is ignored
  await page.Add({});
  assert.strictEqual(page.data.VisibleNotes.length, 1);

  // second note, newest first, default priority 1
  page.OnDraftInput({ detail: { value: '写文档 #idea' } });
  await page.Add({});
  assert.strictEqual(page.data.VisibleNotes.length, 2);
  assert.strictEqual(page.data.VisibleNotes[0].Title, '写文档 #idea');
  assert.strictEqual(page.data.VisibleNotes[0].Kind, 1);
  assert.strictEqual(page.data.VisibleNotes[0].Priority, 1);
  assert.strictEqual(summary(), '2 条记录 · 2 条未完成');

  // loop lambda event Toggle(n.Id) lowers to __event dataset dispatch
  const toggled = page.__event({ currentTarget: { dataset: { evt: 'Toggle', arg0: '2' } }, detail: {} });
  await toggled;
  assert.strictEqual(page.data.VisibleNotes[0].Done, true);
  assert.strictEqual(summary(), '2 条记录 · 1 条未完成');
  const doneVals = Object.keys(page.data.__loop_1[0]).filter(k => k.startsWith('__tpl_')).map(k => page.data.__loop_1[0][k]);
  assert.ok(doneVals.includes('note done'), 'done row helper recomputed');

  // filter chip lambda event SetFilter(f.Kind) with string dataset -> int conversion
  page.__event({ currentTarget: { dataset: { evt: 'SetFilter', arg0: '1' } }, detail: {} });
  assert.strictEqual(page.data.Filters[1].ActiveClass, 'chip active');
  assert.strictEqual(page.data.VisibleNotes.length, 1);
  assert.strictEqual(page.data.VisibleNotes[0].Title, '写文档 #idea');
  assert.strictEqual(page.data.__loop_0[1].__tpl_3, 'chip active');
  assert.ok(page.data.Footer.endsWith('灵感'));

  page.__event({ currentTarget: { dataset: { evt: 'SetFilter', arg0: '0' } }, detail: {} });
  assert.strictEqual(page.data.VisibleNotes.length, 2);
  assert.strictEqual(page.data.Filters[0].ActiveClass, 'chip active');

  // ClearDone: LINQ filter + List rebuild + persistence
  await page.ClearDone({});
  assert.strictEqual(page.data.VisibleNotes.length, 1);
  assert.strictEqual(page.data.VisibleNotes[0].Title, '修图表 #bug');
  assert.strictEqual(summary(), '1 条记录 · 1 条未完成');
  assert.ok(!store['notes-mini.v1'].includes('写文档'), 'cleared note removed from storage');
  assert.ok(store['notes-mini.v1'].includes('1|2|2|0|修图表 #bug'));

  console.log('OK notes-mini verify.js: @code C# component (state/BCL/out var/async/events/persistence) passed');
  console.log('  ' + JSON.stringify({
    notes: page.data.VisibleNotes.length,
    summary: page.data.Summary,
    filters: page.data.Filters.map(f => f.Label + ':' + f.Count),
    storedBytes: store['notes-mini.v1'].length,
  }));
})().catch(err => { console.error(err); process.exit(1); });
