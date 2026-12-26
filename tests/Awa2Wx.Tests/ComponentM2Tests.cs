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

public sealed class ComponentM2Tests : IDisposable
{
    private readonly string _tempDir;

    public ComponentM2Tests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-component-m2-tests-" + Guid.NewGuid().ToString("N"));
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
    public void Emits_slots_and_children_for_default_and_named_slots()
    {
        const string config = """
            {
              "name": "slots-build",
              "preview": false,
              "csharp": { "sources": ["logic/Home.cs"] },
              "pages": [
                { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home", "styleSheet": "styles/theme.css" }
              ]
            }
            """;
        const string homeCs = """
            namespace Demo;
            public sealed class Home
            {
                public string Title { get; set; } = "Panel";
                public int Count { get; set; } = 2;
            }
            """;
        const string homeMarkup = """
            <div class="root">
                <PanelCard Title="@Title">
                    <div slot="header" class="head"><text>Head @Title</text></div>
                    <text class="body">Body @Count</text>
                    <ChildTag Label="inside" />
                </PanelCard>
                <SimpleBox Label="plain" />
            </div>
            """;
        const string cardMarkup = """
            @namespace Demo.Components
            <div class="card">
                <div class="card-head"><slot name="header"></slot></div>
                <div class="card-body"><slot></slot></div>
            </div>
            @code {
                public string Title { get; set; } = "";
            }
            """;
        const string childMarkup = """
            @namespace Demo.Components
            <div class="child"><text>@Label</text></div>
            @code {
                public string Label { get; set; } = "";
            }
            """;
        const string simpleMarkup = """
            @namespace Demo.Components
            <div class="simple"><text>@Label</text></div>
            @code {
                public string Label { get; set; } = "";
            }
            """;
        const string themeCss = """
            :root { --ink: #222; }
            .root { color: var(--ink); }
            .card { border: 1px solid #ddd; }
            .card-head { font-weight: 700; }
            .card-body { padding: 4px; }
            .child { color: #333; }
            .simple { color: #555; }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = homeMarkup,
            ["components/PanelCard.awaui"] = cardMarkup,
            ["components/ChildTag.awaui"] = childMarkup,
            ["components/SimpleBox.awaui"] = simpleMarkup,
            ["styles/theme.css"] = themeCss,
        });
        BuildResult result = Awa2WxCompiler.Build(project, BuildOutDir("out-slots"));

        string pageWxml = ReadFile(result, "miniprogram", "pages", "home", "home.wxml");
        Assert.Contains("<panel-card title=\"{{Title}}\">", pageWxml);
        Assert.Contains("<view slot=\"header\" class=\"head\">", pageWxml);
        Assert.Contains("<text>Head {{Title}}</text>", pageWxml);
        Assert.Contains("<text class=\"body\">Body {{Count}}</text>", pageWxml);
        Assert.Contains("<child-tag label=\"inside\"></child-tag>", pageWxml);
        Assert.Contains("</panel-card>", pageWxml);
        Assert.Contains("<simple-box label=\"plain\"></simple-box>", pageWxml);

        string pageJson = ReadFile(result, "miniprogram", "pages", "home", "home.json");
        using (JsonDocument doc = JsonDocument.Parse(pageJson))
        {
            JsonElement usingComponents = doc.RootElement.GetProperty("usingComponents");
            Assert.Equal("../../components/panel-card/panel-card", usingComponents.GetProperty("panel-card").GetString());
            Assert.Equal("../../components/child-tag/child-tag", usingComponents.GetProperty("child-tag").GetString());
            Assert.Equal("../../components/simple-box/simple-box", usingComponents.GetProperty("simple-box").GetString());
        }

        string cardWxml = ReadFile(result, "miniprogram", "components", "panel-card", "panel-card.wxml");
        Assert.Contains("<slot name=\"header\"></slot>", cardWxml);
        Assert.Contains("<slot></slot>", cardWxml);
        string cardJson = ReadFile(result, "miniprogram", "components", "panel-card", "panel-card.json");
        using (JsonDocument doc = JsonDocument.Parse(cardJson))
        {
            Assert.True(doc.RootElement.GetProperty("options").GetProperty("multipleSlots").GetBoolean());
        }
        string cardWxss = ReadFile(result, "miniprogram", "components", "panel-card", "panel-card.wxss");
        Assert.Contains(".card", cardWxss);
        Assert.Contains(".card-head", cardWxss);
        Assert.DoesNotContain(".slot", cardWxss);

        string simpleJson = ReadFile(result, "miniprogram", "components", "simple-box", "simple-box.json");
        using (JsonDocument doc = JsonDocument.Parse(simpleJson))
        {
            Assert.False(doc.RootElement.TryGetProperty("options", out _));
        }
    }

    [Fact]
    public void Rejects_children_without_slot_wrong_named_slot_and_invalid_slot_markup()
    {
        const string config = """
            {
              "name": "slot-errors",
              "preview": false,
              "csharp": { "sources": ["logic/Home.cs"] },
              "pages": [ { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home" } ]
            }
            """;
        const string homeCs = "namespace Demo;\npublic sealed class Home { public string Title { get; set; } = \"\"; }\n";
        const string noSlot = "@namespace Demo.Components\n<div class=\"badge\"><text>@Label</text></div>\n@code { public string Label { get; set; } = \"\"; }\n";
        const string namedOnly = "@namespace Demo.Components\n<div class=\"card\"><slot name=\"header\"></slot></div>\n@code { public string Label { get; set; } = \"\"; }\n";

        var noSlotError = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = "<div>\n  <StatBadge Label=\"x\">\n    <text>child</text>\n  </StatBadge>\n</div>",
            ["components/StatBadge.awaui"] = noSlot,
        }), BuildOutDir("err-noslot")));
        Assert.Contains("Component <StatBadge> has no <slot> but children were provided", noSlotError.Message);
        Assert.Contains("pages/Home.awaui:2", noSlotError.Message);

        string namedPage = "<div>\n  <StatBadge Label=\"x\">\n    <div slot=\"header\">head</div>\n    <text>body</text>\n  </StatBadge>\n</div>";
        var defaultMissing = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = namedPage,
            ["components/StatBadge.awaui"] = namedOnly,
        }), BuildOutDir("err-default")));
        Assert.Contains("no default <slot>", defaultMissing.Message);
        Assert.Contains("header", defaultMissing.Message);

        string wrongNamedPage = "<div>\n  <StatBadge Label=\"x\">\n    <div slot=\"footer\">foot</div>\n  </StatBadge>\n</div>";
        var wrongNamed = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = wrongNamedPage,
            ["components/StatBadge.awaui"] = namedOnly,
        }), BuildOutDir("err-named")));
        Assert.Contains("has no <slot name=\"footer\">", wrongNamed.Message);
        Assert.Contains("header", wrongNamed.Message);

        string dynamicSlotPage = "<div>\n  <StatBadge Label=\"x\">\n    <div slot=\"@Name\">x</div>\n  </StatBadge>\n</div>";
        var dynamicSlot = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = dynamicSlotPage,
            ["components/StatBadge.awaui"] = namedOnly,
        }), BuildOutDir("err-dyn")));
        Assert.Contains("slot attribute", dynamicSlot.Message);
        Assert.Contains("static identifier", dynamicSlot.Message);

        string pageSlot = "<div><slot></slot></div>";
        var pageSlotError = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = pageSlot,
            ["components/StatBadge.awaui"] = noSlot,
        }), BuildOutDir("err-pageslot")));
        Assert.Contains("<slot> is only allowed inside component markup", pageSlotError.Message);

        string badAttrSlot = "@namespace Demo.Components\n<div class=\"card\"><slot name=\"ok\" extra=\"1\"></slot></div>\n@code { }\n";
        var badAttr = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = "<div><StatBadge /></div>",
            ["components/StatBadge.awaui"] = badAttrSlot,
        }), BuildOutDir("err-slotattr")));
        Assert.Contains("Unsupported <slot> attribute 'extra'", badAttr.Message);

        string fallbackSlot = "@namespace Demo.Components\n<div class=\"card\"><slot>fallback <slot></slot></slot></div>\n@code { }\n";
        var fallback = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = "<div><StatBadge /></div>",
            ["components/StatBadge.awaui"] = fallbackSlot,
        }), BuildOutDir("err-fallback")));
        Assert.Contains("Nested <slot> inside <slot> fallback content is not supported", fallback.Message);

        string dynamicSlotName = "@namespace Demo.Components\n<div class=\"card\"><slot name=\"@Name\"></slot></div>\n@code { }\n";
        var dynName = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = "<div><StatBadge /></div>",
            ["components/StatBadge.awaui"] = dynamicSlotName,
        }), BuildOutDir("err-dynname")));
        Assert.Contains("<slot name> must be a static identifier", dynName.Message);
    }

    [Fact]
    public void Lowers_component_event_lambdas_and_argument_calls_to_wrappers_and_runs_in_node()
    {
        const string config = """
            {
              "name": "cmp-events",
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
                public int LastCount { get; set; } = -1;
                public int Refreshes { get; private set; }
                public void OnPick(string label) { Picked = label; }
                public void OnCount(int count) { LastCount = count; }
                public async Task RefreshAsync()
                {
                    await Task.Delay(5);
                    Refreshes = Refreshes + 1;
                }
            }
            """;
        const string homeMarkup = """
            <div class="root">
                <StatBadge Label="A" @onpick="() => OnPick('stat')" @oncount="OnCount" />
                <StatBadge Label="B" @onpick="() => _ = RefreshAsync()" />
                <StatBadge Label="C" @onpick="OnPick('direct')" />
                <StatBadge Label="D" @onpick="() => { OnPick('block'); }" />
                <text>@Picked</text>
            </div>
            """;
        const string badgeMarkup = """
            @namespace Demo.Components
            <div class="badge"><text>@Label</text></div>
            @code {
                public string Label { get; set; } = "";
                public int Count { get; set; }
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
        BuildResult result = Awa2WxCompiler.Build(project, BuildOutDir("out-events"));

        string wxml = ReadFile(result, "miniprogram", "pages", "home", "home.wxml");
        Assert.Contains("<stat-badge label=\"A\" bind:pick=\"__evt_c0\" bind:count=\"OnCount\"></stat-badge>", wxml);
        Assert.Contains("<stat-badge label=\"B\" bind:pick=\"__evt_c1\"></stat-badge>", wxml);
        Assert.Contains("<stat-badge label=\"C\" bind:pick=\"__evt_c2\"></stat-badge>", wxml);
        Assert.Contains("<stat-badge label=\"D\" bind:pick=\"__evt_c3\"></stat-badge>", wxml);
        Assert.DoesNotContain("@onpick", wxml);

        string csharpJs = ReadFile(result, "miniprogram", "generated", "csharp.js");
        Assert.Contains("__evt_c0", csharpJs);
        Assert.Contains("\"__evt_c0\":[]", csharpJs);
        Assert.Contains("\"__evt_c1\":[]", csharpJs);
        Assert.Contains("__bindings", csharpJs);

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
              assert.strictEqual(page.data.Picked, 'none');
              page.__evt_c0({});
              assert.strictEqual(page.data.Picked, 'stat', 'lambda wrapper calls OnPick with constant arg');
              page.OnCount({ detail: 7 });
              assert.strictEqual(page.data.LastCount, 7, 'plain component event keeps detail adaptation');
              page.__evt_c2({});
              assert.strictEqual(page.data.Picked, 'direct', 'Method(args) call wrapper works');
              page.__evt_c3({});
              assert.strictEqual(page.data.Picked, 'block', 'block lambda wrapper works');
              const pending = page.__evt_c1({});
              assert.ok(pending && typeof pending.then === 'function', 'async lambda wrapper returns a Promise');
              await pending;
              assert.strictEqual(page.data.Refreshes, 1, 'async wrapper awaits RefreshAsync and syncs view');
              console.log('ok');
            })().catch(err => { console.error(err); process.exit(1); });
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Component_event_lambda_cooperates_with_csharp_template_lowering_on_code_page()
    {
        string config = """
            {
              "name": "cmp-code-events",
              "preview": false,
              "pages": [ { "name": "home", "markup": "pages/Home.awaui" } ]
            }
            """;
        string pageMarkup = """
            @namespace Demo
            <div class="root">
                <StatBadge Label="@(Title.ToUpper())" @onpick="() => OnPick('code')" />
                <text class="echo">@(Picked + "!")</text>
            </div>
            @code {
                public string Title { get; set; } = "hi";
                public string Picked { get; set; } = "none";
                void OnPick(string label) { Picked = label; }
            }
            """;
        string badgeMarkup = """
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
            ["pages/Home.awaui"] = pageMarkup,
            ["components/StatBadge.awaui"] = badgeMarkup,
        });
        BuildResult result = Awa2WxCompiler.Build(project, BuildOutDir("out-code-events"));
        string wxml = ReadFile(result, "miniprogram", "pages", "home", "home.wxml");
        Assert.Contains("bind:pick=\"__evt_c0\"", wxml);
        Assert.Contains("label=\"{{__tpl_", wxml);
        string csharpJs = ReadFile(result, "miniprogram", "generated", "csharp.js");
        Assert.Contains("__evt_c0", csharpJs);
        Assert.Contains("__bindings", csharpJs);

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
            assert.strictEqual(page.data.Picked, 'none');
            page.__evt_c0({});
            assert.strictEqual(page.data.Picked, 'code');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Rejects_component_event_lambda_errors_clearly()
    {
        string config = """
            {
              "name": "cmp-event-errors",
              "preview": false,
              "csharp": { "sources": ["logic/Home.cs"] },
              "pages": [ { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home" } ]
            }
            """;
        const string badgeMarkup = "@namespace Demo.Components\n<div class=\"badge\"><text>@Label</text></div>\n@code { public string Label { get; set; } = \"\"; void Tap() { TriggerEvent(\"pick\", Label); } }\n";

        string BuildError(string homeCs, string pageMarkup, string outName)
        {
            string project = WriteProject(new Dictionary<string, string>
            {
                ["awa2wx.json"] = config,
                ["logic/Home.cs"] = homeCs,
                ["pages/Home.awaui"] = pageMarkup,
                ["components/StatBadge.awaui"] = badgeMarkup,
            });
            return Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, BuildOutDir(outName))).Message;
        }

        string nonPartial = BuildError(
            "namespace Demo;\npublic sealed class Home { public void OnPick(string s) { } }\n",
            "<div>\n  <StatBadge Label=\"x\" @onpick=\"() => OnPick('x')\" />\n</div>",
            "err-nonpartial");
        Assert.Contains("declared partial", nonPartial);
        Assert.Contains("Demo.Home", nonPartial);
        Assert.Contains("pages/Home.awaui:2", nonPartial);

        string paramLambda = BuildError(
            "namespace Demo;\npublic partial class Home { public void OnPick(int n) { } }\n",
            "<div>\n  <StatBadge Label=\"x\" @onpick=\"(int e) => OnPick(e)\" />\n</div>",
            "err-param");
        Assert.Contains("does not match the inferred detail type 'string'", paramLambda);
        Assert.Contains("pages/Home.awaui:2", paramLambda);

        string unknownEventParam = BuildError(
            "namespace Demo;\npublic partial class Home { public void OnPick(object s) { } }\n",
            "<div>\n  <StatBadge Label=\"x\" @onmystery=\"(e) => OnPick(e)\" />\n</div>",
            "err-unknown-event");
        Assert.Contains("Cannot infer the event detail type", unknownEventParam);
        Assert.Contains("pages/Home.awaui:2", unknownEventParam);

        string loopCapture = BuildError(
            "namespace Demo;\nusing System.Collections.Generic;\npublic partial class Home { public List<string> Items { get; set; } = new List<string>(); public void OnPick(string s) { } }\n",
            "@namespace Demo\n<div>\n  @foreach (var item in Items)\n  {\n    <StatBadge Label=\"@item\" @onpick=\"() => OnPick(item)\" />\n  }\n</div>\n@code { }\n",
            "err-loop");
        Assert.Contains("references @foreach iteration variable 'item'", loopCapture);

        string badExpression = BuildError(
            "namespace Demo;\npublic partial class Home { public void OnPick(string s) { } }\n",
            "<div>\n  <StatBadge Label=\"x\" @onpick=\"() => 1 + 2\" />\n</div>",
            "err-expr");
        Assert.Contains("pages/Home.awaui:2", badExpression);

        // JS behavior pages must use plain method names for component events.
        string jsConfig = """
            {
              "name": "cmp-js-event-errors",
              "preview": false,
              "pages": [ { "name": "home", "markup": "pages/Home.awaui", "behavior": "pages/Home.js" } ]
            }
            """;
        string jsProject = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = jsConfig,
            ["pages/Home.awaui"] = "<div>\n  <StatBadge Label=\"x\" @onpick=\"() => OnPick('x')\" />\n</div>",
            ["pages/Home.js"] = "Page({ OnPick() {} });",
            ["components/StatBadge.awaui"] = badgeMarkup,
        });
        var jsError = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(jsProject, BuildOutDir("err-js")));
        Assert.Contains("JS behavior pages must use a plain method name", jsError.Message);
        Assert.Contains("pages/Home.awaui:2", jsError.Message);

        // Plain method names on JS behavior pages remain supported.
        string jsProjectOk = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = jsConfig,
            ["pages/Home.awaui"] = "<div><StatBadge Label=\"x\" @onpick=\"OnPick\" /></div>",
            ["pages/Home.js"] = "Page({ OnPick() {} });",
            ["components/StatBadge.awaui"] = badgeMarkup,
        });
        BuildResult ok = Awa2WxCompiler.Build(jsProjectOk, BuildOutDir("out-js-ok"));
        Assert.Contains("bind:pick=\"OnPick\"", ReadFile(ok, "miniprogram", "pages", "home", "home.wxml"));
    }

    [Fact]
    public void External_component_class_supports_csharpTemplates_opt_in()
    {
        const string config = """
            {
              "name": "external-tpl",
              "preview": false,
              "csharp": { "sources": ["logic/Home.cs", "logic/ExternalBadge.cs"] },
              "components": [
                { "tag": "StatBadge", "markup": "components/StatBadge.awaui", "component": "Demo.ExternalBadge", "csharpTemplates": true }
              ],
              "pages": [ { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home" } ]
            }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = "namespace Demo;\npublic sealed class Home { }\n",
            ["logic/ExternalBadge.cs"] = "namespace Demo;\npublic partial class ExternalBadge { public string Label { get; set; } = \"x\"; public string Upper() { return Label.ToUpper(); } }\n",
            ["pages/Home.awaui"] = "<div><StatBadge Label=\"ab\" /></div>",
            ["components/StatBadge.awaui"] = "@namespace Demo\n<div class=\"badge\"><text>@(Upper())</text></div>\n",
        });
        BuildResult result = Awa2WxCompiler.Build(project, BuildOutDir("out-external-tpl"));
        string wxml = ReadFile(result, "miniprogram", "components", "stat-badge", "stat-badge.wxml");
        Assert.Contains("{{__tpl_", wxml);
        Assert.Contains("__tpl_", ReadFile(result, "miniprogram", "generated", "csharp.js"));
    }

    [Fact]
    public void Preview_shim_renders_stateful_custom_component_with_props_slots_events_and_persistent_state()
    {
        const string config = """
            {
              "name": "preview-stateful",
              "preview": true,
              "csharp": { "sources": ["logic/Home.cs"] },
              "pages": [
                { "name": "home", "markup": "pages/Home.awaui", "component": "Demo.Home", "styleSheet": "styles/theme.css" }
              ]
            }
            """;
        const string homeCs = """
            namespace Demo;
            public sealed class Home
            {
                public string Title { get; set; } = "Panel";
                public int Count { get; set; } = 3;
                public string Memo { get; set; } = "memo";
                public string Picked { get; set; } = "none";
                public bool Show { get; set; } = true;
                public void OnPick(string text) { Picked = text; }
                public void Increment() { Count = Count + 1; }
                public void Hide() { Show = false; }
                public void ShowAgain() { Show = true; }
            }
            """;
        const string homeMarkup = """
            <div class="root">
                <text class="title">@Title</text>
                @if (Show)
                {
                    <StatBadge class="badge-host" Label="Apple" Count="@Count" @onpick="OnPick">
                        <text class="slot-child">slot @Memo</text>
                    </StatBadge>
                }
                <text class="picked">@Picked</text>
            </div>
            """;
        const string badgeMarkup = """
            @namespace Demo.Components
            <div class="badge" @onclick="Tap">
                <text class="lbl">@Label</text>
                <text class="cnt">@Count</text>
                <text class="clicks">@Clicks</text>
                <text class="state">@State</text>
                <slot></slot>
                <TinyDot Tone="@Label" />
            </div>
            @code {
                public string Label { get; set; } = "";
                public int Count { get; set; }
                public int Clicks { get; private set; }
                public string State { get; private set; } = "new";
                protected override void OnMount() { State = "mounted"; }
                protected override void OnUnmount() { State = "unmounted"; }
                void Tap()
                {
                    Clicks = Clicks + 1;
                    TriggerEvent("pick", Label + "#" + Clicks);
                }
            }
            """;
        const string dotMarkup = """
            @namespace Demo.Components
            <text class="dot">@Tone</text>
            @code {
                public string Tone { get; set; } = "";
            }
            """;
        const string themeCss = """
            :root { --ink: #222; }
            .root { color: var(--ink); }
            .badge { padding: 4px; border: 1px solid #ddd; }
            .lbl { font-weight: 700; }
            .dot { color: orange; }
            """;
        string project = WriteProject(new Dictionary<string, string>
        {
            ["awa2wx.json"] = config,
            ["logic/Home.cs"] = homeCs,
            ["pages/Home.awaui"] = homeMarkup,
            ["components/StatBadge.awaui"] = badgeMarkup,
            ["components/TinyDot.awaui"] = dotMarkup,
            ["styles/theme.css"] = themeCss,
        });
        BuildResult result = Awa2WxCompiler.Build(project, BuildOutDir("out-preview-stateful"));
        string previewDir = result.PreviewDirectory!;

        string templates = File.ReadAllText(Path.Combine(previewDir, "templates.js"));
        Assert.Contains("__AWUI_COMPONENT_DEFS", templates);
        Assert.Contains("stat-badge", templates);
        Assert.Contains("tiny-dot", templates);
        string modules = File.ReadAllText(Path.Combine(previewDir, "modules.js"));
        Assert.Contains("components/stat-badge/stat-badge.js", modules);
        Assert.Contains("components/tiny-dot/tiny-dot.js", modules);
        string css = File.ReadAllText(Path.Combine(previewDir, "preview.css"));
        Assert.Contains(".badge", css);
        Assert.Contains(".dot", css);
        Assert.Contains("Component", File.ReadAllText(Path.Combine(previewDir, "wxml-shim.js")));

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
                  const text = m[5];
                  if (/\S/.test(text)) stack[stack.length - 1].childNodes.push(createText(text));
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
            function findByClass(el, cls) {
              return walk(el, []).find(n => (' ' + n.className + ' ').includes(' ' + cls + ' '));
            }
            function textOf(root, cls) {
              const nodes = walk(root, []).filter(n => (' ' + n.className + ' ').includes(' ' + cls + ' '));
              return nodes.map(n => (n.childNodes || []).filter(c => c.nodeType === 3).map(c => c.nodeValue).join('')).join('|');
            }
            function componentHosts() {
              return walk(rootEl, []).filter(n => n.getAttribute('data-component') === 'stat-badge');
            }
            function click(root, cls) {
              const el = findByClass(root, cls);
              assert.ok(el && el.listeners.click && el.listeners.click.length, 'click handler on .' + cls);
              el.listeners.click[0]({ stopPropagation() {} });
            }

            const hosts0 = componentHosts();
            assert.strictEqual(hosts0.length, 1, 'one stat-badge component host rendered');
            const host = hosts0[0];
            assert.ok((' ' + host.className + ' ').includes(' awa-component '), 'host keeps awa-component class');
            assert.ok((' ' + host.className + ' ').includes(' badge-host '), 'host class passthrough');
            const badge = findByClass(host, 'badge');
            assert.ok(badge, 'component template root rendered inside host');
            assert.strictEqual(textOf(host, 'lbl'), 'Apple', 'prop from literal rendered');
            assert.strictEqual(textOf(host, 'cnt'), '3', 'prop from parent interpolation rendered');
            assert.strictEqual(textOf(host, 'clicks'), '0', 'initial internal state rendered');
            assert.strictEqual(textOf(host, 'state'), 'mounted', 'OnMount ran on ready');
            assert.strictEqual(textOf(host, 'slot-child'), 'slot memo', 'slot child rendered with parent scope');
            assert.strictEqual(textOf(host, 'dot'), 'Apple', 'nested component rendered with its prop');
            assert.strictEqual(textOf(rootEl, 'picked'), 'none');

            // Click inside the component: internal state updates, TriggerEvent reaches the parent page.
            click(host, 'badge');
            assert.strictEqual(textOf(componentHosts()[0], 'clicks'), '1', 'component state updated after click');
            assert.strictEqual(textOf(componentHosts()[0], 'state'), 'mounted', 'instance was reused after setData');
            assert.strictEqual(textOf(rootEl, 'picked'), 'Apple#1', 'component event dispatched to parent page handler');

            // Parent state update re-renders the page: component instance and state persist, props update.
            const page = window.__awauiPage;
            page.Increment({});
            assert.strictEqual(page.data.Count, 4);
            const hostAfterParentSync = componentHosts()[0];
            assert.ok(hostAfterParentSync && hostAfterParentSync !== host, 'DOM host was rebuilt on parent rerender');
            assert.strictEqual(textOf(hostAfterParentSync, 'cnt'), '4', 'prop observer updated Count');
            assert.strictEqual(textOf(hostAfterParentSync, 'clicks'), '1', 'internal state persisted across parent sync');
            assert.strictEqual(textOf(hostAfterParentSync, 'state'), 'mounted', 'component was not recreated on parent sync');
            assert.strictEqual(textOf(hostAfterParentSync, 'slot-child'), 'slot memo', 'slot content re-rendered on parent sync');
            assert.strictEqual(textOf(hostAfterParentSync, 'dot'), 'Apple', 'nested component still rendered');

            click(hostAfterParentSync, 'badge');
            assert.strictEqual(textOf(componentHosts()[0], 'clicks'), '2', 'state continues on the same instance');
            assert.strictEqual(textOf(rootEl, 'picked'), 'Apple#2');

            // Removing the component from the tree detaches it; re-adding creates a fresh instance.
            page.Hide({});
            assert.strictEqual(componentHosts().length, 0, 'wx:if=false removes the component host');
            page.ShowAgain({});
            const freshHosts = componentHosts();
            assert.strictEqual(freshHosts.length, 1, 'wx:if=true re-creates the component host');
            assert.strictEqual(textOf(freshHosts[0], 'clicks'), '0', 're-created component starts with fresh internal state');
            assert.strictEqual(textOf(freshHosts[0], 'state'), 'mounted', 're-created component ran OnMount again');
            assert.strictEqual(textOf(freshHosts[0], 'cnt'), '4', 're-created component received the current prop value');
            assert.strictEqual(textOf(freshHosts[0], 'slot-child'), 'slot memo', 're-created component renders its slot again');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script, previewDir));
    }
}
