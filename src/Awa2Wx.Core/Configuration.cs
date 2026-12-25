using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Awa2Wx.Core;

/// <summary>Root configuration loaded from <c>awa2wx.json</c> in a project directory.</summary>
public sealed class Awa2WxProject
{
    public const string ConfigFileName = "awa2wx.json";

    public string Name { get; set; } = "awa2wx-app";
    public string AppId { get; set; } = "touristappid";
    public WindowConfig Window { get; set; } = new();
    public bool Preview { get; set; } = true;
    public List<PageConfig> Pages { get; set; } = new();
    /// <summary>Optional explicit custom components. Unlisted capitalized tags are auto-discovered under components/&lt;Tag&gt;.awaui.</summary>
    public List<ComponentConfig> Components { get; set; } = new();
    /// <summary>Optional C# sources to compile to a JS module (experimental restricted transpiler).</summary>
    public CSharpConfig? CSharp { get; set; }
    /// <summary>Optional AwAUI markup settings (imports/global usings applied to captured <c>@code</c> blocks).</summary>
    public MarkupConfig? Markup { get; set; }
    /// <summary>Optional static asset files/directories (relative to the project) copied verbatim into the mini program and preview roots (e.g. <c>assets</c> with SVG/PNG files).</summary>
    public List<string> Assets { get; set; } = new();

    /// <summary>Absolute project directory (set by <see cref="Load"/>).</summary>
    public string Directory { get; private set; } = string.Empty;

    public static Awa2WxProject Load(string projectDirectory)
    {
        string dir = Path.GetFullPath(projectDirectory);
        string configPath = Path.Combine(dir, ConfigFileName);
        if (!File.Exists(configPath))
        {
            throw new CompileException($"Cannot find {ConfigFileName} in '{dir}'.");
        }
        string json = File.ReadAllText(configPath);
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };
        Awa2WxProject? project;
        try
        {
            project = JsonSerializer.Deserialize<Awa2WxProject>(json, options);
        }
        catch (JsonException ex)
        {
            throw new CompileException($"Invalid {ConfigFileName}: {ex.Message}");
        }
        if (project == null) throw new CompileException($"{ConfigFileName} is empty.");
        project.Directory = dir;
        project.Window ??= new WindowConfig();
        project.Pages ??= new List<PageConfig>();
        project.Components ??= new List<ComponentConfig>();
        project.Assets ??= new List<string>();
        return project;
    }
}

public sealed class ComponentConfig
{
    /// <summary>PascalCase tag used in .awaui markup (e.g. StatBadge). Defaults to the markup filename without extension.</summary>
    public string Tag { get; set; } = string.Empty;
    /// <summary>Path to the component's .awaui markup, relative to the project directory.</summary>
    public string Markup { get; set; } = string.Empty;
    /// <summary>Fully-qualified C# component class. Defaults to &lt;markup @namespace&gt;.&lt;fileName&gt;.</summary>
    public string? Component { get; set; }
    /// <summary>AwAUI-style stylesheet for the component's WXSS. Defaults to the first page's styleSheet when omitted.</summary>
    public string? StyleSheet { get; set; }
    /// <summary>Optional WXSS appended after extracted shared rules.</summary>
    public string? PageWxss { get; set; }
    /// <summary>Lower real C# template expressions/events in this component's markup even without a <c>@code</c> block. The component class must be declared <c>partial</c>.</summary>
    public bool CSharpTemplates { get; set; }
}

public sealed class WindowConfig
{
    public string NavigationBarTitleText { get; set; } = "awa2wx app";
    public string NavigationBarBackgroundColor { get; set; } = "#f7f4ee";
    public string NavigationBarTextStyle { get; set; } = "black";
    public string BackgroundColor { get; set; } = "#f7f4ee";
    public string BackgroundTextStyle { get; set; } = "light";
}

public sealed class PageConfig
{
    /// <summary>Page route segment; generated as pages/&lt;name&gt;/&lt;name&gt;.*</summary>
    public string Name { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    /// <summary>Path to an .awaui markup file, relative to the project directory.</summary>
    public string Markup { get; set; } = string.Empty;
    /// <summary>Optional AwAUI-style stylesheet (e.g. app.css) used as the design token / shared rule source.</summary>
    public string? StyleSheet { get; set; }
    /// <summary>Additional class names produced dynamically at runtime (so matching rules from StyleSheet are kept).</summary>
    public List<string> ExtraClasses { get; set; } = new();
    /// <summary>Optional WXSS file appended after extracted shared rules (mobile layout overrides).</summary>
    public string? PageWxss { get; set; }
    /// <summary>Page behavior JS file (Page({...})); copied to pages/&lt;name&gt;/&lt;name&gt;.js. Either behavior or component is required.</summary>
    public string Behavior { get; set; } = string.Empty;
    /// <summary>Fully-qualified C# component class name (e.g. TodoMini.TodoPage). When set, behavior JS is generated automatically.</summary>
    public string? Component { get; set; }
    /// <summary>Lower real C# template expressions/events for this component page even without a <c>@code</c> block. The component must be declared <c>partial</c>.</summary>
    public bool CSharpTemplates { get; set; }
    /// <summary>Optional runtime JS file; copied to runtime/&lt;fileName&gt; so behavior can require it via ../../runtime/&lt;fileName&gt;.</summary>
    public string Runtime { get; set; } = string.Empty;
    /// <summary>Optional data module; copied to pages/&lt;name&gt;/data.js.</summary>
    public string? Data { get; set; }
}

public sealed class CSharpConfig
{
    /// <summary>C# source files relative to the project directory.</summary>
    public List<string> Sources { get; set; } = new();
    /// <summary>Generated module path relative to the miniprogram root. Default: generated/csharp.js.</summary>
    public string Output { get; set; } = "generated/csharp.js";
    /// <summary>Extra namespace imports added to every synthesized <c>@code</c> source.</summary>
    public List<string> Usings { get; set; } = new();
}

public sealed class MarkupConfig
{
    /// <summary>AwAUI <c>_Imports.awaui</c>-style files whose <c>@using</c> directives apply to captured <c>@code</c> blocks.</summary>
    public List<string> Imports { get; set; } = new();
}
