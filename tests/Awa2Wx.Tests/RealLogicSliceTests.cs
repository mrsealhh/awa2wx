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

/// <summary>
/// Regression tests for the compiler/runtime fixes required to compile the real AwaLens.Core
/// logic slice (samples/awalens-logic-mini): jagged arrays, target-typed BCL new(...),
/// ArgumentNullException.ThrowIfNull, Math.Round overloads, element ++/--, string Trim char sets,
/// value-type dictionary/hash keys, List.AsReadOnly and DateTime.Ticks boundary flooring.
/// </summary>
public sealed class RealLogicSliceTests : IDisposable
{
    private readonly string _tempDir;

    public RealLogicSliceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-reallogic-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private const string SliceSource = """
        using System;
        using System.Collections.Generic;
        using System.Globalization;

        public static class RealSlice
        {
            public static string Jagged()
            {
                int[][] grid = new int[2][];
                grid[0] = new int[] { 1, 2, 3 };
                grid[1] = new int[2];
                grid[1][0] = 10;
                int total = 0;
                for (int r = 0; r < grid.Length; r++)
                {
                    int[] row = grid[r];
                    for (int c = 0; c < row.Length; c++) total += row[c];
                }
                return total + "|" + grid[1][1];
            }

            public static string TargetTypedAndTicks()
            {
                DateTime d = new(2025, 5, 31);
                DateTime end = d.Date.AddDays(1).AddTicks(-1);
                DateTime next = new(2025, 6, 1);
                DateTime fromTicks = new(d.Ticks);
                return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    + "|" + end.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture)
                    + "|" + (end.Ticks < next.Ticks)
                    + "|" + (end.Ticks == next.Ticks)
                    + "|" + fromTicks.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }

            public static string Rounding()
            {
                return Math.Round(1.875, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture)
                    + "|" + Math.Round(2.5).ToString("0.##", CultureInfo.InvariantCulture)
                    + "|" + Math.Round(2.5, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture)
                    + "|" + Math.Round(1.25, 1, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture)
                    + "|" + Math.Round(1.2345, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture)
                    + "|" + Math.Round(2.5, 2).ToString("0.##", CultureInfo.InvariantCulture);
            }

            public static string IncDec()
            {
                int[] a = new int[] { 5, 9 };
                int old = a[1]++;
                int now = ++a[1];
                int[] counts = new int[3];
                for (int i = 0; i < 3; i++) counts[i]++;
                List<int> list = new List<int> { 7 };
                int first = list[0]--;
                return old + "|" + a[1] + "|" + now + "|" + counts[2] + "|" + first + "|" + list[0];
            }

            public static string Strings()
            {
                string text = "87,760.20".TrimEnd('0').TrimEnd('.');
                return text + "|" + "xxabxx".TrimStart('x') + "|" + "xyabxy".Trim('x', 'y') + "|" + "  hi  ".Trim();
            }

            public static string ValueKeys()
            {
                var set = new HashSet<DateTime>();
                bool add1 = set.Add(new DateTime(2025, 5, 31));
                bool add2 = set.Add(new DateTime(2025, 5, 31));
                bool has = set.Contains(new DateTime(2025, 5, 31));
                var map = new Dictionary<DateTime, int>();
                map[new DateTime(2025, 1, 1)] = 1;
                map[new DateTime(2025, 1, 1)] = 2;
                var sd = new SortedDictionary<DateTime, int>();
                sd[new DateTime(2025, 2, 1)] = 4;
                sd[new DateTime(2025, 1, 1)] = 3;
                var keys = new List<string>();
                foreach (var kv in sd) keys.Add(kv.Key.ToString("yyyy-MM", CultureInfo.InvariantCulture) + "=" + kv.Value);
                List<int> src = new List<int> { 1, 2 };
                IReadOnlyList<int> ro = src.AsReadOnly();
                src.Add(3);
                return add1 + "|" + add2 + "|" + has + "|" + set.Count
                    + "|" + map.Count + "|" + map[new DateTime(2025, 1, 1)]
                    + "|" + string.Join(",", keys) + "|" + ro.Count;
            }

            public static string ThrowIfNullCheck()
            {
                string ok = "ok";
                ArgumentNullException.ThrowIfNull(ok);
                bool threw = false;
                string message = "";
                try
                {
                    string missing = null;
                    ArgumentNullException.ThrowIfNull(missing);
                }
                catch (Exception ex)
                {
                    threw = true;
                    message = ex.Message;
                }
                return threw + "|" + message.Contains("ArgumentNullException") + "|" + message.Contains("missing");
            }
        }
        """;

    private static readonly string[] Methods = ["Jagged", "TargetTypedAndTicks", "Rounding", "IncDec", "Strings", "ValueKeys", "ThrowIfNullCheck"];

    [Fact]
    public void Real_awalens_core_slice_compiles_and_runs_in_node()
    {
        CSharpCompileResult result = CSharpTranspiler.Compile(SliceSource, new CSharpTranspileOptions { RuntimeRequire = "./runtime/awa2wx-runtime.js" });
        string dir = Path.Combine(_tempDir, "run");
        Directory.CreateDirectory(Path.Combine(dir, "runtime"));
        File.WriteAllText(Path.Combine(dir, "csharp.js"), result.Code, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "runtime", "awa2wx-runtime.js"), (string)typeof(CSharpTranspiler).Assembly
            .GetType("Awa2Wx.Core.TemplateAssets")!
            .GetMethod("Read", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!
            .Invoke(null, new object[] { "csharp-runtime.js" })!, new UTF8Encoding(false));
        string jsTest = """
            const assert = require('assert');
            const S = require('./csharp.js')['RealSlice'];
            console.log(JSON.stringify({
              Jagged: S.Jagged(),
              TargetTypedAndTicks: S.TargetTypedAndTicks(),
              Rounding: S.Rounding(),
              IncDec: S.IncDec(),
              Strings: S.Strings(),
              ValueKeys: S.ValueKeys(),
              ThrowIfNullCheck: S.ThrowIfNullCheck(),
            }));
            """;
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
        Assert.Contains("\"Jagged\":\"16|0\"", stdout);
        Assert.Contains("\"TargetTypedAndTicks\":\"2025-05-31|2025-05-31 23:59:59.9999999|True|False|2025-05-31\"", stdout);
        Assert.Contains("\"Rounding\":\"2|2|3|1.3|1.23|2.5\"", stdout);
        Assert.Contains("\"IncDec\":\"9|11|11|1|7|6\"", stdout);
        Assert.Contains("\"Strings\":\"87,760.2|abxx|ab|hi\"", stdout);
        Assert.Contains("\"ValueKeys\":\"True|False|True|1|1|2|2025-01=3,2025-02=4|3\"", stdout);
        Assert.Contains("\"ThrowIfNullCheck\":\"True|True|True\"", stdout);
    }

    [Fact]
    public void Real_awalens_core_slice_matches_dotnet_outputs()
    {
        string netStdout = RunDotNetMethods(SliceSource, "RealSlice", Methods.Where(m => m != "ThrowIfNullCheck").ToArray());
        CSharpCompileResult result = CSharpTranspiler.Compile(SliceSource, new CSharpTranspileOptions { RuntimeRequire = "./runtime/awa2wx-runtime.js" });
        string dir = Path.Combine(_tempDir, "parity");
        Directory.CreateDirectory(Path.Combine(dir, "runtime"));
        File.WriteAllText(Path.Combine(dir, "csharp.js"), result.Code, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "runtime", "awa2wx-runtime.js"), (string)typeof(CSharpTranspiler).Assembly
            .GetType("Awa2Wx.Core.TemplateAssets")!
            .GetMethod("Read", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!
            .Invoke(null, new object[] { "csharp-runtime.js" })!, new UTF8Encoding(false));
        var calls = string.Join(", ", Methods.Where(m => m != "ThrowIfNullCheck").Select(m => $"{m}: S.{m}()"));
        File.WriteAllText(Path.Combine(dir, "test.js"), $"const S = require('./csharp.js')['RealSlice']; console.log(JSON.stringify({{ {calls} }}));", new UTF8Encoding(false));
        var psi = new ProcessStartInfo("node", "test.js")
        {
            WorkingDirectory = dir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using Process? process = Process.Start(psi);
        string jsStdout = process!.StandardOutput.ReadToEnd().Trim();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit(20000);
        Assert.True(process.ExitCode == 0, $"Node parity failed: {stderr}\n--- JS ---\n{result.Code}");
        Assert.Equal(netStdout, jsStdout);
    }

    private string RunDotNetMethods(string source, string typeName, string[] methods)
    {
        var parseOptions = new Microsoft.CodeAnalysis.CSharp.CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Preview);
        Microsoft.CodeAnalysis.SyntaxTree tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source, parseOptions);
        var refs = new List<Microsoft.CodeAnalysis.MetadataReference>();
        foreach (string path in ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (File.Exists(path)) refs.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(path));
        }
        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
            "RealSliceParityTest",
            new[] { tree },
            refs,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        using var peStream = new MemoryStream();
        var emit = compilation.Emit(peStream);
        Assert.True(emit.Success, string.Join("; ", emit.Diagnostics.Select(d => d.ToString()).Take(5)));
        peStream.Position = 0;
        System.Reflection.Assembly assembly = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromStream(peStream);
        Type type = assembly.GetType(typeName)!;
        var pairs = new List<string>();
        foreach (string method in methods)
        {
            string value = (string)type.GetMethod(method)!.Invoke(null, null)!;
            pairs.Add("\"" + method + "\":" + System.Text.Json.JsonSerializer.Serialize(value));
        }
        return "{" + string.Join(",", pairs) + "}";
    }
}
