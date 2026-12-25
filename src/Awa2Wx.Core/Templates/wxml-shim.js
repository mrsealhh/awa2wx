// Browser-side WXML/WXSS preview shim for the spike (preview only, NOT part of the mini program).
// It interprets the WXML subset emitted by the spike compiler: wx:if/elif/else, wx:for,
// {{expr}}, bindtap/bindinput, data-*, and drives the generated Page() code through setData().
(function () {
  'use strict';

  var pendingConfig = null;
  window.Page = function (config) { pendingConfig = config; };
  window.App = function (config) { pendingConfig = pendingConfig || config; };
  window.getApp = function () { return {}; };

  var exprCache = {};
  function evalExpr(expr, scope) {
    var fn = exprCache[expr];
    if (!fn) {
      try {
        fn = new Function('__scope', 'with (__scope) { return (' + expr + '); }');
      } catch (err) {
        console.error('[preview] invalid expression:', expr, err);
        fn = function () { return ''; };
      }
      exprCache[expr] = fn;
    }
    try {
      return fn(scope);
    } catch (err) {
      console.warn('[preview] expression failed:', expr, err);
      return '';
    }
  }

  function interpText(raw, scope) {
    if (raw == null) return '';
    return String(raw).replace(/\{\{([\s\S]+?)\}\}/g, function (_, expr) {
      var v = evalExpr(expr, scope);
      return v == null ? '' : String(v);
    });
  }

  function interpValue(raw, scope) {
    if (raw == null) return '';
    var m = String(raw).match(/^\s*\{\{([\s\S]+?)\}\}\s*$/);
    if (m) return evalExpr(m[1], scope);
    return interpText(raw, scope);
  }

  function camel(name) {
    return name.replace(/-([a-z])/g, function (_, ch) { return ch.toUpperCase(); });
  }

  function stringifyClass(str) {
    return String(str || '').replace(/\s+/g, ' ').trim();
  }

  var page = null;
  var root = null;
  var templateNodes = null;
  var started = false;
  var scheduled = false;

  function makeBaseScope() {
    return Object.create(page.data || {});
  }

  function chartNum(value, fallback) {
    var n = Number(value);
    return isFinite(n) && n > 0 ? n : fallback;
  }

  // Preview-only lowering of <awa-chart> to an HTML <canvas> drawn by the shared
  // awa2wx-canvas.js renderer (same payload/layout/hit-test code as the mini program).
  function renderChart(parentDom, el, scope) {
    var host = document.createElement('div');
    host.className = 'awa-chart';
    var hostStyle = el.getAttribute('style');
    if (hostStyle) host.setAttribute('style', interpText(hostStyle, scope));

    var dataset = {};
    var tapHandler = null;
    for (var a = 0; a < el.attributes.length; a++) {
      var attr = el.attributes[a];
      if (attr.name.indexOf('data-') === 0) {
        dataset[camel(attr.name.slice(5))] = interpValue(attr.value, scope);
      } else if (attr.name === 'bind:tap' || attr.name === 'bindtap') {
        tapHandler = attr.value.trim();
      }
    }

    var height = chartNum(interpText(el.getAttribute('height') || '220', scope), 220);
    var bound = interpValue(el.getAttribute('chart-data') || el.getAttribute('chartData') || '', scope);
    var payload = bound && typeof bound === 'object' ? Object.assign({}, bound) : {};
    var kindOverride = interpText(el.getAttribute('kind') || '', scope).trim();
    if (kindOverride) payload.kind = kindOverride;
    var legendAttr = el.getAttribute('show-legend');
    if (legendAttr != null) {
      var legendVal = interpValue(legendAttr, scope);
      payload.showLegend = legendVal === true || legendVal === 'true' || legendVal === 1 || legendVal === '1';
    }

    var canvas = document.createElement('canvas');
    canvas.className = 'awa-chart-canvas';
    canvas.style.display = 'block';
    canvas.style.width = '100%';
    canvas.style.height = height + 'px';
    host.appendChild(canvas);
    parentDom.appendChild(host);

    var state = { payload: payload, width: 0, height: height, lib: window.Awa2WxCanvas || null };

    function paint(tooltip) {
      var lib = window.Awa2WxCanvas || state.lib;
      if (!lib) return null;
      var width = host.clientWidth || canvas.clientWidth || 320;
      var dpr = (typeof window !== 'undefined' && window.devicePixelRatio) || 1;
      canvas.width = Math.max(1, Math.round(width * dpr));
      canvas.height = Math.max(1, Math.round(height * dpr));
      canvas.style.width = '100%';
      canvas.style.height = height + 'px';
      var ctx = canvas.getContext ? canvas.getContext('2d') : null;
      if (!ctx) return null;
      if (typeof ctx.setTransform === 'function') ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      else if (typeof ctx.scale === 'function') ctx.scale(dpr, dpr);
      state.lib = lib;
      state.width = width;
      var stats = lib.render(ctx, state.payload, width, height);
      if (tooltip && tooltip.hit) {
        var tx = tooltip.hit.x !== undefined ? tooltip.hit.x : tooltip.x;
        var ty = tooltip.hit.y !== undefined ? tooltip.hit.y : tooltip.y;
        lib.drawTooltip(ctx, lib.tooltipText(tooltip.hit), tx, ty, width, height);
      }
      return stats;
    }

    canvas.addEventListener('click', function (evt) {
      var lib = state.lib || window.Awa2WxCanvas;
      if (!lib) return;
      var rect = canvas.getBoundingClientRect ? canvas.getBoundingClientRect() : { left: 0, top: 0 };
      var x = evt.clientX - rect.left;
      var y = evt.clientY - rect.top;
      var w = state.width || host.clientWidth || 320;
      var hit = lib.hitTest(state.payload, x, y, w, height);
      paint(hit ? { hit: hit, x: x, y: y } : null);
      if (tapHandler) {
        invoke(tapHandler, {
          type: 'tap',
          currentTarget: { dataset: dataset },
          target: { dataset: dataset },
          detail: { x: x, y: y, hit: hit || null, text: hit ? lib.tooltipText(hit) : '' }
        });
      }
    });

    paint(null);
  }

  function isKnownPreviewTag(tag) {
    return tag === 'view' || tag === 'text' || tag === 'span' || tag === 'input' || tag === 'button'
      || tag === 'image' || tag === 'img' || tag === 'scroll-view' || tag === 'block' || tag === 'awa-chart';
  }

  // M1 preview: custom components render as labeled placeholders (tag + attrs); full stateful
  // component execution in the browser preview is not supported yet.
  function renderComponentPlaceholder(parentDom, el, tag, scope) {
    var host = document.createElement('div');
    host.className = 'awa-component';
    host.setAttribute('data-component', tag);
    host.setAttribute('style', 'display:block;margin:4px 0;padding:6px 8px;border:1px dashed #c9bfae;border-radius:8px;background:rgba(217,119,6,0.06);color:#7a7468;font-size:11px;line-height:1.4;');
    var hostClass = el.getAttribute('class');
    if (hostClass) {
      var extraClass = stringifyClass(interpText(hostClass, scope));
      if (extraClass) host.className += ' ' + extraClass;
    }
    var parts = ['<' + tag + '>'];
    for (var i = 0; i < el.attributes.length; i++) {
      var attr = el.attributes[i];
      if (attr.name.indexOf('wx:') === 0) continue;
      if (attr.name === 'class') continue;
      parts.push(attr.name + '=' + interpText(attr.value, scope));
    }
    var label = document.createElement('span');
    label.className = 'awa-component-label';
    label.textContent = parts.join(' ');
    host.appendChild(label);
    parentDom.appendChild(host);
  }

  function renderElement(parentDom, el, scope) {
    var tag = el.tagName.toLowerCase();
    if (tag === 'block') {
      renderNodes(parentDom, el.childNodes, scope);
      return;
    }
    if (tag === 'awa-chart') {
      renderChart(parentDom, el, scope);
      return;
    }
    if (!isKnownPreviewTag(tag)) {
      renderComponentPlaceholder(parentDom, el, tag, scope);
      return;
    }

    // HTML parsing turns WXML <image> into <img>, so accept both spellings here.
    var isImage = tag === 'image' || tag === 'img';
    var domTag = tag === 'view' || tag === 'scroll-view' ? 'div' : tag === 'text' ? 'span' : isImage ? 'img' : tag;
    var domEl;
    if (domTag === 'input') domEl = document.createElement('input');
    else if (domTag === 'img') {
      domEl = document.createElement('img');
      domEl.alt = '';
      domEl.style.objectFit = 'contain';
    }
    else domEl = document.createElement(tag === 'app-icon' ? 'span' : domTag);

    var dataset = {};
    var bindings = [];

    for (var i = 0; i < el.attributes.length; i++) {
      var attr = el.attributes[i];
      var name = attr.name;
      var raw = attr.value;
      if (name.indexOf('wx:') === 0) continue;
      if (name.indexOf('data-') === 0) {
        dataset[camel(name.slice(5))] = interpValue(raw, scope);
        continue;
      }
      if (name.indexOf('bind') === 0 || name.indexOf('catch') === 0) {
        bindings.push({ event: name.replace(/^(bind|catch)/, '').replace(/^[:.]/, ''), handler: raw.trim() });
        continue;
      }
      if (name === 'class') {
        domEl.className = stringifyClass(interpText(raw, scope));
      } else if (name === 'style') {
        domEl.setAttribute('style', interpText(raw, scope));
      } else if (name === 'value') {
        var value = interpValue(raw, scope);
        if (tag === 'input') domEl.value = value == null ? '' : String(value);
        else domEl.setAttribute('value', value == null ? '' : String(value));
      } else if (name === 'src' || name === 'id' || name === 'placeholder' || name === 'type' || name === 'disabled') {
        domEl.setAttribute(name, interpText(raw, scope));
      } else if (name === 'mode' && isImage) {
        var fit = raw === 'aspectFill' ? 'cover' : raw === 'aspectFit' ? 'contain' : raw === 'scaleToFill' ? 'fill' : 'none';
        domEl.style.objectFit = fit;
      } else if (name === 'scroll-y') {
        if (raw === 'true' || raw === '') domEl.style.overflowY = 'auto';
      } else if (name === 'scroll-x') {
        if (raw === 'true' || raw === '') domEl.style.overflowX = 'auto';
      } else {
        domEl.setAttribute(name, interpText(raw, scope));
      }
    }

    bindings.forEach(function (binding) {
      var handler = binding.handler;
      if (binding.event === 'tap' || binding.event === 'longpress') {
        domEl.addEventListener('click', function (evt) {
          evt.stopPropagation();
          invoke(handler, { type: 'tap', currentTarget: { dataset: dataset }, target: { dataset: dataset }, detail: {} });
        });
      } else if (binding.event === 'input') {
        domEl.addEventListener('input', function (evt) {
          invoke(handler, { type: 'input', currentTarget: { dataset: dataset }, target: { dataset: dataset }, detail: { value: evt.target.value } });
        });
      }
    });

    if (tag !== 'input') {
      renderNodes(domEl, el.childNodes, scope);
    }    parentDom.appendChild(domEl);
  }

  function invoke(handler, event) {
    var fn = page[handler];
    if (typeof fn !== 'function') {
      console.warn('[preview] missing page handler:', handler);
      return;
    }
    try {
      fn.call(page, event);
    } catch (err) {
      console.error('[preview] handler failed:', handler, err);
    }
  }

  function renderNodes(parentDom, nodes, scope) {
    var chainActive = false;
    for (var i = 0; i < nodes.length; i++) {
      var node = nodes[i];
      if (node.nodeType === 3) {
        var text = interpText(node.nodeValue, scope).replace(/\s+/g, ' ');
        if (text.trim().length > 0) {
          parentDom.appendChild(document.createTextNode(text.trim()));
        }
        continue;
      }
      if (node.nodeType !== 1) continue;
      var el = node;

      if (el.hasAttribute('wx:for')) {
        var list = interpValue(el.getAttribute('wx:for'), scope);
        if (!list || !list.length) {
          chainActive = false;
          continue;
        }
        var itemName = el.getAttribute('wx:for-item') || 'item';
        var idxName = el.getAttribute('wx:for-index') || 'index';
        for (var k = 0; k < list.length; k++) {
          var childScope = Object.create(scope);
          childScope[itemName] = list[k];
          childScope[idxName] = k;
          if (el.hasAttribute('wx:if') && !interpValue(el.getAttribute('wx:if'), childScope)) continue;
          renderElement(parentDom, el, childScope);
        }
        chainActive = false;
        continue;
      }

      if (el.hasAttribute('wx:if')) {
        chainActive = !!interpValue(el.getAttribute('wx:if'), scope);
        if (!chainActive) continue;
      } else if (el.hasAttribute('wx:elif')) {
        var hit = !chainActive && !!interpValue(el.getAttribute('wx:elif'), scope);
        if (hit) chainActive = true;
        if (!hit) continue;
      } else if (el.hasAttribute('wx:else')) {
        if (chainActive) continue;
        chainActive = true;
      } else {
        chainActive = false;
      }

      renderElement(parentDom, el, scope);
    }
  }

  function renderNow() {
    if (!root || !templateNodes) return;
    var active = document.activeElement;
    var restoreId = active && active.id ? active.id : null;
    var selStart = null;
    var selEnd = null;
    if (restoreId && typeof active.selectionStart === 'number') {
      selStart = active.selectionStart;
      selEnd = active.selectionEnd;
    }

    root.innerHTML = '';
    renderNodes(root, templateNodes, makeBaseScope());

    if (restoreId) {
      var next = document.getElementById(restoreId);
      if (next && typeof next.focus === 'function') {
        next.focus();
        if (selStart != null && typeof next.setSelectionRange === 'function') {
          try { next.setSelectionRange(selStart, selEnd); } catch (_) { /* noop */ }
        }
      }
    }
  }

  function scheduleRender() {
    if (!started || scheduled) return;
    scheduled = true;
    window.requestAnimationFrame(function () {
      scheduled = false;
      renderNow();
    });
  }

  function applyQuery(params) {
    if (!params) return;
    var sample = params.get('sample');
    if (sample && typeof page.__event === 'function') {
      page.__event({ currentTarget: { dataset: { evt: 'SelectSample', arg0: sample } }, detail: {} });
    }
    var tab = params.get('tab');
    if (tab && typeof page.__event === 'function') {
      page.__event({ currentTarget: { dataset: { evt: 'SwitchTab', arg0: tab } }, detail: {} });
    }
    if (params.get('dark') === '1' && typeof page.ToggleTheme === 'function' && !page.data.dark) {
      page.ToggleTheme({});
    }
  }

  window.__AwauiPreview = {
    start: function (wxml, rootEl, params) {
      if (!pendingConfig) throw new Error('[preview] Page() was not called; load modules.js before starting the preview.');
      page = Object.create(pendingConfig);
      page.data = JSON.parse(JSON.stringify(pendingConfig.data || {}));
      page.setData = function (patch, cb) {
        var keys = Object.keys(patch || {});
        for (var i = 0; i < keys.length; i++) this.data[keys[i]] = patch[keys[i]];
        scheduleRender();
        if (typeof cb === 'function') cb();
      };

      var doc = new DOMParser().parseFromString('<body>' + wxml + '</body>', 'text/html');
      templateNodes = doc.body.childNodes;
      root = rootEl;

      if (typeof page.onLoad === 'function') page.onLoad({});
      applyQuery(params);
      started = true;
      renderNow();
      if (typeof page.onReady === 'function') page.onReady({});
      window.__awauiPage = page;
    }
  };
})();
