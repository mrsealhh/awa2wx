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

  function renderElement(parentDom, el, scope) {
    var tag = el.tagName.toLowerCase();
    if (tag === 'block') {
      renderNodes(parentDom, el.childNodes, scope);
      return;
    }

    var domTag = tag === 'view' || tag === 'scroll-view' ? 'div' : tag === 'text' ? 'span' : tag;
    var domEl;
    if (domTag === 'input') domEl = document.createElement('input');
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
        bindings.push({ event: name.replace(/^(bind|catch)/, ''), handler: raw.trim() });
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
    }
    parentDom.appendChild(domEl);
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
