using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Awa2Wx.Core;
using Awa2Wx.Core.CSharp;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class CapabilityTests : IDisposable
{
    private readonly string _tempDir;

    public CapabilityTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-cap-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private string RunNode(CSharpCompileResult result, string jsTest, string testName)
    {
        string dir = Path.Combine(_tempDir, testName);
        string runtimeDir = Path.Combine(dir, "runtime");
        Directory.CreateDirectory(runtimeDir);
        File.WriteAllText(Path.Combine(dir, "csharp.js"), result.Code, new UTF8Encoding(false));
        string runtime = (string)typeof(CSharpTranspiler).Assembly
            .GetType("Awa2Wx.Core.TemplateAssets")!
            .GetMethod("Read", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!
            .Invoke(null, new object[] { "csharp-runtime.js" })!;
        File.WriteAllText(Path.Combine(runtimeDir, "awa2wx-runtime.js"), runtime, new UTF8Encoding(false));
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
    public void Capabilities_queries_fold_and_guarded_unavailable_branch_is_pruned()
    {
        const string source = """
            using System.Threading.Tasks;
            using Awa2Wx;
            namespace Demo;
            public class FeaturePage
            {
                public async Task<string> Run()
                {
                    await Wx.NotifyForeground("提醒", "专注完成");
                    string png = await Wx.ExportCardPng("回执", "2026-12-26", "买苹果 18.80", "receipt.png", false);
                    string file = await Wx.ChooseTextFile("txt,json");
                    bool subscribed = await Wx.RequestSubscribeMessage("tmpl-1");
                    if (Capabilities.Supports("floatingWindow"))
                    {
                        Platform.SetFloatingPet(true);
                        return "bad";
                    }
                    else if (Capabilities.Supports("exportImage") && Capabilities.Supports("importFile"))
                    {
                        return png + "|" + file + "|" + subscribed;
                    }
                    return "no";
                }
            }
            """;
        var warnings = new List<ConfigWarning>();
        CapabilityProfile profile = CapabilityProfile.Resolve("wechat", null, warnings);
        CSharpCompileResult result = CSharpTranspiler.Compile(new[]
        {
            new CSharpSourceFile("FeaturePage.cs", source),
        }, new CSharpTranspileOptions { RuntimeRequire = "./runtime/awa2wx-runtime.js", CapabilityProfile = profile });

        Assert.DoesNotContain("SetFloatingPet", result.Code);
        Assert.DoesNotContain("floatingWindow", result.Code);
        Assert.Contains("__cs.wx.ExportCardPng", result.Code);
        Assert.Contains("__cs.wx.ChooseTextFile", result.Code);
        Assert.Contains("__cs.wx.NotifyForeground", result.Code);
        Assert.Contains("__cs.wx.RequestSubscribeMessage", result.Code);
        Assert.Contains(result.CapabilityUsages, u => u.Api == "Wx.ExportCardPng" && u.Capability == CapabilityIds.ExportImage && u.Status == "mapped");
        Assert.Contains(result.CapabilityUsages, u => u.Api == "Capabilities.Supports" && u.Capability == CapabilityIds.FloatingWindow && u.Status == "unsupported");
        Assert.Contains(result.CapabilityUsages, u => u.Capability == CapabilityIds.ImportFile && u.Status == "mapped");
        Assert.Contains(result.CapabilityUsages, u => u.Capability == CapabilityIds.SubscribeMessage && u.Status == "mapped");
        Assert.Contains(result.CapabilityUsages, u => u.Capability == CapabilityIds.ForegroundNotify && u.Status == "mapped");

        const string test = """
            const assert = require('assert');
            const FeaturePage = require('./csharp.js')['Demo.FeaturePage'];
            (async () => {
              const page = new FeaturePage();
              const out = await page.Run();
              assert.ok(out.startsWith('data:image/svg+xml'), out.slice(0, 40));
              assert.ok(out.includes('||False'), out.slice(-20));
              assert.ok(decodeURIComponent(out).includes('回执'));
              console.log('ok');
            })().catch(err => { console.error(err); process.exit(1); });
            """;
        Assert.Equal("ok", RunNode(result, test, "capability-guarded"));
    }

    [Fact]
    public void Rejects_unavailable_platform_apis_and_disabled_mapped_capabilities_at_compile_time()
    {
        const string floatingSource = """
            using Awa2Wx;
            public class A { public void Go() { Platform.SetFloatingPet(true); } }
            """;
        var ex1 = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile(new[]
        {
            new CSharpSourceFile("logic/A.cs", floatingSource),
        }, new CSharpTranspileOptions { CapabilityProfile = CapabilityProfile.CreateDefault() }));
        Assert.Contains("floatingWindow", ex1.Message);
        Assert.Contains("not available", ex1.Message);
        Assert.Contains("in-app", ex1.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("logic/A.cs:2", ex1.Message);

        var ex2 = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using Awa2Wx;
            public class A { public void Go() { _ = Platform.NotifyBackground("t", "c"); } }
            """));
        Assert.Contains("backgroundNotify", ex2.Message);

        var ex3 = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using Awa2Wx;
            public class A { public void Go() { Platform.SetTray(true); } }
            """));
        Assert.Contains("tray", ex3.Message);

        var warnings = new List<ConfigWarning>();
        CapabilityProfile disabled = CapabilityProfile.Resolve("wechat", new Dictionary<string, bool> { ["exportImage"] = false }, warnings);
        Assert.DoesNotContain(warnings, w => w.Path == "capabilities.exportImage");
        Assert.False(disabled.IsSupported(CapabilityIds.ExportImage));
        var ex4 = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using Awa2Wx;
            public class A { public async System.Threading.Tasks.Task Go() { await Wx.ExportCardPng("a", "b", "c", "d.png", false); } }
            """, new CSharpTranspileOptions { CapabilityProfile = disabled }));
        Assert.Contains("exportImage", ex4.Message);
        Assert.Contains("not available", ex4.Message);

        var overrideWarnings = new List<ConfigWarning>();
        CapabilityProfile attempt = CapabilityProfile.Resolve("wechat", new Dictionary<string, bool>
        {
            ["floatingWindow"] = true,
            ["doesNotExist"] = false,
        }, overrideWarnings);
        Assert.False(attempt.IsSupported(CapabilityIds.FloatingWindow));
        Assert.Contains(overrideWarnings, w => w.Path == "capabilities.floatingWindow" && w.Message.Contains("cannot be enabled"));
        Assert.Contains(overrideWarnings, w => w.Path == "capabilities.doesNotExist" && w.Message.Contains("Unknown capability"));

        var targetEx = Assert.Throws<CompileException>(() => CapabilityProfile.Resolve("android", null, new List<ConfigWarning>()));
        Assert.Contains("Unsupported target", targetEx.Message);

        var queryEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using Awa2Wx;
            public class A { public bool Go() => Capabilities.Supports("teleport"); }
            """));
        Assert.Contains("Unknown capability 'teleport'", queryEx.Message);
    }

    [Fact]
    public void Build_writes_capability_manifest_report_and_honors_config_and_strict()
    {
        string projectDir = Path.Combine(_tempDir, "cap-proj");
        Directory.CreateDirectory(Path.Combine(projectDir, "pages"));
        Directory.CreateDirectory(Path.Combine(projectDir, "logic"));
        File.WriteAllText(Path.Combine(projectDir, "pages", "Home.awaui"), """
            @namespace CapDemo
            <div class="root">
                <text>@Message</text>
                <div @onclick="Ping">Ping</div>
            </div>
            @code {
                public string Message { get; set; } = "idle";
                public async System.Threading.Tasks.Task Ping()
                {
                    await Awa2Wx.Wx.NotifyForeground("T", "C");
                    string path = await Awa2Wx.Wx.ExportCardPng("Title", "Sub", "Body", "card.png", false);
                    if (Awa2Wx.Capabilities.Supports("floatingWindow")) { Awa2Wx.Platform.SetFloatingPet(true); }
                    Message = path.Length > 0 ? "ok" : "fail";
                }
            }
            """);
        string config = """
            {
              "name": "cap-demo",
              "target": "wechat",
              "capabilities": { "importFile": false },
              "pages": [
                { "name": "home", "markup": "pages/Home.awaui" }
              ]
            }
            """;
        File.WriteAllText(Path.Combine(projectDir, "awa2wx.json"), config);
        string outDir = Path.Combine(_tempDir, "cap-out");
        BuildResult result = Awa2WxCompiler.Build(projectDir, outDir);
        Assert.NotNull(result.Capabilities);
        Assert.True(File.Exists(Path.Combine(result.MiniProgramDirectory, "capabilities.json")));
        Assert.True(File.Exists(Path.Combine(result.PreviewDirectory!, "capabilities.json")));
        Assert.False(result.Capabilities!.Capabilities[CapabilityIds.ImportFile]);
        Assert.True(result.Capabilities.Capabilities[CapabilityIds.ExportImage]);
        Assert.False(result.Capabilities.Capabilities[CapabilityIds.FloatingWindow]);
        Assert.Contains(result.Capabilities.Usages, u => u.Api == "Wx.ExportCardPng" && u.Status == "mapped");
        Assert.Contains(result.Capabilities.Usages, u => u.Api == "Wx.NotifyForeground" && u.Status == "mapped");
        Assert.Contains(result.Capabilities.Usages, u => u.Capability == CapabilityIds.FloatingWindow && u.Status == "unsupported");
        using (JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(result.MiniProgramDirectory, "capabilities.json"))))
        {
            Assert.Equal("wechat", manifest.RootElement.GetProperty("target").GetString());
            Assert.False(manifest.RootElement.GetProperty("capabilities").GetProperty("importFile").GetBoolean());
            Assert.True(manifest.RootElement.GetProperty("usages").GetArrayLength() >= 3);
        }
        string report = File.ReadAllText(result.ReportPath);
        Assert.Contains("## Capabilities (`wechat`)", report);
        Assert.Contains("`exportImage`", report);
        Assert.Contains("`Wx.ExportCardPng`", report);
        Assert.Contains("floatingWindow", report);

        // Disabling a mapped capability that is actually called fails the build.
        string disabledConfig = config.Replace("\"importFile\": false", "\"exportImage\": false");
        File.WriteAllText(Path.Combine(projectDir, "awa2wx.json"), disabledConfig);
        var disabledEx = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(projectDir, Path.Combine(_tempDir, "cap-out2")));
        Assert.Contains("exportImage", disabledEx.Message);

        // Attempting to enable an unavailable capability is a config warning and fails strict mode.
        string badConfig = config.Replace("\"importFile\": false", "\"floatingWindow\": true, \"exportImage\": true");
        File.WriteAllText(Path.Combine(projectDir, "awa2wx.json"), badConfig);
        BuildResult warned = Awa2WxCompiler.Build(projectDir, Path.Combine(_tempDir, "cap-out3"));
        Assert.Contains(warned.ConfigWarnings, w => w.Path == "capabilities.floatingWindow");
        Assert.False(warned.Capabilities!.Capabilities[CapabilityIds.FloatingWindow]);
        var strictEx = Assert.Throws<CompileException>(() => Awa2WxCompiler.Build(projectDir, Path.Combine(_tempDir, "cap-out4"), strict: true));
        Assert.Contains("capabilities.floatingWindow", strictEx.Message);
    }

    [Fact]
    public void Runtime_bridges_cover_foreground_notify_subscribe_file_choose_and_card_png()
    {
        string dir = Path.Combine(_tempDir, "runtime-test");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "awa2wx-runtime.js"), (string)typeof(CSharpTranspiler).Assembly
            .GetType("Awa2Wx.Core.TemplateAssets")!
            .GetMethod("Read", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!
            .Invoke(null, new object[] { "csharp-runtime.js" })!, new UTF8Encoding(false));
        const string script = """
            const assert = require('assert');
            const rt = require('./awa2wx-runtime.js');
            (async () => {
              // Node/browser fallbacks
              const svg = await rt.wx.ExportCardPng('猪事办回执', '2026-12-26 09:30', '买苹果 ¥ 18.80\n购物 · 已入账', 'receipt.png', false);
              assert.ok(svg.startsWith('data:image/svg+xml'), svg.slice(0, 40));
              const decoded = decodeURIComponent(svg);
              assert.ok(decoded.includes('猪事办回执'));
              assert.ok(decoded.includes('买苹果'));
              assert.strictEqual(await rt.wx.RequestSubscribeMessage(''), false);
              assert.strictEqual(await rt.wx.ChooseTextFile('txt,json'), '');
              assert.strictEqual(await rt.wx.NotifyForeground('标题', '内容'), true);

              // WeChat wx API path
              let toast = null, vibes = 0, saved = null, readPath = null;
              let canvasDraws = 0;
              global.wx = {
                showToast(o) { toast = o.title; o.complete && o.complete(); },
                vibrateShort() { vibes++; },
                requestSubscribeMessage(o) { o.success({ [o.tmplIds[0]]: 'accept' }); },
                chooseMessageFile(o) { o.success({ tempFiles: [{ path: 'wxfile://save.txt' }] }); },
                getFileSystemManager() {
                  return { readFile(o) { readPath = o.filePath; o.success({ data: 'PIGDESK1\nok' }); } };
                },
                createOffscreenCanvas(o) {
                  return {
                    width: o.width, height: o.height,
                    getContext() {
                      return new Proxy({}, {
                        get(target, prop) {
                          if (prop in target) return target[prop];
                          return function () { canvasDraws++; };
                        },
                        set(target, prop, value) { target[prop] = value; return true; }
                      });
                    }
                  };
                },
                canvasToTempFilePath(o) { o.success({ tempFilePath: 'wxfile://card.png' }); },
                saveImageToPhotosAlbum(o) { saved = o.filePath; o.success && o.success(); }
              };
              assert.strictEqual(await rt.wx.NotifyForeground('标题', '内容'), true);
              assert.ok(toast && toast.includes('标题'));
              assert.strictEqual(vibes, 1);
              assert.strictEqual(await rt.wx.RequestSubscribeMessage('tmpl-1'), true);
              assert.strictEqual(await rt.wx.ChooseTextFile('txt,json'), 'PIGDESK1\nok');
              assert.strictEqual(readPath, 'wxfile://save.txt');
              const pngPath = await rt.wx.ExportCardPng('回执', '副标题', '正文', 'card', true);
              assert.strictEqual(pngPath, 'wxfile://card.png');
              assert.strictEqual(saved, 'wxfile://card.png');
              assert.ok(canvasDraws > 5);
              console.log('ok');
            })().catch(err => { console.error(err); process.exit(1); });
            """;
        File.WriteAllText(Path.Combine(dir, "test.js"), script, new UTF8Encoding(false));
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
        Assert.True(process.ExitCode == 0, $"Node failed ({process.ExitCode}):\n{stdout}\n{stderr}");
        Assert.Contains("ok", stdout.Trim());
    }
}
