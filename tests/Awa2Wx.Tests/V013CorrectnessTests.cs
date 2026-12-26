using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Awa2Wx.Core;
using Awa2Wx.Core.CSharp;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class V013CorrectnessTests : IDisposable
{
    private readonly string _tempDir;

    public V013CorrectnessTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-v013-tests-" + Guid.NewGuid().ToString("N"));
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
        File.WriteAllText(Path.Combine(runtimeDir, "awa2wx-runtime.js"), TemplateAssets.Read("csharp-runtime.js"), new UTF8Encoding(false));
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
        Assert.True(process.ExitCode == 0, $"Node failed ({process.ExitCode}):\n{stdout}\n{stderr}\n--- JS ---\n{result.Code}");
        return stdout.Trim();
    }

    [Fact]
    public void Pattern_bindings_in_is_expressions_assign_and_use_variables()
    {
        const string source = """
            namespace Demo;
            public static class Patterns
            {
                public static string Describe(string? value)
                {
                    if (value is not { } v) return "null";
                    return v.ToUpper();
                }
                public static string? LengthCheck(string? value)
                {
                    if (value is { } text) return text + ":" + text.Length;
                    return null;
                }
                public static bool PositiveNumber(object value)
                {
                    if (value is int n && n > 0) return true;
                    return false;
                }
                public static int NonEmptyLength(string? value)
                {
                    if (value is { Length: > 0 } s) return s.Length;
                    return 0;
                }
                public static string GuardOr(string? value)
                {
                    if (value is not { } v || v.Length == 0) return "bad";
                    return v;
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const P = require('./csharp.js')['Demo.Patterns'];
            assert.strictEqual(P.Describe('abc'), 'ABC');
            assert.strictEqual(P.Describe(null), 'null');
            assert.strictEqual(P.LengthCheck('hi'), 'hi:2');
            assert.strictEqual(P.LengthCheck(null), null);
            assert.strictEqual(P.PositiveNumber(5), true);
            assert.strictEqual(P.PositiveNumber(0), false);
            assert.strictEqual(P.PositiveNumber('5'), false);
            assert.strictEqual(P.NonEmptyLength('hello'), 5);
            assert.strictEqual(P.NonEmptyLength(''), 0);
            assert.strictEqual(P.NonEmptyLength(null), 0);
            assert.strictEqual(P.GuardOr('ok'), 'ok');
            assert.strictEqual(P.GuardOr(''), 'bad');
            assert.strictEqual(P.GuardOr(null), 'bad');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "patterns"));
    }

    [Fact]
    public void Pattern_binding_in_expression_body_fails_loudly_instead_of_unbound_reference()
    {
        var ex = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            namespace Demo;
            public static class Bad
            {
                public static bool M(object value) => value is string s && s.Length > 0;
            }
            """));
        Assert.Contains("Pattern variable", ex.Message);
    }

    [Fact]
    public void Reference_equals_as_expression_list_ctor_with_initializer_and_enum_typedef_isdefined_work()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            namespace Demo;
            public enum Color { Red = 1, Green = 2 }
            public class Box { public int V { get; set; } }
            public static class Misc
            {
                public static bool Same(object? a, object? b) => object.ReferenceEquals(a, b);
                public static int CountNull(List<int?> items)
                {
                    var count = 0;
                    foreach (var x in items)
                    {
                        var rows = x as object ?? (object)"none";
                        if (x == null) count++;
                    }
                    return count;
                }
                public static int[] ListWithExtra(List<int> source, int extra)
                {
                    var list = new List<int>(source) { extra };
                    list.Add(99);
                    return list.ToArray();
                }
                public static int[] ListWithCapacityAndInitializer(int extra)
                {
                    var list = new List<int>(4) { 1, 2, extra };
                    return list.ToArray();
                }
                public static bool EnumCheck()
                {
                    return Enum.IsDefined(typeof(Color), "Green")
                        && Enum.IsDefined(typeof(Color), 1)
                        && !Enum.IsDefined(typeof(Color), "Blue")
                        && Enum.GetName(typeof(Color), 2) == "Green";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const types = require('./csharp.js');
            const Misc = types['Demo.Misc'];
            const rt = require('./runtime/awa2wx-runtime.js');
            const a = { x: 1 };
            assert.strictEqual(Misc.Same(a, a), true);
            assert.strictEqual(Misc.Same({ x: 1 }, { x: 1 }), false);
            assert.strictEqual(Misc.CountNull(new rt.List([1, null, 3, null])), 2);
            assert.deepStrictEqual(Misc.ListWithExtra(new rt.List([1, 2]), 3), [1, 2, 3, 99]);
            assert.deepStrictEqual(Misc.ListWithCapacityAndInitializer(7), [1, 2, 7]);
            assert.strictEqual(Misc.EnumCheck(), true);
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "misc"));
    }

    [Fact]
    public void Distinct_arity_overloads_dispatch_on_argument_count()
    {
        const string source = """
            namespace Demo;
            public class Calc
            {
                public string Label(int a) => "one:" + a;
                public string Label(int a, int b) => "two:" + a + "," + b;
                public string Label(string a, string b, string c) => "three:" + a + b + c;
                public static int Sum(int a) => a;
                public static int Sum(int a, int b) => a + b;
                public static string Describe(object o) => "obj:" + o;
                public static string Describe(object o, bool upper) => upper ? ("obj:" + o).ToUpperInvariant() : "obj:" + o;
                public string Caller() => Label(7) + "|" + Label(7, 8) + "|" + Label("a", "b", "c");
            }
            """;
        const string test = """
            const assert = require('assert');
            const C = require('./csharp.js')['Demo.Calc'];
            const c = new C();
            assert.strictEqual(c.Label(4), 'one:4');
            assert.strictEqual(c.Label(4, 5), 'two:4,5');
            assert.strictEqual(c.Label('a', 'b', 'c'), 'three:abc');
            assert.strictEqual(c.Caller(), 'one:7|two:7,8|three:abc');
            assert.strictEqual(C.Sum(3), 3);
            assert.strictEqual(C.Sum(3, 9), 12);
            assert.strictEqual(C.Describe('hi'), 'obj:hi');
            assert.strictEqual(C.Describe('hi', true), 'OBJ:HI');
            assert.throws(() => C.Sum(), /No overload/);
            assert.throws(() => c.Label(), /No overload/);
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "overloads"));
    }

    [Fact]
    public void Overlapping_arity_or_default_overloads_fail_loudly()
    {
        var ex = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            public class Bad
            {
                public int Pick(int a) => a;
                public int Pick(int a, int b = 2) => a + b;
            }
            """));
        Assert.Contains("Overlapping", ex.Message, StringComparison.OrdinalIgnoreCase);

        var paramsEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            public class Bad2
            {
                public int Pick(int a) => a;
                public int Pick(params int[] xs) => xs.Length;
            }
            """));
        Assert.Contains("Overlapping", paramsEx.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Static_initializers_are_deferred_and_ordered_by_cross_type_dependency()
    {
        const string source = """
            using System;
            namespace Demo;
            public static class First
            {
                public static int Value = Second.Base + Make();
                public static string Label = Second.Text + ":first";
                public static int Make() => Second.Bump(2);
            }
            public static class Second
            {
                public static int Base = 40;
                public static string Text = "init";
                public static int Bump(int n) => Base + n;
            }
            """;
        const string test = """
            const assert = require('assert');
            const m = require('./csharp.js');
            const F = m['Demo.First'];
            const S = m['Demo.Second'];
            assert.strictEqual(S.Base, 40);
            assert.strictEqual(F.Make(), 42);
            assert.strictEqual(F.Value, 82);
            assert.strictEqual(F.Label, 'init:first');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "static-order"));
    }

    [Fact]
    public void Multiple_catch_clauses_dispatch_and_rethrow_unknown_exceptions()
    {
        const string source = """
            using System;
            namespace Demo;
            public class MyException : Exception
            {
                public MyException(string message) : base(message) { }
            }
            public class OtherException : Exception
            {
                public OtherException(string message) : base(message) { }
            }
            public static class Guard
            {
                public static string Run(int mode)
                {
                    try
                    {
                        if (mode == 1) throw new MyException("mine");
                        if (mode == 2) throw new OtherException("other");
                        if (mode == 3) throw new FormatException("fmt");
                        if (mode == 4) throw new MyException("nested");
                        return "ok";
                    }
                    catch (MyException ex)
                    {
                        return "my:" + ex.Message;
                    }
                    catch (FormatException ex)
                    {
                        return "fmt:" + ex.Message;
                    }
                    catch (Exception ex)
                    {
                        return "generic:" + ex.Message;
                    }
                }
                public static string RethrowUnknown()
                {
                    try
                    {
                        try { throw new OtherException("pass"); }
                        catch (MyException)
                        {
                            return "wrong";
                        }
                    }
                    catch (OtherException ex)
                    {
                        return "outer:" + ex.Message;
                    }
                    return "none";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const G = require('./csharp.js')['Demo.Guard'];
            assert.strictEqual(G.Run(0), 'ok');
            assert.strictEqual(G.Run(1), 'my:mine');
            assert.strictEqual(G.Run(2), 'generic:other');
            assert.strictEqual(G.Run(3), 'fmt:fmt');
            assert.strictEqual(G.Run(4), 'my:nested');
            assert.strictEqual(G.RethrowUnknown(), 'outer:pass');
            try { const G2 = G; G2.Run(0); } catch (e) { throw e; }
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "multi-catch"));
    }
}
