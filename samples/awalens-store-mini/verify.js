// End-to-end verification for the real upstream AwaLens LensStore sample.
// Compiles byte-identical upstream LensStore.cs + LensStore.Trend.cs (+ AwaLens.Core) with awa2wx,
// executes the generated LensStore directly in Node, drives the same workflow sequence as the
// .NET harness that produced expected.json, and additionally checks imports, the stubbed workbook
// path, overload dispatch, preferences persistence and the generated page component.
//   node samples/awalens-store-mini/verify.js [generated-miniprogram-dir]
'use strict';

const assert = require('assert');
const fs = require('fs');
const path = require('path');
const { spawnSync } = require('child_process');

const root = path.resolve(process.argv[2] || path.join(__dirname, 'dist', 'miniprogram'));
const read = rel => fs.readFileSync(path.join(root, rel), 'utf8');

// --- static checks: generated artifacts ---
const wxml = read('pages/store/store.wxml');
const pageJs = read('pages/store/store.js');
const csharpJs = read('generated/csharp.js');
const pageJson = JSON.parse(read('pages/store/store.json'));
const appWxss = read('app.wxss');
const pageWxss = read('pages/store/store.wxss');
const filterBarWxml = read('components/filter-bar/filter-bar.wxml');
const filterBarJs = read('components/filter-bar/filter-bar.js');
const filterBarJson = JSON.parse(read('components/filter-bar/filter-bar.json'));

assert.ok(pageJs.includes('new __types["AwaLensStore.LensStorePage"]'), 'page JS binds generated C# component');
assert.ok(pageJs.includes('__rt.createPage'), 'page JS uses runtime createPage');
assert.ok(wxml.includes('bindtap="FilterEast"') && wxml.includes('bindtap="ClearFilters"'), 'page events lowered');
assert.ok(wxml.includes('{{PageTitle}}') && wxml.includes('{{RowSummary}}') && wxml.includes('{{PivotHeader}}'), 'page view bindings present');
assert.ok(!wxml.includes('@onclick') && !wxml.includes('@('), 'no AwAUI directives survive');
assert.strictEqual(pageJson.usingComponents && pageJson.usingComponents['filter-bar'], '../../components/filter-bar/filter-bar', 'page uses discovered FilterBar component');
assert.strictEqual(filterBarJson.component, true, 'FilterBar component JSON marks component:true');
assert.ok(filterBarJs.includes('createComponent(() => new __types["AwaLens.Components.FilterBar"]())'), 'FilterBar JS binds real upstream component C# class');
assert.ok(wxml.includes('store="__awa2wx_live__:Store"'), 'page passes FilterBar Store as a live C# owner-path token');
assert.ok(filterBarWxml.includes('bindtap="ToggleColPicker"') && filterBarWxml.includes('bindtap="__event"') && filterBarWxml.includes('bindinput="OnValueInput"'), 'real upstream FilterBar markup lowered to WXML events');
assert.ok(filterBarWxml.includes('app-icon ai ai-filter') && filterBarWxml.includes('ai-chevron-down') && filterBarWxml.includes('ai-check') && filterBarWxml.includes('ai-plus') && filterBarWxml.includes('ai-sliders') && filterBarWxml.includes('ai-x'), 'FilterBar AppIcon tags lowered to icon CSS');
assert.ok(appWxss.includes('--amber: #d97706'), 'theme tokens extracted');
assert.ok(pageWxss.includes('.code') && pageWxss.includes('max-height: 220px'), 'page styles kept');

const requiredExports = [
  'AwaLens.Core.CsvParser',
  'AwaLens.Core.CsvImportImpl',
  'AwaLens.Core.DatasetBuilder',
  'AwaLens.Core.QueryImpl',
  'AwaLens.Core.InsightsBuilder',
  'AwaLens.Core.TimeSeriesImpl',
  'AwaLens.Core.TimeSeriesMathImpl',
  'AwaLens.Core.LensCatalog',
  'AwaLens.Core.LensCsv',
  'AwaLens.Core.LensQuery',
  'AwaLens.Core.LensText',
  'AwaLens.Core.LensDataset',
  'AwaLens.Core.FilterCondition',
  'AwaLens.Core.PivotConfig',
  'AwaLens.Core.TimeSeriesSource',
  'AwaLens.Core.TimeSeriesMath',
  'AwaLens.Core.ColumnKind',
  'AwaLens.Core.MeasureAggregate',
  'AwaLens.Core.FilterOperator',
  'AwaLens.Core.DateGrain',
  'AwaLens.Core.TimeGrain',
  'AwaLens.Core.SeriesNormalize',
  'AwaLens.Core.PeriodAlignMode',
  'AwaLens.Core.WorkbookFormat',
  'AwaLens.Core.WorkbookImportException',
  'AwaLens.Core.LensWorkbook',
  'AwaLens.LensStore',
  'AwaLens.TrendKind',
  'AwaLens.ChartKind',
  'AwaLens.LensTab',
  'AwaLens.SavedView',
  'AwaLens.TrendSnapshot',
  'AwaLensStore.LensStorePage',
  'AwaLens.Components.FilterBar',
];
for (const name of requiredExports) {
  assert.ok(csharpJs.includes('__exports["' + name + '"]'), 'compiled module exports ' + name);
}

// No handwritten sample logic: only verify.js is JS in the sample folder.
const sampleJs = [];
(function walk(dir) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    if (entry.name === 'node_modules' || entry.name === 'dist' || entry.name === 'artifacts') continue;
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) walk(full);
    else if (entry.name.endsWith('.js')) sampleJs.push(path.relative(__dirname, full));
  }
})(__dirname);
assert.deepStrictEqual(sampleJs, ['verify.js'], 'sample contains no handwritten JS behavior');

for (const rel of ['pages/store/store.js', 'components/filter-bar/filter-bar.js', 'generated/csharp.js', 'runtime/awa2wx-runtime.js']) {
  const res = spawnSync(process.execPath, ['--check', path.join(root, rel)], { encoding: 'utf8' });
  assert.strictEqual(res.status, 0, `node --check failed for ${rel}: ${res.stderr}`);
}

// --- execute generated page component ---
let pageConfig = null;
global.Page = cfg => { pageConfig = cfg; };
require(path.join(root, 'pages', 'store', 'store.js'));
assert.ok(pageConfig, 'Page() registered');
const page = Object.create(pageConfig);
page.data = JSON.parse(JSON.stringify(pageConfig.data || {}));
page.setData = function (patch) { Object.assign(this.data, patch); };
page.onLoad({});
assert.strictEqual(page.data.PageTitle, 'AwaLens LensStore');
assert.strictEqual(page.data.RowSummary, '620 rows x 12 cols');
assert.strictEqual(page.data.DataName, '电商订单 · 区域销售');
assert.strictEqual(page.data.FilterSummary, '全部数据');
assert.strictEqual(page.data.PivotHeader, '区域,数码,家居,服饰,美妆,食品,合计');
assert.strictEqual(page.data.TrendTitle, '多指标趋势 · 按天');
page.FilterEast({});
assert.strictEqual(page.data.FilterSummary, '区域 等于 华东');
page.__event({ currentTarget: { dataset: { evt: 'ClearFilters' } }, detail: {} });
assert.strictEqual(page.data.FilterSummary, '全部数据');

// --- live C# Store + real upstream FilterBar component ---
// Mirrors WeChat's host protocol in Node: the page host registers its C# component on onLoad;
// the FilterBar host receives the reserved live token for its store property and resolves the
// owner's C# component through selectOwnerComponent() when attached.
assert.strictEqual(page.data.VisibleSummary, '620 visible rows', 'page exposes live visible-row summary');
let filterBarConfig = null;
global.Component = cfg => { filterBarConfig = cfg; };
require(path.join(root, 'components', 'filter-bar', 'filter-bar.js'));
assert.ok(filterBarConfig && filterBarConfig.lifetimes && filterBarConfig.lifetimes.attached, 'FilterBar Component() registered');
assert.ok(typeof filterBarConfig.properties.store.observer === 'function' && typeof filterBarConfig.properties.picker.observer === 'function', 'component props keep standard observer descriptors');

const pickerTextKeys = [...filterBarWxml.matchAll(/class="picker-text">\{\{([^}]+)\}\}/g)].map(m => m[1]);
const condKeys = [...filterBarWxml.matchAll(/wx:if="\{\{(__tpl_cond_\d+)\}\}"/g)].map(m => m[1]);
const loopKeys = [...filterBarWxml.matchAll(/wx:for="\{\{([^}]+)\}\}"/g)].map(m => m[1]);
const inputValueKey = /class="filter-input" value="\{\{([^}]+)\}\}"/.exec(filterBarWxml)[1];
assert.ok(pickerTextKeys.length === 2 && condKeys.length >= 3 && loopKeys.length === 3, 'FilterBar WXML exposes picker/condition/loop data keys');

const filterHost = {
  properties: { store: '__awa2wx_live__:Store' },
  data: JSON.parse(JSON.stringify(filterBarConfig.data || {})),
  setData: function (patch) { Object.assign(this.data, patch); },
  triggerEvent: function () {},
  selectOwnerComponent: function () { return page; }
};
filterBarConfig.lifetimes.attached.call(filterHost);
if (filterBarConfig.lifetimes.ready) filterBarConfig.lifetimes.ready.call(filterHost);
const liveStore = page.__awa2wxComponent.Store;
assert.ok(liveStore && filterHost.__awa2wxComponent, 'page and FilterBar host C# instances registered');
assert.strictEqual(filterHost.__awa2wxComponent.Store, liveStore, 'FilterBar.Store resolves the same live LensStore instance (not a JSON copy)');
assert.ok(!Object.prototype.hasOwnProperty.call(filterHost.data, 'store'), 'live Store prop is excluded from serialized component view data');
assert.strictEqual(filterHost.data[pickerTextKeys[0]], '选择列', 'initial picker label comes from live Store.DraftColumn');
assert.strictEqual(filterHost.data[pickerTextKeys[1]], '等于', 'initial operator label comes from live Store.DraftOp');
assert.strictEqual(filterHost.data[condKeys[0]], false, 'column picker initially closed');
assert.strictEqual(filterHost.data[condKeys[condKeys.length - 1]], false, 'filter chips initially hidden');
assert.strictEqual(filterHost.data[inputValueKey], '', 'input bound to live Store.DraftValue');

// 1) open column picker and select 区域 through component events only.
filterBarConfig.methods.ToggleColPicker.call(filterHost, {});
assert.strictEqual(filterHost.data[condKeys[0]], true, 'ToggleColPicker event refreshes component view');
assert.strictEqual(filterHost.data[loopKeys[0]].length, 12, 'column options generated from live Store.Data');
filterBarConfig.methods.__event.call(filterHost, { currentTarget: { dataset: { evt: 'PickColumn', arg0: '区域' } }, detail: {} });
assert.strictEqual(liveStore.DraftColumn.Value, '区域', 'PickColumn event mutates the single shared store');
assert.strictEqual(filterHost.data[pickerTextKeys[0]], '区域', 'component label reflects selected draft column');
assert.strictEqual(filterHost.data[condKeys[0]], false, 'picker closes after selection');

// 2) open operator picker and pick 包含 through component events only.
filterBarConfig.methods.ToggleOpPicker.call(filterHost, {});
assert.strictEqual(filterHost.data[condKeys[1]], true, 'ToggleOpPicker opens operator picker');
assert.ok(filterHost.data[loopKeys[1]].length > 1, 'operator options generated from live Store.DraftOps');
const containsOp = require(path.join(root, 'generated', 'csharp.js'))['AwaLens.Core.FilterOperator'].Contains;
filterBarConfig.methods.__event.call(filterHost, { currentTarget: { dataset: { evt: 'PickOp', arg0: containsOp } }, detail: {} });
assert.strictEqual(liveStore.DraftOp.Value, containsOp, 'PickOp event updates shared store draft op');
assert.notStrictEqual(filterHost.data[pickerTextKeys[1]], '等于', 'component operator label updates after PickOp');

// 3) type a value through the input event.
filterBarConfig.methods.OnValueInput.call(filterHost, { detail: { value: '华东' } });
assert.strictEqual(liveStore.DraftValue.Value, '华东', 'input event updates shared store draft value');
assert.strictEqual(filterHost.data[inputValueKey], '华东', 'component input value view updates from Store.DraftValue');

// 4) Add triggers SubmitDraftFilter; both page summary and component view refresh from the child event.
filterBarConfig.methods.Add.call(filterHost, {});
assert.strictEqual(liveStore.Filters.Value.Count, 1, 'Add submits one filter into the shared store');
assert.strictEqual(page.data.FilterSummary, '区域 包含 华东', 'page FilterSummary refreshes automatically after child FilterBar event');
assert.strictEqual(page.data.VisibleSummary, '256 visible rows', 'page visible summary refreshes automatically after child FilterBar event');
assert.strictEqual(filterHost.data[condKeys[condKeys.length - 1]], true, 'component chip row appears');
assert.strictEqual(filterHost.data[loopKeys[2]].length, 1, 'component chips list built from live Store.Filters');
assert.ok(String(filterHost.data[loopKeys[2]][0].Text).includes('区域 包含 华东'), 'chip text reflects submitted filter');

// 5) Mutating shared State directly (no event, no Invalidate) refreshes the affected hosts.
liveStore.SetDraftValue('华南');
assert.strictEqual(filterHost.data[inputValueKey], '华南', 'direct State<string> mutation refreshes FilterBar view');
liveStore.RemoveFilter(0);
assert.strictEqual(page.data.FilterSummary, '全部数据', 'direct State mutation refreshes page view');
assert.strictEqual(page.data.VisibleSummary, '620 visible rows', 'page visible summary restored after direct RemoveFilter');
assert.strictEqual(filterHost.data[condKeys[condKeys.length - 1]], false, 'FilterBar chips hide after direct RemoveFilter');
assert.strictEqual(filterHost.data[loopKeys[2]].length, 0, 'FilterBar chips list empties after direct State mutation');
liveStore.SetSearch('SO20250001');
assert.strictEqual(page.data.VisibleSummary, '1 visible rows', 'page derived summary refreshes on Store.Search State change');
liveStore.ClearSearch();
assert.strictEqual(page.data.VisibleSummary, '620 visible rows', 'page summary restored on ClearSearch');
assert.strictEqual(liveStore.DraftColumn.Value, '区域', 'store state stays shared across hosts');
filterBarConfig.lifetimes.detached.call(filterHost);

// --- direct LensStore workflow, mirroring the .NET fixture harness ---
const mod = require(path.join(root, 'generated', 'csharp.js'));
const LensStore = mod['AwaLens.LensStore'];
const FilterCondition = mod['AwaLens.Core.FilterCondition'];
const FilterOperator = mod['AwaLens.Core.FilterOperator'];
const MeasureAggregate = mod['AwaLens.Core.MeasureAggregate'];
const TimeGrain = mod['AwaLens.Core.TimeGrain'];
const SeriesNormalize = mod['AwaLens.Core.SeriesNormalize'];
const TrendKind = mod['AwaLens.TrendKind'];
const LensTab = mod['AwaLens.LensTab'];
const OrdersId = mod['AwaLens.Core.LensCatalog'].OrdersId;
const SaasId = mod['AwaLens.Core.LensCatalog'].SaasId;

function arr(v) {
  if (v == null) return v;
  if (Array.isArray(v)) return v;
  if (Array.isArray(v._a)) return v._a;
  if (typeof v.ToArray === 'function') return Array.from(v.ToArray());
  return v;
}

function snapshot(store) {
  const p = store.PivotConfig.Value;
  const pd = store.PivotData.Value;
  const table = store.BuildTablePage();
  const trend = store.TrendResult.Value;
  const views = arr(store.SavedViews.Value) || [];
  const firstView = views.length > 0 ? views[0] : null;
  const labels = arr(trend.Labels) || [];
  const lines = arr(trend.Lines) || [];
  const lineFirst = lines.length > 0 ? (arr(lines[0].Values) || []).slice(0, 3) : [];
  const firstFilters = firstView ? (arr(firstView.Filters) || []) : null;
  const rowCsv = store.BuildRowsCsv();
  const toast = (store.Toast.Value || '').replace(/[0-9]+(?:\.[0-9]+)? ms/g, '<ms>');
  return {
    rows: store.RowCount,
    cols: store.ColumnCount,
    quality: store.QualityScore,
    dataId: String(store.Data.Value.Id).startsWith('custom-') ? 'custom-<id>' : store.Data.Value.Id,
    dataName: store.Data.Value.Name,
    visibleRows: store.VisibleRowCount,
    hasFilters: store.HasFilters,
    filterSummary: store.FilterSummary,
    tab: store.Tab.Value,
    pivot: {
      row: p.RowColumn,
      col: p.ColumnColumn,
      measure: p.MeasureColumn,
      aggregate: p.Aggregate,
      rowKeys: Array.from(arr(pd.RowKeys) || []),
      colKeys: Array.from(arr(pd.ColumnKeys) || []),
      filtered: pd.FilteredRowCount,
      grandTotal: pd.GrandTotal,
      groupCount: pd.GroupCount,
      truncatedRows: pd.TruncatedRows,
      csv: store.BuildPivotCsv(),
    },
    rowsCsvLength: rowCsv.length,
    rowsCsvFirstLine: rowCsv.split('\n')[0],
    table: {
      totalRows: table.TotalRows,
      pageIndex: table.PageIndex,
      pageCount: table.PageCount,
      startOffset: table.StartOffset,
      pageSize: table.PageSize,
      firstIndices: Array.from(arr(table.RowIndices) || []).slice(0, 5),
    },
    trend: {
      hasData: trend.HasData,
      title: trend.Title,
      emptyTitle: trend.EmptyTitle,
      effectiveGrain: trend.EffectiveGrain,
      lineCount: arr(trend.Lines) ? arr(trend.Lines).length : 0,
      pointCount: trend.PointCount,
      isZoomed: trend.IsZoomed,
      viewStart: trend.ViewStart,
      viewEnd: trend.ViewEnd,
      quickDays: store.TrendQuickDays.Value,
      notice: trend.Notice == null ? null : trend.Notice,
      labelsFirst: labels.slice(0, 3),
      lineFirst,
    },
    views: {
      count: arr(store.SavedViews.Value).length,
      firstName: firstView ? firstView.Name : null,
      firstRow: firstView ? firstView.RowColumn : null,
      firstAggregate: firstView ? firstView.Aggregate : null,
      firstFilterCount: firstFilters ? firstFilters.length : null,
      toast,
      importError: store.ImportError.Value == null ? null : store.ImportError.Value,
      dark: store.Dark.Value,
    },
  };
}

function compareValues(actual, expected, where) {
  if (typeof expected === 'number' && typeof actual === 'number') {
    const diff = Math.abs(actual - expected);
    const scale = Math.max(1, Math.abs(expected));
    assert.ok(diff <= 1e-9 * scale + 1e-6, `numeric mismatch at ${where}: actual=${actual} expected=${expected}`);
    return;
  }
  if (expected === null || typeof expected !== 'object') {
    assert.strictEqual(actual, expected, `value mismatch at ${where}`);
    return;
  }
  if (Array.isArray(expected)) {
    assert.ok(Array.isArray(actual), `expected array at ${where}`);
    assert.strictEqual(actual.length, expected.length, `array length mismatch at ${where}`);
    for (let i = 0; i < expected.length; i++) compareValues(actual[i], expected[i], `${where}[${i}]`);
    return;
  }
  assert.ok(actual && typeof actual === 'object', `expected object at ${where}`);
  for (const key of Object.keys(expected)) {
    assert.ok(Object.prototype.hasOwnProperty.call(actual, key), `missing key ${where}.${key}`);
    compareValues(actual[key], expected[key], `${where}.${key}`);
  }
}

const expected = JSON.parse(fs.readFileSync(path.join(__dirname, 'expected.json'), 'utf8'));
assert.strictEqual(expected.upstreamCommit, '0744bff2ccee1da334dd51e5c79a1b310fc5b189', 'fixture records upstream commit');

const store = new LensStore();
const results = {};
function snap(name) {
  assert.ok(expected.scenarios[name], 'fixture has scenario ' + name);
  const actual = snapshot(store);
  compareValues(actual, expected.scenarios[name], name);
  results[name] = actual;
  const trend = actual.trend;
  assert.ok(!String(trend.title).includes('趋势计算失败'), `trend computation failed in ${name}`);
  assert.ok(!String(trend.emptyTitle).includes('趋势计算失败'), `trend empty state reports failure in ${name}`);
}

// -- initial state --
snap('initial');
assert.strictEqual(results.initial.rows, 620, 'orders sample has 620 rows');
assert.strictEqual(results.initial.cols, 12, 'orders sample has 12 columns');
assert.strictEqual(results.initial.quality, 85, 'orders quality score');
assert.strictEqual(results.initial.pivot.rowKeys.length, 5, 'orders pivot has 5 regions');
assert.strictEqual(results.initial.pivot.colKeys.length, 5, 'orders pivot has 5 categories');
assert.ok(results.initial.pivot.rowKeys.includes('华东') && results.initial.pivot.colKeys.includes('数码'), 'pivot keys include East and digital');
assert.strictEqual(results.initial.trend.hasData, true, 'trend computed on load');
assert.strictEqual(results.initial.trend.lineCount, 2, 'trend has sales + quantity lines');
assert.strictEqual(results.initial.trend.pointCount, 179, 'orders daily trend has 179 buckets');
assert.ok(results.initial.pivot.csv.split('\n').length >= 8, 'pivot CSV rows present');
const initialGrand = results.initial.pivot.grandTotal;
assert.ok(Math.abs(initialGrand - 467832.71) < 0.05, 'orders grand total');

// -- filter -> visible count/pivot changes -> clear restores --
store.AddFilter(new FilterCondition('区域', FilterOperator.Equals, '华东'));
snap('filterEast');
assert.strictEqual(results.filterEast.visibleRows, 256, 'East filter leaves 256 visible rows');
assert.strictEqual(results.filterEast.pivot.filtered, 256, 'pivot uses filtered rows');
assert.deepStrictEqual(results.filterEast.pivot.rowKeys, ['华东'], 'pivot collapses to East');
assert.ok(Math.abs(results.filterEast.pivot.grandTotal - 195993.94) < 0.05, 'filtered grand total changes');
assert.ok(results.filterEast.pivot.grandTotal < initialGrand, 'filtered total smaller than full total');
assert.strictEqual(results.filterEast.hasFilters, true, 'HasFilters true');

store.ClearFilters();
assert.strictEqual(store.VisibleRowCount, 620, 'ClearFilters restores visible rows');
assert.ok(Math.abs(store.PivotData.Value.GrandTotal - initialGrand) < 1e-6, 'ClearFilters restores grand total');

// -- table search/sort/page --
store.SetSearch('SO20250001');
snap('searchOne');
assert.strictEqual(results.searchOne.visibleRows, 1, 'search narrows to one row');
assert.strictEqual(results.searchOne.table.pageCount, 1, 'single result is one page');
store.ClearSearch();
store.ToggleSort(0);
store.SetSort(0, true);
snap('sortedFirstColumn');
store.SetSearch('');
store.SetSort(-1, true);
assert.strictEqual(store.BuildTablePage().TotalRows, 620, 'table restored after search/sort reset');
assert.strictEqual(store.BuildTablePage().PageSize, 50, 'table page size constant 50');

// -- pivot aggregate/config changes --
store.SetPivotAggregate(MeasureAggregate.Average);
snap('pivotAverage');
assert.strictEqual(results.pivotAverage.pivot.aggregate, MeasureAggregate.Average, 'aggregate Average');
assert.ok(Math.abs(results.pivotAverage.pivot.grandTotal - 754.57) < 0.05, 'average grand total');
assert.ok(results.pivotAverage.pivot.grandTotal < 100000, 'average differs from sum');

store.SetPivotMeasure('数量');
store.SetPivotAggregate(MeasureAggregate.Count);
store.SetPivotRow('城市');
store.SetPivotColumn('品类');
snap('pivotChanged');
assert.strictEqual(results.pivotChanged.pivot.row, '城市');
assert.strictEqual(results.pivotChanged.pivot.measure, '数量');
assert.strictEqual(results.pivotChanged.pivot.aggregate, MeasureAggregate.Count);
assert.strictEqual(results.pivotChanged.pivot.groupCount, 16, '16 cities before TopN truncation');
assert.strictEqual(results.pivotChanged.pivot.rowKeys.length, 12, 'TopN limits pivot rows to 12');
assert.ok(results.pivotChanged.pivot.csv.startsWith('城市,'), 'pivot CSV reflects new config');

// -- export determinism (CSV/JSON) --
const csv1 = store.BuildPivotCsv();
const csv2 = store.BuildPivotCsv();
const json1 = store.BuildPivotJson();
const json2 = store.BuildPivotJson();
const rows1 = store.BuildRowsCsv();
const rows2 = store.BuildRowsCsv();
assert.ok(csv1.length > 0 && csv1 === csv2, 'pivot CSV non-empty and deterministic');
assert.ok(json1.length > 0 && json1 === json2, 'pivot JSON non-empty and deterministic');
assert.ok(json1.includes('"grandTotal"') && json1.includes('"filteredRowCount": 620'), 'pivot JSON carries totals/filtered count');
assert.ok(rows1.length > 30000 && rows1 === rows2 && rows1.startsWith('订单号,下单日期,区域'), 'rows CSV non-empty deterministic');

// -- save / apply view --
store.SetPivotRow('区域');
store.SetPivotColumn('品类');
store.SetPivotMeasure('销售额');
store.SetPivotAggregate(MeasureAggregate.Sum);
store.SetTab(LensTab.Pivot);
store.AddFilter(new FilterCondition('区域', FilterOperator.Equals, '华东'));
store.SetPivotAggregate(MeasureAggregate.Average);
store.SaveView('ParityView');
snap('viewSaved');
assert.strictEqual(results.viewSaved.views.count, 1);
assert.strictEqual(results.viewSaved.views.firstName, 'ParityView');
assert.strictEqual(results.viewSaved.views.firstFilterCount, 1);
assert.strictEqual(results.viewSaved.views.firstAggregate, MeasureAggregate.Average);

store.ClearFilters();
store.SetPivotAggregate(MeasureAggregate.Sum);
store.SetTab(LensTab.Overview);
assert.strictEqual(store.VisibleRowCount, 620);
store.ApplyView(store.SavedViews.Value.GetItem ? store.SavedViews.Value.GetItem(0) : store.SavedViews.Value[0]);
snap('viewApplied');
assert.strictEqual(results.viewApplied.visibleRows, 256, 'ApplyView restores filter');
assert.strictEqual(results.viewApplied.pivot.aggregate, MeasureAggregate.Average, 'ApplyView restores aggregate');
assert.strictEqual(results.viewApplied.tab, LensTab.Pivot, 'ApplyView restores tab');
assert.ok(results.viewApplied.views.toast.includes('已应用视图'), 'ApplyView toast');

store.ClearFilters();
store.SetPivotAggregate(MeasureAggregate.Sum);
store.SetTab(LensTab.Overview);

// -- trend grains / quick range / zoom / aggregate / normalize / periods --
store.SetTrendGrain(TimeGrain.Week);
snap('trendWeek');
assert.strictEqual(results.trendWeek.trend.pointCount, 26, 'weekly trend has 26 buckets');
store.SetTrendGrain(TimeGrain.Month);
snap('trendMonth');
assert.strictEqual(results.trendMonth.trend.pointCount, 6, 'monthly trend has 6 buckets');
store.SetTrendGrain(TimeGrain.Auto);
snap('trendAuto');
assert.strictEqual(results.trendAuto.trend.pointCount, 179, 'Auto returns to daily buckets');

store.TrendQuickRange(5);
snap('trendQuick5');
assert.strictEqual(results.trendQuick5.trend.quickDays, 5, 'quick range records 5 days');
assert.strictEqual(results.trendQuick5.trend.pointCount, 6, 'quick 5 days gives 6 daily points');
assert.strictEqual(results.trendQuick5.trend.isZoomed, true, 'quick range zooms view');
assert.ok(results.trendQuick5.trend.viewEnd > 0.99 && results.trendQuick5.trend.viewStart > 0.9, 'quick range covers tail window');

store.TrendQuickRange(0);
snap('trendReset');
assert.strictEqual(results.trendReset.trend.quickDays, 0, 'quick 0 resets selection');
assert.strictEqual(results.trendReset.trend.isZoomed, false, 'quick 0 resets zoom');
assert.strictEqual(results.trendReset.trend.pointCount, 179);

store.TrendZoomIn();
snap('trendZoom');
assert.strictEqual(results.trendZoom.trend.isZoomed, true, 'zoom in marks zoomed');
assert.ok(results.trendZoom.trend.viewStart > 0 && results.trendZoom.trend.viewEnd < 1, 'zoom in narrows window');
store.TrendResetZoom();

store.SetTrendAggregate(MeasureAggregate.Average);
snap('trendAverage');
assert.strictEqual(results.trendAverage.trend.hasData, true, 'trend average aggregate works');
assert.strictEqual(results.trendAverage.trend.title, '多指标趋势 · 按天');
store.SetTrendNormalize(SeriesNormalize.MinMax);
snap('trendMinMax');
store.SetTrendNormalize(SeriesNormalize.ZScore);
snap('trendZScore');
assert.strictEqual(results.trendZScore.trend.hasData, true, 'ZScore normalization works');
assert.ok(arr(store.TrendResult.Value.Lines).length === 2, 'both metric lines retained');

store.SetTrendAggregate(MeasureAggregate.Sum);
store.SetTrendNormalize(SeriesNormalize.Raw);
store.SetTrendMode(TrendKind.Periods);
snap('trendPeriods');
assert.strictEqual(results.trendPeriods.trend.hasData, true, 'periods mode works');
assert.ok(results.trendPeriods.trend.title.includes('时段叠加'), 'periods mode title');
store.TrendAddPeriod();
snap('trendPeriodAdded');
assert.strictEqual(store.TrendPeriods.Value.Count, 3, 'TrendAddPeriod appends third period');
assert.ok(results.trendPeriodAdded.trend.notice && results.trendPeriodAdded.trend.notice.includes('没有数据'), 'empty added period reports notice, not failure');
store.TrendRemovePeriod(store.TrendPeriods.Value.Count - 1);
store.SetTrendMode(TrendKind.Metrics);
assert.strictEqual(store.TrendResult.Value.HasData, true, 'back to metrics mode works');

// -- CSV import + failure path --
const csv = '区域,品类,销售额,日期\n华东,数码,100.5,2025-01-01\n华南,家居,200,2025-01-02\n华东,家居,50.25,2025-01-03\n';
assert.strictEqual(store.ImportCsv(csv, '测试导入'), true, 'ImportCsv succeeds');
snap('importCsv');
assert.strictEqual(results.importCsv.rows, 3);
assert.strictEqual(results.importCsv.cols, 4);
assert.strictEqual(results.importCsv.dataName, '测试导入');
assert.ok(results.importCsv.dataId.startsWith('custom-'), 'imported dataset gets custom id');
assert.strictEqual(results.importCsv.views.importError, null, 'ImportError cleared after success');
assert.strictEqual(results.importCsv.trend.hasData, true, 'trend recomputed on imported data');
assert.strictEqual(results.importCsv.trend.pointCount, 3, '3-day imported trend has 3 buckets');
assert.strictEqual(results.importCsv.pivot.measure, '销售额', 'imported pivot picks numeric measure');
assert.strictEqual(results.importCsv.pivot.csv.split('\n')[0], '区域,家居,数码,合计', 'imported pivot CSV grouped by category');
assert.ok(Math.abs(results.importCsv.pivot.grandTotal - 350.75) < 0.01, 'imported pivot grand total');

assert.strictEqual(store.ImportCsv('   ', '空数据'), false, 'empty CSV import fails');
snap('importCsvEmpty');
assert.strictEqual(results.importCsvEmpty.views.importError, 'CSV 内容为空，请粘贴或导入包含表头的数据。', 'empty CSV ImportError message');
assert.strictEqual(results.importCsvEmpty.rows, 3, 'failed import keeps previous dataset');

// -- overload dispatch: LoadSample(id) vs LoadSample(id, announce) --
store.LoadSample(SaasId);
snap('loadSaas');
assert.strictEqual(results.loadSaas.rows, 72, 'LoadSample(saas) overload works');
assert.strictEqual(results.loadSaas.dataId, 'saas');
assert.strictEqual(results.loadSaas.trend.title, '多指标趋势 · 按月', 'saas trend monthly');
assert.ok(results.loadSaas.views.toast.includes('已载入示例'), '1-arg LoadSample announces');
const toastBeforeSilent = store.Toast.Value;
store.LoadSample(OrdersId, false);
snap('loadOrdersSilent');
assert.strictEqual(results.loadOrdersSilent.rows, 620, 'LoadSample(orders, false) overload works');
assert.strictEqual(results.loadOrdersSilent.dataId, 'orders');
assert.strictEqual(store.Toast.Value, toastBeforeSilent, 'silent LoadSample keeps toast unchanged');

// -- ImportBytes path with the sample's stubbed LensWorkbook --
assert.strictEqual(store.ImportBytes(new Uint8Array([0x50, 0x4b, 0x03, 0x04]), 'book.xlsx', '工作簿'), false, 'stubbed ImportBytes fails gracefully');
assert.strictEqual(store.ImportError.Value, 'stub', 'stubbed LensWorkbook raises WorkbookImportException');
assert.strictEqual(store.RowCount, 620, 'failed ImportBytes keeps dataset');
assert.strictEqual(store.ImportBytes(new Uint8Array(0), 'empty.csv', '空文件'), false, 'empty bytes fail before parse');
assert.ok(String(store.ImportError.Value).includes('文件内容为空'), 'empty bytes error message');

// -- preferences attach + dark mode/view persistence via runtime shim --
const prefsStore = new LensStore();
prefsStore.AttachPreferences({});
prefsStore.ToggleDark();
assert.strictEqual(prefsStore.Dark.Value, true, 'ToggleDark flips state');
prefsStore.SaveView('PrefsView');
const prefsStore2 = new LensStore();
prefsStore2.AttachPreferences({});
assert.strictEqual(prefsStore2.Dark.Value, true, 'dark preference restored on attach');
assert.strictEqual(prefsStore2.SavedViews.Value.Count, 1, 'saved view restored from preferences');
assert.strictEqual(prefsStore2.SavedViews.Value.GetItem(0).Name, 'PrefsView', 'persisted view name preserved');
assert.strictEqual(prefsStore2.SavedViews.Value.GetItem(0).Trend !== null && prefsStore2.SavedViews.Value.GetItem(0).Trend !== undefined, true, 'persisted trend config preserved');
prefsStore2.Dispose();
prefsStore.Dispose();
store.Dispose();

console.log('OK awalens-store-mini verify.js: unmodified upstream LensStore/LensStore.Trend match .NET fixture across ' + expected.order.length + ' scenarios');
console.log('  ' + JSON.stringify({
  scenarios: expected.order.length,
  lensStoreJsChars: csharpJs.length,
  orders: { rows: results.initial.rows, cols: results.initial.cols, visibleAfterFilter: results.filterEast.visibleRows },
  pivot: { rows: results.initial.pivot.rowKeys.length, cols: results.initial.pivot.colKeys.length, grandTotal: Math.round(results.initial.pivot.grandTotal * 100) / 100 },
  trend: { points: results.initial.trend.pointCount, weekly: results.trendWeek.trend.pointCount, monthly: results.trendMonth.trend.pointCount },
  import: { rows: results.importCsv.rows, cols: results.importCsv.cols, emptyError: results.importCsvEmpty.views.importError },
  overloads: { saasRows: results.loadSaas.rows, silentOrdersRows: results.loadOrdersSilent.rows },
  importBytesStub: 'returns false + WorkbookImportException(stub)',
  page: { title: page.data.PageTitle, filterRestored: page.data.FilterSummary },
}));
