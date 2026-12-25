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
              console.log('ok');
            })().catch(err => { console.error(err); process.exit(1); });
            """;
        Assert.Equal("ok", RunNode(source, test, "async-wx"));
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
