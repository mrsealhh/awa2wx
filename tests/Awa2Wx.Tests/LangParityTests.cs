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

public sealed class LangParityTests : IDisposable
{
    private readonly string _tempDir;

    public LangParityTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-langparity-tests-" + Guid.NewGuid().ToString("N"));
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
            "LangParityTest",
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
    public void Named_arguments_reorder_methods_constructors_optional_extension_and_bcl_calls()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            namespace Demo;
            public record Pair(int A, string B);
            public class Box
            {
                public int First { get; }
                public int Second { get; }
                public Box(int first, int second = 7)
                {
                    First = first;
                    Second = second;
                }
                public int Sum(int a, int b = 5, int c = 10) => a * 100 + b * 10 + c;
            }
            public static class Logic
            {
                public static int Mix(int a, int b = 2) => a * 10 + b;
                public static int ParamsSum(int a, params int[] rest)
                {
                    int total = a;
                    foreach (var r in rest) total += r;
                    return total;
                }
                public static string Run()
                {
                    var box = new Box(second: 3, first: 4);
                    var boxDefault = new Box(first: 5);
                    var p = new Pair(B: "hi", A: 5);
                    var list = new List<int> { 1, 2, 3 };
                    var empty = new List<int>();
                    int s1 = box.Sum(c: 1, a: 2, b: 3);
                    int s2 = box.Sum(2, b: 4);
                    int s3 = box.Sum(a: 1);
                    int picked = empty.FirstOrDefault(defaultValue: 99);
                    int found = list.Find(match: x => x == 2);
                    int whereCount = list.Where(predicate: x => x > 1).Count();
                    var dt = new DateTime(day: 6, month: 5, year: 2020);
                    int mixed = Logic.Mix(b: 5, a: 3);
                    int params1 = Logic.ParamsSum(rest: new[] { 2, 3 }, a: 1);
                    int params2 = Logic.ParamsSum(a: 4);
                    return $"{box.First},{box.Second}|{boxDefault.First},{boxDefault.Second}|{p.A},{p.B}|{s1},{s2},{s3}|{picked}|{found}|{whereCount}|{dt:yyyy-MM-dd}|{mixed}|{params1},{params2}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const logic = require('./csharp.js')['Demo.Logic'];
            assert.strictEqual(logic.Run(), '4,3|5,7|5,hi|231,250,160|99|2|2|2020-05-06|35|6,4');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "named-args"));
    }

    [Fact]
    public void Collection_expressions_work_for_arrays_lists_sets_spread_and_target_typed_contexts()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            namespace Demo;
            public class Model
            {
                public IReadOnlyList<int> Values { get; init; } = [];
                public int[] Arr { get; init; } = [3, 4];
                public List<string> Names { get; init; } = ["a", "b"];
            }
            public static class Logic
            {
                public static int[] MakeArray(int[] extra) => [1, 2, .. extra, 5];
                public static List<int> MakeList() => [9, 8, 7];
                public static HashSet<string> MakeSet()
                {
                    var h = new HashSet<string> { "x" };
                    return [.. h, "y", "x"];
                }
                public static SortedSet<int> MakeSorted() => [3, 1, 2, 1];
                public static int SumAll(IEnumerable<int> xs) => xs.Sum();
                public static int Count(IReadOnlyList<string> xs) => xs.Count;
                public static string Run()
                {
                    var m = new Model();
                    var m2 = new Model { Values = [1, 2], Arr = [5], Names = ["z"] };
                    List<int> emptyList = [];
                    int[] a = [5, 6];
                    int[] b = MakeArray(a);
                    List<int> l = [10, 20];
                    l.Add(30);
                    var set = MakeSet();
                    var sorted = MakeSorted();
                    IReadOnlyList<int> ro = [4, 5];
                    int[] ternary = true ? [7, 8] : [9];
                    int total = SumAll([1, 2, 3]);
                    var loop = 0;
                    foreach (var x in (IEnumerable<int>)[1, 2, 3]) loop += x;
                    int[] assigned;
                    assigned = [.. a, 7];
                    var listResult = MakeList();
                    listResult.Add(6);
                    return $"{m.Values.Count}|{string.Join(",", m.Arr)}|{string.Join(",", m.Names)}"
                        + $"|{m2.Values.Count},{string.Join(",", m2.Arr)},{string.Join(",", m2.Names)}|{emptyList.Count}"
                        + $"|{string.Join(",", b)}|{string.Join(",", l)}|{string.Join(",", set.OrderBy(x => x))}|{string.Join(",", sorted)}"
                        + $"|{Count(m.Names)}|{ro.Count}|{string.Join(",", ternary)}|{total}|{loop}|{string.Join(",", assigned)}"
                        + $"|{string.Join(",", listResult)}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const logic = require('./csharp.js')['Demo.Logic'];
            assert.strictEqual(logic.Run(), '0|3,4|a,b|2,5,z|0|1,2,5,6,5|10,20,30|x,y|1,2,3|2|2|7,8|6|6|5,6,7|9,8,7,6');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "collection-expr"));
    }

    [Fact]
    public void Ranges_and_indices_work_on_arrays_strings_and_lists()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            namespace Demo;
            public static class Logic
            {
                public static string Run()
                {
                    int[] a = [10, 20, 30, 40];
                    string s = "abcdef";
                    var l = new List<int> { 1, 2, 3, 4, 5 };
                    int last = a[^1];
                    int secondLast = l[^2];
                    char ch = s[^1];
                    int[] slice1 = a[1..3];
                    int[] slice2 = a[..^1];
                    int[] slice3 = a[..];
                    int[] slice4 = a[2..];
                    string sub1 = s[1..^1];
                    string sub2 = s[..2];
                    string sub3 = s[..];
                    var lslice = l[1..4];
                    l[^1] = 99;
                    l[^2] += 5;
                    a[^1] = 7;
                    lslice.Add(6);
                    return $"{last},{secondLast},{ch}|{string.Join(",", slice1)}|{string.Join(",", slice2)}|{string.Join(",", slice3)}|{string.Join(",", slice4)}"
                        + $"|{sub1}|{sub2}|{sub3}|{string.Join(",", lslice)}|{string.Join(",", l)}|{string.Join(",", a)}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const logic = require('./csharp.js')['Demo.Logic'];
            assert.strictEqual(logic.Run(), '40,4,f|20,30|10,20,30|10,20,30,40|30,40|bcde|ab|abcdef|2,3,4,6|1,2,3,9,99|10,20,30,7');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "ranges"));
    }

    [Fact]
    public void Exception_subclasses_and_throw_expressions_compile_and_run()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            namespace Demo;
            public sealed class CsvImportException : Exception
            {
                public CsvImportException(string message) : base(message) { }
            }
            public static class Logic
            {
                private static string Pick(string? s) => s ?? throw new ArgumentException("missing");
                private static int Div(int a, int b) => b == 0 ? throw new CsvImportException("zero") : a / b;
                public static string Run()
                {
                    var parts = new List<string>();
                    string caught = "";
                    try { throw new CsvImportException("bad csv"); } catch (CsvImportException ex) { caught = ex.Message; }
                    try { var x = Pick(null); parts.Add("null:" + x); } catch (Exception ex) { parts.Add("null:" + ex.Message); }
                    try { var y = Div(4, 0); parts.Add("div:" + y); } catch (CsvImportException ex) { parts.Add("div:" + ex.Message); }
                    int ok = Div(9, 3);
                    string direct = "";
                    try { throw new ArgumentException("arg"); } catch (Exception ex) { direct = ex.Message; }
                    return $"{caught}|{string.Join(";", parts)}|{ok}|{direct}|{new CsvImportException("ctor").Message}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const logic = require('./csharp.js')['Demo.Logic'];
            assert.strictEqual(logic.Run(), 'bad csv|null:missing;div:zero|3|arg|ctor');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "exceptions"));
    }

    [Fact]
    public void Bcl_parity_helpers_and_tryparse_thousands_work()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Globalization;
            using System.Linq;
            namespace Demo;
            public static class Logic
            {
                public static string Run()
                {
                    var empty = Array.Empty<int>();
                    int[] nums = [5, 1, 4, 2, 3];
                    Array.Sort(nums);
                    int[] keys = [3, 1, 2];
                    int[] vals = [300, 100, 200];
                    Array.Sort(keys, vals);
                    int[] partK = [3, 1, 2];
                    int[] partV = [30, 10, 20];
                    Array.Sort(partK, partV, 0, 2);
                    int idx = Array.IndexOf(nums, 4);
                    bool has = Array.Exists(nums, x => x == 2);
                    int[] range = Enumerable.Range(3, 4).ToArray();
                    string[] rep = Enumerable.Repeat("x", 3).ToArray();
                    int nan = double.IsNaN(double.NaN) ? 1 : 0;
                    int inf = double.IsInfinity(double.PositiveInfinity) ? 1 : 0;
                    int neg = double.IsNegativeInfinity(double.NegativeInfinity) ? 1 : 0;
                    int fin = double.IsFinite(1.5) ? 1 : 0;
                    int fin2 = double.IsFinite(double.PositiveInfinity) ? 1 : 0;
                    int fnan = float.IsNaN(float.NaN) ? 1 : 0;
                    int digit = char.IsAsciiDigit('7') ? 1 : 0;
                    int digit2 = char.IsDigit('x') ? 1 : 0;
                    int letter = char.IsLetter('A') ? 1 : 0;
                    int ws = char.IsWhiteSpace(' ') ? 1 : 0;
                    int cmp = string.Compare("a", "B", StringComparison.OrdinalIgnoreCase);
                    int ord = string.CompareOrdinal("a", "b");
                    int eq = string.Equals("abc", "ABC", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                    string esc = Uri.EscapeDataString("a b/中文");
                    string unesc = Uri.UnescapeDataString(esc);
                    string roundTrip = (1.5).ToString("R") + "|" + (1.0).ToString("R") + "|" + (0.1 + 0.2).ToString("R");
                    bool ok = double.TryParse("1,234.5", NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double parsed);
                    bool bad = double.TryParse("1,234.5", NumberStyles.Float, CultureInfo.InvariantCulture, out double badVal);
                    bool intOk = int.TryParse("1,234", NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out int parsedInt);
                    string lower = $"{char.ToLowerInvariant('G')}|{char.ToUpperInvariant('h')}";
                    return $"{empty.Length}|{string.Join(",", nums)}|{string.Join(",", keys)}|{string.Join(",", vals)}|{string.Join(",", partK)}|{string.Join(",", partV)}|{idx}|{has}"
                        + $"|{string.Join(",", range)}|{string.Join(",", rep)}|{nan}{inf}{neg}{fin}{fin2}{fnan}"
                        + $"|{digit}{digit2}{letter}{ws}|{cmp}|{ord}|{eq}|{esc}|{unesc}|{roundTrip}|{ok}:{parsed}|{bad}:{badVal}|{intOk}:{parsedInt}|{lower}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const logic = require('./csharp.js')['Demo.Logic'];
            assert.strictEqual(logic.Run(), '0|1,2,3,4,5|1,2,3|100,200,300|1,3,2|10,30,20|3|True|3,4,5,6|x,x,x|111101|1011|-1|-1|1|a%20b%2F%E4%B8%AD%E6%96%87|a b/中文|1.5|1|0.30000000000000004|True:1234.5|False:0|True:1234|g|H');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "bcl-parity"));
    }

    [Fact]
    public void StringComparer_collections_and_linq_comparer_overloads_work()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            namespace Demo;
            public static class Logic
            {
                public static string Run()
                {
                    var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    d.Add("Alpha", 1);
                    d["ALPHA"] = 2;
                    bool has = d.ContainsKey("alpha");
                    int got = d["aLpHa"];
                    bool removed = d.Remove("ALPHA");
                    var d2 = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["One"] = 1, ["Two"] = 2 };
                    bool has2 = d2.ContainsKey("two");
                    var dcap = new Dictionary<string, int>(4, StringComparer.OrdinalIgnoreCase);
                    dcap["Ab"] = 1;
                    dcap["aB"] = 2;
                    var d3 = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    d3.Add("Key", 5);
                    var d4 = new Dictionary<string, int>(d3, StringComparer.OrdinalIgnoreCase);
                    bool has4 = d4.TryGetValue("KEY", out int v4);
                    var h = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Apple", "apple", "Banana" };
                    bool hc = h.Contains("APPLE");
                    bool ha = h.Add("APPLE");
                    var hcap = new HashSet<string>(4, StringComparer.OrdinalIgnoreCase) { "Q" };
                    bool hcapHas = hcap.Contains("q");
                    var h2 = new HashSet<string>(new[] { "X", "x", "Y" }, StringComparer.OrdinalIgnoreCase);
                    var sd = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["b"] = 2, ["A"] = 1, ["a"] = 3 };
                    var sdKeys = string.Join(",", sd.Keys);
                    var sdSource = new Dictionary<string, int> { { "b", 2 }, { "a", 1 } };
                    var sdc = new SortedDictionary<string, int>(sdSource, StringComparer.OrdinalIgnoreCase);
                    bool sdcLookup = sdc.ContainsKey("B");
                    var ss = new SortedSet<string>(StringComparer.OrdinalIgnoreCase) { "b", "A", "a", "C" };
                    var ssc = new SortedSet<string>(new[] { "b", "a", "B" }, StringComparer.OrdinalIgnoreCase);
                    var sortedNames = new List<string> { "bob", "Alice", "charlie", "alice" };
                    sortedNames.Sort(StringComparer.OrdinalIgnoreCase);
                    var lnum = new List<int> { 3, 1, 2 };
                    lnum.Sort((x, y) => y.CompareTo(x));
                    var words = new[] { "bb", "a", "aa", "ab", "b" };
                    var orderedWords = words.OrderBy(x => x.Length).ThenByDescending(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
                    var distinct = new[] { "a", "A", "b" }.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    var contains = new[] { "x", "y" }.Contains("Y", StringComparer.OrdinalIgnoreCase);
                    var dict = new[] { "a", "b" }.ToDictionary(k => k, k => k.Length, StringComparer.OrdinalIgnoreCase);
                    bool dictLookup = dict.ContainsKey("A");
                    var groups = new[] { "a", "A", "b" }.GroupBy(x => x, StringComparer.OrdinalIgnoreCase).Select(g => g.Key + ":" + g.Count()).ToArray();
                    return $"{has},{got},{removed},{d.Count}|{has2}|{string.Join(",", d2.Keys)}|{string.Join(",", dcap.Keys)}:{dcap["AB"]}"
                        + $"|{has4},{v4}|{hc},{ha},{h.Count}|{hcapHas}|{string.Join(",", h2.OrderBy(x => x))}"
                        + $"|{sdKeys}|{sdcLookup},{string.Join(",", sdc.Keys)}|{string.Join(",", ss)}|{string.Join(",", ssc)}|{string.Join(",", sortedNames)}|{string.Join(",", lnum)}|{string.Join(",", orderedWords)}"
                        + $"|{string.Join(",", distinct)}|{contains}|{dictLookup}|{string.Join(",", groups)}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const logic = require('./csharp.js')['Demo.Logic'];
            assert.strictEqual(logic.Run(), 'True,2,True,0|True|One,Two|Ab:2|True,5|True,False,2|True|X,Y|A,b|True,a,b|A,b,C|a,b|Alice,alice,bob,charlie|3,2,1|b,a,bb,ab,aa|a,b|True|True|a:2,b:1');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "comparers"));
    }

    [Fact]
    public void Dotnet_and_compiled_js_agree_for_language_and_comparer_parity_slice()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Globalization;
            using System.Linq;
            namespace Shared;
            public sealed class CsvImportException : Exception
            {
                public CsvImportException(string message) : base(message) { }
            }
            public static class Logic
            {
                private static string Pick(string? s) => s ?? throw new CsvImportException("missing");
                public static string Run()
                {
                    int[] a = [10, 20, 30, 40, 50];
                    int[] slice = a[1..^1];
                    string s = "abcdef";
                    var l = new List<int> { 1, 2, 3, 4 };
                    int last = l[^1];
                    l[^1] = 9;
                    var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    d["Alpha"] = 1;
                    d["ALPHA"] = 2;
                    var h = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "x", "X", "y" };
                    var words = new[] { "bb", "a", "aa", "ab", "b" };
                    var ordered = words.OrderBy(x => x.Length).ThenByDescending(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
                    var distinct = new[] { "a", "A", "b" }.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    var parsedOk = double.TryParse("1,234.5", NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double parsed);
                    string err = "";
                    try { var x = Pick(null); } catch (Exception ex) { err = ex.Message; }
                    int[] nums = [3, 1, 2];
                    Array.Sort(nums);
                    var range = Enumerable.Range(2, 3).ToArray();
                    string esc = Uri.EscapeDataString("a b/中");
                    int cmp = string.Compare("a", "B", StringComparison.OrdinalIgnoreCase);
                    return $"{string.Join(",", slice)}|{s[1..^1]}|{last},{string.Join(",", l)}|{d["alpha"]},{d.Count},{string.Join(",", d.Keys)}|{h.Count},{h.Contains("Y")}"
                        + $"|{string.Join(",", ordered)}|{string.Join(",", distinct)}|{parsedOk}:{parsed}|{err}|{string.Join(",", nums)}|{string.Join(",", range)}|{esc}|{cmp}";
                }
            }
            """;

        string dotnetResult = RunDotNet(source, "Shared.Logic", "Run");

        const string test = """
            const logic = require('./csharp.js')['Shared.Logic'];
            console.log(logic.Run());
            """;
        string jsResult = RunNode(source, test, "dotnet-parity");
        Assert.Equal(dotnetResult, jsResult);
        Assert.Equal("20,30,40|bcde|4,1,2,3,9|2,1,Alpha|2,True|b,a,bb,ab,aa|a,b|True:1234.5|missing|1,2,3|2,3,4|a%20b%2F%E4%B8%AD|-1", jsResult);
    }

    [Fact]
    public void Reports_clear_errors_for_unsupported_collection_expressions_ranges_and_comparers()
    {
        var spanEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A
            {
                public static void M() { ReadOnlySpan<int> s = [1, 2, 3]; }
            }
            """));
        Assert.True(spanEx.Message.Contains("Collection expression") || spanEx.Message.Contains("C# compile error"));
        Assert.Contains("Span", spanEx.Message);

        var emptyEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            public class A
            {
                public static void M() { var xs = []; }
            }
            """));
        Assert.Contains("C# compile error", emptyEx.Message);

        var rangeEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A
            {
                public static object M()
                {
                    Range r = 1..3;
                    return r;
                }
            }
            """));
        Assert.Contains("Range expressions", rangeEx.Message);
        Assert.Contains("line 6", rangeEx.Message);

        var comparerEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            using System.Collections.Generic;
            using System.Linq;
            public class A
            {
                public static string[] M(string[] xs, IComparer<string> cmp)
                {
                    return xs.OrderBy(x => x, cmp).ToArray();
                }
            }
            """));
        Assert.Contains("LINQ comparer", comparerEx.Message);
        Assert.Contains("StringComparer", comparerEx.Message);
        Assert.Contains("line 8", comparerEx.Message);

        var comparerCtorEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System.Collections.Generic;
            public class A
            {
                public static void M() { var s = new SortedSet<int>(Comparer<int>.Default); }
            }
            """));
        Assert.Contains("SortedSet", comparerCtorEx.Message);
        Assert.Contains("IComparer", comparerCtorEx.Message);
        Assert.Contains("custom comparers are not supported", comparerCtorEx.Message);
        Assert.Contains("line 4", comparerCtorEx.Message);
    }
}
