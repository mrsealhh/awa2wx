# AwAUI Charts → awa2wx Canvas 2D

awa2wx accepts AwAUI-style chart tags and lowers them to the built-in `awa-chart` component (`templates/awa2wx-canvas.js`), in addition to the existing `<Chart Data="..." Kind="..." />` tag.

```awaui
<PieChart Slices="@BuildPieSlices(pv)" Width="520" Height="320" InnerRadiusRatio="0.58f"
          ShowSliceLabels="false" ShowLegend="true" UsePortalTooltip="true"
          Padding="@(new ChartPadding(10f))" />
<LineChart Series="@BuildLineSeries(pv)" XLabels="@ChartCategories(pv)" Width="620" Height="320"
           Smooth="false" ShowGridLines="true" ShowCrosshair="true" UsePortalTooltip="true" />
<BarChart Series="@BuildBarSeries(pv)" Categories="@ChartCategories(pv)" Width="620" Height="320"
          ShowGridLines="true" ShowValueLabels="false" UsePortalTooltip="true" CornerRadius="3f" />
```

Supported C# model subset (`AwAUI` / `AwAUI.Charts` prelude stubs):

- `AwAUI.Color.FromRgb`, `FromRgba`, `Parse`, `Black`, `White`, `Transparent` (lowered to CSS color strings).
- `AwAUI.Charts.PieSlice` (`Label`, `Value`, `Color`; `(label, value[, color])` and object initializers).
- `AwAUI.Charts.ChartSeries` (`Name`, `Color`, `Points`, `IsVisible`, `StrokeWidth`, `ShowArea`, `AreaOpacity`, `ShowMarkers`, `MarkerRadius`; `(name, IEnumerable<double>[, color])` and `(name, IReadOnlyList<ChartPoint>[, color])`).
- `AwAUI.Charts.ChartPoint` (`X`, `Y`, `Label`, `Tag`).
- `AwAUI.Charts.ChartPadding` (`(all)`, `(horizontal, vertical)`, `(left, top, right, bottom)`).

Attribute mapping:

| Tag | Supported attributes | Notes |
| --- | --- | --- |
| `PieChart` | `Slices`, `Width`, `Height`, `InnerRadiusRatio`, `ShowSliceLabels`, `ShowLegend`, `Padding`, `UsePortalTooltip`, `@ontap` | `InnerRadiusRatio > 0` renders a donut; `Width` is responsive (`width:100%`); default height 300. |
| `LineChart` | `Series`, `XLabels`, `Width`, `Height`, `Smooth`, `ShowGridLines`, `ShowCrosshair`, `UsePortalTooltip`, `ShowLegend`, `MaxRenderPoints`, `Padding`, `@ontap` | `ChartSeries.Points` become line values; `XLabels` become category labels. |
| `BarChart` | `Series`, `Categories`, `Width`, `Height`, `ShowGridLines`, `ShowValueLabels`, `UsePortalTooltip`, `CornerRadius`, `ShowLegend`, `Padding`, `@ontap` | Multi-series grouped bars with per-series colors; rounded bars when the canvas supports `arcTo`. |

Honest limitations (accepted but no-op or best-effort):

- `ShowSliceLabels` is accepted and passed to the payload, but slice text labels are not drawn.
- `UsePortalTooltip` is accepted; tooltips use the native canvas overlay on tap (no DOM portal in mini programs).
- `Smooth` is accepted and passed to the payload; lines are drawn straight.
- `ShowCrosshair` is accepted and passed to the payload; no crosshair is drawn.
- `MaxRenderPoints` is accepted and passed to the payload; no decimation is applied.
- `Width` is accepted/validated but charts stay responsive (`width:100%`); only `Height` is emitted to the element.
- `Padding` supports a numeric value or `ChartPadding`; `BarChart`/`LineChart` axis labels assume the built-in margin unless padding is explicitly supplied.
- `<DonutChart>` is not an AwAUI control; use `<PieChart InnerRadiusRatio="0.56" />`. Other AwAUI chart controls (`ScatterChart`, `CandlestickChart`, `RadarChart`, ...) fail with a clear diagnostic.
- The prelude is intentionally a model subset, not the full `AwAUI.Charts` library: rendering, viewport/zoom, sync groups, hit-test events, and chart control classes are not emulated in C#.
