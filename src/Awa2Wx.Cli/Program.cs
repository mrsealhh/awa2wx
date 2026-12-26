using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Awa2Wx.Core;
using Awa2Wx.Core.Import;

namespace Awa2Wx.Cli;

internal static class Program
{
    private const int DefaultPort = 5173;
    private static readonly JsonSerializerOptions InspectJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0 || args[0] is "help" or "-h" or "--help")
            {
                PrintHelp();
                return 0;
            }
            if (args[0] is "version" or "-v" or "--version")
            {
                Console.WriteLine("awa2wx " + Awa2WxCompiler.Version);
                return 0;
            }
            switch (args[0])
            {
                case "build": return RunBuild(args.Skip(1).ToArray());
                case "dev": return RunDev(args.Skip(1).ToArray());
                case "serve": return RunServe(args.Skip(1).ToArray());
                case "init": return RunInit(args.Skip(1).ToArray());
                case "import": return RunImport(args.Skip(1).ToArray());
                case "analyze": return RunAnalyze(args.Skip(1).ToArray());
                case "inspect": return RunInspect(args.Skip(1).ToArray());
                default:
                    Console.Error.WriteLine($"awa2wx: unknown command '{args[0]}'.");
                    PrintHelp();
                    return 2;
            }
        }
        catch (CompileException ex)
        {
            Console.Error.WriteLine("awa2wx: error: " + ex.Message);
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("awa2wx: unexpected error: " + ex.Message);
            return 1;
        }
    }

    private static int RunBuild(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("-", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Usage: awa2wx build <projectDir> [--out <dir>] [--appid <wx...|touristappid>] [--no-preview] [--strict]");
            return 2;
        }
        string projectDir = args[0];
        string? outDir = null;
        string? appId = null;
        bool? preview = null;
        bool strict = false;
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--out":
                case "-o":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine("--out needs a directory."); return 2; }
                    outDir = args[++i];
                    break;
                case "--appid":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine("--appid needs a value."); return 2; }
                    appId = args[++i];
                    break;
                case "--no-preview":
                    preview = false;
                    break;
                case "--preview":
                    preview = true;
                    break;
                case "--strict":
                    strict = true;
                    break;
                default:
                    Console.Error.WriteLine($"Unknown build option: {args[i]}");
                    return 2;
            }
        }
        BuildResult result = BuildAndPrint(projectDir, outDir, appId, preview, strict);
        return 0;
    }

    private static int RunDev(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("-", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Usage: awa2wx dev <projectDir> [--out <dir>] [--appid <...>] [--port 5173] [--open] [--strict]");
            return 2;
        }
        string projectDir = args[0];
        string? outDir = null;
        string? appId = null;
        int port = DefaultPort;
        bool open = false;
        bool strict = false;
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--out":
                case "-o":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine("--out needs a directory."); return 2; }
                    outDir = args[++i];
                    break;
                case "--appid":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine("--appid needs a value."); return 2; }
                    appId = args[++i];
                    break;
                case "--port":
                case "-p":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], out port)) { Console.Error.WriteLine("--port needs a number."); return 2; }
                    break;
                case "--open":
                    open = true;
                    break;
                case "--strict":
                    strict = true;
                    break;
                default:
                    Console.Error.WriteLine($"Unknown dev option: {args[i]}");
                    return 2;
            }
        }
        BuildResult result = BuildAndPrint(projectDir, outDir, appId, preview: true, strict);
        PreviewServer.Serve(result.OutputDirectory, port, open);
        return 0;
    }

    private static int RunServe(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("-", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Usage: awa2wx serve <buildOutputDir> [--port 5173] [--open]");
            return 2;
        }
        string dir = args[0];
        int port = DefaultPort;
        bool open = false;
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--port":
                case "-p":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], out port)) { Console.Error.WriteLine("--port needs a number."); return 2; }
                    break;
                case "--open":
                    open = true;
                    break;
                default:
                    Console.Error.WriteLine($"Unknown serve option: {args[i]}");
                    return 2;
            }
        }
        PreviewServer.Serve(dir, port, open);
        return 0;
    }

    private static int RunInit(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("-", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Usage: awa2wx init <dir> [--name <project-name>] [--csharp]");
            return 2;
        }
        string dir = args[0];
        string? name = null;
        bool useCSharp = false;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--name" && i + 1 < args.Length) name = args[++i];
            else if (args[i] == "--csharp") useCSharp = true;
            else { Console.Error.WriteLine($"Unknown init option: {args[i]}"); return 2; }
        }
        string created = Awa2WxScaffold.Create(dir, name, useCSharp);
        Console.WriteLine($"awa2wx starter created at: {created}{((useCSharp) ? " (C# mode)" : string.Empty)}");
        Console.WriteLine("Next steps:");
        Console.WriteLine($"  awa2wx dev \"{created}\" --port {DefaultPort} --open");
        Console.WriteLine($"  awa2wx build \"{created}\" --out \"{Path.Combine(created, "dist")}\" --appid wx你的测试AppID");
        return 0;
    }

    private static int RunImport(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("-", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Usage: awa2wx import <sourceDir> --out <targetDir> [--name <project-name>] [--force]");
            return 2;
        }
        string sourceDir = args[0];
        string? outDir = null;
        string? name = null;
        bool force = false;
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--out":
                case "-o":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine("--out needs a directory."); return 2; }
                    outDir = args[++i];
                    break;
                case "--name":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine("--name needs a value."); return 2; }
                    name = args[++i];
                    break;
                case "--force":
                    force = true;
                    break;
                default:
                    Console.Error.WriteLine($"Unknown import option: {args[i]}");
                    return 2;
            }
        }
        if (string.IsNullOrWhiteSpace(outDir))
        {
            Console.Error.WriteLine("awa2wx import requires --out <targetDir>.");
            return 2;
        }
        ImportResult result = ProjectImporter.Import(sourceDir, outDir, name, force);
        int importedPages = result.Pages.Count(p => p.SourcePath.Length > 0);
        int activeImported = result.Pages.Count(p => p.Active && p.SourcePath.Length > 0);
        Console.WriteLine($"awa2wx import: {importedPages} .awaui page(s) imported ({activeImported} active), {result.LogicFiles.Count} C# source(s), {result.Styles.Files.Count} style(s) -> {result.TargetDirectory}");
        if (result.PlaceholderPageEmitted)
        {
            Console.WriteLine("  note: no imported page passed the subset preflight; emitted placeholder page 'import-pending' (skeleton only, not a completed migration).");
        }
        if (result.BuildAttempted && result.BuildSucceeded)
        {
            Console.WriteLine($"  build: OK (skeleton built with {result.BuiltPageNames.Count} page(s), {(result.BuiltMiniProgramBytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture)} KB)");
        }
        else if (result.BuildAttempted)
        {
            string firstLine = (result.BuildError ?? "unknown error").Split('\n')[0].Trim();
            Console.WriteLine("  build: FAILED — " + firstLine);
            Console.WriteLine("  see IMPORT_REPORT.md for exact compile errors; skeleton emitted but not buildable yet.");
        }
        if (result.Blockers.Count > 0)
        {
            Console.WriteLine($"  blockers: {result.Blockers.Count} (see report: {string.Join(", ", result.Blockers.Select(b => b.Id))})");
        }
        Console.WriteLine($"  report: {result.ReportPath}");
        Console.WriteLine($"  manifest: {result.ManifestPath}");
        Console.WriteLine("Next steps:");
        Console.WriteLine($"  awa2wx build \"{result.TargetDirectory}\" --out dist");
        return 0;
    }

    private static BuildResult BuildAndPrint(string projectDir, string? outDir, string? appId, bool? preview, bool strict = false)
    {
        BuildResult result = Awa2WxCompiler.Build(projectDir, outDir, appId, preview, strict);
        Console.WriteLine($"awa2wx {Awa2WxCompiler.Version} build OK");
        foreach (ConfigWarning warning in result.ConfigWarnings)
        {
            Console.WriteLine($"  config warning: {warning.Path}: {warning.Message}");
        }
        foreach (PageBuildResult page in result.Pages)
        {
            Console.WriteLine($"  page '{page.Name}': {page.Stats.Elements} elements, {page.Stats.ForEachBlocks} @foreach, {page.Stats.IfBlocks} @if, {page.Stats.Events} events, {page.Stats.AppIcons} AppIcon");
            Console.WriteLine($"    WXML {page.WxmlBytes} B, WXSS {page.WxssBytes} B, JS {page.JsBytes} B" + (page.Css != null ? $", CSS {page.Css.KeptRules}/{page.Css.TotalRules} rules kept" : string.Empty));
        }
        Console.WriteLine($"  output: {result.OutputDirectory}");
        Console.WriteLine($"  mini program: {result.MiniProgramDirectory} ({(result.MiniProgramBytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture)} KB)");
        if (result.PreviewDirectory != null)
        {
            Console.WriteLine($"  preview: {Path.Combine(result.PreviewDirectory, "index.html")}");
        }
        Console.WriteLine($"  report: {result.ReportPath}");
        return result;
    }

    private static int RunAnalyze(string[] args)
    {
        bool json = false;
        var files = new List<string>();
        foreach (string arg in args)
        {
            if (arg == "--json") { json = true; continue; }
            if (arg.StartsWith("-", StringComparison.Ordinal))
            {
                Console.Error.WriteLine($"Unknown analyze option: {arg}");
                return 2;
            }
            files.Add(arg);
        }
        if (files.Count == 0)
        {
            Console.Error.WriteLine("Usage: awa2wx analyze [--json] <file.awaui> [more.awaui ...]");
            return 2;
        }
        var audits = new List<(string Path, MarkupAudit Audit)>();
        foreach (string path in files)
        {
            string full = Path.GetFullPath(path);
            if (!File.Exists(full))
            {
                Console.Error.WriteLine($"awa2wx: file not found: {full}");
                return 1;
            }
            string source = File.ReadAllText(full, Encoding.UTF8);
            MarkupAudit audit = ProjectAudit.AnalyzeMarkup(source);
            audits.Add((path, audit));
            if (!json)
            {
                Console.WriteLine($"{path}: {audit.Lines} lines, {audit.Elements} elements, @if {audit.IfCount}, @foreach {audit.ForEachCount}, @for {audit.ForCount}, @code {audit.CodeBlocks}, interpolations {audit.Interpolations}");
                Console.WriteLine("  tags: " + string.Join(", ", audit.Tags.Select(p => $"{p.Key}x{p.Value}")));
                Console.WriteLine("  events: " + (audit.Events.Count == 0 ? "(none)" : string.Join(", ", audit.Events.Select(p => $"{p.Key}x{p.Value}"))));
                Console.WriteLine($"  C# signals: Store.* {audit.StoreReferences}, LensText.* {audit.LensTextReferences}, lambdas {audit.CSharpLambdaCount}");
            }
        }
        if (json)
        {
            AuditReport report = ProjectAudit.CreateReport(audits);
            Console.WriteLine(ProjectAudit.ToJson(report));
        }
        return 0;
    }

    private static int RunInspect(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("-", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Usage: awa2wx inspect <projectDir> [--json]");
            return 2;
        }
        string projectDir = args[0];
        bool json = false;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--json") json = true;
            else
            {
                Console.Error.WriteLine($"Unknown inspect option: {args[i]}");
                return 2;
            }
        }
        Awa2WxProject project = Awa2WxProject.Load(projectDir);
        if (json)
        {
            var payload = new Dictionary<string, object?>
            {
                ["generator"] = "awa2wx " + Awa2WxCompiler.Version,
                ["schema"] = "schema/" + Awa2WxProject.SchemaFileName,
                ["name"] = project.Name,
                ["appId"] = project.AppId,
                ["target"] = project.ResolvedCapabilities.Target,
                ["capabilities"] = project.ResolvedCapabilities.Values,
                ["preview"] = project.Preview,
                ["window"] = new Dictionary<string, object?>
                {
                    ["navigationBarTitleText"] = project.Window.NavigationBarTitleText,
                    ["navigationBarBackgroundColor"] = project.Window.NavigationBarBackgroundColor,
                    ["navigationBarTextStyle"] = project.Window.NavigationBarTextStyle,
                    ["backgroundColor"] = project.Window.BackgroundColor,
                    ["backgroundTextStyle"] = project.Window.BackgroundTextStyle,
                },
                ["csharp"] = project.CSharp == null ? null : new Dictionary<string, object?>
                {
                    ["sources"] = project.CSharp.Sources,
                    ["sourceCount"] = project.CSharp.Sources.Count,
                    ["output"] = project.CSharp.Output,
                    ["usings"] = project.CSharp.Usings,
                },
                ["markup"] = new Dictionary<string, object?>
                {
                    ["imports"] = project.Markup?.Imports ?? new List<string>(),
                },
                ["pages"] = project.Pages.Select(p => new Dictionary<string, object?>
                {
                    ["name"] = p.Name,
                    ["title"] = p.Title,
                    ["markup"] = p.Markup,
                    ["styleSheet"] = p.StyleSheet,
                    ["pageWxss"] = p.PageWxss,
                    ["behavior"] = p.Behavior,
                    ["component"] = p.Component,
                    ["csharpTemplates"] = p.CSharpTemplates,
                    ["runtime"] = p.Runtime,
                    ["data"] = p.Data,
                    ["extraClasses"] = p.ExtraClasses,
                }).ToList(),
                ["components"] = project.Components.Select(c => new Dictionary<string, object?>
                {
                    ["tag"] = c.Tag,
                    ["markup"] = c.Markup,
                    ["component"] = c.Component,
                    ["styleSheet"] = c.StyleSheet,
                    ["pageWxss"] = c.PageWxss,
                    ["csharpTemplates"] = c.CSharpTemplates,
                }).ToList(),
                ["assets"] = project.Assets,
                ["assetCount"] = project.Assets.Count,
                ["warnings"] = project.Warnings.Select(w => new Dictionary<string, object?>
                {
                    ["path"] = w.Path,
                    ["message"] = w.Message,
                }).ToList(),
            };
            Console.WriteLine(JsonSerializer.Serialize(payload, InspectJsonOptions));
            return 0;
        }
        Console.WriteLine($"awa2wx inspect: {project.Name} (awa2wx {Awa2WxCompiler.Version})");
        Console.WriteLine($"  appId: {project.AppId}  preview: {(project.Preview ? "on" : "off")}  schema: schema/{Awa2WxProject.SchemaFileName}");
        Console.WriteLine($"  target: {project.ResolvedCapabilities.Target}  capabilities: " + string.Join(", ", project.ResolvedCapabilities.Values.Select(p => $"{p.Key}={(p.Value ? "on" : "off")}")));
        Console.WriteLine($"  window: title='{project.Window.NavigationBarTitleText}', nav={project.Window.NavigationBarTextStyle}/{project.Window.NavigationBarBackgroundColor}, bg={project.Window.BackgroundTextStyle}/{project.Window.BackgroundColor}");
        Console.WriteLine("  csharp: " + (project.CSharp == null
            ? "not configured"
            : $"{project.CSharp.Sources.Count} source(s) -> {project.CSharp.Output}" + (project.CSharp.Usings.Count > 0 ? $" (+{project.CSharp.Usings.Count} using(s))" : string.Empty)));
        Console.WriteLine($"  markup imports: {(project.Markup == null ? 0 : project.Markup.Imports.Count)}");
        Console.WriteLine($"  assets: {project.Assets.Count}");
        Console.WriteLine($"  pages ({project.Pages.Count}):");
        foreach (PageConfig page in project.Pages)
        {
            string logic = !string.IsNullOrWhiteSpace(page.Component)
                ? "component " + page.Component
                : !string.IsNullOrWhiteSpace(page.Behavior)
                    ? "behavior " + page.Behavior
                    : "auto (@code / none)";
            Console.WriteLine($"    - {page.Name}: {page.Markup} [{logic}]");
        }
        Console.WriteLine($"  components ({project.Components.Count}):");
        foreach (ComponentConfig component in project.Components)
        {
            string cls = string.IsNullOrWhiteSpace(component.Component) ? " (auto C# type)" : $" -> {component.Component}";
            string tpl = component.CSharpTemplates ? " [csharpTemplates]" : string.Empty;
            Console.WriteLine($"    - <{component.Tag}>: {component.Markup}{cls}{tpl}");
        }
        if (project.Warnings.Count == 0)
        {
            Console.WriteLine("  warnings: none");
        }
        else
        {
            Console.WriteLine($"  warnings ({project.Warnings.Count}):");
            foreach (ConfigWarning warning in project.Warnings)
            {
                Console.WriteLine($"    - {warning.Path}: {warning.Message}");
            }
        }
        return 0;
    }

    private static void PrintHelp()
    {
        Console.WriteLine(
            "awa2wx " + Awa2WxCompiler.Version + " — AwaUI .awaui markup subset -> WeChat Mini Program compiler\n" +
            "\n" +
            "Usage:\n" +
            "  awa2wx init <dir> [--name <project-name>] [--csharp]\n" +
            "      Create a minimal buildable starter project (JS behavior or --csharp component).\n" +
            "\n" +
            "  awa2wx build <projectDir> [--out <dir>] [--appid <wx...|touristappid>] [--no-preview] [--strict]\n" +
            "      Compile awa2wx.json into miniprogram/ + preview/ + REPORT.md.\n" +
            "      Default output: ./dist/<project name>. --strict turns config warnings into errors.\n" +
            "\n" +
            "  awa2wx dev <projectDir> [--out <dir>] [--appid <...>] [--port 5173] [--open] [--strict]\n" +
            "      Build (with preview) and serve the browser preview locally.\n" +
            "\n" +
            "  awa2wx serve <buildOutputDir> [--port 5173] [--open]\n" +
            "      Serve an already built output directory (preview/ or any folder with index.html).\n" +
            "\n" +
            "  awa2wx import <sourceDir> --out <targetDir> [--name <project-name>] [--force]\n" +
            "      Scaffold an awa2wx project from an existing AwAUI project and write IMPORT_REPORT.md\n" +
            "      with detected blockers, roadmap/issue mapping and build status.\n" +
            "      Exits 0 when the skeleton + report were emitted (even if the build failed).\n" +
            "\n" +
            "  awa2wx analyze [--json] <file.awaui> [more.awaui ...]\n" +
            "      Print markup audit stats (elements, directives, events, C# dependency signals).\n" +
            "      --json emits a machine-readable report with per-file stats and a summary.\n" +
            "\n" +
            "  awa2wx inspect <projectDir> [--json]\n" +
            "      Print the resolved awa2wx.json summary (pages, components, csharp, assets, warnings).\n" +
            "      --json emits a machine-readable summary for AI/tooling.\n" +
            "\n" +
            "  awa2wx version | help\n" +
            "\n" +
            "Config: awa2wx.json in the project directory (see docs/configuration.md and schema/awa2wx.schema.json).\n" +
            "Use --appid wx... when calling WeChat DevTools CLI with a real test AppID.");
    }
}
