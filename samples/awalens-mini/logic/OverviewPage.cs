using System;
using System.Collections.Generic;
using System.Linq;

namespace AwaLensMini;

/// <summary>
/// AwaLens mini program page controller, written in C# and compiled to JS by awa2wx.
/// This replaces the hand-written overview.page.js + awaui-mp-runtime.js used during the v0.1-v0.3 spike.
/// </summary>
public class OverviewPage
{
    private const int ProfileStep = 4;
    private const int ProfileMax = 12;
    private const int TablePageSize = 50;

    private string _activeId = "orders";
    private string _tab = "overview";
    private bool _dark = false;
    private int _profileShown = ProfileStep;
    private string _search = string.Empty;

    public string ActiveId => _activeId;
    public string Tab => _tab;
    public bool Dark => _dark;
    public string Search => _search;
    public string DarkClass => _dark ? "lens-root mp-root dark" : "lens-root mp-root";

    public List<SampleView> Samples
    {
        get
        {
            var list = new List<SampleView>();
            foreach (var s in SnapshotData.Root.Samples)
            {
                list.Add(new SampleView
                {
                    Id = s.Id,
                    Name = s.Name,
                    Badge = s.Badge,
                    Accent = s.Accent,
                    RowsText = s.RowsText,
                    ColsText = s.ColsText,
                    ChipClass = s.Id == _activeId ? "mp-chip active" : "mp-chip"
                });
            }
            return list;
        }
    }

    public DatasetView Active => FindDataset(_activeId);

    public int SnapshotRows => Active.Rows.Count;

    public List<ProfileView> Profiles
    {
        get
        {
            var list = new List<ProfileView>();
            int take = ShownProfileCount();
            for (int i = 0; i < take; i++)
            {
                list.Add(Active.Profiles[i]);
            }
            return list;
        }
    }

    public string ProfileCountText
    {
        get
        {
            int total = Active.Profiles.Count;
            int take = ShownProfileCount();
            if (take >= total)
            {
                return $"共 {total} 列字段";
            }
            if (total > ProfileMax && take >= ProfileMax)
            {
                return $"已显示 {take} / {total} 列（上限 {ProfileMax}）";
            }
            return $"已显示 {take} / {total} 列";
        }
    }

    public bool CanShowMore => ShownProfileCount() < Math.Min(Active.Profiles.Count, ProfileMax);

    public bool CanCollapse => ShownProfileCount() > ProfileStep;

    public string ShowMoreText
    {
        get
        {
            int cap = Math.Min(Active.Profiles.Count, ProfileMax);
            int add = Math.Min(ProfileStep, Math.Max(0, cap - ShownProfileCount()));
            return $"再显示 {add} 列";
        }
    }

    public TableView Table => BuildTable();

    public void SelectSample(string id)
    {
        foreach (var d in SnapshotData.Root.Datasets)
        {
            if (d.Id == id)
            {
                _activeId = id;
                _profileShown = ProfileStep;
                _search = string.Empty;
                return;
            }
        }
    }

    public void ToggleTheme()
    {
        _dark = !_dark;
    }

    public void SwitchTab(string tab)
    {
        if (tab == "overview" || tab == "table" || tab == "pivot" || tab == "trend")
        {
            _tab = tab;
        }
    }

    public void ShowMoreProfiles()
    {
        int cap = Math.Min(Active.Profiles.Count, ProfileMax);
        _profileShown = Math.Min(_profileShown + ProfileStep, cap);
    }

    public void CollapseProfiles()
    {
        _profileShown = ProfileStep;
    }

    public void OnSearchInput(string value)
    {
        _search = value ?? string.Empty;
    }

    public void ClearSearch()
    {
        _search = string.Empty;
    }

    private int ShownProfileCount()
    {
        int total = Active.Profiles.Count;
        int cap = Math.Min(total, ProfileMax);
        return Math.Min(Math.Max(_profileShown, ProfileStep), cap);
    }

    private DatasetView FindDataset(string id)
    {
        foreach (var d in SnapshotData.Root.Datasets)
        {
            if (d.Id == id)
            {
                return d;
            }
        }
        return SnapshotData.Root.Datasets[0];
    }

    private TableView BuildTable()
    {
        var table = new TableView();
        var active = Active;
        string q = _search.Trim().ToLowerInvariant();
        var matched = new List<int>();
        for (int r = 0; r < active.Rows.Count; r++)
        {
            var row = active.Rows[r];
            bool hit = q.Length == 0;
            if (!hit)
            {
                for (int c = 0; c < row.Count; c++)
                {
                    string cell = row[c];
                    if (cell != null && cell.ToLowerInvariant().Contains(q))
                    {
                        hit = true;
                        break;
                    }
                }
            }
            if (hit)
            {
                matched.Add(r);
            }
        }

        for (int ci = 0; ci < active.Columns.Count; ci++)
        {
            table.Columns.Add(new TableColumnView
            {
                Name = active.Columns[ci],
                Cls = active.Numeric[ci] ? "mp-th mp-num" : "mp-th"
            });
        }

        int displayed = Math.Min(matched.Count, TablePageSize);
        for (int m = 0; m < displayed; m++)
        {
            int r = matched[m];
            var row = active.Rows[r];
            var tr = new TableRowView { Index = r + 1 };
            for (int ci = 0; ci < active.Columns.Count; ci++)
            {
                string value = row[ci];
                bool empty = string.IsNullOrEmpty(value);
                string cls = "mp-td";
                if (active.Numeric[ci])
                {
                    cls += " mp-num";
                }
                if (empty)
                {
                    cls += " mp-empty-cell";
                }
                tr.Cells.Add(new TableCellView { Text = empty ? "—" : value, Cls = cls });
            }
            table.Rows.Add(tr);
        }

        string trimmed = _search.Trim();
        table.Summary = trimmed.Length > 0
            ? $"匹配 {matched.Count} 行 · 关键词「{trimmed}」"
            : $"快照 {active.Rows.Count} 行 · 共 {active.Columns.Count} 列";
        table.Hint = matched.Count > displayed
            ? $"显示前 {displayed} 行（共 {matched.Count} 行匹配）"
            : $"显示 {displayed} 行";
        return table;
    }
}
