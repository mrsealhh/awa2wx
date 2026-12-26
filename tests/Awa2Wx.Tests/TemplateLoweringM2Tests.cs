using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class TemplateLoweringM2Tests : IDisposable
{
    private readonly string _tempDir;

    public TemplateLoweringM2Tests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-templates-m2-" + Guid.NewGuid().ToString("N"));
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
              "name": "template-m2",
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

    private static void RunPageScript(string outDir, string wxmlFile, string scriptTemplate)
    {
        string script = "const wxml = require('fs').readFileSync('" + wxmlFile.Replace("'", "\\'") + "', 'utf8');\n" + scriptTemplate;
        Assert.Equal("ok", RunNode(outDir, script));
    }

    [Fact]
    public void Lowers_nested_foreach_with_nested_wrappers_keys_expressions_conditions_and_events()
    {
        const string markup = """
            @namespace Demo.Templates
            <div class="root">
              @foreach (var group in Groups)
              {
                <div @key="group.Id" class="group">
                  <text class="gname">@group.Name</text>
                  @foreach (var cell in group.Cells)
                  {
                    <div @key="cell.Id" class="cell @CellClass(group, cell)" @onclick="Select(group.Id, cell.Id)">
                      <text class="label">@(group.Name + ":" + cell.Value)</text>
                      <text class="val">@cell.Value</text>
                      <text class="ids">@group.Id/@cell.Id</text>
                      @if (cell.Score > group.Threshold)
                      {
                        <text class="over">over</text>
                      }
                      @foreach (var tag in cell.Tags)
                      {
                        <text @key="tag" class="tag">@(cell.Value + "-" + tag)</text>
                      }
                    </div>
                  }
                </div>
              }
            </div>
            @code {
                public sealed record Cell(int Id, string Value, int Score, List<string> Tags);
                public sealed record Group(int Id, string Name, int Threshold, List<Cell> Cells);
                [State] List<Group> _groups = new List<Group> {
                    new Group(1, "A", 5, new List<Cell> {
                        new Cell(10, "x", 7, new List<string> { "t1", "t2" }),
                        new Cell(11, "y", 2, new List<string>())
                    }),
                    new Group(2, "B", 5, new List<Cell> {
                        new Cell(12, "z", 9, new List<string> { "t3" })
                    })
                };
                [State] int _selectedGroup;
                [State] int _selectedCell;
                public string Selected => _selectedGroup + ":" + _selectedCell;
                static string CellClass(Group g, Cell c) => c.Score > g.Threshold ? "cell hot" : "cell";
                void Select(int gid, int cid) { _selectedGroup = gid; _selectedCell = cid; }
            }
            """;
        string project = WriteProject(markup);
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "counter", "counter.wxml"));
        Assert.Contains("wx:for=\"{{__loop_0}}\"", wxml);
        Assert.Contains("wx:for-item=\"group\"", wxml);
        Assert.Contains("wx:for=\"{{group.__loop_1}}\"", wxml);
        Assert.Contains("wx:for-item=\"cell\"", wxml);
        Assert.Contains("wx:for=\"{{cell.__loop_2}}\"", wxml);
        Assert.Contains("wx:for-item=\"tag\"", wxml);
        Assert.Matches(@"wx:key=""Id""", wxml);
        Assert.Matches(@"class=""cell \{\{cell\.__tpl_\d+\}\}""", wxml);
        Assert.Matches(@"wx:if=""\{\{cell\.__tpl_cond_\d+\}\}""", wxml);
        Assert.Matches(@"data-evt=""Select"" data-arg0=""\{\{group\.Id\}\}"" data-arg1=""\{\{cell\.Id\}\}""", wxml);

        const string script = """
            const assert = require('assert');
            const path = require('path');
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve('miniprogram', 'pages', 'counter', 'counter.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            const groups = page.data.__loop_0;
            assert.strictEqual(groups.length, 2);
            assert.strictEqual(groups[0].Id, 1);
            assert.strictEqual(groups[0].Name, 'A');
            const cells = groups[0].__loop_1;
            assert.strictEqual(cells.length, 2);
            assert.strictEqual(cells[0].Id, 10);
            assert.strictEqual(cells[0].Value, 'x');
            const vals = obj => Object.keys(obj).filter(k => k.startsWith('__tpl_') || k.startsWith('__tpl_cond_')).map(k => obj[k]);
            assert(vals(cells[0]).includes('cell hot'), 'nested helper uses outer+inner vars');
            assert(vals(cells[0]).includes('A:x'));
            assert(vals(cells[0]).includes(true));
            assert(vals(cells[1]).includes('cell'));
            assert(vals(cells[1]).includes('A:y'));
            assert(vals(cells[1]).includes(false));
            assert.strictEqual(groups[1].__loop_1.length, 1);
            assert.strictEqual(groups[1].__loop_1[0].Id, 12);
            assert(vals(groups[1].__loop_1[0]).includes('cell hot'));
            const tags = cells[0].__loop_2;
            assert.strictEqual(tags.length, 2);
            assert(vals(tags[0]).includes('x-t1'), 'third loop level helper uses all outer vars');
            assert(vals(tags[1]).includes('x-t2'));
            assert.strictEqual(cells[1].__loop_2.length, 0);
            page.__event({ currentTarget: { dataset: { evt: 'Select', arg0: '2', arg1: '12' } }, detail: {} });
            assert.strictEqual(page.data.Selected, '2:12');
            assert.strictEqual(page.data.__loop_0[1].__loop_1[0].Id, 12);
            console.log('ok');
            """;
        RunPageScript(result.OutputDirectory, "miniprogram/pages/counter/counter.wxml", script);
    }

    [Fact]
    public void Lowers_if_pattern_binders_at_top_level_and_in_loops()
    {
        const string markup = """
            @namespace Demo.Templates
            <div class="root">
              @if (StarsText() is { Length: > 0 } starsText)
              {
                <div class="stars @(starsText.Length > 3 ? "long" : "short")">
                  <text class="star-text">@starsText</text>
                  <text class="star-len">@(starsText.Length * 2)</text>
                  @if (starsText.Length > 3)
                  {
                    <text class="nested">@(starsText.ToUpper())</text>
                  }
                </div>
              }
              else
              {
                <text class="empty">none</text>
              }
              @if (Num is int count && count > 0)
              {
                <text class="num">@(count * 10)</text>
              }
              @if (Maybe is { } checkedAt)
              {
                <text class="maybe">@("[" + checkedAt + "]")</text>
              }
              <div class="bump" @onclick="Bump">bump</div>
              @foreach (var row in Rows)
              {
                @if (row.Cells is { Count: > 0 } cells)
                {
                  <text class="row-cells">@(row.Name + ":" + cells.Count)</text>
                }
              }
            </div>
            @code {
                public sealed record Row(string Name, List<string> Cells);
                [State] int _count;
                [State] bool _hasStars;
                [State] bool _hasMaybe;
                public string StarsText() => _hasStars ? "12345" : "";
                public object Num => _count > 0 ? (object)_count : "zero";
                public string? Maybe => _hasMaybe ? "ready" : null;
                public List<Row> Rows => new List<Row> { new Row("R1", new List<string> { "a" }), new Row("R2", new List<string>()) };
                void Bump() { _count++; _hasStars = !_hasStars; _hasMaybe = !_hasMaybe; }
            }
            """;
        string project = WriteProject(markup);
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "counter", "counter.wxml"));
        Assert.Matches(@"class=""stars \{\{__tpl_\d+\}\}""", wxml);
        Assert.Matches(@"class=""star-text"">\{\{__tpl_\d+\}\}", wxml);
        Assert.Matches(@"class=""num"">\{\{__tpl_\d+\}\}", wxml);
        Assert.Matches(@"class=""maybe"">\{\{__tpl_\d+\}\}", wxml);
        Assert.Matches(@"wx:if=""\{\{row\.__tpl_cond_\d+\}\}""", wxml);
        Assert.Matches(@"class=""row-cells"">\{\{row\.__tpl_\d+\}\}", wxml);
        Assert.DoesNotContain("starsText", wxml);
        Assert.DoesNotContain("checkedAt", wxml);
        Assert.DoesNotContain("cells.Count", wxml);

        const string script = """
            const assert = require('assert');
            const path = require('path');
            function keyFor(cls) {
              const m = new RegExp('class="' + cls + '"[^>]*>\\{\\{([^}]+)\\}\\}').exec(wxml);
              assert(m, 'missing interpolation for ' + cls + ' in:\n' + wxml);
              return m[1];
            }
            function dynKeyFor(prefix) {
              const m = new RegExp('class="' + prefix + ' \\{\\{([^}]+)\\}\\}"').exec(wxml);
              assert(m, 'missing dynamic class for ' + prefix + ' in:\n' + wxml);
              return m[1];
            }
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve('miniprogram', 'pages', 'counter', 'counter.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            const values = () => Object.values(page.data);
            const allVals = () => {
              const out = Object.values(page.data);
              (page.data.__loop_0 || []).forEach(o => Object.values(o).forEach(v => out.push(v)));
              return out;
            };
            assert.strictEqual(page.data[keyFor('star-text')], null);
            assert(!allVals().includes('12345'));
            assert(!allVals().includes('10'));
            assert(!allVals().includes('[ready]'));
            assert.strictEqual(page.data.__loop_0.length, 2);
            const rowVals = page.data.__loop_0[0];
            assert(Object.values(rowVals).includes(true));
            assert(Object.values(rowVals).includes('R1:1'));
            assert(Object.values(page.data.__loop_0[1]).includes(false));
            page.Bump({});
            assert.strictEqual(page.data.Count, 1);
            assert.strictEqual(page.data[keyFor('star-text')], '12345');
            assert.strictEqual(page.data[keyFor('star-len')], 10);
            assert.strictEqual(page.data[dynKeyFor('stars')], 'long');
            assert.strictEqual(page.data[keyFor('nested')], '12345');
            assert.strictEqual(page.data[keyFor('num')], 10);
            assert.strictEqual(page.data[keyFor('maybe')], '[ready]');
            page.Bump({});
            assert.strictEqual(page.data.Count, 2);
            assert(!allVals().includes('12345'));
            assert(!allVals().includes('[ready]'));
            console.log('ok');
            """;
        RunPageScript(result.OutputDirectory, "miniprogram/pages/counter/counter.wxml", script);
    }

    [Fact]
    public void Lowers_inline_statement_blocks_with_refresh_hook_and_branch_scoping()
    {
        const string markup = """
            @namespace Demo.Templates
            <div class="root">
              @{
                var page = BuildPage(Offset);
                var columns = BuildColumns(page);
                var scaled = page.Total;
                scaled = scaled * 10;
                Record(page.Total);
              }
              <text class="total">@page.Total</text>
              <text class="cols">@columns.Count</text>
              <text class="scaled">@scaled</text>
              @foreach (var col in columns)
              {
                <span @key="col" class="col">@(page.Prefix + col)</span>
              }
              @if (StepKind == 0)
              {
                @{ var label = "shown-" + page.Total; }
                <text class="label">@label</text>
              }
              else if (StepKind == 1)
              {
                @{ var label = "one-" + page.Total; }
                <text class="label">@label</text>
              }
              else
              {
                @{ var label = "hidden"; }
                <text class="label">@label</text>
              }
              <div class="next" @onclick="Next">next</div>
            </div>
            @code {
                public sealed record PageInfo(int Total, string Prefix);
                [State] int _step;
                [State] int _lastRecorded;
                public int StepKind => _step % 3;
                int Offset => _step;
                void Record(int value) { _lastRecorded = value; }
                PageInfo BuildPage(int offset) => new PageInfo(offset * 2 + 1, "p" + offset + "-");
                List<string> BuildColumns(PageInfo page)
                {
                    var list = new List<string>();
                    for (int i = 0; i < page.Total; i++) list.Add("c" + i);
                    return list;
                }
                void Next() { _step++; }
            }
            """;
        string project = WriteProject(markup);
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "counter", "counter.wxml"));
        Assert.DoesNotContain("@{", wxml);
        Assert.Matches(@"class=""total"">\{\{__tpl_\d+\}\}", wxml);
        Assert.Matches(@"class=""cols"">\{\{__tpl_\d+\}\}", wxml);
        Assert.Matches(@"class=""label"">\{\{__tpl_\d+\}\}", wxml);
        Assert.Matches(@"wx:for=""\{\{__loop_\d+\}\}""", wxml);
        string tplSource = result.CSharp!.Types.Any(t => t.FullName == "Demo.Templates.Counter") ? "ok" : "missing";
        Assert.Equal("ok", tplSource);
        string generatedCode = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "generated", "csharp.js"));
        Assert.Contains("__tplRefresh", generatedCode);
        Assert.Contains("__tplL_", generatedCode);

        const string script = """
            const assert = require('assert');
            const path = require('path');
            function keyFor(cls) {
              const m = new RegExp('class="' + cls + '"[^>]*>\\{\\{([^}]+)\\}\\}').exec(wxml);
              assert(m, 'missing interpolation for ' + cls + ' in:\n' + wxml);
              return m[1];
            }
            const labelKeys = [...wxml.matchAll(/class="label">\{\{([^}]+)\}\}/g)].map(m => m[1]);
            assert.strictEqual(labelKeys.length, 3);
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve('miniprogram', 'pages', 'counter', 'counter.js'));
            assert(!('__tplRefresh' in config), '__tplRefresh is an internal hook, not a page method');
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            assert.strictEqual(page.data[keyFor('total')], 1);
            assert.strictEqual(page.data[keyFor('cols')], 1);
            assert.strictEqual(page.data[keyFor('scaled')], 10);
            assert.strictEqual(page.data.LastRecorded, 1);
            assert.strictEqual(page.data[labelKeys[0]], 'shown-1');
            let loopKey = /wx:for="\{\{(__loop_\d+)\}\}"/.exec(wxml)[1];
            const colKey = /class="col"[^>]*>\{\{([^}]+)\}\}/.exec(wxml)[1].split('.').pop();
            assert.strictEqual(page.data[loopKey].length, 1);
            assert.strictEqual(page.data[loopKey][0][colKey], 'p0-c0');
            page.Next({});
            assert.strictEqual(page.data[keyFor('total')], 3);
            assert.strictEqual(page.data[keyFor('cols')], 3);
            assert.strictEqual(page.data[keyFor('scaled')], 30);
            assert.strictEqual(page.data.LastRecorded, 3);
            assert.strictEqual(page.data[labelKeys[1]], 'one-3');
            assert.strictEqual(page.data[loopKey].length, 3);
            assert.strictEqual(page.data[loopKey][2][colKey], 'p1-c2');
            page.Next({});
            assert.strictEqual(page.data[keyFor('total')], 5);
            assert.strictEqual(page.data[labelKeys[2]], 'hidden');
            page.Next({});
            assert.strictEqual(page.data[keyFor('total')], 7);
            assert.strictEqual(page.data[labelKeys[0]], 'shown-7');
            console.log('ok');
            """;
        RunPageScript(result.OutputDirectory, "miniprogram/pages/counter/counter.wxml", script);
    }

    [Fact]
    public void Lowers_block_lambda_events_at_top_level_and_in_loops()
    {
        const string markup = """
            @namespace Demo.Templates
            <div class="root">
              <text class="count">@Count</text>
              <text class="label">@Label</text>
              <div class="inc" @onclick="() => { Count++; }">inc</div>
              <div class="add" @onclick="() => { Count += 2; }">add</div>
              <div class="triple" @onclick="() => { Count++; Count++; Count++; }">triple</div>
              <input class="query" value="@Query" @oninput="e => { Query = e.Value; }" />
              @foreach (var n in Nums)
              {
                <div class="pick @n" @onclick="() => { Pick(n); }">@n</div>
              }
            </div>
            @code {
                [State] int _count;
                [State] int _picked;
                [State] string _query = "";
                public string Label => "v" + Count + ":" + Query;
                public List<int> Nums => new List<int> { 4, 5 };
                void Pick(int n) { _picked = n; }
            }
            """;
        string project = WriteProject(markup);
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "counter", "counter.wxml"));
        Assert.Matches(@"class=""inc""[^>]*bindtap=""__evt_\d+""", wxml);
        Assert.Matches(@"class=""add""[^>]*bindtap=""__evt_\d+""", wxml);
        Assert.Matches(@"class=""triple""[^>]*bindtap=""__evt_\d+""", wxml);
        Assert.Matches(@"class=""pick \{\{[^}]+\}\}""[^>]*data-evt=""Pick"" data-arg0=""\{\{[^}]+\}\}""", wxml);

        const string script = """
            const assert = require('assert');
            const path = require('path');
            function handler(cls, attr) {
              attr = attr || 'bindtap';
              const m = new RegExp('class="' + cls + '"[^>]*' + attr + '="([^"]+)"').exec(wxml);
              assert(m, 'missing handler for ' + cls);
              return m[1];
            }
            function keyFor(cls) {
              const m = new RegExp('class="' + cls + '">\\{\\{([^}]+)\\}\\}').exec(wxml);
              assert(m, 'missing interpolation for ' + cls);
              return m[1];
            }
            let config = null;
            global.Page = cfg => { config = cfg; };
            require(path.resolve('miniprogram', 'pages', 'counter', 'counter.js'));
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            assert.strictEqual(page.data.Count, 0);
            page[handler('inc')]({});
            assert.strictEqual(page.data.Count, 1);
            assert.strictEqual(page.data[keyFor('count')], 1);
            assert.strictEqual(page.data[keyFor('label')], 'v1:');
            page[handler('add')]({});
            assert.strictEqual(page.data.Count, 3);
            assert.strictEqual(page.data[keyFor('label')], 'v3:');
            page[handler('triple')]({});
            assert.strictEqual(page.data.Count, 6);
            page[handler('query', 'bindinput')]({ detail: { value: 'hi' } });
            assert.strictEqual(page.data.Query, 'hi');
            assert.strictEqual(page.data[keyFor('label')], 'v6:hi');
            page.__event({ currentTarget: { dataset: { evt: 'Pick', arg0: '5' } }, detail: {} });
            assert.strictEqual(page.data.Picked, 5);
            console.log('ok');
            """;
        RunPageScript(result.OutputDirectory, "miniprogram/pages/counter/counter.wxml", script);
    }

    [Fact]
    public void Rejects_unsupported_m2_constructs_with_awaui_lines()
    {
        const string unsupportedStatement = """
            @namespace Demo.Templates
            <div>
              @{
                var x = 1;
                for (int i = 0; i < 3; i++) { x++; }
              }
              <text>@x</text>
            </div>
            @code {
                public int A => 1;
            }
            """;
        string project = WriteProject(unsupportedStatement);
        var ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Matches(@"pages/Counter\.awaui:3\b", ex.Message.Replace('\\', '/'));
        Assert.Contains("Unsupported statement", ex.Message);

        const string blockInLoop = """
            @namespace Demo.Templates
            <div>
              @foreach (var item in Items)
              {
                @{ for (int j = 0; j < 2; j++) { } }
                <text>@item</text>
              }
            </div>
            @code {
                public List<int> Items => new List<int> { 1, 2 };
            }
            """;
        project = WriteProject(blockInLoop);
        ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Matches(@"pages/Counter\.awaui:5\b", ex.Message.Replace('\\', '/'));
        Assert.Contains("Unsupported statement", ex.Message);

        const string nestedBinder = """
            @namespace Demo.Templates
            <div>
              @if (Pair is { Inner: { } value })
              {
                <text>@value</text>
              }
            </div>
            @code {
                public sealed record PairInfo(string Inner);
                public PairInfo Pair => new PairInfo("x");
            }
            """;
        project = WriteProject(nestedBinder);
        ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Matches(@"pages/Counter\.awaui:3\b", ex.Message.Replace('\\', '/'));
        Assert.Contains("nested inside a subpattern", ex.Message);

        const string multiParamLambda = """
            @namespace Demo.Templates
            <div>
              <div @onclick="(a, b) => Foo()">x</div>
            </div>
            @code {
                void Foo() { }
            }
            """;
        project = WriteProject(multiParamLambda);
        ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Matches(@"pages/Counter\.awaui:3\b", ex.Message.Replace('\\', '/'));
        Assert.Contains("more than one parameter", ex.Message);

        const string valuePatternBinder = """
            @namespace Demo.Templates
            <div>
              <text>@(Num is int n ? n : 0)</text>
            </div>
            @code {
                public object Num => 1;
            }
            """;
        project = WriteProject(valuePatternBinder);
        ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Matches(@"pages/Counter\.awaui:3\b", ex.Message.Replace('\\', '/'));
        Assert.Contains("only supported in @if", ex.Message);

        const string unsupportedLoopVar = """
            @namespace Demo.Templates
            <div>
              @foreach (var item in Items)
              {
                @foreach (var item in item.Children)
                {
                  <text>@item</text>
                }
              }
            </div>
            @code {
                public List<Item> Items => new List<Item>();
                public sealed class Item { public List<int> Children { get; } = new List<int>(); }
            }
            """;
        project = WriteProject(unsupportedLoopVar);
        ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Matches(@"pages/Counter\.awaui:5\b", ex.Message.Replace('\\', '/'));
        Assert.Contains("conflicts", ex.Message);
    }
}
