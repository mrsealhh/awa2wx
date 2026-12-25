// End-to-end regression for the C# -> JS Todo sample.
// Executes the generated page (which requires generated/csharp.js + awa2wx-runtime.js) with a Page() stub.
//   node samples/todo-mini/verify.js [generated-miniprogram-dir]
'use strict';

const assert = require('assert');
const fs = require('fs');
const path = require('path');

const root = path.resolve(process.argv[2] || path.join(__dirname, 'dist', 'miniprogram'));
const read = rel => fs.readFileSync(path.join(root, rel), 'utf8');

// --- static checks ---
const wxml = read('pages/todo/todo.wxml');
const wxss = read('pages/todo/todo.wxss');
const appWxss = read('app.wxss');
const pageJs = read('pages/todo/todo.js');
const csharpJs = read('generated/csharp.js');
assert.ok(wxml.includes('bindinput="OnNewTitleInput"'), 'input binds C# method');
assert.ok(wxml.includes('bindtap="AddTodo"'), 'click binds C# method');
assert.ok(wxml.includes('data-evt="ToggleTodo" data-arg0="{{item.Id}}"'), 'parameterized event uses dataset dispatch');
assert.ok(wxml.includes('wx:key="Id"'), 'wx:key preserves PascalCase property');
assert.ok(!wxml.includes('@onclick') && !wxml.includes('@('), 'no directives survive');
assert.ok(appWxss.includes('--amber: #d97706') && appWxss.includes('--bg: #f7f4ee'), 'C# sample tokens extracted');
assert.ok(wxss.includes('.todo-item') && wxss.includes('.todo-item.done') && wxss.includes('.filter-chip.active'), 'shared rules extracted');
assert.ok(pageJs.includes('__rt.createPage(__component)'), 'page behavior generated from component');
assert.ok(!fs.existsSync(path.join(__dirname, 'behavior')), 'sample intentionally has no handwritten JS behavior');
assert.ok(csharpJs.includes('class TodoPage') && csharpJs.includes('__exports["TodoMini.TodoPage"]'), 'C# class compiled to JS');

// --- execute generated page ---
let config = null;
global.Page = cfg => { config = cfg; };
require(path.join(root, 'pages', 'todo', 'todo.js'));
assert.ok(config, 'Page() registered');
const page = Object.create(config);
page.data = JSON.parse(JSON.stringify(config.data || {}));
page.setData = function (patch) { Object.assign(this.data, patch); };

page.onLoad();

function data() { return page.data; }
function evt(name, arg0) {
  const dataset = { evt: name };
  if (arg0 !== undefined) dataset.arg0 = arg0;
  page.__event({ currentTarget: { dataset }, detail: {} });
}

// initial data computed by C# getters (via compiled JS)
assert.strictEqual(data().TotalCount, 3);
assert.strictEqual(data().ActiveCount, 2);
assert.strictEqual(data().DoneCount, 1);
assert.strictEqual(data().Summary, '2 项待办 · 1 项已完成');
assert.strictEqual(data().VisibleItems.length, 3);
assert.deepStrictEqual(data().VisibleItems[0], { Id: 1, Title: '验证 C# → JS 编译产物', Done: false });
assert.strictEqual(data().NewTitle, '');
assert.strictEqual(data().Filter, 0);

// input binding: string param passed directly by created wrapper
page.OnNewTitleInput({ detail: { value: '  写一个新的 C# 方法  ' } });
assert.strictEqual(data().NewTitle, '  写一个新的 C# 方法  ');

// AddTodo trims the title (string.Trim -> runtime), adds item, clears input
page.AddTodo({});
assert.strictEqual(data().TotalCount, 4);
assert.strictEqual(data().ActiveCount, 3);
assert.strictEqual(data().Summary, '3 项待办 · 1 项已完成');
assert.strictEqual(data().NewTitle, '');
assert.strictEqual(data().VisibleItems[3].Title, '写一个新的 C# 方法');

// blank input is ignored (string.IsNullOrWhiteSpace)
page.OnNewTitleInput({ detail: { value: '   ' } });
page.AddTodo({});
assert.strictEqual(data().TotalCount, 4);

// WXML dataset values arrive as strings; runtime coerces using __methods metadata
evt('ToggleTodo', '2');
assert.strictEqual(data().DoneCount, 0);
assert.strictEqual(data().ActiveCount, 4);

// filters (0=all, 1=active, 2=done)
evt('SetFilter', '2');
assert.strictEqual(data().Filter, 2);
assert.strictEqual(data().VisibleItems.length, 0);
assert.strictEqual(data().EmptyText, '还没有已完成的事项');
evt('SetFilter', '1');
assert.strictEqual(data().Filter, 1);
assert.strictEqual(data().VisibleItems.length, 4);
evt('SetFilter', '0');
assert.strictEqual(data().VisibleItems.length, 4);

// remove item + clear done (for loop / List.RemoveAt / lambdas)
evt('RemoveTodo', '1');
assert.strictEqual(data().TotalCount, 3);
assert.strictEqual(data().VisibleItems.length, 3);
evt('ToggleTodo', '2');
assert.strictEqual(data().DoneCount, 1);
page.ClearDone({});
assert.strictEqual(data().TotalCount, 2);
assert.strictEqual(data().DoneCount, 0);
assert.strictEqual(data().Summary, '2 项待办 · 0 项已完成');

console.log('OK todo-mini verify.js: C# -> JS compiled page logic passed');
console.log('  ' + JSON.stringify({
  rows: data().VisibleItems.map(i => i.Title),
  summary: data().Summary,
  ids: data().VisibleItems.map(i => i.Id),
}));
