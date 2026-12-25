using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class MarkupTemplateTests : IDisposable
{
    private readonly string _tempDir;

    public MarkupTemplateTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-templates-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private string WriteProject(string markup, string? configJson = null, string? extraCSharp = null, string? extraFilePath = null)
    {
        string project = Path.Combine(_tempDir, "proj");
        if (Directory.Exists(project)) Directory.Delete(project, recursive: true);
        Directory.CreateDirectory(Path.Combine(project, "pages"));
        File.WriteAllText(Path.Combine(project, "awa2wx.json"), configJson ?? """
            {
              "name": "template-demo",
              "preview": false,
              "pages": [
                { "name": "counter", "title": "Counter", "markup": "pages/Counter.awaui" }
              ]
            }
            """, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(project, "pages", "Counter.awaui"), markup, new UTF8Encoding(false));
        if (extraCSharp != null && extraFilePath != null)
        {
            string full = Path.Combine(project, extraFilePath);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, extraCSharp, new UTF8Encoding(false));
        }
        return project;
    }

    private static string RunNode(string workingDir, string script)
    {
        string scriptPath = Path.Combine(workingDir, "verify.js");
        File.WriteAllText(scriptPath, script, new UTF8Encoding(false));
        var psi = new ProcessStartInfo("node", "verify.js")
        {
            WorkingDirectory = workingDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using Process? process = Process.Start(psi);
        string stdout = process!.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit(20000);
        Assert.True(process.ExitCode == 0, $"Node failed ({process.ExitCode}):\n{stdout}\n{stderr}");
        return stdout.Trim();
    }

    [Fact]
    public void Lowers_top_level_csharp_expressions_conditions_and_strings()
    {
        const string markup = """
            @namespace Demo.Templates
            @using System.Globalization
            <div class="root">
              <text class="fmt">@Format(Count)</text>
              <text class="ternary">@(Count > 1 ? "many" : "one")</text>
              <text class="rows">@Rows.ToString("N0", CultureInfo.InvariantCulture)</text>
              <text class="upper">@Name.ToUpper()</text>
              <text class="maybe">@(Maybe?.Trim() ?? "none")</text>
              <text class="switcher">@(Count switch { 0 => "zero", 1 => "one", _ => "many" })</text>
              <div class="badge @(Count > 1 ? "hot" : "cold")">@Count</div>
              @if (IsMany())
              {
                <text class="flag">many!</text>
              }
              else
              {
                <text class="flag">few</text>
              }
              <div class="btn" @onclick="Inc">inc</div>
            </div>
            @code {
                [State] int _count = 1;
                string _maybe = "  hi  ";
                public string Name => "n" + Count;
                public long Rows => Count * 1000L;
                public string Maybe => _maybe;
                string Format(int n) => n > 1 ? $"{n} items" : "1 item";
                bool IsMany() => Count > 1;
                void Inc() => Count++;
            }
            """;
        string project = WriteProject(markup);
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "counter", "counter.wxml"));
        Assert.Contains("{{__tpl_", wxml);
        Assert.Matches(@"wx:if=""\{\{__tpl_cond_\d+\}\}""", wxml);
        Assert.Matches(@"class=""badge \{\{__tpl_\d+\}\}""", wxml);

        const string script = """
            const assert = require('assert');
            const fs = require('fs');
            const path = require('path');
            const root = 'miniprogram';
            const wxml = fs.readFileSync(path.join(root, 'pages', 'counter', 'counter.wxml'), 'utf8');
            function keyFor(cls) {
              const m = new RegExp('class="' + cls + '">\\{\\{([^}]+)\\}\\}').exec(wxml);
              assert(m, 'missing interpolation for ' + cls + ' in:\n' + wxml);
              return m[1];
            }
            const condMatch = /wx:if="\{\{([^}]+)\}\}"/.exec(wxml);
            assert(condMatch, 'missing wx:if');
            const condKey = condMatch[1];
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve(root, 'pages', 'counter', 'counter.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            assert.strictEqual(page.data[keyFor('fmt')], '1 item');
            assert.strictEqual(page.data[keyFor('ternary')], 'one');
            assert.strictEqual(page.data[keyFor('rows')], '1,000');
            assert.strictEqual(page.data[keyFor('upper')], 'N1');
            assert.strictEqual(page.data[keyFor('maybe')], 'hi');
            assert.strictEqual(page.data[keyFor('switcher')], 'one');
            assert.strictEqual(page.data[condKey], false);
            page.Inc();
            assert.strictEqual(page.data.Count, 2);
            assert.strictEqual(page.data[keyFor('fmt')], '2 items');
            assert.strictEqual(page.data[keyFor('ternary')], 'many');
            assert.strictEqual(page.data[keyFor('rows')], '2,000');
            assert.strictEqual(page.data[keyFor('upper')], 'N2');
            assert.strictEqual(page.data[keyFor('switcher')], 'many');
            assert.strictEqual(page.data[condKey], true);
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Lowers_foreach_loop_wrappers_members_helpers_conditions_keys_and_events()
    {
        const string markup = """
            @namespace Demo.Templates
            <div>
              <div class="list">
                @foreach (var item in Items)
                {
                  <div @key="item.Id" class="row @RowClass(item)" @onclick="Select(item.Id)">
                    <text class="name">@item.Name</text>
                    <text class="meta">@Format(item.Count)</text>
                    @if (item.Count > 0)
                    {
                      <text class="pos">positive</text>
                    }
                    <text class="rowcls">@RowClass(item)</text>
                    <div class="lam" @onclick="() => Select(item.Id)">pick</div>
                  </div>
                }
              </div>
              <div class="add" @onclick="Add">add</div>
            </div>
            @code {
                public sealed record Item(int Id, string Name, int Count, bool Selected);
                [State] List<Item> _items = new List<Item> { new Item(1, "A", 2, true), new Item(2, "B", 0, false) };
                [State] int _selected;
                public int SelectedId => _selected;
                string Format(int n) => n > 0 ? n + "!" : "none";
                static string RowClass(Item item) => item.Selected ? "row sel" : "row";
                void Select(int id) { _selected = id; }
                void Add() { _items.Add(new Item(3, "C", 1, true)); }
            }
            """;
        string project = WriteProject(markup);
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "counter", "counter.wxml"));
        Assert.Contains("wx:for=\"{{__loop_0}}\"", wxml);
        Assert.Contains("wx:for-item=\"item\"", wxml);
        Assert.Contains("wx:key=\"Id\"", wxml);
        Assert.Contains("{{item.Name}}", wxml);
        Assert.Matches(@"\{\{item\.__tpl_\d+\}\}", wxml);
        Assert.Matches(@"class=""row \{\{item\.__tpl_\d+\}\}""", wxml);
        Assert.Matches(@"wx:if=""\{\{item\.__tpl_cond_\d+\}\}""", wxml);
        Assert.Matches(@"(?s)class=""list"".*?data-evt=""Select"".*?data-evt=""Select""", wxml);

        const string script = """
            const assert = require('assert');
            const path = require('path');
            const root = 'miniprogram';
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve(root, 'pages', 'counter', 'counter.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            let rows = page.data.__loop_0;
            assert(Array.isArray(rows), '__loop_0 should be an array');
            assert.strictEqual(rows.length, 2);
            assert.strictEqual(rows[0].Id, 1);
            assert.strictEqual(rows[0].Name, 'A');
            assert.strictEqual(rows[1].Name, 'B');
            const vals = obj => Object.keys(obj).filter(k => k.startsWith('__tpl_')).map(k => obj[k]);
            assert(vals(rows[0]).includes('2!'));
            assert(vals(rows[0]).includes('row sel'));
            assert(vals(rows[0]).includes(true));
            assert(vals(rows[1]).includes('none'));
            assert(vals(rows[1]).includes('row'));
            assert(vals(rows[1]).includes(false));
            page.__event({ currentTarget: { dataset: { evt: 'Select', arg0: '2' } } });
            assert.strictEqual(page.data.SelectedId, 2);
            page.__event({ currentTarget: { dataset: { evt: 'Select', arg0: '1' } } });
            assert.strictEqual(page.data.SelectedId, 1);
            page.Add();
            rows = page.data.__loop_0;
            assert.strictEqual(rows.length, 3);
            assert.strictEqual(rows[2].Name, 'C');
            assert(vals(rows[2]).includes('1!'));
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Lowers_lambda_events_method_groups_and_input_event_lambdas()
    {
        const string markup = """
            @namespace Demo.Templates
            <div class="root">
              <text class="label">@Label</text>
              <div class="clear" @onclick="() => Store.ClearFilters()">clear</div>
              <div class="inc" @onclick="() => Store.Count++">inc</div>
              <div class="load" @onclick="() => _ = LoadAsync()">load</div>
              <div class="group" @onclick="Store.ClearFilters">group</div>
              <input class="search" value="@Query" @oninput="e => OnSearch(e.Value)" />
            </div>
            @code {
                public sealed class StoreModel
                {
                    public int Count;
                    public void ClearFilters() { Count = 0; }
                }
                public StoreModel Store { get; } = new StoreModel();
                [State] string _query = "";
                public string Label => Store.Count + ":" + Query;
                async System.Threading.Tasks.Task LoadAsync()
                {
                    await System.Threading.Tasks.Task.Delay(1);
                    Store.Count = Store.Count + 10;
                }
                void OnSearch(string value) { _query = value; }
            }
            """;
        string project = WriteProject(markup);
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "counter", "counter.wxml"));
        Assert.Matches(@"class=""clear""[^>]*bindtap=""__evt_\d+""", wxml);
        Assert.Matches(@"class=""inc""[^>]*bindtap=""__evt_\d+""", wxml);
        Assert.Matches(@"class=""load""[^>]*bindtap=""__evt_\d+""", wxml);
        Assert.Matches(@"class=""group""[^>]*bindtap=""__evt_\d+""", wxml);
        Assert.Matches(@"class=""search""[^>]*bindinput=""__evt_\d+""", wxml);

        const string script = """
            const assert = require('assert');
            const fs = require('fs');
            const path = require('path');
            const root = 'miniprogram';
            const wxml = fs.readFileSync(path.join(root, 'pages', 'counter', 'counter.wxml'), 'utf8');
            function handler(cls, attr) {
              const m = new RegExp('class="' + cls + '"[^>]*' + attr + '="([^"]+)"').exec(wxml);
              assert(m, 'missing handler for ' + cls);
              return m[1];
            }
            (async () => {
              let config = null;
              global.Page = cfg => { config = cfg; };
              require(path.resolve(root, 'pages', 'counter', 'counter.js'));
              const page = Object.create(config);
              page.data = JSON.parse(JSON.stringify(config.data || {}));
              page.setData = function (patch) { Object.assign(this.data, patch); };
              page.onLoad({});
              assert.strictEqual(page.data.Label, '0:');
              await page[handler('inc', 'bindtap')]({});
              await page[handler('inc', 'bindtap')]({});
              assert.strictEqual(page.data.Label, '2:');
              await page[handler('clear', 'bindtap')]({});
              assert.strictEqual(page.data.Label, '0:');
              await page[handler('inc', 'bindtap')]({});
              await page[handler('group', 'bindtap')]({});
              assert.strictEqual(page.data.Label, '0:');
              page[handler('search', 'bindinput')]({ detail: { value: 'abc' } });
              assert.strictEqual(page.data.Query, 'abc');
              assert.strictEqual(page.data.Label, '0:abc');
              await page[handler('load', 'bindtap')]({});
              assert.strictEqual(page.data.Label, '10:abc');
              console.log('ok');
            })().catch(e => { console.error(e); process.exit(1); });
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Lowers_component_page_with_csharpTemplates_opt_in()
    {
        const string markup = """
            <div>
              <text class="label">@(Label())</text>
              <text class="plain">@Name</text>
            </div>
            """;
        string project = WriteProject(
            markup,
            """
            {
              "name": "flag-demo",
              "preview": false,
              "csharp": { "sources": ["logic/FlagPage.cs"] },
              "pages": [
                { "name": "counter", "markup": "pages/Counter.awaui", "component": "Demo.FlagPage", "csharpTemplates": true }
              ]
            }
            """,
            """
            namespace Demo;
            public partial class FlagPage
            {
                public string Name => "flag";
                public string Label() => Name.ToUpper();
            }
            """,
            "logic/FlagPage.cs");
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "counter", "counter.wxml"));
        Assert.Matches(@"class=""label"">\{\{__tpl_\d+\}\}", wxml);
        Assert.Contains("class=\"plain\">{{Name}}", wxml);
        const string script = """
            const assert = require('assert');
            const path = require('path');
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve('miniprogram', 'pages', 'counter', 'counter.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            assert.strictEqual(page.data.Name, 'flag');
            assert(Object.values(page.data).includes('FLAG'));
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(result.OutputDirectory, script));
    }

    [Fact]
    public void Reports_template_expression_errors_with_awaui_line()
    {
        const string markup = """
            @namespace Demo.Templates
            <div>
              <text>@(MissingSymbol + 1)</text>
            </div>
            @code {
                public int Count => 1;
            }
            """;
        string project = WriteProject(markup);
        var ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Matches(@"pages/Counter\.awaui:3\b", ex.Message.Replace('\\', '/'));
        Assert.Contains("MissingSymbol", ex.Message);
    }

    [Fact]
    public void Rejects_unsupported_lambda_body_and_nested_loop_with_clear_errors()
    {
        const string blockLambda = """
            @namespace Demo.Templates
            <div>
              @foreach (var item in Items)
              {
                <div @onclick="() => { Select(item.Id); }">x</div>
              }
            </div>
            @code {
                [State] List<int> _items = new List<int> { 1, 2 };
                void Select(int id) { }
            }
            """;
        string project = WriteProject(blockLambda);
        var ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Contains("pages/Counter.awaui:", ex.Message);
        Assert.Contains("block bodies", ex.Message);

        const string nestedLoop = """
            @namespace Demo.Templates
            <div>
              @foreach (var row in Rows)
              {
                @foreach (var cell in row.Cells)
                {
                  <text>@cell</text>
                }
              }
            </div>
            @code {
                public List<int> Rows => new List<int>();
            }
            """;
        project = WriteProject(nestedLoop);
        ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Contains("pages/Counter.awaui:5", ex.Message);
        Assert.Contains("Nested @foreach", ex.Message);
    }
}
