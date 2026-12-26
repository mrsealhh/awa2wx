# awalens-logic-mini — real AwaLens.Core logic, compiled by awa2wx

This sample proves that awa2wx compiles **real, unmodified `AwaLens.Core` business logic (MIT)** to JavaScript and preserves `.NET` behavior. It is not a hand-written JS reimplementation: the page controller, CSV parser, dataset builder, profiler, insight engine, filter/pivot/export engine and time-series engine are all C# sources compiled by awa2wx into `generated/csharp.js`.

## What is copied from upstream

Source: <https://github.com/mrsealhh/awa-lens> at commit `0744bff2ccee1da334dd51e5c79a1b310fc5b189` (LICENSE copied to [`logic/AwaLens/LICENSE`](logic/AwaLens/LICENSE); details and hashes in [`logic/UPSTREAM.md`](logic/UPSTREAM.md)).

**Byte-identical upstream files** (no edits, namespaces preserved: `AwaLens.Core`):

| File | Role exercised |
| --- | --- |
| `logic/AwaLens/Core/Contracts.cs` | Public contracts (`LensDataset`, `ColumnProfile`, `PivotResult`, `LensCsv`, `LensQuery`, `LensText`, `LensCatalog`, enums/records) |
| `logic/AwaLens/Core/Internal/CellParsers.cs` | Cell text → bool/int/double/date parsing (`DateTime.TryParseExact` format table, currency/thousands handling) |
| `logic/AwaLens/Core/Internal/CsvParser.cs` | RFC 4180 tolerant CSV tokenizer, delimiter auto-detection, header dedupe/cleanup, row warnings |
| `logic/AwaLens/Core/Internal/CsvImportImpl.cs` | `LensCsv.Parse` entry: BOM strip, limits, `CsvImportException`, `DatasetBuilder` hand-off |
| `logic/AwaLens/Core/Internal/LensTextImpl.cs` | `Number` / `Compact` / `Percent` formatting |
| `logic/AwaLens/Core/Internal/DatasetBuilder.cs` | Column type inference, profiles, 12-bucket histograms, top values, duplicates, quality score |
| `logic/AwaLens/Core/Internal/InsightsBuilder.cs` | Automatic insight cards (missing/dup merge, trend, concentration, IQR outliers, correlation, summary) |
| `logic/AwaLens/Core/Internal/QueryImpl.cs` | Filter evaluation, pivot aggregation (all aggregates, date grains), CSV/JSON export, suggestions |
| `logic/AwaLens/Core/TimeSeriesContracts.cs` | `TimeSeriesSource`, `TimeSeriesConfig`, `TimeSeriesMath`, period-comparison contracts |
| `logic/AwaLens/Core/Internal/TimeSeriesImpl.cs` | `TryBuild`, grain auto-selection/coarsening, bucketed `Query`, multi-period `ComparePeriods` |
| `logic/AwaLens/Core/Internal/TimeSeriesMathImpl.cs` | Min-Max/Z-Score normalize, Pearson, overlap, pairwise `Compare` |

**Adapters (not upstream, documented in `UPSTREAM.md`):**

- `logic/AwaLensSamples.cs` — replaces only `Internal/SampleCatalog.cs` (upstream uses reflection + embedded resource streams, outside the C# subset). It embeds the exact upstream `orders.csv` (620 rows) and `saas.csv` (72 rows) text as literals and calls the **real** `CsvImportImpl.ParseWithInfo` → `CsvParser` → `DatasetBuilder` pipeline. `weather`/`live` datasets are not embedded (would add ~195 KB of literal CSV and are not needed for the return path).
- `logic/LensLogicPage.cs` — sample page controller using only public `AwaLens.Core` APIs, so the same file runs against the real upstream .NET project to generate `expected.json`.
- `pages/Logic.awaui`, `styles/theme.css`, `styles/page.wxss` — minimal mobile page with three `<Chart>` tags (pivot bar, column pie, trend line), pivot table loops, insight/profile loops and region filter chips.

## Pipeline exercised

On load the page calls `LensCatalog.LoadSample("orders")` and `LoadSample("saas")`, plus a direct `LensCsv.Parse(...)` with a quoted field and a missing numeric cell, and catches the `CsvImportException` thrown by `LensCsv.Parse("   ")`.

For the active dataset the public view members are computed by real upstream code:

- **Import/profile/insights:** `CsvParser` (auto delimiter/quotes), `CellParsers` (dates, currency, booleans, ints/decimals), `DatasetBuilder` (kinds, `ColumnProfile` top values / histograms / stats / flags, duplicate detection, quality score), `InsightsBuilder` (missing/duplicate merged card, trend insight, concentration, IQR outliers, correlation/summary).
- **Query:** `LensQuery.FilterRows`, `LensQuery.Pivot` with every aggregate (`Sum → Average → Count → Min → Max` via `NextAggregate`), `PivotToCsv`, `PivotToJson`, `ExportRowsCsv(limit: 3)`, `SuggestRowColumns`, `SuggestMeasureColumns`.
- **Text:** `LensText.Number/Compact/Percent/KindLabel/AggregateLabel/OperatorLabel/GrainLabel/OperatorsFor/AggregatesFor`.
- **Time series:** `TimeSeriesSource.TryBuild`, `TimeSeriesResult Query` (orders: Daily grain 2025-06-01..13 with two metrics; saas: Auto → Month grain 2025-01..06), `TimeSeriesMath.Normalize(MinMax)`, `Pearson`, `Overlap`, `Compare`, and `ComparePeriods` (Relative align, date-only period ends including the full day).

Interactions: `ShowOrders`, `ShowSaas`, `SelectRegion('华东')` (via WXML `data-evt` dataset dispatch), `ClearFilter`, `NextAggregate`.

## Parity with .NET

`expected.json` was generated **from the real upstream `AwaLens.Core` project on .NET** (temporary harness outside the repo; see `logic/UPSTREAM.md`). It contains six scenarios × 32 view members: initial orders, filtered East orders, orders with Average aggregate, saas, saas filtered East + Average, and back to orders. `verify.js` executes the compiled page via a `Page()` stub, drives the same six event scenarios, and `deepStrictEqual`s every view member against the fixture. It also checks:

- compiled module exports the real upstream types (`CsvParser`, `CellParsers`, `DatasetBuilder`, `InsightsBuilder`, `QueryImpl`, `LensTextImpl`, `TimeSeriesImpl`, `TimeSeriesMathImpl`, …) and directly calls `CsvParser.ParseTable` on a quoted semicolon CSV;
- generated WXML, `usingComponents` (`awa-chart`), theme tokens, dynamic CSS classes, no surviving `@` directives;
- no handwritten JS in the sample (only `verify.js`);
- chart payloads render through the generated `awa2wx-canvas.js` (5 bars, 5 pie slices, 26 line points).

## Build & verify

```powershell
# from repo root
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-logic-mini --out artifacts/awalens-logic
node samples/awalens-logic-mini/verify.js artifacts/awalens-logic/miniprogram
# preview (optional): artifacts/awalens-logic/preview/index.html
```

## Honest gaps / notes

- **Not copied:** `Internal/SampleCatalog.cs` (replaced by literal-CSV adapter), `Internal/Workbook*.cs` + `LensWorkbook.cs` (XLSX/XLS/CFB binary parsing + file IO), and everything outside `src/AwaLens.Core` (AwAUI views/platform services). `weather`/`live` sample datasets are omitted from the adapter.
- **Sample code is not upstream:** `LensLogicPage.cs` is new glue; all domain logic it invokes is upstream. `LensLogicPage.TrendChart` rounds plotted values with `Math.Round(v, 2)` because .NET `Array.Sort` is unstable for equal timestamps while the JS sort is stable, producing last-bit floating-point sum differences (~1e-13) that would make raw chart floats non-portable; the displayed/exported stats and similarity values still match .NET.
- **Runtime semantic notes (documented in `docs/csharp-subset.md`):** `DateTime.Ticks` floors sub-second ticks to a 128-tick grid at modern dates so range endpoints like `AddDays(1).AddTicks(-1)` stay below the next boundary; `List<T>.AsReadOnly()` returns a live read-only view over the backing array (not a copy); `Math.Round` keeps the runtime's decade-eps midpoint heuristic (values within ~1e-9 of a midpoint round as midpoint, unlike .NET's exact binary behavior); `Dictionary`/`HashSet` value-key support covers `DateTime`/`DateTimeOffset`/`DateOnly`/`TimeOnly`/`TimeSpan` (other custom value types still compare by reference); `ArgumentNullException.ThrowIfNull` maps to `__cs.throwIfNull`; string `Trim*/Trim` char args are supported.
- **Sample data size:** embedding upstream `orders.csv` as a verbatim C# literal keeps the generated JS around 700 KB (still tiny for a mini program); parser/query performance on 620 rows is instant in Node and should be fine on device, though not benchmarked in WeChat DevTools here.
