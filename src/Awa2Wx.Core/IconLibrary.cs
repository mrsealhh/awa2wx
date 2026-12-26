using System;
using System.Collections.Generic;
using System.Text;

namespace Awa2Wx.Core;

/// <summary>
/// Generates a small CSS-mask icon set for the mini program (data-URI SVG, no font files).
/// In a real product this would be replaced by an icon font / sprite generated from AwAUI.Icons.
/// </summary>
public static class IconLibrary
{
    private static readonly Dictionary<string, string> Icons = new(StringComparer.Ordinal)
    {
        ["lens"] = "<circle cx=\"12\" cy=\"12\" r=\"7\"/><circle cx=\"12\" cy=\"12\" r=\"2.5\"/><path d=\"M12 2v3M12 19v3M2 12h3M19 12h3\"/>",
        ["upload"] = "<path d=\"M12 16V4M7 9l5-5 5 5M4 20h16\"/>",
        ["download"] = "<path d=\"M12 4v12M7 11l5 5 5-5M4 20h16\"/>",
        ["grid"] = "<rect x=\"3\" y=\"3\" width=\"7\" height=\"7\" rx=\"1\"/><rect x=\"14\" y=\"3\" width=\"7\" height=\"7\" rx=\"1\"/><rect x=\"3\" y=\"14\" width=\"7\" height=\"7\" rx=\"1\"/><rect x=\"14\" y=\"14\" width=\"7\" height=\"7\" rx=\"1\"/>",
        ["table"] = "<rect x=\"3\" y=\"4\" width=\"18\" height=\"16\" rx=\"2\"/><path d=\"M3 10h18M3 15h18M9 4v16\"/>",
        ["pivot"] = "<path d=\"M4 7h11l-3-3M20 17H9l3 3\"/><rect x=\"4\" y=\"11\" width=\"6\" height=\"6\" rx=\"1\"/>",
        ["trend-up"] = "<path d=\"M3 17l6-6 4 4 8-8\"/><path d=\"M15 7h6v6\"/>",
        ["trend-down"] = "<path d=\"M3 7l6 6 4-4 8 8\"/><path d=\"M15 17h6v-6\"/>",
        ["sparkles"] = "<path d=\"M12 3l1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8L12 3z\"/><path d=\"M19 15l.9 2.1L22 18l-2.1.9L19 21l-.9-2.1L16 18l2.1-.9L19 15z\"/>",
        ["layers"] = "<path d=\"M12 3l9 5-9 5-9-5 9-5z\"/><path d=\"M3 13l9 5 9-5\"/><path d=\"M3 17l9 5 9-5\"/>",
        ["database"] = "<ellipse cx=\"12\" cy=\"5\" rx=\"8\" ry=\"3\"/><path d=\"M4 5v7c0 1.7 3.6 3 8 3s8-1.3 8-3V5\"/><path d=\"M4 12v7c0 1.7 3.6 3 8 3s8-1.3 8-3v-7\"/>",
        ["clock"] = "<circle cx=\"12\" cy=\"12\" r=\"9\"/><path d=\"M12 7v5l3 2\"/>",
        ["alert"] = "<path d=\"M12 3l10 18H2L12 3z\"/><path d=\"M12 9v5M12 17h.01\"/>",
        ["filter"] = "<path d=\"M3 5h18l-7 8v5l-4 2v-7L3 5z\"/>",
        ["sun"] = "<circle cx=\"12\" cy=\"12\" r=\"4\"/><path d=\"M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4\"/>",
        ["moon"] = "<path d=\"M20 14.5A8.5 8.5 0 019.5 4 8.5 8.5 0 1020 14.5z\"/>",
        ["shield"] = "<path d=\"M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6l8-3z\"/><path d=\"M9 12l2 2 4-4\"/>",
        ["refresh"] = "<path d=\"M20 12a8 8 0 10-2.3 5.7\"/><path d=\"M20 4v5h-5\"/>",
        ["x"] = "<path d=\"M6 6l12 12M18 6L6 18\"/>",
        ["plus"] = "<path d=\"M12 5v14M5 12h14\"/>",
        ["minus"] = "<path d=\"M5 12h14\"/>",
        ["check"] = "<path d=\"M5 12l5 5 9-9\"/>",
        ["chevron-right"] = "<path d=\"M9 5l7 7-7 7\"/>",
        ["chevron-down"] = "<path d=\"M6 9l6 6 6-6\"/>",
        ["chevron-left"] = "<path d=\"M15 5l-7 7 7 7\"/>",
        ["search"] = "<circle cx=\"11\" cy=\"11\" r=\"7\"/><path d=\"M20 20l-3.5-3.5\"/>",
        ["bookmark"] = "<path d=\"M6 3h12v18l-6-4-6 4V3z\"/>",
        ["star"] = "<path d=\"M12 3l2.8 5.7 6.2.9-4.5 4.4 1.1 6.2L12 17.3 6.4 20.2l1.1-6.2L3 9.6l6.2-.9L12 3z\"/>",
        ["info"] = "<circle cx=\"12\" cy=\"12\" r=\"9\"/><path d=\"M12 11v5M12 8h.01\"/>",
        ["sliders"] = "<path d=\"M4 6h10M18 6h2M4 12h2M10 12h10M4 18h10M18 18h2\"/><circle cx=\"16\" cy=\"6\" r=\"2\"/><circle cx=\"8\" cy=\"12\" r=\"2\"/><circle cx=\"16\" cy=\"18\" r=\"2\"/>",
        ["target"] = "<circle cx=\"12\" cy=\"12\" r=\"9\"/><circle cx=\"12\" cy=\"12\" r=\"5\"/><circle cx=\"12\" cy=\"12\" r=\"1\"/>",
        ["pie"] = "<path d=\"M12 3a9 9 0 109 9h-9V3z\"/><path d=\"M15 3.5A9 9 0 0120.5 9H15V3.5z\"/>",
        ["file"] = "<path d=\"M6 3h8l4 4v14H6V3z\"/><path d=\"M14 3v4h4\"/>",
        ["globe"] = "<circle cx=\"12\" cy=\"12\" r=\"9\"/><path d=\"M3 12h18M12 3c3 3 3 15 0 18M12 3c-3 3-3 15 0 18\"/>",
        ["arrow-left"] = "<path d=\"M19 12H5M11 6l-6 6 6 6\"/>",
        ["arrow-right"] = "<path d=\"M5 12h14M13 6l6 6-6 6\"/>",
        ["arrow-up-right"] = "<path d=\"M7 17L17 7M9.5 7H17v7.5\"/>",
        ["arrow-down-right"] = "<path d=\"M7 7l10 10M17 9.5V17H9.5\"/>",
        ["edit"] = "<path d=\"M4 20h4L19 9l-4-4L4 16z\"/><path d=\"M13.5 6.5l4 4\"/>",
        ["more"] = "<circle cx=\"5\" cy=\"12\" r=\"1\"/><circle cx=\"12\" cy=\"12\" r=\"1\"/><circle cx=\"19\" cy=\"12\" r=\"1\"/>",
        ["sort"] = "<path d=\"M8 5v14m0 0l-3-3m3 3l3-3M16 19V5m0 0l-3 3m3-3l3 3\"/>",
        ["trash"] = "<path d=\"M3.5 6.2h17M9 6.2V4.3h6v1.9M6.3 6.2l1 14h9.4l1-14M10 10.5v5.6M14 10.5v5.6\"/>",
        ["copy"] = "<rect x=\"8\" y=\"8\" width=\"12\" height=\"12\" rx=\"2\"/><path d=\"M16 8V6a2 2 0 00-2-2H6a2 2 0 00-2 2v8a2 2 0 002 2h2\"/>",
        ["eye"] = "<path d=\"M2 12s4-7 10-7 10 7 10 7-4 7-10 7-10-7-10-7z\"/><circle cx=\"12\" cy=\"12\" r=\"3\"/>",
    };

    public static IEnumerable<string> Names => Icons.Keys;

    public static string BuildCss()
    {
        var sb = new StringBuilder();
        sb.AppendLine("/* generated icon set (CSS masks with base64 SVG); all icons are 24x24 line icons */");
        sb.AppendLine(".app-icon {");
        sb.AppendLine("  display: inline-block;");
        sb.AppendLine("  width: 1em;");
        sb.AppendLine("  height: 1em;");
        sb.AppendLine("  flex: 0 0 auto;");
        sb.AppendLine("  vertical-align: -0.125em;");
        sb.AppendLine("  background-color: currentColor;");
        sb.AppendLine("  -webkit-mask-repeat: no-repeat;");
        sb.AppendLine("  -webkit-mask-position: center;");
        sb.AppendLine("  -webkit-mask-size: contain;");
        sb.AppendLine("  mask-repeat: no-repeat;");
        sb.AppendLine("  mask-position: center;");
        sb.AppendLine("  mask-size: contain;");
        sb.AppendLine("}");
        sb.AppendLine();
        foreach (var pair in Icons)
        {
            string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"#000\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\">" + pair.Value + "</svg>";
            string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
            string url = "url(\"data:image/svg+xml;base64," + b64 + "\")";
            sb.Append(".ai-").Append(pair.Key).Append(" { -webkit-mask-image: ").Append(url).Append("; mask-image: ").Append(url).Append("; }\n");
        }
        return sb.ToString();
    }
}
