using System;
using System.Collections.Generic;

namespace Awa2Wx.Core.CSharp;

public sealed class CSharpSourceFile
{
    public CSharpSourceFile(string path, string text)
    {
        Path = path;
        Text = text;
    }

    public string Path { get; }
    public string Text { get; }
}

public sealed class CSharpTranspileOptions
{
    /// <summary>Relative require path from the compiled module to csharp-runtime.js (e.g. "../runtime/awa2wx-runtime.js").</summary>
    public string RuntimeRequire { get; set; } = "../runtime/awa2wx-runtime.js";
    /// <summary>Resolved platform capability profile used for compile-time capability gating and diagnostics.</summary>
    public CapabilityProfile? CapabilityProfile { get; set; }
}

public sealed class CSharpMethodMetadata
{
    public CSharpMethodMetadata(string name, List<string> parameterTypes)
    {
        Name = name;
        ParameterTypes = parameterTypes;
    }

    public string Name { get; }
    public List<string> ParameterTypes { get; }
}

public sealed class CSharpPropertyMetadata
{
    public CSharpPropertyMetadata(string name, string type, bool isLive = false)
    {
        Name = name;
        Type = type;
        IsLive = isLive;
    }

    public string Name { get; }
    public string Type { get; }
    /// <summary>True for source-class properties/fields (candidate live object props for custom components).</summary>
    public bool IsLive { get; }
}

public sealed class CSharpTypeMetadata
{
    public string FullName { get; init; } = string.Empty;
    public string JsName { get; init; } = string.Empty;
    public string Kind { get; init; } = string.Empty;
    public bool IsStatic { get; init; }
    public List<string> ViewMembers { get; init; } = new();
    /// <summary>Public settable instance properties/fields (candidate custom component props).</summary>
    public List<CSharpPropertyMetadata> Props { get; init; } = new();
    public List<CSharpMethodMetadata> Methods { get; init; } = new();
    /// <summary>Generated template event wrappers (public <c>__evt_*</c> methods) exposed to WXML bindings.</summary>
    public List<CSharpMethodMetadata> Bindings { get; init; } = new();
    public bool HasParameterlessConstructor { get; init; }
}

public sealed class CSharpCompileResult
{
    public string JsModule { get; init; } = string.Empty;
    public List<CSharpTypeMetadata> Types { get; init; } = new();
    public HashSet<string> TypeNames { get; init; } = new(StringComparer.Ordinal);
    public string Code { get; init; } = string.Empty;
    /// <summary>Compile-time capability queries and mapped platform API usages collected while emitting JS.</summary>
    public List<CapabilityUsage> CapabilityUsages { get; init; } = new();

    public CSharpTypeMetadata? FindType(string fullOrSimpleName)
    {
        foreach (CSharpTypeMetadata type in Types)
        {
            if (type.FullName == fullOrSimpleName || type.JsName == fullOrSimpleName) return type;
        }
        return null;
    }
}
