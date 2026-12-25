// awa2wx Canvas 2D chart renderer (pure, dependency-free).
// Used by the generated `awa-chart` mini-program component and the browser preview.
// Exports render/hitTest/drawTooltip plus the resolved layout so Node tests can assert
// without a real canvas: pass a recording canvas context and inspect calls/statistics.
(function (root) {
  'use strict';

  var DEFAULT_PALETTE = ['#d97706', '#0f766e', '#2563eb', '#be123c', '#7c3aed', '#0891b2', '#65a30d', '#db2777'];

  function num(v, fallback) {
    var n = Number(v);
    return isFinite(n) ? n : (fallback === undefined ? 0 : fallback);
  }

  function normPayload(payload) {
    payload = payload || {};
    var kind = String(payload.kind || payload.Kind || 'bar').toLowerCase();
    if (kind === 'donut') kind = 'donut';
    var categories = payload.categories || payload.Categories || [];
    if (!Array.isArray(categories)) categories = [];
    categories = categories.map(function (c) { return String(c); });
    var seriesIn = payload.series || payload.Series || [];
    if (!Array.isArray(seriesIn)) seriesIn = [];
    var series = seriesIn.map(function (s, i) {
      s = s || {};
      var values = s.values || s.Values || [];
      if (!Array.isArray(values)) values = [];
      return {
        name: String(s.name || s.Name || ('Series ' + (i + 1))),
        color: String(s.color || s.Color || DEFAULT_PALETTE[i % DEFAULT_PALETTE.length]),
        values: values.map(function (v) { return num(v, NaN); })
      };
    });
    var slices = payload.slices || payload.Slices;
    if (!Array.isArray(slices)) {
      // Pie convenience form: payload.values / payload.labels or first series (also accepts C# PascalCase Values)
      if (Array.isArray(payload.values)) slices = payload.values;
      else if (Array.isArray(payload.Values)) slices = payload.Values;
      else if (series.length === 1) slices = series[0].values;
      else slices = [];
    }
    var sliceLabels = payload.labels || payload.Labels || categories;
    if (!Array.isArray(sliceLabels)) sliceLabels = [];
    var sliceValues = slices.map(function (v) { return num(v, 0); }).map(function (v) { return v < 0 ? 0 : v; });
    if (kind === 'pie' || kind === 'donut') {
      categories = sliceValues.map(function (_, i) { return String(sliceLabels[i] !== undefined ? sliceLabels[i] : ('Item ' + (i + 1))); });
    }
    return {
      kind: kind === 'line' || kind === 'pie' || kind === 'donut' ? kind : 'bar',
      categories: categories,
      series: series,
      sliceValues: sliceValues,
      stacked: !!(payload.stacked || payload.Stacked),
      showLegend: payload.showLegend !== undefined ? !!payload.showLegend : (payload.ShowLegend !== undefined ? !!payload.ShowLegend : true),
      showValues: !!(payload.showValues || payload.ShowValues)
    };
  }

  function computeLayout(p, width, height) {
    var w = Math.max(1, num(width, 320));
    var h = Math.max(1, num(height, 220));
    var legendEntries = [];
    if (p.kind === 'pie' || p.kind === 'donut') {
      for (var i = 0; i < p.categories.length; i++) {
        if (p.sliceValues[i] > 0) {
          legendEntries.push({ label: p.categories[i], color: DEFAULT_PALETTE[i % DEFAULT_PALETTE.length], value: p.sliceValues[i] });
        }
      }
    } else {
      for (var j = 0; j < p.series.length; j++) {
        legendEntries.push({ label: p.series[j].name, color: p.series[j].color });
      }
    }
    var showLegend = p.showLegend && legendEntries.length > 0;
    var padLeft = 40, padRight = 14, padTop = showLegend ? 26 : 12, padBottom = 24;
    return {
      width: w,
      height: h,
      plot: { x: padLeft, y: padTop, w: Math.max(1, w - padLeft - padRight), h: Math.max(1, h - padTop - padBottom) },
      legend: showLegend ? { x: 12, y: 8, entries: legendEntries } : null
    };
  }

  function seriesRange(p) {
    var min = 0, max = 0;
    if (p.kind === 'bar' && p.stacked) {
      for (var c = 0; c < p.categories.length; c++) {
        var sum = 0;
        for (var s = 0; s < p.series.length; s++) {
          var v = p.series[s].values[c];
          if (isFinite(v) && v > 0) sum += v;
        }
        if (sum > max) max = sum;
      }
    } else {
      for (var si = 0; si < p.series.length; si++) {
        var vals = p.series[si].values;
        for (var ci = 0; ci < vals.length; ci++) {
          var val = vals[ci];
          if (!isFinite(val)) continue;
          if (val < min) min = val;
          if (val > max) max = val;
        }
      }
    }
    if (max === min) max = min + 1;
    // Add a small headroom so top labels are not clipped.
    if (max > 0) max = max + (max - min) * 0.06;
    return { min: min, max: max };
  }

  function niceTicks(min, max, count) {
    var span = max - min;
    if (!(span > 0)) return [min];
    var step = span / Math.max(1, count);
    var mag = Math.pow(10, Math.floor(Math.log(step) / Math.LN10));
    var norm = step / mag;
    var nice = norm <= 1 ? 1 : norm <= 2 ? 2 : norm <= 5 ? 5 : 10;
    step = nice * mag;
    var ticks = [];
    var start = Math.floor(min / step) * step;
    for (var t = start; t <= max + step * 0.5; t += step) {
      if (t >= min - step * 0.5) ticks.push(Math.round(t / step) * step);
    }
    return ticks;
  }

  function shortNum(v) {
    var a = Math.abs(v);
    if (a >= 1000000) return (v / 1000000).toFixed(a >= 10000000 ? 0 : 1) + 'M';
    if (a >= 1000) return (v / 1000).toFixed(a >= 10000 ? 0 : 1) + 'k';
    if (Math.abs(v - Math.round(v)) < 1e-9) return String(Math.round(v));
    return v.toFixed(1);
  }

  function callIf(ctx, name) {
    if (ctx && typeof ctx[name] === 'function') {
      ctx[name].apply(ctx, Array.prototype.slice.call(arguments, 2));
    }
  }

  function drawLegend(ctx, p, layout) {
    if (!layout.legend) return;
    var items = layout.legend.entries;
    var x = layout.legend.x;
    var y = layout.legend.y;
    ctx.font = '11px sans-serif';
    ctx.textBaseline = 'middle';
    for (var i = 0; i < items.length; i++) {
      var label = items[i].label;
      if (label.length > 12) label = label.slice(0, 11) + '…';
      var textW = (ctx.measureText ? ctx.measureText(label).width : label.length * 6.5) || 40;
      if (x + 12 + textW > layout.width - 6 && x > layout.legend.x) {
        break; // keep legend single-line; overflow items are still hit-testable
      }
      ctx.fillStyle = items[i].color;
      if (typeof ctx.fillRect === 'function') ctx.fillRect(x, y, 8, 8);
      ctx.fillStyle = '#4b5563';
      ctx.fillText(label, x + 12, y + 4);
      x += 12 + textW + 14;
    }
  }

  function drawAxes(ctx, p, layout, range) {
    var plot = layout.plot;
    var ticks = niceTicks(range.min, range.max, 4);
    ctx.strokeStyle = '#e5e7eb';
    ctx.fillStyle = '#9ca3af';
    ctx.lineWidth = 1;
    ctx.font = '10px sans-serif';
    ctx.textAlign = 'right';
    ctx.textBaseline = 'middle';
    for (var i = 0; i < ticks.length; i++) {
      var t = ticks[i];
      var y = plot.y + plot.h - ((t - range.min) / (range.max - range.min)) * plot.h;
      callIf(ctx, 'beginPath');
      callIf(ctx, 'moveTo', plot.x, y);
      callIf(ctx, 'lineTo', plot.x + plot.w, y);
      callIf(ctx, 'stroke');
      ctx.fillText(shortNum(t), plot.x - 6, y);
    }
    // x labels (thin out when crowded)
    ctx.textAlign = 'center';
    ctx.textBaseline = 'top';
    var n = p.categories.length;
    var maxLabels = Math.max(1, Math.floor(plot.w / 46));
    var step = Math.max(1, Math.ceil(n / maxLabels));
    for (var c = 0; c < n; c += step) {
      var label = p.categories[c];
      if (label.length > 8) label = label.slice(0, 7) + '…';
      var cx = plot.x + (n === 0 ? plot.w / 2 : (c + 0.5) * plot.w / n);
      ctx.fillText(label, cx, plot.y + plot.h + 6);
    }
    ctx.textAlign = 'left';
    ctx.textBaseline = 'alphabetic';
  }

  function barRects(p, layout, range) {
    var plot = layout.plot;
    var n = Math.max(1, p.categories.length);
    var groups = p.stacked ? 1 : Math.max(1, p.series.length);
    var slot = plot.w / n;
    var groupW = Math.min(slot * 0.72, 64);
    var barW = Math.max(1, groupW / groups - (groups > 1 ? 2 : 0));
    var rects = [];
    var baseY = function (v) {
      return plot.y + plot.h - ((v - range.min) / (range.max - range.min)) * plot.h;
    };
    for (var c = 0; c < p.categories.length; c++) {
      var groupX = plot.x + c * slot + (slot - groupW) / 2;
      for (var s = 0; s < p.series.length; s++) {
        var v = p.series[s].values[c];
        if (!isFinite(v)) continue;
        var x, value, bottomValue, topValue;
        if (p.stacked) {
          var prev = 0;
          for (var k = 0; k < s; k++) {
            var pv = p.series[k].values[c];
            if (isFinite(pv) && pv > 0) prev += pv;
          }
          if (v <= 0) continue;
          value = prev + v;
          bottomValue = prev;
          topValue = value;
          x = groupX;
        } else {
          value = v;
          bottomValue = Math.min(0, v);
          topValue = Math.max(0, v);
          x = groupX + s * (barW + 2);
        }
        var yTop = baseY(topValue);
        var yBottom = baseY(bottomValue);
        rects.push({
          x: x, y: yTop, w: barW, h: Math.max(1, yBottom - yTop),
          index: c, seriesIndex: s, value: v, base: p.stacked ? prev : 0,
          color: p.series[s].color, label: p.categories[c], seriesName: p.series[s].name
        });
      }
    }
    return rects;
  }

  function linePoints(p, layout, range) {
    var plot = layout.plot;
    var n = Math.max(1, p.categories.length);
    var result = [];
    for (var s = 0; s < p.series.length; s++) {
      var pts = [];
      for (var c = 0; c < p.categories.length; c++) {
        var v = p.series[s].values[c];
        if (!isFinite(v)) continue;
        var x = plot.x + (c + 0.5) * plot.w / n;
        var y = plot.y + plot.h - ((v - range.min) / (range.max - range.min)) * plot.h;
        pts.push({ x: x, y: y, value: v, index: c, seriesIndex: s, label: p.categories[c], seriesName: p.series[s].name, color: p.series[s].color });
      }
      result.push(pts);
    }
    return result;
  }

  function pieSlices(p, layout) {
    var total = 0;
    for (var i = 0; i < p.sliceValues.length; i++) total += p.sliceValues[i];
    var cx = layout.width / 2;
    var cy = layout.plot.y + layout.plot.h / 2;
    var radius = Math.max(8, Math.min(layout.plot.w, layout.plot.h) * 0.42);
    var donut = p.kind === 'donut';
    var inner = donut ? radius * 0.56 : 0;
    var slices = [];
    if (!(total > 0)) return { slices: slices, cx: cx, cy: cy, radius: radius, inner: inner, total: 0 };
    var angle = -Math.PI / 2;
    for (var j = 0; j < p.sliceValues.length; j++) {
      var v = p.sliceValues[j];
      if (!(v > 0)) continue;
      var sweep = (v / total) * Math.PI * 2;
      slices.push({
        start: angle, end: angle + sweep, value: v, index: j,
        label: p.categories[j], color: DEFAULT_PALETTE[j % DEFAULT_PALETTE.length],
        mid: angle + sweep / 2
      });
      angle += sweep;
    }
    return { slices: slices, cx: cx, cy: cy, radius: radius, inner: inner, total: total };
  }

  function drawEmpty(ctx, layout, text) {
    ctx.fillStyle = '#9ca3af';
    ctx.font = '12px sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(text || '暂无数据', layout.width / 2, layout.height / 2);
    ctx.textAlign = 'left';
    ctx.textBaseline = 'alphabetic';
  }

  function render(ctx, payload, width, height) {
    var p = normPayload(payload);
    var layout = computeLayout(p, width, height);
    var stats = { kind: p.kind, bars: 0, lines: 0, points: 0, slices: 0, width: layout.width, height: layout.height, empty: false };
    if (!ctx) return stats;
    callIf(ctx, 'clearRect', 0, 0, layout.width, layout.height);
    if (p.kind === 'pie' || p.kind === 'donut') {
      var total = 0;
      for (var i = 0; i < p.sliceValues.length; i++) total += p.sliceValues[i];
      var pie = pieSlices(p, layout);
      if (!(total > 0)) {
        stats.empty = true;
        drawEmpty(ctx, layout);
        drawLegend(ctx, p, layout);
        return stats;
      }
      for (var si = 0; si < pie.slices.length; si++) {
        var sl = pie.slices[si];
        callIf(ctx, 'beginPath');
        callIf(ctx, 'moveTo', pie.cx, pie.cy);
        callIf(ctx, 'arc', pie.cx, pie.cy, pie.radius, sl.start, sl.end);
        callIf(ctx, 'closePath');
        ctx.fillStyle = sl.color;
        callIf(ctx, 'fill');
        if (pie.inner > 0 && typeof ctx.arc === 'function') {
          callIf(ctx, 'beginPath');
          callIf(ctx, 'arc', pie.cx, pie.cy, pie.inner, 0, Math.PI * 2, true);
          ctx.fillStyle = '#ffffff';
          callIf(ctx, 'fill');
        }
        stats.slices++;
      }
      drawLegend(ctx, p, layout);
      stats.total = total;
      return stats;
    }
    // Bar / line
    var hasData = false;
    for (var s = 0; s < p.series.length && !hasData; s++) {
      for (var c = 0; c < p.categories.length; c++) {
        if (isFinite(p.series[s].values[c])) { hasData = true; break; }
      }
    }
    if (!hasData) {
      stats.empty = true;
      drawEmpty(ctx, layout);
      drawLegend(ctx, p, layout);
      return stats;
    }
    var range = seriesRange(p);
    drawAxes(ctx, p, layout, range);
    if (p.kind === 'bar') {
      var rects = barRects(p, layout, range);
      for (var r = 0; r < rects.length; r++) {
        var rect = rects[r];
        ctx.fillStyle = rect.color;
        if (typeof ctx.fillRect === 'function') ctx.fillRect(rect.x, rect.y, rect.w, rect.h);
      }
      stats.bars = rects.length;
    } else {
      var seriesPts = linePoints(p, layout, range);
      for (var ls = 0; ls < seriesPts.length; ls++) {
        var pts = seriesPts[ls];
        if (pts.length === 0) continue;
        ctx.strokeStyle = p.series[ls].color;
        ctx.lineWidth = 2;
        callIf(ctx, 'beginPath');
        for (var pi = 0; pi < pts.length; pi++) {
          if (pi === 0) callIf(ctx, 'moveTo', pts[pi].x, pts[pi].y);
          else callIf(ctx, 'lineTo', pts[pi].x, pts[pi].y);
        }
        callIf(ctx, 'stroke');
        ctx.fillStyle = p.series[ls].color;
        for (var qi = 0; qi < pts.length; qi++) {
          callIf(ctx, 'beginPath');
          callIf(ctx, 'arc', pts[qi].x, pts[qi].y, 2.5, 0, Math.PI * 2);
          callIf(ctx, 'fill');
          stats.points++;
        }
        stats.lines++;
      }
    }
    drawLegend(ctx, p, layout);
    return stats;
  }

  function hitTest(payload, x, y, width, height) {
    var p = normPayload(payload);
    var layout = computeLayout(p, width, height);
    if (p.kind === 'pie' || p.kind === 'donut') {
      var pie = pieSlices(p, layout);
      var dx = x - pie.cx, dy = y - pie.cy;
      var dist = Math.sqrt(dx * dx + dy * dy);
      if (dist > pie.radius || dist < pie.inner) return null;
      var angle = Math.atan2(dy, dx);
      if (angle < -Math.PI / 2) angle += Math.PI * 2;
      for (var i = 0; i < pie.slices.length; i++) {
        var sl = pie.slices[i];
        if (angle >= sl.start && angle <= sl.end) {
          return { kind: p.kind, index: sl.index, seriesIndex: 0, label: sl.label, value: sl.value, color: sl.color };
        }
      }
      return null;
    }
    var range = seriesRange(p);
    if (p.kind === 'bar') {
      var rects = barRects(p, layout, range);
      for (var r = rects.length - 1; r >= 0; r--) {
        var rect = rects[r];
        if (x >= rect.x && x <= rect.x + rect.w && y >= rect.y && y <= rect.y + rect.h) {
          return { kind: 'bar', index: rect.index, seriesIndex: rect.seriesIndex, label: rect.label, seriesName: rect.seriesName, value: rect.value, color: rect.color };
        }
      }
      return null;
    }
    var seriesPts = linePoints(p, layout, range);
    var best = null, bestDist = 24;
    for (var s = 0; s < seriesPts.length; s++) {
      for (var k = 0; k < seriesPts[s].length; k++) {
        var pt = seriesPts[s][k];
        var d = Math.sqrt((x - pt.x) * (x - pt.x) + (y - pt.y) * (y - pt.y));
        if (d < bestDist) {
          bestDist = d;
          best = { kind: 'line', index: pt.index, seriesIndex: pt.seriesIndex, label: pt.label, seriesName: pt.seriesName, value: pt.value, color: pt.color, x: pt.x, y: pt.y };
        }
      }
    }
    return best;
  }

  function tooltipText(hit) {
    if (!hit) return '';
    var label = hit.label || '';
    if (hit.seriesName) label = label ? (label + ' · ' + hit.seriesName) : hit.seriesName;
    return label ? (label + ': ' + shortNum(num(hit.value, 0))) : shortNum(num(hit.value, 0));
  }

  function drawTooltip(ctx, text, x, y, width, height) {
    if (!ctx || !text) return;
    ctx.font = '11px sans-serif';
    var textW = (ctx.measureText ? ctx.measureText(text).width : text.length * 6.5) || 60;
    var boxW = textW + 14, boxH = 22;
    var bx = Math.max(4, Math.min(width - boxW - 4, x + 8));
    var by = Math.max(4, Math.min(height - boxH - 4, y - boxH - 6));
    ctx.fillStyle = 'rgba(17,24,39,0.92)';
    if (typeof ctx.fillRect === 'function') ctx.fillRect(bx, by, boxW, boxH);
    ctx.fillStyle = '#ffffff';
    ctx.textAlign = 'left';
    ctx.textBaseline = 'middle';
    ctx.fillText(text, bx + 7, by + boxH / 2);
    ctx.textBaseline = 'alphabetic';
  }

  var api = {
    palette: DEFAULT_PALETTE,
    normalize: normPayload,
    computeLayout: computeLayout,
    render: render,
    hitTest: hitTest,
    tooltipText: tooltipText,
    drawTooltip: drawTooltip
  };

  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  if (root) root.Awa2WxCanvas = api;
})(typeof globalThis !== 'undefined' ? globalThis : (typeof window !== 'undefined' ? window : this));
