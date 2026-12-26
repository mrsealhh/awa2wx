# Upstream AwaLens LensStore + AwaLens.Core sources (MIT)

- Source repository: <https://github.com/mrsealhh/awa-lens> (local checkout `F:\gitlab\awa-lens`)
- Upstream commit: `0744bff2ccee1da334dd51e5c79a1b310fc5b189` (`0744bff`, 2026-12-25)
- Upstream license: MIT — [`LICENSE`](LICENSE) is a byte-identical copy of the upstream repository root `LICENSE` (SHA-256 `6594B52D786C32FE19EC484352F2CA6A209217519B7DBE429945B690EF555A6D`), and the repository-level [`THIRD-PARTY-NOTICES.md`](../../../THIRD-PARTY-NOTICES.md).

## Copied files (byte-identical to upstream at the commit above)

Verified by SHA-256 against the files in `F:\gitlab\awa-lens` at commit `0744bff...`; all are LF line endings with no BOM, exactly as stored in upstream.

| Sample path (`logic/...`) | Upstream path | SHA-256 |
| --- | --- | --- |
| `AwaLens/Core/Contracts.cs` | `src/AwaLens.Core/Contracts.cs` | `897B4A199D7DF43BFBF1EA5DB1D1330BF45754369D186C30F9284F2CEAD353CC` |
| `AwaLens/Core/TimeSeriesContracts.cs` | `src/AwaLens.Core/TimeSeriesContracts.cs` | `8A85A673A3EF2468898E9E41E563666F1FF690EC7642D2BB8AAADE5315AA369B` |
| `AwaLens/Core/Internal/CellParsers.cs` | `src/AwaLens.Core/Internal/CellParsers.cs` | `BAF507BB663B2B6D01EDAFBE826BEA1E69350006AC4F575FC39479903212DB47` |
| `AwaLens/Core/Internal/CsvParser.cs` | `src/AwaLens.Core/Internal/CsvParser.cs` | `88960D919E7764BD0CD2CC85811E02B5680AA1CCBFE3F47E3078419C224DE5FA` |
| `AwaLens/Core/Internal/CsvImportImpl.cs` | `src/AwaLens.Core/Internal/CsvImportImpl.cs` | `CFC1B41060DEAE6C8916D5ACAA878C85823A506A0DDC7A48C80E76F67CAFDC4B` |
| `AwaLens/Core/Internal/LensTextImpl.cs` | `src/AwaLens.Core/Internal/LensTextImpl.cs` | `B2CC37C8FC04DEF266A3F3A6213011CD3D17240E00336B242B1727483CF5588D` |
| `AwaLens/Core/Internal/DatasetBuilder.cs` | `src/AwaLens.Core/Internal/DatasetBuilder.cs` | `F945B61DD6535C822C230BA866A91509A3CC7DDA46549F4A452FCD4971194DEA` |
| `AwaLens/Core/Internal/QueryImpl.cs` | `src/AwaLens.Core/Internal/QueryImpl.cs` | `44B907555C006E37A43B7D3E15E7365C6F33F03697E5CB582A5806A632021838` |
| `AwaLens/Core/Internal/InsightsBuilder.cs` | `src/AwaLens.Core/Internal/InsightsBuilder.cs` | `D432ECD76828ABEFF3484A34C8B342101D8A46619CEA9A3FA3D4030941A99194` |
| `AwaLens/Core/Internal/TimeSeriesImpl.cs` | `src/AwaLens.Core/Internal/TimeSeriesImpl.cs` | `BF8CF993C6AFE7A4BDF4384483A162C5FE6CE5EE8F821C508AAFE49D971FE5A8` |
| `AwaLens/Core/Internal/TimeSeriesMathImpl.cs` | `src/AwaLens.Core/Internal/TimeSeriesMathImpl.cs` | `10524D48A400D06400F5D759A69710BCB621F8DD1E84C5BAF76EFEDBE53015DE` |
| `AwaLens/LensStore.cs` | `src/AwaLens/LensStore.cs` | `24764EB1B14B738A24737E14B1987B02850265C7ED5DCBE8B0FBD6ED8878A46F` |
| `AwaLens/LensStore.Trend.cs` | `src/AwaLens/LensStore.Trend.cs` | `C2AE22EF75B5031DA8CB4C0B2EC2C9CBD704C2E792D6B7916C95FBD832F087A9` |
| `components/FilterBar.awaui` | `src/AwaLens/Components/FilterBar.awaui` | `5EA6889C569FEC5546828D73541CBDABDA862D018E2BBDAE8DFAFF0C0CDA25C1` |

**Modifications to copied files: none.** Every file above is an exact byte copy (verified by SHA-256); no `#if`, no partial rewrites, no formatting or encoding changes. The 11 `AwaLens.Core` files are also the same unmodified sources copied in `samples/awalens-logic-mini/logic/AwaLens/Core/`.

## Adapters / local files (not upstream)

| Sample file | Why it exists |
| --- | --- |
| `logic/AwaLensSamples.cs` | Copied from `samples/awalens-logic-mini/logic/AwaLensSamples.cs`. Replaces upstream `Internal/SampleCatalog.cs` only (reflection + embedded resource streams are outside the C# subset). Keeps the same internal surface (`Samples`, `SampleInfo(id)`, `LoadSample(id)`) and feeds verbatim `orders.csv` (620 rows) and `saas.csv` (72 rows) literals into the real upstream `CsvParser` → `CsvImportImpl.ParseWithInfo` → `DatasetBuilder.Build` pipeline. |
| `logic/StubWorkbook.cs` | Minimal stand-in for upstream `Internal/Workbook*.cs` + `LensWorkbook.cs`: declares `WorkbookFormat`, `WorkbookImportException` and `LensWorkbook` with `MaxBytes`, `DetectFormat` returning `Csv`, and `Parse` throwing `WorkbookImportException("stub")`. Allows unmodified `LensStore.ImportBytes` to compile and fail gracefully; real XLSX/XLS/CSV byte parsing is not implemented. |
| `logic/LensStorePage.cs` | Minimal AwAUI page controller (new code, not upstream) that constructs `AwaLens.LensStore`, exposes `Store` for the live child binding, and exposes row/visible/filter/pivot/trend summary values plus `FilterEast`/`ClearFilters`. |
| `pages/Store.awaui`, `styles/theme.css`, `styles/page.wxss` | Minimal page markup/styles; page styles copied from `samples/awalens-logic-mini`, with local preview styles for `.filter-*`/`.picker-*` component classes added (not upstream copies). The markup renders the unmodified upstream `<FilterBar Store="Store" />`. |

## How `expected.json` was generated

`expected.json` was produced by a temporary `.NET 10` harness **outside this repository** (`%TEMP%\awalens-store-harness`, not committed):

1. `Harness.csproj` targets `net10.0`, references upstream `F:\gitlab\awa-lens\src\AwaLens.Core\AwaLens.Core.csproj` at commit `0744bff...`, adds `PackageReference Include="AwAUI" Version="0.3.8"` (for `State<T>`/`Reactive`), and links the **real upstream** `F:\gitlab\awa-lens\src\AwaLens\LensStore.cs` and `LensStore.Trend.cs` directly as `<Compile Include=... Link=... />` (not the sample copies, though they are byte-identical).
2. `Program.cs` drives the same workflow sequence as `samples/awalens-store-mini/verify.js` against a real `AwaLens.LensStore`;
3. For each step it snapshots structured fields with `System.Text.Json` (indented, `UnsafeRelaxedJsonEscaping`, UTF-8 no BOM): row/column counts, quality, normalized dataset id (`custom-<id>` for imported data), filter summary/visibility, pivot config/row keys/column keys/filtered row count/grand total/group count/CSV, rows CSV length and header, `TablePage` metadata and first row indices, trend snapshot metadata/first labels/first 3 line values, saved view info, normalized toast (`<ms>` for parse timing), import error, dark flag;
4. It records `upstreamCommit` and the ordered scenario list (23 scenarios: `initial`, `filterEast`, `searchOne`, `sortedFirstColumn`, `pivotAverage`, `pivotChanged`, `viewSaved`, `viewApplied`, `trendWeek`, `trendMonth`, `trendAuto`, `trendQuick5`, `trendReset`, `trendZoom`, `trendAverage`, `trendMinMax`, `trendZScore`, `trendPeriods`, `trendPeriodAdded`, `importCsv`, `importCsvEmpty`, `loadSaas`, `loadOrdersSilent`).
5. `verify.js` runs the identical sequence on the awa2wx-compiled module and compares recursively. Numbers compare with tolerance (absolute 1e-6 plus relative 1e-9); strings/booleans/arrays match exactly. Timing fields, dataset GUIDs, raw JSON float printing, and the stubbed `ImportBytes` path are intentionally excluded from parity; Node adds dedicated assertions for `ImportBytes` (stub returns `false` with `ImportError = "stub"`) and preferences persistence.

The harness is not committed. To regenerate, create a `net10.0` console project as above and run the scenario sequence, serializing the same snapshot keys; scenario names/keys must stay in sync with `samples/awalens-store-mini/verify.js`.

## Compiler/runtime requirements exercised

Upstream `LensStore.cs`/`LensStore.Trend.cs` are uncompiled test material for several awa2wx features fixed in main up to `fa46629` (v0.13.0): lazy static initialization order, pattern bindings (`is not { } v`), multiple catch clauses and rethrow, enum typedefs + `Enum.IsDefined`, `List<T>` collection initializers, and **arity-based method overload dispatch** (`LoadSample(string)` / `LoadSample(string, bool)` declared by upstream `LensStore`). Same-arity method overloads are still rejected by the compiler.

The v0.14 live-binding feature additionally compiles the unmodified upstream `components/FilterBar.awaui` (`@namespace AwaLens.Components`, nested-quote shorthand calls such as `@PickerClass("col")`, `@code` records, `[State]` wrapper, `Store.*` template expressions wrapped as `__tpl_*`/`__loop_*`), emits `store="__awa2wx_live__:Store"` for the live C# object prop, resolves that token to the page's actual `LensStore` instance at runtime (never a JSON copy), and refreshes active hosts through `State<T>` dependency tracking. See `README.md` and `tests/Awa2Wx.Tests/V014LiveBindingTests.cs`.
