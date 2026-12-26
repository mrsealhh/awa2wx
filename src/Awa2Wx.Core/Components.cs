using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Awa2Wx.Core;

/// <summary>Naming helpers shared by component discovery, WXML emission and generated files.</summary>
public static class ComponentNaming
{
    /// <summary>
    /// Reserved WXML prop value prefix for live C# object references. The suffix is a dotted
    /// property path evaluated on the owner (parent page/component) C# instance at runtime.
    /// Only props declared with a source-class C# type resolve these tokens.
    /// </summary>
    public const string LiveTokenPrefix = "__awa2wx_live__:";

    private static readonly Regex LivePathRegex = new(@"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$", RegexOptions.Compiled);

    /// <summary>
    /// Extracts a simple owner-relative path from an AwAUI component attribute value:
    /// <c>Store</c>, <c>Store.Sub</c>, <c>@Store</c>, <c>@(Store.Sub)</c>. Returns false for
    /// any other expression so callers fall back to regular JSON/template lowering.
    /// </summary>
    public static bool TryExtractLivePath(string? raw, out string path)
    {
        path = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string value = raw.Trim();
        if (value.StartsWith("@(", StringComparison.Ordinal))
        {
            if (!value.EndsWith(")", StringComparison.Ordinal)) return false;
            value = value.Substring(2, value.Length - 3).Trim();
        }
        else if (value.StartsWith("@", StringComparison.Ordinal))
        {
            value = value[1..].Trim();
        }
        if (!LivePathRegex.IsMatch(value)) return false;
        path = value;
        return true;
    }

    public static bool IsLiveToken(string? value)
    {
        return value != null && value.StartsWith(LiveTokenPrefix, StringComparison.Ordinal);
    }

    public static string LowerFirst(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary>StatBadge -> stat-badge, FilterBar -> filter-bar, HTMLView -> html-view.</summary>
    public static string KebabCase(string tag)
    {
        if (string.IsNullOrEmpty(tag)) return tag;
        var sb = new StringBuilder(tag.Length + 4);
        for (int i = 0; i < tag.Length; i++)
        {
            char c = tag[i];
            if (char.IsUpper(c))
            {
                bool prevLowerOrDigit = i > 0 && (char.IsLower(tag[i - 1]) || char.IsDigit(tag[i - 1]));
                bool acronymBoundary = i > 0 && i + 1 < tag.Length && char.IsUpper(tag[i - 1]) && char.IsLower(tag[i + 1]);
                if (sb.Length > 0 && (prevLowerOrDigit || acronymBoundary)) sb.Append('-');
                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c == '_' ? '-' : c);
            }
        }
        return sb.ToString();
    }
}

public sealed class ComponentPropBinding
{
    public ComponentPropBinding(string name, string type, bool isLive = false)
    {
        Name = name;
        Type = type;
        IsLive = isLive;
    }

    /// <summary>C# property/field name (JS-escaped identifier).</summary>
    public string Name { get; }
    /// <summary>C# simple type name (e.g. string, int, bool, double, List).</summary>
    public string Type { get; }
    /// <summary>True when the C# type is a source class: WXML bindings may pass a live owner object reference.</summary>
    public bool IsLive { get; }
    public string WxmlName => ComponentNaming.LowerFirst(Name);
}

/// <summary>Light-DOM slot capabilities discovered in a component's markup.</summary>
public sealed class ComponentSlotInfo
{
    public static readonly ComponentSlotInfo None = new(false, Array.Empty<string>());

    public ComponentSlotInfo(bool hasDefaultSlot, IEnumerable<string> namedSlots)
    {
        HasDefaultSlot = hasDefaultSlot;
        NamedSlots = new HashSet<string>(namedSlots, StringComparer.Ordinal);
    }

    public bool HasDefaultSlot { get; }
    public HashSet<string> NamedSlots { get; }

    public bool HasAnySlot => HasDefaultSlot || NamedSlots.Count > 0;

    /// <summary>Scans a component markup AST for <c>&lt;slot&gt;</c> / <c>&lt;slot name="x"&gt;</c> elements.</summary>
    public static ComponentSlotInfo Analyze(IEnumerable<MarkupNode> nodes)
    {
        bool hasDefault = false;
        var named = new HashSet<string>(StringComparer.Ordinal);
        void Walk(IEnumerable<MarkupNode> list)
        {
            foreach (MarkupNode node in list)
            {
                switch (node)
                {
                    case MarkupElement element:
                        if (element.Tag == "slot")
                        {
                            string? name = element.Attrs.FirstOrDefault(a => a.Name == "name")?.Value?.Trim();
                            if (!string.IsNullOrEmpty(name)) named.Add(name!);
                            else hasDefault = true;
                        }
                        Walk(element.Children);
                        break;
                    case MarkupIf ifNode:
                        foreach (MarkupBranch branch in ifNode.Branches) Walk(branch.Children);
                        break;
                    case MarkupForEach forEach:
                        Walk(forEach.Children);
                        break;
                    case MarkupFor forNode:
                        Walk(forNode.Children);
                        break;
                    case MarkupWhile whileNode:
                        Walk(whileNode.Children);
                        break;
                    case MarkupSwitch switchNode:
                        foreach (MarkupSwitchSection section in switchNode.Sections) Walk(section.Children);
                        break;
                }
            }
        }
        Walk(nodes);
        return new ComponentSlotInfo(hasDefault, named);
    }
}

/// <summary>Compile-time description of a custom component tag used by WxmlEmitter.</summary>
public sealed class ComponentBinding
{
    public ComponentBinding(string tag, string kebabTag, string componentFullName, IEnumerable<ComponentPropBinding> props)
        : this(tag, kebabTag, componentFullName, props, ComponentSlotInfo.None)
    {
    }

    public ComponentBinding(string tag, string kebabTag, string componentFullName, IEnumerable<ComponentPropBinding> props, ComponentSlotInfo slots)
    {
        Tag = tag;
        KebabTag = kebabTag;
        ComponentFullName = componentFullName;
        Props = props.ToList();
        Slots = slots ?? ComponentSlotInfo.None;
    }

    public string Tag { get; }
    public string KebabTag { get; }
    public string ComponentFullName { get; }
    public List<ComponentPropBinding> Props { get; }
    public ComponentSlotInfo Slots { get; }

    public ComponentPropBinding? FindProp(string attrName)
    {
        return Props.FirstOrDefault(p => string.Equals(p.Name, attrName, StringComparison.OrdinalIgnoreCase));
    }
}
