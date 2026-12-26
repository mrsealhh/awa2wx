// Generated awa-chart component: draws normalized chart payloads with the shared
// Canvas 2D renderer (runtime/awa2wx-canvas.js) and hit-tests taps for tooltips.
// No business logic lives here; data comes from the page as chartData.
'use strict';

var canvasLib = null;
try {
  canvasLib = require('../../runtime/awa2wx-canvas.js');
} catch (err) {
  canvasLib = null;
}

function getDpr() {
  try {
    if (typeof wx !== 'undefined') {
      if (typeof wx.getWindowInfo === 'function') {
        var info = wx.getWindowInfo();
        if (info && info.pixelRatio) return info.pixelRatio;
      }
      if (typeof wx.getSystemInfoSync === 'function') {
        var sys = wx.getSystemInfoSync();
        if (sys && sys.pixelRatio) return sys.pixelRatio;
      }
    }
  } catch (err) {
    // fall through to 1
  }
  return 1;
}

function schedule(fn) {
  if (typeof setTimeout === 'function') return setTimeout(fn, 0);
  return 0;
}

function cancel(id) {
  if (id && typeof clearTimeout === 'function') {
    try { clearTimeout(id); } catch (err) { /* noop */ }
  }
}

Component({
  properties: {
    chartData: {
      type: null,
      value: null,
      observer: function () {
        this.scheduleDraw();
      }
    },
    height: {
      type: Number,
      value: 220,
      observer: function () {
        this.scheduleDraw();
      }
    },
    kind: {
      type: String,
      value: '',
      observer: function () {
        this.scheduleDraw();
      }
    },
    showLegend: {
      type: Boolean,
      value: true,
      observer: function () {
        this.scheduleDraw();
      }
    },
    slices: { type: null, value: null, observer: function () { this.scheduleDraw(); } },
    series: { type: null, value: null, observer: function () { this.scheduleDraw(); } },
    xLabels: { type: null, value: null, observer: function () { this.scheduleDraw(); } },
    categories: { type: null, value: null, observer: function () { this.scheduleDraw(); } },
    innerRadiusRatio: { type: null, value: null, observer: function () { this.scheduleDraw(); } },
    showSliceLabels: { type: null, value: null, observer: function () { this.scheduleDraw(); } },
    padding: { type: null, value: null, observer: function () { this.scheduleDraw(); } },
    smooth: { type: null, value: null, observer: function () { this.scheduleDraw(); } },
    showGridLines: { type: null, value: null, observer: function () { this.scheduleDraw(); } },
    showCrosshair: { type: null, value: null, observer: function () { this.scheduleDraw(); } },
    maxRenderPoints: { type: null, value: null, observer: function () { this.scheduleDraw(); } },
    showValueLabels: { type: null, value: null, observer: function () { this.scheduleDraw(); } },
    cornerRadius: { type: null, value: null, observer: function () { this.scheduleDraw(); } },
    usePortalTooltip: { type: null, value: null, observer: function () { this.scheduleDraw(); } }
  },

  data: {},

  lifetimes: {
    attached: function () {
      this.scheduleDraw();
    },
    ready: function () {
      this.scheduleDraw();
    },
    detached: function () {
      cancel(this._drawTimer);
      this._drawTimer = 0;
      this._canvas = null;
      this._ctx = null;
      this._payload = null;
    }
  },

  methods: {
    scheduleDraw: function () {
      var self = this;
      if (this._drawTimer) return;
      this._drawTimer = schedule(function () {
        self._drawTimer = 0;
        self.draw();
      });
    },

    buildPayload: function () {
      var raw = this.data ? this.data.chartData : null;
      var payload = raw && typeof raw === 'object' ? Object.assign({}, raw) : {};
      if (this.data && typeof this.data.kind === 'string' && this.data.kind) {
        payload.kind = this.data.kind;
      }
      if (this.data && typeof this.data.showLegend === 'boolean') {
        payload.showLegend = this.data.showLegend;
      }
      var optionKeys = [
        'slices', 'series', 'xLabels', 'categories', 'innerRadiusRatio', 'showSliceLabels',
        'padding', 'smooth', 'showGridLines', 'showCrosshair', 'maxRenderPoints',
        'showValueLabels', 'cornerRadius', 'usePortalTooltip'
      ];
      for (var i = 0; i < optionKeys.length; i++) {
        var key = optionKeys[i];
        if (!this.data || !Object.prototype.hasOwnProperty.call(this.data, key)) continue;
        var value = this.data[key];
        if (value === null || value === undefined || value === '') continue;
        payload[key] = value;
      }
      return payload;
    },

    draw: function (tooltip) {
      var self = this;
      if (!canvasLib) return;
      try {
        var query = null;
        if (typeof this.createSelectorQuery === 'function') {
          query = this.createSelectorQuery();
        } else if (typeof wx !== 'undefined' && typeof wx.createSelectorQuery === 'function') {
          query = wx.createSelectorQuery();
          if (query && typeof query.in === 'function') query = query.in(this);
        }
        if (!query) return;
        query.select('#chart-canvas').fields({ node: true, size: true, rect: true }).exec(function (results) {
          try {
            if (self._drawTimer) {
              cancel(self._drawTimer);
              self._drawTimer = 0;
            }
            var res = results && results[0];
            if (!res || !res.node) return;
            if (typeof res.left === 'number' || typeof res.top === 'number') {
              self._rect = {
                left: Number(res.left) || 0,
                top: Number(res.top) || 0,
                width: Number(res.width) || 0,
                height: Number(res.height) || 0
              };
            }
            self.paint(res, tooltip);
          } catch (err) {
            // Never throw out of the component draw path.
          }
        });
      } catch (err) {
        // Ignore unavailable selector query in non-WeChat hosts.
      }
    },

    paint: function (res, tooltip) {
      if (!canvasLib || !res || !res.node) return;
      var canvas = res.node;
      var ctx = typeof canvas.getContext === 'function' ? canvas.getContext('2d') : null;
      if (!ctx) return;
      var dpr = getDpr();
      var cssW = Number(res.width) || Number(this._rect && this._rect.width) || 300;
      var cssH = Number(this.data && this.data.height) || Number(res.height) || 220;
      canvas.width = Math.max(1, Math.round(cssW * dpr));
      canvas.height = Math.max(1, Math.round(cssH * dpr));
      if (typeof ctx.setTransform === 'function') ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      else if (typeof ctx.scale === 'function') ctx.scale(dpr, dpr);

      var payload = this.buildPayload();
      this._canvas = canvas;
      this._ctx = ctx;
      this._cssW = cssW;
      this._cssH = cssH;
      this._payload = payload;

      canvasLib.render(ctx, payload, cssW, cssH);
      if (tooltip && tooltip.hit) {
        var tx = tooltip.hit.x !== undefined ? Number(tooltip.hit.x) : Number(tooltip.x);
        var ty = tooltip.hit.y !== undefined ? Number(tooltip.hit.y) : Number(tooltip.y);
        canvasLib.drawTooltip(ctx, canvasLib.tooltipText(tooltip.hit), tx, ty, cssW, cssH);
      }
    },

    onTap: function (e) {
      try {
        if (!canvasLib) return;
        var detail = (e && e.detail) || {};
        var pageX = Number(detail.x);
        var pageY = Number(detail.y);
        if (!isFinite(pageX) || !isFinite(pageY)) return;
        var rect = this._rect || {};
        var x = pageX - (Number(rect.left) || 0);
        var y = pageY - (Number(rect.top) || 0);
        if (!this._payload) {
          this.draw();
          return;
        }
        var w = this._cssW || (Number(rect.width) || 300);
        var h = this._cssH || (Number(this.data && this.data.height) || 220);
        var hit = canvasLib.hitTest(this._payload, x, y, w, h);
        this.draw(hit ? { hit: hit, x: x, y: y } : null);
        if (typeof this.triggerEvent === 'function') {
          this.triggerEvent('tap', {
            x: x,
            y: y,
            hit: hit || null,
            text: hit ? canvasLib.tooltipText(hit) : ''
          });
        }
      } catch (err) {
        // Tap handling must never crash the page.
      }
    }
  }
});
