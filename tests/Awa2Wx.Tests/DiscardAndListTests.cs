using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Awa2Wx.Core;
using Awa2Wx.Core.CSharp;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class DiscardAndListTests : IDisposable
{
    private readonly string _tempDir;

    public DiscardAndListTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-discard-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void Discard_assignment_and_list_insert_removeall_work()
    {
        const string source = """
            using System.Collections.Generic;
            namespace Demo;
            public class Bag
            {
                private int _calls;
                public int Calls => _calls;
                public int[] Build()
                {
                    var list = new List<int>();
                    list.Add(1);
                    list.Add(3);
                    list.Insert(1, 2);
                    list.Insert(3, 4);
                    int removed = list.RemoveAll(x => x % 2 == 0);
                    _ = SideEffect(removed);
                    return list.ToArray();
                }
                int SideEffect(int n)
                {
                    _calls = _calls + n;
                    return _calls;
                }
                public async System.Threading.Tasks.Task RunAsync()
                {
                    _ = SideEffect(5);
                    await System.Threading.Tasks.Task.Delay(1);
                    _ = SideEffect(1);
                }
            }
            """;
        CSharpCompileResult result = CSharpTranspiler.Compile(source, new CSharpTranspileOptions { RuntimeRequire = "./runtime/awa2wx-runtime.js" });
        string dir = Path.Combine(_tempDir, "run");
        Directory.CreateDirectory(Path.Combine(dir, "runtime"));
        File.WriteAllText(Path.Combine(dir, "csharp.js"), result.Code, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "runtime", "awa2wx-runtime.js"), TemplateAssets.Read("csharp-runtime.js"), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "test.js"), """
            const assert = require('assert');
            (async () => {
              const Bag = require('./csharp.js')['Demo.Bag'];
              const b = new Bag();
              assert.deepStrictEqual(b.Build(), [1, 3]);
              assert.strictEqual(b.Calls, 2);
              await b.RunAsync();
              assert.strictEqual(b.Calls, 8);
              console.log('ok');
            })().catch(e => { console.error(e); process.exit(1); });
            """, new UTF8Encoding(false));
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
        Assert.Equal("ok", stdout.Trim());
    }
}
