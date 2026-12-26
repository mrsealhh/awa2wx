using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class ComponentM3Tests : IDisposable
{
    private readonly string _tempDir;

    public ComponentM3Tests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-component-m3-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private static string RunNode(string workingDir, string script, params string[] args)
    {
        string scriptPath = Path.Combine(workingDir, "verify.js");
        File.WriteAllText(scriptPath, script, new UTF8Encoding(false));
        var psi = new ProcessStartInfo("node")
        {
            WorkingDirectory = workingDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("verify.js");
        foreach (string arg in args) psi.ArgumentList.Add(arg);
        using Process? process = Process.Start(psi);
        string stdout = process!.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit(30000);
        Assert.True(process.ExitCode == 0, $"Node failed ({process.ExitCode}):\n{stdout}\n{stderr}");
        return stdout.Trim();
    }

    private string WriteProject(Dictionary<string, string> files)
    {
        string project = Path.Combine(_tempDir, "proj-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(project);
        foreach (var pair in files)
        {
            string path = Path.Combine(project, pair.Key.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, pair.Value, new UTF8Encoding(false));
        }
        return project;
    }

    private string BuildOutDir(string name)
    {
        string dir = Path.Combine(_tempDir, name);
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        return dir;
    }

    private static string ReadFile(BuildResult result, params string[] parts)
    {
        return File.ReadAllText(Path.Combine(new[] { result.OutputDirectory }.Concat(parts).ToArray()));
    }

    [Fact]
    public void Two_component_instances_keep_independent_csharp_state_in_real_runtime_stub()
    {
        const string config = """
            {
              "name": "cmp-instances",
              "preview": false,
              "csharp": { "sources": ["logic/Home.cs"] },
              "pages": [ { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home" } ]
            }
            """;
        const string homeCs = """
            namespace Demo;
            public sealed class Home
            {
                public string Last { get; set; } = "none";
                public void OnTap(string label) { Last = label; }
            }
            """;
        const string homeMarkup = """
            <div class="root">
                <Counter Label="A" @ontap="OnTap" />
                <Counter Label="B" @ontap="OnTap" />
                <text>@Last</text>
            </div>
            """;
        const string counterMarkup = """
            @namespace Demo.Components
            <div class="counter" @onclick="Tap">
                <text class="label">@Label</text>
                <text class="count">@Count</text>
            </div>
            @code {
                public string Label { get; set; } = "";
                public int Count { get; private set; }
                void Tap()
                {
                    Count = Count + 1;
                    TriggerEvent("tap", Label);
                }
            }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = homeMarkup,
            ["components/Counter.awaui"] = counterMarkup,
        });
        BuildResult result = Awa2WxCompiler.Build(project, BuildOutDir("out-instances"));
        string compJs = ReadFile(result, "miniprogram", "components", "counter", "counter.js");
        Assert.Contains("Component(__rt.createComponent(() => new __types[\"Demo.Components.Counter\"]()))", compJs);

        const string script = """
            const assert = require('assert');
            const path = require('path');
            const root = path.resolve('miniprogram');
            let compConfig = null;
            global.Component = cfg => { compConfig = cfg; };
            require(path.join(root, 'components', 'counter', 'counter.js'));
            assert.ok(compConfig, 'Component() registered');

            function makeHost(label, events) {
              const host = {
                data: JSON.parse(JSON.stringify(compConfig.data || {})),
                properties: { label },
                setData(patch) { Object.assign(this.data, patch); },
                triggerEvent(name, detail) { events.push([name, detail]); }
              };
              Object.assign(host, compConfig.methods);
              compConfig.lifetimes.attached.call(host);
              compConfig.lifetimes.ready.call(host);
              return host;
            }
            const aEvents = [];
            const bEvents = [];
            const a = makeHost('A', aEvents);
            const b = makeHost('B', bEvents);
            assert.strictEqual(a.data.Label, 'A');
            assert.strictEqual(b.data.Label, 'B');
            assert.strictEqual(a.data.Count, 0);
            assert.strictEqual(b.data.Count, 0);

            a.Tap({});
            a.Tap({});
            assert.strictEqual(a.data.Count, 2, 'first instance C# state increments independently');
            assert.strictEqual(b.data.Count, 0, 'second instance C# state is untouched');
            b.Tap({});
            assert.strictEqual(a.data.Count, 2);
            assert.strictEqual(b.data.Count, 1);
            assert.deepStrictEqual(aEvents, [['tap', 'A'], ['tap', 'A']]);
            assert.deepStrictEqual(bEvents, [['tap', 'B']], 'triggerEvent targets the owning mini-program instance');

            compConfig.properties.label.observer.call(a, 'AA');
            assert.strictEqual(a.data.Label, 'AA');
            assert.strictEqual(b.data.Label, 'B', 'prop observer on one instance does not mutate the other');

            compConfig.lifetimes.detached.call(a);
            b.Tap({});
            assert.strictEqual(b.data.Count, 2, 'detaching one instance keeps the other alive');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Async_component_event_lambdas_support_blocks_await_and_expression_forms()
    {
        const string config = """
            {
              "name": "cmp-async-lambda",
              "preview": false,
              "csharp": { "sources": ["logic/Home.cs"] },
              "pages": [ { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home" } ]
            }
            """;
        const string homeCs = """
            using System.Threading.Tasks;
            namespace Demo;
            public partial class Home
            {
                public string Picked { get; set; } = "none";
                public int Steps { get; private set; }
                public void OnPick(string value) { Picked = value; }
                public async Task PickAsync(string value)
                {
                    await Task.Delay(1);
                    Picked = value;
                    Steps = Steps + 1;
                }
            }
            """;
        const string homeMarkup = """
            <div class="root">
                <StatBadge Label="A" @onpick="async () => { await Task.Delay(1); OnPick('block-1'); await Task.Delay(1); OnPick('block-2'); }" />
                <StatBadge Label="B" @onpick="async () => await PickAsync('expr-await')" />
                <StatBadge Label="C" @onpick="async () => OnPick('expr-call')" />
                <StatBadge Label="D" @onpick="async () => { OnPick('no-await'); }" />
                <StatBadge Label="E" @onpick="(e) => PickAsync(e)" />
                <text>@Picked</text>
            </div>
            """;
        const string badgeMarkup = """
            @namespace Demo.Components
            <div class="badge"><text>@Label</text></div>
            @code {
                public string Label { get; set; } = "";
                void Tap() { TriggerEvent("pick", Label); }
            }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = homeMarkup,
            ["components/StatBadge.awaui"] = badgeMarkup,
        });
        BuildResult result = Awa2WxCompiler.Build(project, BuildOutDir("out-async-lambda"));
        string wxml = ReadFile(result, "miniprogram", "pages", "home", "home.wxml");
        Assert.Contains("bind:pick=\"__evt_c0\"", wxml);
        Assert.Contains("bind:pick=\"__evt_c1\"", wxml);
        Assert.Contains("bind:pick=\"__evt_c2\"", wxml);
        Assert.Contains("bind:pick=\"__evt_c3\"", wxml);
        Assert.Contains("bind:pick=\"__evt_c4\"", wxml);
        string csharpJs = ReadFile(result, "miniprogram", "generated", "csharp.js");
        Assert.Contains("\"__evt_c0\":[]", csharpJs);
        Assert.Contains("\"__evt_c1\":[]", csharpJs);
        Assert.Contains("\"__evt_c2\":[]", csharpJs);
        Assert.Contains("\"__evt_c3\":[]", csharpJs);
        Assert.Contains("\"__evt_c4\":[\"string\"]", csharpJs);

        const string script = """
            const assert = require('assert');
            const path = require('path');
            const root = path.resolve('miniprogram');
            (async () => {
              let pageConfig = null;
              global.Page = cfg => { pageConfig = cfg; };
              require(path.join(root, 'pages', 'home', 'home.js'));
              const page = Object.create(pageConfig);
              page.data = JSON.parse(JSON.stringify(pageConfig.data || {}));
              page.setData = function (patch) { Object.assign(this.data, patch); };
              page.onLoad({});
              const p0 = page.__evt_c0({});
              assert.ok(p0 && typeof p0.then === 'function', 'async block lambda returns a Promise');
              await p0;
              assert.strictEqual(page.data.Picked, 'block-2', 'async block runs multiple awaits and statements in order');
              const p1 = page.__evt_c1({});
              assert.ok(p1 && typeof p1.then === 'function', 'async expression await lambda returns a Promise');
              await p1;
              assert.strictEqual(page.data.Picked, 'expr-await');
              assert.strictEqual(page.data.Steps, 1);
              const p2 = page.__evt_c2({});
              assert.ok(p2 && typeof p2.then === 'function');
              await p2;
              assert.strictEqual(page.data.Picked, 'expr-call', 'async expression call is awaited/settled');
              const p3 = page.__evt_c3({});
              assert.ok(p3 && typeof p3.then === 'function', 'async keyword wrapper always returns a Promise');
              await p3;
              assert.strictEqual(page.data.Picked, 'no-await');
              const p4 = page.__evt_c4({ detail: 'param-task' });
              assert.ok(p4 && typeof p4.then === 'function', 'parameterized Task lambda wrapper returns a Promise');
              await p4;
              assert.strictEqual(page.data.Picked, 'param-task');
              assert.strictEqual(page.data.Steps, 2);
              console.log('ok');
            })().catch(err => { console.error(err); process.exit(1); });
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Parameterized_component_event_lambdas_infer_detail_types_and_run()
    {
        const string config = """
            {
              "name": "cmp-param-lambda",
              "preview": false,
              "csharp": { "sources": ["logic/Home.cs"] },
              "pages": [ { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home" } ]
            }
            """;
        const string homeCs = """
            namespace Demo;
            public sealed class GaugeItem
            {
                public string Name { get; set; } = "";
            }
            public partial class Home
            {
                public string Picked { get; set; } = "none";
                public int LastCount { get; set; } = -1;
                public bool Flag { get; set; }
                public string ItemName { get; set; } = "";
                public bool DoneSeen { get; set; }
                public void OnPick(string value) { Picked = value; }
                public void OnCount(int count) { LastCount = count; }
                public void OnFlag(bool flag) { Flag = flag; }
                public void OnItem(GaugeItem item) { ItemName = item.Name; }
                public void OnDone(object detail) { DoneSeen = detail != null; }
            }
            """;
        const string homeMarkup = """
            <div class="root">
                <Gauge Label="G" Count="@Count" Ready="true"
                    @onchange="(e) => OnCount(e)"
                    @onpick="e => OnPick(e)"
                    @onflag="(e) => { OnFlag(e); }"
                    @onitem="(e) => OnItem(e)"
                    @ondone="(e) => OnDone(e)" />
                <Gauge Label="H" Count="1" Ready="false" @onpick="(string e) => OnPick('typed:' + e)" />
            </div>
            """;
        const string gaugeMarkup = """
            @namespace Demo.Components
            <div class="gauge"><text>@Value</text></div>
            @code {
                public string Label { get; set; } = "";
                public int Count { get; set; }
                public bool Ready { get; set; }
                public string Value => Label + ":" + Count;
                void Fire()
                {
                    TriggerEvent("change", Count);
                    TriggerEvent("pick", Label);
                    TriggerEvent("flag", Ready);
                    TriggerEvent("item", new Demo.GaugeItem { Name = Label });
                    TriggerEvent("done");
                }
            }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = homeMarkup,
            ["components/Gauge.awaui"] = gaugeMarkup,
        });
        BuildResult result = Awa2WxCompiler.Build(project, BuildOutDir("out-param-lambda"));
        string wxml = ReadFile(result, "miniprogram", "pages", "home", "home.wxml");
        Assert.Contains("bind:change=\"__evt_c0\"", wxml);
        Assert.Contains("bind:pick=\"__evt_c1\"", wxml);
        Assert.Contains("bind:flag=\"__evt_c2\"", wxml);
        Assert.Contains("bind:item=\"__evt_c3\"", wxml);
        Assert.Contains("bind:done=\"__evt_c4\"", wxml);
        Assert.Contains("bind:pick=\"__evt_c5\"", wxml);
        Assert.DoesNotContain("@onpick", wxml);

        string csharpJs = ReadFile(result, "miniprogram", "generated", "csharp.js");
        Assert.Contains("\"__evt_c0\":[\"int\"]", csharpJs);
        Assert.Contains("\"__evt_c1\":[\"string\"]", csharpJs);
        Assert.Contains("\"__evt_c2\":[\"bool\"]", csharpJs);
        Assert.Contains("\"__evt_c3\":[\"GaugeItem\"]", csharpJs);
        Assert.Contains("\"__evt_c4\":[\"object\"]", csharpJs);
        Assert.Contains("\"__evt_c5\":[\"string\"]", csharpJs);

        const string script = """
            const assert = require('assert');
            const path = require('path');
            const root = path.resolve('miniprogram');
            let pageConfig = null;
            global.Page = cfg => { pageConfig = cfg; };
            require(path.join(root, 'pages', 'home', 'home.js'));
            const page = Object.create(pageConfig);
            page.data = JSON.parse(JSON.stringify(pageConfig.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});

            page.__evt_c0({ detail: 9 });
            assert.strictEqual(page.data.LastCount, 9, 'int detail adapted for string/inferred int param');
            page.__evt_c0({ detail: '12' });
            assert.strictEqual(page.data.LastCount, 12, 'numeric string detail coerced to int');
            page.__evt_c1({ detail: { value: 'abc' } });
            assert.strictEqual(page.data.Picked, 'abc', 'string detail adapted from detail.value');
            page.__evt_c2({ detail: true });
            assert.strictEqual(page.data.Flag, true, 'bool detail adapted');
            page.__evt_c3({ detail: { Name: 'N' } });
            assert.strictEqual(page.data.ItemName, 'N', 'source class detail passed through as JSON object');
            page.__evt_c4({});
            assert.strictEqual(page.data.DoneSeen, true, 'payload-less event passes an object');
            page.__evt_c5({ detail: 'z' });
            assert.strictEqual(page.data.Picked, 'typed:z', 'explicit matching lambda parameter type accepted');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Rejects_unresolvable_or_ambiguous_component_event_detail_types_with_line_numbers()
    {
        const string config = """
            {
              "name": "cmp-param-errors",
              "preview": false,
              "csharp": { "sources": ["logic/Home.cs"] },
              "pages": [ { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home" } ]
            }
            """;
        const string homeCs = """
            namespace Demo;
            public partial class Home
            {
                public void OnPick(object value) { }
            }
            """;

        string BuildError(string componentMarkup, string pageMarkup, string outName)
        {
            string project = WriteProject(new Dictionary<string, string>
            {
                ["awa2wx.json"] = config,
                ["logic/Home.cs"] = homeCs,
                ["pages/Home.awaui"] = pageMarkup,
                ["components/Widget.awaui"] = componentMarkup,
            });
            return Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, BuildOutDir(outName))).Message;
        }

        string baseComponent = "@namespace Demo.Components\n<div class=\"w\"><text>@Label</text></div>\n@code { public string Label { get; set; } = \"\"; public int Count { get; set; } void Go() { TriggerEvent(\"pick\", Label); } }\n";
        string basePage = "<div>\n  <Widget Label=\"x\" @on{0}=\"{1}\" />\n</div>";

        string unknown = BuildError(baseComponent, string.Format(basePage, "mystery", "(e) => OnPick(e)"), "err-unknown");
        Assert.Contains("Cannot infer the event detail type", unknown);
        Assert.Contains("pages/Home.awaui:2", unknown);
        Assert.Contains("not triggered via TriggerEvent", unknown);

        string ambiguousComponent = "@namespace Demo.Components\n<div class=\"w\"><text>@Label</text></div>\n@code { public string Label { get; set; } = \"\"; public int Count { get; set; } void Go() { TriggerEvent(\"mix\", Label); TriggerEvent(\"mix\", Count); } }\n";
        string ambiguous = BuildError(ambiguousComponent, string.Format(basePage, "mix", "(e) => OnPick(e)"), "err-ambiguous");
        Assert.Contains("multiple payload types", ambiguous);
        Assert.Contains("pages/Home.awaui:2", ambiguous);
        Assert.Contains("string", ambiguous);
        Assert.Contains("int", ambiguous);

        string mixedComponent = "@namespace Demo.Components\n<div class=\"w\"><text>@Label</text></div>\n@code { public string Label { get; set; } = \"\"; void Go() { TriggerEvent(\"mix\", Label); TriggerEvent(\"mix\"); } }\n";
        string mixed = BuildError(mixedComponent, string.Format(basePage, "mix", "(e) => OnPick(e)"), "err-mixed");
        Assert.Contains("both payload and payload-less events", mixed);
        Assert.Contains("pages/Home.awaui:2", mixed);

        string arrayComponent = "@namespace Demo.Components\n<div class=\"w\"><text>@Label</text></div>\n@code { public string Label { get; set; } = \"\"; void Go() { TriggerEvent(\"items\", new int[] { 1, 2 }); } }\n";
        string unsupported = BuildError(arrayComponent, string.Format(basePage, "items", "(e) => OnPick(e)"), "err-unsupported");
        Assert.Contains("not supported as a component event detail type", unsupported);
        Assert.Contains("pages/Home.awaui:2", unsupported);

        string dynamicNameComponent = "@namespace Demo.Components\n<div class=\"w\"><text>@Label</text></div>\n@code { public string Label { get; set; } = \"\"; void Go(string name) { TriggerEvent(name, Label); } }\n";
        string dynamicName = BuildError(dynamicNameComponent, string.Format(basePage, "pick", "(e) => OnPick(e)"), "err-dynamicname");
        Assert.Contains("non-literal event name", dynamicName);
        Assert.Contains("pages/Home.awaui:2", dynamicName);

        string mismatch = BuildError(baseComponent, string.Format(basePage, "pick", "(int e) => OnPick(e)"), "err-mismatch");
        Assert.Contains("does not match the inferred detail type 'string'", mismatch);
        Assert.Contains("pages/Home.awaui:2", mismatch);

        string twoParams = BuildError(baseComponent, string.Format(basePage, "pick", "(a, b) => OnPick(a)"), "err-2params");
        Assert.Contains("more than one parameter", twoParams);
        Assert.Contains("pages/Home.awaui:2", twoParams);

        string loopCapture = BuildError(baseComponent,
            "@namespace Demo\n<div>\n  @foreach (var item in Items)\n  {\n    <Widget Label=\"@item\" @onpick=\"() => OnPick(item)\" />\n  }\n</div>\n@code { public System.Collections.Generic.List<string> Items { get; set; } = new System.Collections.Generic.List<string>(); }\n",
            "err-loop");
        Assert.Contains("references @foreach iteration variable 'item'", loopCapture);
        Assert.Contains("pages/Home.awaui:5", loopCapture);
    }

    [Fact]
    public void Slot_fallback_content_emits_wxml_and_renders_in_preview()
    {
        const string config = """
            {
              "name": "cmp-slot-fallback",
              "preview": true,
              "csharp": { "sources": ["logic/Home.cs"] },
              "pages": [ { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home", "styleSheet": "styles/theme.css" } ]
            }
            """;
        const string homeCs = """
            namespace Demo;
            public sealed class Home
            {
                public int Count { get; set; } = 2;
            }
            """;
        const string homeMarkup = """
            <div class="root">
                <Card Title="Plain" />
                <Card Title="Filled">
                    <text slot="header" class="custom-head">Custom Head</text>
                    <text class="custom-body">Custom Body @Count</text>
                </Card>
            </div>
            """;
        const string cardMarkup = """
            @namespace Demo.Components
            <div class="card">
                <div class="card-head"><slot name="header"><text class="fb-head">Default @Title</text></slot></div>
                <div class="card-body"><slot><text class="fb-body">Empty Body</text></slot></div>
            </div>
            @code {
                public string Title { get; set; } = "";
            }
            """;
        const string themeCss = """
            .root { color: #222; }
            .card { border: 1px solid #ddd; }
            .fb-head { font-weight: 700; }
            .fb-body { color: #777; }
            .custom-head { color: #111; }
            .custom-body { color: #333; }
            .unused-rule { display: none; }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = homeMarkup,
            ["components/Card.awaui"] = cardMarkup,
            ["styles/theme.css"] = themeCss,
        });
        BuildResult result = Awa2WxCompiler.Build(project, BuildOutDir("out-slot-fallback"));
        string cardWxml = ReadFile(result, "miniprogram", "components", "card", "card.wxml");
        Assert.Contains("<slot name=\"header\">", cardWxml);
        Assert.Contains("<text class=\"fb-head\">Default {{Title}}</text>", cardWxml);
        Assert.Contains("</slot>", cardWxml);
        Assert.Contains("<slot>", cardWxml);
        Assert.Contains("<text class=\"fb-body\">Empty Body</text>", cardWxml);
        string cardJson = ReadFile(result, "miniprogram", "components", "card", "card.json");
        using (JsonDocument doc = JsonDocument.Parse(cardJson))
        {
            Assert.True(doc.RootElement.GetProperty("options").GetProperty("multipleSlots").GetBoolean());
        }
        string cardWxss = ReadFile(result, "miniprogram", "components", "card", "card.wxss");
        Assert.Contains(".fb-head", cardWxss);
        Assert.Contains(".fb-body", cardWxss);
        Assert.DoesNotContain(".unused-rule", cardWxss);
        string pageWxml = ReadFile(result, "miniprogram", "pages", "home", "home.wxml");
        Assert.Contains("<card title=\"Plain\"></card>", pageWxml);
        Assert.Contains("<text slot=\"header\" class=\"custom-head\">Custom Head</text>", pageWxml);

        string previewDir = result.PreviewDirectory!;
        string templates = File.ReadAllText(Path.Combine(previewDir, "templates.js"));
        Assert.Contains("fb-head", templates);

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

            const hosts = walk(rootEl, []).filter(n => n.getAttribute('data-component') === 'card');
            assert.strictEqual(hosts.length, 2, 'preview renders both card instances');
            assert.strictEqual(textOf(hosts[0], 'fb-head'), 'Default Plain', 'named slot fallback rendered with component scope when parent passes no named child');
            assert.strictEqual(textOf(hosts[0], 'fb-body'), 'Empty Body', 'default slot fallback rendered when parent passes no children');
            assert.strictEqual(textOf(hosts[0], 'custom-head'), '', 'no parent header in first card');
            assert.strictEqual(textOf(hosts[1], 'custom-head'), 'Custom Head', 'parent named slot replaces named fallback');
            assert.strictEqual(textOf(hosts[1], 'custom-body'), 'Custom Body 2', 'parent default children replace default fallback');
            assert.strictEqual(textOf(hosts[1], 'fb-head'), '', 'fallback header not rendered when overridden');
            assert.strictEqual(textOf(hosts[1], 'fb-body'), '', 'fallback body not rendered when overridden');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script, previewDir));
    }

    [Fact]
    public void Component_dynamic_class_literals_are_retained_in_wxss()
    {
        const string config = """
            {
              "name": "cmp-dynamic-css",
              "preview": false,
              "csharp": { "sources": ["logic/Home.cs"] },
              "pages": [ { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home", "styleSheet": "styles/theme.css" } ]
            }
            """;
        const string homeCs = """
            namespace Demo;
            public sealed class Home
            {
                public bool Ready { get; set; } = true;
            }
            """;
        const string homeMarkup = "<div class=\"root\"><ToneChip Ready=\"@Ready\" /><text>@Ready</text></div>";
        const string toneMarkup = """
            @namespace Demo.Components
            <div class="tone @ToneClass"><text class="tone-label">@Label</text></div>
            @code {
                public bool Ready { get; set; }
                public string Label => "ToneLabel";
                public string ToneClass => Ready ? "tone-on" : "tone-off";
            }
            """;
        const string themeCss = """
            .root { color: #111; }
            .tone { padding: 4px; }
            .tone-on { color: #0a0; }
            .tone-off { color: #a00; }
            .tone-label { font-weight: 700; }
            .never-used { display: none; }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = homeMarkup,
            ["components/ToneChip.awaui"] = toneMarkup,
            ["styles/theme.css"] = themeCss,
        });
        BuildResult result = Awa2WxCompiler.Build(project, BuildOutDir("out-dynamic-css"));
        string wxss = ReadFile(result, "miniprogram", "components", "tone-chip", "tone-chip.wxss");
        Assert.Contains(".tone-on", wxss);
        Assert.Contains(".tone-off", wxss);
        Assert.Contains(".tone-label", wxss);
        Assert.DoesNotContain(".never-used", wxss);
        Assert.DoesNotContain(".root", wxss);
    }
}
