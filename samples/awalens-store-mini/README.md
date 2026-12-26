# awalens-store-mini — real upstream AwaLens LensStore + FilterBar compiled by awa2wx

This sample proves that awa2wx compiles the **real, unmodified upstream `LensStore.cs` + `LensStore.Trend.cs`** and the **unmodified upstream `FilterBar.awaui` component** (MIT, together with the unmodified `AwaLens.Core` sources) to a WeChat mini program, and that the compiled store and component run in Node with `.NET` parity.

It is not a JS reimplementation: `LensStore` (state, dataset loading, filters, table paging/sorting/search, pivot, CSV/JSON export, saved views, preferences, trend snapshot, trend zoom/quick ranges/grains/aggregates/normalization/periods, CSV import) and `AwaLens.Core` are all compiled from C# by awa2wx into `generated/csharp.js`. The page exposes its live `LensStore` as `public LensStore Store => _store` and renders the real upstream component with `<FilterBar Store="Store" />`; the child component resolves that same C# instance through a live-object prop token instead of a JSON copy, and `State<T>` changes refresh both page and component views automatically.

## What is copied from upstream

Source: <https://github.com/mrsealhh/awa-lens> at commit `0744bff2ccee1da334dd51e5c79a1b310fc5b189`.

**Byte-identical upstream files** (no edits; full SHA-256 and paths in [`logic/UPSTREAM.md`](logic/UPSTREAM.md)):

- `logic/AwaLens/LensStore.cs` (controller + commands + persistence encoding; `LoadSample` overloads)
- `logic/AwaLens/LensStore.Trend.cs` (trend computation, period comparison, view window)
- `logic/AwaLens/Core/` — the same 11 unmodified `AwaLens.Core` sources used by `samples/awalens-logic-mini` (contracts, CSV parser/import, cell parsers, dataset builder, insights, query/pivot/export, text formatting, time series + math)
- `logic/AwaLens/LICENSE` (upstream root MIT license)
- `components/FilterBar.awaui` — real upstream FilterBar component markup + `@code` (`src/AwaLens/Components/FilterBar.awaui`; discovered automatically as `<FilterBar>`)

**Adapters / local sample files (not upstream):**

| File | Role |
| --- | --- |
| `logic/AwaLensSamples.cs` | Same SampleCatalog adapter as `samples/awalens-logic-mini` (loads verbatim `orders`/`saas` CSV literals through the real upstream `CsvParser`/`CsvImportImpl`/`DatasetBuilder` pipeline, since upstream reflection + embedded resource streams are outside the subset). |
| `logic/StubWorkbook.cs` | Minimal stubs for `WorkbookFormat`, `WorkbookImportException` and `LensWorkbook` (`MaxBytes` + `DetectFormat`/`Parse`). Only used by `LensStore.ImportBytes`; see limitations. |
| `logic/LensStorePage.cs` | Minimal AwAUI page controller binding an actual `LensStore` instance to view values plus two page filter events; also exposes `Store` for the live child binding. |
| `pages/Store.awaui`, `styles/theme.css`, `styles/page.wxss` | Minimal page markup/styles copied from the logic sample pattern, plus local preview styles for the FilterBar classes. |

## Pipeline exercised

`verify.js` loads `generated/csharp.js` and drives the compiled `AwaLens.LensStore` directly, mirroring the `.NET` harness sequence in [`expected.json`](expected.json) across **23 scenarios**:

- initial `orders` dataset (620 rows × 12 cols, quality 85, pivot 5 regions × 5 categories, trend 2 lines / 179 daily points);
- filter `区域 = 华东` (256 visible rows, pivot collapses to `华东`, grand total changes from ≈467,832.71 to ≈195,993.94), clear restores full counts/total;
- table search (`SO20250001` → 1 row), sort, paging (`TablePage`, page size 50, 13 pages, first 5 indices);
- pivot aggregate switch (`Average` → grand total ≈754.57), measure/row/column change (`城市 × 品类`, `数量`, `Count`, 16 groups truncated to TopN 12);
- deterministic CSV/JSON exports (`BuildPivotCsv`, `BuildPivotJson`, `BuildRowsCsv`);
- `SaveView` / `ApplyView` restoring filter, aggregate, tab and trend config, then `DeleteView` is available;
- trend grains (`Auto`→daily 179 / `Week` 26 / `Month` 6), `TrendQuickRange(5)` (6 points, zoomed tail window) and `TrendQuickRange(0)` reset, `TrendZoomIn`/`TrendResetZoom`, aggregate `Average`, normalization `MinMax`/`ZScore`, `TrendKind.Periods` + `TrendAddPeriod` (empty period yields notice, never "趋势计算失败");
- `ImportCsv` of a 3-row × 4-col CSV (updates dataset, profile/pivot/trend recomputed, custom id) and empty CSV failure with `ImportError`;
- `LoadSample(id)` (announces) and `LoadSample(id, false)` (silent, keeps prior toast) overload dispatch;
- generated page component through a `Page()` stub (`FilterEast`/`ClearFilters` events update view data);
- real upstream `FilterBar` component driven through its generated `Component()` config with fake WeChat hosts: live `Store` resolves to the page's single `LensStore` C# instance (not a JSON copy and not in serialized view data); opening column/op pickers, selecting a column/op, typing a value and tapping Add mutate that shared store; the page summary and FilterBar view both refresh from the child event without page methods being called; direct `State<T>` mutations (no event/Invalidate) refresh the affected page and component views; string props containing token-like text stay literal;
- preferences attach + dark mode + saved-view persistence across two `LensStore` instances.

## Parity with .NET

`expected.json` was generated by a temporary external `.NET 10` harness (not committed; methodology in [`logic/UPSTREAM.md`](logic/UPSTREAM.md)) that compiles the **real upstream** `LensStore.cs` + `LensStore.Trend.cs` linked into a project referencing upstream `AwaLens.Core` + `AwAUI` 0.3.8. It snapshots structured fields (counts, config, pivot keys/CSV, trend metadata and first values, view state, messages) for the same 23 scenarios. `verify.js` compares every field recursively; numbers use tolerance (≈1e-6 absolute plus 1e-9 relative) instead of exact floating equality. Timing strings (`Stopwatch ms`) and random custom dataset ids are normalized (`<ms>`, `custom-<id>`) so the fixture is deterministic.

Node-only checks beyond the fixture cover the stubbed `ImportBytes` path and preferences persistence.

## Build & verify

```powershell
# from repo root
dotnet run --project src/Awa2Wx.Cli -c Release -- build samples/awalens-store-mini --out artifacts/awalens-store
node samples/awalens-store-mini/verify.js artifacts/awalens-store/miniprogram
```

Or run `scripts/verify.ps1` (builds/tests the compiler and all samples including this one).

## Honest limitations

- **`ImportBytes` is stubbed:** upstream `LensWorkbook` (XLSX/XLS/CFB binary parsing and ZIP/stream/file APIs) is outside the awa2wx C# subset and is not copied. `StubWorkbook.cs` only reports `MaxBytes`, detects `Csv`, and throws `WorkbookImportException("stub")` from `Parse`. Consequently `ImportBytes` fails gracefully (`false`, `ImportError = "stub"`) and preserves the current dataset. Empty-byte and size-limit validation still run in real upstream `LensStore` code before reaching the stub. Real Excel/CSV byte import is not demonstrated.
- **UI scope / live binding:** the page renders the real upstream `FilterBar.awaui` component in the generated mini program and browser preview shim, and `verify.js` drives both through generated `Page`/`Component` configs in Node. It is not run in WeChat DevTools or on a device. Live C# object props work only for custom component props whose C# type is a source class and whose markup attribute is a simple owner path (`Store`, `@Store`, `@(Store)`, `Store.Sub`); other expressions fall back to a JSON value copy (with a build warning) and are not live. In real WeChat, page-root components resolve their owner through the page stack fallback when `selectOwnerComponent()` returns `null`. Active hosts re-sync through State dependency tracking; this is host-level (coarse) tracking, not fine-grained property diffing.
- **Overload support:** `LensStore` declares `LoadSample(string)` and `LoadSample(string, bool)`; this requires awa2wx's arity-based overload dispatch (main commit `088644f`, included in `fa46629`). Same-arity overloads remain unsupported.
- **Preferences:** `AttachPreferences` is exercised through the runtime's `AwAUI.Platform.PreferencesStore` shim (synchronous memory cache + wx/localStorage); the sample's Node test passes a placeholder object because the generated prelude routes preferences through the shim.
- **Timing / random values:** `ParsePerf`/`PivotPerf`/`TrendPerf` and toast parse milliseconds are wall-clock dependent and are not asserted; imported dataset GUIDs are normalized. `BuildPivotJson` is checked for determinism/content in Node rather than exact byte parity because it prints raw floating totals.
- **Sample datasets:** adapter exposes `orders` (620 rows) and `saas` (72 rows); upstream `weather`/`live` are omitted as in the logic sample.
- **No handwritten JS logic:** the only JS file in the sample is `verify.js`.
