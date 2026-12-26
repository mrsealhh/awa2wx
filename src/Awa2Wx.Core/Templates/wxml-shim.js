// Browser-side WXML/WXSS preview shim for the spike (preview only, NOT part of the mini program).
// It interprets the WXML subset emitted by the spike compiler: wx:if/elif/else, wx:for,
// {{expr}}, bindtap/bindinput, data-*, and drives the generated Page()/Component() code through setData().
// Since v0.7 custom components render their real WXML with props, slots and persistent state;
// components without a preview module fall back to a passive placeholder.
(function () {
  'use strict';

  var pendingConfig = null;
  var pendingComponentConfig = null;
  window.Page = function (config) { pendingConfig = config; };
  window.Component = function (config) { pendingComponentConfig = config; };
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

  function deepClone(v) {
    if (v === undefined) return undefined;
    try { return JSON.parse(JSON.stringify(v)); } catch (_) { return v; }
  }

  function sameValue(a, b) {
    if (a === b) return true;
    try { return JSON.stringify(a) === JSON.stringify(b); } catch (_) { return false; }
  }

  function setDataPath(target, key, value) {
    var parts = String(key).split('.');
    var obj = target;
    for (var i = 0; i < parts.length - 1; i++) {
      var part = parts[i].replace(/\[(\d+)\]/g, '.$1').split('.');
      for (var j = 0; j < part.length; j++) {
        if (!part[j]) continue;
        if (obj[part[j]] == null || typeof obj[part[j]] !== 'object') obj[part[j]] = {};
        obj = obj[part[j]];
      }
    }
    var last = parts[parts.length - 1].replace(/\[(\d+)\]/g, '.$1').split('.');
    for (var k = 0; k < last.length - 1; k++) {
      if (!last[k]) continue;
      if (obj[last[k]] == null || typeof obj[last[k]] !== 'object') obj[last[k]] = {};
      obj = obj[last[k]];
    }
    obj[last[last.length - 1]] = value;
  }

  var page = null;
  var root = null;
  var templateNodes = null;
  var started = false;
  var scheduled = false;
  var rendering = false;
  var renderAgain = false;

  var componentInstances = {};
  var componentSeen = {};
  var componentTemplateCache = {};

  function makeBaseScope() {
    return Object.create(page.data || {});
  }

  function parseTemplate(wxml) {
    // HTML's textarea is a raw-text element, not void. Close WXML's
    // self-closing textarea explicitly or HTML parsing consumes its siblings.
    wxml = wxml.replace(/<textarea\b((?:"[^"]*"|'[^']*'|[^"'<>])*)\/>/gi, '<textarea$1></textarea>');
    var doc = new DOMParser().parseFromString('<body>' + wxml + '</body>', 'text/html');
    return doc.body.childNodes;
  }

  function chartNum(value, fallback) {
    var n = Number(value);
    return isFinite(n) && n > 0 ? n : fallback;
  }

  // Preview-only lowering of <awa-chart> to an HTML <canvas> drawn by the shared
  // awa2wx-canvas.js renderer (same payload/layout/hit-test code as the mini program).
  function renderChart(parentDom, el, scope, ctx) {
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
    var chartOptions = [
      ['slices', 'slices'], ['series', 'series'], ['x-labels', 'xLabels'], ['xLabels', 'xLabels'],
      ['categories', 'categories'], ['inner-radius-ratio', 'innerRadiusRatio'], ['innerRadiusRatio', 'innerRadiusRatio'],
      ['show-slice-labels', 'showSliceLabels'], ['showSliceLabels', 'showSliceLabels'],
      ['padding', 'padding'], ['smooth', 'smooth'], ['show-grid-lines', 'showGridLines'], ['showGridLines', 'showGridLines'],
      ['show-crosshair', 'showCrosshair'], ['showCrosshair', 'showCrosshair'],
      ['max-render-points', 'maxRenderPoints'], ['maxRenderPoints', 'maxRenderPoints'],
      ['show-value-labels', 'showValueLabels'], ['showValueLabels', 'showValueLabels'],
      ['corner-radius', 'cornerRadius'], ['cornerRadius', 'cornerRadius'],
      ['use-portal-tooltip', 'usePortalTooltip'], ['usePortalTooltip', 'usePortalTooltip']
    ];
    for (var oi = 0; oi < chartOptions.length; oi++) {
      var optAttr = el.getAttribute(chartOptions[oi][0]);
      if (optAttr == null) continue;
      var optVal = interpValue(optAttr, scope);
      if (optVal === null || optVal === undefined || optVal === '') continue;
      payload[chartOptions[oi][1]] = optVal;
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
      var ctx2d = canvas.getContext ? canvas.getContext('2d') : null;
      if (!ctx2d) return null;
      if (typeof ctx2d.setTransform === 'function') ctx2d.setTransform(dpr, 0, 0, dpr, 0, 0);
      else if (typeof ctx2d.scale === 'function') ctx2d.scale(dpr, dpr);
      state.lib = lib;
      state.width = width;
      var stats = lib.render(ctx2d, state.payload, width, height);
      if (tooltip && tooltip.hit) {
        var tx = tooltip.hit.x !== undefined ? tooltip.hit.x : tooltip.x;
        var ty = tooltip.hit.y !== undefined ? tooltip.hit.y : tooltip.y;
        lib.drawTooltip(ctx2d, lib.tooltipText(tooltip.hit), tx, ty, width, height);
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
        invokeOn(ctx && ctx.host, tapHandler, {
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
      || tag === 'image' || tag === 'img' || tag === 'scroll-view' || tag === 'block' || tag === 'awa-chart'
      || tag === 'textarea' || tag === 'label' || tag === 'swiper' || tag === 'swiper-item' || tag === 'picker';
  }

  // Fallback for custom components that have no preview definition/module: a labeled placeholder.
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

  // ---------------------------------------------------------------- component instances

  function componentDefs() {
    return (typeof window !== 'undefined' && window.__AWUI_COMPONENT_DEFS) || null;
  }

  function getComponentDef(tag) {
    var defs = componentDefs();
    if (!defs || !Object.prototype.hasOwnProperty.call(defs, tag)) return null;
    return defs[tag];
  }

  // Each component instance gets a fresh evaluation of its generated module so that the
  // createComponent() closure (C# object instance) is per-instance, matching component state isolation.
  function loadFreshComponentConfig(tag) {
    var def = getComponentDef(tag);
    if (!def || typeof window.__previewRequire !== 'function') return null;
    pendingComponentConfig = null;
    try {
      if (typeof window.__previewRequireFresh === 'function') window.__previewRequireFresh(def.module);
      else window.__previewRequire(def.module);
    } catch (err) {
      console.error('[preview] failed to load component module:', def.module, err);
      return null;
    }
    var cfg = pendingComponentConfig;
    pendingComponentConfig = null;
    return cfg;
  }

  function getComponentTemplateNodes(tag) {
    if (Object.prototype.hasOwnProperty.call(componentTemplateCache, tag)) return componentTemplateCache[tag];
    var def = getComponentDef(tag);
    if (!def || typeof def.wxml !== 'string') {
      componentTemplateCache[tag] = null;
      return null;
    }
    var nodes = parseTemplate(def.wxml);
    componentTemplateCache[tag] = nodes;
    return nodes;
  }

  function invokeOn(host, handler, event) {
    if (!host) {
      console.warn('[preview] missing handler host for:', handler);
      return undefined;
    }
    var fn = host[handler];
    if (typeof fn !== 'function') {
      console.warn('[preview] missing handler:', handler);
      return undefined;
    }
    try {
      return fn.call(host, event);
    } catch (err) {
      console.error('[preview] handler failed:', handler, err);
      return undefined;
    }
  }

  function dispatchComponentEvent(inst, name, detail) {
    var bindings = inst.__bindings || {};
    var handler = bindings[name];
    if (!handler) handler = bindings[String(name).toLowerCase()];
    if (!handler) return;
    var dataset = inst.__dataset || {};
    invokeOn(inst.__host, handler, {
      type: name,
      detail: detail === undefined ? {} : detail,
      currentTarget: { dataset: dataset },
      target: { dataset: dataset },
      timeStamp: Date.now()
    });
  }

  function safeLifecycle(inst, fn, args) {
    if (typeof fn !== 'function') return undefined;
    try {
      var r = fn.apply(inst, args || []);
      if (r && typeof r.then === 'function') {
        r.catch(function (err) { console.error('[preview] component lifecycle failed:', err); });
      }
      return r;
    } catch (err) {
      console.error('[preview] component lifecycle failed:', err);
      return undefined;
    }
  }

  function applyProps(inst, config, props, initial) {
    var propDefs = config.properties || {};
    Object.keys(propDefs).forEach(function (key) {
      var newVal = Object.prototype.hasOwnProperty.call(props, key) ? props[key] : undefined;
      var oldVal = inst.properties[key];
      if (initial) {
        inst.properties[key] = newVal;
        return;
      }
      if (sameValue(newVal, oldVal)) return;
      inst.properties[key] = newVal;
      var desc = propDefs[key];
      if (desc && typeof desc.observer === 'function') {
        try {
          desc.observer.call(inst, newVal, oldVal);
        } catch (err) {
          console.error('[preview] component property observer failed:', key, err);
        }
      }
    });
  }

  function createInstance(tag, config, path, props, dataset, bindings, host, slots, owner) {
    var inst = {
      __tag: tag,
      __path: path,
      __config: config,
      __dataset: dataset || {},
      __bindings: bindings || {},
      __host: host,
      __owner: owner || null,
      __slots: slots || {},
      __detached: false,
      data: deepClone(config.data || {}),
      properties: {},
      setData: function (patch, cb) {
        var keys = Object.keys(patch || {});
        for (var i = 0; i < keys.length; i++) {
          setDataPath(this.data, keys[i], patch[keys[i]]);
        }
        if (started && !this.__detached) scheduleRender();
        if (typeof cb === 'function') cb();
      },
      triggerEvent: function (name, detail) {
        dispatchComponentEvent(inst, name, detail);
      },
      selectComponent: function () { return null; },
      // Preview equivalent of Component.selectOwnerComponent(): the parent page/component host.
      selectOwnerComponent: function () { return inst.__owner || null; }
    };
    var methods = config.methods || {};
    Object.keys(methods).forEach(function (name) { inst[name] = methods[name]; });
    var lifetimes = config.lifetimes || {};
    if (typeof lifetimes.created === 'function') safeLifecycle(inst, lifetimes.created, []);
    var propDefs = config.properties || {};
    Object.keys(propDefs).forEach(function (key) {
      var desc = propDefs[key];
      if (desc && desc.value !== undefined) inst.data[key] = deepClone(desc.value);
    });
    applyProps(inst, config, props || {}, true);
    if (typeof lifetimes.attached === 'function') safeLifecycle(inst, lifetimes.attached, []);
    return inst;
  }

  function teardownInstance(inst) {
    if (!inst || inst.__detached) return;
    inst.__detached = true;
    var lifetimes = (inst.__config && inst.__config.lifetimes) || {};
    if (typeof lifetimes.detached === 'function') safeLifecycle(inst, lifetimes.detached, []);
  }

  function buildSlots(el, scope, ctx, nodeKey) {
    var buckets = {};
    for (var c = 0; c < el.childNodes.length; c++) {
      var child = el.childNodes[c];
      if (child.nodeType === 3) {
        if (!/\S/.test(child.nodeValue || '')) continue;
        (buckets[''] = buckets[''] || []).push(child);
      } else if (child.nodeType === 1) {
        var slotName = child.getAttribute ? child.getAttribute('slot') : null;
        if (slotName === null) slotName = '';
        else slotName = interpText(slotName, scope).trim();
        (buckets[slotName] = buckets[slotName] || []).push(child);
      }
    }
    var slots = {};
    Object.keys(buckets).forEach(function (name) {
      slots[name] = {
        nodes: buckets[name],
        scope: scope,
        ctx: { host: ctx.host, pathPrefix: nodeKey + '/slot' + (name ? ':' + name : '') }
      };
    });
    return slots;
  }

  function renderCustomComponent(parentDom, el, tag, scope, ctx, nodeKey) {
    var compTemplate = getComponentTemplateNodes(tag);
    if (!getComponentDef(tag) || !compTemplate) {
      renderComponentPlaceholder(parentDom, el, tag, scope);
      return;
    }

    var props = {};
    var bindings = {};
    var dataset = {};
    var hostClass = '';
    var hostStyle = '';
    var hostId = '';
    for (var i = 0; i < el.attributes.length; i++) {
      var attr = el.attributes[i];
      var name = attr.name;
      var raw = attr.value;
      if (name === 'class') { hostClass = interpText(raw, scope); continue; }
      if (name === 'style') { hostStyle = interpText(raw, scope); continue; }
      if (name === 'id') { hostId = interpText(raw, scope); continue; }
      if (name === 'slot' || name.indexOf('wx:') === 0) continue;
      if (name.indexOf('data-') === 0) {
        dataset[camel(name.slice(5))] = interpValue(raw, scope);
        continue;
      }
      if (name.indexOf('bind') === 0 || name.indexOf('catch') === 0) {
        var ev = name.replace(/^(bind|catch)/, '').replace(/^[:.]/, '');
        bindings[ev] = raw.trim();
        continue;
      }
      props[name] = interpValue(raw, scope);
    }

    var slots = buildSlots(el, scope, ctx, nodeKey);

    componentSeen[nodeKey] = true;
    var inst = componentInstances[nodeKey];
    var isNew = false;
    if (inst && inst.__tag !== tag) {
      delete componentInstances[nodeKey];
      teardownInstance(inst);
      inst = null;
    }
    if (!inst) {
      var config = loadFreshComponentConfig(tag);
      if (!config) {
        renderComponentPlaceholder(parentDom, el, tag, scope);
        return;
      }
      isNew = true;
      inst = createInstance(tag, config, nodeKey, props, dataset, bindings, ctx.host, slots, ctx.host);
      componentInstances[nodeKey] = inst;
    } else {
      inst.__host = ctx.host;
      inst.__owner = ctx.host;
      inst.__dataset = dataset;
      inst.__bindings = bindings;
      inst.__slots = slots;
      applyProps(inst, inst.__config, props, false);
    }

    var host = document.createElement('div');
    host.className = 'awa-component';
    var extraClass = stringifyClass(hostClass);
    if (extraClass) host.className += ' ' + extraClass;
    if (hostId) host.setAttribute('id', hostId);
    host.setAttribute('data-component', tag);
    host.setAttribute('style', 'display:block;' + (hostStyle ? hostStyle : ''));
    parentDom.appendChild(host);
    inst.__rootDom = host;

    var compScope = Object.create(inst.data || {});
    compScope.data = inst.data;
    var compCtx = { host: inst, pathPrefix: nodeKey, slots: slots };
    renderNodes(host, compTemplate, compScope, compCtx);

    if (isNew) {
      var lifetimes = inst.__config.lifetimes || {};
      if (typeof lifetimes.ready === 'function') safeLifecycle(inst, lifetimes.ready, []);
    }
  }

  // ---------------------------------------------------------------- WXML rendering

  function renderElement(parentDom, el, scope, ctx, nodeKey) {
    var tag = el.tagName.toLowerCase();
    if (tag === 'block') {
      renderNodes(parentDom, el.childNodes, scope, ctx);
      return;
    }
    if (tag === 'slot') {
      renderSlot(parentDom, el, scope, ctx, nodeKey);
      return;
    }
    if (tag === 'awa-chart') {
      renderChart(parentDom, el, scope, ctx);
      return;
    }
    if (!isKnownPreviewTag(tag)) {
      if (getComponentDef(tag)) {
        renderCustomComponent(parentDom, el, tag, scope, ctx, nodeKey);
      } else {
        renderComponentPlaceholder(parentDom, el, tag, scope);
      }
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
    if (tag === 'swiper' || tag === 'swiper-item' || tag === 'picker') {
      // Structural preview only; native carousel/picker UI belongs to WeChat.
      domEl.style.display = 'block';
    }

    var dataset = {};
    var bindings = [];

    for (var i = 0; i < el.attributes.length; i++) {
      var attr = el.attributes[i];
      var name = attr.name;
      var raw = attr.value;
      if (name.indexOf('wx:') === 0) continue;
      if (name === 'slot') continue;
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
        if (tag === 'input' || tag === 'textarea') domEl.value = value == null ? '' : String(value);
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
          invokeOn(ctx.host, handler, { type: 'tap', currentTarget: { dataset: dataset }, target: { dataset: dataset }, detail: {} });
        });
      } else if (binding.event === 'input') {
        domEl.addEventListener('input', function (evt) {
          invokeOn(ctx.host, handler, { type: 'input', currentTarget: { dataset: dataset }, target: { dataset: dataset }, detail: { value: evt.target.value } });
        });
      }
    });

    if (tag !== 'input' && tag !== 'textarea') {
      renderNodes(domEl, el.childNodes, scope, { host: ctx.host, pathPrefix: nodeKey, slots: ctx.slots });
    }
    parentDom.appendChild(domEl);
  }

  function renderSlot(parentDom, el, scope, ctx, nodeKey) {
    var name = el.getAttribute ? (el.getAttribute('name') || '') : '';
    var slots = ctx && ctx.slots ? ctx.slots : null;
    var entry = slots && Object.prototype.hasOwnProperty.call(slots, name) ? slots[name] : null;
    if (entry) {
      renderNodes(parentDom, entry.nodes, entry.scope, { host: entry.ctx.host, pathPrefix: nodeKey + '/c' });
      return;
    }
    if (el.childNodes && el.childNodes.length > 0) {
      renderNodes(parentDom, el.childNodes, scope, ctx);
    }
  }

  function renderNodes(parentDom, nodes, scope, ctx) {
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
      var tag = el.tagName.toLowerCase();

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
          renderElement(parentDom, el, childScope, ctx, ctx.pathPrefix + '/' + tag + '[' + i + '#' + k + ']');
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

      renderElement(parentDom, el, scope, ctx, ctx.pathPrefix + '/' + tag + '[' + i + ']');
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

    rendering = true;
    componentSeen = {};
    root.innerHTML = '';
    renderNodes(root, templateNodes, makeBaseScope(), { host: page, pathPrefix: 'p' });

    Object.keys(componentInstances).forEach(function (path) {
      if (componentSeen[path]) return;
      var inst = componentInstances[path];
      delete componentInstances[path];
      teardownInstance(inst);
    });
    rendering = false;

    if (restoreId) {
      var next = document.getElementById(restoreId);
      if (next && typeof next.focus === 'function') {
        next.focus();
        if (selStart != null && typeof next.setSelectionRange === 'function') {
          try { next.setSelectionRange(selStart, selEnd); } catch (_) { /* noop */ }
        }
      }
    }
    if (renderAgain) {
      renderAgain = false;
      scheduleRender();
    }
  }

  function scheduleRender() {
    if (!started) return;
    if (rendering) { renderAgain = true; return; }
    if (scheduled) return;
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

      templateNodes = parseTemplate(wxml);
      root = rootEl;
      componentInstances = {};
      componentSeen = {};
      componentTemplateCache = {};

      if (typeof page.onLoad === 'function') page.onLoad({});
      applyQuery(params);
      started = true;
      renderNow();
      if (typeof page.onReady === 'function') page.onReady({});
      window.__awauiPage = page;
    }
  };
})();
