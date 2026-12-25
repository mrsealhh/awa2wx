using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Awa2Wx.Core;

namespace Awa2Wx.Cli;

internal static class Program
{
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
            if (args[0] == "build") return RunBuild(args.Skip(1).ToArray());
            if (args[0] == "analyze") return RunAnalyze(args.Skip(1).ToArray());

            Console.Error.WriteLine($"awa2wx: unknown command '{args[0]}'.");
            PrintHelp();
            return 2;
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
            Console.Error.WriteLine("Usage: awa2wx build <projectDir> [--out <dir>] [--appid <wx...|touristappid>] [--no-preview]");
            return 2;
        }
        string projectDir = args[0];
        string? outDir = null;
        string? appId = null;
        bool? preview = null;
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
                default:
                    Console.Error.WriteLine($"Unknown build option: {args[i]}");
                    return 2;
            }
        }

        BuildResult result = Awa2WxCompiler.Build(projectDir, outDir, appId, preview);
        Console.WriteLine($"awa2wx {Awa2WxCompiler.Version} build OK");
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
        return 0;
    }

    private static int RunAnalyze(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Usage: awa2wx analyze <file.awaui> [more.awaui ...]");
            return 2;
        }
        foreach (string path in args)
        {
            string full = Path.GetFullPath(path);
            if (!File.Exists(full))
            {
                Console.Error.WriteLine($"awa2wx: file not found: {full}");
                return 1;
            }
            string source = File.ReadAllText(full, Encoding.UTF8);
            MarkupAudit audit = ProjectAudit.AnalyzeMarkup(source);
            Console.WriteLine($"{path}: {audit.Lines} lines, {audit.Elements} elements, @if {audit.IfCount}, @foreach {audit.ForEachCount}, @for {audit.ForCount}, @code {audit.CodeBlocks}, interpolations {audit.Interpolations}");
            Console.WriteLine("  tags: " + string.Join(", ", audit.Tags.Select(p => $"{p.Key}x{p.Value}")));
            Console.WriteLine("  events: " + (audit.Events.Count == 0 ? "(none)" : string.Join(", ", audit.Events.Select(p => $"{p.Key}x{p.Value}"))));
            Console.WriteLine($"  C# signals: Store.* {audit.StoreReferences}, LensText.* {audit.LensTextReferences}, lambdas {audit.CSharpLambdaCount}");
        }
        return 0;
    }

    private static void PrintHelp()
    {
        Console.WriteLine(
            "awa2wx " + Awa2WxCompiler.Version + " — AwaUI .awaui markup subset -> WeChat Mini Program compiler\n" +
            "\n" +
            "Usage:\n" +
            "  awa2wx build <projectDir> [--out <dir>] [--appid <wx...|touristappid>] [--no-preview]\n" +
            "      Compile awa2wx.json project into miniprogram/ + preview/ + REPORT.md.\n" +
            "      Default output: ./dist/<project name>.\n" +
            "\n" +
            "  awa2wx analyze <file.awaui> [more.awaui ...]\n" +
            "      Print markup audit stats (elements, directives, events, C# dependency signals).\n" +
            "\n" +
            "  awa2wx version | help\n" +
            "\n" +
            "Project config: awa2wx.json in the project directory (see docs/configuration.md).\n" +
            "Generate with a real test AppID when calling WeChat DevTools CLI: --appid wx...");
    }
}
