using System;
using System.Collections.Generic;
using Awa2Wx.Core.CSharp;

namespace Awa2Wx.Core;

public sealed class BuildResult
{
    public string OutputDirectory { get; init; } = string.Empty;
    public string MiniProgramDirectory { get; init; } = string.Empty;
    public string? PreviewDirectory { get; init; }
    public string ReportPath { get; init; } = string.Empty;
    public string AppId { get; init; } = string.Empty;
    public long MiniProgramBytes { get; init; }
    public long PreviewBytes { get; init; }
    public List<PageBuildResult> Pages { get; init; } = new();
    public CSharpCompileResult? CSharp { get; init; }
    public string? CSharpModulePath { get; init; }
    /// <summary>Non-fatal config diagnostics from <c>awa2wx.json</c> (unknown properties, empty csharp.sources, ...).</summary>
    public IReadOnlyList<ConfigWarning> ConfigWarnings { get; init; } = Array.Empty<ConfigWarning>();
    /// <summary>Informational heuristic dynamic-class inference diagnostics (one per page with inferred classes). These are not config warnings and never trigger <c>--strict</c>.</summary>
    public IReadOnlyList<string> InferenceWarnings { get; init; } = Array.Empty<string>();
    /// <summary>Resolved platform capability manifest (written to <c>capabilities.json</c>).</summary>
    public CapabilityManifest? Capabilities { get; init; }
    public string? CapabilityManifestPath { get; init; }
}

public sealed class PageBuildResult
{
    public string Name { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string WxmlPath { get; init; } = string.Empty;
    public string WxssPath { get; init; } = string.Empty;
    public string JsPath { get; init; } = string.Empty;
    public int WxmlBytes { get; init; }
    public int WxssBytes { get; init; }
    public int JsBytes { get; init; }
    public CompileStats Stats { get; init; } = new();
    public CssAnalysis? Css { get; init; }
    /// <summary>Dynamic classes inferred from literal tokens in configured data/runtime/behavior JS and component C# sources that exist as selectors in the page styleSheet (sorted ordinal).</summary>
    public IReadOnlyList<string> InferredClasses { get; init; } = Array.Empty<string>();
}
