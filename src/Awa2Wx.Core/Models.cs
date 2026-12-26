using System;
using System.Collections.Generic;

namespace Awa2Wx.Core;

public abstract record MarkupNode;

public sealed record MarkupElement(
    string Tag,
    List<MarkupAttr> Attrs,
    List<MarkupNode> Children,
    int Line) : MarkupNode;

public sealed record MarkupAttr(string Name, string Value, bool HasValue);

public sealed record MarkupText(string Raw, int Line) : MarkupNode;

public sealed record MarkupIf(List<MarkupBranch> Branches, int Line) : MarkupNode;

public sealed record MarkupBranch(string? Condition, List<MarkupNode> Children, int Line);

public sealed record MarkupForEach(string VarName, string CollectionExpr, List<MarkupNode> Children, int Line) : MarkupNode;

/// <summary>A C# <c>@for (init; condition; incrementor) { ... }</c> markup loop.</summary>
public sealed record MarkupFor(string VarName, string Declaration, string Condition, string Incrementor, List<MarkupNode> Children, int Line) : MarkupNode;

/// <summary>A C# <c>@while (condition) { ... }</c> markup loop.</summary>
public sealed record MarkupWhile(string Condition, List<MarkupNode> Children, int Line) : MarkupNode;

/// <summary>A C# <c>@switch (expr) { case ...: ... default: ... }</c> markup branch.</summary>
public sealed record MarkupSwitch(string Expression, List<MarkupSwitchSection> Sections, int Line) : MarkupNode;

/// <summary>One <c>case label:</c> or <c>default:</c> section inside <see cref="MarkupSwitch"/>.</summary>
public sealed record MarkupSwitchSection(string? Label, bool IsDefault, List<MarkupNode> Children, int Line);

/// <summary>An inline <c>@{ ... }</c> C# statement block in markup; no visual output.</summary>
public sealed record MarkupStatementBlock(string Code, int Line) : MarkupNode;

/// <summary>A captured <c>@code { ... }</c> block from an <c>.awaui</c> file, with its original source position.</summary>
public sealed record AwauiCodeBlock(string Code, int StartLine, int StartColumn, int SourceOffset, int Length);

/// <summary>Parsed AwAUI document: prolog directives, markup AST and captured C# code blocks.</summary>
public sealed record AwauiDocument(
    string? Namespace,
    List<string> Usings,
    List<MarkupNode> Nodes,
    List<AwauiCodeBlock> CodeBlocks);

public sealed class CompileException : Exception
{
    public CompileException(string message) : base(message)
    {
    }
}

public sealed class Diagnostic
{
    public Diagnostic(string severity, string code, string message)
    {
        Severity = severity;
        Code = code;
        Message = message;
    }

    public string Severity { get; }
    public string Code { get; }
    public string Message { get; }

    public override string ToString() => $"[{Severity}] {Code}: {Message}";
}

public sealed class CompileStats
{
    public int Elements { get; set; }
    public int TextNodes { get; set; }
    public int IfBlocks { get; set; }
    public int ForEachBlocks { get; set; }
    public int Events { get; set; }
    public int AppIcons { get; set; }
    public int Charts { get; set; }
    public int Components { get; set; }
    public HashSet<string> UsedComponents { get; } = new(StringComparer.Ordinal);
    public int DroppedA11yAttrs { get; set; }
    public int TemplateExpressions { get; set; }
    public int TemplateLoops { get; set; }
    public int TemplateEvents { get; set; }
    public int Slots { get; set; }
    public HashSet<string> NamedSlots { get; } = new(StringComparer.Ordinal);
    public HashSet<string> UsedClasses { get; } = new(StringComparer.Ordinal);
    public HashSet<string> EventHandlers { get; } = new(StringComparer.Ordinal);
}
