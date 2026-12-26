using System;
using AwaLens;
using AwaLens.Core;

namespace AwaLensStore;

/// <summary>
/// Minimal page controller for the real LensStore sample.
/// Instantiates the unmodified upstream AwaLens.LensStore and exposes a few derived values.
/// All store logic is performed by the upstream LensStore.cs / LensStore.Trend.cs sources.
/// </summary>
public sealed class LensStorePage
{
    private readonly LensStore _store;

    public LensStorePage()
    {
        _store = new LensStore();
    }

    public string PageTitle => "AwaLens LensStore";

    /// <summary>Shared live store exposed to custom components via live object props (<c>Store="Store"</c>).</summary>
    public LensStore Store => _store;

    public string RowSummary => _store.RowCount + " rows x " + _store.ColumnCount + " cols";

    public string DataName => _store.Data.Value.Name;

    public string FilterSummary => _store.FilterSummary;

    public string VisibleSummary => _store.VisibleRowCount + " visible rows";

    public string PivotHeader => _store.BuildPivotCsv().Split('\n')[0];

    public string TrendTitle => _store.TrendResult.Value.Title;

    public void FilterEast()
    {
        _store.AddFilter(new FilterCondition("区域", FilterOperator.Equals, "华东"));
    }

    public void ClearFilters()
    {
        _store.ClearFilters();
    }
}
