using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class TemplateLoweringM3Tests : IDisposable
{
    private readonly string _tempDir;

    public TemplateLoweringM3Tests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-templates-m3-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private string WriteProject(string markup, string? configJson = null)
    {
        string project = Path.Combine(_tempDir, "proj");
        if (Directory.Exists(project)) Directory.Delete(project, recursive: true);
        Directory.CreateDirectory(Path.Combine(project, "pages"));
        File.WriteAllText(Path.Combine(project, "awa2wx.json"), configJson ?? """
            {
              "name": "template-m3",
              "preview": false,
              "pages": [
                { "name": "page", "title": "Page", "markup": "pages/Page.awaui" }
              ]
            }
            """, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(project, "pages", "Page.awaui"), markup, new UTF8Encoding(false));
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

    private static void RunPageScript(string outDir, string scriptTemplate)
    {
        string script = "const wxml = require('fs').readFileSync('miniprogram/pages/page/page.wxml', 'utf8');\n" + scriptTemplate;
        Assert.Equal("ok", RunNode(outDir, script));
    }

    [Fact]
    public void Lowers_for_switch_while_loop_blocks_and_events()
    {
        const string markup = """
            @namespace Demo.M3
            <div class="root">
              @for (var i = 0; i < Total; i++)
              {
                <div @key="i" class="num" @onclick="() => Pick(i)">@(i * i)</div>
              }
              @switch (TabKind)
              {
                case 0:
                  <text class="home">home @Label</text>
                  break;
                case 1:
                  <text class="one">one</text>
                default:
                  <text class="other">other</text>
              }
              @{ var w = 0; }
              @while (w < 3)
              {
                <text class="w">@w</text>
                @{ w++; }
              }
              @foreach (var item in Items)
              {
                @{ var doubled = item * 2; }
                <div class="dbl" @onclick="() => Pick(doubled)">@doubled</div>
                <div class="del" @onclick="() => Store.Delete(item)">x</div>
              }
              <div class="toggle" @onclick="Toggle">t</div>
              <div class="next" @onclick="NextTab">n</div>
              <div class="asyncblk" @onclick="async () => { await SaveAsync(); Done = true; }">x</div>
            </div>
            @code {
              public sealed class StoreType
              {
                public List<int> Deleted { get; } = new List<int>();
                public void Delete(int id) { Deleted.Add(id); }
              }
              [State] int _total = 3;
              [State] int _tabKind = 0;
              [State] int _picked = -1;
              [State] bool _done;
              public StoreType Store { get; } = new StoreType();
              public List<int> Items => new List<int> { 5, 7 };
              public string Label => "v" + _total;
              void Pick(int n) { _picked = n; }
              void Toggle() { }
              void NextTab() { _tabKind = (_tabKind + 1) % 3; }
              async Task SaveAsync() { await Task.Delay(1); }
            }
            """;
        string project = WriteProject(markup);
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "page", "page.wxml"));
        Assert.Contains("wx:for=\"{{__loop_0}}\"", wxml);
        Assert.Contains("wx:for-item=\"i\"", wxml);
        Assert.Matches(@"wx:key=""__key_\d+""", wxml);
        Assert.Contains("wx:for=\"{{__loop_1}}\"", wxml);
        Assert.Contains("wx:for-item=\"__w1\"", wxml);
        Assert.DoesNotContain("break;", wxml);
        Assert.Matches(@"<block wx:if=""\{\{__tpl_cond_\d+\}\}"">", wxml);
        Assert.Matches(@"<block wx:elif=""\{\{__tpl_cond_\d+\}\}"">", wxml);
        Assert.Contains("<block wx:else>", wxml);
        Assert.Matches(@"class=""asyncblk""[^>]*bindtap=""__evt_\d+""", wxml);
        Assert.Matches(@"class=""del""[^>]*data-evt=""__evt_\d+"" data-arg0=""\{\{item\.__tpl_\d+\}\}""", wxml);
        string generatedCode = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "generated", "csharp.js"));
        Assert.Contains("__loopSrc_0", generatedCode);
        Assert.Matches(@"async __evt_\d+", generatedCode);

        const string script = """
            const assert = require('assert');
            let config = null;
            global.Page = cfg => { config = cfg; };
            require('./miniprogram/pages/page/page.js');
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});

            // @for rows with loop variable, key, expression and event arg.
            const numMatch = /class="num"[^>]*data-arg0="\{\{i\.([^}]+)\}\}">\{\{i\.([^}]+)\}\}/.exec(wxml);
            assert(numMatch, 'missing @for row bindings in:\n' + wxml);
            const numArg = numMatch[1], numVal = numMatch[2];
            assert.strictEqual(page.data.__loop_0.length, 3);
            assert.deepStrictEqual(page.data.__loop_0.map(x => x[numVal]), [0, 1, 4]);
            // @while rows snapshot mutable top-level block local per iteration.
            const whileKey = /class="w">\{\{([^}]+)\}\}/.exec(wxml)[1].split('.').pop();
            assert.deepStrictEqual(page.data.__loop_1.map(x => x[whileKey]), [0, 1, 2]);
            // @foreach loop-scoped @{ var doubled = ...; } fields and expressions.
            const dblMatch = /class="dbl"[^>]*data-arg0="\{\{item\.([^}]+)\}\}">\{\{item\.([^}]+)\}\}/.exec(wxml);
            assert(dblMatch, 'missing loop-local bindings');
            const dblArg = dblMatch[1], dblVal = dblMatch[2];
            const delKey = /class="del"[^>]*data-arg0="\{\{item\.([^}]+)\}\}"/.exec(wxml)[1];
            assert.deepStrictEqual(page.data.__loop_2.map(x => [x[dblArg], x[dblVal], x[delKey]]), [[10, 10, 5], [14, 14, 7]]);

            // @switch wx:if/elif conditions and default complement.
            const condKeys = [...wxml.matchAll(/<block wx:(?:if|elif)="\{\{([^}]+)\}\}"/g)].map(m => m[1]);
            assert.strictEqual(condKeys.length, 2);
            assert.strictEqual(page.data[condKeys[0]], true);
            assert.strictEqual(page.data[condKeys[1]], false);
            page.NextTab({});
            assert.strictEqual(page.data.TabKind, 1);
            assert.strictEqual(page.data[condKeys[0]], false);
            assert.strictEqual(page.data[condKeys[1]], true);
            page.NextTab({});
            assert.strictEqual(page.data.TabKind, 2);
            assert.strictEqual(page.data[condKeys[0]], false);
            assert.strictEqual(page.data[condKeys[1]], false);

            // Events: direct loop event dispatch, loop-local event arg, member-object call wrapper.
            page.__event({ currentTarget: { dataset: { evt: 'Pick', arg0: page.data.__loop_0[2][numArg] } }, detail: {} });
            assert.strictEqual(page.data.Picked, 2);
            page.__event({ currentTarget: { dataset: { evt: 'Pick', arg0: page.data.__loop_2[1][dblArg] } }, detail: {} });
            assert.strictEqual(page.data.Picked, 14);
            const delEvt = /class="del"[^>]*data-evt="([^"]+)"/.exec(wxml)[1];
            page.__event({ currentTarget: { dataset: { evt: delEvt, arg0: page.data.__loop_2[1][delKey] } }, detail: {} });
            assert.deepStrictEqual(page.data.Store.Deleted, [7]);

            // Async block lambda wrapper returns a Task-like promise and flushes state.
            const asyncHandler = /class="asyncblk"[^>]*bindtap="([^"]+)"/.exec(wxml)[1];
            Promise.resolve(page[asyncHandler]({})).then(() => {
              assert.strictEqual(page.data.Done, true);
              console.log('ok');
            }).catch(err => { console.error(err); process.exit(1); });
            """;
        RunPageScript(result.OutputDirectory, script);
    }

    [Fact]
    public void Lowers_nested_loops_with_outer_and_inner_loop_scoped_locals()
    {
        const string markup = """
            @namespace Demo.M3
            <div class="root">
              @foreach (var g in Groups)
              {
                @{ var baseVal = g.Base; }
                @for (var j = 0; j < g.Count; j++)
                {
                  @{ var total = baseVal + j; }
                  <text @key="j" class="cell" @onclick="() => Pick(total)">@(g.Name + ":" + total)</text>
                }
              }
            </div>
            @code {
              public sealed record Group(string Name, int Base, int Count);
              [State] int _picked = -1;
              public List<Group> Groups => new List<Group> { new Group("A", 10, 2), new Group("B", 20, 3) };
              void Pick(int n) { _picked = n; }
            }
            """;
        string project = WriteProject(markup);
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "page", "page.wxml"));
        Assert.Contains("wx:for=\"{{__loop_0}}\"", wxml);
        Assert.Contains("wx:for=\"{{g.__loop_1}}\"", wxml);
        Assert.Contains("wx:for-item=\"j\"", wxml);

        const string script = """
            const assert = require('assert');
            let config = null;
            global.Page = cfg => { config = cfg; };
            require('./miniprogram/pages/page/page.js');
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            const groups = page.data.__loop_0;
            assert.strictEqual(groups.length, 2);
            const cellsA = groups[0].__loop_1;
            const cellsB = groups[1].__loop_1;
            assert.deepStrictEqual(cellsA.map(c => c.__tpl_3), ['A:10', 'A:11']);
            assert.deepStrictEqual(cellsB.map(c => c.__tpl_3), ['B:20', 'B:21', 'B:22']);
            page.__event({ currentTarget: { dataset: { evt: 'Pick', arg0: cellsB[2].__tpl_1 } }, detail: {} });
            assert.strictEqual(page.data.Picked, 22);
            console.log('ok');
            """;
        RunPageScript(result.OutputDirectory, script);
    }

    [Fact]
    public void Captures_pattern_binders_and_block_locals_and_caches_top_level_binder_evaluation()
    {
        const string markup = """
            @namespace Demo.M3
            <div class="root">
              @{ var label = "L" + Total; }
              @if (Compute() is { Length: > 0 } txt)
              {
                <div class="capture-local" @onclick="() => { Captured = label; }">x</div>
                <div class="capture-binder" @onclick="() => { Captured = txt + label; }">x</div>
                <div class="call-binder" @onclick="() => Store.Delete(txt.Length)">x</div>
                <text class="bound">@txt</text>
                <text class="bound-len">@(txt.Length * 2)</text>
              }
              <div class="noop" @onclick="Noop">x</div>
            </div>
            @code {
              public sealed class StoreType
              {
                public List<int> Deleted { get; } = new List<int>();
                public void Delete(int id) { Deleted.Add(id); }
              }
              [State] int _computeCalls;
              [State] string _captured = "";
              public StoreType Store { get; } = new StoreType();
              public int Total => 3;
              string Compute() { _computeCalls++; return "abc"; }
              void Noop() { }
            }
            """;
        string project = WriteProject(markup);
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "page", "page.wxml"));
        Assert.Matches(@"class=""capture-local""[^>]*bindtap=""__evt_\d+""", wxml);
        Assert.Matches(@"class=""capture-binder""[^>]*bindtap=""__evt_\d+""", wxml);
        Assert.Matches(@"class=""call-binder""[^>]*bindtap=""__evt_\d+""", wxml);
        string generatedCode = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "generated", "csharp.js"));
        Assert.Contains("__tpl_bind_0", generatedCode);
        Assert.Contains("__tpl_eval_0", generatedCode);

        const string script = """
            const assert = require('assert');
            let config = null;
            global.Page = cfg => { config = cfg; };
            require('./miniprogram/pages/page/page.js');
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            const handler = cls => new RegExp('class="' + cls + '"[^>]*bindtap="([^"]+)"').exec(wxml)[1];
            const callsAfterLoad = page.data.ComputeCalls;
            assert(callsAfterLoad >= 1);
            // Top-level pattern binder source is evaluated once per refresh even with several bound expressions.
            page.Noop({});
            assert.strictEqual(page.data.ComputeCalls, callsAfterLoad + 1);
            const boundKey = [...wxml.matchAll(/class="bound(?:-len)?"[^>]*>\{\{([^}]+)\}\}/g)].map(m => m[1]);
            assert.strictEqual(boundKey.length, 2);
            assert.strictEqual(page.data[boundKey[0]], 'abc');
            assert.strictEqual(page.data[boundKey[1]], 6);
            // Wrapper block lambda captures top-level block local and pattern binder variable.
            page[handler('capture-local')]({});
            assert.strictEqual(page.data.Captured, 'L3');
            page[handler('capture-binder')]({});
            assert.strictEqual(page.data.Captured, 'abcL3');
            // Top-level member call wrapper captures binder variable in its argument.
            page[handler('call-binder')]({});
            assert.deepStrictEqual(page.data.Store.Deleted, [3]);
            console.log('ok');
            """;
        RunPageScript(result.OutputDirectory, script);
    }

    [Fact]
    public void Lazy_conditional_statement_blocks_run_only_for_active_branch_and_reset_inactive_fields()
    {
        const string markup = """
            @namespace Demo.M3
            <div class="root">
              @if (Flag)
              {
                @{ var value = "on"; RecordOn(); }
                <text class="onv">@(value.Length)</text>
              }
              else
              {
                @{ var value = "off"; RecordOff(); }
                <text class="offv">@(value.Length)</text>
              }
              <div class="toggle" @onclick="Toggle">t</div>
            </div>
            @code {
              [State] bool _flag;
              [State] int _onCount;
              [State] int _offCount;
              void RecordOn() { _onCount++; }
              void RecordOff() { _offCount++; }
              void Toggle() { _flag = !_flag; }
            }
            """;
        string project = WriteProject(markup);
        string outDir = Path.Combine(_tempDir, "out");
        BuildResult result = Awa2WxCompiler.Build(project, outDir);
        string wxml = File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "pages", "page", "page.wxml"));
        Assert.Matches(@"class=""onv"">\{\{__tpl_\d+\}\}", wxml);
        Assert.Matches(@"class=""offv"">\{\{__tpl_\d+\}\}", wxml);

        const string script = """
            const assert = require('assert');
            let config = null;
            global.Page = cfg => { config = cfg; };
            require('./miniprogram/pages/page/page.js');
            const page = Object.create(config);
            page.data = JSON.parse(JSON.stringify(config.data || {}));
            page.setData = function (patch) { Object.assign(this.data, patch); };
            page.onLoad({});
            const key = cls => new RegExp('class="' + cls + '">\\{\\{([^}]+)\\}\\}').exec(wxml)[1];
            const onKey = key('onv');
            const offKey = key('offv');
            assert(page.data.OffCount >= 1);
            assert.strictEqual(page.data.OnCount, 0);
            assert.strictEqual(page.data[onKey], null);
            assert.strictEqual(page.data[offKey], 3);

            const offBefore = page.data.OffCount;
            page.Toggle({});
            assert.strictEqual(page.data.Flag, true);
            assert.strictEqual(page.data.OnCount, 1);
            assert.strictEqual(page.data.OffCount, offBefore);
            assert.strictEqual(page.data[onKey], 2);
            assert.strictEqual(page.data[offKey], null);

            const onBefore = page.data.OnCount;
            page.Toggle({});
            assert.strictEqual(page.data.Flag, false);
            assert.strictEqual(page.data.OnCount, onBefore);
            assert.strictEqual(page.data.OffCount, offBefore + 1);
            assert.strictEqual(page.data[onKey], null);
            assert.strictEqual(page.data[offKey], 3);
            console.log('ok');
            """;
        RunPageScript(result.OutputDirectory, script);
    }

    [Fact]
    public void Rejects_unsupported_m3_constructs_with_awaui_lines()
    {
        const string whenLabel = """
            @namespace Demo.M3
            <div>
              @switch (Tab)
              {
                case 1 when Tab > 0:
                  <text>a</text>
                default:
                  <text>b</text>
              }
            </div>
            @code {
              int _tab;
            }
            """;
        string project = WriteProject(whenLabel);
        var ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Matches(@"pages/Page\.awaui:5\b", ex.Message.Replace('\\', '/'));
        Assert.Contains("when", ex.Message);

        const string rangeLabel = """
            @namespace Demo.M3
            <div>
              @switch (Tab)
              {
                case 1..3:
                  <text>a</text>
              }
            </div>
            @code {
              int _tab;
            }
            """;
        project = WriteProject(rangeLabel);
        ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Matches(@"pages/Page\.awaui:5\b", ex.Message.Replace('\\', '/'));
        Assert.Contains("range", ex.Message);

        const string nonConstantCase = """
            @namespace Demo.M3
            <div>
              @switch (Tab)
              {
                case Tab:
                  <text>a</text>
              }
            </div>
            @code {
              int _tab;
            }
            """;
        project = WriteProject(nonConstantCase);
        ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Matches(@"pages/Page\.awaui:3\b", ex.Message.Replace('\\', '/'));

        const string loopReceiverCapture = """
            @namespace Demo.M3
            <div>
              @foreach (var item in Items)
              {
                <div @onclick="() => item.Store.Delete(1)">x</div>
              }
            </div>
            @code {
              public sealed class Item { public StoreType Store { get; } = new StoreType(); }
              public sealed class StoreType { public void Delete(int id) { } }
              public List<Item> Items => new List<Item>();
            }
            """;
        project = WriteProject(loopReceiverCapture);
        ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(project, Path.Combine(_tempDir, "out")));
        Assert.Matches(@"pages/Page\.awaui:5\b", ex.Message.Replace('\\', '/'));
        Assert.Contains("receiver references loop variables", ex.Message);

        Assert.Contains("@for", Assert.Throws<CompileException>(() => AwauiParser.Parse("@for (var i = 0; i < 3) { <text>@i</text> }")).Message);
        Assert.Contains("Empty expression", Assert.Throws<CompileException>(() => AwauiParser.Parse("@while () { <text>x</text> }")).Message);
        Assert.Contains("case", Assert.Throws<CompileException>(() => AwauiParser.Parse("@switch (x) { <text>x</text> }")).Message);

        // Legacy JS-subset pages (no @code / csharpTemplates) must reject new control directives explicitly.
        string legacyProject = WriteProject("""
            <div>
              @for (var i = 0; i < 2; i++)
              {
                <text>@i</text>
              }
            </div>
            """, """
            {
              "name": "legacy-m3",
              "preview": false,
              "pages": [
                { "name": "page", "title": "Page", "markup": "pages/Page.awaui", "behavior": "behavior/page.js" }
              ]
            }
            """);
        Directory.CreateDirectory(Path.Combine(legacyProject, "behavior"));
        File.WriteAllText(Path.Combine(legacyProject, "behavior", "page.js"), "Page({});", new UTF8Encoding(false));
        ex = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(legacyProject, Path.Combine(_tempDir, "out-legacy")));
        Assert.Contains("@for", ex.Message);
        Assert.Contains("line 2", ex.Message);
    }
}
