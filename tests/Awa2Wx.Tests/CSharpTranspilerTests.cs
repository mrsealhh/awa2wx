using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Awa2Wx.Core;
using Awa2Wx.Core.CSharp;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class CSharpTranspilerTests : IDisposable
{
    private readonly string _tempDir;

    public CSharpTranspilerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-cs-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "samples", "awalens-mini", "awa2wx.json"))) return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Cannot find repo root.");
    }

    private string RunNode(string csharpSource, string jsTest, string testName)
    {
        CSharpCompileResult result = CSharpTranspiler.Compile(csharpSource, new CSharpTranspileOptions { RuntimeRequire = "./runtime/awa2wx-runtime.js" });
        string dir = Path.Combine(_tempDir, testName);
        string runtimeDir = Path.Combine(dir, "runtime");
        Directory.CreateDirectory(runtimeDir);
        File.WriteAllText(Path.Combine(dir, "csharp.js"), result.Code, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(runtimeDir, "awa2wx-runtime.js"), (string)typeof(CSharpTranspiler).Assembly
            .GetType("Awa2Wx.Core.TemplateAssets")!
            .GetMethod("Read", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!
            .Invoke(null, new object[] { "csharp-runtime.js" })!, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "test.js"), jsTest, new UTF8Encoding(false));
        var psi = new ProcessStartInfo("node", "test.js")
        {
            WorkingDirectory = dir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using Process? process = Process.Start(psi);
        string stdout = process!.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit(20000);
        Assert.True(process.ExitCode == 0, $"Node test failed (exit {process.ExitCode}):\nSTDOUT:\n{stdout}\nSTDERR:\n{stderr}\n--- JS ---\n{result.Code}");
        return stdout.Trim();
    }

    [Fact]
    public void Compiles_class_properties_methods_and_string_interpolation()
    {
        const string source = """
            namespace Demo;
            public class Counter
            {
                private int _count = 0;
                public int Count => _count;
                public void Increment() { _count++; }
                public int Add(int a, int b) { return a + b; }
                public string Label() { return $"Count={Count}"; }
            }
            """;
        const string test = """
            const assert = require('assert');
            const types = require('./csharp.js');
            const Counter = types['Demo.Counter'];
            const c = new Counter();
            assert.strictEqual(c.Count, 0);
            c.Increment(); c.Increment();
            assert.strictEqual(c.Count, 2);
            assert.strictEqual(c.Add(3, 4), 7);
            assert.strictEqual(c.Label(), 'Count=2');
            assert.ok(Counter.__view.includes('Count'));
            assert.ok(Counter.__methods.Increment);
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "counter"));
    }

    [Fact]
    public void Compiles_collections_linq_lambdas_and_explicit_constructors()
    {
        const string source = """
            using System.Collections.Generic;
            using System.Linq;
            namespace Demo;
            public sealed class Item
            {
                public int Id { get; set; }
                public string Name { get; set; }
                public bool Done { get; set; }
                public Item(int id, string name, bool done = false)
                {
                    Id = id;
                    Name = name;
                    Done = done;
                }
            }
            public static class Logic
            {
                public static int ActiveCount(List<Item> items) => items.Count(i => !i.Done);
                public static string[] ActiveNames(List<Item> items)
                {
                    return items.Where(i => !i.Done).OrderBy(i => i.Name).Select(i => i.Name).ToArray();
                }
                public static int SumIds(List<Item> items)
                {
                    int total = 0;
                    foreach (var item in items) { total += item.Id; }
                    return total;
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const types = require('./csharp.js');
            const Item = types['Demo.Item'];
            const Logic = types['Demo.Logic'];
            const list = new (require('./runtime/awa2wx-runtime.js').List)([
              new Item(1, 'beta'),
              new Item(2, 'alpha', true),
              new Item(3, 'gamma')
            ]);
            assert.strictEqual(Logic.ActiveCount(list), 2);
            assert.deepStrictEqual(Logic.ActiveNames(list), ['beta', 'gamma']);
            assert.strictEqual(Logic.SumIds(list), 6);
            const plain = require('./runtime/awa2wx-runtime.js').toPlain(list);
            assert.deepStrictEqual(plain[0], { Id: 1, Name: 'beta', Done: false });
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "linq"));
    }

    [Fact]
    public void Compiles_visibility_model_for_records_and_supports_switch_and_string_methods()
    {
        const string source = """
            using System;
            namespace Demo;
            public record Point(int X, int Y);
            public static class Text
            {
                public static string Classify(int n)
                {
                    switch (n)
                    {
                        case 0: return "zero";
                        case 1: return "one";
                        default: return n > 1 ? "many" : "negative";
                    }
                }
                public static string Clean(string input)
                {
                    var trimmed = input.Trim();
                    if (string.IsNullOrWhiteSpace(trimmed)) return "EMPTY";
                    return trimmed.ToUpper().Replace(" ", "-");
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const types = require('./csharp.js');
            const Point = types['Demo.Point'];
            const Text = types['Demo.Text'];
            const p = new Point(3, 4);
            assert.deepStrictEqual({ X: p.X, Y: p.Y }, { X: 3, Y: 4 });
            assert.deepStrictEqual(Point.__view, ['X', 'Y']);
            assert.strictEqual(Text.Classify(0), 'zero');
            assert.strictEqual(Text.Classify(1), 'one');
            assert.strictEqual(Text.Classify(5), 'many');
            assert.strictEqual(Text.Classify(-1), 'negative');
            assert.strictEqual(Text.Clean('  hello world  '), 'HELLO-WORLD');
            assert.strictEqual(Text.Clean('   '), 'EMPTY');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "records"));
    }

    [Fact]
    public void Same_csharp_logic_runs_in_dotnet_and_compiled_js_with_identical_results()
    {
        const string source = """
            using System.Collections.Generic;
            using System.Linq;
            namespace Shared;
            public static class Logic
            {
                public static int Score(List<int> xs) => xs.Where(x => x > 0).Sum(x => x * 2);
                public static string Classify(int n) => n >= 10 ? "high" : n >= 3 ? "mid" : "low";
                public static string[] Names(List<string> names) => names
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Select(n => n.Trim().ToUpper())
                    .OrderBy(n => n)
                    .ToArray();
            }
            """;

        // Run the same source on .NET via Roslyn in-memory compilation.
        var parseOptions = new Microsoft.CodeAnalysis.CSharp.CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Preview);
        Microsoft.CodeAnalysis.SyntaxTree tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source, parseOptions);
        var refs = new List<Microsoft.CodeAnalysis.MetadataReference>();
        foreach (string path in ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (File.Exists(path)) refs.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(path));
        }
        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
            "ParityTest",
            new[] { tree },
            refs,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        using var peStream = new MemoryStream();
        var emit = compilation.Emit(peStream);
        Assert.True(emit.Success, string.Join("; ", emit.Diagnostics.Select(d => d.ToString()).Take(5)));
        peStream.Position = 0;
        System.Reflection.Assembly assembly = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromStream(peStream);
        Type logicType = assembly.GetType("Shared.Logic")!;
        int score = (int)logicType.GetMethod("Score")!.Invoke(null, new object[] { new List<int> { 3, -1, 4, 10 } })!;
        string[] classify =
        {
            (string)logicType.GetMethod("Classify")!.Invoke(null, new object[] { 1 })!,
            (string)logicType.GetMethod("Classify")!.Invoke(null, new object[] { 5 })!,
            (string)logicType.GetMethod("Classify")!.Invoke(null, new object[] { 12 })!,
        };
        string[] names = (string[])logicType.GetMethod("Names")!.Invoke(null, new object[] { new List<string> { " beta ", "Alpha", "   ", "gamma" } })!;
        string dotnetResult = System.Text.Json.JsonSerializer.Serialize(new { score, classify, names });

        const string test = """
            const logic = require('./csharp.js')['Shared.Logic'];
            const { List } = require('./runtime/awa2wx-runtime.js');
            const result = {
              score: logic.Score(new List([3, -1, 4, 10])),
              classify: [logic.Classify(1), logic.Classify(5), logic.Classify(12)],
              names: logic.Names(new List([' beta ', 'Alpha', '   ', 'gamma']))
            };
            console.log(JSON.stringify(result));
            """;
        string jsResult = RunNode(source, test, "parity");
        Assert.Equal(dotnetResult, jsResult);
    }

    [Fact]
    public void Compiles_async_await_task_and_wx_bridge()
    {
        const string source = """
            using System.Threading.Tasks;
            using Awa2Wx;
            namespace Demo;
            public class AsyncCounter
            {
                public int Count { get; set; }
                public string Status { get; set; } = "idle";
                public async Task RunAsync()
                {
                    Status = "loading";
                    await Task.Delay(5);
                    Count = Count + 1;
                    await Wx.SetStorage("awa-test-key", "stored-value");
                    string saved = await Wx.GetStorage("awa-test-key");
                    Status = saved == "stored-value" ? "done" : "unexpected";
                }
                public async Task<string> EchoAsync(string text)
                {
                    await Task.Delay(1);
                    return text.ToUpper();
                }
                public async Task<string> FetchAsync(string url)
                {
                    return await Wx.Request(url);
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            (async () => {
              const C = require('./csharp.js')['Demo.AsyncCounter'];
              const c = new C();
              const p = c.RunAsync();
              assert.strictEqual(c.Status, 'loading');
              await p;
              assert.strictEqual(c.Count, 1);
              assert.strictEqual(c.Status, 'done');
              const echoed = await c.EchoAsync('abc');
              assert.strictEqual(echoed, 'ABC');
              global.wx = { request: function (opts) { assert.strictEqual(opts.url, 'https://example.test/data'); opts.success({ data: { ok: true } }); } };
              const fetched = await c.FetchAsync('https://example.test/data');
              assert.strictEqual(fetched, '{"ok":true}');
              console.log('ok');
            })().catch(err => { console.error(err); process.exit(1); });
            """;
        Assert.Equal("ok", RunNode(source, test, "async-wx"));
    }

    [Fact]
    public void Compiles_switch_expressions_patterns_and_null_conditional_operators()
    {
        const string source = """
            using System.Collections.Generic;
            namespace Demo;
            public class Classifier
            {
                public string Grade(int score) => score switch
                {
                    >= 90 => "A",
                    >= 80 => "B",
                    > 0 and < 60 => "F",
                    _ => "?"
                };
                public string Describe(string text) => text?.Trim().ToUpper() ?? "EMPTY";
                public int CountWords(List<string> items) => items?.Count ?? 0;
                public string Kind(object value) => value switch
                {
                    int n => $"int:{n}",
                    string s => $"str:{s.Length}",
                    null => "null",
                    _ => "other"
                };
                public bool HasContent(string s) => s is { Length: > 0 };
                public string OptionalName(string s) => s?.ToUpper();
                public int? MaybeLength(List<string> list) => list?.Count;
                public bool Positive(int? x) => x.HasValue && x.Value > 0;
            }
            """;
        const string test = """
            const assert = require('assert');
            const C = require('./csharp.js')['Demo.Classifier'];
            const rt = require('./runtime/awa2wx-runtime.js');
            const c = new C();
            assert.strictEqual(c.Grade(95), 'A');
            assert.strictEqual(c.Grade(85), 'B');
            assert.strictEqual(c.Grade(30), 'F');
            assert.strictEqual(c.Grade(70), '?');
            assert.strictEqual(c.Describe('  hi '), 'HI');
            assert.strictEqual(c.Describe(null), 'EMPTY');
            assert.strictEqual(c.CountWords(new rt.List(['a', 'b'])), 2);
            assert.strictEqual(c.CountWords(null), 0);
            assert.strictEqual(c.Kind(7), 'int:7');
            assert.strictEqual(c.Kind('abc'), 'str:3');
            assert.strictEqual(c.Kind(null), 'null');
            assert.strictEqual(c.Kind(true), 'other');
            assert.strictEqual(c.HasContent('abc'), true);
            assert.strictEqual(c.HasContent(''), false);
            assert.strictEqual(c.OptionalName('abc'), 'ABC');
            assert.strictEqual(c.OptionalName(null), null);
            assert.strictEqual(c.MaybeLength(new rt.List(['x'])), 1);
            assert.strictEqual(c.MaybeLength(null), null);
            assert.strictEqual(c.Positive(5), true);
            assert.strictEqual(c.Positive(null), false);
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "switch-null-conditional"));
    }

    [Fact]
    public void Fixes_inheritance_lambdas_foreach_elements_exceptions_and_tasks()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Threading.Tasks;
            namespace Demo;
            public abstract class Shape
            {
                public abstract string Name { get; }
                public virtual int Weight() => 1;
            }
            public class Circle : Shape
            {
                public override string Name => "circle";
                public override int Weight() => 2;
            }
            public class Item
            {
                public int Id { get; set; }
                public Item(int id) { Id = id; }
            }
            public static class Ops
            {
                public static int[] DoubleAll(List<int> xs) => xs.Select(x => { var y = x * 2; return y; }).ToArray();
                public static int[] Ids(List<Item> items) => items.Select(x => new { x.Id }).Select(a => a.Id).ToArray();
                public static string JoinReassigned(List<string> names)
                {
                    var outList = new List<string>();
                    foreach (var raw in names) { var s = raw.Trim(); outList.Add(s.ToUpper()); }
                    return string.Join("|", outList);
                }
                public static int[] Mutate()
                {
                    int[] a = { 9, 4, 2 };
                    a[0] /= 2;
                    a[1] += 6;
                    a[2] *= 3;
                    return a;
                }
                public static string CatchMessage()
                {
                    try { throw new InvalidOperationException("boom"); }
                    catch (Exception ex) { return ex.Message; }
                }
                public static string RethrowMessage()
                {
                    try { try { throw new InvalidOperationException("inner"); } catch { throw; } }
                    catch (Exception ex) { return ex.Message; }
                }
                public static int Rounding() => (int)Math.Round(2.5) + (int)Math.Round(3.5) + (int)Math.Round(2.5, 0, MidpointRounding.AwayFromZero);
                public static int[] Capacity()
                {
                    var l = new List<int>(10);
                    l.Add(1);
                    l.Add(2);
                    return l.ToArray();
                }
                public static async Task<int> SumAllAsync()
                {
                    var a = Task.FromResult(1);
                    var b = Task.FromResult(2);
                    var r = await Task.WhenAll(a, b);
                    return r[0] + r[1];
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            (async () => {
              const types = require('./csharp.js');
              const rt = require('./runtime/awa2wx-runtime.js');
              const Ops = types['Demo.Ops'];
              const Circle = types['Demo.Circle'];
              const Shape = types['Demo.Shape'];
              const c = new Circle();
              assert.ok(c instanceof Shape);
              assert.strictEqual(c.Name, 'circle');
              assert.strictEqual(c.Weight(), 2);
              assert.strictEqual(Circle.__view.includes('Name'), true);
              assert.deepStrictEqual(Ops.DoubleAll(new rt.List([1, 2, 3])), [2, 4, 6]);
              const Item = types['Demo.Item'];
              assert.deepStrictEqual(Ops.Ids(new rt.List([new Item(4), new Item(9)])), [4, 9]);
              assert.strictEqual(Ops.JoinReassigned(new rt.List([' a ', 'b '])), 'A|B');
              assert.deepStrictEqual(Ops.Mutate(), [4, 10, 6]);
              assert.strictEqual(Ops.CatchMessage(), 'boom');
              assert.strictEqual(Ops.RethrowMessage(), 'inner');
              assert.strictEqual(Ops.Rounding(), 2 + 4 + 3);
              assert.deepStrictEqual(Ops.Capacity(), [1, 2]);
              assert.strictEqual(await Ops.SumAllAsync(), 3);
              console.log('ok');
            })().catch(err => { console.error(err); process.exit(1); });
            """;
        Assert.Equal("ok", RunNode(source, test, "semantic-fixes"));
    }

    [Fact]
    public void Supports_local_functions_method_groups_and_record_with_expressions()
    {
        const string source = """
            using System.Collections.Generic;
            using System.Linq;
            namespace Demo;
            public record Point(int X, int Y);
            public class Calculator
            {
                private int _factor = 3;
                public static int[] Mapped(List<int> xs)
                {
                    int Triple(int value) => value * 3;
                    return xs.Select(Triple).ToArray();
                }
                public int[] Scaled(List<int> xs)
                {
                    int Scale(int value) => value * _factor;
                    return xs.Select(Scale).ToArray();
                }
                public static int[] InstanceStyle(List<int> xs, Calculator calc) => xs.Select(calc.ScalePublic).ToArray();
                public int ScalePublic(int value) => value * _factor;
                public static int SumWithLocal(List<int> xs)
                {
                    int total = 0;
                    void Add(int v) { total += v; }
                    foreach (var x in xs) Add(x);
                    return total;
                }
            }
            public static class Points
            {
                public static string Move(int x, int y)
                {
                    var p = new Point(1, 2);
                    var moved = p with { X = x, Y = y };
                    return $"{moved.X},{moved.Y}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const types = require('./csharp.js');
            const rt = require('./runtime/awa2wx-runtime.js');
            const Calculator = types['Demo.Calculator'];
            const Points = types['Demo.Points'];
            const Point = types['Demo.Point'];
            assert.deepStrictEqual(Calculator.Mapped(new rt.List([1, 2, 3])), [3, 6, 9]);
            const calc = new Calculator();
            assert.deepStrictEqual(calc.Scaled(new rt.List([1, 2])), [3, 6]);
            assert.deepStrictEqual(Calculator.InstanceStyle(new rt.List([2, 3]), calc), [6, 9]);
            assert.strictEqual(Calculator.SumWithLocal(new rt.List([1, 2, 3, 4])), 10);
            assert.strictEqual(Points.Move(7, 8), '7,8');
            const p = new Point(1, 2);
            const moved = rt.withCopy(p, { X: 5 });
            assert.strictEqual(p.X, 1);
            assert.strictEqual(moved.X, 5);
            assert.strictEqual(moved.Y, 2);
            assert.ok(moved instanceof Point);
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "local-functions-with"));
    }

    [Fact]
    public void Runtime_serializes_shared_references_flushes_async_state_and_wires_lifecycle()
    {
        const string source = """
            namespace Demo;
            public class Dummy { }
            """;
        const string test = """
            const assert = require('assert');
            (async () => {
              const rt = require('./runtime/awa2wx-runtime.js');
              const shared = { a: 1 };
              assert.deepStrictEqual(rt.toPlain([shared, shared]), [{ a: 1 }, { a: 1 }]);
              const cyc = {};
              cyc.self = cyc;
              assert.strictEqual(rt.toPlain(cyc).self, null);
              class Comp {
                constructor() { this.Loading = false; this.Done = false; this.Ready = false; this.Id = 0; }
                async OnLoad(options) { this.Loading = true; this.Id = options.id || 0; await new Promise(r => setTimeout(r, 5)); this.Loading = false; this.Done = true; }
                OnReady() { this.Ready = true; }
                Toggle() { this.Done = !this.Done; }
              }
              Comp.__view = ['Loading', 'Done', 'Ready', 'Id'];
              Comp.__methods = { Toggle: [] };
              const page = rt.createPage(new Comp());
              page.setData = function (patch) { Object.assign(this.data, patch); };
              const p = page.onLoad({ id: 42 });
              assert.strictEqual(page.data.Loading, true, 'state before first await must flush immediately');
              assert.strictEqual(page.data.Id, 42);
              await p;
              assert.strictEqual(page.data.Loading, false);
              assert.strictEqual(page.data.Done, true);
              page.onReady();
              assert.strictEqual(page.data.Ready, true);
              page.Toggle();
              assert.strictEqual(page.data.Done, false);
              console.log('ok');
            })().catch(err => { console.error(err); process.exit(1); });
            """;
        Assert.Equal("ok", RunNode(source, test, "runtime-lifecycle"));
    }

    [Fact]
    public void Reports_clear_errors_for_unsupported_csharp()
    {
        var nullableEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            public class A { public T Echo<T>(T value) => value; }
            """));
        Assert.Contains("Generic", nullableEx.Message, StringComparison.OrdinalIgnoreCase);

        var overloadEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            public class A { public int Add(int a) => a; public int Add(int a, int b) => a + b; }
            """));
        Assert.Contains("Overloaded", overloadEx.Message, StringComparison.OrdinalIgnoreCase);

        var syntaxEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("public class A { public void M( { }"));
        Assert.Contains("syntax", syntaxEx.Message, StringComparison.OrdinalIgnoreCase);
    }
}
