# Upstream AwaLens.Core sources (MIT)

- Source repository: <https://github.com/mrsealhh/awa-lens> (local checkout `F:\gitlab\awa-lens`)
- Upstream commit: `0744bff2ccee1da334dd51e5c79a1b310fc5b189` (`0744bff`, 2026-12-25)
- Upstream license: MIT — see [`LICENSE`](LICENSE) (copied verbatim from the upstream repository root) and the repository-level [`THIRD-PARTY-NOTICES.md`](../../../THIRD-PARTY-NOTICES.md).

## Copied files (byte-identical to upstream at the commit above)

| Sample path (`logic/AwaLens/Core/...`) | Upstream path (`src/AwaLens.Core/...`) | SHA-256 (first 16 hex) |
| --- | --- | --- |
| `Contracts.cs` | `Contracts.cs` | `897B4A199D7DF43B` |
| `TimeSeriesContracts.cs` | `TimeSeriesContracts.cs` | `8A85A673A3EF2468` |
| `Internal/CellParsers.cs` | `Internal/CellParsers.cs` | `BAF507BB663B2B6D` |
| `Internal/CsvParser.cs` | `Internal/CsvParser.cs` | `88960D919E7764BD` |
| `Internal/CsvImportImpl.cs` | `Internal/CsvImportImpl.cs` | `CFC1B41060DEAE6C` |
| `Internal/LensTextImpl.cs` | `Internal/LensTextImpl.cs` | `B2CC37C8FC04DEF2` |
| `Internal/DatasetBuilder.cs` | `Internal/DatasetBuilder.cs` | `F945B61DD6535C82` |
| `Internal/QueryImpl.cs` | `Internal/QueryImpl.cs` | `44B907555C006E37` |
| `Internal/InsightsBuilder.cs` | `Internal/InsightsBuilder.cs` | `D432ECD76828ABEF` |
| `Internal/TimeSeriesImpl.cs` | `Internal/TimeSeriesImpl.cs` | `BF8CF993C6AFE7A4` |
| `Internal/TimeSeriesMathImpl.cs` | `Internal/TimeSeriesMathImpl.cs` | `10524D48A400D064` |

**Modifications to copied files: none.** Every file above is an exact byte copy (verified by SHA-256); no `#if`, no partial rewrites, no formatting changes.

## Adapters / replacements (not upstream)

| Sample file | Why it exists |
| --- | --- |
| `logic/AwaLensSamples.cs` | Replaces upstream `Internal/SampleCatalog.cs` only. Upstream loads `SampleData/*.csv` via `System.Reflection.Assembly.GetManifestResourceStream` + `System.IO.StreamReader` + `Lazy<T>`, which are outside the awa2wx C# subset (no reflection/stream IO). The adapter keeps the same internal surface (`Samples`, `SampleInfo(id)`, `LoadSample(id)`) and feeds verbatim string literals that are byte-identical to upstream `SampleData/orders.csv` (620 data rows) and `SampleData/saas.csv` (72 data rows) into the real upstream `CsvParser` → `CsvImportImpl.ParseWithInfo` → `DatasetBuilder.Build` pipeline. Only `orders` and `saas` are exposed; metadata (name/description/badge/accent/subtitle format) matches upstream `SampleCatalog`. |
| `logic/LensLogicPage.cs` | Sample page controller (new code, not upstream). Calls only public `AwaLens.Core` APIs (`LensCatalog`, `LensCsv`, `LensQuery`, `LensText`, `TimeSeriesSource`, `TimeSeriesMath`) so the same file compiles against both the copied sources and the real upstream project. |

## How `expected.json` was generated

`expected.json` was produced by a temporary .NET harness **outside this repository** (`%TEMP%\awalens-logic-harness`) that:

1. References the upstream project `F:\gitlab\awa-lens\src\AwaLens.Core\AwaLens.Core.csproj` at commit `0744bff...` (not the copied files).
2. Includes the sample's `logic/LensLogicPage.cs` as a linked source file.
3. Runs the same six interaction scenarios as `verify.js` (`initialOrders`, `ordersEast`, `ordersAverage`, `saas`, `saasEastAverage`, `backToOrders`) against the page instance and serializes the 32 public view members per scenario with `System.Text.Json` (indented, relaxed escaping) plus the scenario order and upstream commit id.
4. Writes the result to `samples/awalens-logic-mini/expected.json`.

The harness project is not committed. To regenerate the fixture, create a `net10.0` console project with `<ProjectReference Include="...\awa-lens\src\AwaLens.Core\AwaLens.Core.csproj" />` and `<Compile Include="...\samples\awalens-logic-mini\logic\LensLogicPage.cs" Link="LensLogicPage.cs" />`, then run the scenario sequence above (`SelectRegion("华东")`, `ClearFilter()`, `NextAggregate()`, `ShowSaas()`, `SelectRegion("华东")`, `NextAggregate()`, `ShowOrders()`) and serialize the same keys listed in `expected.json`. Scenario names and keys must match `samples/awalens-logic-mini/verify.js`.

## Compiler/runtime gaps this sample uncovered (fixed in awa2wx)

The upstream files were kept untouched; the following general compiler/runtime fixes in `src/Awa2Wx.Core` made them compile and match .NET:

- **Jagged array creation** (`new double[colCount][]`, `TimeSeriesImpl`/`TimeSeriesContracts`) — `CSharpEmitter.EmitArrayCreation`.
- **Target-typed `new(...)` for BCL value/utility types** (`DateTime minTime = new(ticks[0]);`, `TimeSeriesImpl`) — `CSharpEmitter.EmitObjectCreation` semantic path.
- **`ArgumentNullException.ThrowIfNull`** (`TimeSeriesImpl.Query` / `ComparePeriods`) — emitted as `__cs.throwIfNull`.
- **`Math.Round(x, MidpointRounding)` overload mapping** (was emitted as digits=`1`/etc. instead of rounding mode; affects `DatasetBuilder`, `InsightsBuilder`, `QueryImpl`) — `CSharpEmitter.EmitInvocation` routes 1/2/3-arg overloads to `__cs.math.Round(x, digits, mode)`.
- **`++`/`--` on array/List/dictionary element access** (`current[k]++`, `CsvParser.DetectDelimiter`) — read-modify-write IIFE via `__cs.get`/`__cs.set`.
- **`string.TrimEnd/TrimStart/Trim` character arguments** (`"N2".TrimEnd('0')`, `LensTextImpl.Number`, `CsvParser` header trim) — runtime char-set trimming.
- **`HashSet<DateTime>` / `Dictionary<DateTime,...>` value equality** (`DatasetBuilder` distinct-date count) — runtime `csValueKey` for `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`.
- **`List<T>.AsReadOnly()`** (`TimeSeriesImpl.TryBuild`) — runtime returns the live backing array view.
- **`DateTime.Ticks` range-endpoint precision** (`TimeSeriesImpl.ComparePeriods` uses `end.Date.AddDays(1).AddTicks(-1).Ticks`; JS numbers > 2^53 rounded that up to next-day 00:00) — runtime `Ticks` floors the sub-second part to a 128-tick grid inside the same second so it never crosses a boundary upward.
