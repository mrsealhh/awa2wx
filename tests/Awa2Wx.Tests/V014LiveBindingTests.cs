using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class V014LiveBindingTests : IDisposable
{
    private readonly string _tempDir;

    public V014LiveBindingTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-v014-live-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private string WriteProject(Dictionary<string, string> files)
    {
        string project = Path.Combine(_tempDir, "proj");
        if (Directory.Exists(project)) Directory.Delete(project, recursive: true);
        Directory.CreateDirectory(project);
        foreach (var pair in files)
        {
            string path = Path.Combine(project, pair.Key.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, pair.Value, new UTF8Encoding(false));
        }
        return project;
    }

    private static string ReadFile(BuildResult result, params string[] parts)
    {
        return File.ReadAllText(Path.Combine(result.MiniProgramDirectory, Path.Combine(parts)));
    }

    private string RunNodeIn(string workingDir, string script, params string[] args)
    {
        string scriptPath = Path.Combine(workingDir, "test-" + Guid.NewGuid().ToString("N") + ".js");
        File.WriteAllText(scriptPath, script, new UTF8Encoding(false));
        var psi = new ProcessStartInfo("node")
        {
            WorkingDirectory = workingDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add(scriptPath);
        foreach (string arg in args) psi.ArgumentList.Add(arg);
        using Process? process = Process.Start(psi);
        string stdout = process!.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit(30000);
        Assert.True(process.ExitCode == 0, $"Node failed ({process.ExitCode}):\nSTDOUT:\n{stdout}\nSTDERR:\n{stderr}");
        return stdout.Trim();
    }

    private string RunNodeBuild(BuildResult result, string script)
    {
        return RunNodeIn(_tempDir, script, result.MiniProgramDirectory);
    }

    [Fact]
    public void State_notifies_only_on_change_and_batches_and_nests()
    {
        string dir = Path.Combine(_tempDir, "state-runtime");
        Directory.CreateDirectory(Path.Combine(dir, "runtime"));
        File.WriteAllText(Path.Combine(dir, "runtime", "awa2wx-runtime.js"), TemplateAssets.Read("csharp-runtime.js"), new UTF8Encoding(false));
        const string script = """
            const assert = require('assert');
            const rt = require('./runtime/awa2wx-runtime.js');

            const s = new rt.State(1);
            let events = [];
            const unsubscribe = s.__subscribe((value, oldValue) => events.push([value, oldValue]));

            assert.strictEqual(s.Peek(), 1);
            assert.strictEqual(events.length, 0, 'reading/Peek must not notify');
            s.Value = 1;
            s.Set(1);
            s.Update(x => x);
            assert.strictEqual(events.length, 0, 'setting an equal primitive value must not notify');

            s.Value = 2;
            assert.deepStrictEqual(events, [[2, 1]], 'single change notifies synchronously once');
            s.Update(x => x * 3);
            assert.deepStrictEqual(events[1], [6, 2]);
            assert.strictEqual(rt.toPlain(s), 6);
            s.Set(4);
            assert.deepStrictEqual(events[2], [4, 6]);
            assert.strictEqual(s.Peek(), 4);
            assert.strictEqual(events.length, 3);

            const obj = { a: 1 };
            s.Value = obj;
            assert.strictEqual(events.length, 4);
            s.Value = obj;
            assert.strictEqual(events.length, 4, 'same object reference must not notify');
            s.Value = { a: 1 };
            assert.strictEqual(events.length, 5, 'new object reference notifies');

            const nanState = new rt.State(NaN);
            let nanEvents = 0;
            nanState.__subscribe(() => { nanEvents++; });
            nanState.Value = NaN;
            nanState.Set(NaN);
            assert.strictEqual(nanEvents, 0, 'NaN -> NaN is not a change');
            nanState.Value = 5;
            assert.strictEqual(nanEvents, 1);
            nanState.Value = NaN;
            assert.strictEqual(nanEvents, 2, '5 -> NaN is a change');

            events = [];
            s.Value = obj;
            assert.strictEqual(events.length, 1);
            const nested = rt.batch(() => {
              s.Value = 10;
              s.Value = 11;
              rt.batch(() => {
                s.Value = 12;
                s.Set(13);
              });
              assert.strictEqual(events.length, 1, 'no notification during an active batch');
              s.Value = 14;
              return 'batch-result';
            });
            assert.strictEqual(nested, 'batch-result', 'batch returns callback result');
            assert.strictEqual(events.length, 2, 'nested batch coalesces into one notification');
            assert.deepStrictEqual(events[1], [14, obj], 'coalesced notification reports first old and final new value');

            s.Value = obj;
            events = [];
            rt.batch(() => {
              s.Value = 99;
              s.Value = obj;
            });
            assert.strictEqual(events.length, 0, 'batch returning to original value emits no net notification');

            unsubscribe();
            s.Value = 123;
            assert.strictEqual(events.length, 0, 'unsubscribe stops notifications');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNodeIn(dir, script));
    }

    [Fact]
    public void Live_store_prop_resolves_owner_page_refreshes_both_hosts_and_replaces_on_parent_event()
    {
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "live-basic",
                  "preview": false,
                  "csharp": {
                    "usings": ["Demo"],
                    "sources": ["logic/Store.cs", "logic/Home.cs"]
                  },
                  "pages": [ { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home" } ]
                }
                """,
            ["logic/Store.cs"] = """
                using AwAUI.UI;
                namespace Demo;
                public sealed class Store
                {
                    public State<int> Count { get; } = new State<int>(1);
                    public void Inc() { Count.Value = Count.Value + 1; }
                }
                """,
            ["logic/Home.cs"] = """
                namespace Demo;
                public sealed class Home
                {
                    public Store Store { get; set; } = new Store();
                    public int Total => Store.Count.Value;
                    public void IncStore() { Store.Inc(); }
                    public void ReplaceStore()
                    {
                        Store = new Store();
                        Store.Count.Value = 100;
                    }
                }
                """,
            ["pages/Home.awaui"] = """
                <div class="root">
                    <text class="total">@Total</text>
                    <StoreView Store="Store" Label="Live" />
                </div>
                """,
            ["components/StoreView.awaui"] = """
                @namespace Demo.Components
                <div class="box">
                    <text class="count">@(Store.Count.Value)</text>
                    <text class="label">@Label</text>
                    <GrandView Store="Store" />
                </div>
                @code {
                    public Store Store { get; set; } = new Store();
                    public string Label { get; set; } = "";
                }
                """,
            ["components/GrandView.awaui"] = """
                @namespace Demo.Components
                <div class="grand">
                    <text class="grand-count">@(Store.Count.Value)</text>
                </div>
                @code {
                    public Store Store { get; set; } = new Store();
                }
                """,
        });

        BuildResult result = Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out-basic"));
        string wxml = ReadFile(result, "pages", "home", "home.wxml");
        Assert.Contains("store=\"__awa2wx_live__:Store\"", wxml);
        Assert.Contains("label=\"Live\"", wxml);
        Assert.Contains("store=\"__awa2wx_live__:Store\"", ReadFile(result, "components", "store-view", "store-view.wxml"));
        string csharpJs = ReadFile(result, "generated", "csharp.js");
        Assert.Contains("StoreView.__props = [{\"name\":\"Store\",\"type\":\"Store\",\"live\":true},{\"name\":\"Label\",\"type\":\"string\"}]", csharpJs);

        const string script = """
            const assert = require('assert');
            const fs = require('fs');
            const path = require('path');
            const root = process.argv[2];

            let pageConfig = null;
            global.Page = cfg => { pageConfig = cfg; };
            require(path.join(root, 'pages', 'home', 'home.js'));
            let componentConfig = null;
            global.Component = cfg => { componentConfig = cfg; };
            require(path.join(root, 'components', 'store-view', 'store-view.js'));
            let grandConfig = null;
            global.Component = cfg => { grandConfig = cfg; };
            require(path.join(root, 'components', 'grand-view', 'grand-view.js'));

            const componentWxml = fs.readFileSync(path.join(root, 'components', 'store-view', 'store-view.wxml'), 'utf8');
            const countKey = /class="count">\{\{([^}]+)\}\}/.exec(componentWxml)[1];
            const labelKey = /class="label">\{\{([^}]+)\}\}/.exec(componentWxml)[1];
            const grandWxml = fs.readFileSync(path.join(root, 'components', 'grand-view', 'grand-view.wxml'), 'utf8');
            const grandCountKey = /class="grand-count">\{\{([^}]+)\}\}/.exec(grandWxml)[1];

            let pageSetCalls = 0;
            const page = Object.create(pageConfig);
            page.data = JSON.parse(JSON.stringify(pageConfig.data || {}));
            page.setData = function (patch) { pageSetCalls++; Object.assign(this.data, patch); };
            page.onLoad({});
            const pageComp = page.__awa2wxComponent;
            assert.ok(pageComp, 'page host registers its C# component');
            assert.strictEqual(page.data.Total, 1);
            assert.ok(typeof componentConfig.properties.store.observer === 'function');
            assert.ok(typeof componentConfig.properties.label.observer === 'function');

            function makeHost(properties, owner, config) {
              config = config || componentConfig;
              const host = {
                properties: properties,
                data: JSON.parse(JSON.stringify(config.data || {})),
                setDataCount: 0,
                setData: function (patch) { this.setDataCount++; Object.assign(this.data, patch); },
                selectOwnerComponent: function () { return typeof owner === 'function' ? owner() : owner; }
              };
              config.lifetimes.attached.call(host);
              if (config.lifetimes.ready) config.lifetimes.ready.call(host);
              return host;
            }

            // 1) live object resolution from owner page + normal string prop not misdetected.
            const child = makeHost({ store: '__awa2wx_live__:Store', label: '__awa2wx_live__:Store' }, page);
            const childComp = child.__awa2wxComponent;
            assert.ok(childComp, 'child host has C# component');
            assert.strictEqual(childComp.Store, pageComp.Store, 'child Store is the owner live C# object');
            assert.strictEqual(childComp.Label, '__awa2wx_live__:Store', 'string prop keeps token-like literal text');
            assert.strictEqual(child.data[countKey], 1);
            assert.strictEqual(child.data[labelKey], '__awa2wx_live__:Store');
            assert.ok(!Object.prototype.hasOwnProperty.call(child.data, 'store'), 'live prop omitted from view data');
            assert.ok(!Object.prototype.hasOwnProperty.call(child.data, 'Store'), 'live prop omitted from view data');

            // Nested owner chain: grandchild resolves Store through its parent component host.
            const grand = makeHost({ store: '__awa2wx_live__:Store' }, function () { return child; }, grandConfig);
            const grandComp = grand.__awa2wxComponent;
            assert.strictEqual(grandComp.Store, pageComp.Store, 'nested grandchild resolves the same live Store');
            assert.strictEqual(grand.data[grandCountKey], 1);

            // 2) state mutation inside a parent event refreshes both page and child views.
            const beforeChildSync = child.setDataCount;
            const beforeGrandSync = grand.setDataCount;
            const beforePageSync = pageSetCalls;
            page.IncStore({});
            assert.strictEqual(page.data.Total, 2, 'page view refreshed from parent event');
            assert.strictEqual(child.data[countKey], 2, 'child view refreshed from shared State');
            assert.strictEqual(grand.data[grandCountKey], 2, 'nested grandchild view refreshed from shared State');
            assert.ok(pageSetCalls > beforePageSync && child.setDataCount > beforeChildSync && grand.setDataCount > beforeGrandSync);

            // 3) direct State mutation (no event, no Invalidate) refreshes all hosts.
            pageComp.Store.Count.Value = 7;
            assert.strictEqual(page.data.Total, 7);
            assert.strictEqual(child.data[countKey], 7);
            assert.strictEqual(grand.data[grandCountKey], 7);

            // 4) parent replaces its store instance: child and nested grandchild props follow and refresh.
            const oldStore = pageComp.Store;
            page.ReplaceStore({});
            assert.notStrictEqual(pageComp.Store, oldStore);
            assert.strictEqual(page.data.Total, 100);
            assert.strictEqual(childComp.Store, pageComp.Store, 'child Store updated to replaced parent Store instance');
            assert.strictEqual(grandComp.Store, pageComp.Store, 'nested grandchild Store updated to replaced instance');
            assert.strictEqual(child.data[countKey], 100, 'child view refreshed after Store replacement');
            assert.strictEqual(grand.data[grandCountKey], 100, 'nested grandchild view refreshed after Store replacement');
            pageComp.Store.Count.Value = 101;
            assert.strictEqual(page.data.Total, 101);
            assert.strictEqual(child.data[countKey], 101, 'child re-subscribed to replacement Store State');
            assert.strictEqual(grand.data[grandCountKey], 101, 'nested grandchild re-subscribed to replacement Store State');

            // 5) detached child stops refreshing and unregisters its live binding.
            componentConfig.lifetimes.detached.call(child);
            const detachedSyncs = child.setDataCount;
            pageComp.Store.Count.Value = 102;
            assert.strictEqual(page.data.Total, 102);
            assert.strictEqual(child.data[countKey], 101, 'detached child no longer receives State refreshes');
            assert.strictEqual(child.setDataCount, detachedSyncs);

            // 6) unresolved live owner/path warns clearly and keeps the existing C# value.
            const warnings = [];
            const originalWarn = console.warn;
            console.warn = function () { warnings.push(Array.prototype.slice.call(arguments).join(' ')); };
            const badChild = makeHost({ store: '__awa2wx_live__:Missing', label: 'x' }, page);
            const orphan = makeHost({ store: '__awa2wx_live__:Store', label: 'y' }, null);
            console.warn = originalWarn;
            const badComp = badChild.__awa2wxComponent;
            assert.notStrictEqual(badComp.Store, pageComp.Store, 'unresolved path does not replace existing value');
            assert.strictEqual(badComp.Store.Count.Value, 1, 'constructor default Store value is preserved');
            assert.ok(warnings.some(w => w.includes('StoreView') && w.includes('Store') && w.includes('Missing')), 'missing path warning: ' + warnings.join('\n'));
            assert.ok(warnings.some(w => w.includes('StoreView') && w.includes('Store') && w.includes('owner component not found')), 'missing owner warning: ' + warnings.join('\n'));
            assert.notStrictEqual(orphan.__awa2wxComponent.Store, pageComp.Store);

            console.log('ok');
            """;
        Assert.Equal("ok", RunNodeBuild(result, script));
    }

    [Fact]
    public void Template_lowered_page_emits_live_tokens_for_live_props_only()
    {
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "live-template",
                  "preview": false,
                  "csharp": {
                    "usings": ["Demo"],
                    "sources": ["logic/Store.cs"]
                  },
                  "pages": [ { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home" } ]
                }
                """,
            ["logic/Store.cs"] = """
                using AwAUI.UI;
                namespace Demo;
                public sealed class Store
                {
                    public State<int> Count { get; } = new State<int>(1);
                }
                """,
            ["pages/Home.awaui"] = """
                @namespace Demo
                <div class="root">
                    <StoreView Store="@Store" Label="Store" />
                    <StoreView Store="@(Store)" Label="__awa2wx_live__:Store" />
                    <StoreView Store="Store" Label="@Title" />
                </div>
                @code {
                    public Store Store { get; set; } = new Store();
                    public string Title => "hello";
                }
                """,
            ["components/StoreView.awaui"] = """
                @namespace Demo.Components
                <div class="box">
                    <text class="count">@(Store.Count.Value)</text>
                    <text class="label">@Label</text>
                </div>
                @code {
                    public Store Store { get; set; } = new Store();
                    public string Label { get; set; } = "";
                }
                """,
        });

        BuildResult result = Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out-template"));
        string wxml = ReadFile(result, "pages", "home", "home.wxml");
        int tokenCount = 0;
        for (int i = 0; i < wxml.Length; i++)
        {
            if (string.CompareOrdinal(wxml, i, "store=\"__awa2wx_live__:Store\"", 0, "store=\"__awa2wx_live__:Store\"".Length) == 0)
            {
                tokenCount++;
                i += "store=\"__awa2wx_live__:Store\"".Length - 1;
            }
        }
        Assert.Equal(3, tokenCount);
        Assert.Contains("label=\"Store\"", wxml);
        Assert.Contains("label=\"__awa2wx_live__:Store\"", wxml);
        Assert.Contains("label=\"{{Title}}\"", wxml);
        Assert.DoesNotContain("label=\"__awa2wx_live__:Store\"", ReadFile(result, "components", "store-view", "store-view.wxml"));

        const string script = """
            const assert = require('assert');
            const path = require('path');
            const root = process.argv[2];
            let pageConfig = null;
            global.Page = cfg => { pageConfig = cfg; };
            require(path.join(root, 'pages', 'home', 'home.js'));
            let componentConfig = null;
            global.Component = cfg => { componentConfig = cfg; };
            require(path.join(root, 'components', 'store-view', 'store-view.js'));

            const page = Object.create(pageConfig);
            page.data = JSON.parse(JSON.stringify(pageConfig.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            const pageComp = page.__awa2wxComponent;

            const child = {
              properties: { store: '__awa2wx_live__:Store', label: '__awa2wx_live__:Store' },
              data: JSON.parse(JSON.stringify(componentConfig.data || {})),
              setData: function (patch) { Object.assign(this.data, patch); },
              selectOwnerComponent: function () { return page; }
            };
            componentConfig.lifetimes.attached.call(child);
            assert.strictEqual(child.__awa2wxComponent.Store, pageComp.Store);
            assert.strictEqual(child.__awa2wxComponent.Label, '__awa2wx_live__:Store');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNodeBuild(result, script));
    }

    [Fact]
    public void Preview_shim_links_parent_page_and_child_component_state_refresh()
    {
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = """
                {
                  "name": "live-preview",
                  "preview": true,
                  "csharp": {
                    "usings": ["Demo"],
                    "sources": ["logic/Store.cs", "logic/Home.cs"]
                  },
                  "pages": [ { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home", "styleSheet": "styles/theme.css" } ]
                }
                """,
            ["logic/Store.cs"] = """
                using AwAUI.UI;
                namespace Demo;
                public sealed class Store
                {
                    public State<int> Count { get; } = new State<int>(1);
                    public void Inc() { Count.Value = Count.Value + 1; }
                }
                """,
            ["logic/Home.cs"] = """
                namespace Demo;
                public sealed class Home
                {
                    public Store Store { get; set; } = new Store();
                    public int Total => Store.Count.Value;
                }
                """,
            ["pages/Home.awaui"] = """
                <div class="root">
                    <text class="total">@Total</text>
                    <StoreView Store="Store" />
                </div>
                """,
            ["components/StoreView.awaui"] = """
                @namespace Demo.Components
                <div class="store-view">
                    <text class="count">@(Store.Count.Value)</text>
                    <div class="inc" @onclick="Inc">inc</div>
                    <div class="set" @onclick="Set">set</div>
                </div>
                @code {
                    public Store Store { get; set; } = new Store();
                    void Inc() { Store.Inc(); }
                    void Set() { Store.Count.Value = 20; }
                }
                """,
            ["styles/theme.css"] = ":root { --ink: #222; } .root { color: var(--ink); } .store-view { padding: 4px; }",
        });

        BuildResult result = Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out-preview"));
        Assert.NotNull(result.PreviewDirectory);
        string previewDir = result.PreviewDirectory!;

        const string script = """
            const assert = require('assert');
            const path = require('path');
            const previewDir = process.argv[2];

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
              if (!this.attributes.some(a => a.name === name)) this.attributes.push({ name: name, value: String(value) });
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
            function createText(value) { return { nodeType: 3, nodeValue: value }; }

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
            require(path.join(previewDir, 'templates.js'));
            require(path.join(previewDir, 'wxml-shim.js'));
            const wxml = window.__WXML;
            window.__previewRequire('pages/home/home.js');
            window.__AwauiPreview.start(wxml, rootEl, new URLSearchParams(''));

            function walk(el, out) {
              for (const child of el.childNodes || []) {
                if (child.nodeType === 1) { out.push(child); walk(child, out); }
              }
              return out;
            }
            function textOf(cls) {
              const nodes = walk(rootEl, []).filter(n => (' ' + n.className + ' ').includes(' ' + cls + ' '));
              return nodes.map(n => (n.childNodes || []).filter(c => c.nodeType === 3).map(c => c.nodeValue).join('')).join('|');
            }
            function click(cls) {
              const el = walk(rootEl, []).find(n => (' ' + n.className + ' ').includes(' ' + cls + ' '));
              assert.ok(el && el.listeners.click && el.listeners.click.length, 'click handler on .' + cls);
              el.listeners.click[0]({ stopPropagation() {} });
            }
            function assertText(total, count, label) {
              assert.strictEqual(textOf('total'), String(total), label + ': page total');
              assert.strictEqual(textOf('count'), String(count), label + ': component count');
            }

            assert.strictEqual(wxml.includes('store="__awa2wx_live__:Store"'), true, 'preview WXML has live token');
            assertText(1, 1, 'initial');

            click('inc');
            assertText(2, 2, 'after child @onclick event');

            click('set');
            assertText(20, 20, 'after direct State write in child event');

            window.__awauiPage.__awa2wxComponent.Store.Count.Value = 30;
            assertText(30, 30, 'after direct State write outside event');
            console.log('ok');
            """;
        string previewWorking = Path.Combine(_tempDir, "preview-run");
        Directory.CreateDirectory(previewWorking);
        Assert.Equal("ok", RunNodeIn(previewWorking, script, previewDir));
    }
}
