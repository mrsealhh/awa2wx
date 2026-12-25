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
    public void Supports_out_var_try_parse_and_dictionary_try_get_value()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Globalization;
            namespace Demo;
            public static class Parsing
            {
                public static string TryParseBasics(string a, string b, string c, string d, string e)
                {
                    int existing;
                    bool okExistingSuccess = int.TryParse(a, out existing);
                    bool okInt = int.TryParse(b, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedInt);
                    bool okLong = long.TryParse(c, out long parsedLong);
                    bool okDouble = double.TryParse(d, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedDouble);
                    bool okDecimal = decimal.TryParse("12.5", out decimal parsedDecimal);
                    bool okBool = bool.TryParse(e, out var parsedBool);
                    bool combined = int.TryParse("7", out var x) && int.TryParse("9", out var y) && x + y == 16;
                    int inside = 0;
                    if (int.TryParse("42", out int conditionVar))
                    {
                        inside = conditionVar;
                    }
                    if (!int.TryParse("oops", out int failed))
                    {
                        inside += failed;
                    }
                    int z = 5;
                    bool okBad = int.TryParse("bad", out z);
                    int total = 0;
                    {
                        if (int.TryParse("3", out int t)) total += t;
                    }
                    {
                        if (int.TryParse("4", out int t)) total += t;
                    }
                    return $"{okExistingSuccess}:{existing}|{okInt}:{parsedInt}|{okLong}:{parsedLong}|{okDouble}:{parsedDouble}|{okDecimal}:{parsedDecimal}|{okBool}:{parsedBool}|{combined}|{inside}|{okBad}:{z}|{total}";
                }
                public static string Lookup()
                {
                    var map = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };
                    string found;
                    if (map.TryGetValue("b", out var v1)) found = $"b={v1}";
                    else found = "no-b";
                    bool ok = map.TryGetValue("zz", out int missing);
                    bool okInt = map.TryGetValue("a", out int a);
                    return $"{found}|{ok}:{missing}|{okInt}:{a}";
                }
                public static string TryBool(string text)
                {
                    bool ok = bool.TryParse(text, out var flag);
                    return $"{ok}:{flag}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const P = require('./csharp.js')['Demo.Parsing'];
            assert.strictEqual(
              P.TryParseBasics('12', '345', '9000000000', '3.25', 'true'),
              'True:12|True:345|True:9000000000|True:3.25|True:12.5|True:True|True|42|False:0|7'
            );
            assert.strictEqual(P.TryParseBasics('x', 'y', 'z', 'w', 'nope'), 'False:0|False:0|False:0|False:0|True:12.5|False:False|True|42|False:0|7');
            assert.strictEqual(P.Lookup(), 'b=2|False:0|True:1');
            assert.strictEqual(P.TryBool('False'), 'True:False');
            assert.strictEqual(P.TryBool('TRUE'), 'True:True');
            assert.strictEqual(P.TryBool('maybe'), 'False:False');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "out-tryparse"));
    }

    [Fact]
    public void Supports_datetime_timespan_arithmetic_formatting_and_parsing()
    {
        const string source = """
            using System;
            using System.Globalization;
            using System.Threading.Tasks;
            namespace Demo;
            public static class Dates
            {
                public static string Basic()
                {
                    var d = new DateTime(2024, 3, 10, 8, 30, 45);
                    var d2 = new DateTime(2024, 1, 31);
                    var monthEnd = d2.AddMonths(1);
                    var nonLeap = new DateTime(2023, 1, 31).AddMonths(1);
                    var years = new DateTime(2024, 2, 29).AddYears(1);
                    var shifted = d.AddDays(5).AddHours(1).AddMinutes(29).AddSeconds(15).AddMilliseconds(500);
                    var span = d - new DateTime(2024, 3, 9, 6, 30, 45);
                    var added = d.Add(TimeSpan.FromMinutes(90));
                    var subtracted = d - TimeSpan.FromHours(8);
                    var api = $"{d.Year}-{d.Month}-{d.Day} {d.Hour}:{d.Minute}:{d.Second}|{d.Millisecond}|{d.DayOfWeek}|{d.DayOfYear}";
                    var date = d.Date;
                    var time = d.TimeOfDay;
                    var tostring = d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                        + "|" + d.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
                        + "|" + d.ToString("HH:mm", CultureInfo.InvariantCulture)
                        + "|" + d.ToString("MMM", CultureInfo.InvariantCulture)
                        + "|" + d.ToString("ddd", CultureInfo.InvariantCulture)
                        + "|" + d.ToString("dddd", CultureInfo.InvariantCulture);
                    var parsed = DateTime.Parse("2024-05-06 07:08:09", CultureInfo.InvariantCulture);
                    var parsedIso = DateTime.Parse("2024-05-06T07:08:09", CultureInfo.InvariantCulture);
                    var iso = d.ToString("o", CultureInfo.InvariantCulture);
                    return $"{api}|{monthEnd:yyyy-MM-dd}|{nonLeap:yyyy-MM-dd}|{years:yyyy-MM-dd}|{shifted:yyyy-MM-dd HH:mm:ss.fff}"
                        + $"|{span.TotalHours}|{added:HH:mm}|{subtracted:yyyy-MM-dd HH:mm:ss}|{date:yyyy-MM-dd HH:mm:ss}|{time.TotalMinutes}"
                        + $"|{tostring}|{parsed:yyyy-MM-dd HH:mm:ss}|{parsedIso == parsed}|{iso.IndexOf("2024-03-10T08:30:45") == 0}"
                        + $"|{d < shifted}|{d > shifted}|{parsed == parsedIso}|{parsed != d}";
                }
                public static string TryParseDates(string a, string b)
                {
                    if (DateTime.TryParse(a, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var okDate))
                    {
                        int okInt;
                        bool parsedInt = int.TryParse(b, out okInt);
                        var badDefault = DateTime.MinValue;
                        bool bad = DateTime.TryParse("not-a-date", out var badDate);
                        return $"{okDate:yyyy-MM-dd HH:mm}|{parsedInt}:{okInt}|{bad}:{badDate.Year}|{badDefault.Year}";
                    }
                    return "no";
                }
                public static string Spans()
                {
                    var s1 = new TimeSpan(1, 2, 3);
                    var s2 = new TimeSpan(1, 2, 3, 4, 500);
                    var f1 = TimeSpan.FromDays(1.5);
                    var f2 = TimeSpan.FromHours(2);
                    var f3 = TimeSpan.FromMinutes(1.5);
                    var f4 = TimeSpan.FromSeconds(90);
                    var f5 = TimeSpan.FromMilliseconds(1500);
                    var f6 = TimeSpan.FromTicks(10000000);
                    var neg = -s1;
                    var cmp = s1 < s2;
                    var eq = new TimeSpan(1, 2, 3) == s1;
                    return $"{s1}|{s2}|{s1.TotalHours}|{s2.Days}:{s2.Hours}:{s2.Minutes}:{s2.Seconds}:{s2.Milliseconds}"
                        + $"|{f1.TotalHours}|{f2.TotalMinutes}|{f3.TotalSeconds}|{f4.TotalMinutes}|{f5.TotalSeconds}|{f6.TotalSeconds}"
                        + $"|{(s1 + TimeSpan.FromMinutes(1))}|{(s2 - TimeSpan.FromHours(1)).TotalMinutes}|{neg}|{s1.Duration().TotalSeconds}"
                        + $"|{cmp}|{eq}|{TimeSpan.Zero.TotalSeconds}|{TimeSpan.TicksPerMinute}";
                }
                public static string NowInfo()
                {
                    var now = DateTime.Now;
                    var utc = DateTime.UtcNow;
                    var today = DateTime.Today;
                    var ticksRoundTrip = new DateTime(now.Ticks);
                    return $"{now.Year > 2000}|{utc.Year > 2000}|{today.Hour}|{ticksRoundTrip:yyyy-MM-dd}|{DateTime.IsLeapYear(2024)}|{DateTime.IsLeapYear(2023)}|{DateTime.DaysInMonth(2024, 2)}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const rt = require('./runtime/awa2wx-runtime.js');
            const D = require('./csharp.js')['Demo.Dates'];
            const basic = D.Basic();
            assert.strictEqual(
              basic,
              '2024-3-10 8:30:45|0|0|70|2024-02-29|2023-02-28|2025-02-28|2024-03-15 10:00:00.500|26|10:00|2024-03-10 00:30:45|2024-03-10 00:00:00|510.75|2024-03-10 08:30:45|20240310|08:30|Mar|Sun|Sunday|2024-05-06 07:08:09|True|True|True|False|True|True'
            );
            assert.strictEqual(D.TryParseDates('2024-05-06 07:08', '12'), '2024-05-06 07:08|True:12|False:1|1');
            assert.strictEqual(D.TryParseDates('bad', '12'), 'no');
            assert.strictEqual(
              D.Spans(),
              '01:02:03|1.02:03:04.5000000|1.0341666666666667|1:2:3:4:500|36|120|90|1.5|1.5|1|01:03:03|1503.075|-01:02:03|3723|True|True|0|600000000'
            );
            assert.strictEqual(rt.toPlain(new rt.DateTime(2024, 1, 15)), '2024-01-15T00:00:00.0000000');
            assert.strictEqual(rt.toPlain(rt.TimeSpan.FromMinutes(2)), '00:02:00');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "datetime"));
        const string nowTest = """
            const assert = require('assert');
            const D = require('./csharp.js')['Demo.Dates'];
            const info = D.NowInfo().split('|');
            assert.strictEqual(info.length, 7);
            assert.strictEqual(info[0], 'True');
            assert.strictEqual(info[1], 'True');
            assert.strictEqual(info[2], '0');
            assert.ok(/^\d{4}-\d{2}-\d{2}$/.test(info[3]), info[3]);
            assert.strictEqual(info[4], 'True');
            assert.strictEqual(info[5], 'False');
            assert.strictEqual(info[6], '29');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, nowTest, "datetime-now"));
    }

    [Fact]
    public void Supports_stringbuilder_regex_convert_and_stopwatch()
    {
        const string source = """
            using System;
            using System.Diagnostics;
            using System.Globalization;
            using System.Text;
            using System.Text.RegularExpressions;
            using System.Threading.Tasks;
            namespace Demo;
            public static class Bcl
            {
                public static string Builder()
                {
                    var sb = new StringBuilder();
                    sb.Append("Hello").Append(' ').Append(42).Append(true);
                    sb.AppendLine("!");
                    sb.Insert(5, ",");
                    sb.Remove(0, 1);
                    sb.Replace("42", "forty-two");
                    string snap = sb.ToString();
                    int len = sb.Length;
                    sb.Length = 5;
                    string shortSnap = sb.ToString();
                    sb.Clear();
                    var sb2 = new StringBuilder("abc");
                    sb2[1] = 'X';
                    sb2.AppendFormat(" {0}-{1:F2}", 7, 2.5);
                    sb2.Append("xy");
                    sb2.Remove(sb2.Length - 2, 2);
                    return $"{snap}|{len}|{shortSnap}|{sb.Length}|{sb2.Length}|{sb2.ToString()}|{sb2[0]}";
                }
                public static string Patterns()
                {
                    var m = Regex.Match("id=42, name=alice", @"id=(?<num>\d+), name=(?<name>\w+)");
                    int sum = 0;
                    foreach (Match item in Regex.Matches("a1 b22 c333", @"\d+"))
                    {
                        sum += int.Parse(item.Value);
                    }
                    var nums = Regex.Matches("a1 b22 c333", @"\d+");
                    var ignore = new Regex("hello", RegexOptions.IgnoreCase);
                    var multi = new Regex("^b", RegexOptions.Multiline);
                    var parts = Regex.Split("a1b22c", @"\d+");
                    return $"{m.Success}|{m.Value}|{m.Index}|{m.Groups[1].Value}|{m.Groups["num"].Value}|{m.Groups["name"].Value}"
                        + $"|{sum}|{nums.Count}|{nums[1].Value}|{ignore.IsMatch("HELLO")}|{multi.Matches("a\nb\nb").Count}"
                        + $"|{Regex.IsMatch("abc123", @"\d+")}|{Regex.Replace("a1b2c3", @"\d", "#")}|{ignore.Replace("Hello hello", "bye")}"
                        + $"|{string.Join(",", parts)}|{Regex.Split("x=1;y=2", @";")[1]}|{Regex.Escape("a.b+c")}";
                }
                public static string Conversions()
                {
                    string caught = "none";
                    try { Convert.ToInt32("abc"); }
                    catch (Exception ex) { caught = ex.Message.IndexOf("Format") >= 0 ? "format" : "other"; }
                    return $"{Convert.ToInt32("42")}|{Convert.ToInt32("1A", 16)}|{Convert.ToInt32(2.5)}|{Convert.ToInt32(3.5)}|{Convert.ToInt32(true)}|{(string)null == null}"
                        + $"|{Convert.ToInt64("9000000000")}|{Convert.ToDouble("3.25")}|{Convert.ToDecimal("10.50")}|{Convert.ToBoolean("true")}|{Convert.ToBoolean("False")}"
                        + $"|{Convert.ToString(true)}|{Convert.ToString(255, 16)}|{Convert.ToString(10, 2)}|{Convert.ToDouble(5)}|{caught}";
                }
                public static async Task<string> Measure()
                {
                    var sw = Stopwatch.StartNew();
                    await Task.Delay(25);
                    sw.Stop();
                    long first = sw.ElapsedMilliseconds;
                    bool running = sw.IsRunning;
                    sw.Restart();
                    await Task.Delay(10);
                    sw.Stop();
                    double secs = sw.Elapsed.TotalSeconds;
                    sw.Reset();
                    long afterReset = sw.ElapsedMilliseconds;
                    var manual = new Stopwatch();
                    manual.Start();
                    manual.Stop();
                    return $"{first >= 10}|{!running}|{secs > 0}|{afterReset == 0}|{manual.ElapsedMilliseconds >= 0}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            (async () => {
              const rt = require('./runtime/awa2wx-runtime.js');
              const B = require('./csharp.js')['Demo.Bcl'];
              assert.strictEqual(B.Builder(), 'ello, forty-twoTrue!\n|21|ello,|0|10|aXc 7-2.50|a');
              assert.strictEqual(
                B.Patterns(),
                'True|id=42, name=alice|0|42|42|alice|356|3|22|True|2|True|a#b#c#|bye bye|a,b,c|y=2|a\\.b\\+c'
              );
              assert.strictEqual(
                B.Conversions(),
                '42|26|2|4|1|True|9000000000|3.25|10.5|True|False|True|ff|1010|5|format'
              );
              assert.strictEqual(await B.Measure(), 'True|True|True|True|True');
              assert.strictEqual(rt.toPlain(new rt.StringBuilder('hi')), 'hi');
              assert.strictEqual(rt.toPlain(new rt.Regex('a+')), 'a+');
              console.log('ok');
            })().catch(err => { console.error(err); process.exit(1); });
            """;
        Assert.Equal("ok", RunNode(source, test, "bcl-runtime"));
    }

    [Fact]
    public void Same_bcl_logic_runs_in_dotnet_and_compiled_js_with_identical_results()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Globalization;
            using System.Text;
            using System.Text.RegularExpressions;
            namespace Shared;
            public static class BclLogic
            {
                public static string Run()
                {
                    var sb = new StringBuilder();
                    var d1 = new DateTime(2024, 1, 31, 8, 5, 9);
                    var d2 = d1.AddMonths(1).AddDays(2).AddHours(3);
                    sb.Append(d2.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                    sb.Append('|').Append((int)d1.DayOfWeek).Append('|').Append(d2.DayOfYear);
                    TimeSpan span = d2 - d1;
                    sb.Append('|').Append(span.Days).Append(':').Append(span.Hours).Append(':').Append(span.TotalHours.ToString("F2", CultureInfo.InvariantCulture));
                    sb.Append('|').Append(TimeSpan.FromMinutes(90).ToString());
                    sb.Append('|').Append(new DateTime(2024, 2, 29).AddYears(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                    if (int.TryParse("123", NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole)
                        && double.TryParse("2.50", NumberStyles.Float, CultureInfo.InvariantCulture, out var num))
                    {
                        sb.Append('|').Append(whole).Append('|').Append(Convert.ToString(whole * 2, 16)).Append('|').Append(num.ToString("F2", CultureInfo.InvariantCulture));
                    }
                    bool parsed = DateTime.TryParse("2024-05-06 07:08:09", CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var dt);
                    sb.Append('|').Append(parsed).Append('|').Append(dt.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture));
                    sb.Append('|').Append(Regex.IsMatch("Hello42", @"^[A-Za-z]+\d+$"));
                    sb.Append('|').Append(Regex.Replace("a1b2c3", @"\d", "#"));
                    var dict = new Dictionary<string, int> { ["x"] = 7 };
                    if (dict.TryGetValue("x", out var val) && !dict.TryGetValue("y", out var missing))
                    {
                        sb.Append('|').Append(val).Append(':').Append(missing);
                    }
                    var m = Regex.Match("q=12", @"q=(\d+)");
                    sb.Append('|').Append(m.Success).Append(':').Append(m.Groups[1].Value);
                    sb.Append('|').Append(Convert.ToBoolean("true")).Append(':').Append(Convert.ToInt32("10", 2));
                    return sb.ToString();
                }
            }
            """;

        var parseOptions = new Microsoft.CodeAnalysis.CSharp.CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Preview);
        Microsoft.CodeAnalysis.SyntaxTree tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source, parseOptions);
        var refs = new List<Microsoft.CodeAnalysis.MetadataReference>();
        foreach (string path in ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (File.Exists(path)) refs.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(path));
        }
        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
            "BclParityTest",
            new[] { tree },
            refs,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        using var peStream = new MemoryStream();
        var emit = compilation.Emit(peStream);
        Assert.True(emit.Success, string.Join("; ", emit.Diagnostics.Select(d => d.ToString()).Take(5)));
        peStream.Position = 0;
        System.Reflection.Assembly assembly = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromStream(peStream);
        Type logicType = assembly.GetType("Shared.BclLogic")!;
        string dotnetResult = (string)logicType.GetMethod("Run")!.Invoke(null, null)!;

        const string test = """
            const logic = require('./csharp.js')['Shared.BclLogic'];
            console.log(logic.Run());
            """;
        string jsResult = RunNode(source, test, "bcl-parity");
        Assert.Equal(dotnetResult, jsResult);
    }

    [Fact]
    public void Reports_clear_errors_for_unsupported_bcl_and_out_forms()
    {
        var staticEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A { public static long M() => DateTime.FromOADate(1).Ticks; }
            """));
        Assert.Contains("System.DateTime.FromOADate", staticEx.Message);
        Assert.Contains("line 2", staticEx.Message);

        var instanceEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A { public static long M(DateTime d) { var x = d.ToFileTime(); return x; } }
            """));
        Assert.Contains("System.DateTime.ToFileTime", instanceEx.Message);
        Assert.Contains("line 2", instanceEx.Message);

        var propertyEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A { public static long M(DateTime d) => d.ToBinary(); }
            """));
        Assert.Contains("System.DateTime.ToBinary", propertyEx.Message);

        var builderEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System.Text;
            public class A { public static int M(StringBuilder sb) => sb.EnsureCapacity(10); }
            """));
        Assert.Contains("System.Text.StringBuilder.EnsureCapacity", builderEx.Message);

        var outEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            using System.Globalization;
            public class A
            {
                public static void M()
                {
                    DateTime.TryParseExact("2024-01-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d);
                }
            }
            """));
        Assert.Contains("System.DateTime.TryParseExact", outEx.Message);
        Assert.Contains("line 7", outEx.Message);

        var userOutEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            public class A
            {
                public static bool TryX(string s, out int n) { n = 0; return true; }
            }
            """));
        Assert.Contains("out", userOutEx.Message);

        var lambdaOutEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A
            {
                public static Func<string, bool> M() => s => int.TryParse(s, out var n);
            }
            """));
        Assert.Contains("out variable", lambdaOutEx.Message);
    }

    [Fact]
    public void Supports_guid_local_datetime_and_optional_decimal_format_digits()
    {
        const string source = """
            using System;
            namespace Demo;
            public static class NewBits
            {
                public static string Formats(decimal a, decimal b, decimal c, int n)
                {
                    return $"{a:0.##}|{b:0.##}|{c:0.##}|{1234.5m:#,##0.00}|{a:0.00}|{n:00}";
                }
                public static string GuidBits()
                {
                    Guid id = Guid.NewGuid();
                    Guid same = Guid.Parse(id.ToString());
                    Guid none = Guid.Empty;
                    bool parsedZero = Guid.TryParse("00000000-0000-0000-0000-000000000000", out var zero);
                    bool bad = Guid.TryParse("nope", out var badId);
                    Guid copied = new Guid(id.ToString());
                    return $"{id != none}|{id == same}|{id.ToString("N").Length}|{id.ToString("B").StartsWith("{")}|{parsedZero}:{zero == Guid.Empty}|{bad}:{badId == Guid.Empty}|{copied == id}";
                }
                public static string Times()
                {
                    var d = DateTime.Now;
                    var t = DateTime.Today;
                    var u = DateTime.UtcNow;
                    return $"{d:yyyy-MM-dd HH:mm}|{t:yyyy-MM-dd HH:mm}|{u:yyyy-MM-dd HH:mm}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const N = require('./csharp.js')['Demo.NewBits'];
            assert.strictEqual(N.Formats(12.5, 3.0, 1.234, 5), '12.5|3|1.23|1,234.50|12.50|05');
            const g = N.GuidBits();
            assert.ok(/^True\|True\|32\|True\|True:True\|False:True\|True$/.test(g), g);
            const fixed = Date.UTC(2024, 0, 2, 3, 4, 5);
            Date.now = () => fixed;
            const offsetMin = new Date(fixed).getTimezoneOffset();
            const local = new Date(fixed - offsetMin * 60000);
            const pad = n => String(n).padStart(2, '0');
            const localText = local.getUTCFullYear() + '-' + pad(local.getUTCMonth() + 1) + '-' + pad(local.getUTCDate()) + ' ' + pad(local.getUTCHours()) + ':' + pad(local.getUTCMinutes());
            const todayText = localText.slice(0, 10) + ' 00:00';
            assert.strictEqual(N.Times(), localText + '|' + todayText + '|2024-01-02 03:04');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "guid-local-format"));
    }

    [Fact]
    public void Supports_bare_catch_and_component_invalidate()
    {
        const string source = """
            using System;
            namespace Demo;
            public class A : AwAUI.UI.Component
            {
                public string Run()
                {
                    try { int.Parse("not-a-number"); }
                    catch (Exception) { Invalidate(); return "caught"; }
                    return "no";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const A = require('./csharp.js')['Demo.A'];
            const a = new A();
            let synced = 0;
            a.__sync = () => { synced++; };
            assert.strictEqual(a.Run(), 'caught');
            assert.strictEqual(synced, 1);
            assert.ok(require('fs').readFileSync('./csharp.js', 'utf8').includes('__cs.invalidate(this)'));
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "bare-catch-invalidate"));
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
