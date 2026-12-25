using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Awa2Wx.Core;

/// <summary>Naming helpers shared by component discovery, WXML emission and generated files.</summary>
public static class ComponentNaming
{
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
    public ComponentPropBinding(string name, string type)
    {
        Name = name;
        Type = type;
    }

    /// <summary>C# property/field name (JS-escaped identifier).</summary>
    public string Name { get; }
    /// <summary>C# simple type name (e.g. string, int, bool, double, List).</summary>
    public string Type { get; }
    public string WxmlName => ComponentNaming.LowerFirst(Name);
}

/// <summary>Compile-time description of a custom component tag used by WxmlEmitter.</summary>
public sealed class ComponentBinding
{
    public ComponentBinding(string tag, string kebabTag, string componentFullName, IEnumerable<ComponentPropBinding> props)
    {
        Tag = tag;
        KebabTag = kebabTag;
        ComponentFullName = componentFullName;
        Props = props.ToList();
    }

    public string Tag { get; }
    public string KebabTag { get; }
    public string ComponentFullName { get; }
    public List<ComponentPropBinding> Props { get; }

    public ComponentPropBinding? FindProp(string attrName)
    {
        return Props.FirstOrDefault(p => string.Equals(p.Name, attrName, StringComparison.OrdinalIgnoreCase));
    }
}
