using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Awa2Wx.Core;

/// <summary>Canonical capability identifiers used by the capability profile and <c>Capabilities.Supports</c>.</summary>
public static class CapabilityIds
{
    public const string FloatingWindow = "floatingWindow";
    public const string Tray = "tray";
    public const string BackgroundNotify = "backgroundNotify";
    public const string ForegroundNotify = "foregroundNotify";
    public const string SubscribeMessage = "subscribeMessage";
    public const string ExportImage = "exportImage";
    public const string ImportFile = "importFile";
    public const string Storage = "storage";

    public static readonly string[] All =
    {
        FloatingWindow, Tray, BackgroundNotify, ForegroundNotify, SubscribeMessage, ExportImage, ImportFile, Storage,
    };
}

/// <summary>Static description of a platform capability for a compilation target.</summary>
public sealed class CapabilityDefinition
{
    public string Id { get; init; } = string.Empty;
    /// <summary><c>mapped</c>, <c>degraded</c> or <c>rejected</c> on the default target profile.</summary>
    public string State { get; init; } = "mapped";
    public bool DefaultSupported { get; init; }
    /// <summary>Whether user configuration may turn a supported capability off (or on, for mapped capabilities).</summary>
    public bool Configurable { get; init; } = true;
    public string Summary { get; init; } = string.Empty;
    public string Replacement { get; init; } = string.Empty;
}

/// <summary>A compile-time capability query or mapped API call collected during C# emission.</summary>
public sealed class CapabilityUsage
{
    [JsonPropertyName("capability")]
    public string Capability { get; init; } = string.Empty;
    [JsonPropertyName("api")]
    public string Api { get; init; } = string.Empty;
    [JsonPropertyName("status")]
    public string Status { get; init; } = "mapped";
    [JsonPropertyName("location")]
    public string Location { get; init; } = string.Empty;
    [JsonPropertyName("detail")]
    public string Detail { get; init; } = string.Empty;

    public override string ToString()
    {
        string where = string.IsNullOrEmpty(Location) ? string.Empty : $" at {Location}";
        string detail = string.IsNullOrEmpty(Detail) ? string.Empty : $" — {Detail}";
        return $"{Api} -> {Capability} ({Status}){where}{detail}";
    }
}

/// <summary>Machine-readable capability manifest written to <c>capabilities.json</c>.</summary>
public sealed class CapabilityManifest
{
    [JsonPropertyName("target")]
    public string Target { get; init; } = "wechat";
    [JsonPropertyName("capabilities")]
    public Dictionary<string, bool> Capabilities { get; init; } = new();
    [JsonPropertyName("definitions")]
    public List<CapabilityDefinition> Definitions { get; init; } = new();
    [JsonPropertyName("usages")]
    public List<CapabilityUsage> Usages { get; init; } = new();
    [JsonPropertyName("summary")]
    public CapabilitySummary Summary { get; init; } = new();
}

public sealed class CapabilitySummary
{
    [JsonPropertyName("supported")]
    public int Supported { get; init; }
    [JsonPropertyName("unavailable")]
    public int Unavailable { get; init; }
    [JsonPropertyName("mappedUsages")]
    public int MappedUsages { get; init; }
    [JsonPropertyName("queries")]
    public int Queries { get; init; }
}

/// <summary>
/// Resolved capability profile for a target (currently WeChat mini program). Unsupported platform
/// capabilities are always false and cannot be enabled; supported capabilities may be disabled by
/// config, in which case calls to their bridges fail at compile time instead of silently degrading.
/// </summary>
public sealed class CapabilityProfile
{
    private static readonly CapabilityDefinition[] Definitions =
    {
        new()
        {
            Id = CapabilityIds.FloatingWindow,
            State = "rejected",
            DefaultSupported = false,
            Configurable = false,
            Summary = "跨应用悬浮桌宠 / 透明置顶窗口",
            Replacement = "Use an in-app pet page or overlay instead; mini programs cannot float above other apps.",
        },
        new()
        {
            Id = CapabilityIds.Tray,
            State = "rejected",
            DefaultSupported = false,
            Configurable = false,
            Summary = "系统托盘图标 / 单实例唤回",
            Replacement = "Use in-page navigation/banners instead; WeChat has no OS tray API for mini programs.",
        },
        new()
        {
            Id = CapabilityIds.BackgroundNotify,
            State = "rejected",
            DefaultSupported = false,
            Configurable = false,
            Summary = "关闭小程序后的后台常驻通知/定时唤醒",
            Replacement = "Use foreground notifications (Wx.NotifyForeground) and Wx.RequestSubscribeMessage (requires a real WeChat template ID) instead.",
        },
        new()
        {
            Id = CapabilityIds.ForegroundNotify,
            State = "mapped",
            DefaultSupported = true,
            Summary = "运行期间提醒/震动",
            Replacement = "Wx.NotifyForeground -> wx.showToast / wx.vibrateShort",
        },
        new()
        {
            Id = CapabilityIds.SubscribeMessage,
            State = "mapped",
            DefaultSupported = true,
            Summary = "微信订阅消息授权",
            Replacement = "Wx.RequestSubscribeMessage -> wx.requestSubscribeMessage (requires a real template ID)",
        },
        new()
        {
            Id = CapabilityIds.ExportImage,
            State = "mapped",
            DefaultSupported = true,
            Summary = "导出 PNG 图片（回执/会员证/年报）",
            Replacement = "Wx.ExportCardPng -> offscreen canvas + saveImageToPhotosAlbum (browser: PNG download/data URL)",
        },
        new()
        {
            Id = CapabilityIds.ImportFile,
            State = "mapped",
            DefaultSupported = true,
            Summary = "从聊天文件导入文本存档",
            Replacement = "Wx.ChooseTextFile -> wx.chooseMessageFile + FileSystemManager.readFile",
        },
        new()
        {
            Id = CapabilityIds.Storage,
            State = "mapped",
            DefaultSupported = true,
            Summary = "本地存储",
            Replacement = "Wx.SetStorage / Wx.GetStorage -> wx storage",
        },
    };

    private readonly Dictionary<string, bool> _values;

    private CapabilityProfile(string target, Dictionary<string, bool> values)
    {
        Target = target;
        _values = values;
    }

    public string Target { get; }
    public IReadOnlyDictionary<string, bool> Values => _values;

    /// <summary>Create the built-in WeChat profile without user overrides.</summary>
    public static CapabilityProfile CreateDefault(string target = "wechat")
    {
        string normalized = NormalizeTarget(target);
        return new CapabilityProfile(normalized, DefaultValues());
    }

    /// <summary>Resolve config overrides, reporting unknown/unavailable capabilities as config warnings.</summary>
    public static CapabilityProfile Resolve(string? target, IDictionary<string, bool>? overrides, List<ConfigWarning> warnings)
    {
        string normalized = NormalizeTarget(target);
        var values = DefaultValues();
        if (overrides != null)
        {
            foreach (KeyValuePair<string, bool> pair in overrides.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                CapabilityDefinition? def = FindDefinition(pair.Key);
                if (def == null)
                {
                    warnings.Add(new ConfigWarning
                    {
                        Path = "capabilities." + pair.Key,
                        Message = $"Unknown capability '{pair.Key}'. Known capabilities: {string.Join(", ", CapabilityIds.All)}.",
                    });
                    continue;
                }
                if (!def.Configurable)
                {
                    if (pair.Value)
                    {
                        warnings.Add(new ConfigWarning
                        {
                            Path = "capabilities." + pair.Key,
                            Message = $"Capability '{def.Id}' is not available on target '{normalized}' and cannot be enabled ({def.Replacement}).",
                        });
                    }
                    values[def.Id] = false;
                    continue;
                }
                values[def.Id] = pair.Value;
            }
        }
        return new CapabilityProfile(normalized, values);
    }

    public bool IsSupported(string capability)
    {
        CapabilityDefinition? def = FindDefinition(capability);
        if (def == null) return false;
        return _values.TryGetValue(def.Id, out bool value) && value;
    }

    public CapabilityDefinition? Find(string capability) => FindDefinition(capability);

    public static CapabilityDefinition? FindDefinition(string capability)
    {
        if (string.IsNullOrWhiteSpace(capability)) return null;
        return Definitions.FirstOrDefault(d => string.Equals(d.Id, capability.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<CapabilityDefinition> AllDefinitions => Definitions;

    public CapabilityManifest ToManifest(IEnumerable<CapabilityUsage>? usages)
    {
        var list = (usages ?? Array.Empty<CapabilityUsage>())
            .GroupBy(u => u.Capability + "\u001f" + u.Api + "\u001f" + u.Status + "\u001f" + u.Location + "\u001f" + u.Detail, StringComparer.Ordinal)
            .Select(g => g.First())
            .OrderBy(u => u.Capability, StringComparer.Ordinal)
            .ThenBy(u => u.Api, StringComparer.Ordinal)
            .ThenBy(u => u.Location, StringComparer.Ordinal)
            .ToList();
        return new CapabilityManifest
        {
            Target = Target,
            Capabilities = Definitions.ToDictionary(d => d.Id, d => _values.TryGetValue(d.Id, out bool v) && v),
            Definitions = Definitions.ToList(),
            Usages = list,
            Summary = new CapabilitySummary
            {
                Supported = _values.Values.Count(v => v),
                Unavailable = _values.Values.Count(v => !v),
                MappedUsages = list.Count(u => u.Status == "mapped"),
                Queries = list.Count(u => u.Status is "supported" or "unsupported"),
            },
        };
    }

    private static string NormalizeTarget(string? target)
    {
        string normalized = string.IsNullOrWhiteSpace(target) ? "wechat" : target.Trim().ToLowerInvariant();
        if (normalized is not ("wechat" or "miniprogram" or "wechat-miniprogram"))
        {
            throw new CompileException($"Unsupported target '{target}'. Supported targets: wechat.");
        }
        return "wechat";
    }

    private static Dictionary<string, bool> DefaultValues()
    {
        var values = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (CapabilityDefinition def in Definitions) values[def.Id] = def.DefaultSupported;
        return values;
    }
}
