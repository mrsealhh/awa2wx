// Logic + static regression for the generated hello-mini starter.
//   node samples/hello-mini/verify.js [generated-miniprogram-dir]
'use strict';

const assert = require('assert');
const fs = require('fs');
const path = require('path');

const root = path.resolve(process.argv[2] || path.join(__dirname, 'dist', 'miniprogram'));
const read = rel => fs.readFileSync(path.join(root, rel), 'utf8');

const wxml = read('pages/hello/hello.wxml');
const wxss = read('pages/hello/hello.wxss');
const appWxss = read('app.wxss');

assert.ok(wxml.includes("class=\"{{dark ? 'root dark' : 'root'}}\""), 'dynamic theme class compiles');
assert.ok(wxml.includes('bindtap="Add"') && wxml.includes('bindtap="ToggleTheme"'), 'events compile');
assert.ok(wxml.includes('wx:if="{{count >= 3}}"'), 'conditional compiles');
assert.ok(!wxml.includes('@onclick') && !wxml.includes('@('), 'no directives survive');
assert.ok(appWxss.includes('--paper: #f7f4ee') && appWxss.includes('.root.dark'), 'token extraction works');
assert.ok(wxss.includes('.btn-primary') && wxss.includes('.hello'), 'shared + page WXSS present');

let config = null;
global.Page = cfg => { config = cfg; };
require(path.join(root, 'pages', 'hello', 'hello.js'));
assert.ok(config, 'Page() registered');

const page = Object.create(config);
page.data = JSON.parse(JSON.stringify(config.data || {}));
page.setData = function (patch) { Object.assign(this.data, patch); };

assert.strictEqual(page.data.count, 0);
assert.strictEqual(page.data.dark, false);
page.Add();
page.Add();
page.Add();
assert.strictEqual(page.data.count, 3);
page.ToggleTheme();
assert.strictEqual(page.data.dark, true);

console.log('OK hello-mini verify.js: static checks + Page logic passed');
