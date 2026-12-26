using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Awa2Wx.Core.CSharp;

/// <summary>
/// Experimental restricted C# -> JavaScript transpiler (v0.3).
/// Compiles plain C# classes / records / structs / enums / static classes into a CommonJS module
/// that runs on the Awa2Wx csharp-runtime.js helper library. Unsupported C# constructs fail loudly.
/// </summary>
public static class CSharpTranspiler
{
    private const string PreludePath = "__awa2wx_prelude__.cs";
    private static readonly Lazy<IReadOnlyList<MetadataReference>> References = new(LoadReferences, isThreadSafe: true);
    private const string PreludeSource = """
        namespace Awa2Wx
        {
            public static class Wx
            {
                public static System.Threading.Tasks.Task ShowToast(string title) { return null; }
                public static System.Threading.Tasks.Task ShowLoading(string title) { return null; }
                public static System.Threading.Tasks.Task HideLoading() { return null; }
                public static System.Threading.Tasks.Task SetStorage(string key, string value) { return null; }
                public static System.Threading.Tasks.Task<string> GetStorage(string key) { return null; }
                public static System.Threading.Tasks.Task RemoveStorage(string key) { return null; }
                public static System.Threading.Tasks.Task SetClipboard(string text) { return null; }
                public static System.Threading.Tasks.Task<string> GetClipboard() { return null; }
                public static System.Threading.Tasks.Task VibrateShort() { return null; }
                public static System.Threading.Tasks.Task<bool> ShowModal(string title, string content) { return null; }
                public static System.Threading.Tasks.Task<string> Request(string url) { return null; }
                public static System.Threading.Tasks.Task<string> Request(string url, string method, string body) { return null; }
                public static System.Threading.Tasks.Task<string> ExportCardPng(string title, string subtitle, string body, string fileName, bool saveToAlbum) { return null; }
                public static System.Threading.Tasks.Task<string> ChooseTextFile(string extensionsCsv) { return null; }
                public static System.Threading.Tasks.Task<bool> RequestSubscribeMessage(string templateId) { return null; }
                public static System.Threading.Tasks.Task NotifyForeground(string title, string content) { return null; }
            }

            /// <summary>Compile-time capability queries: Supports(...) is folded to a boolean by awa2wx.</summary>
            public static class Capabilities
            {
                public static bool Supports(string capability) { return false; }
            }

            /// <summary>Host capabilities that are not available on WeChat unless the target profile provides them.</summary>
            public static class Platform
            {
                public static System.Threading.Tasks.Task NotifyBackground(string title, string content) { return null; }
                public static void SetFloatingPet(bool enabled) { }
                public static void SetTray(bool enabled) { }
            }
        }
        """;

    internal static CSharpParseOptions ParseOptions => new(LanguageVersion.Preview, DocumentationMode.None, SourceCodeKind.Regular);

    internal static string PreludeText => PreludeSource + "\n" + AwauiPrelude.Source;

    internal static IReadOnlyList<MetadataReference> MetadataReferences => References.Value;

    internal static CSharpCompilation CreateCompilation(string assemblyName, IEnumerable<SyntaxTree> trees)
    {
        return CSharpCompilation.Create(
            assemblyName,
            trees,
            References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false, nullableContextOptions: NullableContextOptions.Disable));
    }

    public static CSharpCompileResult Compile(string source, CSharpTranspileOptions? options = null)
    {
        return Compile(new[] { new CSharpSourceFile("Input.cs", source) }, options);
    }

    public static CSharpCompileResult Compile(IReadOnlyList<CSharpSourceFile> sources, CSharpTranspileOptions? options = null)
    {
        if (sources.Count == 0) throw new CompileException("No C# source files were provided.");
        options ??= new CSharpTranspileOptions();
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.None, SourceCodeKind.Regular);
        var trees = new List<SyntaxTree>();
        foreach (CSharpSourceFile source in sources)
        {
            SyntaxTree tree = CSharpSyntaxTree.ParseText(source.Text, parseOptions, source.Path, Encoding.UTF8);
            var syntaxErrors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            if (syntaxErrors.Count > 0)
            {
                throw new CompileException("C# syntax error: " + FormatDiagnostic(syntaxErrors[0]));
            }
            trees.Add(tree);
        }

        SyntaxTree preludeTree = CSharpSyntaxTree.ParseText(PreludeSource + "\n" + AwauiPrelude.Source, parseOptions, PreludePath, Encoding.UTF8);
        var compilationTrees = new List<SyntaxTree>(trees) { preludeTree };
        CSharpCompilation compilation = CSharpCompilation.Create(
            "Awa2WxUserCode",
            compilationTrees,
            References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false, nullableContextOptions: NullableContextOptions.Disable));

        var semanticErrors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        if (semanticErrors.Count > 0)
        {
            string details = string.Join("; ", semanticErrors.Take(5).Select(FormatDiagnostic));
            throw new CompileException("C# compile error: " + details);
        }

        var ctx = new TranspileContext(compilation, trees);
        foreach (SyntaxTree tree in trees)
        {
            SemanticModel model = compilation.GetSemanticModel(tree);
            ctx.Models[tree] = model;
            SyntaxNode root = tree.GetRoot();
            if (root.DescendantNodes().OfType<GlobalStatementSyntax>().Any())
            {
                throw new CompileException($"Top-level statements are not supported in '{tree.FilePath}'. Put logic in classes/methods.");
            }
            foreach (MemberDeclarationSyntax member in root.ChildNodes().OfType<MemberDeclarationSyntax>())
            {
                CollectTypes(member, ctx);
            }
        }
        if (ctx.SourceTypes.Count == 0)
        {
            throw new CompileException("No classes, records, structs or enums were found in the C# sources.");
        }

        // JS name allocation + conflict detection.
        foreach (INamedTypeSymbol type in ctx.SourceTypes)
        {
            string jsBase = type.Name;
            if (type.ContainingType != null)
            {
                var parts = new List<string>();
                for (INamedTypeSymbol? t = type; t != null; t = t.ContainingType) parts.Insert(0, t.Name);
                jsBase = string.Join("_", parts);
            }
            string jsName = JsNames.Identifier(jsBase);
            if (ctx.JsNamesBySimple.TryGetValue(jsName, out INamedTypeSymbol? existing) && !SymbolEqualityComparer.Default.Equals(existing, type))
            {
                throw new CompileException($"C# types '{existing.ToDisplayString()}' and '{type.ToDisplayString()}' share the JS name '{jsBase}'. Rename one of them (namespaces are flattened in JS).");
            }
            ctx.JsNamesBySimple[jsName] = type;
            ctx.TypeJsNames[type] = jsName;
            ctx.SourceTypesBySimpleName.TryAdd(type.Name, type);
            if (type.ContainingType != null) ctx.SourceTypesBySimpleName.TryAdd(jsBase, type);
        }

        ValidateBaseTypes(ctx);

        var metadata = new List<CSharpTypeMetadata>();
        foreach (INamedTypeSymbol type in ctx.SourceTypes)
        {
            metadata.Add(BuildMetadata(ctx, type));
        }
        var emitter = new CSharpEmitter(ctx, metadata);
        string code = emitter.EmitModule(options);

        return new CSharpCompileResult
        {
            JsModule = options.RuntimeRequire,
            Code = code,
            Types = metadata,
            TypeNames = new HashSet<string>(metadata.Select(m => m.FullName), StringComparer.Ordinal),
            CapabilityUsages = emitter.CapabilityUsages.ToList(),
        };
    }

    private static void CollectTypes(MemberDeclarationSyntax member, TranspileContext ctx)
    {
        if (member is BaseNamespaceDeclarationSyntax ns)
        {
            foreach (MemberDeclarationSyntax child in ns.Members) CollectTypes(child, ctx);
            return;
        }
        if (member is BaseTypeDeclarationSyntax typeDecl)
        {
            SemanticModel model = ctx.Models[typeDecl.SyntaxTree];
            if (model.GetDeclaredSymbol(typeDecl) is not INamedTypeSymbol symbol) return;
            AddTypeSymbol(symbol, ctx);
            return;
        }
        if (member is DelegateDeclarationSyntax)
        {
            // Delegates map to JS functions; no codegen needed at declaration time.
            return;
        }
        if (member is GlobalStatementSyntax)
        {
            throw new CompileException("Top-level statements are not supported.");
        }
    }

    private static void AddTypeSymbol(INamedTypeSymbol symbol, TranspileContext ctx)
    {
        if (symbol.TypeKind == TypeKind.Interface)
        {
            // Interfaces carry no runtime code in the current subset; ignore (including nested).
            return;
        }
        if (symbol.TypeKind is not (TypeKind.Class or TypeKind.Struct or TypeKind.Enum))
        {
            throw new CompileException($"Type kind '{symbol.TypeKind}' ('{symbol.Name}') is not supported yet.");
        }
        // Emit nested types before their containing type so static initializers can reference them.
        foreach (INamedTypeSymbol nested in symbol.GetTypeMembers())
        {
            AddTypeSymbol(nested, ctx);
        }
        if (!ctx.SourceTypes.Contains(symbol, SymbolEqualityComparer.Default)) ctx.SourceTypes.Add(symbol);
    }

    private static void ValidateBaseTypes(TranspileContext ctx)
    {
        foreach (INamedTypeSymbol type in ctx.SourceTypes)
        {
            if (type.TypeKind != TypeKind.Class) continue;
            INamedTypeSymbol? baseType = type.BaseType;
            if (baseType == null) continue;
            string full = baseType.ToDisplayString();
            if (baseType.SpecialType == SpecialType.System_Object || full == "System.ValueType") continue;
            // AwAUI compatibility base: semantics only, no JS extends (runtime maps lifecycle methods by name).
            if (full is "AwAUI.UI.Component" or "AwaUI.UI.Component") continue;
            // BCL exception subclassing: JS classes extend Error (constructor base(...) forwards the message).
            if (IsExceptionType(baseType)) continue;
            if (!ctx.SourceTypes.Contains(baseType, SymbolEqualityComparer.Default))
            {
                throw new CompileException($"Type '{type.ToDisplayString()}' inherits external base type '{full}', which is not supported yet. Only classes defined in the compiled sources (AwAUI.UI.Component in @code, or BCL exception types) can be inherited.");
            }
        }
    }

    private static bool IsExceptionType(ITypeSymbol? type)
    {
        for (ITypeSymbol? t = type; t != null; t = t.BaseType)
        {
            if (t.ToDisplayString() == "System.Exception") return true;
            if (t.SpecialType == SpecialType.System_Object) break;
        }
        return false;
    }

    private static CSharpTypeMetadata BuildMetadata(TranspileContext ctx, INamedTypeSymbol type)
    {
        string jsName = ctx.TypeJsNames[type];
        var viewMembers = new List<string>();
        var props = new List<CSharpPropertyMetadata>();
        var methods = new List<CSharpMethodMetadata>();
        var bindings = new List<CSharpMethodMetadata>();
        if (type.TypeKind != TypeKind.Enum)
        {
            CollectViewMembers(type, ctx, viewMembers);
            CollectProps(type, ctx, props);
            CollectMethodMetadata(type, ctx, methods, bindings);
        }
        bool hasParameterless = HasParameterlessConstructor(type, ctx);
        return new CSharpTypeMetadata
        {
            FullName = GetFullName(type),
            JsName = jsName,
            Kind = type.TypeKind == TypeKind.Enum ? "enum" : type.IsStatic ? "staticClass" : type.IsRecord ? "record" : type.TypeKind == TypeKind.Struct ? "struct" : "class",
            IsStatic = type.IsStatic,
            ViewMembers = viewMembers,
            Props = props,
            Methods = methods,
            Bindings = bindings,
            HasParameterlessConstructor = hasParameterless,
        };
    }

    private static void CollectProps(INamedTypeSymbol type, TranspileContext ctx, List<CSharpPropertyMetadata> into)
    {
        var chain = new List<INamedTypeSymbol>();
        for (INamedTypeSymbol? t = type; t != null; t = t.BaseType)
        {
            if (!ctx.SourceTypes.Contains(t, SymbolEqualityComparer.Default)) break;
            chain.Insert(0, t);
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (INamedTypeSymbol t in chain)
        {
            foreach (ISymbol member in t.GetMembers())
            {
                string? name = null;
                string? typeName = null;
                bool isLive = false;
                if (member is IFieldSymbol field
                    && field.DeclaredAccessibility == Accessibility.Public
                    && !field.IsStatic && !field.IsConst && !field.IsReadOnly && !field.IsImplicitlyDeclared)
                {
                    name = field.Name;
                    typeName = SimpleTypeName(field.Type);
                    isLive = ctx.IsSourceType(field.Type) && field.Type.TypeKind == TypeKind.Class;
                }
                else if (member is IPropertySymbol property
                    && property.DeclaredAccessibility == Accessibility.Public
                    && !property.IsStatic && !property.IsIndexer && !property.IsImplicitlyDeclared
                    && property.SetMethod != null
                    && property.SetMethod.DeclaredAccessibility == Accessibility.Public
                    && !property.SetMethod.IsInitOnly)
                {
                    name = property.Name;
                    typeName = SimpleTypeName(property.Type);
                    isLive = ctx.IsSourceType(property.Type) && property.Type.TypeKind == TypeKind.Class;
                }
                if (name == null || name.StartsWith("__", StringComparison.Ordinal)) continue;
                if (seen.Add(name))
                {
                    into.Add(new CSharpPropertyMetadata(JsNames.Identifier(name), typeName!, isLive));
                }
            }
        }
    }

    private static void CollectViewMembers(INamedTypeSymbol type, TranspileContext ctx, List<string> into)
    {
        var chain = new List<INamedTypeSymbol>();
        for (INamedTypeSymbol? t = type; t != null; t = t.BaseType)
        {
            if (!ctx.SourceTypes.Contains(t, SymbolEqualityComparer.Default)) break;
            chain.Insert(0, t);
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (INamedTypeSymbol t in chain)
        {
            foreach (ISymbol member in t.GetMembers())
            {
                string? name = null;
                if (member is IFieldSymbol field && field.DeclaredAccessibility == Accessibility.Public && !field.IsStatic && !field.IsConst && !field.IsImplicitlyDeclared)
                {
                    name = field.Name;
                }
                else if (member is IPropertySymbol property && property.DeclaredAccessibility == Accessibility.Public && !property.IsStatic && !property.IsIndexer && property.GetMethod != null)
                {
                    name = property.Name;
                }
                if (name != null && seen.Add(name))
                {
                    into.Add(JsNames.Identifier(name));
                }
            }
        }
    }

    private static void CollectMethodMetadata(INamedTypeSymbol type, TranspileContext ctx, List<CSharpMethodMetadata> into, List<CSharpMethodMetadata> bindings)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var overloads = new Dictionary<string, List<IMethodSymbol>>(StringComparer.Ordinal);
        var overriddenByDerived = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        for (INamedTypeSymbol? t = type; t != null; t = t.BaseType)
        {
            if (!ctx.SourceTypes.Contains(t, SymbolEqualityComparer.Default)) break;
            foreach (IMethodSymbol method in t.GetMembers().OfType<IMethodSymbol>())
            {
                if (method.MethodKind != MethodKind.Ordinary || method.IsGenericMethod || method.IsImplicitlyDeclared)
                {
                    continue;
                }
                if (method.Name.StartsWith("__evt_", StringComparison.Ordinal))
                {
                    // Generated C# template event wrappers are bound directly from WXML, not part of the public __methods surface.
                    if (!method.IsStatic && !method.Parameters.Any(p => p.RefKind != RefKind.None)
                        && bindings.All(b => b.Name != JsNames.Identifier(method.Name)))
                    {
                        bindings.Add(new CSharpMethodMetadata(
                            JsNames.Identifier(method.Name),
                            method.Parameters.Select(p => SimpleTypeName(p.Type)).ToList()));
                    }
                    continue;
                }
                if (method.Name is "ToString" or "Equals" or "GetHashCode" or "GetType" or "Finalize") continue;
                if (method.Name.StartsWith("__", StringComparison.Ordinal)) continue;
                if (method.Parameters.Any(p => p.RefKind != RefKind.None)) continue;
                if (overriddenByDerived.Contains(method)) continue;
                if (method.IsOverride)
                {
                    // An override replaces the base virtual method; it is not an overload.
                    for (IMethodSymbol? o = method.OverriddenMethod; o != null; o = o.OverriddenMethod)
                    {
                        overriddenByDerived.Add(o);
                    }
                }
                else
                {
                    if (!overloads.TryGetValue(method.Name, out List<IMethodSymbol>? list)) overloads[method.Name] = list = new();
                    list.Add(method);
                }
                // All instance methods (including private @code handlers and protected lifecycle hooks)
                // are addressable from WXML bindings / createPage wrappers; static methods are not page handlers.
                if (!method.IsStatic && seen.Add(method.Name))
                {
                    into.Add(new CSharpMethodMetadata(
                        JsNames.Identifier(method.Name),
                        method.Parameters.Select(p => SimpleTypeName(p.Type)).ToList()));
                }
            }
        }
        foreach (var pair in overloads)
        {
            if (pair.Value.Count <= 1) continue;
            if (pair.Value.Select(m => m.ContainingType).Distinct(SymbolEqualityComparer.Default).Count() > 1)
            {
                throw new CompileException($"Overloaded method '{type.Name}.{pair.Key}' across inheritance is not supported yet; keep overloads in a single type (or use override).");
            }
            List<(int Min, int Max)> ranges = pair.Value.Select(EffectiveArity).OrderBy(r => r.Min).ThenBy(r => r.Max).ToList();
            for (int i = 1; i < ranges.Count; i++)
            {
                if (ranges[i].Min <= ranges[i - 1].Max)
                {
                    throw new CompileException($"Overloaded method '{type.Name}.{pair.Key}' has overlapping arity/default/params arguments, which is not supported yet (JS dispatch supports distinct argument counts only). Rename the overloads or remove overlapping optional parameters.");
                }
            }
        }
    }

    private static (int Min, int Max) EffectiveArity(IMethodSymbol method)
    {
        int min = 0;
        bool hasParams = false;
        foreach (IParameterSymbol p in method.Parameters)
        {
            if (p.IsParams) hasParams = true;
            else if (!p.IsOptional) min++;
        }
        return (min, hasParams ? int.MaxValue : method.Parameters.Length);
    }

    private static bool HasParameterlessConstructor(INamedTypeSymbol type, TranspileContext ctx)
    {
        if (type.IsStatic || type.TypeKind == TypeKind.Enum) return false;
        var explicitCtors = type.InstanceConstructors.Where(c => !c.IsImplicitlyDeclared).ToList();
        if (explicitCtors.Count > 0) return explicitCtors.Any(c => c.Parameters.Length == 0);
        // Record / class with primary-constructor parameters has an implicit constructor with those parameters only.
        foreach (SyntaxNode syntax in type.DeclaringSyntaxReferences.Select(r => r.GetSyntax()))
        {
            if (syntax is TypeDeclarationSyntax typeDecl && typeDecl.ParameterList != null)
            {
                return typeDecl.ParameterList.Parameters.Count == 0;
            }
        }
        // Struct always has an implicit parameterless constructor in C#.
        return true;
    }

    public static string GetFullName(INamedTypeSymbol type)
    {
        return type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
    }

    public static string SimpleTypeName(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol named && named.OriginalDefinition.SpecialType != SpecialType.None)
        {
            type = named.OriginalDefinition;
        }
        switch (type.SpecialType)
        {
            case SpecialType.System_String: return "string";
            case SpecialType.System_Boolean: return "bool";
            case SpecialType.System_Int32: return "int";
            case SpecialType.System_Int64: return "long";
            case SpecialType.System_Int16: return "short";
            case SpecialType.System_Byte: return "byte";
            case SpecialType.System_Double: return "double";
            case SpecialType.System_Single: return "float";
            case SpecialType.System_Decimal: return "decimal";
            case SpecialType.System_Object: return "object";
            case SpecialType.System_Char: return "char";
        }
        if (type is IArrayTypeSymbol) return "array";
        return type.Name;
    }

    internal static string FormatDiagnostic(Microsoft.CodeAnalysis.Diagnostic diagnostic)
    {
        FileLinePositionSpan span = diagnostic.Location.GetMappedLineSpan();
        bool hidden = !span.IsValid || span.StartLinePosition.Line < 0 || span.StartLinePosition.Line >= 0xFEEFEE;
        if (hidden)
        {
            FileLinePositionSpan raw = diagnostic.Location.GetLineSpan();
            return $"{raw.Path}({raw.StartLinePosition.Line + 1},{raw.StartLinePosition.Character + 1}): {diagnostic.GetMessage()} [{diagnostic.Id}]";
        }
        return $"{span.Path}({span.StartLinePosition.Line + 1},{span.StartLinePosition.Character + 1}): {diagnostic.GetMessage()} [{diagnostic.Id}]";
    }

    private static int GetLine(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

    private static IReadOnlyList<MetadataReference> LoadReferences()
    {
        var list = new List<MetadataReference>();
        string? tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (!string.IsNullOrEmpty(tpa))
        {
            foreach (string path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    if (File.Exists(path)) list.Add(MetadataReference.CreateFromFile(path));
                }
                catch (IOException)
                {
                    // ignore optional/unreadable framework assemblies
                }
            }
        }
        return list;
    }
}

internal sealed class TranspileContext
{
    public TranspileContext(CSharpCompilation compilation, List<SyntaxTree> trees)
    {
        Compilation = compilation;
        Trees = trees;
    }

    public CSharpCompilation Compilation { get; }
    public List<SyntaxTree> Trees { get; }
    public Dictionary<SyntaxTree, SemanticModel> Models { get; } = new();
    public List<INamedTypeSymbol> SourceTypes { get; } = new();
    public Dictionary<INamedTypeSymbol, string> TypeJsNames { get; } = new(SymbolEqualityComparer.Default);
    public Dictionary<string, INamedTypeSymbol> JsNamesBySimple { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, INamedTypeSymbol> SourceTypesBySimpleName { get; } = new(StringComparer.Ordinal);

    public SemanticModel Model(SyntaxNode node) => Models[node.SyntaxTree];

    public bool IsSourceType(ITypeSymbol? type)
    {
        return type is INamedTypeSymbol named && SourceTypes.Contains(named, SymbolEqualityComparer.Default);
    }

    public string JsName(INamedTypeSymbol type)
    {
        if (TypeJsNames.TryGetValue(type, out string? name)) return name;
        return JsNames.Identifier(type.Name);
    }
}

internal static class JsNames
{
    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    {
        "break", "case", "catch", "class", "const", "continue", "debugger", "default", "delete", "do", "else", "enum",
        "export", "extends", "false", "finally", "for", "function", "if", "import", "in", "instanceof", "let", "new",
        "null", "return", "super", "switch", "this", "throw", "true", "try", "typeof", "var", "void", "while", "with",
        "yield", "await", "implements", "interface", "package", "private", "protected", "public", "static",
    };

    public static string Identifier(string name)
    {
        string clean = name.StartsWith("@", StringComparison.Ordinal) ? name[1..] : name;
        clean = clean.Replace('.', '_');
        if (Reserved.Contains(clean)) return "$" + clean;
        return clean;
    }

    private static readonly JsonSerializerOptions StringJson = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string String(string value) => JsonSerializer.Serialize(value, StringJson);
}
