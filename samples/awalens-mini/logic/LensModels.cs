using System;
using System.Collections.Generic;
using System.Linq;

namespace AwaLensMini;

public sealed class SampleView
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Badge { get; set; }
    public string Accent { get; set; }
    public string RowsText { get; set; }
    public string ColsText { get; set; }
    public string ChipClass { get; set; }
}

public sealed class InsightView
{
    public string Id { get; set; }
    public string Title { get; set; }
    public string Detail { get; set; }
    public string Icon { get; set; }
    public string Tone { get; set; }
    public string ToneClass { get; set; }
    public string IconClass { get; set; }
    public string TagClass { get; set; }
    public string Tag { get; set; }
}

public sealed class BarView
{
    public string Style { get; set; }
}

public sealed class ProfileView
{
    public int Index { get; set; }
    public string Name { get; set; }
    public string KindLabel { get; set; }
    public string KindClass { get; set; }
    public string RangeText { get; set; }
    public string StatsKey { get; set; }
    public string StatsText { get; set; }
    public string UniqueText { get; set; }
    public string MissingText { get; set; }
    public bool MissingOk { get; set; }
    public List<double> Histogram { get; set; } = new();
    public List<string> Flags { get; set; } = new();

    public string MissingClass => MissingOk ? "stat-v stat-ok" : "stat-v stat-warn";
    public bool HasRange => !string.IsNullOrEmpty(RangeText);
    public bool HasStats => !string.IsNullOrEmpty(StatsText);
    public bool HasFlags => Flags.Count > 0;

    public List<BarView> Bars
    {
        get
        {
            var list = new List<BarView>();
            for (int i = 0; i < Histogram.Count; i++)
            {
                double h = Math.Clamp(Histogram[i], 6.0, 100.0);
                string color = i % 2 == 1 ? "var(--histo-b)" : "var(--histo-a)";
                list.Add(new BarView { Style = "height:" + h.ToString("0.0") + "%;background:" + color });
            }
            return list;
        }
    }
}

public sealed class DatasetView
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public string Badge { get; set; }
    public string Accent { get; set; }
    public string RowsText { get; set; }
    public string ColsText { get; set; }
    public string SizeText { get; set; }
    public int QualityScore { get; set; }
    public string QualityLabel { get; set; }
    public string QualityTone { get; set; }
    public string RingClass { get; set; }
    public string QualitySummary { get; set; }
    public string QualityFoot { get; set; }
    public int ParseWarnings { get; set; }
    public string ParseWarningsText { get; set; }
    public int TotalRows { get; set; }
    public List<string> Columns { get; set; } = new();
    public List<string> Kinds { get; set; } = new();
    public List<bool> Numeric { get; set; } = new();
    public List<InsightView> Insights { get; set; } = new();
    public List<ProfileView> Profiles { get; set; } = new();
    // Internal (not public) => excluded from __view/toPlain; keeps setData payload small while C# logic can read rows.
    internal List<List<string>> Rows { get; set; } = new();
}

public sealed class SnapshotRoot
{
    public List<SampleView> Samples { get; set; } = new();
    public List<DatasetView> Datasets { get; set; } = new();
}

public sealed class TableColumnView
{
    public string Name { get; set; }
    public string Cls { get; set; }
}

public sealed class TableCellView
{
    public string Text { get; set; }
    public string Cls { get; set; }
}

public sealed class TableRowView
{
    public int Index { get; set; }
    public List<TableCellView> Cells { get; set; } = new();
}

public sealed class TableView
{
    public List<TableColumnView> Columns { get; set; } = new();
    public List<TableRowView> Rows { get; set; } = new();
    public string Summary { get; set; }
    public string Hint { get; set; }
}
