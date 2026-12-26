using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Awa2Wx.Core;

/// <summary>Configuration diagnostic tied to a JSON path in <c>awa2wx.json</c>.</summary>
public sealed class ConfigWarning
{
    public string Path { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;

    public override string ToString() => string.IsNullOrEmpty(Path) ? Message : $"{Path}: {Message}";
}

/// <summary>Root configuration loaded from <c>awa2wx.json</c> in a project directory.</summary>
public sealed class Awa2WxProject
{
    public const string ConfigFileName = "awa2wx.json";
    public const string SchemaFileName = "awa2wx.schema.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly string[] TopLevelProperties =
    {
        "$schema", "name", "appId", "target", "capabilities", "window", "preview", "pages", "components", "csharp", "markup", "assets",
    };
    private static readonly string[] WindowProperties =
    {
        "navigationBarTitleText", "navigationBarBackgroundColor", "navigationBarTextStyle", "backgroundColor", "backgroundTextStyle",
    };
    private static readonly string[] PageProperties =
    {
        "name", "title", "markup", "styleSheet", "extraClasses", "pageWxss", "behavior", "component", "csharpTemplates", "runtime", "data",
    };
    private static readonly string[] ComponentProperties =
    {
        "tag", "markup", "component", "styleSheet", "pageWxss", "csharpTemplates",
    };
    private static readonly string[] CSharpProperties = { "sources", "output", "usings" };
    private static readonly string[] MarkupProperties = { "imports" };

    public string Name { get; set; } = "awa2wx-app";
    public string AppId { get; set; } = "touristappid";
    /// <summary>Compilation target profile. Currently only <c>wechat</c> is supported.</summary>
    public string Target { get; set; } = "wechat";
    /// <summary>Optional capability overrides (e.g. <c>{"exportImage": false}</c>). Unsupported platform capabilities cannot be enabled.</summary>
    public Dictionary<string, bool> Capabilities { get; set; } = new(StringComparer.Ordinal);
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
    [JsonIgnore]
    public string Directory { get; private set; } = string.Empty;

    /// <summary>Non-fatal configuration diagnostics collected by <see cref="Load"/> (unknown keys, suspicious/empty values).</summary>
    [JsonIgnore]
    public List<ConfigWarning> Warnings { get; } = new();

    /// <summary>Resolved capability profile after applying <see cref="Capabilities"/> overrides (set by <see cref="Load"/>).</summary>
    [JsonIgnore]
    public CapabilityProfile ResolvedCapabilities { get; private set; } = CapabilityProfile.CreateDefault();

    public static Awa2WxProject Load(string projectDirectory, bool strict = false)
    {
        string dir = Path.GetFullPath(projectDirectory);
        string configPath = Path.Combine(dir, ConfigFileName);
        if (!File.Exists(configPath))
        {
            throw new CompileException($"Cannot find {ConfigFileName} in '{dir}'.");
        }
        string json = File.ReadAllText(configPath);
        var warnings = new List<ConfigWarning>();
        Awa2WxProject? project;
        try
        {
            CollectUnknownPropertyWarnings(json, warnings);
            project = JsonSerializer.Deserialize<Awa2WxProject>(json, JsonOptions);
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
        project.Capabilities ??= new Dictionary<string, bool>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(project.Target)) project.Target = "wechat";
        project.ResolvedCapabilities = CapabilityProfile.Resolve(project.Target, project.Capabilities, warnings);
        if (project.CSharp != null)
        {
            project.CSharp.Sources ??= new List<string>();
            project.CSharp.Usings ??= new List<string>();
            if (string.IsNullOrWhiteSpace(project.CSharp.Output)) project.CSharp.Output = "generated/csharp.js";
            if (project.CSharp.Sources.Count == 0)
            {
                warnings.Add(new ConfigWarning
                {
                    Path = "csharp.sources",
                    Message = "'csharp' is configured but 'csharp.sources' is empty; no project C# sources will be compiled (only @code blocks, if any).",
                });
            }
        }
        if (project.Markup != null)
        {
            project.Markup.Imports ??= new List<string>();
        }
        project.Warnings.Clear();
        project.Warnings.AddRange(warnings);
        if (strict && warnings.Count > 0)
        {
            var sb = new StringBuilder();
            sb.Append($"{ConfigFileName} has {warnings.Count} configuration warning(s) in strict mode:");
            foreach (ConfigWarning warning in warnings)
            {
                sb.AppendLine();
                sb.Append("  - ").Append(warning);
            }
            throw new CompileException(sb.ToString());
        }
        return project;
    }

    private static void CollectUnknownPropertyWarnings(string json, List<ConfigWarning> warnings)
    {
        using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return;

        CheckObjectProperties(root, string.Empty, TopLevelProperties, warnings);
        if (TryGetPropertyIgnoreCase(root, "window", out JsonElement window) && window.ValueKind == JsonValueKind.Object)
        {
            CheckObjectProperties(window, "window", WindowProperties, warnings);
        }
        if (TryGetPropertyIgnoreCase(root, "csharp", out JsonElement csharp) && csharp.ValueKind == JsonValueKind.Object)
        {
            CheckObjectProperties(csharp, "csharp", CSharpProperties, warnings);
        }
        if (TryGetPropertyIgnoreCase(root, "markup", out JsonElement markup) && markup.ValueKind == JsonValueKind.Object)
        {
            CheckObjectProperties(markup, "markup", MarkupProperties, warnings);
        }
        CheckArrayObjects(root, "pages", "pages", PageProperties, warnings);
        CheckArrayObjects(root, "components", "components", ComponentProperties, warnings);
    }

    private static void CheckArrayObjects(JsonElement root, string propertyName, string pathPrefix, string[] knownProperties, List<ConfigWarning> warnings)
    {
        if (!TryGetPropertyIgnoreCase(root, propertyName, out JsonElement array) || array.ValueKind != JsonValueKind.Array) return;
        int index = 0;
        foreach (JsonElement item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object)
            {
                CheckObjectProperties(item, $"{pathPrefix}[{index}]", knownProperties, warnings);
            }
            index++;
        }
    }

    private static void CheckObjectProperties(JsonElement element, string basePath, string[] knownProperties, List<ConfigWarning> warnings)
    {
        var known = new HashSet<string>(knownProperties, StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (known.Contains(property.Name)) continue;
            string path = string.IsNullOrEmpty(basePath) ? property.Name : basePath + "." + property.Name;
            string? suggestion = SuggestPropertyName(property.Name, knownProperties);
            string message = $"Unknown property '{property.Name}'.";
            if (suggestion != null)
            {
                message += $" Did you mean '{suggestion}'?";
            }
            warnings.Add(new ConfigWarning { Path = path, Message = message });
        }
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty(name, out value)) return true;
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }

    internal static string? SuggestPropertyName(string unknown, IReadOnlyList<string> known)
    {
        if (string.IsNullOrEmpty(unknown)) return null;
        string lowered = unknown.ToLowerInvariant();
        string? best = null;
        int bestDistance = int.MaxValue;
        foreach (string candidate in known)
        {
            int distance = EditDistance(lowered, candidate.ToLowerInvariant());
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }
        int threshold = unknown.Length <= 3 ? 1 : unknown.Length <= 6 ? 2 : 3;
        return best != null && bestDistance <= threshold ? best : null;
    }

    private static int EditDistance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) previous[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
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
