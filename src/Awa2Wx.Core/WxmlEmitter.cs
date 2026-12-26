using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Awa2Wx.Core;

/// <summary>Emits WeChat WXML from the parsed AwAUI markup AST.</summary>
public sealed class WxmlEmitter
{
    /// <summary>Runtime dispatch method emitted for <c>@ondblclick</c> (double-tap detector).</summary>
    public const string DoubleClickHandler = "__awa2wx_dblclick";

    private static readonly Dictionary<string, string> TagMap = new(StringComparer.Ordinal)
    {
        ["div"] = "view",
        ["span"] = "text",
        ["text"] = "text",
        ["input"] = "input",
        ["scroll-view"] = "scroll-view",
        ["image"] = "image",
        ["button"] = "button",
        ["textarea"] = "textarea",
        ["label"] = "label",
        ["swiper"] = "swiper",
        ["swiper-item"] = "swiper-item",
        ["picker"] = "picker",
    };

    private static readonly Dictionary<string, string> EventMap = new(StringComparer.Ordinal)
    {
        ["click"] = "tap",
        ["input"] = "input",
        ["change"] = "change",
        ["confirm"] = "confirm",
        ["blur"] = "blur",
        ["focus"] = "focus",
        ["longpress"] = "longpress",
        ["longtap"] = "longtap",
        ["linechange"] = "linechange",
        ["keyboardheightchange"] = "keyboardheightchange",
        ["animationfinish"] = "animationfinish",
        ["transition"] = "transition",
        ["cancel"] = "cancel",
        ["columnchange"] = "columnchange",
    };

    private static readonly HashSet<string> DroppedAttrs = new(StringComparer.Ordinal)
    {
        "role", "tabindex", "aria-label", "title", "alt", "loading", "decoding",
    };

    private static readonly HashSet<string> PassthroughAttrs = new(StringComparer.Ordinal)
    {
        "id", "placeholder", "value", "type", "maxlength", "disabled", "name", "password",
        "placeholder-class", "placeholder-style", "confirm-type", "scroll-x", "scroll-y",
        "enhanced", "show-scrollbar", "src", "mode", "slot",
    };

    // Keep the native component-specific attributes scoped to their own tags.
    private static bool IsNativeContainerAttribute(string tag, string attribute) => tag switch
    {
        "textarea" => attribute is "auto-height" or "focus" or "fixed" or "cursor-spacing" or "cursor"
            or "show-confirm-bar" or "selection-start" or "selection-end" or "adjust-position",
        "label" => attribute is "for",
        "swiper" => attribute is "indicator-dots" or "indicator-color" or "indicator-active-color"
            or "autoplay" or "current" or "current-item-id" or "interval" or "duration" or "circular"
            or "vertical" or "previous-margin" or "next-margin" or "display-multiple-items",
        "swiper-item" => attribute is "item-id",
        "picker" => attribute is "range" or "range-key" or "start" or "end" or "fields" or "custom-item",
        _ => false,
    };

    private static readonly HashSet<string> NumericPropTypes = new(StringComparer.Ordinal)
    {
        "int", "long", "short", "byte", "double", "float", "decimal",
    };

    private readonly CompileStats _stats;
    private readonly StringBuilder _sb = new();
    private readonly List<string> _warnings;
    private readonly IReadOnlyDictionary<string, ComponentBinding>? _components;
    private readonly bool _isComponentMarkup;
    private int _dblclickSeq;

    public WxmlEmitter(CompileStats stats, List<string> warnings)
        : this(stats, warnings, null, false)
    {
    }

    public WxmlEmitter(CompileStats stats, List<string> warnings, IReadOnlyDictionary<string, ComponentBinding>? components, bool isComponentMarkup = false)
    {
        _stats = stats;
        _warnings = warnings;
        _components = components;
        _isComponentMarkup = isComponentMarkup;
    }

    public static bool IsBuiltinTag(string tag)
    {
        return TagMap.ContainsKey(tag) || tag is "AppIcon" or "Chart" or "PieChart" or "LineChart" or "BarChart";
    }

    public static bool IsAwauiChartTag(string tag) => tag is "PieChart" or "LineChart" or "BarChart";

    public static string? UnsupportedAwauiChartHint(string tag)
    {
        return tag switch
        {
            "DonutChart" => "Use <PieChart InnerRadiusRatio=\"0.56\" ... /> for a donut chart.",
            "CandlestickChart" or "ScatterChart" or "StreamingLineChart" or "RadarChart" or "AreaChart" =>
                "Only <Chart>, <PieChart>, <LineChart> and <BarChart> are supported by the Canvas 2D backend.",
            _ => null,
        };
    }

    public string Emit(List<MarkupNode> nodes)
    {
        EmitNodes(nodes, 0);
        return _sb.ToString().TrimEnd() + "\n";
    }

    private void EmitNodes(List<MarkupNode> nodes, int indent)
    {
        foreach (MarkupNode node in nodes)
        {
            switch (node)
            {
                case MarkupText text:
                    EmitText(text, indent);
                    break;
                case MarkupElement element:
                    EmitElement(element, indent);
                    break;
                case MarkupIf ifNode:
                    EmitIf(ifNode, indent);
                    break;
                case MarkupForEach forEach:
                    EmitForEach(forEach, indent);
                    break;
                case MarkupFor forNode:
                    throw new CompileException($"@for is only supported in C# template mode (@code or csharpTemplates) at line {forNode.Line}. Use @foreach in JS-subset pages.");
                case MarkupWhile whileNode:
                    throw new CompileException($"@while is only supported in C# template mode (@code or csharpTemplates) at line {whileNode.Line}. Use @foreach in JS-subset pages.");
                case MarkupSwitch switchNode:
                    throw new CompileException($"@switch is only supported in C# template mode (@code or csharpTemplates) at line {switchNode.Line}. Use @if in JS-subset pages.");
                case MarkupStatementBlock:
                    break;
                default:
                    throw new CompileException($"Unsupported node type {node.GetType().Name}.");
            }
        }
    }

    private void EmitText(MarkupText text, int indent)
    {
        string raw = Regex.Replace(text.Raw, @"\s+", " ").Trim();
        if (raw.Length == 0) return;
        string converted = ConvertInterpolations(raw, text.Line, isAttribute: false);
        _sb.Append(' ', indent * 2).Append(converted).Append('\n');
        _stats.TextNodes++;
    }

    private void EmitElement(MarkupElement element, int indent)
    {
        _stats.Elements++;
        if (element.Tag == "slot")
        {
            EmitSlot(element, indent);
            return;
        }
        if (element.Tag == "AppIcon")
        {
            EmitAppIcon(element, indent);
            return;
        }
        if (element.Tag == "Chart")
        {
            EmitChart(element, indent);
            return;
        }
        if (IsAwauiChartTag(element.Tag))
        {
            EmitAwauiChart(element, indent);
            return;
        }
        if (_components != null && _components.TryGetValue(element.Tag, out ComponentBinding? componentBinding))
        {
            EmitComponent(element, componentBinding, indent);
            return;
        }
        if (!TagMap.TryGetValue(element.Tag, out string? wxmlTag))
        {
            string? chartHint = UnsupportedAwauiChartHint(element.Tag);
            if (chartHint != null || element.Tag.EndsWith("Chart", StringComparison.Ordinal))
            {
                throw new CompileException($"Unsupported AwAUI chart tag <{element.Tag}> at line {element.Line}. Supported chart tags: Chart, PieChart, LineChart, BarChart.{(chartHint != null ? " " + chartHint : string.Empty)}");
            }
            throw new CompileException($"Unsupported element <{element.Tag}> at line {element.Line}. Supported tags: {string.Join(", ", TagMap.Keys)}.");
        }
        // WXML <text> is a leaf text container: only text/{{}} is allowed inside it.
        // AwAUI's <span> is a generic inline box, so lower spans with element children
        // (icon + label chips, dots, bars...) to <view>, which supports flex/width/height.
        if (element.Tag == "span")
        {
            bool hasElementChild = element.Children.Count == 0 || element.Children.Exists(c => c is not MarkupText);
            wxmlTag = hasElementChild ? "view" : "text";
        }

        var attrs = new List<string>();
        var eventAttrs = new List<string>();
        foreach (MarkupAttr attr in element.Attrs)
        {
            if (attr.Name == "@key")
            {
                continue;
            }
            if (attr.Name.StartsWith("@on", StringComparison.Ordinal))
            {
                EmitEvent(attr, element, eventAttrs);
                continue;
            }
            if (attr.Name.StartsWith("@", StringComparison.Ordinal))
            {
                throw new CompileException($"Unsupported directive attribute '{attr.Name}' on <{element.Tag}> at line {element.Line}.");
            }
            if (attr.Name == "class")
            {
                CollectClasses(attr.Value);
                attrs.Add($"class=\"{ConvertInterpolations(attr.Value, element.Line, isAttribute: true)}\"");
                continue;
            }
            if (attr.Name == "style")
            {
                attrs.Add($"style=\"{ConvertInterpolations(attr.Value, element.Line, isAttribute: true)}\"");
                continue;
            }
            if (DroppedAttrs.Contains(attr.Name))
            {
                if (attr.Name == "role" || attr.Name == "tabindex" || attr.Name.StartsWith("aria-", StringComparison.Ordinal))
                {
                    _stats.DroppedA11yAttrs++;
                }
                continue;
            }
            if (PassthroughAttrs.Contains(attr.Name) || IsNativeContainerAttribute(element.Tag, attr.Name))
            {
                if (!attr.HasValue)
                {
                    attrs.Add(attr.Name);
                }
                else
                {
                    attrs.Add($"{attr.Name}=\"{ConvertInterpolations(attr.Value, element.Line, isAttribute: true)}\"");
                }
                continue;
            }
            throw new CompileException($"Unsupported attribute '{attr.Name}' on <{element.Tag}> at line {element.Line}.");
        }

        string open = $"<{wxmlTag}";
        if (attrs.Count > 0) open += " " + string.Join(" ", attrs);
        if (eventAttrs.Count > 0) open += " " + string.Join(" ", eventAttrs);
        _sb.Append(' ', indent * 2).Append(open);

        if (wxmlTag == "textarea" && element.Children.Count != 0)
        {
            throw new CompileException($"<textarea> cannot contain child content at line {element.Line}; use the value attribute.");
        }
        if (wxmlTag is "input" or "textarea")
        {
            _sb.Append(" />\n");
            return;
        }

        if (element.Children.Count == 0)
        {
            _sb.Append("></").Append(wxmlTag).Append(">\n");
            return;
        }

        bool textOnly = true;
        foreach (MarkupNode child in element.Children)
        {
            if (child is not MarkupText) { textOnly = false; break; }
        }
        if (textOnly)
        {
            var raw = new StringBuilder();
            foreach (MarkupNode child in element.Children)
            {
                if (child is MarkupText t && raw.Length > 0) raw.Append(' ');
                if (child is MarkupText t2) raw.Append(t2.Raw);
            }
            string normalized = Regex.Replace(raw.ToString(), @"\s+", " ").Trim();
            if (normalized.Length == 0)
            {
                _sb.Append("></").Append(wxmlTag).Append(">\n");
            }
            else
            {
                string converted = ConvertInterpolations(normalized, element.Line, isAttribute: false);
                _sb.Append('>').Append(converted).Append("</").Append(wxmlTag).Append(">\n");
                _stats.TextNodes++;
            }
            return;
        }

        _sb.Append(">\n");
        EmitNodes(element.Children, indent + 1);
        _sb.Append(' ', indent * 2).Append("</").Append(wxmlTag).Append(">\n");
    }

    private void EmitSlot(MarkupElement element, int indent)
    {
        if (!_isComponentMarkup)
        {
            throw new CompileException($"<slot> is only allowed inside component markup at line {element.Line}.");
        }
        string? name = null;
        foreach (MarkupAttr attr in element.Attrs)
        {
            if (attr.Name != "name")
            {
                throw new CompileException($"Unsupported <slot> attribute '{attr.Name}' at line {element.Line}. Supported: name.");
            }
            if (!attr.HasValue || string.IsNullOrWhiteSpace(attr.Value))
            {
                throw new CompileException($"<slot name=\"...\"> must have a non-empty static name at line {element.Line}.");
            }
            string slotName = attr.Value.Trim();
            if (slotName.IndexOf('@') >= 0 || !Regex.IsMatch(slotName, @"^[A-Za-z_][A-Za-z0-9_-]*$"))
            {
                throw new CompileException($"<slot name> must be a static identifier (letters, digits, '_' or '-') at line {element.Line}: '{attr.Value}'.");
            }
            if (name != null)
            {
                throw new CompileException($"<slot> has duplicate name attributes at line {element.Line}.");
            }
            name = slotName;
        }
        List<MarkupNode> fallback = EffectiveChildren(element.Children);
        if (fallback.Count > 0 && ContainsNestedSlot(fallback))
        {
            throw new CompileException($"Nested <slot> inside <slot> fallback content is not supported at line {element.Line}.");
        }
        _stats.Slots++;
        string open = name == null ? "<slot>" : "<slot name=\"" + name + "\">";
        if (name != null) _stats.NamedSlots.Add(name);
        if (fallback.Count == 0)
        {
            _sb.Append(' ', indent * 2).Append(open).Append("</slot>\n");
            return;
        }
        _sb.Append(' ', indent * 2).Append(open).Append('\n');
        EmitNodes(element.Children, indent + 1);
        _sb.Append(' ', indent * 2).Append("</slot>\n");
    }

    private static bool ContainsNestedSlot(List<MarkupNode> nodes)
    {
        foreach (MarkupNode node in nodes)
        {
            switch (node)
            {
                case MarkupElement el:
                    if (el.Tag == "slot" || ContainsNestedSlot(el.Children)) return true;
                    break;
                case MarkupIf ifNode:
                    foreach (MarkupBranch branch in ifNode.Branches)
                    {
                        if (ContainsNestedSlot(branch.Children)) return true;
                    }
                    break;
                case MarkupForEach forEach:
                    if (ContainsNestedSlot(forEach.Children)) return true;
                    break;
                case MarkupFor forNode:
                    if (ContainsNestedSlot(forNode.Children)) return true;
                    break;
                case MarkupWhile whileNode:
                    if (ContainsNestedSlot(whileNode.Children)) return true;
                    break;
                case MarkupSwitch switchNode:
                    foreach (MarkupSwitchSection section in switchNode.Sections)
                    {
                        if (ContainsNestedSlot(section.Children)) return true;
                    }
                    break;
            }
        }
        return false;
    }

    private void EmitAppIcon(MarkupElement element, int indent)
    {
        _stats.AppIcons++;
        string nameRaw = string.Empty;
        string classRaw = string.Empty;
        foreach (MarkupAttr attr in element.Attrs)
        {
            if (attr.Name == "Name") nameRaw = attr.Value;
            else if (attr.Name == "Class" || attr.Name == "class") classRaw = attr.Value;
            else throw new CompileException($"Unsupported AppIcon attribute '{attr.Name}' at line {element.Line}.");
        }
        if (string.IsNullOrWhiteSpace(nameRaw))
        {
            throw new CompileException($"AppIcon without Name at line {element.Line}.");
        }
        nameRaw = nameRaw.Trim();
        if (!nameRaw.StartsWith("@", StringComparison.Ordinal) && !IconLibrary.Names.Contains(nameRaw))
        {
            throw new CompileException($"Unknown AppIcon Name '{nameRaw}' at line {element.Line}. Available icons: {string.Join(", ", IconLibrary.Names)}.");
        }
        string namePart = nameRaw.StartsWith("@", StringComparison.Ordinal)
            ? ConvertInterpolations(nameRaw, element.Line, isAttribute: true)
            : EscapeAttr(nameRaw);
        CollectClasses(classRaw);
        CollectClassTokensFromRaw(nameRaw);

        string cls = $"app-icon ai ai-{namePart}";
        if (!string.IsNullOrWhiteSpace(classRaw))
        {
            string converted = ConvertInterpolations(classRaw.Trim(), element.Line, isAttribute: true);
            cls += " " + converted;
        }
        _sb.Append(' ', indent * 2).Append("<view class=\"").Append(cls).Append("\"></view>\n");
    }

    private void EmitComponent(MarkupElement element, ComponentBinding binding, int indent)
    {
        List<MarkupNode> children = EffectiveChildren(element.Children);
        if (children.Count > 0)
        {
            ValidateComponentChildren(element, binding);
        }

        var parts = new List<string>();
        foreach (MarkupAttr attr in element.Attrs)
        {
            if (attr.Name == "@key") continue;
            if (attr.Name.StartsWith("@on", StringComparison.Ordinal))
            {
                string eventKey = attr.Name[3..];
                if (eventKey.Length == 0)
                {
                    throw new CompileException($"Missing event name on <{element.Tag}> at line {element.Line}.");
                }
                string handler = attr.Value.Trim();
                if (!Regex.IsMatch(handler, @"^[A-Za-z_][A-Za-z0-9_]*$"))
                {
                    throw new CompileException($"Unsupported component event expression '{attr.Name}=\"{handler}\"' on <{element.Tag}> at line {element.Line}. Component events support a plain method name or a zero-argument lambda (e.g. () => OnPick('x')) lowered to a generated wrapper method.");
                }
                _stats.EventHandlers.Add(handler);
                _stats.Events++;
                parts.Add($"bind:{eventKey}=\"{handler}\"");
                continue;
            }
            if (attr.Name is "class" or "Class")
            {
                CollectClasses(attr.Value);
                parts.Add($"class=\"{ConvertInterpolations(attr.Value, element.Line, isAttribute: true)}\"");
                continue;
            }
            if (attr.Name == "slot")
            {
                parts.Add($"slot=\"{ParseSlotAttrValue(attr, element)}\"");
                continue;
            }
            if (attr.Name.StartsWith("@", StringComparison.Ordinal))
            {
                throw new CompileException($"Unsupported directive attribute '{attr.Name}' on component <{element.Tag}> at line {element.Line}.");
            }
            ComponentPropBinding? prop = binding.FindProp(attr.Name);
            if (prop == null)
            {
                string available = binding.Props.Count == 0 ? "(none)" : string.Join(", ", binding.Props.Select(p => p.Name));
                throw new CompileException($"Unknown property '{attr.Name}' on component <{element.Tag}> at line {element.Line}. Available properties: {available}.");
            }
            string raw = attr.Value;
            bool hasValue = attr.HasValue;
            if (!hasValue)
            {
                raw = IsBoolType(prop.Type) ? "true" : string.Empty;
            }
            if (prop.IsLive)
            {
                if (ComponentNaming.IsLiveToken(raw))
                {
                    parts.Add($"{prop.WxmlName}=\"{EscapeAttr(raw)}\"");
                    continue;
                }
                if (ComponentNaming.TryExtractLivePath(raw, out string livePath))
                {
                    parts.Add($"{prop.WxmlName}=\"{EscapeAttr(ComponentNaming.LiveTokenPrefix + livePath)}\"");
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    _warnings.Add($"component <{element.Tag}> live object prop '{prop.Name}' at line {element.Line} is bound to '{raw}' (not a simple owner path); falling back to a JSON value copy.");
                }
            }
            string value = ContainsInterpolation(raw)
                ? ConvertInterpolations(raw, element.Line, isAttribute: true)
                : LiteralComponentAttrValue(raw, prop);
            parts.Add($"{prop.WxmlName}=\"{value}\"");
        }

        _stats.Components++;
        _stats.UsedComponents.Add(binding.KebabTag);
        string open = "<" + binding.KebabTag;
        if (parts.Count > 0) open += " " + string.Join(" ", parts);
        if (children.Count == 0)
        {
            _sb.Append(' ', indent * 2).Append(open).Append("></").Append(binding.KebabTag).Append(">\n");
            return;
        }
        _sb.Append(' ', indent * 2).Append(open).Append(">\n");
        EmitNodes(children, indent + 1);
        _sb.Append(' ', indent * 2).Append("</").Append(binding.KebabTag).Append(">\n");
    }

    /// <summary>Returns light-DOM children without whitespace-only text nodes.</summary>
    public static List<MarkupNode> EffectiveChildren(List<MarkupNode> children)
    {
        var result = new List<MarkupNode>();
        foreach (MarkupNode child in children)
        {
            if (child is MarkupText text && string.IsNullOrWhiteSpace(text.Raw)) continue;
            if (child is MarkupStatementBlock) continue;
            result.Add(child);
        }
        return result;
    }

    /// <summary>Validates light-DOM children (slot requirements) against the target component's slots.</summary>
    public static void ValidateComponentChildren(MarkupElement element, ComponentBinding binding)
    {
        var named = new List<(string Name, int Line)>();
        bool needsDefault = false;
        int defaultLine = element.Line;
        void Visit(List<MarkupNode> nodes)
        {
            foreach (MarkupNode child in nodes)
            {
                if (child is MarkupText text)
                {
                    if (!string.IsNullOrWhiteSpace(text.Raw)) { needsDefault = true; defaultLine = text.Line; }
                    continue;
                }
                if (child is MarkupStatementBlock) continue;
                if (child is MarkupElement el)
                {
                    MarkupAttr? slotAttr = el.Attrs.FirstOrDefault(a => a.Name == "slot");
                    if (slotAttr != null)
                    {
                        named.Add((ParseSlotAttrValue(slotAttr, el), el.Line));
                    }
                    else
                    {
                        needsDefault = true;
                        defaultLine = el.Line;
                    }
                    continue;
                }
                if (child is MarkupIf ifNode)
                {
                    foreach (MarkupBranch branch in ifNode.Branches) Visit(branch.Children);
                    continue;
                }
                if (child is MarkupForEach forEach)
                {
                    Visit(forEach.Children);
                    continue;
                }
                if (child is MarkupFor forNode)
                {
                    Visit(forNode.Children);
                    continue;
                }
                if (child is MarkupWhile whileNode)
                {
                    Visit(whileNode.Children);
                    continue;
                }
                if (child is MarkupSwitch switchNode)
                {
                    foreach (MarkupSwitchSection section in switchNode.Sections) Visit(section.Children);
                }
            }
        }
        Visit(element.Children);

        ComponentSlotInfo slots = binding.Slots;
        if (needsDefault && !slots.HasDefaultSlot)
        {
            if (!slots.HasAnySlot)
            {
                throw new CompileException($"Component <{element.Tag}> has no <slot> but children were provided at line {element.Line}. Add <slot></slot> to the component markup, or pass data through properties.");
            }
            throw new CompileException($"Component <{element.Tag}> has no default <slot> but unnamed children were provided at line {defaultLine}. Add <slot></slot> to the component or wrap the child in <view slot=\"name\"> for one of: {string.Join(", ", slots.NamedSlots.OrderBy(n => n, StringComparer.Ordinal))}.");
        }
        foreach ((string name, int line) in named)
        {
            if (!slots.NamedSlots.Contains(name))
            {
                string available = slots.NamedSlots.Count == 0 ? "(none)" : string.Join(", ", slots.NamedSlots.OrderBy(n => n, StringComparer.Ordinal));
                throw new CompileException($"Component <{element.Tag}> has no <slot name=\"{name}\"> but a child with slot=\"{name}\" was provided at line {line}. Named slots: {available}.");
            }
        }
    }

    /// <summary>Validates and returns a static slot="name" attribute value.</summary>
    public static string ParseSlotAttrValue(MarkupAttr attr, MarkupElement element)
    {
        string value = (attr.Value ?? string.Empty).Trim();
        if (!attr.HasValue || value.Length == 0)
        {
            throw new CompileException($"slot attribute on <{element.Tag}> at line {element.Line} must have a static slot name.");
        }
        if (value.IndexOf('@') >= 0 || !Regex.IsMatch(value, @"^[A-Za-z_][A-Za-z0-9_-]*$"))
        {
            throw new CompileException($"slot attribute on <{element.Tag}> at line {element.Line} must be a static identifier (letters, digits, '_' or '-'): '{attr.Value}'.");
        }
        return value;
    }

    private static bool IsBoolType(string type) => type is "bool" or "boolean";

    private static bool ContainsInterpolation(string raw)
    {
        for (int i = 0; i < raw.Length - 1; i++)
        {
            if (raw[i] != '@') continue;
            char next = raw[i + 1];
            if (next == '(' || char.IsLetter(next) || next == '_') return true;
        }
        return false;
    }

    private static string LiteralComponentAttrValue(string raw, ComponentPropBinding prop)
    {
        string value = raw.Trim();
        if (IsBoolType(prop.Type))
        {
            if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)) return "{{true}}";
            if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase)) return "{{false}}";
            return EscapeAttr(raw);
        }
        if (NumericPropTypes.Contains(prop.Type)
            && Regex.IsMatch(value, @"^-?\d+(\.\d+)?$")
            && double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
        {
            return "{{" + value + "}}";
        }
        return EscapeAttr(raw);
    }

    private void EmitChart(MarkupElement element, int indent)
    {
        _stats.Charts++;
        string? dataRaw = null;
        string? heightRaw = null;
        string? kindRaw = null;
        string? showLegendRaw = null;
        string? handler = null;

        foreach (MarkupAttr attr in element.Attrs)
        {
            switch (attr.Name)
            {
                case "Data":
                    dataRaw = attr.Value;
                    break;
                case "Height":
                    heightRaw = attr.Value;
                    break;
                case "Kind":
                    kindRaw = attr.Value;
                    break;
                case "ShowLegend":
                    showLegendRaw = attr.Value;
                    break;
                case "@ontap":
                    handler = attr.Value.Trim();
                    break;
                default:
                    throw new CompileException($"Unsupported Chart attribute '{attr.Name}' at line {element.Line}. Supported: Data, Height, Kind, ShowLegend, @ontap.");
            }
        }

        foreach (MarkupNode child in element.Children)
        {
            bool blankText = child is MarkupText text && string.IsNullOrWhiteSpace(text.Raw);
            if (!blankText)
            {
                throw new CompileException($"<Chart> is a self-closing element and cannot have children at line {element.Line}. Move <Chart> into the surrounding layout instead.");
            }
        }

        if (string.IsNullOrWhiteSpace(dataRaw))
        {
            throw new CompileException($"<Chart> requires a Data attribute (e.g. Data=\"ChartData\" or Data=\"@ChartData\") at line {element.Line}.");
        }
        string dataExpr = ParseChartData(dataRaw!, element.Line);
        string heightExpr = heightRaw == null ? "{{220}}" : ParseChartHeight(heightRaw, element.Line);

        string? kind = null;
        if (kindRaw != null)
        {
            string normalized = kindRaw.Trim().ToLowerInvariant();
            if (normalized is not ("bar" or "line" or "pie" or "donut"))
            {
                throw new CompileException($"<Chart> Kind must be bar, line, pie or donut at line {element.Line}: '{kindRaw}'.");
            }
            kind = normalized;
        }

        string showLegendExpr;
        if (showLegendRaw == null)
        {
            showLegendExpr = "{{true}}";
        }
        else
        {
            string trimmed = showLegendRaw.Trim();
            if (trimmed.StartsWith("@", StringComparison.Ordinal))
            {
                string expr = ParseChartDirectiveExpr(trimmed, "ShowLegend", element.Line);
                showLegendExpr = "{{" + EscapeMustacheExpr(expr) + "}}";
            }
            else if (string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase))
            {
                showLegendExpr = "{{" + trimmed.ToLowerInvariant() + "}}";
            }
            else
            {
                throw new CompileException($"<Chart> ShowLegend must be true, false or an @expression at line {element.Line}: '{showLegendRaw}'.");
            }
        }

        string? bindTap = null;
        if (handler != null)
        {
            if (!Regex.IsMatch(handler, @"^[A-Za-z_][A-Za-z0-9_]*$"))
            {
                throw new CompileException($"Unsupported event expression '@ontap=\"{handler}\"' at line {element.Line}. <Chart> @ontap supports a method name only; move arguments or lambdas into a component method.");
            }
            _stats.EventHandlers.Add(handler);
            _stats.Events++;
            bindTap = handler;
        }

        var sb = new StringBuilder();
        sb.Append("<awa-chart chart-data=\"{{").Append(EscapeMustacheExpr(dataExpr)).Append("}}\" height=\"").Append(heightExpr).Append('"');
        if (kind != null) sb.Append(" kind=\"").Append(kind).Append('"');
        sb.Append(" show-legend=\"").Append(showLegendExpr).Append('"');
        if (bindTap != null) sb.Append(" bind:tap=\"").Append(bindTap).Append('"');
        sb.Append(" style=\"display:block;width:100%;\"></awa-chart>");
        _sb.Append(' ', indent * 2).Append(sb).Append('\n');
    }

    private static bool IsAwauiChartAttrAllowed(string tag, string name)
    {
        return name switch
        {
            "Width" or "Height" or "ShowLegend" or "Padding" or "UsePortalTooltip" => true,
            "Slices" or "InnerRadiusRatio" or "ShowSliceLabels" => tag == "PieChart",
            "Series" => tag is "LineChart" or "BarChart",
            "XLabels" or "Smooth" or "ShowCrosshair" or "MaxRenderPoints" => tag == "LineChart",
            "ShowGridLines" => tag is "LineChart" or "BarChart",
            "Categories" or "ShowValueLabels" or "CornerRadius" => tag == "BarChart",
            _ => false,
        };
    }

    private static string AwauiChartSupportedAttrs(string tag)
    {
        return tag switch
        {
            "PieChart" => "Slices, Width, Height, InnerRadiusRatio, ShowSliceLabels, ShowLegend, Padding, UsePortalTooltip, @ontap",
            "LineChart" => "Series, XLabels, Width, Height, Smooth, ShowGridLines, ShowCrosshair, UsePortalTooltip, ShowLegend, MaxRenderPoints, Padding, @ontap",
            _ => "Series, Categories, Width, Height, ShowGridLines, ShowValueLabels, UsePortalTooltip, CornerRadius, ShowLegend, Padding, @ontap",
        };
    }

    private void EmitAwauiChart(MarkupElement element, int indent)
    {
        const string style = "display:block;width:100%;";
        string tag = element.Tag;
        _stats.Charts++;

        string? slicesRaw = null;
        string? seriesRaw = null;
        string? xLabelsRaw = null;
        string? categoriesRaw = null;
        string? widthRaw = null;
        string? heightRaw = null;
        string? innerRadiusRaw = null;
        string? showSliceLabelsRaw = null;
        string? showLegendRaw = null;
        string? smoothRaw = null;
        string? showGridLinesRaw = null;
        string? showCrosshairRaw = null;
        string? maxRenderPointsRaw = null;
        string? showValueLabelsRaw = null;
        string? cornerRadiusRaw = null;
        string? paddingRaw = null;
        string? usePortalTooltipRaw = null;
        string? handler = null;

        foreach (MarkupAttr attr in element.Attrs)
        {
            if (attr.Name == "@ontap")
            {
                handler = attr.Value.Trim();
                continue;
            }
            if (attr.Name.StartsWith("@", StringComparison.Ordinal) || !IsAwauiChartAttrAllowed(tag, attr.Name))
            {
                throw new CompileException($"Unsupported {tag} attribute '{attr.Name}' at line {element.Line}. Supported: {AwauiChartSupportedAttrs(tag)}.");
            }
            switch (attr.Name)
            {
                case "Width": widthRaw = attr.Value; break;
                case "Height": heightRaw = attr.Value; break;
                case "ShowLegend": showLegendRaw = attr.Value; break;
                case "Padding": paddingRaw = attr.Value; break;
                case "UsePortalTooltip": usePortalTooltipRaw = attr.Value; break;
                case "Slices": slicesRaw = attr.Value; break;
                case "InnerRadiusRatio": innerRadiusRaw = attr.Value; break;
                case "ShowSliceLabels": showSliceLabelsRaw = attr.Value; break;
                case "Series": seriesRaw = attr.Value; break;
                case "XLabels": xLabelsRaw = attr.Value; break;
                case "Smooth": smoothRaw = attr.Value; break;
                case "ShowGridLines": showGridLinesRaw = attr.Value; break;
                case "ShowCrosshair": showCrosshairRaw = attr.Value; break;
                case "MaxRenderPoints": maxRenderPointsRaw = attr.Value; break;
                case "Categories": categoriesRaw = attr.Value; break;
                case "ShowValueLabels": showValueLabelsRaw = attr.Value; break;
                case "CornerRadius": cornerRadiusRaw = attr.Value; break;
            }
        }

        foreach (MarkupNode child in element.Children)
        {
            bool blankText = child is MarkupText text && string.IsNullOrWhiteSpace(text.Raw);
            if (!blankText)
            {
                throw new CompileException($"<{tag}> is a self-closing element and cannot have children at line {element.Line}. Move <{tag}> into the surrounding layout instead.");
            }
        }

        if (tag == "PieChart" && string.IsNullOrWhiteSpace(slicesRaw))
        {
            throw new CompileException($"<PieChart> requires a Slices attribute (e.g. Slices=\"@BuildPieSlices(pv)\") at line {element.Line}.");
        }
        if (tag == "LineChart" && string.IsNullOrWhiteSpace(seriesRaw))
        {
            throw new CompileException($"<LineChart> requires a Series attribute (e.g. Series=\"@BuildLineSeries(pv)\") at line {element.Line}.");
        }
        if (tag == "BarChart")
        {
            if (string.IsNullOrWhiteSpace(seriesRaw))
            {
                throw new CompileException($"<BarChart> requires a Series attribute (e.g. Series=\"@BuildBarSeries(pv)\") at line {element.Line}.");
            }
            if (string.IsNullOrWhiteSpace(categoriesRaw))
            {
                throw new CompileException($"<BarChart> requires a Categories attribute (e.g. Categories=\"@ChartCategories(pv)\") at line {element.Line}.");
            }
        }

        if (widthRaw != null)
        {
            // Charts are responsive (width:100%) on mini-program; validate the attribute so typos still fail clearly.
            _ = ParseAwauiChartNumber(widthRaw, "Width", tag, element.Line, positiveOnly: true);
        }
        string heightExpr = heightRaw == null ? "{{300}}" : ParseAwauiChartNumber(heightRaw, "Height", tag, element.Line, positiveOnly: true);
        string showLegendExpr = showLegendRaw == null ? "{{true}}" : ParseAwauiChartBool(showLegendRaw, "ShowLegend", tag, element.Line);

        string? innerRadiusExpr = null;
        string kind = tag switch { "PieChart" => "pie", "LineChart" => "line", _ => "bar" };
        if (innerRadiusRaw != null)
        {
            innerRadiusExpr = ParseAwauiChartNumber(innerRadiusRaw, "InnerRadiusRatio", tag, element.Line);
            string trimmed = innerRadiusRaw.Trim();
            if (!trimmed.StartsWith("@", StringComparison.Ordinal) && double.TryParse(trimmed.TrimEnd('f', 'F', 'd', 'D', 'm', 'M'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double ratio) && ratio > 0)
            {
                kind = "donut";
            }
        }

        string? handlerWxml = null;
        if (handler != null)
        {
            if (!Regex.IsMatch(handler, @"^[A-Za-z_][A-Za-z0-9_]*$"))
            {
                throw new CompileException($"Unsupported event expression '@ontap=\"{handler}\"' at line {element.Line}. <{tag}> @ontap supports a method name only; move arguments or lambdas into a component method.");
            }
            _stats.EventHandlers.Add(handler);
            _stats.Events++;
            handlerWxml = handler;
        }

        var parts = new List<string>();
        void AddAttr(string name, string value) => parts.Add(name + "=\"" + value + "\"");
        AddAttr("height", heightExpr);
        AddAttr("kind", kind);
        if (tag == "PieChart")
        {
            AddAttr("slices", "{{" + EscapeMustacheExpr(ParseAwauiChartBinding(slicesRaw!, "Slices", tag, element.Line)) + "}}");
            if (innerRadiusExpr != null) AddAttr("inner-radius-ratio", innerRadiusExpr);
            if (showSliceLabelsRaw != null) AddAttr("show-slice-labels", ParseAwauiChartBool(showSliceLabelsRaw, "ShowSliceLabels", tag, element.Line));
        }
        else if (tag == "LineChart")
        {
            AddAttr("series", "{{" + EscapeMustacheExpr(ParseAwauiChartBinding(seriesRaw!, "Series", tag, element.Line)) + "}}");
            if (xLabelsRaw != null) AddAttr("x-labels", "{{" + EscapeMustacheExpr(ParseAwauiChartBinding(xLabelsRaw, "XLabels", tag, element.Line)) + "}}");
            if (smoothRaw != null) AddAttr("smooth", ParseAwauiChartBool(smoothRaw, "Smooth", tag, element.Line));
            if (showGridLinesRaw != null) AddAttr("show-grid-lines", ParseAwauiChartBool(showGridLinesRaw, "ShowGridLines", tag, element.Line));
            if (showCrosshairRaw != null) AddAttr("show-crosshair", ParseAwauiChartBool(showCrosshairRaw, "ShowCrosshair", tag, element.Line));
            if (maxRenderPointsRaw != null) AddAttr("max-render-points", ParseAwauiChartNumber(maxRenderPointsRaw, "MaxRenderPoints", tag, element.Line, positiveOnly: true));
        }
        else
        {
            AddAttr("series", "{{" + EscapeMustacheExpr(ParseAwauiChartBinding(seriesRaw!, "Series", tag, element.Line)) + "}}");
            AddAttr("categories", "{{" + EscapeMustacheExpr(ParseAwauiChartBinding(categoriesRaw!, "Categories", tag, element.Line)) + "}}");
            if (showGridLinesRaw != null) AddAttr("show-grid-lines", ParseAwauiChartBool(showGridLinesRaw, "ShowGridLines", tag, element.Line));
            if (showValueLabelsRaw != null) AddAttr("show-value-labels", ParseAwauiChartBool(showValueLabelsRaw, "ShowValueLabels", tag, element.Line));
            if (cornerRadiusRaw != null) AddAttr("corner-radius", ParseAwauiChartNumber(cornerRadiusRaw, "CornerRadius", tag, element.Line));
        }
        if (paddingRaw != null) AddAttr("padding", ParseAwauiChartPadding(paddingRaw, tag, element.Line));
        if (usePortalTooltipRaw != null) AddAttr("use-portal-tooltip", ParseAwauiChartBool(usePortalTooltipRaw, "UsePortalTooltip", tag, element.Line));
        AddAttr("show-legend", showLegendExpr);
        if (handlerWxml != null) AddAttr("bind:tap", handlerWxml);
        AddAttr("style", style);

        _sb.Append(' ', indent * 2).Append("<awa-chart ").Append(string.Join(" ", parts)).Append("></awa-chart>\n");
    }

    private static string ParseAwauiChartBinding(string raw, string attrName, string tag, int line)
    {
        string value = raw.Trim();
        if (value.Length == 0)
        {
            throw new CompileException($"<{tag}> {attrName} must not be empty at line {line}.");
        }
        string expr;
        if (value.StartsWith("@(", StringComparison.Ordinal))
        {
            if (!value.EndsWith(")", StringComparison.Ordinal))
            {
                throw new CompileException($"Unterminated '@(' expression in <{tag}> {attrName} at line {line}: '{raw}'.");
            }
            expr = value.Substring(2, value.Length - 3).Trim();
        }
        else if (value.StartsWith("@", StringComparison.Ordinal))
        {
            expr = value[1..].Trim();
        }
        else
        {
            expr = value;
        }
        if (!Regex.IsMatch(expr, @"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$"))
        {
            throw new CompileException($"<{tag}> {attrName} must be a WXML-safe data path or @expression at line {line}: '{raw}'. Complex expressions require @code/csharpTemplates template lowering.");
        }
        expr = Expr.Validate(expr, $"<{tag}> {attrName} at line {line}");
        if (expr.IndexOfAny(new[] { '"', '{', '}', '<', '>' }) >= 0)
        {
            throw new CompileException($"<{tag}> {attrName} expression contains characters unsafe for WXML at line {line}: '{raw}'.");
        }
        return expr;
    }

    private static string ParseAwauiChartBool(string raw, string attrName, string tag, int line)
    {
        string value = raw.Trim();
        if (value.Length == 0)
        {
            throw new CompileException($"<{tag}> {attrName} must not be empty at line {line}.");
        }
        if (value.StartsWith("@", StringComparison.Ordinal))
        {
            return "{{" + EscapeMustacheExpr(ParseAwauiChartBinding(value, attrName, tag, line)) + "}}";
        }
        if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "false", StringComparison.OrdinalIgnoreCase))
        {
            return "{{" + value.ToLowerInvariant() + "}}";
        }
        throw new CompileException($"<{tag}> {attrName} must be true, false or an @expression at line {line}: '{raw}'.");
    }

    private static string ParseAwauiChartNumber(string raw, string attrName, string tag, int line, bool positiveOnly = false)
    {
        string value = raw.Trim();
        if (value.Length == 0)
        {
            throw new CompileException($"<{tag}> {attrName} must not be empty at line {line}.");
        }
        if (value.StartsWith("@", StringComparison.Ordinal))
        {
            return "{{" + EscapeMustacheExpr(ParseAwauiChartBinding(value, attrName, tag, line)) + "}}";
        }
        string numeric = value.TrimEnd('f', 'F', 'd', 'D', 'm', 'M');
        if (!Regex.IsMatch(numeric, @"^-?\d+(\.\d+)?$")
            || !double.TryParse(numeric, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double n)
            || double.IsNaN(n) || double.IsInfinity(n))
        {
            throw new CompileException($"<{tag}> {attrName} must be a number or an @expression at line {line}: '{raw}'.");
        }
        if (n < 0)
        {
            throw new CompileException($"<{tag}> {attrName} must not be negative at line {line}: '{raw}'.");
        }
        if (positiveOnly && n <= 0)
        {
            throw new CompileException($"<{tag}> {attrName} must be a positive number at line {line}: '{raw}'.");
        }
        return "{{" + n.ToString("0.############", System.Globalization.CultureInfo.InvariantCulture) + "}}";
    }

    private static string ParseAwauiChartPadding(string raw, string tag, int line)
    {
        string value = raw.Trim();
        if (value.StartsWith("@", StringComparison.Ordinal))
        {
            return "{{" + EscapeMustacheExpr(ParseAwauiChartBinding(value, "Padding", tag, line)) + "}}";
        }
        string numeric = value.TrimEnd('f', 'F', 'd', 'D', 'm', 'M');
        if (!Regex.IsMatch(numeric, @"^\d+(\.\d+)?$")
            || !double.TryParse(numeric, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double n)
            || double.IsNaN(n) || double.IsInfinity(n))
        {
            throw new CompileException($"<{tag}> Padding must be a non-negative number, a WXML-safe @expression or @(new ChartPadding(...)) at line {line}: '{raw}'.");
        }
        return "{{" + n.ToString("0.############", System.Globalization.CultureInfo.InvariantCulture) + "}}";
    }

    private static string ParseChartData(string raw, int line)
    {
        string value = raw.Trim();
        if (value.Length == 0)
        {
            throw new CompileException($"<Chart> Data must not be empty at line {line}.");
        }
        string expr;
        if (value.StartsWith("@(", StringComparison.Ordinal))
        {
            expr = ParseChartDirectiveExpr(value, "Data", line);
        }
        else if (value.StartsWith("@", StringComparison.Ordinal))
        {
            expr = value[1..].Trim();
            if (!Regex.IsMatch(expr, @"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$"))
            {
                throw new CompileException($"<Chart> Data must be a WXML-safe data path or @(expression) at line {line}: '{raw}'.");
            }
            expr = Expr.Validate(expr, $"<Chart> Data at line {line}");
        }
        else
        {
            expr = value;
            if (!Regex.IsMatch(expr, @"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$"))
            {
                throw new CompileException($"<Chart> Data must be a WXML-safe data path (e.g. Data=\"ChartData\" or Data=\"@ChartData\") or @(expression) at line {line}: '{raw}'.");
            }
            expr = Expr.Validate(expr, $"<Chart> Data at line {line}");
        }
        if (expr.IndexOfAny(new[] { '"', '{', '}', '<', '>' }) >= 0)
        {
            throw new CompileException($"<Chart> Data expression contains characters unsafe for WXML at line {line}: '{raw}'.");
        }
        return expr;
    }

    private static string ParseChartHeight(string raw, int line)
    {
        string value = raw.Trim();
        if (value.Length == 0)
        {
            throw new CompileException($"<Chart> Height must not be empty at line {line}.");
        }
        if (value.StartsWith("@", StringComparison.Ordinal))
        {
            string expr = ParseChartDirectiveExpr(value, "Height", line);
            return "{{" + EscapeMustacheExpr(expr) + "}}";
        }
        if (!Regex.IsMatch(value, @"^\d+(\.\d+)?$") || !double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double px) || px <= 0)
        {
            throw new CompileException($"<Chart> Height must be a positive number of px or an @expression at line {line}: '{raw}'.");
        }
        return "{{" + value + "}}";
    }

    private static string ParseChartDirectiveExpr(string raw, string attrName, int line)
    {
        string expr;
        if (raw.StartsWith("@(", StringComparison.Ordinal))
        {
            if (!raw.EndsWith(")", StringComparison.Ordinal))
            {
                throw new CompileException($"Unterminated '@(' expression in <Chart> {attrName} at line {line}: '{raw}'.");
            }
            expr = raw.Substring(2, raw.Length - 3).Trim();
        }
        else
        {
            expr = raw[1..].Trim();
            if (!Regex.IsMatch(expr, @"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$"))
            {
                throw new CompileException($"<Chart> {attrName} expression must be a data path or @(expression) at line {line}: '{raw}'.");
            }
        }
        expr = Expr.Validate(expr, $"<Chart> {attrName} at line {line}");
        if (expr.IndexOfAny(new[] { '"', '{', '}', '<', '>' }) >= 0)
        {
            throw new CompileException($"<Chart> {attrName} expression contains characters unsafe for WXML at line {line}: '{raw}'.");
        }
        return expr;
    }

    private static string EscapeMustacheExpr(string expr)
    {
        return expr.Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
    }

    private static string SupportedEvents() =>
        string.Join(", ", EventMap.Keys.Select(k => "@on" + k).Concat(new[] { "@ondblclick" }));

    private void EmitEvent(MarkupAttr attr, MarkupElement element, List<string> eventAttrs)
    {
        string key = attr.Name[3..]; // after @on
        if (key == "dblclick")
        {
            EmitDoubleClickEvent(attr, element, eventAttrs);
            return;
        }
        if (key == "wheel")
        {
            throw new CompileException($"Unsupported event '@onwheel' at line {element.Line}. WXML has no wheel event: mini programs do not dispatch desktop mouse wheel/trackpad scroll events, and WheelEvent.DeltaY/PreventDefault have no native equivalent. Replace @onwheel with explicit buttons (for example @onclick zoom +/- buttons) or a purpose-built touch/custom component. Supported events: {SupportedEvents()}.");
        }
        if (!EventMap.TryGetValue(key, out string? wxmlEvent))
        {
            throw new CompileException($"Unsupported event '{attr.Name}' at line {element.Line}. Supported: {SupportedEvents()}.");
        }
        wxmlEvent ??= string.Empty;
        string handler = attr.Value.Trim();
        if (Regex.IsMatch(handler, @"^[A-Za-z_][A-Za-z0-9_]*$"))
        {
            _stats.EventHandlers.Add(handler);
            _stats.Events++;
            eventAttrs.Add($"bind{wxmlEvent}=\"{handler}\"");
            return;
        }
        var call = Regex.Match(handler, @"^([A-Za-z_][A-Za-z0-9_]*)\s*\((.*)\)$", RegexOptions.Singleline);
        if (call.Success)
        {
            string method = call.Groups[1].Value;
            var args = Expr.SplitArgs(call.Groups[2].Value);
            if (args.Count == 0)
            {
                _stats.EventHandlers.Add(method);
                _stats.Events++;
                eventAttrs.Add($"bind{wxmlEvent}=\"{method}\"");
                return;
            }
            if (args.Count > 4)
            {
                throw new CompileException($"Event call '{handler}' at line {element.Line} passes more than 4 arguments; the spike runtime supports up to 4.");
            }
            _stats.EventHandlers.Add(method + "(via __event)");
            _stats.Events++;
            var sb = new StringBuilder();
            sb.Append($"bind{wxmlEvent}=\"__event\" data-evt=\"{method}\"");
            for (int i = 0; i < args.Count; i++)
            {
                string argExpr = Expr.Validate(args[i], $"event {attr.Name} at line {element.Line}");
                sb.Append($" data-arg{i}=\"{{{{{argExpr}}}}}\"");
            }
            eventAttrs.Add(sb.ToString());
            return;
        }
        throw new CompileException($"Unsupported event expression '{attr.Name}=\"{handler}\"' at line {element.Line}. Only Method or Method(arg, ...) are supported; move lambdas into behavior JS.");
    }

    private void EmitDoubleClickEvent(MarkupAttr attr, MarkupElement element, List<string> eventAttrs)
    {
        string handler = attr.Value.Trim();
        if (handler.Length == 0)
        {
            throw new CompileException($"Empty event handler for '{attr.Name}' at line {element.Line}.");
        }
        string targetId = "dc" + (++_dblclickSeq).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (Regex.IsMatch(handler, @"^[A-Za-z_][A-Za-z0-9_]*$"))
        {
            _stats.EventHandlers.Add(handler);
            _stats.Events++;
            eventAttrs.Add($"bindtap=\"{DoubleClickHandler}\" data-dblclick=\"{handler}\" data-dblclick-id=\"{targetId}\"");
            return;
        }
        var call = Regex.Match(handler, @"^([A-Za-z_][A-Za-z0-9_]*)\s*\((.*)\)$", RegexOptions.Singleline);
        if (call.Success)
        {
            string method = call.Groups[1].Value;
            var args = Expr.SplitArgs(call.Groups[2].Value);
            if (args.Count == 0)
            {
                _stats.EventHandlers.Add(method);
                _stats.Events++;
                eventAttrs.Add($"bindtap=\"{DoubleClickHandler}\" data-dblclick=\"{method}\" data-dblclick-id=\"{targetId}\"");
                return;
            }
            if (args.Count > 4)
            {
                throw new CompileException($"Event call '{handler}' at line {element.Line} passes more than 4 arguments; the spike runtime supports up to 4.");
            }
            _stats.EventHandlers.Add(method + "(via __event)");
            _stats.Events++;
            var sb = new StringBuilder();
            sb.Append($"bindtap=\"{DoubleClickHandler}\" data-dblclick=\"__event\" data-dblclick-id=\"{targetId}\" data-evt=\"{method}\"");
            for (int i = 0; i < args.Count; i++)
            {
                string argExpr = Expr.Validate(args[i], $"event {attr.Name} at line {element.Line}");
                sb.Append($" data-arg{i}=\"{{{{{argExpr}}}}}\"");
            }
            eventAttrs.Add(sb.ToString());
            return;
        }
        throw new CompileException($"Unsupported event expression '{attr.Name}=\"{handler}\"' at line {element.Line}. Only Method or Method(arg, ...) are supported; move lambdas into behavior JS.");
    }

    private void EmitIf(MarkupIf ifNode, int indent)
    {
        _stats.IfBlocks++;
        for (int i = 0; i < ifNode.Branches.Count; i++)
        {
            MarkupBranch branch = ifNode.Branches[i];
            string directive;
            if (i == 0)
            {
                if (branch.Condition == null) throw new CompileException($"@if without condition at line {branch.Line}.");
                directive = $"wx:if=\"{{{{{Expr.Validate(branch.Condition, $"@if at line {branch.Line}")}}}}}\"";
            }
            else if (branch.Condition != null)
            {
                directive = $"wx:elif=\"{{{{{Expr.Validate(branch.Condition, $"else if at line {branch.Line}")}}}}}\"";
            }
            else
            {
                directive = "wx:else";
            }
            _sb.Append(' ', indent * 2).Append("<block ").Append(directive).Append(">\n");
            EmitNodes(branch.Children, indent + 1);
            _sb.Append(' ', indent * 2).Append("</block>\n");
        }
    }

    private void EmitForEach(MarkupForEach forEach, int indent)
    {
        _stats.ForEachBlocks++;
        string expr = Expr.Validate(forEach.CollectionExpr, $"@foreach at line {forEach.Line}");
        string indexName = forEach.VarName + "Idx";
        string? keyAttr = DeriveKey(forEach);
        _sb.Append(' ', indent * 2)
            .Append("<block wx:for=\"{{").Append(expr).Append("}}\" wx:for-item=\"").Append(forEach.VarName)
            .Append("\" wx:for-index=\"").Append(indexName).Append('"');
        if (keyAttr != null) _sb.Append(" wx:key=\"").Append(keyAttr).Append('"');
        _sb.Append(">\n");
        EmitNodes(forEach.Children, indent + 1);
        _sb.Append(' ', indent * 2).Append("</block>\n");
    }

    private static string? DeriveKey(MarkupForEach forEach)
    {
        foreach (MarkupNode child in forEach.Children)
        {
            if (child is not MarkupElement element) continue;
            foreach (MarkupAttr attr in element.Attrs)
            {
                if (attr.Name != "@key") continue;
                string key = attr.Value.Trim();
                if (key == forEach.VarName) return "*this";
                var match = Regex.Match(key, "^" + Regex.Escape(forEach.VarName) + @"\.([A-Za-z_][A-Za-z0-9_]*)$");
                if (match.Success) return match.Groups[1].Value;
            }
        }
        return null;
    }

    private string ConvertInterpolations(string raw, int line, bool isAttribute)
    {
        var sb = new StringBuilder();
        int i = 0;
        while (i < raw.Length)
        {
            char c = raw[i];
            if (c == '@' && i + 1 < raw.Length)
            {
                if (raw[i + 1] == '(')
                {
                    int start = i + 2;
                    int depth = 1;
                    char quote = '\0';
                    int j = start;
                    for (; j < raw.Length; j++)
                    {
                        char x = raw[j];
                        if (quote != '\0')
                        {
                            if (x == '\\') { j++; continue; }
                            if (x == quote) quote = '\0';
                            continue;
                        }
                        if (x == '\'' || x == '"') { quote = x; continue; }
                        if (x == '(') depth++;
                        else if (x == ')')
                        {
                            depth--;
                            if (depth == 0) break;
                        }
                    }
                    if (j >= raw.Length) throw new CompileException($"Unterminated '@(' expression at line {line}: '{raw}'");
                    string expr = Expr.Validate(raw.Substring(start, j - start), $"interpolation at line {line}");
                    sb.Append("{{").Append(expr).Append("}}");
                    i = j + 1;
                    continue;
                }
                if (char.IsLetter(raw[i + 1]) || raw[i + 1] == '_')
                {
                    int start = i + 1;
                    int j = start;
                    while (j < raw.Length && (char.IsLetterOrDigit(raw[j]) || raw[j] == '_' || raw[j] == '.')) j++;
                    string expr = Expr.Validate(raw.Substring(start, j - start), $"interpolation at line {line}");
                    sb.Append("{{").Append(expr).Append("}}");
                    i = j;
                    continue;
                }
            }
            if (isAttribute)
            {
                if (c == '"') sb.Append("&quot;");
                else if (c == '&') sb.Append("&amp;");
                else if (c == '<') sb.Append("&lt;");
                else if (c == '>') sb.Append("&gt;");
                else sb.Append(c);
            }
            else
            {
                if (c == '&') sb.Append("&amp;");
                else if (c == '<') sb.Append("&lt;");
                else if (c == '>') sb.Append("&gt;");
                else sb.Append(c);
            }
            i++;
        }
        return sb.ToString();
    }

    private static string EscapeAttr(string value)
    {
        return value.Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
    }

    private void CollectClasses(string raw)
    {
        foreach (Match match in Regex.Matches(raw, @"[A-Za-z_][A-Za-z0-9_-]*"))
        {
            _stats.UsedClasses.Add(match.Value);
        }
        foreach (Match match in Regex.Matches(raw, "'([^']*)'"))
        {
            foreach (Match token in Regex.Matches(match.Groups[1].Value, @"[A-Za-z_][A-Za-z0-9_-]*"))
            {
                _stats.UsedClasses.Add(token.Value);
            }
        }
    }

    private void CollectClassTokensFromRaw(string raw)
    {
        foreach (Match match in Regex.Matches(raw, @"[A-Za-z_][A-Za-z0-9_-]*"))
        {
            _stats.UsedClasses.Add("ai-" + match.Value);
        }
    }
}
