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

public sealed class ComponentBuildTests : IDisposable
{
    private readonly string _tempDir;

    public ComponentBuildTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-component-tests-" + Guid.NewGuid().ToString("N"));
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
        process.WaitForExit(20000);
        Assert.True(process.ExitCode == 0, $"Node failed ({process.ExitCode}):\n{stdout}\n{stderr}");
        return stdout.Trim();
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

    private string BuildOutDir(string name)
    {
        string dir = Path.Combine(_tempDir, name);
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        return dir;
    }

    [Fact]
    public void Builds_components_with_props_events_metadata_and_runtime_adaptation()
    {
        const string config = """
            {
              "name": "component-build",
              "preview": true,
              "csharp": { "sources": ["logic/Home.cs"] },
              "components": [
                { "markup": "components/StatBadge.awaui", "pageWxss": "styles/badge.wxss" }
              ],
              "pages": [
                { "name": "home", "title": "Home", "markup": "pages/Home.awaui", "styleSheet": "styles/theme.css", "pageWxss": "styles/page.wxss", "component": "Demo.Home" }
              ]
            }
            """;
        const string homeCs = """
            namespace Demo;
            public sealed class Home
            {
                public sealed class Payload
                {
                    public string Name { get; set; } = "";
                }
                public string Title => "Components";
                public int Count { get; set; } = 3;
                public string Picked { get; set; } = "none";
                public int LastCount { get; set; } = -1;
                public string PayloadName { get; set; } = "";
                public void OnPick(string label) { Picked = label; }
                public void OnChip(string label) { Picked = "chip:" + label; }
                public void Increment() { Count = Count + 1; }
                public void OnCount(int count) { LastCount = count; }
                public void OnPayload(Payload payload) { PayloadName = payload.Name; }
            }
            """;
        const string homeMarkup = """
            <div class="root">
                <text class="title">@Title</text>
                <StatBadge Label="Apple" Count="@Count" @onpick="OnPick" @oncount="OnCount" />
                <StatBadge Label="Pear" Count="5" @onpick="OnPick" />
                <Chip Label="All" Selected="true" @onselect="OnChip" />
                <div class="btn" @onclick="Increment">+1</div>
                <text class="picked">@Picked</text>
            </div>
            """;
        const string badgeMarkup = """
            @namespace Demo.Components

            <div class="badge @(Count >= 5 ? "hot" : "calm")" @onclick="Tap">
                <text class="badge-label">@Label</text>
                <text class="badge-count">@Count</text>
                <text class="badge-text">@Text</text>
                <input class="badge-input" value="@Label" @oninput="OnBadgeInput" />
            </div>

            @code {
                string _label = "?";
                public string Label
                {
                    get => _label;
                    set
                    {
                        _label = value;
                        LabelLen = value == null ? 0 : value.Length;
                    }
                }
                public int Count { get; set; }
                public int LabelLen { get; private set; }
                public bool Hot => Count >= 5;
                public string Text => Label + ":" + Count;
                public string State { get; private set; } = "new";
                public string LabelEcho { get; private set; } = "";

                public void OnBadgeInput(InputEvent e) { LabelEcho = e.Value ?? ""; }
                void Tap() { TriggerEvent("pick", Label); }
                void TapCount() { TriggerEvent("count", Count); }
                protected override void OnMount() { State = "mounted"; }
                protected override void OnUnmount() { State = "unmounted"; }
            }
            """;
        const string chipMarkup = """
            @namespace Demo.Components

            <div class="chip" @onclick="Tap">
                <text class="chip-label">@Label</text>
                <text class="chip-tone">@Tone</text>
            </div>

            @code {
                public string Label { get; set; } = "";
                public bool Selected { get; set; }
                public string Tone => Selected ? "on" : "off";
                void Tap() { TriggerEvent("select", Label); }
            }
            """;
        const string themeCss = """
            :root {
              --ink: #222;
              --card: #fff;
            }
            .root { color: var(--ink); }
            .badge { padding: 4px; background: var(--card); }
            .badge-label { font-weight: 700; }
            .hot { color: red; }
            .chip { padding: 2px; }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = homeMarkup,
            ["components/StatBadge.awaui"] = badgeMarkup,
            ["components/Chip.awaui"] = chipMarkup,
            ["styles/theme.css"] = themeCss,
            ["styles/page.wxss"] = ".root { padding: 8px; }",
            ["styles/badge.wxss"] = ".badge { border: 1px solid #222; }",
        });
        string outDir = BuildOutDir("out-main");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);

        PageBuildResult page = Assert.Single(result.Pages);
        Assert.Equal(3, page.Stats.Components);
        Assert.Contains("stat-badge", page.Stats.UsedComponents);
        Assert.Contains("chip", page.Stats.UsedComponents);

        string pageJsonText = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "home", "home.json"));
        using (JsonDocument doc = JsonDocument.Parse(pageJsonText))
        {
            JsonElement usingComponents = doc.RootElement.GetProperty("usingComponents");
            Assert.Equal("../../components/stat-badge/stat-badge", usingComponents.GetProperty("stat-badge").GetString());
            Assert.Equal("../../components/chip/chip", usingComponents.GetProperty("chip").GetString());
        }

        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "home", "home.wxml"));
        Assert.Contains("<stat-badge label=\"Apple\" count=\"{{Count}}\" bind:pick=\"OnPick\" bind:count=\"OnCount\"></stat-badge>", wxml);
        Assert.Contains("<stat-badge label=\"Pear\" count=\"{{5}}\" bind:pick=\"OnPick\"></stat-badge>", wxml);
        Assert.Contains("<chip label=\"All\" selected=\"{{true}}\" bind:select=\"OnChip\"></chip>", wxml);
        Assert.DoesNotContain("@on", wxml);

        foreach (string kebab in new[] { "stat-badge", "chip" })
        {
            string dir = Path.Combine(result.MiniProgramDirectory, "components", kebab);
            foreach (string ext in new[] { "wxml", "wxss", "js", "json" })
            {
                Assert.True(File.Exists(Path.Combine(dir, kebab + "." + ext)), $"missing {kebab}.{ext}");
            }
        }
        string badgeWxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "components", "stat-badge", "stat-badge.wxml"));
        Assert.Contains("class=\"badge {{", badgeWxml);
        Assert.Contains("{{Label}}", badgeWxml);
        Assert.Contains("{{Count}}", badgeWxml);
        Assert.Contains("{{Text}}", badgeWxml);
        Assert.Contains("bindtap=\"Tap\"", badgeWxml);
        Assert.Contains("bindinput=\"OnBadgeInput\"", badgeWxml);
        Assert.DoesNotContain("@onclick", badgeWxml);

        string badgeJs = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "components", "stat-badge", "stat-badge.js"));
        Assert.StartsWith("// AUTO-GENERATED", badgeJs);
        Assert.Contains("require(\"../../runtime/awa2wx-runtime.js\")", badgeJs);
        Assert.Contains("require(\"../../generated/csharp.js\")", badgeJs);
        Assert.Contains("Component(__rt.createComponent(() => new __types[\"Demo.Components.StatBadge\"]()))", badgeJs);
        string chipJs = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "components", "chip", "chip.js"));
        Assert.Contains("Component(__rt.createComponent(() => new __types[\"Demo.Components.Chip\"]()))", chipJs);

        string badgeJson = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "components", "stat-badge", "stat-badge.json"));
        using (JsonDocument doc = JsonDocument.Parse(badgeJson))
        {
            Assert.True(doc.RootElement.GetProperty("component").GetBoolean());
            Assert.Equal("apply-shared", doc.RootElement.GetProperty("styleIsolation").GetString());
            Assert.Empty(doc.RootElement.GetProperty("usingComponents").EnumerateObject());
        }

        string badgeWxss = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "components", "stat-badge", "stat-badge.wxss"));
        Assert.Contains(".badge", badgeWxss);
        Assert.Contains(".badge-label", badgeWxss);
        Assert.Contains("from styles/badge.wxss", badgeWxss);
        Assert.Contains("border: 1px solid #222", badgeWxss);
        string pageWxss = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "home", "home.wxss"));
        Assert.Contains(".root", pageWxss);
        Assert.Contains("padding: 8px", pageWxss);
        Assert.Contains("--ink: #222", File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "app.wxss")));

        string csharpJs = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "generated", "csharp.js"));
        Assert.Contains("StatBadge.__props = [{\"name\":\"Label\",\"type\":\"string\"},{\"name\":\"Count\",\"type\":\"int\"}]", csharpJs);
        Assert.Contains("Chip.__props = [{\"name\":\"Label\",\"type\":\"string\"},{\"name\":\"Selected\",\"type\":\"bool\"}]", csharpJs);
        Assert.Contains("__cs.emit(this,", csharpJs);
        Assert.Contains("__tpl_", csharpJs);

        Assert.NotNull(result.PreviewDirectory);
        Assert.Contains("awa-component", File.ReadAllText(Path.Combine(result.PreviewDirectory!, "wxml-shim.js")));
        Assert.Contains("stat-badge", File.ReadAllText(Path.Combine(result.PreviewDirectory!, "templates.js")));
        Assert.Contains("Components: 2 custom component(s)", File.ReadAllText(result.ReportPath));

        foreach (string rel in new[]
        {
            "components/stat-badge/stat-badge.js",
            "components/chip/chip.js",
            "pages/home/home.js",
            "generated/csharp.js",
            "runtime/awa2wx-runtime.js",
        })
        {
            var psi = new ProcessStartInfo("node", "--check \"" + Path.Combine(result.MiniProgramDirectory, rel) + "\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using Process process = Process.Start(psi)!;
            string err = process.StandardError.ReadToEnd();
            process.WaitForExit(10000);
            Assert.True(process.ExitCode == 0, $"node --check failed for {rel}: {err}");
        }

        const string script = """
            const assert = require('assert');
            const path = require('path');
            const root = path.resolve('miniprogram');

            // ---- parent page ----
            let pageConfig = null;
            global.Page = cfg => { pageConfig = cfg; };
            require(path.join(root, 'pages', 'home', 'home.js'));
            const page = Object.create(pageConfig);
            page.data = JSON.parse(JSON.stringify(pageConfig.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            assert.strictEqual(page.data.Count, 3);
            assert.strictEqual(page.data.Picked, 'none');
            page.OnPick({ detail: 'Apple' });
            assert.strictEqual(page.data.Picked, 'Apple');
            page.OnPick({ detail: { value: 'Pear' } });
            assert.strictEqual(page.data.Picked, 'Pear');
            page.OnPick({ detail: 12 });
            assert.strictEqual(page.data.Picked, '12');
            page.OnCount({ detail: 7 });
            assert.strictEqual(page.data.LastCount, 7);
            page.OnCount({ detail: { value: '9' } });
            assert.strictEqual(page.data.LastCount, 9);
            page.OnPayload({ detail: { Name: 'Bob' } });
            assert.strictEqual(page.data.PayloadName, 'Bob', 'object param receives e.detail');
            page.OnChip({ detail: 'All' });
            assert.strictEqual(page.data.Picked, 'chip:All');
            page.Increment({});
            assert.strictEqual(page.data.Count, 4);

            // ---- StatBadge component ----
            let compConfig = null;
            global.Component = cfg => { compConfig = cfg; };
            require(path.join(root, 'components', 'stat-badge', 'stat-badge.js'));
            assert.ok(compConfig, 'Component registered');
            assert.ok(compConfig.properties.label && compConfig.properties.count, 'props keys lowerCamelCase');
            assert.strictEqual(compConfig.properties.count.type, null);
            assert.strictEqual(typeof compConfig.properties.count.observer, 'function');
            assert.ok(!compConfig.methods.OnMount && !compConfig.methods.OnUnmount, 'lifecycles are not methods');

            const events = [];
            const inst = {
              data: JSON.parse(JSON.stringify(compConfig.data || {})),
              properties: { label: 'Apple', count: 3 },
              setData(patch) { Object.assign(this.data, patch); },
              triggerEvent(name, detail) { events.push([name, detail]); }
            };
            Object.assign(inst, compConfig.methods);
            compConfig.lifetimes.attached.call(inst);
            compConfig.lifetimes.ready.call(inst);
            assert.strictEqual(inst.data.Label, 'Apple');
            assert.strictEqual(inst.data.LabelLen, 5, 'custom property setter ran');
            assert.strictEqual(inst.data.Count, 3);
            assert.strictEqual(inst.data.Text, 'Apple:3');
            assert.strictEqual(inst.data.Hot, false);
            assert.strictEqual(inst.data.State, 'mounted', 'OnMount ran on ready');
            const tplKey = Object.keys(inst.data).find(k => k.startsWith('__tpl_'));
            assert.ok(tplKey, 'component template expression lowered');
            assert.strictEqual(inst.data[tplKey], 'calm');

            compConfig.properties.label.observer.call(inst, 'Pear');
            assert.strictEqual(inst.data.Label, 'Pear');
            assert.strictEqual(inst.data.LabelLen, 4, 'observer setter recomputes view');
            assert.strictEqual(inst.data.Text, 'Pear:3');

            compConfig.properties.count.observer.call(inst, 7);
            assert.strictEqual(inst.data.Count, 7);
            assert.strictEqual(inst.data.Hot, true);
            assert.strictEqual(inst.data.Text, 'Pear:7');
            assert.strictEqual(inst.data[tplKey], 'hot');

            compConfig.methods.OnBadgeInput.call(inst, { detail: { value: 'zzz' } });
            assert.strictEqual(inst.data.LabelEcho, 'zzz', 'InputEvent param adaptation inside component');

            inst.Tap({});
            assert.deepStrictEqual(events[0], ['pick', 'Pear'], 'TriggerEvent emits name + detail');
            inst.TapCount({});
            assert.deepStrictEqual(events[1], ['count', 7], 'numeric TriggerEvent detail');

            compConfig.lifetimes.detached.call(inst);
            assert.strictEqual(inst.data.State, 'unmounted', 'OnUnmount mapped to detached');

            // ---- Chip component (auto-discovered, bool prop) ----
            compConfig = null;
            require(path.join(root, 'components', 'chip', 'chip.js'));
            assert.ok(compConfig.properties.label && compConfig.properties.selected);
            assert.strictEqual(compConfig.properties.selected.type, null);
            const chipEvents = [];
            const chip = {
              data: JSON.parse(JSON.stringify(compConfig.data || {})),
              properties: { label: 'All', selected: true },
              setData(patch) { Object.assign(this.data, patch); },
              triggerEvent(name, detail) { chipEvents.push([name, detail]); }
            };
            Object.assign(chip, compConfig.methods);
            compConfig.lifetimes.attached.call(chip);
            assert.strictEqual(chip.data.Selected, true);
            assert.strictEqual(chip.data.Tone, 'on');
            compConfig.properties.selected.observer.call(chip, false);
            assert.strictEqual(chip.data.Selected, false);
            assert.strictEqual(chip.data.Tone, 'off');
            chip.Tap({});
            assert.deepStrictEqual(chipEvents[0], ['select', 'All']);
            compConfig.lifetimes.detached.call(chip);

            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Compiles_nested_components_with_transitive_usingComponents_and_lifecycle_mapping()
    {
        const string config = """
            {
              "name": "nested-build",
              "preview": false,
              "csharp": { "sources": ["logic/Home.cs"] },
              "pages": [
                { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home" }
              ]
            }
            """;
        const string homeCs = """
            namespace Demo;
            public sealed class Home
            {
                public string Picked { get; set; } = "none";
                public void OnPing(string label) { Picked = label; }
            }
            """;
        const string pageMarkup = """
            <div class="root">
                <Outer Label="Hi" @onping="OnPing" />
                <text>@Picked</text>
            </div>
            """;
        const string outerMarkup = """
            @namespace Demo.Nested

            <div class="outer">
                <Inner Label="@Label" @onping="Forward" />
                <text>@Label</text>
                <text>@Log</text>
            </div>

            @code {
                public string Label { get; set; } = "";
                public string Log { get; private set; } = "";
                void OnLoad() { Log = Log + "L"; }
                void OnShow() { Log = Log + "S"; }
                protected override void OnMount() { Log = Log + "M"; }
                public void OnUnload() { Log = Log + "U"; }
                void Forward(string label) { TriggerEvent("ping", label); }
            }
            """;
        const string innerMarkup = """
            @namespace Demo.Nested

            <div class="inner" @onclick="Ping">
                <text>@Label</text>
            </div>

            @code {
                public string Label { get; set; } = "";
                void Ping() { TriggerEvent("ping", Label); }
            }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = pageMarkup,
            ["components/Outer.awaui"] = outerMarkup,
            ["components/Inner.awaui"] = innerMarkup,
        });
        BuildResult result = Awa2WxCompiler.Build(project, BuildOutDir("out-nested"));
        string root = result.MiniProgramDirectory;

        string pageJson = File.ReadAllText(Path.Combine(root, "pages", "home", "home.json"));
        using (JsonDocument doc = JsonDocument.Parse(pageJson))
        {
            JsonElement usingComponents = doc.RootElement.GetProperty("usingComponents");
            Assert.Equal("../../components/outer/outer", usingComponents.GetProperty("outer").GetString());
            Assert.Equal("../../components/inner/inner", usingComponents.GetProperty("inner").GetString());
        }
        string outerJson = File.ReadAllText(Path.Combine(root, "components", "outer", "outer.json"));
        using (JsonDocument doc = JsonDocument.Parse(outerJson))
        {
            Assert.Equal("../inner/inner", doc.RootElement.GetProperty("usingComponents").GetProperty("inner").GetString());
        }
        string outerWxml = File.ReadAllText(Path.Combine(root, "components", "outer", "outer.wxml"));
        Assert.Contains("<inner label=\"{{Label}}\" bind:ping=\"Forward\"></inner>", outerWxml);
        string pageWxml = File.ReadAllText(Path.Combine(root, "pages", "home", "home.wxml"));
        Assert.Contains("<outer label=\"Hi\" bind:ping=\"OnPing\"></outer>", pageWxml);

        const string script = """
            const assert = require('assert');
            const path = require('path');
            const root = path.resolve('miniprogram');

            const events = [];
            let pageConfig = null;
            global.Page = cfg => { pageConfig = cfg; };
            require(path.join(root, 'pages', 'home', 'home.js'));
            const page = Object.create(pageConfig);
            page.data = JSON.parse(JSON.stringify(pageConfig.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            page.OnPing({ detail: 'Hi' });
            assert.strictEqual(page.data.Picked, 'Hi');

            let compConfig = null;
            global.Component = cfg => { compConfig = cfg; };
            require(path.join(root, 'components', 'outer', 'outer.js'));
            assert.ok(compConfig.properties.label);
            const inst = {
              data: JSON.parse(JSON.stringify(compConfig.data || {})),
              properties: { label: 'Hi' },
              setData(patch) { Object.assign(this.data, patch); },
              triggerEvent(name, detail) {
                events.push([name, detail]);
                if (name === 'ping') page.OnPing({ detail });
              }
            };
            Object.assign(inst, compConfig.methods);
            compConfig.lifetimes.attached.call(inst);
            assert.strictEqual(inst.data.Label, 'Hi');
            assert.strictEqual(inst.data.Log, 'LS', 'attached maps OnLoad + OnShow');
            compConfig.lifetimes.ready.call(inst);
            assert.strictEqual(inst.data.Log, 'LSM', 'ready maps OnMount once');
            compConfig.lifetimes.ready.call(inst);
            assert.strictEqual(inst.data.Log, 'LSM', 'OnMount does not repeat');
            compConfig.methods.Forward.call(inst, { detail: 'Hi' });
            assert.deepStrictEqual(events[0], ['ping', 'Hi']);
            assert.strictEqual(page.data.Picked, 'Hi');
            compConfig.lifetimes.detached.call(inst);
            assert.strictEqual(inst.data.Log, 'LSMU', 'detached maps OnUnload');

            compConfig = null;
            require(path.join(root, 'components', 'inner', 'inner.js'));
            assert.ok(compConfig.properties.label);
            const innerEvents = [];
            const inner = {
              data: JSON.parse(JSON.stringify(compConfig.data || {})),
              properties: { label: 'Hi' },
              setData(patch) { Object.assign(this.data, patch); },
              triggerEvent(name, detail) { innerEvents.push([name, detail]); }
            };
            Object.assign(inner, compConfig.methods);
            compConfig.lifetimes.attached.call(inner);
            compConfig.lifetimes.ready.call(inner);
            inner.Ping.call(inner, {});
            assert.deepStrictEqual(innerEvents[0], ['ping', 'Hi']);
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Auto_discovers_component_files_case_insensitively()
    {
        string config = """
            {
              "name": "case-build",
              "preview": false,
              "pages": [
                { "name": "home", "markup": "pages/Home.awaui" }
              ]
            }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["pages/Home.awaui"] = "@namespace Demo\n<div><StatBadge Label=\"A\" @onpick=\"OnPick\" /></div>\n@code { public string Picked { get; set; } = \"\"; void OnPick(string s) { Picked = s; } }",
            ["components/statbadge.awaui"] = "@namespace Demo.Case\n<div class=\"badge\" @onclick=\"Tap\"><text>@Label</text></div>\n@code { public string Label { get; set; } = \"\"; void Tap() { TriggerEvent(\"pick\", Label); } }",
        });
        BuildResult result = Awa2WxCompiler.Build(project, BuildOutDir("out-case"));
        string root = result.MiniProgramDirectory;
        Assert.Contains("Demo.Case.statbadge", result.CSharp!.TypeNames);
        string compJs = File.ReadAllText(Path.Combine(root, "components", "stat-badge", "stat-badge.js"));
        Assert.Contains("Component(__rt.createComponent(() => new __types[\"Demo.Case.statbadge\"]()))", compJs);
        string pageJson = File.ReadAllText(Path.Combine(root, "pages", "home", "home.json"));
        Assert.Contains("\"stat-badge\": \"../../components/stat-badge/stat-badge\"", pageJson);
        string pageWxml = File.ReadAllText(Path.Combine(root, "pages", "home", "home.wxml"));
        Assert.Contains("<stat-badge label=\"A\" bind:pick=\"OnPick\"></stat-badge>", pageWxml);
    }

    [Fact]
    public void Rejects_unresolved_unknown_lowercase_children_event_and_prop_errors()
    {
        const string baseHomeCs = """
            namespace Demo;
            public sealed class Home
            {
                public void OnPick(string s) { }
            }
            """;
        const string badgeMarkup = """
            @namespace Demo.Components
            <div class="badge"><text>@Label</text></div>
            @code {
                public string Label { get; set; } = "";
                public int Count { get; set; }
            }
            """;
        string config = """
            {
              "name": "error-build",
              "preview": false,
              "csharp": { "sources": ["logic/Home.cs"] },
              "pages": [
                { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home" }
              ]
            }
            """;

        string WritePageCase(string pageMarkup, string? componentMarkup = badgeMarkup)
        {
            var files = new Dictionary<string, string>
            {
                ["awa2wx.json"] = config,
                ["logic/Home.cs"] = baseHomeCs,
                ["pages/Home.awaui"] = pageMarkup,
            };
            if (componentMarkup != null) files["components/StatBadge.awaui"] = componentMarkup;
            return WriteProject(files);
        }

        string project = WritePageCase("<div>\n  <MissingBadge Label=\"x\" />\n</div>");
        var unresolved = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, BuildOutDir("err1")));
        Assert.Contains("Unsupported component <MissingBadge>", unresolved.Message);
        Assert.Contains("pages/Home.awaui:2", unresolved.Message);
        Assert.Contains("components/MissingBadge.awaui", unresolved.Message);

        project = WritePageCase("<div>\n  <widget />\n</div>");
        var lowercase = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, BuildOutDir("err2")));
        Assert.Contains("Unsupported element <widget>", lowercase.Message);
        Assert.Contains("line 2", lowercase.Message);

        project = WritePageCase("<div>\n  <StatBadge Label=\"x\">\n    <text>child</text>\n  </StatBadge>\n</div>");
        var children = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, BuildOutDir("err3")));
        Assert.Contains("Component <StatBadge> has no <slot> but children were provided", children.Message);
        Assert.Contains("pages/Home.awaui:2", children.Message);

        project = WritePageCase("<div>\n  <StatBadge Label=\"x\" Nope=\"1\" />\n</div>");
        var badProp = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, BuildOutDir("err4")));
        Assert.Contains("Unknown property 'Nope' on component <StatBadge>", badProp.Message);
        Assert.Contains("line 2", badProp.Message);
        Assert.Contains("Label, Count", badProp.Message);

        // Parameterized component event lambdas whose event has no TriggerEvent payload are rejected with a clear line-mapped error.
        const string lambdaPage = """
            @namespace Demo
            <div>
              <StatBadge Label="x" @onpick="(e) => OnPick(e.detail)" />
            </div>
            @code {
                void OnPick(string s) { }
            }
            """;
        string lambdaConfig = """
            {
              "name": "error-lambda",
              "preview": false,
              "pages": [ { "name": "home", "markup": "pages/Home.awaui" } ]
            }
            """;
        project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = lambdaConfig,
            ["pages/Home.awaui"] = lambdaPage,
            ["components/StatBadge.awaui"] = badgeMarkup,
        });
        var lambda = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, BuildOutDir("err5")));
        Assert.Contains("Cannot infer the event detail type", lambda.Message);
        Assert.Contains("pages/Home.awaui:3", lambda.Message);

        project = WritePageCase("<div>\n  <StatBadge Label=\"x\" @onpick=\"1 + 2\" />\n</div>");
        var args = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, BuildOutDir("err6")));
        Assert.Contains("Unsupported component event expression", args.Message);
        Assert.Contains("pages/Home.awaui:2", args.Message);
    }

    [Fact]
    public void Preview_shim_renders_custom_component_placeholder_with_tag_and_attrs()
    {
        string config = """
            {
              "name": "preview-component",
              "preview": true,
              "pages": [
                { "name": "home", "markup": "pages/Home.awaui" }
              ]
            }
            """;
        string pageMarkup = """
            @namespace Demo
            <div>
                <StatBadge class="badge-host" Label="Apple" Count="@Count" />
            </div>
            @code {
                public int Count { get; set; } = 4;
            }
            """;
        string componentMarkup = """
            @namespace Demo.Comp
            <div class="badge"><text>@Label</text></div>
            @code {
                public string Label { get; set; } = "";
                public int Count { get; set; }
            }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["pages/Home.awaui"] = pageMarkup,
            ["components/StatBadge.awaui"] = componentMarkup,
        });
        BuildResult result = Awa2WxCompiler.Build(project, BuildOutDir("out-preview"));
        Assert.NotNull(result.PreviewDirectory);
        const string script = """
            const assert = require('assert');
            const path = require('path');
            const previewDir = process.argv[2];
            global.window = {};
            require(path.join(previewDir, 'templates.js'));
            const wxml = global.window.__WXML;
            function FakeEl(tag) {
              this.tagName = String(tag).toUpperCase();
              this.nodeType = 1;
              this.childNodes = [];
              this.attributes = [];
              this._attrs = {};
              this.className = '';
              this.textContent = '';
            }
            FakeEl.prototype.setAttribute = function (name, value) {
              this._attrs[name] = String(value);
              if (!this.attributes.some(a => a.name === name)) this.attributes.push({ name: name, value: String(value) });
              else this.attributes.find(a => a.name === name).value = String(value);
            };
            FakeEl.prototype.getAttribute = function (name) { return Object.prototype.hasOwnProperty.call(this._attrs, name) ? this._attrs[name] : null; };
            FakeEl.prototype.hasAttribute = function (name) { return Object.prototype.hasOwnProperty.call(this._attrs, name); };
            FakeEl.prototype.appendChild = function (child) { this.childNodes.push(child); return child; };
            FakeEl.prototype.addEventListener = function () {};
            function createText(value) { return { nodeType: 3, nodeValue: value }; }
            const body = new FakeEl('body');
            const stack = [body];
            const token = /<(\/?)([a-zA-Z0-9:-]+)([^>]*?)(\/?)>|([^<]+)/g;
            let m;
            while ((m = token.exec(wxml)) !== null) {
              if (m[5] !== undefined) { stack[stack.length - 1].childNodes.push(createText(m[5])); continue; }
              if (m[1] === '/') { stack.pop(); continue; }
              const el = new FakeEl(m[2]);
              const attrRe = /([^\s=]+)(?:="([^"]*)")?/g;
              let a;
              while ((a = attrRe.exec(m[3])) !== null) { if (a[1]) el.setAttribute(a[1], a[2] === undefined ? '' : a[2]); }
              stack[stack.length - 1].childNodes.push(el);
              if (m[4] !== '/') stack.push(el);
            }
            const rootEl = new FakeEl('div');
            Object.defineProperty(rootEl, 'innerHTML', { set() { rootEl.childNodes.length = 0; }, get() { return ''; } });
            global.window = { __WXML: wxml, devicePixelRatio: 1, requestAnimationFrame: fn => { fn(); return 1; } };
            global.document = { activeElement: null, createElement: t => new FakeEl(t), createTextNode: createText, getElementById: () => null };
            global.DOMParser = function () { this.parseFromString = function () { return { body }; }; };
            require(path.join(previewDir, 'wxml-shim.js'));
            window.Page({ data: { Count: 4 }, OnPick() {} });
            window.__AwauiPreview.start(wxml, rootEl, new URLSearchParams(''));
            function walk(el, out) {
              for (const c of el.childNodes || []) {
                if (c.nodeType === 1) { out.push(c); walk(c, out); }
              }
            }
            const all = [];
            walk(rootEl, all);
            const placeholder = all.find(el => el._attrs && el._attrs['data-component'] === 'stat-badge');
            assert.ok(placeholder, 'custom component renders placeholder div');
            assert.ok(placeholder.className.includes('awa-component'), 'placeholder class');
            assert.ok(placeholder.className.includes('badge-host'), 'host class passthrough');
            const label = placeholder.childNodes.find(c => c.className === 'awa-component-label');
            assert.ok(label && label.textContent.includes('stat-badge'), 'placeholder shows tag');
            assert.ok(label && label.textContent.includes('label=Apple'), 'placeholder shows static prop');
            assert.ok(label && label.textContent.includes('count=4'), 'placeholder shows interpolated prop: ' + (label && label.textContent));
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script, result.PreviewDirectory!));
    }

    [Fact]
    public void Rejects_external_component_with_unsupported_template_expression()
    {
        string config = """
            {
              "name": "error-template",
              "preview": false,
              "csharp": { "sources": ["logic/Home.cs", "logic/ExternalBadge.cs"] },
              "components": [
                { "markup": "components/StatBadge.awaui", "component": "Demo.ExternalBadge" }
              ],
              "pages": [
                { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home" }
              ]
            }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = "namespace Demo;\npublic sealed class Home { }\n",
            ["logic/ExternalBadge.cs"] = "namespace Demo;\npublic sealed class ExternalBadge { public int Count { get; set; } }\n",
            ["pages/Home.awaui"] = "<div><StatBadge Count=\"1\" /></div>",
            ["components/StatBadge.awaui"] = "@namespace Demo\n<div class=\"badge\">\n  <text>@(Count.ToString())</text>\n</div>\n",
        });
        var ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, BuildOutDir("err-template")));
        Assert.Contains("Unsupported C# construct '.ToString('", ex.Message);
        Assert.Contains("interpolation at line 3", ex.Message);
    }
}
