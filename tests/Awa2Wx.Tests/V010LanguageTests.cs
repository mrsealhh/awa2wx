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

public sealed class V010LanguageTests : IDisposable
{
    private readonly string _tempDir;

    public V010LanguageTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-v010-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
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

    private static string RunDotNet(string source, string typeName, string methodName)
    {
        var parseOptions = new Microsoft.CodeAnalysis.CSharp.CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Preview);
        Microsoft.CodeAnalysis.SyntaxTree tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source, parseOptions);
        var refs = new List<Microsoft.CodeAnalysis.MetadataReference>();
        foreach (string path in ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (File.Exists(path)) refs.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(path));
        }
        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
            "V010ParityTest",
            new[] { tree },
            refs,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        using var peStream = new MemoryStream();
        var emit = compilation.Emit(peStream);
        Assert.True(emit.Success, string.Join("; ", emit.Diagnostics.Select(d => d.ToString()).Take(5)));
        peStream.Position = 0;
        System.Reflection.Assembly assembly = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromStream(peStream);
        Type type = assembly.GetType(typeName)!;
        return (string)type.GetMethod(methodName)!.Invoke(null, null)!;
    }

    [Fact]
    public void User_defined_out_parameters_support_multiple_outs_existing_out_and_out_discard()
    {
        const string source = """
            using System;
            using System.Globalization;
            namespace Demo;
            public static class OutOps
            {
                public static double Cached;
                public static bool TryParseNumber(string text, out double value)
                {
                    value = 0;
                    if (text is null) return false;
                    string s = text.Trim();
                    if (s.Length == 0) return false;
                    bool negative = false;
                    if (s[0] == '+' || s[0] == '-')
                    {
                        negative = s[0] == '-';
                        s = s.Substring(1).TrimStart();
                    }
                    NumberStyles style = s.IndexOf(',') >= 0 ? NumberStyles.Float | NumberStyles.AllowThousands : NumberStyles.Float;
                    if (!double.TryParse(s, style, CultureInfo.InvariantCulture, out double parsed)) return false;
                    if (double.IsNaN(parsed) || double.IsInfinity(parsed)) return false;
                    value = negative ? -parsed : parsed;
                    if (value == 0) value = 0;
                    return true;
                }
                public static bool TryParseIntegerLike(string text, out long value)
                {
                    string s = text.Trim();
                    return long.TryParse(s, NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out value);
                }
                public static bool Forward(string text, out double value)
                {
                    return TryParseNumber(text, out value);
                }
                public static bool TrySplit(string text, out string left, out string right)
                {
                    int idx = text.IndexOf(':');
                    if (idx < 0) { left = ""; right = ""; return false; }
                    left = text.Substring(0, idx);
                    right = text.Substring(idx + 1);
                    return true;
                }
                public static int ParseOr(string text, int fallback)
                {
                    if (TryParseNumber(text, out var v) && v > 0) return (int)v;
                    double existing = 7;
                    bool ok = TryParseNumber(text, out existing);
                    if (ok) return (int)existing;
                    return fallback;
                }
                public static string Run()
                {
                    string a = "abc";
                    double d = 1;
                    bool ok1 = TryParseNumber("1,234.5", out d);
                    bool ok2 = TryParseNumber("nope", out _);
                    bool ok3 = TrySplit("x:y", out var left, out var right);
                    double v = 0;
                    bool ok4 = TryParseNumber("12.5", out v) && v > 10;
                    if (TryParseNumber("-3.5", out var neg) && neg < 0) { a = $"neg:{neg}"; }
                    else { a = "bad"; }
                    double scope = 0;
                    if (!TryParseNumber("bad", out scope)) scope = -1;
                    int parseOr = ParseOr("42", 0);
                    double existing = 9;
                    bool okExisting = TryParseNumber("8.25", out existing) && existing == 8.25;
                    bool okProp = TryParseNumber("2.5", out Cached) && Cached == 2.5;
                    bool okLong = TryParseIntegerLike("1,234", out var longVal) && longVal == 1234;
                    bool okFwd = Forward("3.5", out var fwd) && fwd == 3.5;
                    return $"{ok1}:{d}|{ok2}|{ok3}:{left},{right}|{ok4}|{a}|{scope}|{parseOr}|{okExisting}:{existing}|{okProp}:{Cached}|{okLong}:{longVal}|{okFwd}:{fwd}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const O = require('./csharp.js')['Demo.OutOps'];
            const expected = 'True:1234.5|False|True:x,y|True|neg:-3.5|-1|42|True:8.25|True:2.5|True:1234|True:3.5';
            const actual = O.Run();
            assert.strictEqual(actual, expected, actual);
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "out-user"));
    }

    [Fact]
    public void Tuples_deconstruction_equality_arrays_and_dictionary_foreach_work()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            namespace Demo;
            public class PaletteItem
            {
                public string Name { get; set; } = "";
                public (string Bg, string Fg)[] Colors { get; set; } = [("white", "black"), ("red", "blue")];
            }
            public static class TupleOps
            {
                public static (int Sum, int Product) Calc(int a, int b) => (a + b, a * b);
                public static (string Label, int Count) MakeNamed() => (Label: "z", Count: 3);
                private static int Combine((int X, int Y) p) => p.X * 10 + p.Y;
                public static string Run()
                {
                    var t = (Name: "alpha", Count: 2);
                    string named = $"{t.Name}:{t.Count}:{t.Item1}";
                    var raw = (7, "seven");
                    string rawText = $"{raw.Item1}:{raw.Item2}";
                    var same = (Name: "alpha", Count: 2);
                    bool eq = t == same;
                    bool neq = t != (Name: "beta", Count: 2);
                    var nested = (1, (2, "x"));
                    bool nestedEq = nested == (1, (2, "x"));
                    var calc = Calc(3, 4);
                    string calcText = $"{calc.Sum}/{calc.Product}/{calc.Item1}/{calc.Item2}";
                    int combined = Combine((4, 5));
                    var list = new List<(int Rank, string Name)>();
                    list.Add((2, "b"));
                    list.Add((1, "a"));
                    list.Sort((x, y) => x.Rank.CompareTo(y.Rank));
                    string sorted = string.Join(",", list.Select(x => x.Name));
                    var byCreate = ValueTuple.Create(9, "nine");
                    (int, string) defaultTuple = default;
                    string defText = $"{defaultTuple.Item1}:{defaultTuple.Item2 == null}";
                    (int, string) defExpr = default((int, string));
                    string defExprText = $"{defExpr.Item1}:{defExpr.Item2 == null}";
                    var item = new PaletteItem();
                    var palette = item.Colors;
                    (string Bg, string Fg) first = palette[0];
                    string palText = $"{first.Bg}/{first.Fg}/{palette[1].Bg}/{palette[1].Item2}";
                    var (a, b) = (3, 4);
                    (int x, int y) = (5, 6);
                    int p = 1, q = 2;
                    (p, q) = (q, p);
                    (a, b) = (b, a);
                    var (_, only) = (10, 20);
                    string destr = $"{a},{b}|{x},{y}|{p},{q}|{only}";
                    var dict = new Dictionary<string, int> { ["k1"] = 11, ["k2"] = 22 };
                    var pairs = new List<string>();
                    foreach (var (k, v) in dict) pairs.Add(k + "=" + v);
                    string kv = string.Join(",", pairs);
                    var colorPairs = new List<string>();
                    foreach (var (bg, fg) in palette) colorPairs.Add(bg + ":" + fg);
                    string loopPal = string.Join(",", colorPairs);
                    var nestedList = new List<(int Id, (string A, string B) Pair)> { (1, ("x", "y")) };
                    string nestedLoad = $"{nestedList[0].Id}:{nestedList[0].Pair.A}:{nestedList[0].Pair.B}";
                    return $"{named}|{rawText}|{eq},{neq},{nestedEq}|{calcText}|{combined}|{sorted}|{byCreate.Item1}{byCreate.Item2}|{defText}|{defExprText}|{palText}|{destr}|{kv}|{loopPal}|{nestedLoad}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const types = require('./csharp.js');
            const rt = require('./runtime/awa2wx-runtime.js');
            const T = types['Demo.TupleOps'];
            const expected = 'alpha:2:alpha|7:seven|True,True,True|7/12/7/12|45|a,b|9nine|0:True|0:True|white/black/red/blue|4,3|5,6|2,1|20|k1=11,k2=22|white:black,red:blue|1:x:y';
            const actual = T.Run();
            assert.strictEqual(actual, expected, actual);
            const named = T.MakeNamed();
            assert.strictEqual(Array.isArray(named), true);
            assert.deepStrictEqual(named, ['z', 3]);
            assert.deepStrictEqual(Object.keys(named), ['0', '1']);
            assert.strictEqual(named.Label, 'z');
            assert.strictEqual(named.Item1, 'z');
            const item = new types['Demo.PaletteItem']();
            assert.deepStrictEqual(rt.toPlain(item.Colors), [['white', 'black'], ['red', 'blue']]);
            assert.strictEqual(item.Colors[0].Bg, 'white');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "tuples"));
    }

    [Fact]
    public void Awaui_state_batch_and_preferences_store_shims_work()
    {
        const string source = """
            using System;
            using AwAUI.UI;
            using AwAUI.Platform;
            namespace Demo;
            public class Store : Component
            {
                public State<string> Label { get; } = new("idle");
                private State<int> _ticks = new(0);
                public int Ticks => _ticks.Value;
                public void Bump()
                {
                    State<int> s = new(1);
                    s.Value += 2;
                    var explicitState = new State<int>(10);
                    explicitState.Value = explicitState.Value + 5;
                    Reactive.Batch(() => { _ticks.Value += s.Value; });
                    Label.Value = $"ticks={_ticks.Value}/{explicitState.Value}";
                    Invalidate();
                }
                public string Snapshot() => $"{Label.Value}|{_ticks.Value}";
            }
            public class Profiles
            {
                private PreferencesStore? _prefs;
                public string RoundTrip()
                {
                    _prefs?.SetString("ignored", "x");
                    _prefs = new();
                    _prefs.SetString("theme", "dark");
                    string theme = _prefs.GetString("theme", "light");
                    string missing = _prefs.GetString("missing", "fallback");
                    bool has = _prefs.ContainsKey("theme");
                    _prefs.SetInt("count", 4);
                    int count = _prefs.GetInt("count", 0);
                    _prefs.Remove("theme");
                    bool after = _prefs.ContainsKey("theme");
                    return $"{theme}|{missing}|{has}|{count}|{after}|{_prefs?.GetString("theme", null) ?? "null"}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const types = require('./csharp.js');
            const rt = require('./runtime/awa2wx-runtime.js');
            const Store = types['Demo.Store'];
            const s = new Store();
            assert.strictEqual(s.Snapshot(), 'idle|0');
            let synced = 0;
            s.__sync = () => { synced++; };
            s.Bump();
            assert.strictEqual(s.Snapshot(), 'ticks=3/15|3');
            assert.strictEqual(s.Ticks, 3);
            assert.strictEqual(synced, 1);
            const code = require('fs').readFileSync('./csharp.js', 'utf8');
            assert.ok(code.includes('new __cs.State'), code);
            assert.ok(code.includes('__cs.batch'), code);
            const st = new rt.State(5);
            st.Value += 2;
            assert.strictEqual(st.Peek(), 7);
            st.Update(x => x * 2);
            assert.strictEqual(st.Value, 14);
            st.Set(1);
            assert.strictEqual(rt.toPlain(st), 1);
            const p = new types['Demo.Profiles']();
            assert.strictEqual(p.RoundTrip(), 'dark|fallback|True|4|False|null');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "state-shim"));
    }

    [Fact]
    public void Dotnet_and_compiled_js_agree_for_out_tuples_and_deconstruction_parity()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Globalization;
            using System.Linq;
            namespace Shared;
            public static class Logic
            {
                private static bool TryNumber(string raw, out double value)
                {
                    value = 0;
                    if (raw is null) return false;
                    string s = raw.Trim();
                    if (s.Length == 0) return false;
                    NumberStyles style = s.IndexOf(',') >= 0 ? NumberStyles.Float | NumberStyles.AllowThousands : NumberStyles.Float;
                    if (!double.TryParse(s, style, CultureInfo.InvariantCulture, out double parsed)) return false;
                    value = parsed;
                    return true;
                }
                private static (int Sum, int Product) Calc(int a, int b) => (a + b, a * b);
                public static string Run()
                {
                    var dict = new Dictionary<string, int> { ["a"] = 3, ["b"] = 1, ["c"] = 2 };
                    var entries = new List<(string Key, int Value)>();
                    foreach (var (k, v) in dict) entries.Add((k, v));
                    entries.Sort((x, y) => x.Value != y.Value ? y.Value.CompareTo(x.Value) : string.CompareOrdinal(x.Key, y.Key));
                    var (firstKey, firstVal) = entries[0];
                    int p = 1, q = 2;
                    (p, q) = (q, p);
                    bool ok = TryNumber(" -1,234.5 ", out double parsed) && parsed < -1200;
                    bool bad = TryNumber("oops", out var fallback);
                    var (sum, prod) = Calc(3, 4);
                    bool tupleEq = (1, "x") == (1, "x");
                    return $"{string.Join(",", entries.Select(e => e.Key + e.Value))}|{firstKey}:{firstVal}|{p},{q}|{ok}:{parsed}|{bad}:{fallback}|{sum},{prod}|{tupleEq}";
                }
            }
            """;
        string dotnetResult = RunDotNet(source, "Shared.Logic", "Run");
        const string test = """
            const logic = require('./csharp.js')['Shared.Logic'];
            console.log(logic.Run());
            """;
        string jsResult = RunNode(source, test, "v010-parity");
        Assert.Equal(dotnetResult, jsResult);
        Assert.Equal("a3,c2,b1|a:3|2,1|True:-1234.5|False:0|7,12|True", jsResult);
    }

    [Fact]
    public void Reports_clear_errors_for_unsupported_out_ref_and_tuple_forms()
    {
        var refEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            public class A
            {
                public static void M(ref int x) { x = 1; }
            }
            """));
        Assert.Contains("ref/in parameters", refEx.Message);
        Assert.Contains("line 3", refEx.Message);

        var inEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            public class A
            {
                public static void M(in int x) { int y = x; }
            }
            """));
        Assert.Contains("ref/in parameters", inEx.Message);
        Assert.Contains("line 3", inEx.Message);

        var ctorOutEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            public class A
            {
                public A(out int x) { x = 1; }
            }
            """));
        Assert.Contains("out parameters", ctorOutEx.Message);
        Assert.Contains("line 3", ctorOutEx.Message);

        var exprBodyOutVarEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            public class A
            {
                public static bool M(string s) => int.TryParse(s, out var n);
            }
            """));
        Assert.Contains("out variable", exprBodyOutVarEx.Message);
        Assert.Contains("line 3", exprBodyOutVarEx.Message);

        var lambdaOutVarEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A
            {
                public static Func<string, bool> M() => s => int.TryParse(s, out var n);
            }
            """));
        Assert.Contains("out variable", lambdaOutVarEx.Message);
        Assert.Contains("line 4", lambdaOutVarEx.Message);

        var customDeconstructEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            public class Pair
            {
                public void Deconstruct(out int a, out int b) { a = 1; b = 2; }
            }
            public class A
            {
                public static int M()
                {
                    var (a, b) = new Pair();
                    return a + b;
                }
            }
            """));
        Assert.Contains("Deconstruct", customDeconstructEx.Message);
        Assert.Contains("line 9", customDeconstructEx.Message);

        var longTupleEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            public class A
            {
                public static object M() => (1, 2, 3, 4, 5, 6, 7, 8);
            }
            """));
        Assert.Contains("more than 7", longTupleEx.Message);
        Assert.Contains("line 3", longTupleEx.Message);
    }
}
