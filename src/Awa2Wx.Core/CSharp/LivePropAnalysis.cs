using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Awa2Wx.Core.CSharp;

/// <summary>
/// Compile-time helper for live object component props. A live prop is a public settable
/// instance property/field whose C# type is a class declared in the compiled user sources
/// (for example <c>public LensStore Store { get; set; }</c>). Template lowering and WXML
/// emission use this to keep simple owner-path bindings (e.g. <c>Store="Store"</c>) as a
/// live token instead of serializing the object into WXML data.
/// </summary>
internal static class LivePropAnalysis
{
    public static Dictionary<string, HashSet<string>> Analyze(
        IReadOnlyList<CSharpSourceFile> sources,
        IEnumerable<KeyValuePair<string, string>> componentTypes)
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var targets = componentTypes.ToList();
        if (targets.Count == 0 || sources.Count == 0) return result;

        CSharpParseOptions parseOptions = CSharpTranspiler.ParseOptions;
        var trees = new List<SyntaxTree>();
        foreach (CSharpSourceFile source in sources)
        {
            trees.Add(CSharpSyntaxTree.ParseText(source.Text, parseOptions, source.Path, Encoding.UTF8));
        }
        SyntaxTree preludeTree = CSharpSyntaxTree.ParseText(CSharpTranspiler.PreludeText, parseOptions, "__awa2wx_prelude__.cs", Encoding.UTF8);
        trees.Add(preludeTree);
        CSharpCompilation compilation = CSharpTranspiler.CreateCompilation("Awa2WxLivePropProbe", trees);

        bool IsUserSourceClass(ITypeSymbol type)
        {
            if (type is not INamedTypeSymbol named) return false;
            if (named.TypeKind != TypeKind.Class) return false;
            return named.Locations.Any(l => l.IsInSource && l.SourceTree != null && l.SourceTree != preludeTree);
        }

        foreach ((string tag, string fullName) in targets)
        {
            INamedTypeSymbol? type = compilation.GetTypeByMetadataName(fullName.Replace('+', '.'));
            if (type == null) continue;
            var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (INamedTypeSymbol? current = type; current != null; current = current.BaseType)
            {
                foreach (ISymbol member in current.GetMembers())
                {
                    if (member is IPropertySymbol property
                        && property.DeclaredAccessibility == Accessibility.Public
                        && !property.IsStatic && !property.IsIndexer && !property.IsImplicitlyDeclared
                        && property.SetMethod != null
                        && property.SetMethod.DeclaredAccessibility == Accessibility.Public
                        && !property.SetMethod.IsInitOnly
                        && IsUserSourceClass(property.Type))
                    {
                        live.Add(property.Name);
                    }
                    else if (member is IFieldSymbol field
                        && field.DeclaredAccessibility == Accessibility.Public
                        && !field.IsStatic && !field.IsConst && !field.IsReadOnly
                        && !field.IsImplicitlyDeclared
                        && IsUserSourceClass(field.Type))
                    {
                        live.Add(field.Name);
                    }
                }
            }
            if (live.Count > 0) result[tag] = live;
        }
        return result;
    }
}
