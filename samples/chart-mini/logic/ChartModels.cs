using System.Collections.Generic;

namespace ChartMini;

/// <summary>One data series; public members are serialized by the C# runtime toPlain().</summary>
public sealed record ChartSeriesView(string Name, string Color, List<double> Values);

/// <summary>Plain chart payload normalized by Templates/awa2wx-canvas.js.</summary>
public sealed class ChartPayload
{
    public string Kind { get; set; } = "bar";
    public List<string> Categories { get; set; } = new List<string>();
    public List<ChartSeriesView> Series { get; set; } = new List<ChartSeriesView>();
    public List<string> Labels { get; set; } = new List<string>();
    public List<double> Values { get; set; } = new List<double>();
    public bool ShowLegend { get; set; } = true;
}
