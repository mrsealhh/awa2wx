// Awa2Wx sample runtime adapter (tiny, dependency-free).
// Responsibilities: turn the build-time AwaLens snapshot into WXML-friendly view data,
// keep setData payloads small (no full table rows in every update), and describe derived UI state.
// A production runtime can layer path-level setData diffing, lifecycle helpers, slot/props adoption
// and Platform -> wx.* adapters on top of this contract.

var PROFILE_STEP = 4;
var PROFILE_MAX = 12;
var TABLE_PAGE_SIZE = 50;

function clone(v) {
  return JSON.parse(JSON.stringify(v));
}

function formatSearch(search) {
  return (search || '').trim();
}

function buildProfiles(ds, shown) {
  var total = ds.profiles.length;
  var cap = Math.min(total, PROFILE_MAX);
  var take = Math.min(Math.max(shown, PROFILE_STEP), cap);
  var list = ds.profiles.slice(0, take).map(function (p) {
    var bars = (p.histogram || []).map(function (h, i) {
      var height = Math.max(6, Math.min(100, h));
      return {
        style: 'height:' + height.toFixed(1) + '%;background:var(--histo-' + (i % 2 === 0 ? 'a' : 'b') + ')'
      };
    });
    return Object.assign({}, p, { bars: bars });
  });
  var canShowMore = take < cap;
  var add = Math.min(PROFILE_STEP, cap - take);
  var countText;
  if (take >= total) countText = '共 ' + total + ' 列字段';
  else if (total > PROFILE_MAX && take >= PROFILE_MAX) countText = '已显示 ' + take + ' / ' + total + ' 列（上限 ' + PROFILE_MAX + '）';
  else countText = '已显示 ' + take + ' / ' + total + ' 列';
  return {
    profiles: list,
    profileCountText: countText,
    canShowMore: canShowMore,
    canCollapse: take > PROFILE_STEP,
    showMoreText: canShowMore ? '再显示 ' + add + ' 列' : '',
    profilesShown: take
  };
}

function buildTable(ds, search) {
  var q = formatSearch(search).toLowerCase();
  var matched = [];
  var rows = ds.rows || [];
  for (var r = 0; r < rows.length; r++) {
    var row = rows[r];
    if (!q) {
      matched.push({ row: row, index: r });
      continue;
    }
    var hit = false;
    for (var c = 0; c < row.length; c++) {
      if (String(row[c] == null ? '' : row[c]).toLowerCase().indexOf(q) >= 0) {
        hit = true;
        break;
      }
    }
    if (hit) matched.push({ row: row, index: r });
  }

  var columns = ds.columns.map(function (name, i) {
    return {
      name: name,
      cls: ds.numeric[i] ? 'mp-th mp-num' : 'mp-th'
    };
  });

  var display = matched.slice(0, TABLE_PAGE_SIZE).map(function (entry) {
    return {
      index: entry.index + 1,
      cells: ds.columns.map(function (_, ci) {
        var value = entry.row[ci];
        var empty = value == null || value === '';
        var cls = 'mp-td';
        if (ds.numeric[ci]) cls += ' mp-num';
        if (empty) cls += ' mp-empty-cell';
        return { text: empty ? '—' : String(value), cls: cls };
      })
    };
  });

  var summary = q
    ? '匹配 ' + matched.length + ' 行 · 关键词「' + formatSearch(search) + '」'
    : '快照 ' + rows.length + ' 行 · 共 ' + columns.length + ' 列';
  var hint = matched.length > display.length
    ? '显示前 ' + display.length + ' 行（共 ' + matched.length + ' 行匹配）'
    : '显示 ' + display.length + ' 行';

  return {
    table: { columns: columns, rows: display },
    tableSummary: summary,
    tableHint: hint
  };
}

function buildView(snapshots, state) {
  var stateObj = state || {};
  var activeId = stateObj.activeId || (snapshots.samples[0] && snapshots.samples[0].id);
  var ds = snapshots.datasets[activeId] || snapshots.datasets[snapshots.samples[0].id];
  var tab = stateObj.tab || 'overview';
  var dark = !!stateObj.dark;
  var search = stateObj.search || '';
  var profileShown = stateObj.profileShown || PROFILE_STEP;

  var samples = snapshots.samples.map(function (s) {
    return {
      id: s.id,
      name: s.name,
      badge: s.badge,
      accent: s.accent,
      rowsText: s.rowsText,
      colsText: s.colsText,
      chipClass: s.id === ds.id ? 'mp-chip active' : 'mp-chip'
    };
  });

  // Keep the table payload out of `active`: it is large and would bloat every setData call.
  var active = {};
  Object.keys(ds).forEach(function (k) {
    if (k !== 'rows' && k !== 'numeric') active[k] = ds[k];
  });

  var profileView = buildProfiles(ds, profileShown);
  var tableView = buildTable(ds, search);

  return {
    dark: dark,
    tab: tab,
    activeId: ds.id,
    search: search,
    snapshotRows: ds.rows ? ds.rows.length : 0,
    samples: samples,
    active: active,
    profiles: profileView.profiles,
    profileCountText: profileView.profileCountText,
    canShowMore: profileView.canShowMore,
    canCollapse: profileView.canCollapse,
    showMoreText: profileView.showMoreText,
    table: tableView.table,
    tableSummary: tableView.tableSummary,
    tableHint: tableView.tableHint
  };
}

module.exports = {
  PROFILE_STEP: PROFILE_STEP,
  PROFILE_MAX: PROFILE_MAX,
  TABLE_PAGE_SIZE: TABLE_PAGE_SIZE,
  clone: clone,
  buildView: buildView
};
