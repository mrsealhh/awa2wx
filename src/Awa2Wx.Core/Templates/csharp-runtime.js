// awa2wx C# runtime helpers (generated code support). No external dependencies.
// Provides a practical subset of BCL semantics used by Awa2Wx.CSharp transpiled modules:
// collections (List/Dictionary), string helpers, LINQ helpers, Math/Console, null-safe string
// interpolation and meta helpers (__view / __methods) consumed by toViewData/createPage.
(function (root) {
  'use strict';

  function str(v) {
    if (v === null || v === undefined) return '';
    if (typeof v === 'boolean') return v ? 'True' : 'False';
    if (typeof v === 'number') {
      if (Number.isInteger(v)) return String(v);
      return String(v);
    }
    if (typeof v === 'string') return v;
    if (Array.isArray(v)) return v.map(str).join(',');
    if (typeof v.ToString === 'function') {
      try {
        var s = v.ToString();
        if (typeof s === 'string') return s;
        if (typeof s === 'number' || typeof s === 'boolean') return String(s);
      } catch (_) { /* fall through */ }
    }
    return String(v);
  }

  function fmt(v, spec) {
    if (!spec) return str(v);
    if (v instanceof CsDateTime || v instanceof CsDateTimeOffset || v instanceof CsDateOnly || v instanceof CsTimeOnly
        || v instanceof CsTimeSpan || v instanceof CsStringBuilder) return v.ToString(spec);
    if (typeof v === 'boolean' || typeof v === 'string' || v === null || v === undefined) return str(v);
    var n = Number(v);
    if (!isFinite(n)) return String(v);
    var m = /^([A-Za-z])(\d*)$/.exec(spec);
    if (m) {
      var kind = m[1].toUpperCase();
      var digits = m[2] ? parseInt(m[2], 10) : 2;
      if (kind === 'R') {
        if (!isFinite(n)) return String(n);
        var rs = String(n);
        return rs.replace(/e([+-]?)(\d+)/i, function (_, sign, expDigits) { return 'E' + (sign || '+') + expDigits; });
      }
      if (kind === 'N') {
        try {
          return n.toLocaleString('en-US', { minimumFractionDigits: digits, maximumFractionDigits: digits });
        } catch (_) {
          return n.toFixed(digits);
        }
      }
      if (kind === 'F') return n.toFixed(digits);
      if (kind === 'P') return (n * 100).toFixed(digits) + '%';
      if (kind === 'D') return Math.trunc(n).toString().padStart(digits, '0');
      if (kind === 'E') return n.toExponential(digits).toUpperCase();
    }
    if (/^[0#,]+(\.[0#]+)?$/.test(spec)) {
      var parts = spec.split('.');
      var intPattern = parts[0];
      var frac = parts[1] || '';
      var maxDecimals = frac.length;
      var minDecimals = 0;
      while (minDecimals < frac.length && frac[minDecimals] === '0') minDecimals++;
      var zeroWidth = 0;
      for (var zi = 0; zi < intPattern.length; zi++) if (intPattern.charAt(zi) === '0') zeroWidth++;
      var out = Math.abs(n).toFixed(maxDecimals);
      if (maxDecimals > minDecimals) {
        var dot = out.indexOf('.');
        if (dot >= 0) {
          var keep = dot + (minDecimals > 0 ? 1 + minDecimals : 0);
          var end = out.length;
          while (end > keep && out.charAt(end - 1) === '0') end--;
          if (minDecimals === 0 && out.charAt(end - 1) === '.') end--;
          out = out.slice(0, end);
        }
      }
      var pieces = out.split('.');
      if (pieces[0].length < zeroWidth) pieces[0] = pieces[0].padStart(zeroWidth, '0');
      if (intPattern.indexOf(',') >= 0) pieces[0] = pieces[0].replace(/\B(?=(\d{3})+(?!\d))/g, ',');
      out = pieces.join('.');
      return (n < 0 ? '-' : '') + out;
    }
    return str(v);
  }

  function cat() {
    var out = '';
    for (var i = 0; i < arguments.length; i++) out += str(arguments[i]);
    return out;
  }

  function iter(x) {
    if (x === null || x === undefined) throw new TypeError('Cannot iterate null/undefined');
    if (Array.isArray(x) || typeof x === 'string') return x;
    if (x instanceof List) return x._a;
    if (x instanceof HashSet) return x._s;
    if (x instanceof SortedSet) return x._a;
    if (x instanceof SortedDictionary) return sdEntries(x);
    if (x instanceof Grouping) return x._a;
    if (x instanceof Dictionary) {
      var entries = [];
      x._m.forEach(function (v, k) { entries.push({ Key: k, Value: v }); });
      return entries;
    }
    if (typeof x[Symbol.iterator] === 'function') return x;
    throw new TypeError('Value is not iterable: ' + Object.prototype.toString.call(x));
  }

  function get(obj, key) {
    if (obj === null || obj === undefined) throw new TypeError('Cannot index null/undefined');
    if (obj instanceof List) return obj.GetItem(key);
    if (obj instanceof Dictionary) return obj.GetItem(key);
    if (typeof obj === 'string') return obj.charAt(key);
    if (typeof obj.GetItem === 'function') return obj.GetItem(key);
    return obj[key];
  }

  function set(obj, key, value) {
    if (obj === null || obj === undefined) throw new TypeError('Cannot index null/undefined');
    if (obj instanceof List) { obj.SetItem(key, value); return value; }
    if (obj instanceof Dictionary) { obj.SetItem(key, value); return value; }
    if (typeof obj.SetItem === 'function') { obj.SetItem(key, value); return value; }
    obj[key] = value;
    return value;
  }

  function update(obj, key, fn) {
    return set(obj, key, fn(get(obj, key)));
  }

  // Tuple values are JS arrays with non-enumerable Item1..ItemN / named aliases so JSON and
  // toPlain keep the array shape while generated code can still read .Item1 aliases.
  function tuple(items, names) {
    var a = Array.isArray(items) ? items.slice() : [];
    Object.defineProperty(a, '__csTuple', { value: true, enumerable: false, configurable: true });
    for (var i = 0; i < a.length; i++) {
      (function (idx) {
        function alias(key) {
          if (!key || key === 'length') return;
          try {
            Object.defineProperty(a, key, {
              get: function () { return a[idx]; },
              set: function (v) { a[idx] = v; },
              enumerable: false,
              configurable: true
            });
          } catch (_) { /* ignore non-configurable aliases */ }
        }
        alias('Item' + (idx + 1));
        if (names && names[idx]) alias(String(names[idx]));
      })(i);
    }
    return a;
  }

  function tupleEq(a, b) {
    if (a === b) return true;
    if (a === null || a === undefined || b === null || b === undefined) return false;
    if (!Array.isArray(a) || !Array.isArray(b) || a.length !== b.length) return false;
    for (var i = 0; i < a.length; i++) {
      var x = a[i];
      var y = b[i];
      if (Array.isArray(x) && Array.isArray(y) && x.__csTuple && y.__csTuple) {
        if (!tupleEq(x, y)) return false;
      } else if (x === y) {
        continue;
      } else if (typeof x === 'number' && typeof y === 'number' && x !== x && y !== y) {
        continue; // double.NaN equals NaN through EqualityComparer<double>.Default
      } else {
        return false;
      }
    }
    return true;
  }

  var LIVE_TOKEN_PREFIX = '__awa2wx_live__:';

  function sameStateValue(a, b) {
    if (a === b) return true;
    // EqualityComparer<T>.Default treats NaN as equal to NaN; avoid spurious notifications.
    return typeof a === 'number' && typeof b === 'number' && a !== a && b !== b;
  }

  // ---- reactive scheduling: State notifications + active host view refresh ----
  var batchDepth = 0;
  var actionDepth = 0;
  var flushing = false;
  var pendingHosts = [];
  var pendingStateEvents = [];
  var trackingStack = [];
  var hostEntries = typeof WeakMap !== 'undefined' ? new WeakMap() : null;
  var hostEntriesFallback = [];
  var hostComponents = typeof WeakMap !== 'undefined' ? new WeakMap() : null;
  var hostComponentsFallback = [];
  var liveBindings = [];
  var liveRefreshDepth = 0;
  var componentClassSet = typeof WeakSet !== 'undefined' ? new WeakSet() : null;
  var componentClassList = [];

  function markComponentClass(cls) {
    if (!cls) return;
    if (componentClassSet) { componentClassSet.add(cls); return; }
    if (componentClassList.indexOf(cls) < 0) componentClassList.push(cls);
  }

  function isComponentClass(cls) {
    if (!cls) return false;
    if (componentClassSet) return componentClassSet.has(cls);
    return componentClassList.indexOf(cls) >= 0;
  }

  function addUnique(list, item) {
    if (list.indexOf(item) < 0) list.push(item);
  }

  function removeItem(list, item) {
    var i = list.indexOf(item);
    if (i >= 0) list.splice(i, 1);
  }

  function getHostEntry(host) {
    if (!host) return null;
    if (hostEntries) return hostEntries.get(host) || null;
    for (var i = 0; i < hostEntriesFallback.length; i++) {
      if (hostEntriesFallback[i].host === host) return hostEntriesFallback[i].entry;
    }
    return null;
  }

  function setHostEntry(host, entry) {
    if (!host) return;
    if (hostEntries) { hostEntries.set(host, entry); return; }
    for (var i = 0; i < hostEntriesFallback.length; i++) {
      if (hostEntriesFallback[i].host === host) { hostEntriesFallback[i].entry = entry; return; }
    }
    hostEntriesFallback.push({ host: host, entry: entry });
  }

  function clearHostEntry(host, entry) {
    if (!host) return;
    if (hostEntries) {
      if (!entry || hostEntries.get(host) === entry) hostEntries.delete(host);
      return;
    }
    for (var i = hostEntriesFallback.length - 1; i >= 0; i--) {
      if (hostEntriesFallback[i].host === host && (!entry || hostEntriesFallback[i].entry === entry)) hostEntriesFallback.splice(i, 1);
    }
  }

  function getHostComponent(host) {
    if (!host) return null;
    var direct = null;
    try { direct = host.__awa2wxComponent; } catch (_) { direct = null; }
    if (direct) return direct;
    if (hostComponents) return hostComponents.get(host) || null;
    for (var i = 0; i < hostComponentsFallback.length; i++) {
      if (hostComponentsFallback[i].host === host) return hostComponentsFallback[i].component;
    }
    return null;
  }

  function setHostComponent(host, component) {
    if (!host || !component) return;
    try {
      Object.defineProperty(host, '__awa2wxComponent', { value: component, writable: true, configurable: true, enumerable: false });
    } catch (_) {
      try { host.__awa2wxComponent = component; } catch (_2) { /* host not extensible */ }
    }
    if (hostComponents) { hostComponents.set(host, component); return; }
    for (var i = 0; i < hostComponentsFallback.length; i++) {
      if (hostComponentsFallback[i].host === host) { hostComponentsFallback[i].component = component; return; }
    }
    hostComponentsFallback.push({ host: host, component: component });
  }

  function clearHostComponent(host, component) {
    if (!host) return;
    try {
      if (host.__awa2wxComponent === component) delete host.__awa2wxComponent;
    } catch (_) { /* ignore */ }
    if (hostComponents) {
      if (!component || hostComponents.get(host) === component) hostComponents.delete(host);
      return;
    }
    for (var i = hostComponentsFallback.length - 1; i >= 0; i--) {
      if (hostComponentsFallback[i].host === host && (!component || hostComponentsFallback[i].component === component)) hostComponentsFallback.splice(i, 1);
    }
  }

  function trackStateRead(state) {
    if (trackingStack.length === 0) return;
    for (var i = 0; i < trackingStack.length; i++) {
      var entry = trackingStack[i];
      if (entry && entry._tracking && entry._tracked) entry._tracked.add(state);
    }
  }

  function State(value) {
    Object.defineProperty(this, '_v', { value: value, writable: true, enumerable: false, configurable: true });
    Object.defineProperty(this, '_subs', { value: null, writable: true, enumerable: false, configurable: true });
    Object.defineProperty(this, '_hosts', { value: null, writable: true, enumerable: false, configurable: true });
  }

  Object.defineProperty(State.prototype, 'Value', {
    get: function () {
      trackStateRead(this);
      return this._v;
    },
    set: function (value) {
      setStateValue(this, value);
    },
    enumerable: false,
    configurable: true
  });
  State.prototype.Peek = function () { return this._v; };
  State.prototype.Set = function (value) { this.Value = value; return this._v; };
  State.prototype.Update = function (updater) { this.Value = updater(this._v); return this._v; };
  State.prototype.__subscribe = function (listener) {
    if (typeof listener !== 'function') return function () {};
    if (!this._subs) this._subs = [];
    this._subs.push(listener);
    var self = this;
    return function () { if (self._subs) removeItem(self._subs, listener); };
  };
  State.prototype.ToString = function () { return str(this._v); };

  function setStateValue(state, value) {
    var oldValue = state._v;
    if (sameStateValue(oldValue, value)) return;
    state._v = value;
    if (state._hosts && state._hosts.size) {
      state._hosts.forEach(function (entry) {
        if (entry && entry.active) addUnique(pendingHosts, entry);
      });
    }
    if (state._subs && state._subs.length) {
      var queued = null;
      for (var i = 0; i < pendingStateEvents.length; i++) {
        if (pendingStateEvents[i].state === state) { queued = pendingStateEvents[i]; break; }
      }
      if (queued) queued.newValue = value;
      else pendingStateEvents.push({ state: state, oldValue: oldValue, newValue: value });
    }
    flushPending();
  }

  function flushPending() {
    if (flushing || batchDepth > 0 || actionDepth > 0) return;
    if (pendingHosts.length === 0 && pendingStateEvents.length === 0) return;
    flushing = true;
    try {
      var guard = 0;
      while ((pendingHosts.length > 0 || pendingStateEvents.length > 0) && guard < 50) {
        guard++;
        if (pendingStateEvents.length > 0) {
          var events = pendingStateEvents;
          pendingStateEvents = [];
          for (var e = 0; e < events.length; e++) {
            var evt = events[e];
            if (sameStateValue(evt.oldValue, evt.newValue)) continue;
            var subs = evt.state._subs;
            if (!subs || !subs.length) continue;
            var listeners = subs.slice();
            for (var s = 0; s < listeners.length; s++) {
              try {
                listeners[s](evt.newValue, evt.oldValue);
              } catch (err) {
                if (typeof console !== 'undefined' && console.error) console.error('[awa2wx] State subscriber failed:', err);
              }
            }
          }
        }
        if (pendingHosts.length > 0) {
          var hosts = pendingHosts;
          pendingHosts = [];
          for (var h = 0; h < hosts.length; h++) {
            var entry = hosts[h];
            if (!entry || !entry.active) continue;
            try {
              if (typeof entry.sync === 'function') entry.sync();
            } catch (err2) {
              if (typeof console !== 'undefined' && console.error) console.error('[awa2wx] State refresh failed for ' + (entry.kind || 'host') + ':', err2);
            }
          }
        }
      }
      if (guard >= 50 && (pendingHosts.length > 0 || pendingStateEvents.length > 0)) {
        pendingHosts = [];
        pendingStateEvents = [];
        if (typeof console !== 'undefined' && console.warn) {
          console.warn('[awa2wx] State refresh did not settle after 50 passes; dropping pending refreshes to avoid an update loop.');
        }
      }
    } finally {
      flushing = false;
    }
  }

  function batch(fn) {
    batchDepth++;
    try {
      return fn();
    } finally {
      batchDepth--;
      if (batchDepth === 0) flushPending();
    }
  }

  function size(x) {
    if (x === null || x === undefined) return 0;
    if (x instanceof List) return x.Count;
    if (x instanceof HashSet) return x._s.size;
    if (x instanceof SortedSet) return x._a.length;
    if (x instanceof SortedDictionary) return x._m.size;
    if (x instanceof Grouping) return x._a.length;
    if (x instanceof Dictionary) return x.Count;
    if (typeof x.length === 'number') return x.length;
    if (typeof x.Count === 'number') return x.Count;
    return Object.keys(x).length;
  }

  function idiv(a, b) { return Math.trunc(a / b); }

  // Natural C#-like ordering used by SortedSet/SortedDictionary (numbers numeric, strings ordinal,
  // date/time values chronological, bool false < true). Custom IComparer<T> is not supported.
  function csCompare(a, b) {
    if (a === b) return 0;
    if (a === null || a === undefined) return -1;
    if (b === null || b === undefined) return 1;
    if (a instanceof CsDateTime && b instanceof CsDateTime) return a.CompareTo(b);
    if (a instanceof CsTimeSpan && b instanceof CsTimeSpan) return a.CompareTo(b);
    if (a instanceof CsDateTimeOffset && b instanceof CsDateTimeOffset) return a.CompareTo(b);
    if (a instanceof CsDateOnly && b instanceof CsDateOnly) return a.CompareTo(b);
    if (a instanceof CsTimeOnly && b instanceof CsTimeOnly) return a.CompareTo(b);
    if (typeof a === 'number' && typeof b === 'number') return a < b ? -1 : (a > b ? 1 : 0);
    if (typeof a === 'boolean' && typeof b === 'boolean') return a === b ? 0 : (a ? 1 : -1);
    var sa = String(a), sb = String(b);
    return sa < sb ? -1 : (sa > sb ? 1 : 0);
  }
  function isInfinity(v) {
    return typeof v === 'number' && !isNaN(v) && (v === Infinity || v === -Infinity);
  }

  // ---- Range / Index helpers (C# 8 a[^1], a[1..3], a[..^1])
  function seqLength(x) {
    if (x === null || x === undefined) throw new TypeError('NullReferenceException: range/index receiver is null');
    if (typeof x === 'string' || Array.isArray(x)) return x.length;
    if (x instanceof List) return x._a.length;
    if (x instanceof HashSet) return x._s.size;
    if (x instanceof SortedSet) return x._a.length;
    if (x instanceof Dictionary || x instanceof SortedDictionary) return x._m.size;
    if (typeof x.length === 'number') return x.length;
    return size(x);
  }
  function indexFromEnd(obj, fromEnd) {
    var len = seqLength(obj);
    var n = Number(fromEnd);
    var idx = len - n;
    if (!isFinite(n) || Math.floor(n) !== n || n < 0 || idx < 0 || idx >= len) {
      throw new RangeError('ArgumentOutOfRangeException: Index was out of range.');
    }
    return idx;
  }
  function atIndex(obj, fromEnd) {
    return get(obj, indexFromEnd(obj, fromEnd));
  }
  function throwIfNull(value, paramName) {
    if (value === null || value === undefined) {
      throw new Error("ArgumentNullException: Value cannot be null. (Parameter '" + (paramName || 'value') + "')");
    }
    return value;
  }
  function rangeSlice(obj, start, startFromEnd, end, endFromEnd) {
    var len = seqLength(obj);
    var s = startFromEnd ? len - Number(start) : Number(start);
    var e;
    if (end === undefined && !endFromEnd) e = len;
    else e = endFromEnd ? len - Number(end) : Number(end);
    if (!isFinite(s) || !isFinite(e) || Math.floor(s) !== s || Math.floor(e) !== e || s < 0 || e > len || s > e) {
      throw new RangeError('ArgumentOutOfRangeException: Range is out of bounds.');
    }
    if (typeof obj === 'string') return obj.slice(s, e);
    if (Array.isArray(obj)) return obj.slice(s, e);
    if (obj instanceof List) return new List(obj._a.slice(s, e));
    throw new TypeError('Range indexer is not supported for this receiver type.');
  }
  function defaultValue(kind) {
    if (kind === 'number' || kind === 'int' || kind === 'long' || kind === 'double' || kind === 'float' || kind === 'decimal' || kind === 'short' || kind === 'byte') return 0;
    if (kind === 'boolean' || kind === 'bool') return false;
    return null;
  }
  function array(length, fill) {
    var a = new Array(length);
    for (var i = 0; i < length; i++) a[i] = fill;
    return a;
  }
  function init(obj, props) {
    Object.keys(props).forEach(function (k) { obj[k] = props[k]; });
    return obj;
  }
  function withCopy(obj, props) {
    if (obj === null || obj === undefined) throw new TypeError('NullReferenceException: with receiver is null');
    var copy = Object.create(Object.getPrototypeOf(obj));
    Object.keys(obj).forEach(function (k) { copy[k] = obj[k]; });
    Object.keys(props).forEach(function (k) { copy[k] = props[k]; });
    return copy;
  }

  function csValueKey(v) {
    // Value types used as Dictionary/HashSet keys must compare by value, not by JS reference.
    if (v instanceof CsDateTime) return "\u0000csdt:" + v._s + ":" + v._t;
    if (v instanceof CsDateTimeOffset) return "\u0000csdto:" + v._utcS + ":" + v._utcT;
    if (v instanceof CsDateOnly) return "\u0000csdo:" + v._y + ":" + v._m + ":" + v._d;
    if (v instanceof CsTimeOnly) return "\u0000csto:" + v._ticks;
    if (v instanceof CsTimeSpan) return "\u0000csts:" + v._ticks;
    return v;
  }
  function csKeyNormalizer(comparer) {
    if (!comparer || !comparer.__csIgnoreCase) return null;
    return function (k) { return typeof k === 'string' ? k.toUpperCase() : csValueKey(k); };
  }
  function toComparerFn(cmp, def) {
    if (!cmp) return def || csCompare;
    if (typeof cmp === 'function') return cmp;
    if (typeof cmp.Compare === 'function') return function (a, b) { return cmp.Compare(a, b); };
    return def || csCompare;
  }
  function comparerEquals(cmp, a, b) {
    if (!cmp) return a === b;
    if (typeof cmp.Equals === 'function') return !!cmp.Equals(a, b);
    if (typeof cmp.Compare === 'function') return cmp.Compare(a, b) === 0;
    if (typeof cmp === 'function') return !!cmp(a, b);
    return a === b;
  }
  function List(items) {
    this._a = items ? items.slice() : [];
  }
  List.prototype.GetItem = function (i) { return this._a[i]; };
  List.prototype.SetItem = function (i, v) { this._a[i] = v; };
  Object.defineProperty(List.prototype, 'Count', { get: function () { return this._a.length; } });
  List.prototype.Add = function (v) { this._a.push(v); };
  List.prototype.Insert = function (i, v) { this._a.splice(i, 0, v); };
  List.prototype.AddRange = function (items) { var a = iter(items); for (var i = 0; i < a.length; i++) this._a.push(a[i]); };
  List.prototype.Clear = function () { this._a.length = 0; };
  List.prototype.Contains = function (v) { return this._a.indexOf(v) >= 0; };
  List.prototype.IndexOf = function (v) { return this._a.indexOf(v); };
  List.prototype.Remove = function (v) {
    var i = this._a.indexOf(v);
    if (i < 0) return false;
    this._a.splice(i, 1);
    return true;
  };
  List.prototype.RemoveAt = function (i) { this._a.splice(i, 1); };
  List.prototype.RemoveAll = function (pred) {
    var removed = 0;
    for (var i = this._a.length - 1; i >= 0; i--) {
      if (pred(this._a[i])) { this._a.splice(i, 1); removed++; }
    }
    return removed;
  };
  List.prototype.ToArray = function () { return this._a.slice(); };
  List.prototype.AsReadOnly = function () { return this._a; };
  List.prototype.Find = function (pred) {
    for (var i = 0; i < this._a.length; i++) if (pred(this._a[i])) return this._a[i];
    return null;
  };
  List.prototype.FindIndex = function (pred) {
    for (var i = 0; i < this._a.length; i++) if (pred(this._a[i])) return i;
    return -1;
  };
  List.prototype.Sort = function (cmpOrIndex, countOrCmp, maybeCmp) {
    if (typeof cmpOrIndex === 'number') {
      var start = cmpOrIndex;
      var count = typeof countOrCmp === 'number' ? countOrCmp : this._a.length - start;
      var sub = this._a.slice(start, start + count).sort(toComparerFn(maybeCmp, csCompare));
      for (var si = 0; si < sub.length; si++) this._a[start + si] = sub[si];
      return;
    }
    this._a.sort(toComparerFn(cmpOrIndex, csCompare));
  };
  List.prototype.GetRange = function (index, count) {
    index = Number(index);
    count = Number(count);
    if (index < 0 || count < 0 || index + count > this._a.length) throw new Error('ArgumentException: Index and count must refer to a valid range.');
    return new List(this._a.slice(index, index + count));
  };
  List.prototype.Reverse = function () { this._a.reverse(); };
  List.prototype[Symbol.iterator] = function () { return this._a[Symbol.iterator](); };

  function Dictionary(entries, comparer, source) {
    this._m = new Map();
    this._cmp = comparer || null;
    this._norm = csKeyNormalizer(this._cmp);
    this._idx = new Map();
    if (source !== undefined && source !== null) {
      var self = this;
      if (source instanceof Dictionary || source instanceof SortedDictionary) {
        source._m.forEach(function (v, k) { self.Add(k, v); });
      } else {
        var srcArr = toArray(source);
        for (var si = 0; si < srcArr.length; si++) {
          var se = srcArr[si];
          if (Array.isArray(se) && se.length >= 2) self.Add(se[0], se[1]);
          else if (se && typeof se === 'object' && Object.prototype.hasOwnProperty.call(se, 'Key')) self.Add(se.Key, se.Value);
          else throw new TypeError('ArgumentException: unsupported Dictionary source entry.');
        }
      }
    }
    if (entries) {
      for (var i = 0; i < entries.length; i++) this.SetItem(entries[i][0], entries[i][1]);
    }
  }
  Object.defineProperty(Dictionary.prototype, 'Count', { get: function () { return this._m.size; } });
  Object.defineProperty(Dictionary.prototype, 'Keys', { get: function () { return new List(Array.from(this._m.keys())); } });
  Object.defineProperty(Dictionary.prototype, 'Values', { get: function () { return new List(Array.from(this._m.values())); } });
  Dictionary.prototype._keyOf = function (k) {
    return this._norm ? this._norm(k) : csValueKey(k);
  };
  Dictionary.prototype._hasKey = function (k) {
    return this._idx.has(this._keyOf(k));
  };
  Dictionary.prototype._realKey = function (k) {
    return this._idx.get(this._keyOf(k));
  };
  Dictionary.prototype.Add = function (k, v) {
    if (this._hasKey(k)) throw new Error('An item with the same key has already been added: ' + k);
    this.SetItem(k, v);
  };
  Dictionary.prototype.SetItem = function (k, v) {
    var nk = this._keyOf(k);
    if (this._idx.has(nk)) { this._m.set(this._idx.get(nk), v); return; }
    this._m.set(k, v);
    this._idx.set(nk, k);
  };
  Dictionary.prototype.GetItem = function (k) {
    if (!this._hasKey(k)) throw new Error('Key not found: ' + k);
    return this._m.get(this._realKey(k));
  };
  Dictionary.prototype.ContainsKey = function (k) { return this._hasKey(k); };
  Dictionary.prototype.Remove = function (k) {
    var nk = this._keyOf(k);
    if (!this._idx.has(nk)) return false;
    var orig = this._idx.get(nk);
    this._idx.delete(nk);
    return this._m.delete(orig);
  };
  Dictionary.prototype.Clear = function () { this._m.clear(); this._idx.clear(); };
  Dictionary.prototype[Symbol.iterator] = function () {
    var entries = [];
    this._m.forEach(function (v, k) { entries.push({ Key: k, Value: v }); });
    return entries[Symbol.iterator]();
  };

  function toArray(x) {
    if (x === null || x === undefined) return [];
    if (Array.isArray(x)) return x;
    if (x instanceof List) return x._a;
    if (x instanceof HashSet) return Array.from(x._s);
    if (x instanceof SortedSet) return x._a.slice();
    if (x instanceof SortedDictionary) return sdEntries(x);
    if (x instanceof Grouping) return x._a;
    if (typeof x === 'string') return x.split('');
    if (typeof x[Symbol.iterator] === 'function') return Array.from(x);
    return [];
  }

  function sortWithCriteria(a, criteria) {
    a.sort(function (x, y) {
      for (var i = 0; i < criteria.length; i++) {
        var c = criteria[i];
        var kx = c.keyFn(x), ky = c.keyFn(y);
        var r = c.cmp ? comparerCompare(c.cmp, kx, ky) : csCompare(kx, ky);
        if (r !== 0) return c.desc ? -r : r;
      }
      return 0;
    });
    try { Object.defineProperty(a, '__sortCriteria', { value: criteria, enumerable: false, configurable: true }); } catch (_) { /* ignore */ }
    return a;
  }
  function comparerCompare(cmp, a, b) {
    if (!cmp) return csCompare(a, b);
    if (typeof cmp === 'function') return cmp(a, b);
    if (typeof cmp.Compare === 'function') return cmp.Compare(a, b);
    return csCompare(a, b);
  }

  var linq = {
    where: function (src, pred) { return toArray(src).filter(function (v, i) { return pred(v, i); }); },
    select: function (src, fn) { return toArray(src).map(function (v, i) { return fn(v, i); }); },
    orderBy: function (src, keyFn, comparer, ascending) {
      if (arguments.length === 3 && typeof comparer === 'boolean') { ascending = comparer; comparer = undefined; }
      var criteria = [{ keyFn: keyFn || function (x) { return x; }, cmp: comparer, desc: ascending === false }];
      return sortWithCriteria(toArray(src).slice(), criteria);
    },
    count: function (src, pred) {
      var a = toArray(src);
      if (!pred) return a.length;
      var n = 0;
      for (var i = 0; i < a.length; i++) if (pred(a[i])) n++;
      return n;
    },
    any: function (src, pred) {
      var a = toArray(src);
      if (!pred) return a.length > 0;
      for (var i = 0; i < a.length; i++) if (pred(a[i])) return true;
      return false;
    },
    all: function (src, pred) {
      var a = toArray(src);
      for (var i = 0; i < a.length; i++) if (!pred(a[i])) return false;
      return true;
    },
    first: function (src, pred) {
      var a = toArray(src);
      for (var i = 0; i < a.length; i++) if (!pred || pred(a[i])) return a[i];
      throw new Error('Sequence contains no matching element');
    },
    firstOrDefault: function (src, pred) {
      var a = toArray(src);
      for (var i = 0; i < a.length; i++) if (!pred || pred(a[i])) return a[i];
      return null;
    },
    last: function (src, pred) {
      var a = toArray(src);
      for (var i = a.length - 1; i >= 0; i--) if (!pred || pred(a[i])) return a[i];
      throw new Error('Sequence contains no matching element');
    },
    lastOrDefault: function (src, pred) {
      var a = toArray(src);
      for (var i = a.length - 1; i >= 0; i--) if (!pred || pred(a[i])) return a[i];
      return null;
    },
    take: function (src, n) { return toArray(src).slice(0, Math.max(0, n)); },
    skip: function (src, n) { return toArray(src).slice(Math.max(0, n)); },
    sum: function (src, sel) {
      return toArray(src).reduce(function (s, v) { return s + (sel ? sel(v) : v); }, 0);
    },
    min: function (src, sel) {
      var a = toArray(src).map(function (v) { return sel ? sel(v) : v; });
      if (!a.length) return 0;
      var best = a[0];
      for (var i = 1; i < a.length; i++) if (a[i] < best) best = a[i];
      return best;
    },
    max: function (src, sel) {
      var a = toArray(src).map(function (v) { return sel ? sel(v) : v; });
      if (!a.length) return 0;
      var best = a[0];
      for (var i = 1; i < a.length; i++) if (a[i] > best) best = a[i];
      return best;
    },
    average: function (src, sel) {
      var a = toArray(src);
      if (!a.length) throw new Error('Sequence contains no elements');
      return a.reduce(function (s, v) { return s + (sel ? sel(v) : v); }, 0) / a.length;
    },
    toList: function (src) { return new List(toArray(src)); },
    toArray: function (src) { return toArray(src).slice(); },
    distinct: function (src, comparer) {
      var a = toArray(src), out = [];
      if (!comparer) {
        for (var i = 0; i < a.length; i++) if (out.indexOf(a[i]) < 0) out.push(a[i]);
        return out;
      }
      for (var j = 0; j < a.length; j++) {
        var seen = false;
        for (var k = 0; k < out.length; k++) if (comparerEquals(comparer, out[k], a[j])) { seen = true; break; }
        if (!seen) out.push(a[j]);
      }
      return out;
    },
    range: function (start, count) {
      count = Number(count);
      if (!isFinite(count) || Math.floor(count) !== count || count < 0) throw new RangeError('ArgumentOutOfRangeException: count');
      var out = [];
      for (var i = 0; i < count; i++) out.push(Number(start) + i);
      return out;
    },
    repeat: function (element, count) {
      count = Number(count);
      if (!isFinite(count) || Math.floor(count) !== count || count < 0) throw new RangeError('ArgumentOutOfRangeException: count');
      var out = [];
      for (var i = 0; i < count; i++) out.push(element);
      return out;
    },
    thenBy: function (src, keyFn, comparer, ascending) {
      if (arguments.length === 3 && typeof comparer === 'boolean') { ascending = comparer; comparer = undefined; }
      var prev = src && src.__sortCriteria ? src.__sortCriteria : [];
      var criteria = prev.concat([{ keyFn: keyFn || function (x) { return x; }, cmp: comparer, desc: ascending === false }]);
      return sortWithCriteria(toArray(src).slice(), criteria);
    }
  };

  var math = {
    Abs: function (x) { return Math.abs(x); },
    Max: function (a, b) { return Math.max(a, b); },
    Min: function (a, b) { return Math.min(a, b); },
    Round: function (x, d, mode) {
      // C# default MidpointRounding.ToEven (banker's rounding).
      var digits = typeof d === 'number' ? d : 0;
      var awayFromZero = mode === 1; // MidpointRounding.AwayFromZero
      var p = Math.pow(10, digits);
      var scaled = x * p;
      var sign = scaled < 0 ? -1 : 1;
      var abs = Math.abs(scaled);
      var floor = Math.floor(abs);
      var frac = abs - floor;
      var eps = 1e-9;
      var result;
      if (Math.abs(frac - 0.5) < eps) {
        result = awayFromZero ? floor + 1 : (floor % 2 === 0 ? floor : floor + 1);
      } else {
        result = Math.round(abs);
      }
      return sign * result / p;
    },
    Floor: function (x) { return Math.floor(x); },
    Ceiling: function (x) { return Math.ceil(x); },
    Pow: function (a, b) { return Math.pow(a, b); },
    Sqrt: function (x) { return Math.sqrt(x); },
    Clamp: function (v, lo, hi) { return Math.min(Math.max(v, lo), hi); },
    Truncate: function (x) { return Math.trunc(x); },
    Sign: function (x) { return Math.sign(x); },
    PI: Math.PI,
    E: Math.E
  };

  function isIgnoreCase(arg) {
    // StringComparison: CurrentCultureIgnoreCase=1, InvariantCultureIgnoreCase=3, OrdinalIgnoreCase=5
    return arg === 1 || arg === 3 || arg === 5;
  }
  function CsString(value) { this.value = value; }
  CsString.prototype.ToLower = function () { return this.value.toLowerCase(); };
  CsString.prototype.ToLowerInvariant = CsString.prototype.ToLower;
  CsString.prototype.ToUpper = function () { return this.value.toUpperCase(); };
  CsString.prototype.ToUpperInvariant = CsString.prototype.ToUpper;
  function trimCharsArg(ch) {
    var out = [];
    function add(x) {
      if (Array.isArray(x)) { for (var i = 0; i < x.length; i++) add(x[i]); }
      else if (x !== undefined && x !== null) {
        var s = String(x);
        for (var j = 0; j < s.length; j++) out.push(s.charAt(j));
      }
    }
    add(ch);
    return out;
  }
  function trimArgsText(argsObj) {
    if (argsObj.length === 0) return null;
    return trimCharsArg(argsObj.length === 1 ? argsObj[0] : Array.prototype.slice.call(argsObj));
  }
  CsString.prototype.Trim = function (ch) {
    var chars = trimArgsText(arguments);
    if (chars === null) return this.value.trim();
    var s = this.value;
    var a = 0, b = s.length;
    while (a < b && chars.indexOf(s.charAt(a)) >= 0) a++;
    while (b > a && chars.indexOf(s.charAt(b - 1)) >= 0) b--;
    return s.slice(a, b);
  };
  CsString.prototype.TrimStart = function (ch) {
    var chars = trimArgsText(arguments);
    if (chars === null) return this.value.replace(/^\s+/, '');
    var s = this.value, a = 0;
    while (a < s.length && chars.indexOf(s.charAt(a)) >= 0) a++;
    return s.slice(a);
  };
  CsString.prototype.TrimEnd = function (ch) {
    var chars = trimArgsText(arguments);
    if (chars === null) return this.value.replace(/\s+$/, '');
    var s = this.value, b = s.length;
    while (b > 0 && chars.indexOf(s.charAt(b - 1)) >= 0) b--;
    return s.slice(0, b);
  };
  CsString.prototype.Contains = function (x, cmp) {
    return isIgnoreCase(cmp)
      ? this.value.toLowerCase().indexOf(String(x).toLowerCase()) >= 0
      : this.value.indexOf(String(x)) >= 0;
  };
  CsString.prototype.StartsWith = function (x, cmp) {
    var v = isIgnoreCase(cmp) ? this.value.toLowerCase() : this.value;
    var s = isIgnoreCase(cmp) ? String(x).toLowerCase() : String(x);
    return v.indexOf(s) === 0;
  };
  CsString.prototype.EndsWith = function (x, cmp) {
    var v = isIgnoreCase(cmp) ? this.value.toLowerCase() : this.value;
    var s = isIgnoreCase(cmp) ? String(x).toLowerCase() : String(x);
    return v.length >= s.length && v.slice(v.length - s.length) === s;
  };
  CsString.prototype.Replace = function (a, b) { return this.value.split(String(a)).join(String(b)); };
  CsString.prototype.Split = function (sep, options) {
    var parts;
    if (sep === undefined) parts = this.value.split(/\s+/);
    else if (Array.isArray(sep)) { parts = [this.value]; sep.forEach(function (d) { parts = parts.reduce(function (acc, piece) { return acc.concat(piece.split(String(d))); }, []); }); }
    else parts = this.value.split(String(sep));
    if (options) parts = parts.filter(function (p) { return p.length > 0; });
    return parts;
  };
  CsString.prototype.Substring = function (start, len) {
    if (start < 0 || start > this.value.length) throw new RangeError('startIndex out of range');
    if (len === undefined) return this.value.substring(start);
    if (len < 0 || start + len > this.value.length) throw new RangeError('length out of range');
    return this.value.substring(start, start + len);
  };
  CsString.prototype.IndexOf = function (x, startOrCmp) {
    if (isIgnoreCase(startOrCmp)) return this.value.toLowerCase().indexOf(String(x).toLowerCase());
    return this.value.indexOf(String(x), typeof startOrCmp === 'number' ? startOrCmp : 0);
  };
  CsString.prototype.LastIndexOf = function (x, startOrCmp) {
    if (isIgnoreCase(startOrCmp)) return this.value.toLowerCase().lastIndexOf(String(x).toLowerCase());
    return this.value.lastIndexOf(String(x));
  };
  CsString.prototype.Insert = function (index, text) { return this.value.slice(0, index) + String(text) + this.value.slice(index); };
  CsString.prototype.Remove = function (start, count) {
    if (count === undefined) return this.value.slice(0, start);
    return this.value.slice(0, start) + this.value.slice(start + count);
  };
  CsString.prototype.ToCharArray = function () { return this.value.split(''); };
  CsString.prototype.Equals = function (other, cmp) {
    if (other === null || other === undefined) return false;
    var o = String(other);
    return isIgnoreCase(cmp) ? this.value.toLowerCase() === o.toLowerCase() : this.value === o;
  };
  CsString.prototype.CompareTo = function (other) {
    var o = String(other);
    return this.value < o ? -1 : (this.value > o ? 1 : 0);
  };
  CsString.prototype.PadLeft = function (len, ch) { return this.value.padStart(len, ch === undefined ? ' ' : ch); };
  CsString.prototype.PadRight = function (len, ch) { return this.value.padEnd(len, ch === undefined ? ' ' : ch); };
  CsString.prototype.ToString = function () { return this.value; };
  CsString.prototype.valueOf = function () { return this.value; };
  CsString.prototype.toString = function () { return this.value; };

  function compareStrings(a, b, cmp) {
    if (a === null || a === undefined) return (b === null || b === undefined) ? 0 : -1;
    if (b === null || b === undefined) return 1;
    a = String(a);
    b = String(b);
    var ignore;
    if (typeof cmp === 'boolean') ignore = cmp;
    else if (typeof cmp === 'number') ignore = (cmp === 1 || cmp === 3 || cmp === 5);
    else ignore = false;
    if (ignore) { a = a.toUpperCase(); b = b.toUpperCase(); }
    return a < b ? -1 : (a > b ? 1 : 0);
  }
  function makeCsStringComparer(name, ignoreCase) {
    return {
      __csComparer: true,
      __csIgnoreCase: !!ignoreCase,
      Name: name,
      Compare: function (a, b) { return compareStrings(a, b, ignoreCase ? 5 : 4); },
      Equals: function (a, b) { return compareStrings(a, b, ignoreCase ? 5 : 4) === 0; }
    };
  }
  var StringComparerApi = {
    Ordinal: makeCsStringComparer('Ordinal', false),
    OrdinalIgnoreCase: makeCsStringComparer('OrdinalIgnoreCase', true),
    InvariantCulture: makeCsStringComparer('InvariantCulture', false),
    InvariantCultureIgnoreCase: makeCsStringComparer('InvariantCultureIgnoreCase', true),
    CurrentCulture: makeCsStringComparer('CurrentCulture', false),
    CurrentCultureIgnoreCase: makeCsStringComparer('CurrentCultureIgnoreCase', true)
  };

  var RE_DIGIT = (function () { try { return /^\p{Nd}$/u; } catch (_) { return /^[0-9]$/; } })();
  var RE_LETTER = (function () { try { return /^\p{L}$/u; } catch (_) { return /^[A-Za-z]$/; } })();
  var RE_LETTER_OR_DIGIT = (function () { try { return /^[\p{L}\p{Nd}]$/u; } catch (_) { return /^[A-Za-z0-9]$/; } })();
  var RE_WHITESPACE = /^[\t\n\v\f\r \u0085\u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000]$/;
  function charOf(c) { return typeof c === 'string' ? c : String(c); }
  function charMatch(c, re) { var s = charOf(c); return s.length === 1 && re.test(s); }
  var CharApi = {
    IsAsciiDigit: function (c) { var s = charOf(c); return s.length === 1 && s >= '0' && s <= '9'; },
    IsAsciiLetter: function (c) { var s = charOf(c); return s.length === 1 && ((s >= 'A' && s <= 'Z') || (s >= 'a' && s <= 'z')); },
    IsAsciiLetterOrDigit: function (c) { return CharApi.IsAsciiLetter(c) || CharApi.IsAsciiDigit(c); },
    IsAsciiHexDigit: function (c) { var s = charOf(c); return s.length === 1 && /^[0-9A-Fa-f]$/.test(s); },
    IsDigit: function (c) { return charMatch(c, RE_DIGIT); },
    IsLetter: function (c) { return charMatch(c, RE_LETTER); },
    IsLetterOrDigit: function (c) { return charMatch(c, RE_LETTER_OR_DIGIT); },
    IsWhiteSpace: function (c) { return charMatch(c, RE_WHITESPACE); },
    IsUpper: function (c) { var s = charOf(c); return s.length === 1 && s === s.toUpperCase() && s !== s.toLowerCase(); },
    IsLower: function (c) { var s = charOf(c); return s.length === 1 && s === s.toLowerCase() && s !== s.toUpperCase(); },
    IsControl: function (c) { var code = charOf(c).charCodeAt(0); return charOf(c).length === 1 && (code <= 0x1F || (code >= 0x7F && code <= 0x9F)); },
    IsPunctuation: function (c) { return charMatch(c, /^[.,;:!?\-'"()\[\]{}<>\/\\@#$%^&*_+=|~`]$/); },
    IsSymbol: function (c) { return charMatch(c, /^[+$^`|~<>=]$/); },
    IsNumber: function (c) { return charMatch(c, RE_DIGIT); },
    IsSeparator: function (c) { return charMatch(c, /^[\s\u0085\u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000]$/); },
    ToLowerInvariant: function (c) { return charOf(c).toLowerCase(); },
    ToUpperInvariant: function (c) { return charOf(c).toUpperCase(); },
    ToLower: function (c) { return charOf(c).toLowerCase(); },
    ToUpper: function (c) { return charOf(c).toUpperCase(); }
  };

  var UriApi = {
    EscapeDataString: function (s) {
      return encodeURIComponent(str(s)).replace(/[!'()*]/g, function (ch) {
        return '%' + ch.charCodeAt(0).toString(16).toUpperCase();
      });
    },
    UnescapeDataString: function (s) {
      s = str(s);
      try { return decodeURIComponent(s); } catch (_) { return s; }
    }
  };

  var StringApi = {
    IsNullOrEmpty: function (v) { return v === null || v === undefined || v === ''; },
    IsNullOrWhiteSpace: function (v) { return v === null || v === undefined || String(v).trim() === ''; },
    Join: function (sep, items) {
      var rest = Array.prototype.slice.call(arguments, 1);
      var arr = rest.length === 1 ? toArray(rest[0]) : rest;
      return arr.map(str).join(str(sep));
    },
    Concat: function () { return cat.apply(null, arguments); },
    Compare: function (a, b, cmp) { return compareStrings(a, b, cmp === undefined ? 4 : cmp); },
    CompareOrdinal: function (a, b) { return compareStrings(a, b, 4); },
    Equals: function (a, b, cmp) {
      if (a === null || a === undefined) return b === null || b === undefined;
      if (b === null || b === undefined) return false;
      return compareStrings(a, b, cmp === undefined ? 4 : cmp) === 0;
    }
  };

  function parseIntSafe(v) {
    var n = parseInt(String(v), 10);
    if (isNaN(n)) throw new Error('Input string was not in a correct format.');
    return n;
  }
  function parseNumber(v) {
    var n = Number(v);
    if (isNaN(n)) throw new Error('Input string was not in a correct format.');
    return n;
  }
  function parseBool(v) {
    if (typeof v === 'boolean') return v;
    var s = String(v).toLowerCase();
    if (s === 'true') return true;
    if (s === 'false') return false;
    throw new Error('String was not recognized as a valid Boolean.');
  }

  var ConsoleApi = {
    WriteLine: function (v) { console.log(v === undefined ? '' : str(v)); },
    Write: function (v) { if (typeof console !== 'undefined' && console.log) console.log(v === undefined ? '' : str(v)); }
  };

  var TaskApi = {
    Delay: function (ms) { return new Promise(function (resolve) { setTimeout(resolve, Number(ms) || 0); }); },
    CompletedTask: Promise.resolve(),
    FromResult: function (value) { return Promise.resolve(value); }
  };

  var storageMem = {};
  function hasWx() { return typeof wx !== 'undefined' && wx !== null && typeof wx === 'object'; }
  var wxApi = {
    ShowToast: function (title) {
      return new Promise(function (resolve) {
        if (hasWx() && typeof wx.showToast === 'function') {
          wx.showToast({ title: str(title), icon: 'none', complete: function () { resolve(); } });
        } else {
          if (typeof console !== 'undefined') console.log('[wx.showToast] ' + str(title));
          resolve();
        }
      });
    },
    ShowLoading: function (title) {
      return new Promise(function (resolve) {
        if (hasWx() && typeof wx.showLoading === 'function') {
          wx.showLoading({ title: str(title), mask: true, complete: function () { resolve(); } });
        } else resolve();
      });
    },
    HideLoading: function () {
      return new Promise(function (resolve) {
        if (hasWx() && typeof wx.hideLoading === 'function') {
          wx.hideLoading({ complete: function () { resolve(); } });
        } else resolve();
      });
    },
    SetStorage: function (key, value) {
      return new Promise(function (resolve, reject) {
        if (hasWx() && typeof wx.setStorage === 'function') {
          wx.setStorage({ key: str(key), data: value, success: function () { resolve(); }, fail: function (e) { reject(e); } });
        } else {
          storageMem[str(key)] = value;
          resolve();
        }
      });
    },
    GetStorage: function (key) {
      return new Promise(function (resolve) {
        if (hasWx() && typeof wx.getStorage === 'function') {
          wx.getStorage({ key: str(key), success: function (res) { resolve(res.data); }, fail: function () { resolve(null); } });
        } else {
          var k = str(key);
          resolve(Object.prototype.hasOwnProperty.call(storageMem, k) ? storageMem[k] : null);
        }
      });
    },
    RemoveStorage: function (key) {
      return new Promise(function (resolve) {
        if (hasWx() && typeof wx.removeStorage === 'function') {
          wx.removeStorage({ key: str(key), complete: function () { resolve(); } });
        } else {
          delete storageMem[str(key)];
          resolve();
        }
      });
    },
    SetClipboard: function (text) {
      return new Promise(function (resolve) {
        if (hasWx() && typeof wx.setClipboardData === 'function') {
          wx.setClipboardData({ data: str(text), complete: function () { resolve(); } });
        } else {
          storageMem.__clipboard = str(text);
          resolve();
        }
      });
    },
    GetClipboard: function () {
      return new Promise(function (resolve) {
        if (hasWx() && typeof wx.getClipboardData === 'function') {
          wx.getClipboardData({ success: function (res) { resolve(res.data); }, fail: function () { resolve(null); } });
        } else {
          resolve(storageMem.__clipboard);
        }
      });
    },
    VibrateShort: function () {
      return new Promise(function (resolve) {
        if (hasWx() && typeof wx.vibrateShort === 'function') {
          wx.vibrateShort({ complete: function () { resolve(); } });
        } else resolve();
      });
    },
    ShowModal: function (title, content) {
      return new Promise(function (resolve) {
        if (hasWx() && typeof wx.showModal === 'function') {
          wx.showModal({ title: str(title), content: str(content), success: function (res) { resolve(!!res.confirm); }, fail: function () { resolve(false); } });
        } else {
          resolve(true);
        }
      });
    },
    Request: function (url, method, body) {
      var verb = method === undefined || method === null || method === '' ? 'GET' : String(method).toUpperCase();
      return new Promise(function (resolve, reject) {
        if (hasWx() && typeof wx.request === 'function') {
          wx.request({
            url: str(url),
            method: verb,
            data: body,
            header: { 'content-type': 'application/json' },
            success: function (res) {
              var data = res ? res.data : '';
              if (typeof data === 'string') resolve(data);
              else if (data === undefined || data === null) resolve('');
              else { try { resolve(JSON.stringify(data)); } catch (_) { resolve(String(data)); } }
            },
            fail: function (err) { reject(err); }
          });
          return;
        }
        if (typeof fetch === 'function') {
          var init = { method: verb, headers: { 'content-type': 'application/json' } };
          if (verb !== 'GET' && verb !== 'HEAD' && body !== undefined && body !== null) init.body = String(body);
          fetch(str(url), init).then(function (r) { return r.text(); }).then(resolve, reject);
          return;
        }
        resolve('');
      });
    },
    NotifyForeground: function (title, content) {
      return new Promise(function (resolve) {
        var t = str(title);
        var c = str(content);
        var message = c ? t + ' · ' + c : t;
        if (hasWx() && typeof wx.showToast === 'function') {
          wx.showToast({ title: message, icon: 'none', duration: 2000, complete: function () { resolve(true); } });
        } else {
          resolve(true);
        }
        try {
          if (hasWx() && typeof wx.vibrateShort === 'function') wx.vibrateShort({});
        } catch (_) { /* vibration is best-effort */ }
      });
    },
    RequestSubscribeMessage: function (templateId) {
      return new Promise(function (resolve) {
        var id = str(templateId).trim();
        if (!id) { resolve(false); return; }
        if (hasWx() && typeof wx.requestSubscribeMessage === 'function') {
          wx.requestSubscribeMessage({
            tmplIds: [id],
            success: function (res) { resolve(!!(res && res[id] === 'accept')); },
            fail: function () { resolve(false); },
            complete: function () { /* success/fail already settled */ }
          });
          return;
        }
        resolve(false);
      });
    },
    ChooseTextFile: function (extensionsCsv) {
      return new Promise(function (resolve) {
        var exts = str(extensionsCsv).split(',').map(function (s) { return s.trim().replace(/^\./, ''); }).filter(function (s) { return s.length > 0; });
        if (hasWx() && typeof wx.chooseMessageFile === 'function') {
          var opts = { count: 1, type: 'file' };
          if (exts.length > 0) opts.extension = exts;
          opts.success = function (res) {
            var file = res && res.tempFiles && res.tempFiles[0];
            if (!file) { resolve(''); return; }
            var path = file.path || file.tempFilePath || '';
            if (!path || !hasWx() || typeof wx.getFileSystemManager !== 'function') { resolve(''); return; }
            try {
              wx.getFileSystemManager().readFile({
                filePath: path,
                encoding: 'utf8',
                success: function (r) { resolve(typeof r.data === 'string' ? r.data : ''); },
                fail: function () { resolve(''); }
              });
            } catch (_) { resolve(''); }
          };
          opts.fail = function () { resolve(''); };
          try { wx.chooseMessageFile(opts); } catch (_) { resolve(''); }
          return;
        }
        if (typeof document !== 'undefined' && typeof FileReader !== 'undefined') {
          try {
            var input = document.createElement('input');
            input.type = 'file';
            if (exts.length > 0) input.accept = exts.map(function (e) { return '.' + e; }).join(',');
            input.style.display = 'none';
            input.onchange = function () {
              var f = input.files && input.files[0];
              if (!f) { resolve(''); return; }
              var reader = new FileReader();
              reader.onload = function () { resolve(typeof reader.result === 'string' ? reader.result : ''); };
              reader.onerror = function () { resolve(''); };
              reader.readAsText(f);
            };
            document.body.appendChild(input);
            input.click();
            return;
          } catch (_) { resolve(''); return; }
        }
        resolve('');
      });
    },
    ExportCardPng: function (title, subtitle, body, fileName, saveToAlbum) {
      return new Promise(function (resolve) {
        var t = str(title) || '猪事办 PigDesk';
        var sub = str(subtitle);
        var text = str(body);
        var name = str(fileName) || 'pigdesk-card.png';
        if (!/\.png$/i.test(name)) name += '.png';
        var lines = wrapCardText(text, 24);
        var width = 720;
        var height = Math.max(480, 180 + lines.length * 38 + 170);
        var draw = function (ctx) { drawCard(ctx, width, height, t, sub, lines); };
        var fallback = function () { resolve(cardSvgDataUrl(width, height, t, sub, lines)); };
        if (hasWx() && typeof wx.createOffscreenCanvas === 'function' && typeof wx.canvasToTempFilePath === 'function') {
          try {
            var canvas = wx.createOffscreenCanvas({ type: '2d', width: width, height: height });
            var ctx = canvas && typeof canvas.getContext === 'function' ? canvas.getContext('2d') : null;
            if (!ctx) { fallback(); return; }
            draw(ctx);
            wx.canvasToTempFilePath({
              canvas: canvas,
              x: 0, y: 0, width: width, height: height,
              destWidth: width, destHeight: height,
              fileType: 'png',
              success: function (res) {
                var path = res && res.tempFilePath ? String(res.tempFilePath) : '';
                if (!path) { fallback(); return; }
                if (saveToAlbum && typeof wx.saveImageToPhotosAlbum === 'function') {
                  wx.saveImageToPhotosAlbum({
                    filePath: path,
                    success: function () { resolve(path); },
                    fail: function () { resolve(path); }
                  });
                } else {
                  resolve(path);
                }
              },
              fail: function () { fallback(); }
            });
            return;
          } catch (_) { fallback(); return; }
        }
        if (typeof document !== 'undefined' && typeof document.createElement === 'function') {
          try {
            var el = document.createElement('canvas');
            el.width = width; el.height = height;
            var c2 = el.getContext && el.getContext('2d');
            if (!c2) { fallback(); return; }
            draw(c2);
            var url = el.toDataURL('image/png');
            if (saveToAlbum) {
              try {
                var a = document.createElement('a');
                a.href = url; a.download = name;
                document.body.appendChild(a); a.click(); a.remove();
              } catch (_) { /* download is best-effort */ }
            }
            resolve(url);
            return;
          } catch (_) { fallback(); return; }
        }
        fallback();
      });
    }
  };

  function wrapCardText(text, maxChars) {
    var out = [];
    var raw = String(text === undefined || text === null ? '' : text).replace(/\r\n?/g, '\n');
    var paras = raw.split('\n');
    for (var p = 0; p < paras.length; p++) {
      var line = paras[p];
      if (line.length === 0) { out.push(''); continue; }
      var i = 0;
      while (i < line.length) {
        out.push(line.slice(i, i + maxChars));
        i += maxChars;
      }
    }
    while (out.length > 0 && out[out.length - 1] === '') out.pop();
    if (out.length === 0) out.push('');
    return out;
  }

  function drawCard(ctx, width, height, title, subtitle, lines) {
    ctx.fillStyle = '#fffbf1';
    ctx.fillRect(0, 0, width, height);
    ctx.strokeStyle = '#e0cfa8';
    ctx.lineWidth = 4;
    ctx.strokeRect(10, 10, width - 20, height - 20);
    ctx.fillStyle = '#203559';
    ctx.font = 'bold 42px "Noto Sans SC", "Microsoft YaHei", sans-serif';
    ctx.textAlign = 'center';
    ctx.fillText(title, width / 2, 92);
    ctx.fillStyle = '#6e624c';
    ctx.font = '22px "Noto Sans SC", "Microsoft YaHei", sans-serif';
    if (subtitle) ctx.fillText(subtitle, width / 2, 136);
    ctx.strokeStyle = '#d9caab';
    ctx.setLineDash([8, 8]);
    ctx.beginPath();
    ctx.moveTo(52, 168);
    ctx.lineTo(width - 52, 168);
    ctx.stroke();
    ctx.setLineDash([]);
    ctx.fillStyle = '#202e48';
    ctx.textAlign = 'left';
    ctx.font = '28px "Noto Sans SC", "Microsoft YaHei", sans-serif';
    var y = 220;
    for (var i = 0; i < lines.length; i++) {
      if (lines[i]) ctx.fillText(lines[i], 60, y);
      y += 38;
    }
    ctx.fillStyle = '#b4352a';
    ctx.font = 'bold 22px "Noto Sans SC", "Microsoft YaHei", sans-serif';
    ctx.textAlign = 'right';
    ctx.fillText('猪事办 PigDesk', width - 60, height - 56);
    ctx.strokeStyle = '#b4352a';
    ctx.lineWidth = 4;
    ctx.beginPath();
    ctx.arc(width - 120, height - 130, 42, 0, Math.PI * 2);
    ctx.stroke();
    ctx.fillStyle = '#b4352a';
    ctx.textAlign = 'center';
    ctx.font = 'bold 20px "Noto Sans SC", "Microsoft YaHei", sans-serif';
    ctx.fillText('准予', width - 120, height - 134);
    ctx.fillText('归档', width - 120, height - 110);
  }

  function escapeXml(value) {
    return String(value === undefined || value === null ? '' : value)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&apos;');
  }

  function cardSvgDataUrl(width, height, title, subtitle, lines) {
    var out = '<svg xmlns="http://www.w3.org/2000/svg" width="' + width + '" height="' + height + '" viewBox="0 0 ' + width + ' ' + height + '">';
    out += '<rect width="100%" height="100%" fill="#fffbf1"/><rect x="10" y="10" width="' + (width - 20) + '" height="' + (height - 20) + '" fill="none" stroke="#e0cfa8" stroke-width="4"/>';
    out += '<text x="' + (width / 2) + '" y="92" text-anchor="middle" font-size="42" font-weight="bold" fill="#203559">' + escapeXml(title) + '</text>';
    if (subtitle) out += '<text x="' + (width / 2) + '" y="136" text-anchor="middle" font-size="22" fill="#6e624c">' + escapeXml(subtitle) + '</text>';
    out += '<line x1="52" y1="168" x2="' + (width - 52) + '" y2="168" stroke="#d9caab" stroke-width="2" stroke-dasharray="8 8"/>';
    var y = 220;
    for (var i = 0; i < lines.length; i++) {
      if (lines[i]) out += '<text x="60" y="' + y + '" font-size="28" fill="#202e48">' + escapeXml(lines[i]) + '</text>';
      y += 38;
    }
    out += '<text x="' + (width - 60) + '" y="' + (height - 56) + '" text-anchor="end" font-size="22" font-weight="bold" fill="#b4352a">猪事办 PigDesk</text></svg>';
    return 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(out);
  }

  var platformApi = {
    NotifyBackground: function () { return Promise.resolve(false); },
    SetFloatingPet: function () { return false; },
    SetTray: function () { return false; }
  };

  function toPlain(v, stack) {
    if (v === null || v === undefined) return null;
    if (typeof v === 'string' || typeof v === 'number' || typeof v === 'boolean') return v;
    stack = stack || [];
    // Detect only ancestor cycles; shared references must serialize normally in each location.
    if (stack.indexOf(v) >= 0) return null;
    stack.push(v);
    var out;
    try {
      if (v instanceof List) {
        out = v._a.map(function (x) { return toPlain(x, stack); });
      } else if (v instanceof State) {
        out = toPlain(v.Value, stack);
      } else if (v instanceof HashSet) {
        out = Array.from(v._s).map(function (x) { return toPlain(x, stack); });
      } else if (v instanceof SortedSet) {
        out = v._a.map(function (x) { return toPlain(x, stack); });
      } else if (v instanceof SortedDictionary) {
        out = {};
        var sdKeys = sdSortedKeys(v);
        for (var sdi = 0; sdi < sdKeys.length; sdi++) out[String(sdKeys[sdi])] = toPlain(v._m.get(sdKeys[sdi]), stack);
      } else if (v instanceof Grouping) {
        out = v._a.map(function (x) { return toPlain(x, stack); });
      } else if (typeof CsJsonElement === 'function' && v instanceof CsJsonElement) {
        out = toPlain(v._v, stack);
      } else if (v instanceof Dictionary) {
        out = {};
        v._m.forEach(function (val, key) { out[String(key)] = toPlain(val, stack); });
      } else if (Array.isArray(v)) {
        out = v.map(function (x) { return toPlain(x, stack); });
      } else if (v instanceof CsDateTime) {
        out = v.ToString('o');
      } else if (v instanceof CsDateTimeOffset) {
        out = dtoIsoString(v);
      } else if (v instanceof CsDateOnly) {
        out = dateOnlyIso(v);
      } else if (v instanceof CsTimeOnly) {
        out = timeOnlyJsonString(v);
      } else if (v instanceof CsTimeSpan || v instanceof CsStringBuilder || v instanceof CsRegex) {
        out = v.ToString();
      } else if (v instanceof CsMatch) {
        out = v.Value;
      } else if (v instanceof Stopwatch) {
        out = { ElapsedMilliseconds: v.ElapsedMilliseconds, IsRunning: v.IsRunning };
      } else {
        var view = v.constructor && v.constructor.__view ? v.constructor.__view : null;
        out = {};
        if (view) {
          view.forEach(function (k) { out[k] = toPlain(v[k], stack); });
        } else {
          Object.keys(v).forEach(function (k) {
            var val = v[k];
            if (typeof val !== 'function') out[k] = toPlain(val, stack);
          });
        }
      }
    } finally {
      stack.pop();
    }
    return out;
  }

  function livePropNameMap(cls) {
    var props = cls && cls.__props;
    if (!props || !props.length) return null;
    var map = null;
    for (var i = 0; i < props.length; i++) {
      var p = props[i];
      if (p && (p.live === true || p.live === 'true')) {
        if (!map) map = {};
        map[p.name] = true;
      }
    }
    return map;
  }

  var viewErrorWarned = typeof WeakMap !== 'undefined' ? new WeakMap() : null;

  function toViewData(component, quiet) {
    if (component && typeof component.__tplRefresh === 'function') {
      component.__tplRefresh();
    }
    var cls = component && component.constructor;
    var view = cls && cls.__view ? cls.__view : [];
    var liveProps = isComponentClass(cls) ? livePropNameMap(cls) : null;
    var out = {};
    for (var i = 0; i < view.length; i++) {
      var k = view[i];
      // Live object props are resolved directly from the owner C# instance, never serialized as data.
      if (liveProps && liveProps[k]) continue;
      try {
        out[k] = toPlain(component[k]);
      } catch (err) {
        // Initial seed config (and briefly an unresolved live prop) can leave Store null while
        // computed template wrappers still evaluate; keep the host alive and retry on next sync.
        out[k] = null;
        if (!quiet && cls) {
          var warned = viewErrorWarned ? viewErrorWarned.get(cls) : null;
          if (!warned) { warned = {}; if (viewErrorWarned) viewErrorWarned.set(cls, warned); }
          if (!warned[k]) {
            warned[k] = true;
            if (typeof console !== 'undefined' && console.warn) {
              console.warn('[awa2wx] view member "' + k + '" failed on ' + ((cls && cls.name) || 'component') + ': ' + (err && err.message ? err.message : err));
            }
          }
        }
      }
    }
    return out;
  }

  function lowerFirst(name) {
    if (!name) return name;
    return name.charAt(0).toLowerCase() + name.slice(1);
  }

  function toBoolValue(v) {
    return v === true || v === 'true' || v === 1 || v === '1';
  }

  function adaptPropValue(value, type) {
    if (value === undefined || value === null) return value;
    if (type === 'string') return typeof value === 'string' ? value : str(value);
    if (type === 'bool' || type === 'boolean') return toBoolValue(value);
    if (type === 'int' || type === 'long' || type === 'short' || type === 'byte' || type === 'double' || type === 'float' || type === 'decimal' || type === 'number') {
      if (typeof value === 'number') return value;
      if (typeof value === 'boolean') return value ? 1 : 0;
      var n = Number(value);
      return isNaN(n) ? 0 : n;
    }
    return value;
  }

  // Adapts a WXML/mini-program event argument for a single-parameter C# handler.
  // Component events (bind:pick) carry the payload in e.detail; input events use e.detail.value.
  function adaptEventArgs(e, params) {
    if (!params || params.length !== 1) return [];
    var pt = params[0];
    var detail = (e && typeof e === 'object') ? e.detail : undefined;
    if (typeof pt === 'string' && pt.indexOf('InputEvent') >= 0) {
      var iv = '';
      if (detail !== undefined) {
        if (detail && typeof detail === 'object' && detail.value !== undefined) iv = String(detail.value);
        else if (typeof detail !== 'object') iv = String(detail);
      } else if (e && e.currentTarget && e.currentTarget.dataset && e.currentTarget.dataset.arg0 !== undefined) {
        iv = String(e.currentTarget.dataset.arg0);
      }
      return [{ Value: iv }];
    }
    var dataset = e && e.currentTarget && e.currentTarget.dataset ? e.currentTarget.dataset : (e && e.target && e.target.dataset ? e.target.dataset : null);
    if (pt === 'string') {
      if (detail !== undefined) {
        if (typeof detail === 'string') return [detail];
        if (detail && typeof detail === 'object' && detail.value !== undefined) return [String(detail.value)];
        if (!(detail && typeof detail === 'object' && Object.keys(detail).length === 0)) return [String(detail)];
      }
      if (dataset && dataset.arg0 !== undefined) return [String(dataset.arg0)];
      if (typeof e === 'string' || typeof e === 'number') return [String(e)];
      return [''];
    }
    if (pt === 'number' || pt === 'int' || pt === 'long' || pt === 'short' || pt === 'byte' || pt === 'double' || pt === 'float' || pt === 'decimal') {
      if (detail !== undefined) {
        if (detail && typeof detail === 'object') {
          if (detail.value !== undefined) return [Number(detail.value)];
          return [Number(detail)];
        }
        return [Number(detail)];
      }
      if (dataset && dataset.arg0 !== undefined) return [Number(dataset.arg0)];
      if (typeof e === 'number' || typeof e === 'string') return [Number(e)];
      return [0];
    }
    if (pt === 'bool' || pt === 'boolean') {
      if (detail !== undefined) {
        if (detail && typeof detail === 'object') {
          if (detail.value !== undefined) return [toBoolValue(detail.value)];
          if (Object.keys(detail).length > 0) return [toBoolValue(detail)];
        } else {
          return [toBoolValue(detail)];
        }
      }
      if (dataset && dataset.arg0 !== undefined) return [toBoolValue(dataset.arg0)];
      return [toBoolValue(e)];
    }
    if (detail !== undefined) return [detail];
    return [e];
  }

  function findLifecycle(component, upper, lower) {
    if (typeof component[upper] === 'function') return component[upper];
    if (typeof component[lower] === 'function') return component[lower];
    return null;
  }

  // @ondblclick lowering: WXML has no dblclick event, so bindtap calls __awa2wx_dblclick
  // with data-dblclick="<handler>" and the second tap within DBLCLICK_WINDOW_MS invokes
  // that handler through the normal host/__event dispatch path. A single tap never calls it.
  var DBLCLICK_WINDOW_MS = 320;
  var dblclickStates = typeof WeakMap !== 'undefined' ? new WeakMap() : null;

  function getDblclickState(host) {
    if (!host) return null;
    if (dblclickStates) return dblclickStates.get(host) || null;
    return host.__awa2wxDblclickPending || null;
  }

  function setDblclickState(host, state) {
    if (!host) return;
    if (dblclickStates) {
      if (state) dblclickStates.set(host, state);
      else dblclickStates.delete(host);
    } else {
      host.__awa2wxDblclickPending = state || null;
    }
  }

  function clearDblclickState(host) {
    var state = getDblclickState(host);
    if (state && state.timer) clearTimeout(state.timer);
    setDblclickState(host, null);
  }

  function dblclickTargetKey(e) {
    var cur = e && e.currentTarget ? e.currentTarget : null;
    var tgt = e && e.target ? e.target : null;
    var source = cur || tgt || {};
    var ds = source.dataset || (tgt && tgt.dataset) || {};
    var parts = [];
    Object.keys(ds).sort().forEach(function (k) {
      if (k === 'dblclick') return;
      var v = ds[k];
      try {
        parts.push(k + '=' + (v && typeof v === 'object' ? JSON.stringify(v) : String(v)));
      } catch (_) {
        parts.push(k + '=' + String(v));
      }
    });
    var id = source.id || (tgt && tgt.id) || '';
    return String(id) + '|' + parts.join('&');
  }

  function dispatchDblclick(host, e) {
    if (!host || !e) return undefined;
    var cur = e.currentTarget || e.target || {};
    var ds = cur.dataset || (e.target && e.target.dataset) || {};
    var handler = ds.dblclick;
    if (!handler) return undefined;
    var key = String(handler) + '|' + dblclickTargetKey(e);
    var now = Date.now();
    var state = getDblclickState(host);
    if (state && state.key === key && (now - state.at) <= DBLCLICK_WINDOW_MS) {
      if (state.timer) clearTimeout(state.timer);
      setDblclickState(host, null);
      var fn = host[handler];
      if (typeof fn !== 'function') {
        if (typeof console !== 'undefined' && console.warn) console.warn('[awa2wx] missing @ondblclick handler:', handler);
        return undefined;
      }
      var evt = e;
      try {
        evt = {};
        Object.keys(e).forEach(function (k) { evt[k] = e[k]; });
        evt.type = 'dblclick';
      } catch (_) { evt = e; }
      return fn.call(host, evt);
    }
    if (state && state.timer) clearTimeout(state.timer);
    var pending = { key: key, at: now, timer: null };
    pending.timer = setTimeout(function () {
      if (getDblclickState(host) === pending) setDblclickState(host, null);
    }, DBLCLICK_WINDOW_MS);
    setDblclickState(host, pending);
    return undefined;
  }

  function dispatchDatasetEvent(host, component, methods, bindings, e) {
    var ds = e && e.currentTarget && e.currentTarget.dataset ? e.currentTarget.dataset : {};
    var name = ds.evt;
    var fn = component[name];
    if (typeof fn === 'function') {
      var params = methods[name] || bindings[name] || [];
      var args = [];
      var count = Math.max(params.length, 4);
      for (var i = 0; i < count; i++) {
        var k = 'arg' + i;
        var has = Object.prototype.hasOwnProperty.call(ds, k);
        if (!has && i >= params.length) continue;
        var v = has ? ds[k] : undefined;
        var pt = params[i];
        if (typeof pt === 'string' && pt.indexOf('InputEvent') >= 0) {
          args.push({ Value: e && e.detail && e.detail.value !== undefined ? String(e.detail.value) : '' });
        } else if (pt === 'int' || pt === 'long' || pt === 'short' || pt === 'byte' || pt === 'double' || pt === 'float' || pt === 'decimal' || pt === 'number') {
          args.push(has ? Number(v) : 0);
        } else if (pt === 'bool' || pt === 'boolean') {
          args.push(has ? toBoolValue(v) : false);
        } else if (pt === 'string') {
          args.push(has && v !== null && v !== undefined ? String(v) : '');
        } else {
          args.push(v);
        }
      }
      return invokeComponent(host, component, fn, args);
    }
    syncPage(host, component);
    return undefined;
  }

  function createPage(component, options) {
    var cls = component.constructor;
    var methods = (cls && cls.__methods) || {};
    var bindings = (cls && cls.__bindings) || {};
    var config = {};
    config.data = toViewData(component);
    var hostEntry = createHostEntry('page', null, component);

    function registerMethod(name, params) {
      if (name === '__event' || name === 'onLoad' || name === 'onShow' || name === 'onReady' || name === 'onHide' || name === 'onUnload') return;
      config[name] = function (e) {
        var fn = component[name];
        if (typeof fn !== 'function') return undefined;
        var args = adaptEventArgs(e, params || []);
        return invokeComponent(this, component, fn, args);
      };
    }

    Object.keys(methods).forEach(function (name) {
      registerMethod(name, methods[name]);
    });
    Object.keys(bindings).forEach(function (name) {
      registerMethod(name, bindings[name]);
    });

    config.__event = function (e) {
      return dispatchDatasetEvent(this, component, methods, bindings, e);
    };
    config.__awa2wx_dblclick = function (e) {
      return dispatchDblclick(this, e);
    };

    function bindSync(host) {
      return function () { syncPage(host, component); };
    }
    var awaMounted = false;
    config.onLoad = function (options) {
      var page = this;
      component.__sync = bindSync(page);
      activateHostEntry(hostEntry, page, component);
      var args = [options === undefined ? {} : options];
      var fn = findLifecycle(component, 'OnLoad', 'onLoad');
      if (fn) return invokeComponent(page, component, fn, args);
      if (typeof component.OnMount === 'function') {
        awaMounted = true;
        return invokeComponent(page, component, component.OnMount, []);
      }
      syncPage(page, component);
      return undefined;
    };
    config.onShow = function (options) {
      var page = this;
      component.__sync = bindSync(page);
      activateHostEntry(hostEntry, page, component);
      var fn = findLifecycle(component, 'OnShow', 'onShow');
      if (fn) return invokeComponent(page, component, fn, [options === undefined ? {} : options]);
      syncPage(page, component);
      return undefined;
    };
    config.onReady = function () {
      var page = this;
      component.__sync = bindSync(page);
      activateHostEntry(hostEntry, page, component);
      var results = [];
      if (!awaMounted && typeof component.OnMount === 'function') {
        awaMounted = true;
        results.push(invokeComponent(page, component, component.OnMount, []));
      }
      var fn = findLifecycle(component, 'OnReady', 'onReady');
      if (fn) results.push(invokeComponent(page, component, fn, []));
      if (results.length === 0) {
        syncPage(page, component);
        return undefined;
      }
      return results.length === 1 ? results[0] : Promise.all(results.map(function (r) { return Promise.resolve(r); }));
    };
    config.onHide = function () {
      var page = this;
      clearDblclickState(page);
      var fn = findLifecycle(component, 'OnHide', 'onHide');
      if (fn) return invokeComponent(page, component, fn, []);
      syncPage(page, component);
      return undefined;
    };
    config.onUnload = function () {
      var page = this;
      clearDblclickState(page);
      var results = [];
      var fn = findLifecycle(component, 'OnUnload', 'onUnload');
      if (fn) results.push(invokeComponent(page, component, fn, []));
      if (typeof component.OnUnmount === 'function') results.push(invokeComponent(page, component, component.OnUnmount, []));
      if (results.length === 0) syncPage(page, component);
      deactivateHostEntry(hostEntry);
      if (results.length === 0) return undefined;
      return results.length === 1 ? results[0] : Promise.all(results.map(function (r) { return Promise.resolve(r); }));
    };
    return config;
  }

  var COMPONENT_LIFECYCLE_NAMES = {
    OnLoad: 1, OnShow: 1, OnReady: 1, OnHide: 1, OnUnload: 1, OnMount: 1, OnUnmount: 1, OnUpdate: 1,
    onLoad: 1, onShow: 1, onReady: 1, onHide: 1, onUnload: 1, onMount: 1, onUnmount: 1, onUpdate: 1, __event: 1
  };

  function isComponentLifecycle(name) {
    return Object.prototype.hasOwnProperty.call(COMPONENT_LIFECYCLE_NAMES, name);
  }

  // ---- live C# object props: owner resolution, tokens and binding refresh ----

  function isLiveProp(prop) {
    return !!(prop && (prop.live === true || prop.live === 'true'));
  }

  function isLiveToken(value) {
    return typeof value === 'string' && value.indexOf(LIVE_TOKEN_PREFIX) === 0;
  }

  function resolveOwnerHost(host) {
    if (!host) return null;
    var owner = null;
    if (typeof host.selectOwnerComponent === 'function') {
      try { owner = host.selectOwnerComponent(); } catch (_) { owner = null; }
    }
    if (!owner && host.__awaOwner) owner = host.__awaOwner;
    if (!owner && host.__owner) owner = host.__owner;
    if (owner === host) owner = null;
    if (owner) return owner;
    // WeChat returns null for selectOwnerComponent() on page-root components; resolve the
    // owning page instance through the page stack (matching pageId when available).
    if (typeof getCurrentPages === 'function') {
      var pages = null;
      try { pages = getCurrentPages() || []; } catch (_) { pages = null; }
      if (pages && pages.length) {
        var pageId = null;
        try { if (typeof host.getPageId === 'function') pageId = host.getPageId(); } catch (_) { pageId = null; }
        if (pageId !== null && pageId !== undefined) {
          for (var i = pages.length - 1; i >= 0; i--) {
            try {
              if (pages[i] && typeof pages[i].getPageId === 'function' && pages[i].getPageId() === pageId) return pages[i];
            } catch (_) { /* keep looking */ }
          }
        }
        for (var j = pages.length - 1; j >= 0; j--) {
          if (pages[j] && getHostComponent(pages[j])) return pages[j];
        }
      }
    }
    return null;
  }

  function resolveLivePath(ownerHost, path) {
    var ownerComp = getHostComponent(ownerHost);
    if (!ownerComp) return { ok: false, reason: 'owner C# component is not registered' };
    var parts = String(path || '').split('.');
    var value = ownerComp;
    for (var i = 0; i < parts.length; i++) {
      var part = parts[i];
      if (!part) return { ok: false, reason: 'empty path segment in "' + path + '"' };
      if (value === null || value === undefined) {
        return { ok: false, reason: 'path "' + path + '" traverses null at "' + part + '"' };
      }
      var boxed = Object(value);
      if (!(part in boxed)) {
        return { ok: false, reason: 'property "' + part + '" was not found on path "' + path + '"' };
      }
      try {
        value = boxed[part];
      } catch (err) {
        return { ok: false, reason: 'property "' + part + '" on path "' + path + '" threw: ' + (err && err.message ? err.message : err) };
      }
    }
    return { ok: true, value: value };
  }

  function warnLiveBinding(binding, reason) {
    if (!binding || binding.warned) return;
    binding.warned = true;
    if (typeof console !== 'undefined' && console.warn) {
      console.warn('[awa2wx] live object prop <' + binding.tag + '> ' + binding.prop + ' (path "' + binding.path + '") could not be resolved: ' + reason + '; keeping the previous value.');
    }
  }

  function removeLiveBinding(binding) {
    if (!binding) return;
    binding.active = false;
    removeItem(liveBindings, binding);
  }

  function clearLiveBindingForProp(st, propName) {
    if (!st || !st.liveBindings) return;
    var binding = st.liveBindings[propName];
    if (binding) {
      removeLiveBinding(binding);
      delete st.liveBindings[propName];
    }
  }

  function clearLiveBindingsForState(st) {
    if (!st || !st.liveBindings) return;
    var keys = Object.keys(st.liveBindings);
    for (var i = 0; i < keys.length; i++) removeLiveBinding(st.liveBindings[keys[i]]);
    st.liveBindings = {};
  }

  function bindLiveProp(host, st, prop, token) {
    var tag = (st.component && st.component.constructor && st.component.constructor.name) || 'component';
    var path = token.slice(LIVE_TOKEN_PREFIX.length);
    if (!st.liveBindings) st.liveBindings = {};
    var binding = st.liveBindings[prop.name];
    var forceAssign = false;
    if (!binding) {
      binding = {
        tag: tag,
        prop: prop.name,
        path: path,
        host: host || st.host || null,
        st: st,
        ownerHost: null,
        active: true,
        warned: false,
        hasLast: false,
        lastValue: undefined
      };
      st.liveBindings[prop.name] = binding;
      liveBindings.push(binding);
      forceAssign = true;
    } else {
      if (binding.path !== path) {
        binding.path = path;
        binding.warned = false;
        binding.hasLast = false;
        forceAssign = true;
      }
      binding.host = host || binding.host;
      binding.active = true;
    }
    var childHost = host || st.host || binding.host;
    var ownerHost = resolveOwnerHost(childHost);
    var res = ownerHost
      ? resolveLivePath(ownerHost, path)
      : { ok: false, reason: 'owner component not found (selectOwnerComponent returned null and no page owner was available)' };
    if (!res.ok) {
      binding.ownerHost = null;
      warnLiveBinding(binding, res.reason);
      return false;
    }
    binding.ownerHost = ownerHost;
    binding.warned = false;
    var value = res.value;
    var comp = st.component;
    var changed = forceAssign || !binding.hasLast || !sameStateValue(binding.lastValue, value) || comp[prop.name] !== value;
    binding.lastValue = value;
    binding.hasLast = true;
    comp[prop.name] = value;
    return changed;
  }

  function refreshLiveChildren(ownerEntry, ownerComponent) {
    if (!ownerEntry || !ownerEntry.active || liveRefreshDepth > 20 || liveBindings.length === 0) return;
    liveRefreshDepth++;
    try {
      var snapshot = liveBindings.slice();
      for (var i = 0; i < snapshot.length; i++) {
        var binding = snapshot[i];
        if (!binding || !binding.active) continue;
        var ownerHost = binding.ownerHost;
        if (!ownerHost) {
          var candidate = resolveOwnerHost(binding.host);
          if (!candidate || candidate !== ownerEntry.host) continue;
          ownerHost = candidate;
          binding.ownerHost = candidate;
        }
        if (ownerHost !== ownerEntry.host) continue;
        var res = resolveLivePath(ownerHost, binding.path);
        if (!res.ok) {
          warnLiveBinding(binding, res.reason);
          continue;
        }
        binding.warned = false;
        var value = res.value;
        var comp = binding.st.component;
        if (binding.hasLast && sameStateValue(binding.lastValue, value) && comp[binding.prop] === value) continue;
        var changed = comp[binding.prop] !== value;
        binding.lastValue = value;
        binding.hasLast = true;
        comp[binding.prop] = value;
        if (changed) {
          var childHost = binding.host || (binding.st && binding.st.host);
          if (childHost) syncPage(childHost, comp);
        }
      }
    } finally {
      liveRefreshDepth--;
    }
  }

  function createHostEntry(kind, host, component) {
    var entry = {
      kind: kind,
      host: host || null,
      component: component || null,
      active: false,
      _deps: [],
      _tracked: null,
      _tracking: false,
      sync: null
    };
    entry.sync = function () {
      if (entry.active && entry.host && entry.component) syncPage(entry.host, entry.component);
    };
    return entry;
  }

  function updateEntryDeps(entry, nextSet) {
    var next = nextSet || new Set();
    var prev = entry._deps || [];
    for (var i = 0; i < prev.length; i++) {
      var oldState = prev[i];
      if (!next.has(oldState) && oldState && oldState._hosts) oldState._hosts.delete(entry);
    }
    var prevSet = new Set(prev);
    next.forEach(function (state) {
      if (!prevSet.has(state)) {
        if (!state._hosts) state._hosts = new Set();
        state._hosts.add(entry);
      }
    });
    entry._deps = [];
    next.forEach(function (state) { entry._deps.push(state); });
  }

  function activateHostEntry(entry, host, component) {
    if (!entry) return;
    if (entry.active && entry.host === host && entry.component === component) return;
    if (entry.active) {
      if (entry.host !== host) clearHostEntry(entry.host, entry);
      updateEntryDeps(entry, new Set());
    }
    entry.host = host || null;
    entry.component = component || null;
    entry.active = !!(host && component);
    if (entry.active) {
      setHostEntry(host, entry);
      setHostComponent(host, component);
    }
  }

  function deactivateHostEntry(entry) {
    if (!entry) return;
    entry.active = false;
    removeItem(pendingHosts, entry);
    updateEntryDeps(entry, new Set());
    if (entry.host) clearHostEntry(entry.host, entry);
    if (entry.host && entry.component) clearHostComponent(entry.host, entry.component);
    entry.host = null;
    entry.component = null;
    entry._tracked = null;
    entry._tracking = false;
  }

  function renderWithTracking(entry, component) {
    if (!entry || !entry.active) return toViewData(component);
    if (entry._tracking) return toViewData(component);
    var tracked = new Set();
    entry._tracked = tracked;
    entry._tracking = true;
    trackingStack.push(entry);
    try {
      return toViewData(component);
    } finally {
      trackingStack.pop();
      entry._tracking = false;
      entry._tracked = null;
      if (entry.active) updateEntryDeps(entry, tracked);
    }
  }

  // Builds a WeChat Component({...}) configuration for a transpiled C# component class.
  // Public settable members become mini-program properties (lowerCamelCase keys) mapped onto
  // the C# instance; public methods become event handlers; lifetimes map to AwAUI hooks.
  // `source` is either a factory `() => new CSharpClass()` (one isolated C# instance per
  // WeChat component instance) or a component object (legacy shared-instance mode).
  function createComponent(source, options) {
    var isFactory = typeof source === 'function';
    var seed = isFactory ? source() : source;
    var cls = seed && seed.constructor;
    markComponentClass(cls);
    var propList = (cls && cls.__props) || [];
    var methods = (cls && cls.__methods) || {};
    var bindings = (cls && cls.__bindings) || {};
    var sharedState = null;
    var anonState = null;
    var hostStates = typeof WeakMap !== 'undefined' ? new WeakMap() : null;
    var hostStateList = [];

    function createState(host) {
      var comp = isFactory ? source() : seed;
      var st = { host: host || null, component: comp, awaMounted: false, entry: null, liveBindings: {} };
      st.entry = createHostEntry('component', null, comp);
      comp.triggerEvent = function (name, detail) {
        var target = st.host;
        if (target && typeof target.triggerEvent === 'function') {
          return target.triggerEvent(name, detail);
        }
        return undefined;
      };
      return st;
    }

    if (!isFactory) sharedState = createState(null);

    function stateFor(host) {
      if (!isFactory) {
        if (host) sharedState.host = host;
        return sharedState;
      }
      if (!host || typeof host !== 'object') {
        if (!anonState) anonState = createState(null);
        return anonState;
      }
      var found = hostStates ? hostStates.get(host) : null;
      if (!found) {
        for (var i = 0; i < hostStateList.length; i++) {
          if (hostStateList[i].host === host) { found = hostStateList[i]; break; }
        }
      }
      if (!found) {
        found = createState(host);
        if (hostStates) hostStates.set(host, found);
        else hostStateList.push(found);
      }
      return found;
    }

    var config = {};
    config.properties = {};
    propList.forEach(function (prop) {
      var key = lowerFirst(prop.name);
      var desc = {
        type: null,
        value: undefined,
        observer: function (newVal) {
          var host = this && typeof this.setData === 'function' ? this : null;
          var st = stateFor(host || this);
          if (host) st.host = host;
          var target = host || (isFactory ? null : st.host);
          if (isLiveProp(prop)) {
            if (isLiveToken(newVal)) {
              var liveChanged = bindLiveProp(host || st.host, st, prop, newVal);
              if (liveChanged && target) syncPage(target, st.component);
              return;
            }
            if (newVal === undefined || newVal === null) return;
            clearLiveBindingForProp(st, prop.name);
          }
          if (newVal !== undefined && newVal !== null) {
            st.component[prop.name] = adaptPropValue(newVal, prop.type);
            if (target) syncPage(target, st.component);
          }
        }
      };
      config.properties[key] = desc;
    });
    config.data = toViewData(seed, true);

    function resolveHost(candidate) {
      if (candidate && typeof candidate.setData === 'function') return candidate;
      if (!isFactory) return sharedState.host || candidate;
      return candidate;
    }

    function makeHandler(name) {
      return function (e) {
        var host = resolveHost(this);
        var st = stateFor(host);
        if (host) st.host = host;
        var comp = st.component;
        var fn = comp[name];
        if (typeof fn !== 'function') return undefined;
        var params = methods[name] !== undefined ? methods[name] : bindings[name];
        var args = adaptEventArgs(e, params || []);
        return invokeComponent(host, comp, fn, args);
      };
    }

    config.methods = {};
    Object.keys(methods).forEach(function (name) {
      if (isComponentLifecycle(name)) return;
      config.methods[name] = makeHandler(name);
    });
    Object.keys(bindings).forEach(function (name) {
      if (isComponentLifecycle(name)) return;
      config.methods[name] = makeHandler(name);
    });
    config.methods.__event = function (e) {
      var host = resolveHost(this);
      var st = stateFor(host);
      if (host) st.host = host;
      return dispatchDatasetEvent(host, st.component, methods, bindings, e);
    };
    config.methods.__awa2wx_dblclick = function (e) {
      return dispatchDblclick(this, e);
    };

    function applyInitialProps(host, st) {
      if (!host || !host.properties || typeof host.properties !== 'object') return;
      var comp = st.component;
      var props = host.properties;
      propList.forEach(function (prop) {
        var key = lowerFirst(prop.name);
        var value;
        if (Object.prototype.hasOwnProperty.call(props, key)) value = props[key];
        else if (Object.prototype.hasOwnProperty.call(props, prop.name)) value = props[prop.name];
        // Live-object token values are resolved against the owner C# instance below.
        if (isLiveProp(prop) && isLiveToken(value)) return;
        if (value !== undefined && value !== null) {
          comp[prop.name] = adaptPropValue(value, prop.type);
        }
      });
    }

    function applyInitialLiveProps(host, st) {
      if (!host || !host.properties || typeof host.properties !== 'object') return;
      var props = host.properties;
      propList.forEach(function (prop) {
        if (!isLiveProp(prop)) return;
        var key = lowerFirst(prop.name);
        var value;
        var has = false;
        if (Object.prototype.hasOwnProperty.call(props, key)) { value = props[key]; has = true; }
        else if (Object.prototype.hasOwnProperty.call(props, prop.name)) { value = props[prop.name]; has = true; }
        if (has && isLiveToken(value)) {
          bindLiveProp(host, st, prop, value);
        }
      });
    }

    config.lifetimes = {};
    config.lifetimes.attached = function () {
      var host = this;
      var st = stateFor(host);
      st.host = host;
      var comp = st.component;
      comp.__sync = function () { syncPage(host, comp); };
      activateHostEntry(st.entry, host, comp);
      applyInitialProps(host, st);
      applyInitialLiveProps(host, st);
      var results = [];
      var load = findLifecycle(comp, 'OnLoad', 'onLoad');
      if (load) results.push(invokeComponent(host, comp, load, [{}]));
      var show = findLifecycle(comp, 'OnShow', 'onShow');
      if (show) results.push(invokeComponent(host, comp, show, [{}]));
      if (results.length === 0) {
        syncPage(host, comp);
        return undefined;
      }
      return results.length === 1 ? results[0] : Promise.all(results.map(function (r) { return Promise.resolve(r); }));
    };
    config.lifetimes.ready = function () {
      var host = this;
      var st = stateFor(host);
      st.host = host;
      var comp = st.component;
      if (!st.entry.active) activateHostEntry(st.entry, host, comp);
      var results = [];
      if (!st.awaMounted && typeof comp.OnMount === 'function') {
        st.awaMounted = true;
        results.push(invokeComponent(host, comp, comp.OnMount, []));
      }
      var ready = findLifecycle(comp, 'OnReady', 'onReady');
      if (ready) results.push(invokeComponent(host, comp, ready, []));
      if (results.length === 0) {
        syncPage(host, comp);
        return undefined;
      }
      return results.length === 1 ? results[0] : Promise.all(results.map(function (r) { return Promise.resolve(r); }));
    };
    config.lifetimes.detached = function () {
      var host = this;
      clearDblclickState(host);
      var st = stateFor(host);
      var comp = st.component;
      var results = [];
      var unload = findLifecycle(comp, 'OnUnload', 'onUnload');
      if (unload) results.push(invokeComponent(host, comp, unload, []));
      if (typeof comp.OnUnmount === 'function') results.push(invokeComponent(host, comp, comp.OnUnmount, []));
      if (results.length === 0) syncPage(host, comp);
      clearLiveBindingsForState(st);
      deactivateHostEntry(st.entry);
      if (results.length === 0) return undefined;
      return results.length === 1 ? results[0] : Promise.all(results.map(function (r) { return Promise.resolve(r); }));
    };
    return config;
  }

  function emit(inst, name, detail) {
    if (inst && typeof inst.triggerEvent === 'function') {
      return inst.triggerEvent(str(name), detail);
    }
    return undefined;
  }

  // Manual flush for state mutated outside an event invocation (timers, async callbacks, State<T> subscriptions).
  function invalidate(component) {
    if (component && typeof component.__sync === 'function') {
      try { component.__sync(); } catch (err) {
        if (typeof console !== 'undefined' && console.error) console.error('[awa2wx] Invalidate sync failed:', err);
      }
    }
    return undefined;
  }

  function invokeComponent(page, component, fn, args) {
    actionDepth++;
    var out;
    try {
      out = fn.apply(component, args);
    } catch (err) {
      actionDepth--;
      try {
        syncPage(page, component);
      } finally {
        flushPending();
      }
      throw err;
    }
    actionDepth--;
    if (out && typeof out.then === 'function') {
      // Async methods run synchronously up to their first await; flush that state immediately
      // so loading flags and optimistic updates are visible before the promise settles.
      syncPage(page, component);
      flushPending();
      return out.then(function (value) {
        actionDepth++;
        try {
          syncPage(page, component);
        } finally {
          actionDepth--;
          flushPending();
        }
        return value;
      }, function (err) {
        if (typeof console !== 'undefined' && console.error) console.error('[awa2wx] async component method failed:', err);
        actionDepth++;
        try {
          syncPage(page, component);
        } finally {
          actionDepth--;
          flushPending();
        }
        return undefined;
      });
    }
    syncPage(page, component);
    flushPending();
    return out;
  }

  function syncPage(page, component) {
    var entry = page ? getHostEntry(page) : null;
    if (entry) removeItem(pendingHosts, entry);
    var next = entry && entry.active ? renderWithTracking(entry, component) : toViewData(component);
    var current = page.data || {};
    var patch = {};
    var changed = false;
    Object.keys(next).forEach(function (k) {
      var prev = JSON.stringify(current[k]);
      var val = JSON.stringify(next[k]);
      if (prev !== val) {
        patch[k] = next[k];
        changed = true;
      }
    });
    if (changed && typeof page.setData === 'function') page.setData(patch);
    // If this host owns live child props (e.g. a parent replaces its Store instance), push the
    // new C# reference to children and refresh their views as well.
    if (entry && entry.active) refreshLiveChildren(entry, component);
  }

  // ---------------------------------------------------------------- BCL: DateTime / TimeSpan / StringBuilder / Regex / Convert / Stopwatch

  var TICKS_PER_MS = 10000;
  var TICKS_PER_SECOND = 10000000;
  var TICKS_PER_DAY = 864000000000;
  var MS_PER_DAY = 86400000;
  var EPOCH_OFFSET_SECONDS = 62135596800; // seconds between 0001-01-01 and 1970-01-01
  var EPOCH_OFFSET_MS = 62135596800000;
  var MIN_TICKS = 0;
  var MAX_TICKS = 3155378975999999999;
  var MONTH_NAMES = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
  var MONTH_ABBR = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
  var DAY_NAMES = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
  var DAY_ABBR = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];

  function padInt(n, width) {
    var s = String(Math.abs(Math.trunc(Number(n))));
    if (s.length === 1 && n < 0) s = '-' + s;
    while (s.length < width) s = '0' + s;
    return s;
  }

  function daysInMonth(y, m) {
    var d = new Date(0);
    d.setUTCFullYear(y, m, 0);
    return d.getUTCDate();
  }

  // Builds { s: unix seconds (integer), t: ticks within second (0..9999999) } from calendar parts.
  function utcSTFromParts(y, mo, d, h, mi, s, ms) {
    y = Number(y); mo = Number(mo); d = Number(d);
    h = h === undefined ? 0 : Number(h); mi = mi === undefined ? 0 : Number(mi);
    s = s === undefined ? 0 : Number(s); ms = ms === undefined ? 0 : Number(ms);
    if (!isFinite(y) || !isFinite(mo) || !isFinite(d) || !isFinite(h) || !isFinite(mi) || !isFinite(s) || !isFinite(ms)) {
      throw new Error('ArgumentOutOfRangeException: invalid DateTime components.');
    }
    if (Math.floor(y) !== y || y < 1 || y > 9999) throw new Error('ArgumentOutOfRangeException: Year must be between 1 and 9999.');
    if (Math.floor(mo) !== mo || mo < 1 || mo > 12) throw new Error('ArgumentOutOfRangeException: Month must be between 1 and 12.');
    if (Math.floor(d) !== d || d < 1 || d > 31) throw new Error('ArgumentOutOfRangeException: Day must be between 1 and 31.');
    if (h < 0 || h >= 24 || mi < 0 || mi >= 60 || s < 0 || s >= 60 || ms < 0 || ms >= 1000) {
      throw new Error('ArgumentOutOfRangeException: time component out of range.');
    }
    var msInt = Math.floor(ms);
    var fracMs = ms - msInt;
    var dt = new Date(0);
    dt.setUTCFullYear(y, mo - 1, d);
    dt.setUTCHours(h, mi, s, msInt);
    if (dt.getUTCFullYear() !== y || dt.getUTCMonth() !== mo - 1 || dt.getUTCDate() !== d) {
      throw new Error('ArgumentOutOfRangeException: Day is out of range for the month.');
    }
    var totalMs = dt.getTime() + fracMs;
    var sec = Math.floor(totalMs / 1000);
    var t = Math.round((totalMs - sec * 1000) * TICKS_PER_MS);
    if (t >= TICKS_PER_SECOND) { t -= TICKS_PER_SECOND; sec += 1; }
    if (t < 0) { t += TICKS_PER_SECOND; sec -= 1; }
    return { s: sec, t: t };
  }

  function utcSecFromParts(y, mo, d, h, mi, s) {
    return utcSTFromParts(y, mo, d, h || 0, mi || 0, s || 0, 0).s;
  }

  function csDateTimeST(s, t, kind) {
    var dt = Object.create(CsDateTime.prototype);
    while (t < 0) { t += TICKS_PER_SECOND; s -= 1; }
    while (t >= TICKS_PER_SECOND) { t -= TICKS_PER_SECOND; s += 1; }
    dt._s = s;
    dt._t = t;
    dt._kind = kind || 0;
    return dt;
  }

  function csDateTimeFromTicks(ticks, kind) {
    ticks = Number(ticks);
    if (!isFinite(ticks) || ticks < MIN_TICKS || ticks > MAX_TICKS) throw new Error('ArgumentOutOfRangeException: Ticks out of range.');
    var totalSec = Math.floor(ticks / TICKS_PER_SECOND);
    var rem = Math.round(ticks - totalSec * TICKS_PER_SECOND);
    return csDateTimeST(totalSec - EPOCH_OFFSET_SECONDS, rem, kind);
  }

  function CsDateTime(a, b, c, d, e, f, g) {
    var n = arguments.length;
    if (n === 0) { this._s = -EPOCH_OFFSET_SECONDS; this._t = 0; this._kind = 0; return; }
    if (n === 1) {
      var built = csDateTimeFromTicks(a, 0);
      this._s = built._s; this._t = built._t; this._kind = 0;
      return;
    }
    if (n === 2) throw new Error('ArgumentException: unsupported DateTime constructor overload.');
    var h = n > 3 ? d : 0, mi = n > 4 ? e : 0, s = n > 5 ? f : 0, ms = n > 6 ? g : 0;
    var st = utcSTFromParts(a, b, c, h, mi, s, ms);
    this._s = st.s; this._t = st.t; this._kind = 0;
  }

  function dtAddTicks(dt, deltaTicks) {
    deltaTicks = Math.round(Number(deltaTicks));
    if (!isFinite(deltaTicks)) throw new Error('ArgumentException: invalid tick delta.');
    var secPart = Math.floor(deltaTicks / TICKS_PER_SECOND);
    var rem = deltaTicks - secPart * TICKS_PER_SECOND;
    return csDateTimeST(dt._s + secPart, dt._t + rem, dt._kind);
  }

  function dtDateOf(dt) {
    return new Date(dt._s * 1000 + Math.floor(dt._t / TICKS_PER_MS));
  }

  function dtParts(dt) {
    var d = dtDateOf(dt);
    return {
      y: d.getUTCFullYear(), mo: d.getUTCMonth() + 1, day: d.getUTCDate(),
      h: d.getUTCHours(), mi: d.getUTCMinutes(), sec: d.getUTCSeconds(), dow: d.getUTCDay()
    };
  }

  function dtGetter(name, fn) {
    Object.defineProperty(CsDateTime.prototype, name, { get: fn, enumerable: false, configurable: true });
  }

  dtGetter('Year', function () { return dtParts(this).y; });
  dtGetter('Month', function () { return dtParts(this).mo; });
  dtGetter('Day', function () { return dtParts(this).day; });
  dtGetter('Hour', function () { return dtParts(this).h; });
  dtGetter('Minute', function () { return dtParts(this).mi; });
  dtGetter('Second', function () { return dtParts(this).sec; });
  dtGetter('Millisecond', function () { return Math.floor(this._t / TICKS_PER_MS); });
  dtGetter('DayOfWeek', function () { return dtParts(this).dow; });
  dtGetter('DayOfYear', function () {
    var p = dtParts(this);
    var start = utcSecFromParts(p.y, 1, 1, 0, 0, 0);
    return Math.floor((this._s - start) / 86400) + 1;
  });
  dtGetter('Date', function () {
    var p = dtParts(this);
    var st = utcSTFromParts(p.y, p.mo, p.day, 0, 0, 0, 0);
    return csDateTimeST(st.s, 0, this._kind);
  });
  dtGetter('TimeOfDay', function () {
    var secOfDay = ((this._s % 86400) + 86400) % 86400;
    return tsFromTicks(secOfDay * TICKS_PER_SECOND + this._t);
  });
  dtGetter('Ticks', function () {
    // At modern dates Ticks (~6.4e17) exceeds 2^53, so the exact value cannot be represented.
    // Floor the sub-second part to a 128-tick grid (still inside the same second, so it never
    // crosses a second/day boundary) instead of letting IEEE rounding push 23:59:59.9999999
    // up to next-day 00:00, which would break tick-based range endpoints.
    var base = (this._s + EPOCH_OFFSET_SECONDS) * TICKS_PER_SECOND;
    return base + Math.floor(this._t / 128) * 128;
  });
  dtGetter('Kind', function () { return this._kind; });

  CsDateTime.prototype.AddDays = function (v) { return dtAddTicks(this, Number(v) * TICKS_PER_DAY); };
  CsDateTime.prototype.AddHours = function (v) { return dtAddTicks(this, Number(v) * 3600 * TICKS_PER_SECOND); };
  CsDateTime.prototype.AddMinutes = function (v) { return dtAddTicks(this, Number(v) * 60 * TICKS_PER_SECOND); };
  CsDateTime.prototype.AddSeconds = function (v) { return dtAddTicks(this, Number(v) * TICKS_PER_SECOND); };
  CsDateTime.prototype.AddMilliseconds = function (v) { return dtAddTicks(this, Number(v) * TICKS_PER_MS); };
  CsDateTime.prototype.AddTicks = function (v) { return dtAddTicks(this, v); };
  CsDateTime.prototype.AddMonths = function (months) {
    months = Math.trunc(Number(months));
    var p = dtParts(this);
    var total = p.y * 12 + (p.mo - 1) + months;
    var y = Math.floor(total / 12);
    var m = total - y * 12 + 1;
    var day = Math.min(p.day, daysInMonth(y, m));
    var st = utcSTFromParts(y, m, day, p.h, p.mi, p.sec, 0);
    return csDateTimeST(st.s, this._t, this._kind);
  };
  CsDateTime.prototype.AddYears = function (years) { return this.AddMonths(Number(years) * 12); };
  CsDateTime.prototype.Add = function (value) {
    if (value instanceof CsTimeSpan) return dtAddTicks(this, value._ticks);
    if (value instanceof CsDateTime) return tsFromTicks((this._s - value._s) * TICKS_PER_SECOND + (this._t - value._t));
    throw new TypeError('ArgumentException: DateTime.Add expects a TimeSpan or DateTime.');
  };
  CsDateTime.prototype.Subtract = function (value) {
    if (value instanceof CsTimeSpan) return dtAddTicks(this, -value._ticks);
    if (value instanceof CsDateTime) return tsFromTicks((this._s - value._s) * TICKS_PER_SECOND + (this._t - value._t));
    throw new TypeError('ArgumentException: DateTime.Subtract expects a TimeSpan or DateTime.');
  };
  CsDateTime.prototype.Equals = function (other) {
    return other instanceof CsDateTime && other._s === this._s && other._t === this._t;
  };
  CsDateTime.prototype.CompareTo = function (other) {
    if (!(other instanceof CsDateTime)) return 1;
    if (this._s !== other._s) return this._s < other._s ? -1 : 1;
    return this._t < other._t ? -1 : (this._t > other._t ? 1 : 0);
  };
  CsDateTime.prototype.ToShortDateString = function () { return formatDateTime(this, 'd'); };
  CsDateTime.prototype.ToShortTimeString = function () { return formatDateTime(this, 't'); };
  CsDateTime.prototype.ToLongDateString = function () { return formatDateTime(this, 'D'); };
  CsDateTime.prototype.ToLongTimeString = function () { return formatDateTime(this, 'T'); };

  function fracTicksString(dt) { return padInt(dt._t, 7); }

  function formatOffsetMinutes(offsetMinutes, tokenCount) {
    var sign = offsetMinutes < 0 ? '-' : '+';
    var abs = Math.abs(Math.trunc(offsetMinutes));
    var oh = Math.floor(abs / 60), om = abs % 60;
    if (tokenCount <= 1) return sign + String(oh);
    if (tokenCount === 2) return sign + padInt(oh, 2);
    return sign + padInt(oh, 2) + ':' + padInt(om, 2);
  }

  function formatDateCustom(dt, fmt, offsetMinutes) {
    var p = dtParts(dt);
    var out = '';
    var i = 0;
    while (i < fmt.length) {
      var ch = fmt.charAt(i);
      if (ch === "'" || ch === '"') {
        var quote = ch;
        i++;
        while (i < fmt.length && fmt.charAt(i) !== quote) { out += fmt.charAt(i); i++; }
        i++;
        continue;
      }
      if (ch === '\\') { i++; if (i < fmt.length) out += fmt.charAt(i++) ; continue; }
      if (ch === '%') { i++; continue; }
      var j = i;
      while (j < fmt.length && fmt.charAt(j) === ch) j++;
      var n = j - i;
      switch (ch) {
        case 'y':
          if (n >= 4) out += padInt(p.y, n);
          else if (n === 3) out += padInt(p.y % 1000, 3);
          else if (n === 2) out += padInt(p.y % 100, 2);
          else out += String(p.y);
          break;
        case 'M':
          if (n >= 4) out += MONTH_NAMES[p.mo - 1];
          else if (n === 3) out += MONTH_ABBR[p.mo - 1];
          else if (n === 2) out += padInt(p.mo, 2);
          else out += String(p.mo);
          break;
        case 'd':
          if (n >= 4) out += DAY_NAMES[p.dow];
          else if (n === 3) out += DAY_ABBR[p.dow];
          else if (n === 2) out += padInt(p.day, 2);
          else out += String(p.day);
          break;
        case 'H':
          out += n >= 2 ? padInt(p.h, 2) : String(p.h);
          break;
        case 'h':
          var h12 = p.h % 12; if (h12 === 0) h12 = 12;
          out += n >= 2 ? padInt(h12, 2) : String(h12);
          break;
        case 'm':
          out += n >= 2 ? padInt(p.mi, 2) : String(p.mi);
          break;
        case 's':
          out += n >= 2 ? padInt(p.sec, 2) : String(p.sec);
          break;
        case 'f':
          out += fracTicksString(dt).substring(0, Math.min(n, 7));
          break;
        case 'F':
          out += fracTicksString(dt).substring(0, Math.min(n, 7)).replace(/0+$/, '');
          break;
        case 't':
          var ampm = p.h < 12 ? 'AM' : 'PM';
          out += n >= 2 ? ampm : ampm.charAt(0);
          break;
        case 'K':
          if (offsetMinutes !== undefined) {
            out += offsetMinutes === 0 ? 'Z' : formatOffsetMinutes(offsetMinutes, 3);
          }
          break;
        case 'z':
          if (offsetMinutes !== undefined) {
            out += formatOffsetMinutes(offsetMinutes, n);
          } else {
            out += n >= 3 ? '+00:00' : (n === 2 ? '+0' : '+0');
          }
          break;
        case 'g':
          out += 'A.D.';
          break;
        default:
          out += new Array(n + 1).join(ch);
          break;
      }
      i = j;
    }
    return out;
  }

  function formatDateTime(dt, format) {
    if (format === undefined || format === null || format === '') format = 'G';
    if (/^[a-zA-Z]$/.test(format)) {
      switch (format) {
        case 'd': format = 'MM/dd/yyyy'; break;
        case 'D': format = 'dddd, MMMM d, yyyy'; break;
        case 'f': format = 'dddd, MMMM d, yyyy HH:mm'; break;
        case 'F': format = 'dddd, MMMM d, yyyy HH:mm:ss'; break;
        case 'g': format = 'MM/dd/yyyy HH:mm'; break;
        case 'G': format = 'MM/dd/yyyy HH:mm:ss'; break;
        case 'm': case 'M': format = 'MMMM d'; break;
        case 'o': case 'O': format = 'yyyy-MM-ddTHH:mm:ss.fffffff'; break;
        case 'r': case 'R': format = 'ddd, dd MMM yyyy HH:mm:ss "GMT"'; break;
        case 's': format = 'yyyy-MM-ddTHH:mm:ss'; break;
        case 't': format = 'HH:mm'; break;
        case 'T': format = 'HH:mm:ss'; break;
        case 'u': format = 'yyyy-MM-dd HH:mm:ss"Z"'; break;
        case 'Y': case 'y': format = 'yyyy MMMM'; break;
        default: format = 'MM/dd/yyyy HH:mm:ss'; break;
      }
    }
    return formatDateCustom(dt, format);
  }

  CsDateTime.prototype.ToString = function (format) { return formatDateTime(this, format); };
  CsDateTime.prototype.toString = CsDateTime.prototype.ToString;
  CsDateTime.prototype.valueOf = function () { return this._s * 1000 + this._t / TICKS_PER_MS; };

  function parseDatePartsToST(y, mo, d, h, mi, s, fracMs) {
    try {
      var st = utcSTFromParts(y, mo, d, h, mi, s, fracMs || 0);
      return st;
    } catch (e) {
      return null;
    }
  }

  function fracDigitsToMs(digits) {
    if (!digits) return 0;
    return parseFloat('0.' + digits) * 1000;
  }

  function parseDateTimeValue(value) {
    if (value === null || value === undefined) return null;
    if (value instanceof CsDateTime) return value;
    if (typeof value !== 'string') return null;
    var s = value.trim();
    if (!s) return null;
    var m;
    // yyyy-MM-dd[ T]HH:mm[:ss[.fffffff]] [Z|±hh:mm]
    m = /^(\d{4})[-\/](\d{1,2})[-\/](\d{1,2})(?:[ T](\d{1,2}):(\d{2})(?::(\d{2})(?:\.(\d{1,12}))?)?)?\s*(?:Z|[+-]\d{2}:?\d{2})?$/.exec(s);
    if (m) {
      var st = parseDatePartsToST(+m[1], +m[2], +m[3], +(m[4] || 0), +(m[5] || 0), +(m[6] || 0), fracDigitsToMs(m[7]));
      return st ? csDateTimeST(st.s, st.t, 0) : null;
    }
    // MM/dd/yyyy[ HH:mm[:ss]] (InvariantCulture default rendering)
    m = /^(\d{1,2})\/(\d{1,2})\/(\d{4})(?:[ T](\d{1,2}):(\d{2})(?::(\d{2}))?)?$/.exec(s);
    if (m) {
      var st2 = parseDatePartsToST(+m[3], +m[1], +m[2], +(m[4] || 0), +(m[5] || 0), +(m[6] || 0), 0);
      return st2 ? csDateTimeST(st2.s, st2.t, 0) : null;
    }
    // yyyyMMdd[HHmmss]
    m = /^(\d{4})(\d{2})(\d{2})(?:T?(\d{2})(\d{2})(\d{2})?)?$/.exec(s);
    if (m) {
      var st3 = parseDatePartsToST(+m[1], +m[2], +m[3], +(m[4] || 0), +(m[5] || 0), +(m[6] || 0), 0);
      return st3 ? csDateTimeST(st3.s, st3.t, 0) : null;
    }
    // RFC 1123: Sun, 06 Nov 1994 08:49:37 GMT
    m = /^(?:Mon|Tue|Wed|Thu|Fri|Sat|Sun),\s+(\d{1,2})\s+([A-Za-z]{3})\s+(\d{4})\s+(\d{1,2}):(\d{2}):(\d{2})\s+GMT$/i.exec(s);
    if (m) {
      var mo = 0;
      for (var i = 0; i < MONTH_ABBR.length; i++) if (MONTH_ABBR[i].toLowerCase() === m[2].toLowerCase()) { mo = i + 1; break; }
      if (mo === 0) return null;
      var st4 = parseDatePartsToST(+m[3], mo, +m[1], +m[4], +m[5], +m[6], 0);
      return st4 ? csDateTimeST(st4.s, st4.t, 0) : null;
    }
    return null;
  }

  CsDateTime.MinValue = csDateTimeST(-EPOCH_OFFSET_SECONDS, 0, 0);
  CsDateTime.MaxValue = csDateTimeST(253402300799, 9999999, 0); // 9999-12-31T23:59:59.9999999
  CsDateTime.Parse = function (text) {
    var dt = parseDateTimeValue(text);
    if (dt === null) throw new Error('FormatException: String was not recognized as a valid DateTime.');
    return dt;
  };
  CsDateTime.TryParse = function (text, setter, def) {
    var dt = parseDateTimeValue(text);
    if (dt === null) { if (setter) setter(def === undefined ? CsDateTime.MinValue : def); return false; }
    if (setter) setter(dt);
    return true;
  };
  CsDateTime.IsLeapYear = function (year) {
    year = Math.trunc(Number(year));
    return (year % 4 === 0 && year % 100 !== 0) || year % 400 === 0;
  };
  CsDateTime.DaysInMonth = function (year, month) { return daysInMonth(Math.trunc(Number(year)), Math.trunc(Number(month))); };
  CsDateTime.Compare = function (a, b) { return a.CompareTo(b); };
  CsDateTime.Equals = function (a, b) { return a.Equals(b); };
  CsDateTime.Diff = function (a, b) { return tsFromTicks((a._s - b._s) * TICKS_PER_SECOND + (a._t - b._t)); };
  CsDateTime.AddSpan = function (a, span) { return dtAddTicks(a, span._ticks); };
  CsDateTime.SubtractSpan = function (a, span) { return dtAddTicks(a, -span._ticks); };

  // Now / Today use the device's local wall clock (as .NET DateTime.Now/Today do);
  // UtcNow keeps UTC. Values stay timezone-less wall-clock values internally.
  Object.defineProperty(CsDateTime, 'Now', { get: function () { return csDateTimeFromNow(Date.now(), true); }, enumerable: false });
  Object.defineProperty(CsDateTime, 'UtcNow', { get: function () { return csDateTimeFromNow(Date.now(), false); }, enumerable: false });
  Object.defineProperty(CsDateTime, 'Today', { get: function () {
    var now = csDateTimeFromNow(Date.now(), true);
    var p = dtParts(now);
    var st = utcSTFromParts(p.y, p.mo, p.day, 0, 0, 0, 0);
    return csDateTimeST(st.s, 0, 0);
  }, enumerable: false });

  function csDateTimeFromNow(ms, local) {
    var offsetMs = local ? -new Date(ms).getTimezoneOffset() * 60000 : 0;
    var total = ms + offsetMs;
    var sec = Math.floor(total / 1000);
    var t = Math.round((total - sec * 1000) * TICKS_PER_MS);
    if (t >= TICKS_PER_SECOND) { t -= TICKS_PER_SECOND; sec += 1; }
    if (t < 0) { t += TICKS_PER_SECOND; sec -= 1; }
    return csDateTimeST(sec, t, 0);
  }

  // ---- Guid (canonical lowercase "D" strings in JS; equality is string ===)

  var GUID_EMPTY = '00000000-0000-0000-0000-000000000000';
  function guidCanonical(text) {
    if (typeof text !== 'string') return null;
    var m = /^\{?\(?([0-9a-fA-F]{8})-?([0-9a-fA-F]{4})-?([0-9a-fA-F]{4})-?([0-9a-fA-F]{4})-?([0-9a-fA-F]{12})\)?\}?$/.exec(text.trim());
    if (!m) return null;
    return (m[1] + '-' + m[2] + '-' + m[3] + '-' + m[4] + '-' + m[5]).toLowerCase();
  }
  var CsGuid = {
    Empty: GUID_EMPTY,
    NewGuid: function () {
      try {
        if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') return crypto.randomUUID().toLowerCase();
        if (typeof crypto !== 'undefined' && typeof crypto.getRandomValues === 'function') {
          var b = new Uint8Array(16);
          crypto.getRandomValues(b);
          b[6] = (b[6] & 0x0f) | 0x40; b[8] = (b[8] & 0x3f) | 0x80;
          var h = ''; for (var i = 0; i < 16; i++) h += (b[i] + 0x100).toString(16).slice(1);
          return h.slice(0, 8) + '-' + h.slice(8, 12) + '-' + h.slice(12, 16) + '-' + h.slice(16, 20) + '-' + h.slice(20);
        }
      } catch (_) { /* fall through */ }
      var s = '';
      for (var k = 0; k < 32; k++) s += Math.floor(Math.random() * 16).toString(16);
      return s.slice(0, 8) + '-' + s.slice(8, 12) + '-4' + s.slice(13, 16) + '-' + ((parseInt(s.charAt(16), 16) & 3) | 8).toString(16) + s.slice(17, 20) + '-' + s.slice(20);
    },
    Parse: function (text) {
      var g = guidCanonical(text);
      if (g === null) throw new Error('FormatException: Guid should contain 32 digits with 4 dashes.');
      return g;
    },
    TryParse: function (text, setter, def) {
      var g = guidCanonical(text);
      if (g === null) { if (setter) setter(def === undefined ? GUID_EMPTY : def); return false; }
      if (setter) setter(g);
      return true;
    },
    ToString: function (g, fmt) {
      if (typeof g !== 'string') g = String(g);
      var f = fmt === undefined || fmt === null ? 'D' : String(fmt);
      if (f === 'N' || f === 'n') return g.replace(/-/g, '');
      if (f === 'B' || f === 'b') return '{' + g + '}';
      if (f === 'P' || f === 'p') return '(' + g + ')';
      return g;
    },
    Equals: function (a, b) { return typeof a === 'string' && typeof b === 'string' && a === b; },
    Compare: function (a, b) { return a === b ? 0 : (a < b ? -1 : 1); }
  };

  // ---- TimeSpan (stored as 100ns ticks, exact within Number integer range ~28 years)

  function tsFromTicks(ticks) {
    var t = Object.create(CsTimeSpan.prototype);
    t._ticks = Number(ticks);
    return t;
  }

  function CsTimeSpan(a, b, c, d, e) {
    var n = arguments.length;
    if (n === 0) { this._ticks = 0; return; }
    if (n === 1) { this._ticks = Number(a); return; }
    if (n === 2) { this._ticks = Number(a); return; }
    var ms;
    if (n === 3) ms = (Number(a) * 3600 + Number(b) * 60 + Number(c)) * 1000;
    else if (n === 4) ms = (Number(a) * 86400 + Number(b) * 3600 + Number(c) * 60 + Number(d)) * 1000;
    else ms = (Number(a) * 86400 + Number(b) * 3600 + Number(c) * 60 + Number(d)) * 1000 + Number(e);
    this._ticks = ms * TICKS_PER_MS;
  }

  function tsGetter(name, fn) {
    Object.defineProperty(CsTimeSpan.prototype, name, { get: fn, enumerable: false, configurable: true });
  }
  CsTimeSpan.prototype._isNeg = function () { return this._ticks < 0; };
  function tsComponent(ts, unitTicks, modulo) {
    var sign = ts._ticks < 0 ? -1 : 1;
    var abs = Math.floor(Math.abs(ts._ticks + 1e-9));
    var whole = Math.floor(abs / unitTicks) % modulo;
    return sign * whole;
  }
  tsGetter('Days', function () { return tsComponent(this, TICKS_PER_DAY, Infinity); });
  tsGetter('Hours', function () { return tsComponent(this, 3600 * TICKS_PER_SECOND, 24); });
  tsGetter('Minutes', function () { return tsComponent(this, 60 * TICKS_PER_SECOND, 60); });
  tsGetter('Seconds', function () { return tsComponent(this, TICKS_PER_SECOND, 60); });
  tsGetter('Milliseconds', function () { return tsComponent(this, TICKS_PER_MS, 1000); });
  tsGetter('Ticks', function () { return this._ticks; });
  tsGetter('TotalDays', function () { return this._ticks / TICKS_PER_DAY; });
  tsGetter('TotalHours', function () { return this._ticks / (3600 * TICKS_PER_SECOND); });
  tsGetter('TotalMinutes', function () { return this._ticks / (60 * TICKS_PER_SECOND); });
  tsGetter('TotalSeconds', function () { return this._ticks / TICKS_PER_SECOND; });
  tsGetter('TotalMilliseconds', function () { return this._ticks / TICKS_PER_MS; });

  CsTimeSpan.prototype.Add = function (other) { return tsFromTicks(this._ticks + other._ticks); };
  CsTimeSpan.prototype.Subtract = function (other) { return tsFromTicks(this._ticks - other._ticks); };
  CsTimeSpan.prototype.Negate = function () { return tsFromTicks(-this._ticks); };
  CsTimeSpan.prototype.Duration = function () { return tsFromTicks(Math.abs(this._ticks)); };
  CsTimeSpan.prototype.Equals = function (other) { return other instanceof CsTimeSpan && other._ticks === this._ticks; };
  CsTimeSpan.prototype.CompareTo = function (other) {
    if (!(other instanceof CsTimeSpan)) return 1;
    return this._ticks < other._ticks ? -1 : (this._ticks > other._ticks ? 1 : 0);
  };
  CsTimeSpan.prototype.ToString = function () {
    var ticks = this._ticks;
    var neg = ticks < 0;
    var abs = Math.abs(ticks);
    var days = Math.floor(abs / TICKS_PER_DAY);
    var rem = abs - days * TICKS_PER_DAY;
    var hours = Math.floor(rem / (3600 * TICKS_PER_SECOND)); rem -= hours * 3600 * TICKS_PER_SECOND;
    var minutes = Math.floor(rem / (60 * TICKS_PER_SECOND)); rem -= minutes * 60 * TICKS_PER_SECOND;
    var seconds = Math.floor(rem / TICKS_PER_SECOND); rem -= seconds * TICKS_PER_SECOND;
    var out = (neg ? '-' : '');
    if (days > 0) out += days + '.';
    out += padInt(hours, 2) + ':' + padInt(minutes, 2) + ':' + padInt(seconds, 2);
    if (rem > 0) out += '.' + padInt(Math.round(rem), 7);
    return out;
  };
  CsTimeSpan.prototype.toString = CsTimeSpan.prototype.ToString;
  CsTimeSpan.prototype.valueOf = function () { return this._ticks; };

  CsTimeSpan.FromDays = function (v) { return tsFromTicks(Number(v) * TICKS_PER_DAY); };
  CsTimeSpan.FromHours = function (v) { return tsFromTicks(Number(v) * 3600 * TICKS_PER_SECOND); };
  CsTimeSpan.FromMinutes = function (v) { return tsFromTicks(Number(v) * 60 * TICKS_PER_SECOND); };
  CsTimeSpan.FromSeconds = function (v) { return tsFromTicks(Number(v) * TICKS_PER_SECOND); };
  CsTimeSpan.FromMilliseconds = function (v) { return tsFromTicks(Number(v) * TICKS_PER_MS); };
  CsTimeSpan.FromTicks = function (v) { return tsFromTicks(Number(v)); };
  CsTimeSpan.Add = function (a, b) { return tsFromTicks(a._ticks + b._ticks); };
  CsTimeSpan.Subtract = function (a, b) { return tsFromTicks(a._ticks - b._ticks); };
  CsTimeSpan.Negate = function (a) { return tsFromTicks(-a._ticks); };
  CsTimeSpan.Compare = function (a, b) { return a.CompareTo(b); };
  CsTimeSpan.Equals = function (a, b) { return a.Equals(b); };
  Object.defineProperty(CsTimeSpan, 'Zero', { get: function () { return tsFromTicks(0); }, enumerable: false });
  Object.defineProperty(CsTimeSpan, 'MinValue', { get: function () { return tsFromTicks(-9223372036854775808); }, enumerable: false });
  Object.defineProperty(CsTimeSpan, 'MaxValue', { get: function () { return tsFromTicks(9223372036854775807); }, enumerable: false });

  function parseTimeSpanValue(text) {
    if (typeof text !== 'string') return null;
    var s = text.trim();
    if (!s) return null;
    var m = /^([+-])?(?:(\d+)\.)?(\d{1,2}):(\d{2})(?::(\d{2})(?:\.(\d{1,7}))?)?$/.exec(s);
    if (!m) return null;
    var neg = m[1] === '-';
    var days = m[2] ? parseInt(m[2], 10) : 0;
    var h = parseInt(m[3], 10), mi = parseInt(m[4], 10);
    var sec = m[5] ? parseInt(m[5], 10) : 0;
    if (h > 23 || mi > 59 || sec > 59) return null;
    if (days > 10675199) return null;
    var fracTicks = m[6] ? parseInt((m[6] + '0000000').slice(0, 7), 10) : 0;
    var ticks = days * TICKS_PER_DAY + ((h * 3600 + mi * 60 + sec) * TICKS_PER_SECOND) + fracTicks;
    if (ticks > 9223372036854775807) return null;
    if (neg) ticks = -ticks;
    return tsFromTicks(ticks);
  }

  function parseTimeSpanCustom(text, fmt) {
    if (typeof text !== 'string' || typeof fmt !== 'string') return null;
    var si = 0, neg = false;
    if (text.charAt(0) === '-' || text.charAt(0) === '+') { neg = text.charAt(0) === '-'; si = 1; }
    var days = 0, h = 0, mi = 0, sec = 0, fracTicks = 0;
    function fail() { throw new Error('ts-parse-fail'); }
    function readDigits(min, max) {
      var start = si;
      while (si < text.length && si - start < max && text.charAt(si) >= '0' && text.charAt(si) <= '9') si++;
      var count = si - start;
      if (count < min) fail();
      return parseInt(text.slice(start, si), 10);
    }
    try {
      var fi = 0;
      while (fi < fmt.length) {
        var ch = fmt.charAt(fi);
        if (ch === "'" || ch === '"') {
          var quote = ch; fi++;
          while (fi < fmt.length && fmt.charAt(fi) !== quote) {
            if (text.charAt(si) !== fmt.charAt(fi)) fail();
            si++; fi++;
          }
          fi++;
          continue;
        }
        if (ch === '\\') {
          fi++;
          if (fi < fmt.length) {
            if (text.charAt(si) !== fmt.charAt(fi)) fail();
            si++; fi++;
          }
          continue;
        }
        if (ch === '%') { fi++; continue; }
        var j = fi;
        while (j < fmt.length && fmt.charAt(j) === ch) j++;
        var n = j - fi; fi = j;
        var val;
        switch (ch) {
          case 'd':
            val = n === 1 ? readDigits(1, 8) : readDigits(n, 8);
            days = val;
            break;
          case 'h':
            val = n === 1 ? readDigits(1, 2) : readDigits(2, 2);
            h = val;
            break;
          case 'm':
            val = n === 1 ? readDigits(1, 2) : readDigits(2, 2);
            mi = val;
            break;
          case 's':
            val = n === 1 ? readDigits(1, 2) : readDigits(2, 2);
            sec = val;
            break;
          case 'f': {
            var fstart = si;
            readDigits(n, n);
            fracTicks = parseInt((text.slice(fstart, si) + '0000000').slice(0, 7), 10);
            break;
          }
          case 'F': {
            var ostart = si;
            var fcount = 0;
            while (si < text.length && fcount < n && text.charAt(si) >= '0' && text.charAt(si) <= '9') { si++; fcount++; }
            if (fcount > 0) fracTicks = parseInt((text.slice(ostart, si) + '0000000').slice(0, 7), 10);
            break;
          }
          default:
            if (text.charAt(si) !== ch) fail();
            si++;
            break;
        }
      }
      if (si !== text.length) return null;
      if (h > 23 || mi > 59 || sec > 59 || days > 10675199) return null;
      var ticks = days * TICKS_PER_DAY + ((h * 3600 + mi * 60 + sec) * TICKS_PER_SECOND) + fracTicks;
      if (neg) ticks = -ticks;
      return tsFromTicks(ticks);
    } catch (_) {
      return null;
    }
  }

  function parseTimeSpanExactValue(text, format) {
    if (Array.isArray(format)) {
      for (var i = 0; i < format.length; i++) {
        var one = parseTimeSpanExactValue(text, format[i]);
        if (one !== null) return one;
      }
      return null;
    }
    if (typeof format !== 'string') return null;
    if (format === 'c' || format === 't' || format === 'T' || format === 'g' || format === 'G') {
      return parseTimeSpanValue(text);
    }
    return parseTimeSpanCustom(text, format);
  }

  CsTimeSpan.Parse = function (text) {
    var ts = parseTimeSpanValue(text);
    if (ts === null) throw new Error("FormatException: String '" + text + "' was not recognized as a valid TimeSpan.");
    return ts;
  };
  CsTimeSpan.TryParse = function (text, setter, def) {
    var ts = parseTimeSpanValue(text);
    if (ts === null) {
      if (setter) setter(def === undefined ? tsFromTicks(0) : def);
      return false;
    }
    if (setter) setter(ts);
    return true;
  };
  CsTimeSpan.ParseExact = function (text, format) {
    var ts = parseTimeSpanExactValue(text, format);
    if (ts === null) throw new Error("FormatException: String '" + text + "' was not recognized as a valid TimeSpan.");
    return ts;
  };
  CsTimeSpan.TryParseExact = function (text, format, setter, def) {
    var ts = parseTimeSpanExactValue(text, format);
    if (ts === null) {
      if (setter) setter(def === undefined ? tsFromTicks(0) : def);
      return false;
    }
    if (setter) setter(ts);
    return true;
  };

  // ---- StringBuilder

  function CsStringBuilder(value) {
    if (typeof value === 'string') this._s = value;
    else this._s = '';
  }
  Object.defineProperty(CsStringBuilder.prototype, 'Length', {
    get: function () { return this._s.length; },
    set: function (v) {
      v = Math.max(0, Math.trunc(Number(v)));
      if (v < this._s.length) this._s = this._s.slice(0, v);
      else while (this._s.length < v) this._s += '\0';
    },
    enumerable: false, configurable: true
  });
  Object.defineProperty(CsStringBuilder.prototype, 'Capacity', {
    get: function () { return Math.max(16, this._s.length); },
    set: function () { /* capacity is advisory */ },
    enumerable: false, configurable: true
  });
  function sbStr(v) {
    if (v === null || v === undefined) return '';
    if (Array.isArray(v)) return v.join('');
    return str(v);
  }
  CsStringBuilder.prototype.Append = function (v) {
    if (v === null || v === undefined) return this;
    if (typeof v === 'number') this._s += String(v);
    else this._s += sbStr(v);
    return this;
  };
  CsStringBuilder.prototype.AppendLine = function (v) {
    if (arguments.length > 0 && v !== null && v !== undefined) this._s += sbStr(v);
    this._s += '\n';
    return this;
  };
  CsStringBuilder.prototype.AppendFormat = function (format) {
    var args = Array.prototype.slice.call(arguments, 1);
    if (args.length === 1 && Array.isArray(args[0])) args = args[0];
    var self = this;
    this._s += String(format).replace(/\{(\d+)(?::([^}]*))?\}/g, function (m, idx, spec) {
      var val = args[Number(idx)];
      return spec ? fmt(val, spec) : str(val);
    });
    return this;
  };
  CsStringBuilder.prototype.Insert = function (index, v) {
    index = Math.max(0, Math.min(this._s.length, Math.trunc(Number(index))));
    this._s = this._s.slice(0, index) + sbStr(v) + this._s.slice(index);
    return this;
  };
  CsStringBuilder.prototype.Remove = function (start, length) {
    start = Math.max(0, Math.trunc(Number(start)));
    length = Math.max(0, Math.trunc(Number(length)));
    if (start + length > this._s.length) length = Math.max(0, this._s.length - start);
    this._s = this._s.slice(0, start) + this._s.slice(start + length);
    return this;
  };
  CsStringBuilder.prototype.Replace = function (oldValue, newValue, start, count) {
    oldValue = String(oldValue); newValue = String(newValue);
    if (start !== undefined && typeof start === 'number') {
      var from = Math.max(0, Math.trunc(start));
      var len = typeof count === 'number' ? Math.trunc(count) : this._s.length - from;
      var slice = this._s.slice(from, from + len);
      this._s = this._s.slice(0, from) + (oldValue === '' ? slice : slice.split(oldValue).join(newValue)) + this._s.slice(from + len);
      return this;
    }
    if (oldValue !== '') this._s = this._s.split(oldValue).join(newValue);
    return this;
  };
  CsStringBuilder.prototype.Clear = function () { this._s = ''; return this; };
  CsStringBuilder.prototype.ToString = function (start, length) {
    if (start !== undefined) return this._s.substr(start, length === undefined ? this._s.length - start : length);
    return this._s;
  };
  CsStringBuilder.prototype.toString = CsStringBuilder.prototype.ToString;
  CsStringBuilder.prototype.GetItem = function (i) { return this._s.charAt(i); };
  CsStringBuilder.prototype.SetItem = function (i, v) {
    if (i < 0 || i >= this._s.length) throw new RangeError('Index was outside the bounds of the StringBuilder.');
    this._s = this._s.slice(0, i) + String(v) + this._s.slice(i + 1);
  };

  // ---- Regex

  var REGEX_IGNORE_CASE = 1, REGEX_MULTILINE = 2, REGEX_SINGLELINE = 16, REGEX_IGNORE_WHITESPACE = 32;

  function translateRegexPattern(pattern, options) {
    var p = String(pattern);
    p = p.replace(/\\A/g, '^').replace(/\\[Zz]/g, '$');
    p = p.replace(/\(\?P<([A-Za-z_][A-Za-z0-9_]*)>/g, '(?<$1>');
    p = p.replace(/\(\?'([A-Za-z_][A-Za-z0-9_]*)'/g, '(?<$1>');
    if (options & REGEX_IGNORE_WHITESPACE) {
      var outp = '', inClass = false, i = 0;
      while (i < p.length) {
        var ch = p.charAt(i);
        if (ch === '\\') { outp += ch + (p.charAt(i + 1) || ''); i += 2; continue; }
        if (ch === '[') inClass = true;
        else if (ch === ']') inClass = false;
        if (!inClass && /\s/.test(ch)) { i++; continue; }
        if (!inClass && ch === '#') { while (i < p.length && p.charAt(i) !== '\n') i++; continue; }
        outp += ch; i++;
      }
      p = outp;
    }
    return p;
  }

  function regexFlags(options) {
    var f = '';
    if (options & REGEX_IGNORE_CASE) f += 'i';
    if (options & REGEX_MULTILINE) f += 'm';
    if (options & REGEX_SINGLELINE) f += 's';
    return f;
  }

  function CsRegex(pattern, options) {
    if (pattern instanceof CsRegex) { this._source = pattern._source; this._options = pattern._options; }
    else {
      this._source = translateRegexPattern(pattern, Number(options || 0));
      this._options = Number(options || 0);
    }
    this._flags = regexFlags(this._options);
    try { new RegExp(this._source, this._flags); } catch (e) { throw new Error('ArgumentException: invalid regex pattern: ' + e.message); }
  }

  function toCsMatch(m, input) {
    if (!m) {
      var emptyGroups = { '0': { Value: '', Success: false, Index: -1, Length: 0 } };
      emptyGroups.Count = 0;
      return new CsMatch(false, '', 0, 0, emptyGroups);
    }
    var s = String(input);
    var groups = {};
    var count = 0;
    for (var i = 0; i < m.length; i++) {
      var val = m[i];
      var idx = i === 0 ? m.index : (val === undefined ? -1 : s.indexOf(val, m.index));
      groups[String(i)] = { Value: val === undefined ? '' : val, Success: val !== undefined, Index: idx, Length: val === undefined ? 0 : val.length };
      count++;
    }
    if (m.groups) {
      Object.keys(m.groups).forEach(function (name) {
        var val = m.groups[name];
        var idx = val === undefined ? -1 : s.indexOf(val, m.index);
        groups[name] = { Value: val === undefined ? '' : val, Success: val !== undefined, Index: idx, Length: val === undefined ? 0 : val.length, Name: name };
      });
    }
    groups.Count = count;
    return new CsMatch(true, m[0], m.index, m[0].length, groups);
  }

  function CsMatch(success, value, index, length, groups) {
    this.Success = success;
    this.Value = value;
    this.Index = index;
    this.Length = length;
    this.Groups = groups;
  }
  CsMatch.prototype.ToString = function () { return this.Value; };
  CsMatch.prototype.toString = CsMatch.prototype.ToString;

  CsRegex.prototype._fresh = function (global) {
    return new RegExp(this._source, this._flags + (global ? 'g' : ''));
  };
  CsRegex.prototype.IsMatch = function (input) {
    return this._fresh(false).test(String(input));
  };
  CsRegex.prototype.Match = function (input) {
    var s = String(input);
    var m = this._fresh(false).exec(s);
    return toCsMatch(m, s);
  };
  CsRegex.prototype.Matches = function (input) {
    var s = String(input);
    var re = this._fresh(true);
    var out = [];
    var m;
    while ((m = re.exec(s)) !== null) {
      out.push(toCsMatch(m, s));
      if (m[0] === '') re.lastIndex++;
    }
    return out;
  };
  CsRegex.prototype.Replace = function (input, replacement, count) {
    var s = String(input);
    if (typeof replacement === 'function') {
      var self = this;
      return s.replace(this._fresh(false), function () {
        var args = Array.prototype.slice.call(arguments);
        var extra = args.length > 3 ? args.slice(3) : [];
        var groups = {};
        for (var i = 0; i < extra.length; i++) {
          if (typeof extra[i] === 'object' && extra[i] !== null) {
            Object.keys(extra[i]).forEach(function (name) {
              var val = extra[i][name];
              groups[name] = { Value: val === undefined ? '' : val, Success: val !== undefined, Index: -1, Length: val === undefined ? 0 : val.length };
            });
          }
        }
        groups['0'] = { Value: args[0], Success: true, Index: args[args.length - 2], Length: args[0].length };
        return String(replacement(new CsMatch(true, args[0], args[args.length - 2], args[0].length, groups)));
      });
    }
    var rep = String(replacement);
    if (typeof count === 'number' && count > 0) {
      var re = this._fresh(false);
      var done = 0;
      while (done < count) {
        var m = re.exec(s);
        if (!m) break;
        var idx = m.index;
        s = s.slice(0, idx) + m[0].replace(new RegExp(this._source, this._flags), rep) + s.slice(idx + m[0].length);
        done++;
        if (m[0] === '') break;
      }
      return s;
    }
    return s.replace(this._fresh(true), rep);
  };
  CsRegex.prototype.Split = function (input, count) {
    var parts = String(input).split(this._fresh(false));
    if (typeof count === 'number' && count > 0 && parts.length > count) parts = parts.slice(0, count);
    return parts;
  };
  CsRegex.prototype.ToString = function () { return this._source; };

  CsRegex.Escape = function (text) {
    return String(text).replace(/[\\*+?|()\[\]{}^$.|#\s]/g, function (ch) {
      if (ch === ' ') return '\\ ';
      if (ch === '#') return '\\#';
      if (ch === '\t' || ch === '\n' || ch === '\r' || ch === '\f') return ch;
      return '\\' + ch;
    });
  };
  CsRegex.Unescape = function (text) {
    return String(text).replace(/\\(.)/g, function (m, ch) {
      if (ch === 'n') return '\n';
      if (ch === 'r') return '\r';
      if (ch === 't') return '\t';
      if (ch === 'f') return '\f';
      return ch;
    });
  };
  CsRegex.IsMatch = function (input, pattern, options) { return new CsRegex(pattern, options).IsMatch(input); };
  CsRegex.Match = function (input, pattern, options) { return new CsRegex(pattern, options).Match(input); };
  CsRegex.Matches = function (input, pattern, options) { return new CsRegex(pattern, options).Matches(input); };
  CsRegex.Replace = function (input, pattern, replacement, options) { return new CsRegex(pattern, options).Replace(input, replacement); };
  CsRegex.Split = function (input, pattern, options) { return new CsRegex(pattern, options).Split(input); };

  // ---- Convert

  function convertNumber(v, kind) {
    if (v === null || v === undefined) return 0;
    if (typeof v === 'boolean') return v ? 1 : 0;
    if (typeof v === 'number') {
      if (kind === 'int') {
        if (isNaN(v)) throw new Error('OverflowException: Value was either too large or too small for an Int32.');
        return math.Round(v);
      }
      return v;
    }
    if (typeof v === 'string') {
      var s = v.trim();
      if (s === '') throw new Error('FormatException: Input string was not in a correct format.');
      if (kind === 'int') {
        if (!/^[+-]?\d+$/.test(s)) throw new Error('FormatException: Input string was not in a correct format.');
        return parseInt(s, 10);
      }
      var n = Number(s);
      if (isNaN(n)) throw new Error('FormatException: Input string was not in a correct format.');
      return n;
    }
    throw new Error('InvalidCastException: Convert does not support this value.');
  }

  function convertFromBase(v, fromBase) {
    var s = (v === null || v === undefined ? '' : String(v)).trim();
    var base = Number(fromBase);
    var n = parseInt(s, base);
    if (s === '' || isNaN(n)) throw new Error('FormatException: Could not find any recognizable digits.');
    return n;
  }

  var ConvertApi = {
    ToInt32: function (v, fromBase) { return fromBase !== undefined ? convertFromBase(v, fromBase) : convertNumber(v, 'int'); },
    ToInt64: function (v, fromBase) { return fromBase !== undefined ? convertFromBase(v, fromBase) : convertNumber(v, 'int'); },
    ToInt16: function (v, fromBase) { return fromBase !== undefined ? convertFromBase(v, fromBase) : convertNumber(v, 'int'); },
    ToByte: function (v, fromBase) { return fromBase !== undefined ? convertFromBase(v, fromBase) : convertNumber(v, 'int'); },
    ToDouble: function (v) { return convertNumber(v, 'double'); },
    ToSingle: function (v) { return convertNumber(v, 'double'); },
    ToDecimal: function (v) { return convertNumber(v, 'double'); },
    ToBoolean: function (v) {
      if (typeof v === 'boolean') return v;
      if (typeof v === 'number') return v !== 0;
      if (v === null || v === undefined) return false;
      if (typeof v === 'string') {
        var s = v.trim().toLowerCase();
        if (s === 'true') return true;
        if (s === 'false') return false;
        throw new Error('FormatException: String was not recognized as a valid Boolean.');
      }
      throw new Error('InvalidCastException: Convert.ToBoolean does not support this value.');
    },
    ToString: function (v, arg) {
      if (arg === undefined) return str(v);
      if (typeof arg === 'number') {
        var n = Math.trunc(Number(v));
        var base = Math.trunc(arg);
        if (base !== 2 && base !== 8 && base !== 10 && base !== 16) throw new Error('ArgumentException: Invalid base.');
        return (n < 0 ? '-' : '') + Math.abs(n).toString(base);
      }
      if (typeof arg === 'string') return fmt(v, arg);
      return str(v);
    },
    ToChar: function (v) {
      if (typeof v === 'string') return v.charAt(0);
      return String.fromCharCode(Number(v));
    },
    ToDateTime: function (v) {
      if (v instanceof CsDateTime) return v;
      return CsDateTime.Parse(v);
    },
    ToBase64String: function (bytes) { return base64Encode(bytes); },
    FromBase64String: function (text) { return base64Decode(text); }
  };

  // ---- Encoding.UTF8 (manual UTF-8 codec, no TextEncoder/TextDecoder dependency)

  function utf8Encode(value) {
    if (value === null || value === undefined) throw new TypeError('ArgumentNullException: string is null');
    var s = String(value);
    var out = [];
    for (var i = 0; i < s.length; i++) {
      var code = s.charCodeAt(i);
      if (code >= 0xD800 && code <= 0xDBFF) {
        var next = i + 1 < s.length ? s.charCodeAt(i + 1) : 0;
        if (next >= 0xDC00 && next <= 0xDFFF) {
          code = 0x10000 + ((code - 0xD800) << 10) + (next - 0xDC00);
          i++;
        } else {
          code = 0xFFFD;
        }
      } else if (code >= 0xDC00 && code <= 0xDFFF) {
        code = 0xFFFD;
      }
      if (code < 0x80) out.push(code);
      else if (code < 0x800) out.push(0xC0 | (code >> 6), 0x80 | (code & 0x3F));
      else if (code < 0x10000) out.push(0xE0 | (code >> 12), 0x80 | ((code >> 6) & 0x3F), 0x80 | (code & 0x3F));
      else out.push(0xF0 | (code >> 18), 0x80 | ((code >> 12) & 0x3F), 0x80 | ((code >> 6) & 0x3F), 0x80 | (code & 0x3F));
    }
    return out;
  }

  function utf8ByteAt(bytes, i) {
    if (i >= bytes.length) return -1;
    var n = Number(bytes[i]);
    if (!isFinite(n) || Math.floor(n) !== n || n < 0 || n > 255) return -1;
    return n;
  }

  function utf8Decode(bytes) {
    if (bytes === null || bytes === undefined) throw new TypeError('ArgumentNullException: bytes is null');
    var out = '';
    var i = 0;
    var len = bytes.length >>> 0;
    while (i < len) {
      var b0 = utf8ByteAt(bytes, i);
      if (b0 < 0) { out += '\uFFFD'; i++; continue; }
      if (b0 < 0x80) { out += String.fromCharCode(b0); i++; continue; }
      if (b0 >= 0xC2 && b0 <= 0xDF) {
        var b1 = utf8ByteAt(bytes, i + 1);
        if (b1 >= 0x80 && b1 <= 0xBF) {
          out += String.fromCharCode(((b0 & 0x1F) << 6) | (b1 & 0x3F));
          i += 2;
        } else { out += '\uFFFD'; i++; }
        continue;
      }
      if (b0 >= 0xE0 && b0 <= 0xEF) {
        var c1 = utf8ByteAt(bytes, i + 1), c2 = utf8ByteAt(bytes, i + 2);
        var lo = b0 === 0xE0 ? 0xA0 : 0x80;
        var hi = b0 === 0xED ? 0x9F : 0xBF;
        if (c1 >= lo && c1 <= hi && c2 >= 0x80 && c2 <= 0xBF) {
          out += String.fromCharCode(((b0 & 0x0F) << 12) | ((c1 & 0x3F) << 6) | (c2 & 0x3F));
          i += 3;
        } else { out += '\uFFFD'; i++; }
        continue;
      }
      if (b0 >= 0xF0 && b0 <= 0xF4) {
        var d1 = utf8ByteAt(bytes, i + 1), d2 = utf8ByteAt(bytes, i + 2), d3 = utf8ByteAt(bytes, i + 3);
        var dlo = b0 === 0xF0 ? 0x90 : 0x80;
        var dhi = b0 === 0xF4 ? 0x8F : 0xBF;
        if (d1 >= dlo && d1 <= dhi && d2 >= 0x80 && d2 <= 0xBF && d3 >= 0x80 && d3 <= 0xBF) {
          var cp = ((b0 & 0x07) << 18) | ((d1 & 0x3F) << 12) | ((d2 & 0x3F) << 6) | (d3 & 0x3F);
          cp -= 0x10000;
          out += String.fromCharCode(0xD800 + (cp >> 10), 0xDC00 + (cp & 0x3FF));
          i += 4;
        } else { out += '\uFFFD'; i++; }
        continue;
      }
      out += '\uFFFD';
      i++;
    }
    return out;
  }

  var EncodingApi = {
    UTF8: {
      GetBytes: function (value) { return utf8Encode(value); },
      GetByteCount: function (value) { return utf8Encode(value).length; },
      GetString: function (bytes) { return utf8Decode(bytes); },
      ToString: function () { return 'System.Text.UTF8Encoding'; }
    }
  };

  // ---- Base64 (pure JS; standard alphabet, whitespace ignored when decoding)

  var BASE64_CHARS = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';

  function base64ByteAt(bytes, i) {
    var n = Number(bytes[i]);
    if (!isFinite(n) || Math.floor(n) !== n || n < 0 || n > 255) throw new Error('ArgumentOutOfRangeException: byte value out of range.');
    return n;
  }

  function base64Encode(bytes) {
    if (bytes === null || bytes === undefined) throw new TypeError('ArgumentNullException: bytes is null');
    var len = bytes.length >>> 0;
    var out = '';
    for (var i = 0; i < len; i += 3) {
      var b0 = base64ByteAt(bytes, i);
      var has1 = i + 1 < len, has2 = i + 2 < len;
      var b1 = has1 ? base64ByteAt(bytes, i + 1) : 0;
      var b2 = has2 ? base64ByteAt(bytes, i + 2) : 0;
      out += BASE64_CHARS.charAt(b0 >> 2);
      out += BASE64_CHARS.charAt(((b0 & 3) << 4) | (b1 >> 4));
      out += has1 ? BASE64_CHARS.charAt(((b1 & 15) << 2) | (b2 >> 6)) : '=';
      out += has2 ? BASE64_CHARS.charAt(b2 & 63) : '=';
    }
    return out;
  }

  function base64Decode(text) {
    if (text === null || text === undefined) throw new TypeError('ArgumentNullException: text is null');
    var s = String(text).replace(/[\t\n\r ]/g, '');
    var invalid = function () {
      return new Error('FormatException: The input is not a valid Base-64 string as it contains a non-base 64 character, more than two padding characters, or an illegal character among the padding characters.');
    };
    if (s.length === 0) return [];
    if (s.length % 4 !== 0) throw invalid();
    var out = [];
    for (var i = 0; i < s.length; i += 4) {
      var last = i + 4 === s.length;
      var c0 = BASE64_CHARS.indexOf(s.charAt(i));
      var c1 = BASE64_CHARS.indexOf(s.charAt(i + 1));
      var ch2 = s.charAt(i + 2), ch3 = s.charAt(i + 3);
      var pad2 = ch2 === '=', pad3 = ch3 === '=';
      if (c0 < 0 || c1 < 0) throw invalid();
      if ((pad2 || pad3) && !last) throw invalid();
      if (pad2 && !pad3) throw invalid();
      var c2 = pad2 ? 0 : BASE64_CHARS.indexOf(ch2);
      var c3 = pad3 ? 0 : BASE64_CHARS.indexOf(ch3);
      if (c2 < 0 || c3 < 0) throw invalid();
      out.push((c0 << 2) | (c1 >> 4));
      if (!pad2) out.push(((c1 & 15) << 4) | (c2 >> 2));
      if (!pad3) out.push(((c2 & 3) << 6) | c3);
    }
    return out;
  }

  // ---- Stopwatch

  function stopwatchNow() {
    if (typeof performance !== 'undefined' && performance !== null && typeof performance.now === 'function') return performance.now();
    return Date.now();
  }
  function Stopwatch() { this._start = null; this._elapsed = 0; }
  Stopwatch.prototype.Start = function () { if (this._start === null) this._start = stopwatchNow(); return this; };
  Stopwatch.prototype.Stop = function () {
    if (this._start !== null) { this._elapsed += stopwatchNow() - this._start; this._start = null; }
    return this;
  };
  Stopwatch.prototype.Reset = function () { this._elapsed = 0; this._start = null; return this; };
  Stopwatch.prototype.Restart = function () { this._elapsed = 0; this._start = stopwatchNow(); return this; };
  Object.defineProperty(Stopwatch.prototype, 'ElapsedMilliseconds', {
    get: function () { return this._elapsed + (this._start === null ? 0 : stopwatchNow() - this._start); },
    enumerable: false, configurable: true
  });
  Object.defineProperty(Stopwatch.prototype, 'ElapsedTicks', {
    get: function () { return Math.round(this.ElapsedMilliseconds * TICKS_PER_MS); },
    enumerable: false, configurable: true
  });
  Object.defineProperty(Stopwatch.prototype, 'Elapsed', {
    get: function () { return tsFromTicks(Math.round(this.ElapsedMilliseconds * TICKS_PER_MS)); },
    enumerable: false, configurable: true
  });
  Object.defineProperty(Stopwatch.prototype, 'IsRunning', {
    get: function () { return this._start !== null; },
    enumerable: false, configurable: true
  });
  Stopwatch.StartNew = function () { var s = new Stopwatch(); s.Start(); return s; };

  // ---- bool/string TryParse & Dictionary.TryGetValue helpers (out value delivered via setter)

  function styleAllowsThousands(style) {
    if (style === true) return true;
    if (typeof style === 'number') return (style & 64) !== 0;
    return false;
  }
  function stripThousands(s, allow) {
    if (!allow) return s;
    var m = /^([+-]?)(\d[\d,]*)(?:\.(\d*))?([eE][+-]?\d+)?$/.exec(s);
    if (!m) return null;
    var intPart = m[2];
    if (intPart.charAt(intPart.length - 1) === ',' || intPart.indexOf(',,') >= 0) return null;
    return m[1] + intPart.replace(/,/g, '') + (m[3] !== undefined ? '.' + m[3] : '') + (m[4] || '');
  }
  function tryParseInt(v, setter, def, style) {
    if (v === null || v === undefined) { if (setter) setter(def === undefined ? 0 : def); return false; }
    var s = String(v).trim();
    var cleaned = stripThousands(s, styleAllowsThousands(style));
    if (cleaned === null || !/^[+-]?\d+$/.test(cleaned)) { if (setter) setter(def === undefined ? 0 : def); return false; }
    var n = parseInt(cleaned, 10);
    if (!isFinite(n)) { if (setter) setter(def === undefined ? 0 : def); return false; }
    if (setter) setter(n);
    return true;
  }
  function tryParseNumber(v, setter, def, style) {
    if (v === null || v === undefined) { if (setter) setter(def === undefined ? 0 : def); return false; }
    var s = String(v).trim();
    if (s === '') { if (setter) setter(def === undefined ? 0 : def); return false; }
    var cleaned = stripThousands(s, styleAllowsThousands(style));
    if (cleaned === null || !/^[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?$/.test(cleaned)) {
      if (setter) setter(def === undefined ? 0 : def);
      return false;
    }
    var n = Number(cleaned);
    if (isNaN(n)) { if (setter) setter(def === undefined ? 0 : def); return false; }
    if (setter) setter(n);
    return true;
  }
  function tryParseBool(v, setter, def) {
    if (v === null || v === undefined) { if (setter) setter(def === undefined ? false : def); return false; }
    var s = String(v).trim().toLowerCase();
    if (s === 'true') { if (setter) setter(true); return true; }
    if (s === 'false') { if (setter) setter(false); return true; }
    if (setter) setter(def === undefined ? false : def);
    return false;
  }
  function tryGetValue(dict, key, setter, def) {
    if (dict === null || dict === undefined) throw new TypeError('NullReferenceException: dictionary is null');
    if (dict instanceof Dictionary || dict instanceof SortedDictionary) {
      if (dict.ContainsKey(key)) { if (setter) setter(dict.GetItem(key)); return true; }
      if (setter) setter(def === undefined ? null : def);
      return false;
    }
    if (typeof dict === 'object' && Object.prototype.hasOwnProperty.call(dict, key)) {
      if (setter) setter(dict[key]);
      return true;
    }
    if (setter) setter(def === undefined ? null : def);
    return false;
  }

  // ---------------------------------------------------------------- BCL M2: JsonSerializer/JsonDocument, Guid, HashSet, Enum, DateTime.ParseExact, LINQ breadth

  function Grouping(key, items) {
    this.Key = key;
    this._a = items;
  }
  Grouping.prototype.Count = function () { return this._a.length; };
  Grouping.prototype.ToArray = function () { return this._a.slice(); };
  Grouping.prototype[Symbol.iterator] = function () { return this._a[Symbol.iterator](); };
  Object.defineProperty(Grouping.prototype, 'Values', {
    get: function () { return new List(this._a.slice()); }, enumerable: false, configurable: true
  });

  linq.firstOrDefault = function (src, pred, def) {
    var a = toArray(src);
    for (var i = 0; i < a.length; i++) if (!pred || pred(a[i], i)) return a[i];
    return def !== undefined ? def : null;
  };
  linq.lastOrDefault = function (src, pred, def) {
    var a = toArray(src);
    for (var i = a.length - 1; i >= 0; i--) if (!pred || pred(a[i], i)) return a[i];
    return def !== undefined ? def : null;
  };
  linq.single = function (src, pred, def) {
    var a = toArray(src), found = null, count = 0;
    for (var i = 0; i < a.length; i++) {
      if (!pred || pred(a[i], i)) {
        found = a[i];
        count++;
        if (count > 1) throw new Error('Sequence contains more than one matching element');
      }
    }
    if (count === 0) throw new Error('Sequence contains no matching element');
    return found;
  };
  linq.singleOrDefault = function (src, pred, def) {
    var a = toArray(src), found = null, count = 0;
    for (var i = 0; i < a.length; i++) {
      if (!pred || pred(a[i], i)) {
        found = a[i];
        count++;
        if (count > 1) throw new Error('Sequence contains more than one matching element');
      }
    }
    if (count === 0) return def !== undefined ? def : null;
    return found;
  };
  linq.selectMany = function (src, collSel, resSel) {
    var a = toArray(src), out = [];
    for (var i = 0; i < a.length; i++) {
      var inner = toArray(collSel(a[i], i));
      for (var j = 0; j < inner.length; j++) {
        out.push(resSel ? resSel(a[i], inner[j], i) : inner[j]);
      }
    }
    return out;
  };
  linq.groupBy = function (src, keySel, elemSel, resSel, comparer) {
    var a = toArray(src);
    var groups = [];
    var useMap = !comparer;
    var norm = null;
    if (useMap) {
      var map = new Map();
      for (var i = 0; i < a.length; i++) {
        var v = a[i], k = keySel(v, i);
        if (!map.has(k)) map.set(k, { key: k, items: [] });
        map.get(k).items.push(elemSel ? elemSel(v, i) : v);
      }
      map.forEach(function (g) { groups.push(g); });
    } else {
      norm = comparer.__csIgnoreCase ? function (k) { return typeof k === 'string' ? k.toUpperCase() : k; } : function (k) { return k; };
      var indexMap = (comparer.__csComparer) ? new Map() : null;
      for (var gi = 0; gi < a.length; gi++) {
        var gv = a[gi], gk = keySel(gv, gi);
        var found = null;
        if (indexMap) {
          var mk = norm(gk);
          if (indexMap.has(mk)) found = indexMap.get(mk);
        } else {
          for (var gj = 0; gj < groups.length; gj++) {
            if (comparerEquals(comparer, groups[gj].key, gk)) { found = groups[gj]; break; }
          }
        }
        if (!found) {
          found = { key: gk, items: [] };
          if (indexMap) indexMap.set(norm(gk), found);
          groups.push(found);
        }
        found.items.push(elemSel ? elemSel(gv, gi) : gv);
      }
    }
    var result = groups.map(function (g) { return new Grouping(g.key, g.items); });
    if (resSel) return result.map(function (g) { return resSel(g.Key, g); });
    return result;
  };
  linq.toDictionary = function (src, keySel, elemSel, comparer) {
    var a = toArray(src);
    var dict = new Dictionary([], comparer);
    for (var i = 0; i < a.length; i++) {
      var k = keySel(a[i], i);
      if (dict.ContainsKey(k)) throw new Error('An item with the same key has already been added: ' + k);
      dict.Add(k, elemSel ? elemSel(a[i], i) : a[i]);
    }
    return dict;
  };
  function defaultElement(a) {
    for (var i = 0; i < a.length; i++) {
      if (a[i] !== null && a[i] !== undefined) {
        if (typeof a[i] === 'number') return 0;
        if (typeof a[i] === 'boolean') return false;
        return null;
      }
    }
    return null;
  }
  linq.elementAt = function (src, index) {
    var a = toArray(src);
    index = Number(index);
    if (!isFinite(index) || Math.floor(index) !== index || index < 0 || index >= a.length) {
      throw new Error('ArgumentOutOfRangeException: Index was out of range.');
    }
    return a[index];
  };
  linq.elementAtOrDefault = function (src, index) {
    var a = toArray(src);
    index = Number(index);
    if (!isFinite(index) || Math.floor(index) !== index || index < 0 || index >= a.length) {
      return defaultElement(a);
    }
    return a[index];
  };
  linq.contains = function (src, value, comparer) {
    var a = toArray(src);
    if (!comparer) return a.indexOf(value) >= 0;
    for (var i = 0; i < a.length; i++) if (comparerEquals(comparer, a[i], value)) return true;
    return false;
  };
  linq.reverse = function (src) { return toArray(src).slice().reverse(); };
  linq.concat = function (src, second) { return toArray(src).concat(toArray(second)); };
  linq.skipWhile = function (src, pred) {
    var a = toArray(src), i = 0;
    while (i < a.length && pred(a[i], i)) i++;
    return a.slice(i);
  };
  linq.takeWhile = function (src, pred) {
    var a = toArray(src), i = 0;
    while (i < a.length && pred(a[i], i)) i++;
    return a.slice(0, i);
  };
  linq.defaultIfEmpty = function (src, def) {
    var a = toArray(src).slice();
    if (a.length === 0) return [def === undefined ? null : def];
    return a;
  };
  linq.cast = function (src) { return toArray(src).slice(); };
  function reverseInPlace(src) {
    var a = toArray(src);
    a.reverse();
    return src;
  }

  Dictionary.prototype.GetValueOrDefault = function (key, def) {
    if (this._hasKey(key)) return this._m.get(this._realKey(key));
    return def === undefined ? null : def;
  };

  // ---- HashSet<T> (JS Set backed, insertion ordered)

  function HashSet(items, comparer) {
    this._s = new Set();
    this._keys = new Map();
    this._cmp = comparer || null;
    this._ic = !!(comparer && comparer.__csIgnoreCase);
    if (items !== undefined && items !== null) {
      var a = toArray(items);
      for (var i = 0; i < a.length; i++) this.Add(a[i]);
    }
  }
  HashSet.prototype._key = function (v) {
    if (this._ic && typeof v === 'string') return v.toUpperCase();
    return csValueKey(v);
  };
  HashSet.prototype._has = function (v) { return this._keys.has(this._key(v)); };
  Object.defineProperty(HashSet.prototype, 'Count', { get: function () { return this._s.size; }, enumerable: false, configurable: true });
  HashSet.prototype.Add = function (v) {
    var k = this._key(v);
    if (this._keys.has(k)) return false;
    this._keys.set(k, v);
    this._s.add(v);
    return true;
  };
  HashSet.prototype.Remove = function (v) {
    var k = this._key(v);
    if (!this._keys.has(k)) return false;
    var orig = this._keys.get(k);
    this._keys.delete(k);
    return this._s.delete(orig);
  };
  HashSet.prototype.Contains = function (v) { return this._has(v); };
  HashSet.prototype.Clear = function () { this._s.clear(); this._keys.clear(); };
  HashSet.prototype.UnionWith = function (other) {
    var a = toArray(other);
    for (var i = 0; i < a.length; i++) this.Add(a[i]);
  };
  HashSet.prototype.IntersectWith = function (other) {
    var a = toArray(other), keep = new Set(), self = this;
    for (var i = 0; i < a.length; i++) keep.add(self._key(a[i]));
    Array.from(this._s).forEach(function (v) { if (!keep.has(self._key(v))) self.Remove(v); });
  };
  HashSet.prototype.ExceptWith = function (other) {
    var a = toArray(other);
    for (var i = 0; i < a.length; i++) this.Remove(a[i]);
  };
  HashSet.prototype.SymmetricExceptWith = function (other) {
    var a = toArray(other);
    for (var i = 0; i < a.length; i++) {
      if (this._has(a[i])) this.Remove(a[i]);
      else this.Add(a[i]);
    }
  };
  HashSet.prototype.IsSubsetOf = function (other) {
    var a = toArray(other), keep = new Set(), self = this;
    for (var i = 0; i < a.length; i++) keep.add(self._key(a[i]));
    var ok = true;
    this._s.forEach(function (v) { if (!keep.has(self._key(v))) ok = false; });
    return ok;
  };
  HashSet.prototype.IsSupersetOf = function (other) {
    var a = toArray(other), self = this;
    for (var i = 0; i < a.length; i++) if (!self._has(a[i])) return false;
    return true;
  };
  HashSet.prototype.Overlaps = function (other) {
    var a = toArray(other), self = this;
    for (var i = 0; i < a.length; i++) if (self._has(a[i])) return true;
    return false;
  };
  HashSet.prototype.SetEquals = function (other) {
    var a = toArray(other), keep = new Set(), self = this;
    for (var i = 0; i < a.length; i++) keep.add(self._key(a[i]));
    if (keep.size !== this._s.size) return false;
    var ok = true;
    this._s.forEach(function (v) { if (!keep.has(self._key(v))) ok = false; });
    return ok;
  };
  HashSet.prototype.ToArray = function () { return Array.from(this._s); };
  HashSet.prototype.ToList = function () { return new List(Array.from(this._s)); };
  HashSet.prototype[Symbol.iterator] = function () { return this._s[Symbol.iterator](); };

  // ---- Guid (canonical lowercase string)

  function normalizeGuid(value) {
    if (typeof value !== 'string') return null;
    var s = value.trim();
    if ((s.charAt(0) === '{' && s.charAt(s.length - 1) === '}') || (s.charAt(0) === '(' && s.charAt(s.length - 1) === ')')) {
      s = s.slice(1, -1);
    }
    if (s.length === 36) {
      if (!/^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/.test(s)) return null;
    } else if (s.length === 32) {
      if (!/^[0-9a-fA-F]{32}$/.test(s)) return null;
    } else {
      return null;
    }
    var h = s.replace(/-/g, '').toLowerCase();
    return h.slice(0, 8) + '-' + h.slice(8, 12) + '-' + h.slice(12, 16) + '-' + h.slice(16, 20) + '-' + h.slice(20);
  }

  var GuidApi = {
    Empty: '00000000-0000-0000-0000-000000000000',
    NewGuid: function () {
      if (typeof crypto !== 'undefined' && crypto && typeof crypto.randomUUID === 'function') {
        try { return normalizeGuid(crypto.randomUUID()); } catch (_) { /* fall through */ }
      }
      var g = 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, function (c) {
        var r = Math.random() * 16 | 0;
        var v = c === 'x' ? r : ((r & 3) | 8);
        return v.toString(16);
      });
      return normalizeGuid(g);
    },
    Parse: function (text) {
      var g = normalizeGuid(text);
      if (g === null) throw new Error('FormatException: Guid should contain 32 digits with 4 dashes (xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx).');
      return g;
    },
    TryParse: function (text, setter, def) {
      var g = normalizeGuid(text);
      if (g === null) {
        if (setter) setter(def === undefined ? GuidApi.Empty : def);
        return false;
      }
      if (setter) setter(g);
      return true;
    },
    ToString: function (g, format) {
      if (g === null || g === undefined) throw new TypeError('NullReferenceException: Guid receiver is null');
      var canonical = normalizeGuid(String(g));
      if (canonical === null) canonical = String(g);
      var compact = canonical.replace(/-/g, '');
      var fmt = format === undefined || format === null || format === '' ? 'D' : String(format);
      switch (fmt) {
        case 'D': case 'd': return canonical;
        case 'N': case 'n': return compact;
        case 'B': case 'b': return '{' + canonical + '}';
        case 'P': case 'p': return '(' + canonical + ')';
        default: throw new Error('FormatException: Format string can be only "D", "d", "N", "n", "B", "b", "P" or "p".');
      }
    },
    Equals: function (a, b) {
      var na = normalizeGuid(String(a)), nb = normalizeGuid(String(b));
      if (na !== null && nb !== null) return na === nb;
      return String(a).toLowerCase() === String(b).toLowerCase();
    },
    CompareTo: function (a, b) {
      var sa = String(a).toLowerCase(), sb = String(b).toLowerCase();
      return sa < sb ? -1 : (sa > sb ? 1 : 0);
    }
  };

  // ---- Enum helpers

  function enumName(enumObj, value) {
    if (enumObj && typeof enumObj === 'object') {
      var keys = Object.keys(enumObj);
      for (var i = 0; i < keys.length; i++) {
        if (enumObj[keys[i]] === value) return keys[i];
      }
    }
    return String(value);
  }
  function enumParse(enumObj, text, ignoreCase) {
    if (text === null || text === undefined) throw new TypeError('ArgumentNullException: value is null');
    var s = String(text).trim();
    if (s === '') throw new Error('ArgumentException: Requested value was not found.');
    if (/^[+-]?\d+$/.test(s)) return Number(s);
    var keys = enumObj ? Object.keys(enumObj) : [];
    var parts = s.split(',');
    var result = 0;
    for (var p = 0; p < parts.length; p++) {
      var name = parts[p].trim();
      var found = null;
      for (var i = 0; i < keys.length; i++) {
        var k = keys[i];
        if (k === name || (ignoreCase && k.toLowerCase() === name.toLowerCase())) { found = k; break; }
      }
      if (found === null) throw new Error("ArgumentException: Requested value '" + name + "' was not found.");
      result = result | Number(enumObj[found]);
    }
    return result;
  }
  function enumTryParse(enumObj, text, ignoreCase, setter, def) {
    try {
      var v = enumParse(enumObj, text, ignoreCase);
      if (setter) setter(v);
      return true;
    } catch (_) {
      if (setter) setter(def === undefined ? 0 : def);
      return false;
    }
  }
  function enumNames(enumObj) { return enumObj ? Object.keys(enumObj) : []; }
  function enumValues(enumObj) {
    if (!enumObj) return [];
    return Object.keys(enumObj).map(function (k) { return enumObj[k]; }).sort(function (a, b) { return a - b; });
  }
  function enumIsDefined(enumObj, value) {
    if (!enumObj) return false;
    if (typeof value === 'number') {
      var keys = Object.keys(enumObj);
      for (var i = 0; i < keys.length; i++) if (enumObj[keys[i]] === value) return true;
      return false;
    }
    if (typeof value === 'string') {
      if (/^[+-]?\d+$/.test(value.trim())) return enumIsDefined(enumObj, Number(value.trim()));
      return Object.prototype.hasOwnProperty.call(enumObj, value);
    }
    return false;
  }

  // ---- System.Text.Json (JsonSerializer / JsonDocument / JsonElement)

  var JSON_VALUE_KINDS = { Undefined: 0, Object: 1, Array: 2, String: 3, Number: 4, True: 5, False: 6, Null: 7 };

  function CsJsonElement(value) {
    this._v = value;
  }
  Object.defineProperty(CsJsonElement.prototype, 'ValueKind', {
    get: function () {
      var v = this._v;
      if (v === undefined) return JSON_VALUE_KINDS.Undefined;
      if (v === null) return JSON_VALUE_KINDS.Null;
      if (Array.isArray(v)) return JSON_VALUE_KINDS.Array;
      if (typeof v === 'string') return JSON_VALUE_KINDS.String;
      if (typeof v === 'number') return JSON_VALUE_KINDS.Number;
      if (typeof v === 'boolean') return v ? JSON_VALUE_KINDS.True : JSON_VALUE_KINDS.False;
      if (typeof v === 'object') return JSON_VALUE_KINDS.Object;
      return JSON_VALUE_KINDS.Undefined;
    },
    enumerable: false, configurable: true
  });
  CsJsonElement.prototype.GetProperty = function (name) {
    var v = this._v;
    if (v === null || v === undefined || typeof v !== 'object' || Array.isArray(v) || !Object.prototype.hasOwnProperty.call(v, name)) {
      throw new Error("KeyNotFoundException: The given key '" + name + "' was not present in the dictionary.");
    }
    return new CsJsonElement(v[name]);
  };
  CsJsonElement.prototype.GetString = function () {
    if (this._v === null || this._v === undefined) return null;
    if (typeof this._v !== 'string') throw new Error('InvalidOperationException: The requested operation requires an element of type String.');
    return this._v;
  };
  CsJsonElement.prototype.GetInt32 = function () {
    var n = this._requireNumber();
    if (Math.floor(n) !== n) throw new Error('InvalidOperationException: The requested operation requires an element of type Number (integer).');
    return Math.trunc(n);
  };
  CsJsonElement.prototype.GetInt64 = CsJsonElement.prototype.GetInt32;
  CsJsonElement.prototype.GetDouble = function () { return this._requireNumber(); };
  CsJsonElement.prototype.GetSingle = CsJsonElement.prototype.GetDouble;
  CsJsonElement.prototype.GetDecimal = CsJsonElement.prototype.GetDouble;
  CsJsonElement.prototype._requireNumber = function () {
    if (typeof this._v !== 'number') throw new Error('InvalidOperationException: The requested operation requires an element of type Number.');
    return this._v;
  };
  CsJsonElement.prototype.GetBoolean = function () {
    if (typeof this._v !== 'boolean') throw new Error('InvalidOperationException: The requested operation requires an element of type True or False.');
    return this._v;
  };
  CsJsonElement.prototype.GetRawText = function () {
    return this._v === undefined ? 'undefined' : JSON.stringify(this._v);
  };
  CsJsonElement.prototype.EnumerateArray = function () {
    if (!Array.isArray(this._v)) throw new Error('InvalidOperationException: The requested operation requires an element of type Array.');
    return new List(this._v.map(function (x) { return new CsJsonElement(x); }));
  };
  CsJsonElement.prototype.EnumerateObject = function () {
    if (this._v === null || this._v === undefined || typeof this._v !== 'object' || Array.isArray(this._v)) {
      throw new Error('InvalidOperationException: The requested operation requires an element of type Object.');
    }
    var v = this._v;
    return new List(Object.keys(v).map(function (k) {
      return { Name: k, Value: new CsJsonElement(v[k]) };
    }));
  };
  CsJsonElement.prototype.GetArrayLength = function () {
    if (!Array.isArray(this._v)) throw new Error('InvalidOperationException: The requested operation requires an element of type Array.');
    return this._v.length;
  };
  CsJsonElement.prototype.ToString = CsJsonElement.prototype.GetRawText;

  function CsJsonDocument(value) {
    this._v = value;
  }
  Object.defineProperty(CsJsonDocument.prototype, 'RootElement', {
    get: function () { return new CsJsonElement(this._v); },
    enumerable: false, configurable: true
  });
  CsJsonDocument.prototype.Dispose = function () { /* no-op */ };
  CsJsonDocument.prototype.ToString = function () { return JSON.stringify(this._v); };

  function normalizeJsonOptions(options) {
    if (!options) return { WriteIndented: false, PropertyNamingPolicy: null, PropertyNameCaseInsensitive: false };
    return {
      WriteIndented: !!options.WriteIndented,
      PropertyNamingPolicy: options.PropertyNamingPolicy === 'camel' || options.PropertyNamingPolicy === 'CamelCase' ? 'camel' : (options.PropertyNamingPolicy || null),
      PropertyNameCaseInsensitive: !!options.PropertyNameCaseInsensitive
    };
  }

  function jsonDateTimeString(dt) {
    var base = formatDateTime(dt, 'yyyy-MM-ddTHH:mm:ss');
    if (dt._t > 0) {
      var frac = padInt(dt._t, 7).replace(/0+$/, '');
      if (frac) base += '.' + frac;
    }
    return base;
  }

  function toJsonValue(v, options, stack) {
    if (v === null || v === undefined) return null;
    if (typeof v === 'string' || typeof v === 'number' || typeof v === 'boolean') return v;
    stack = stack || [];
    if (stack.indexOf(v) >= 0) return null;
    stack.push(v);
    var out;
    try {
      var camel = options && options.PropertyNamingPolicy === 'camel';
      if (v instanceof List) {
        out = v._a.map(function (x) { return toJsonValue(x, options, stack); });
      } else if (v instanceof HashSet) {
        out = Array.from(v._s).map(function (x) { return toJsonValue(x, options, stack); });
      } else if (v instanceof SortedSet) {
        out = v._a.map(function (x) { return toJsonValue(x, options, stack); });
      } else if (v instanceof SortedDictionary) {
        out = {};
        var sdKeys = sdSortedKeys(v);
        for (var sdi = 0; sdi < sdKeys.length; sdi++) out[String(sdKeys[sdi])] = toJsonValue(v._m.get(sdKeys[sdi]), options, stack);
      } else if (v instanceof Grouping) {
        out = v._a.map(function (x) { return toJsonValue(x, options, stack); });
      } else if (v instanceof CsJsonElement) {
        out = toJsonValue(v._v, options, stack);
      } else if (v instanceof Dictionary) {
        out = {};
        v._m.forEach(function (val, key) { out[String(key)] = toJsonValue(val, options, stack); });
      } else if (Array.isArray(v)) {
        out = v.map(function (x) { return toJsonValue(x, options, stack); });
      } else if (v instanceof CsDateTime) {
        out = jsonDateTimeString(v);
      } else if (v instanceof CsDateTimeOffset) {
        out = dtoIsoString(v);
      } else if (v instanceof CsDateOnly) {
        out = dateOnlyIso(v);
      } else if (v instanceof CsTimeOnly) {
        out = timeOnlyJsonString(v);
      } else if (v instanceof CsTimeSpan || v instanceof CsStringBuilder || v instanceof CsRegex) {
        out = v.ToString();
      } else if (v instanceof CsMatch) {
        out = v.Value;
      } else if (v instanceof Stopwatch) {
        out = { ElapsedMilliseconds: v.ElapsedMilliseconds, IsRunning: v.IsRunning };
      } else {
        var view = v.constructor && v.constructor.__view ? v.constructor.__view : null;
        out = {};
        if (view) {
          view.forEach(function (k) {
            var name = camel ? lowerFirst(k) : k;
            out[name] = toJsonValue(v[k], options, stack);
          });
        } else {
          Object.keys(v).forEach(function (k) {
            var val = v[k];
            if (typeof val === 'function') return;
            var name = camel ? lowerFirst(k) : k;
            out[name] = toJsonValue(val, options, stack);
          });
        }
      }
    } finally {
      stack.pop();
    }
    return out;
  }

  function jsonDefaultForDesc(desc) {
    if (desc === 'string' || desc === 'any' || desc === 'jsonElement') return null;
    if (desc === 'bool') return false;
    if (desc === 'int' || desc === 'number' || desc === 'enum') return 0;
    if (desc === 'guid') return GuidApi.Empty;
    if (desc === 'datetime') return CsDateTime.MinValue;
    if (desc === 'dto') return dtoDefault();
    if (desc === 'dateOnly') return dateOnlyDefault();
    if (desc === 'timeOnly') return timeOnlyDefault();
    if (desc && typeof desc === 'object' && desc.kind === 'enum') return 0;
    return null;
  }

  function findJsonTargetKey(meta, key, options) {
    if (Object.prototype.hasOwnProperty.call(meta, key)) return key;
    var propKeys = Object.keys(meta);
    var i;
    if (options && options.PropertyNamingPolicy === 'camel') {
      for (i = 0; i < propKeys.length; i++) if (lowerFirst(propKeys[i]) === key) return propKeys[i];
    }
    if (options && options.PropertyNameCaseInsensitive) {
      for (i = 0; i < propKeys.length; i++) if (propKeys[i].toLowerCase() === key.toLowerCase()) return propKeys[i];
    }
    for (i = 0; i < propKeys.length; i++) {
      if (propKeys[i].toLowerCase() === key.toLowerCase()) return propKeys[i];
    }
    for (i = 0; i < propKeys.length; i++) {
      if (lowerFirst(propKeys[i]) === key) return propKeys[i];
    }
    return null;
  }

  function convertJsonValue(v, desc, options) {
    if (v === null || v === undefined) return jsonDefaultForDesc(desc);
    if (desc === 'any') return v;
    if (desc === 'string') return typeof v === 'string' ? v : String(v);
    if (desc === 'int') {
      if (typeof v === 'number') return Math.trunc(v);
      var ni = Number(v);
      return isNaN(ni) ? 0 : Math.trunc(ni);
    }
    if (desc === 'number') {
      if (typeof v === 'number') return v;
      var nn = Number(v);
      if (isNaN(nn)) throw new Error('JsonException: Cannot convert value to number.');
      return nn;
    }
    if (desc === 'bool') {
      if (typeof v === 'boolean') return v;
      if (typeof v === 'string') return v.toLowerCase() === 'true';
      if (typeof v === 'number') return v !== 0;
      return !!v;
    }
    if (desc === 'guid') return GuidApi.Parse(String(v));
    if (desc === 'datetime') return CsDateTime.Parse(String(v));
    if (desc === 'dto') return CsDateTimeOffset.Parse(String(v));
    if (desc === 'dateOnly') return CsDateOnly.Parse(String(v));
    if (desc === 'timeOnly') return CsTimeOnly.Parse(String(v));
    if (desc === 'enum') {
      if (typeof v === 'number') return v;
      var ne = Number(v);
      return isNaN(ne) ? v : ne;
    }
    if (desc === 'jsonElement') return new CsJsonElement(v);
    if (typeof desc === 'function') {
      if (typeof v !== 'object' || Array.isArray(v)) {
        throw new Error('JsonException: Expected a JSON object for ' + (desc.name || 'type') + '.');
      }
      var obj = new desc();
      var meta = desc.__json || {};
      Object.keys(v).forEach(function (key) {
        var target = findJsonTargetKey(meta, key, options);
        if (target === null) return;
        obj[target] = convertJsonValue(v[key], meta[target], options);
      });
      return obj;
    }
    if (desc && typeof desc === 'object') {
      if (desc.kind === 'enum') {
        if (typeof v === 'number') return v;
        if (typeof v === 'string' && desc.type) {
          try { return enumParse(desc.type, v, false); } catch (_) { /* numeric fallback */ }
        }
        var en = Number(v);
        return isNaN(en) ? 0 : en;
      }
      if (desc.kind === 'list') {
        if (!Array.isArray(v)) throw new Error('JsonException: Expected a JSON array.');
        return new List(v.map(function (x) { return convertJsonValue(x, desc.elem, options); }));
      }
      if (desc.kind === 'array') {
        if (!Array.isArray(v)) throw new Error('JsonException: Expected a JSON array.');
        return v.map(function (x) { return convertJsonValue(x, desc.elem, options); });
      }
      if (desc.kind === 'hashset') {
        if (!Array.isArray(v)) throw new Error('JsonException: Expected a JSON array.');
        return new HashSet(v.map(function (x) { return convertJsonValue(x, desc.elem, options); }));
      }
      if (desc.kind === 'sortedset') {
        if (!Array.isArray(v)) throw new Error('JsonException: Expected a JSON array.');
        return new SortedSet(v.map(function (x) { return convertJsonValue(x, desc.elem, options); }));
      }
      if (desc.kind === 'dict') {
        if (typeof v !== 'object' || Array.isArray(v)) throw new Error('JsonException: Expected a JSON object.');
        var entries = Object.keys(v).map(function (k) { return [k, convertJsonValue(v[k], desc.val, options)]; });
        return new Dictionary(entries);
      }
      if (desc.kind === 'sorteddict') {
        if (typeof v !== 'object' || Array.isArray(v)) throw new Error('JsonException: Expected a JSON object.');
        var sdEntriesIn = Object.keys(v).map(function (k) { return [k, convertJsonValue(v[k], desc.val, options)]; });
        return new SortedDictionary(sdEntriesIn);
      }
    }
    return v;
  }

  var jsonApi = {
    options: function (o) { return normalizeJsonOptions(o); },
    serialize: function (value, options) {
      var opts = normalizeJsonOptions(options);
      var plain = toJsonValue(value, opts, []);
      return JSON.stringify(plain, null, opts.WriteIndented ? 2 : undefined);
    },
    deserialize: function (text, desc, options) {
      if (text === null || text === undefined) return jsonDefaultForDesc(desc);
      var opts = normalizeJsonOptions(options);
      var parsed;
      try { parsed = JSON.parse(String(text)); }
      catch (e) { throw new Error('JsonException: ' + (e && e.message ? e.message : String(e))); }
      return convertJsonValue(parsed, desc, opts);
    },
    parseDocument: function (text) {
      if (text === null || text === undefined) throw new TypeError('ArgumentNullException: json is null');
      var parsed;
      try { parsed = JSON.parse(String(text)); }
      catch (e) { throw new Error('JsonException: ' + (e && e.message ? e.message : String(e))); }
      return new CsJsonDocument(parsed);
    },
    tryGetProperty: function (element, name, setter, def) {
      if (!(element instanceof CsJsonElement)) throw new TypeError('JsonElement receiver is not a JsonElement.');
      var v = element._v;
      if (v !== null && v !== undefined && typeof v === 'object' && !Array.isArray(v) && Object.prototype.hasOwnProperty.call(v, name)) {
        if (setter) setter(new CsJsonElement(v[name]));
        return true;
      }
      if (setter) setter(def === undefined ? null : def);
      return false;
    }
  };

  // ---- DateTime M2: ParseExact / TryParseExact / SpecifyKind / ToUniversalTime / ToLocalTime

  CsDateTime.prototype.ToUniversalTime = function () { return this; };
  CsDateTime.prototype.ToLocalTime = function () { return this; };
  CsDateTime.SpecifyKind = function (value) { return value; };

  var DATE_STANDARD_FORMATS = {
    d: 'MM/dd/yyyy', D: 'dddd, MMMM d, yyyy', f: 'dddd, MMMM d, yyyy HH:mm', F: 'dddd, MMMM d, yyyy HH:mm:ss',
    g: 'MM/dd/yyyy HH:mm', G: 'MM/dd/yyyy HH:mm:ss', m: 'MMMM d', M: 'MMMM d', o: 'yyyy-MM-ddTHH:mm:ss.fffffff',
    O: 'yyyy-MM-ddTHH:mm:ss.fffffff', r: 'ddd, dd MMM yyyy HH:mm:ss "GMT"', R: 'ddd, dd MMM yyyy HH:mm:ss "GMT"',
    s: 'yyyy-MM-ddTHH:mm:ss', t: 'HH:mm', T: 'HH:mm:ss', u: 'yyyy-MM-dd HH:mm:ss"Z"', y: 'yyyy MMMM', Y: 'yyyy MMMM'
  };

  function parseExactParts(text, format, standardFormats) {
    if (typeof text !== 'string' || typeof format !== 'string') return null;
    var fmt = format;
    if (/^[a-zA-Z]$/.test(fmt)) fmt = (standardFormats && standardFormats[fmt]) || DATE_STANDARD_FORMATS[fmt] || fmt;
    var si = 0;
    var y = 1, mo = 1, d = 1, h = 0, mi = 0, sec = 0, fracTicks = 0;
    var h12 = null, pm = null, offsetMinutes = null;
    function readDigits(min, max) {
      var start = si;
      while (si < text.length && si - start < max && text.charAt(si) >= '0' && text.charAt(si) <= '9') si++;
      var count = si - start;
      if (count < min) return null;
      return parseInt(text.slice(start, si), 10);
    }
    function matchName(names) {
      for (var n = 0; n < names.length; n++) {
        var name = names[n];
        if (text.substr(si, name.length).toLowerCase() === name.toLowerCase()) { si += name.length; return n; }
      }
      return -1;
    }
    function fail() { throw new Error('parse-fail'); }
    try {
      var fi = 0;
      while (fi < fmt.length) {
        var ch = fmt.charAt(fi);
        if (ch === "'" || ch === '"') {
          var quote = ch; fi++;
          while (fi < fmt.length && fmt.charAt(fi) !== quote) {
            if (text.charAt(si) !== fmt.charAt(fi)) fail();
            si++; fi++;
          }
          fi++;
          continue;
        }
        if (ch === '\\') {
          fi++;
          if (fi < fmt.length) {
            if (text.charAt(si) !== fmt.charAt(fi)) fail();
            si++; fi++;
          }
          continue;
        }
        if (ch === '%') { fi++; continue; }
        var j = fi;
        while (j < fmt.length && fmt.charAt(j) === ch) j++;
        var n = j - fi; fi = j;
        var val;
        switch (ch) {
          case 'y':
            if (n === 1) { val = readDigits(1, 4); if (val === null) fail(); y = val; }
            else if (n === 2) { val = readDigits(2, 2); if (val === null) fail(); y = val < 30 ? 2000 + val : 1900 + val; }
            else { val = readDigits(n, n); if (val === null) fail(); y = val; }
            break;
          case 'M':
            if (n >= 4) { var mIdx = matchName(MONTH_NAMES); if (mIdx < 0) fail(); mo = mIdx + 1; }
            else if (n === 3) { mIdx = matchName(MONTH_ABBR); if (mIdx < 0) fail(); mo = mIdx + 1; }
            else if (n === 2) { val = readDigits(2, 2); if (val === null) fail(); mo = val; }
            else { val = readDigits(1, 2); if (val === null) fail(); mo = val; }
            break;
          case 'd':
            if (n >= 4) { if (matchName(DAY_NAMES) < 0) fail(); }
            else if (n === 3) { if (matchName(DAY_ABBR) < 0) fail(); }
            else if (n === 2) { val = readDigits(2, 2); if (val === null) fail(); d = val; }
            else { val = readDigits(1, 2); if (val === null) fail(); d = val; }
            break;
          case 'H':
            val = n >= 2 ? readDigits(2, 2) : readDigits(1, 2);
            if (val === null) fail();
            h = val;
            break;
          case 'h':
            val = n >= 2 ? readDigits(2, 2) : readDigits(1, 2);
            if (val === null) fail();
            h12 = val;
            break;
          case 'm':
            val = n >= 2 ? readDigits(2, 2) : readDigits(1, 2);
            if (val === null) fail();
            mi = val;
            break;
          case 's':
            val = n >= 2 ? readDigits(2, 2) : readDigits(1, 2);
            if (val === null) fail();
            sec = val;
            break;
          case 'f': {
            var frStart = si;
            val = readDigits(n, n);
            if (val === null) fail();
            fracTicks = parseInt((text.slice(frStart, si) + '0000000').slice(0, 7), 10);
            break;
          }
          case 'F': {
            var fstart = si;
            var fcount = 0;
            while (si < text.length && fcount < n && text.charAt(si) >= '0' && text.charAt(si) <= '9') { si++; fcount++; }
            if (fcount > 0) fracTicks = parseInt((text.slice(fstart, si) + '0000000').slice(0, 7), 10);
            break;
          }
          case 't': {
            var rest = text.substr(si).toLowerCase();
            if (rest.indexOf('am') === 0 || rest.indexOf('pm') === 0) {
              pm = rest.charAt(0) === 'p';
              si += n >= 2 ? 2 : 1;
              if (n >= 2 && rest.charAt(1) !== 'm') fail();
            } else if (rest.charAt(0) === 'a' || rest.charAt(0) === 'p') {
              pm = rest.charAt(0) === 'p';
              si += 1;
            } else fail();
            break;
          }
          case 'K':
            if (text.charAt(si) === 'Z' || text.charAt(si) === 'z') { offsetMinutes = 0; si++; }
            else if (text.charAt(si) === '+' || text.charAt(si) === '-') {
              var kSign = text.charAt(si) === '-' ? -1 : 1; si++;
              var koff = readDigits(2, 2); if (koff === null) fail();
              if (text.charAt(si) === ':') si++;
              var kmm = readDigits(2, 2); if (kmm === null) fail();
              offsetMinutes = kSign * (koff * 60 + kmm);
            }
            break;
          case 'z': {
            var zch = text.charAt(si);
            if (zch !== '+' && zch !== '-') fail();
            var zs = zch === '-' ? -1 : 1; si++;
            var zoh = n <= 2 ? readDigits(n === 1 ? 1 : 2, 2) : readDigits(2, 2);
            if (zoh === null) fail();
            var zom = 0;
            if (n >= 3 || text.charAt(si) === ':') {
              if (text.charAt(si) === ':') si++;
              zom = readDigits(2, 2); if (zom === null) fail();
            }
            if (zoh > 14 || zom > 59 || (zoh === 14 && zom !== 0)) fail();
            offsetMinutes = zs * (zoh * 60 + zom);
            break;
          }
          case 'g':
            if (text.substr(si, 4).toUpperCase() === 'A.D.') { si += 4; }
            break;
          default:
            if (text.charAt(si) !== ch) fail();
            si++;
            break;
        }
      }
      if (si !== text.length) return null;
      if (h12 !== null) {
        if (h12 < 1 || h12 > 12) return null;
        if (pm === true) h = h12 === 12 ? 12 : h12 + 12;
        else if (pm === false) h = h12 === 12 ? 0 : h12;
        else h = h12 === 12 ? 12 : h12;
      }
      var st = utcSTFromParts(y, mo, d, h, mi, sec, 0);
      return { y: y, mo: mo, d: d, h: h, mi: mi, sec: sec, fracTicks: fracTicks, offsetMinutes: offsetMinutes, clockS: st.s };
    } catch (e) {
      return null;
    }
  }

  function parseExactOne(text, format) {
    var parts = parseExactParts(text, format, null);
    if (parts === null) return null;
    return csDateTimeST(parts.clockS, parts.fracTicks, 0);
  }

  function parseExactDateTime(text, format) {
    if (Array.isArray(format)) {
      for (var i = 0; i < format.length; i++) {
        var one = parseExactOne(text, format[i]);
        if (one !== null) return one;
      }
      return null;
    }
    return parseExactOne(text, format);
  }

  CsDateTime.ParseExact = function (text, format) {
    var dt = parseExactDateTime(text, format);
    if (dt === null) throw new Error("FormatException: String '" + text + "' was not recognized as a valid DateTime with format '" + format + "'.");
    return dt;
  };
  CsDateTime.TryParseExact = function (text, format, setter, def) {
    var dt = parseExactDateTime(text, format);
    if (dt === null) {
      if (setter) setter(def === undefined ? CsDateTime.MinValue : def);
      return false;
    }
    if (setter) setter(dt);
    return true;
  };

  // ---------------------------------------------------------------- BCL M3: DateTimeOffset / DateOnly / TimeOnly / SortedSet / SortedDictionary

  function fracDigitsToTicks(digits) {
    if (!digits) return 0;
    var s = String(digits);
    if (s.length >= 7) s = s.slice(0, 7);
    else while (s.length < 7) s += '0';
    return parseInt(s, 10) || 0;
  }

  function calendarPartsFromSeconds(sec) {
    var d = new Date(Number(sec) * 1000);
    return {
      y: d.getUTCFullYear(), mo: d.getUTCMonth() + 1, d: d.getUTCDate(),
      h: d.getUTCHours(), mi: d.getUTCMinutes(), s: d.getUTCSeconds(), dow: d.getUTCDay()
    };
  }

  function localOffsetMinutesForWall(y, mo, d, h, mi, s) {
    var date = new Date(0);
    date.setFullYear(y, mo - 1, d);
    date.setHours(h || 0, mi || 0, s || 0, 0);
    return -date.getTimezoneOffset();
  }

  function localOffsetMinutesAtUtcMs(ms) {
    return -new Date(ms).getTimezoneOffset();
  }

  // ---- DateOnly (y/m/d value object, natural comparison)

  function dateOnlyMake(y, mo, d) {
    y = Number(y); mo = Number(mo); d = Number(d);
    if (!isFinite(y) || !isFinite(mo) || !isFinite(d) || Math.floor(y) !== y || Math.floor(mo) !== mo || Math.floor(d) !== d) {
      throw new Error('ArgumentOutOfRangeException: Year, Month and Day must be integers.');
    }
    utcSTFromParts(y, mo, d, 0, 0, 0, 0);
    var o = Object.create(CsDateOnly.prototype);
    o._y = y; o._m = mo; o._d = d;
    return o;
  }

  function CsDateOnly(y, mo, d) {
    if (arguments.length === 0) { this._y = 1; this._m = 1; this._d = 1; return; }
    if (arguments.length !== 3) throw new Error('ArgumentException: unsupported DateOnly constructor.');
    var o = dateOnlyMake(y, mo, d);
    this._y = o._y; this._m = o._m; this._d = o._d;
  }

  function dateOnlyBaseSeconds() { return utcSecFromParts(1, 1, 1, 0, 0, 0); }
  function dateOnlyClockSeconds(o) { return utcSecFromParts(o._y, o._m, o._d, 0, 0, 0); }
  function dateOnlyDayNumber(o) { return Math.round((dateOnlyClockSeconds(o) - dateOnlyBaseSeconds()) / 86400); }

  function dateOnlyFromDayNumber(n) {
    n = Number(n);
    if (!isFinite(n) || Math.floor(n) !== n || n < 0 || n > 3652058) throw new Error('ArgumentOutOfRangeException: Day number out of range.');
    var sec = dateOnlyBaseSeconds() + n * 86400;
    var p = calendarPartsFromSeconds(sec);
    return dateOnlyMake(p.y, p.mo, p.d);
  }

  function dateOnlyFromDateTime(dt) {
    if (!(dt instanceof CsDateTime)) throw new TypeError('ArgumentException: DateOnly.FromDateTime expects a DateTime.');
    var p = dtParts(dt);
    return dateOnlyMake(p.y, p.mo, p.day);
  }

  function dateOnlyGetter(name, fn) {
    Object.defineProperty(CsDateOnly.prototype, name, { get: fn, enumerable: false, configurable: true });
  }
  dateOnlyGetter('Year', function () { return this._y; });
  dateOnlyGetter('Month', function () { return this._m; });
  dateOnlyGetter('Day', function () { return this._d; });
  dateOnlyGetter('DayNumber', function () { return dateOnlyDayNumber(this); });
  dateOnlyGetter('DayOfWeek', function () { return calendarPartsFromSeconds(dateOnlyClockSeconds(this)).dow; });
  dateOnlyGetter('DayOfYear', function () {
    var start = utcSecFromParts(this._y, 1, 1, 0, 0, 0);
    return Math.floor((dateOnlyClockSeconds(this) - start) / 86400) + 1;
  });

  CsDateOnly.prototype.AddDays = function (v) {
    v = Number(v);
    if (!isFinite(v)) throw new Error('ArgumentException: AddDays value is not finite.');
    return dateOnlyFromDayNumber(dateOnlyDayNumber(this) + Math.trunc(v));
  };
  CsDateOnly.prototype.AddMonths = function (months) {
    months = Number(months);
    if (!isFinite(months)) throw new Error('ArgumentException: AddMonths value is not finite.');
    months = Math.trunc(months);
    var total = this._y * 12 + (this._m - 1) + months;
    var y = Math.floor(total / 12);
    var m = total - y * 12 + 1;
    if (y < 1 || y > 9999) throw new Error('ArgumentOutOfRangeException: The added months are out of range.');
    var day = Math.min(this._d, daysInMonth(y, m));
    return dateOnlyMake(y, m, day);
  };
  CsDateOnly.prototype.AddYears = function (years) {
    years = Number(years);
    if (!isFinite(years)) throw new Error('ArgumentException: AddYears value is not finite.');
    return this.AddMonths(Math.trunc(years) * 12);
  };
  CsDateOnly.prototype.ToDateTime = function (time, kind) {
    if (!(time instanceof CsTimeOnly)) throw new TypeError('ArgumentException: DateOnly.ToDateTime expects a TimeOnly.');
    var secOfDay = Math.floor(time._ticks / TICKS_PER_SECOND);
    var rem = time._ticks - secOfDay * TICKS_PER_SECOND;
    var st = utcSTFromParts(this._y, this._m, this._d, 0, 0, 0, 0);
    return csDateTimeST(st.s + secOfDay, rem, kind === undefined ? 0 : Number(kind));
  };
  CsDateOnly.prototype.Equals = function (other) {
    return other instanceof CsDateOnly && other._y === this._y && other._m === this._m && other._d === this._d;
  };
  CsDateOnly.prototype.CompareTo = function (other) {
    if (!(other instanceof CsDateOnly)) return 1;
    if (this._y !== other._y) return this._y < other._y ? -1 : 1;
    if (this._m !== other._m) return this._m < other._m ? -1 : 1;
    return this._d < other._d ? -1 : (this._d > other._d ? 1 : 0);
  };
  function dateOnlyIso(o) {
    return padInt(o._y, 4) + '-' + padInt(o._m, 2) + '-' + padInt(o._d, 2);
  }
  function formatDateOnlyValue(o, format) {
    if (format === undefined || format === null || format === '') return formatDateOnlyValue(o, 'yyyy-MM-dd');
    var fmt = format;
    if (/^[a-zA-Z]$/.test(fmt)) {
      switch (fmt) {
        case 'd': fmt = 'MM/dd/yyyy'; break;
        case 'D': fmt = 'dddd, MMMM d, yyyy'; break;
        case 'o': case 'O': fmt = 'yyyy-MM-dd'; break;
        case 'm': case 'M': fmt = 'MMMM d'; break;
        case 'y': case 'Y': fmt = 'yyyy MMMM'; break;
        default: break;
      }
    }
    var dt = csDateTimeST(dateOnlyClockSeconds(o), 0, 0);
    return formatDateCustom(dt, fmt);
  }
  CsDateOnly.prototype.ToString = function (format) { return formatDateOnlyValue(this, format); };
  CsDateOnly.prototype.toString = CsDateOnly.prototype.ToString;
  CsDateOnly.prototype.valueOf = function () { return dateOnlyDayNumber(this); };

  function parseDateOnlyValue(text) {
    if (typeof text !== 'string') return null;
    var s = text.trim();
    if (!s) return null;
    var m = /^(\d{4})[-\/](\d{1,2})[-\/](\d{1,2})$/.exec(s);
    if (m) {
      try { return dateOnlyMake(+m[1], +m[2], +m[3]); } catch (_) { return null; }
    }
    var dt = parseDateTimeValue(s);
    if (!dt) return null;
    try { return dateOnlyFromDateTime(dt); } catch (_) { return null; }
  }
  function dateOnlyDefault() { return dateOnlyMake(1, 1, 1); }
  Object.defineProperty(CsDateOnly, 'MinValue', { get: function () { return dateOnlyMake(1, 1, 1); }, enumerable: false });
  Object.defineProperty(CsDateOnly, 'MaxValue', { get: function () { return dateOnlyMake(9999, 12, 31); }, enumerable: false });
  Object.defineProperty(CsDateOnly, 'Today', { get: function () {
    var now = new Date();
    return dateOnlyMake(now.getFullYear(), now.getMonth() + 1, now.getDate());
  }, enumerable: false });
  CsDateOnly.FromDateTime = function (dt) { return dateOnlyFromDateTime(dt); };
  CsDateOnly.FromDayNumber = function (n) { return dateOnlyFromDayNumber(n); };
  CsDateOnly.Parse = function (text) {
    var d = parseDateOnlyValue(text);
    if (d === null) throw new Error("FormatException: String '" + text + "' was not recognized as a valid DateOnly.");
    return d;
  };
  CsDateOnly.TryParse = function (text, setter, def) {
    var d = parseDateOnlyValue(text);
    if (d === null) { if (setter) setter(def === undefined ? dateOnlyDefault() : def); return false; }
    if (setter) setter(d);
    return true;
  };
  function parseDateOnlyExactValue(text, format) {
    if (Array.isArray(format)) {
      for (var i = 0; i < format.length; i++) {
        var one = parseDateOnlyExactValue(text, format[i]);
        if (one !== null) return one;
      }
      return null;
    }
    var dt = parseExactDateTime(text, format);
    if (dt === null) return null;
    try { return dateOnlyFromDateTime(dt); } catch (_) { return null; }
  }
  CsDateOnly.ParseExact = function (text, format) {
    var d = parseDateOnlyExactValue(text, format);
    if (d === null) throw new Error("FormatException: String '" + text + "' was not recognized as a valid DateOnly with format '" + format + "'.");
    return d;
  };
  CsDateOnly.TryParseExact = function (text, format, setter, def) {
    var d = parseDateOnlyExactValue(text, format);
    if (d === null) { if (setter) setter(def === undefined ? dateOnlyDefault() : def); return false; }
    if (setter) setter(d);
    return true;
  };
  CsDateOnly.Compare = function (a, b) { return a.CompareTo(b); };

  // ---- TimeOnly (ticks since midnight 0..863999999999, arithmetic wraps 24h)

  function timeOnlyFromTicks(ticks) {
    ticks = Number(ticks);
    if (!isFinite(ticks) || Math.floor(ticks) !== ticks) throw new Error('ArgumentOutOfRangeException: Ticks must be an integer.');
    if (ticks < 0 || ticks >= TICKS_PER_DAY) throw new Error('ArgumentOutOfRangeException: Ticks must be between 0 and 863999999999.');
    var o = Object.create(CsTimeOnly.prototype);
    o._ticks = ticks;
    return o;
  }

  function CsTimeOnly(a, b, c, d) {
    var n = arguments.length;
    if (n === 0) { this._ticks = 0; return; }
    if (n === 1) { var built = timeOnlyFromTicks(a); this._ticks = built._ticks; return; }
    if (n < 2 || n > 4) throw new Error('ArgumentException: unsupported TimeOnly constructor.');
    var h = Number(a), mi = Number(b), sec = n >= 3 ? Number(c) : 0, ms = n >= 4 ? Number(d) : 0;
    if (Math.floor(h) !== h || Math.floor(mi) !== mi || Math.floor(sec) !== sec || Math.floor(ms) !== ms) throw new Error('ArgumentOutOfRangeException: TimeOnly components must be integers.');
    if (h < 0 || h > 23 || mi < 0 || mi > 59 || sec < 0 || sec > 59 || ms < 0 || ms > 999) throw new Error('ArgumentOutOfRangeException: TimeOnly component out of range.');
    this._ticks = ((h * 60 + mi) * 60 + sec) * TICKS_PER_SECOND + ms * TICKS_PER_MS;
  }

  function timeOnlyGetter(name, fn) {
    Object.defineProperty(CsTimeOnly.prototype, name, { get: fn, enumerable: false, configurable: true });
  }
  timeOnlyGetter('Hour', function () { return Math.floor(this._ticks / (3600 * TICKS_PER_SECOND)); });
  timeOnlyGetter('Minute', function () { return Math.floor(this._ticks / (60 * TICKS_PER_SECOND)) % 60; });
  timeOnlyGetter('Second', function () { return Math.floor(this._ticks / TICKS_PER_SECOND) % 60; });
  timeOnlyGetter('Millisecond', function () { return Math.floor(this._ticks / TICKS_PER_MS) % 1000; });
  timeOnlyGetter('Ticks', function () { return this._ticks; });

  function timeOnlyAddTicks(o, delta) {
    delta = Math.round(Number(delta));
    if (!isFinite(delta)) throw new Error('ArgumentException: TimeOnly.Add value is not finite.');
    var t = (o._ticks + delta) % TICKS_PER_DAY;
    if (t < 0) t += TICKS_PER_DAY;
    return timeOnlyFromTicks(t);
  }
  CsTimeOnly.prototype.Add = function (span) {
    if (!(span instanceof CsTimeSpan)) throw new TypeError('ArgumentException: TimeOnly.Add expects a TimeSpan.');
    return timeOnlyAddTicks(this, span._ticks);
  };
  CsTimeOnly.prototype.AddHours = function (v) { return timeOnlyAddTicks(this, Number(v) * 3600 * TICKS_PER_SECOND); };
  CsTimeOnly.prototype.AddMinutes = function (v) { return timeOnlyAddTicks(this, Number(v) * 60 * TICKS_PER_SECOND); };
  CsTimeOnly.prototype.AddSeconds = function (v) { return timeOnlyAddTicks(this, Number(v) * TICKS_PER_SECOND); };
  CsTimeOnly.prototype.ToTimeSpan = function () { return tsFromTicks(this._ticks); };
  CsTimeOnly.prototype.Equals = function (other) { return other instanceof CsTimeOnly && other._ticks === this._ticks; };
  CsTimeOnly.prototype.CompareTo = function (other) {
    if (!(other instanceof CsTimeOnly)) return 1;
    return this._ticks < other._ticks ? -1 : (this._ticks > other._ticks ? 1 : 0);
  };

  function formatTimeCustom(ticks, fmt) {
    var totalSec = Math.floor(ticks / TICKS_PER_SECOND);
    var frac = ticks - totalSec * TICKS_PER_SECOND;
    var h = Math.floor(totalSec / 3600), mi = Math.floor(totalSec / 60) % 60, sec = totalSec % 60;
    var fracStr = padInt(frac, 7);
    var out = '';
    var i = 0;
    while (i < fmt.length) {
      var ch = fmt.charAt(i);
      if (ch === "'" || ch === '"') {
        var quote = ch; i++;
        while (i < fmt.length && fmt.charAt(i) !== quote) { out += fmt.charAt(i); i++; }
        i++;
        continue;
      }
      if (ch === '\\') { i++; if (i < fmt.length) out += fmt.charAt(i++); continue; }
      if (ch === '%') { i++; continue; }
      var j = i;
      while (j < fmt.length && fmt.charAt(j) === ch) j++;
      var n = j - i;
      switch (ch) {
        case 'H': out += n >= 2 ? padInt(h, 2) : String(h); break;
        case 'h': { var h12 = h % 12; if (h12 === 0) h12 = 12; out += n >= 2 ? padInt(h12, 2) : String(h12); break; }
        case 'm': out += n >= 2 ? padInt(mi, 2) : String(mi); break;
        case 's': out += n >= 2 ? padInt(sec, 2) : String(sec); break;
        case 'f': out += fracStr.substring(0, Math.min(n, 7)); break;
        case 'F': out += fracStr.substring(0, Math.min(n, 7)).replace(/0+$/, ''); break;
        case 't': { var ampm = h < 12 ? 'AM' : 'PM'; out += n >= 2 ? ampm : ampm.charAt(0); break; }
        default: { for (var k = 0; k < n; k++) out += ch; break; }
      }
      i = j;
    }
    return out;
  }
  function formatTimeOnlyValue(o, format) {
    if (format === undefined || format === null || format === '') return formatTimeOnlyValue(o, 'HH:mm');
    var fmt = format;
    if (/^[a-zA-Z]$/.test(fmt)) {
      if (fmt === 't') fmt = 'HH:mm';
      else if (fmt === 'T') fmt = 'HH:mm:ss';
      else if (fmt === 'o' || fmt === 'O') fmt = 'HH:mm:ss.fffffff';
      else fmt = 'HH:mm';
    }
    return formatTimeCustom(o._ticks, fmt);
  }
  function timeOnlyJsonString(o) {
    var totalSec = Math.floor(o._ticks / TICKS_PER_SECOND);
    var frac = o._ticks - totalSec * TICKS_PER_SECOND;
    var h = Math.floor(totalSec / 3600), mi = Math.floor(totalSec / 60) % 60, sec = totalSec % 60;
    var out = padInt(h, 2) + ':' + padInt(mi, 2) + ':' + padInt(sec, 2);
    if (frac > 0) {
      var f = padInt(frac, 7).replace(/0+$/, '');
      if (f) out += '.' + f;
    }
    return out;
  }
  CsTimeOnly.prototype.ToString = function (format) { return formatTimeOnlyValue(this, format); };
  CsTimeOnly.prototype.toString = CsTimeOnly.prototype.ToString;
  CsTimeOnly.prototype.valueOf = function () { return this._ticks; };

  function timeOnlyFromDateTime(dt) {
    if (!(dt instanceof CsDateTime)) throw new TypeError('ArgumentException: TimeOnly.FromDateTime expects a DateTime.');
    var secOfDay = ((dt._s % 86400) + 86400) % 86400;
    return timeOnlyFromTicks(secOfDay * TICKS_PER_SECOND + dt._t);
  }
  function parseTimeOnlyValue(text) {
    if (typeof text !== 'string') return null;
    var s = text.trim();
    var m = /^(\d{1,2}):(\d{2})(?::(\d{2})(?:\.(\d{1,7}))?)?$/.exec(s);
    if (!m) return null;
    var h = parseInt(m[1], 10), mi = parseInt(m[2], 10), sec = m[3] ? parseInt(m[3], 10) : 0;
    if (h > 23 || mi > 59 || sec > 59) return null;
    return timeOnlyFromTicks(((h * 60 + mi) * 60 + sec) * TICKS_PER_SECOND + fracDigitsToTicks(m[4]));
  }
  function timeOnlyDefault() { return timeOnlyFromTicks(0); }
  Object.defineProperty(CsTimeOnly, 'MinValue', { get: function () { return timeOnlyFromTicks(0); }, enumerable: false });
  Object.defineProperty(CsTimeOnly, 'MaxValue', { get: function () { return timeOnlyFromTicks(TICKS_PER_DAY - 1); }, enumerable: false });
  CsTimeOnly.FromDateTime = function (dt) { return timeOnlyFromDateTime(dt); };
  CsTimeOnly.FromTimeSpan = function (span) {
    if (!(span instanceof CsTimeSpan)) throw new TypeError('ArgumentException: TimeOnly.FromTimeSpan expects a TimeSpan.');
    return timeOnlyFromTicks(span._ticks);
  };
  CsTimeOnly.Parse = function (text) {
    var t = parseTimeOnlyValue(text);
    if (t === null) throw new Error("FormatException: String '" + text + "' was not recognized as a valid TimeOnly.");
    return t;
  };
  CsTimeOnly.TryParse = function (text, setter, def) {
    var t = parseTimeOnlyValue(text);
    if (t === null) { if (setter) setter(def === undefined ? timeOnlyDefault() : def); return false; }
    if (setter) setter(t);
    return true;
  };
  CsTimeOnly.Compare = function (a, b) { return a.CompareTo(b); };

  // ---- DateTimeOffset (UTC instant + offset minutes; Ticks are local clock ticks)

  function tsToOffsetMinutes(span) {
    if (!(span instanceof CsTimeSpan)) throw new TypeError('ArgumentException: offset must be a TimeSpan.');
    var t = span._ticks;
    var ticksPerMinute = 60 * TICKS_PER_SECOND;
    if (t % ticksPerMinute !== 0) throw new Error('ArgumentException: Offset must be specified in whole minutes.');
    return dtoValidateOffsetMinutes(t / ticksPerMinute);
  }
  function dtoValidateOffsetMinutes(offsetMinutes) {
    offsetMinutes = Number(offsetMinutes);
    if (!isFinite(offsetMinutes) || Math.floor(offsetMinutes) !== offsetMinutes) throw new Error('ArgumentException: Offset must be specified in whole minutes.');
    if (offsetMinutes < -840 || offsetMinutes > 840) throw new Error('ArgumentOutOfRangeException: Offset must be within plus or minus 14 hours.');
    return offsetMinutes;
  }
  function dtoMake(utcS, utcT, offsetMinutes) {
    offsetMinutes = dtoValidateOffsetMinutes(offsetMinutes);
    utcS = Number(utcS);
    utcT = Math.round(Number(utcT));
    if (!isFinite(utcS) || !isFinite(utcT) || Math.floor(utcS) !== utcS) throw new Error('ArgumentOutOfRangeException: invalid DateTimeOffset value.');
    while (utcT < 0) { utcT += TICKS_PER_SECOND; utcS -= 1; }
    while (utcT >= TICKS_PER_SECOND) { utcT -= TICKS_PER_SECOND; utcS += 1; }
    var minS = -EPOCH_OFFSET_SECONDS, maxS = 253402300799;
    if (utcS < minS || utcS > maxS || (utcS === maxS && utcT > 9999999)) {
      throw new Error('ArgumentOutOfRangeException: The UTC time represented is out of range of DateTimeOffset.');
    }
    var o = Object.create(CsDateTimeOffset.prototype);
    o._utcS = utcS; o._utcT = utcT; o._o = offsetMinutes;
    return o;
  }
  function dtoFromWallParts(y, mo, d, h, mi, sec, fracTicks, offsetMinutes) {
    var st = utcSTFromParts(y, mo, d, h || 0, mi || 0, sec || 0, 0);
    return dtoMake(st.s - offsetMinutes * 60, fracTicks || 0, offsetMinutes);
  }
  function dtoFromDateTimeOffset(dt, span) {
    if (!(dt instanceof CsDateTime)) throw new TypeError('ArgumentException: DateTimeOffset constructor expects a DateTime.');
    var off = tsToOffsetMinutes(span);
    return dtoMake(dt._s - off * 60, dt._t, off);
  }
  function dtoFromDateTimeDefault(dt) {
    if (!(dt instanceof CsDateTime)) throw new TypeError('ArgumentException: DateTimeOffset constructor expects a DateTime.');
    if (dt._kind === 1) return dtoMake(dt._s, dt._t, 0);
    var off = localOffsetMinutesForWallPartsFromClock(dt._s, dt._t);
    return dtoMake(dt._s - off * 60, dt._t, off);
  }
  function localOffsetMinutesForWallPartsFromClock(clockS, clockT) {
    var date = new Date(clockS * 1000);
    return -date.getTimezoneOffset();
  }
  function dtoFromEpochMs(ms, offsetMinutes) {
    var sec = Math.floor(ms / 1000);
    var remMs = ms - sec * 1000;
    return dtoMake(sec, Math.round(remMs * TICKS_PER_MS), offsetMinutes);
  }

  function CsDateTimeOffset(a, b, c, d, e, f, g, h) {
    var n = arguments.length;
    if (n === 0) { this._utcS = -EPOCH_OFFSET_SECONDS; this._utcT = 0; this._o = 0; return; }
    var built;
    if (n === 1) {
      built = dtoFromDateTimeDefault(a);
    } else if (n === 2) {
      if (a instanceof CsDateTime) built = dtoFromDateTimeOffset(a, b);
      else if (typeof a === 'number' && b instanceof CsTimeSpan) {
        var off = tsToOffsetMinutes(b);
        var wholeSec = Math.floor(a / TICKS_PER_SECOND);
        var frac = Math.round(a - wholeSec * TICKS_PER_SECOND);
        built = dtoMake(wholeSec - EPOCH_OFFSET_SECONDS - off * 60, frac, off);
      } else throw new Error('ArgumentException: unsupported DateTimeOffset constructor.');
    } else if (n === 7) {
      var off7 = tsToOffsetMinutes(g);
      built = dtoFromWallParts(a, b, c, d, e, f, 0, off7);
    } else if (n === 8) {
      var off8 = tsToOffsetMinutes(h);
      var st8 = utcSTFromParts(a, b, c, d, e, f, g);
      built = dtoMake(st8.s - off8 * 60, st8.t, off8);
    } else {
      throw new Error('ArgumentException: unsupported DateTimeOffset constructor.');
    }
    this._utcS = built._utcS; this._utcT = built._utcT; this._o = built._o;
  }

  function dtoLocalParts(dto) {
    return calendarPartsFromSeconds(dto._utcS + dto._o * 60);
  }
  function dtoLocalDateTime(dto) {
    var p = dtoLocalParts(dto);
    var st = utcSTFromParts(p.y, p.mo, p.d, p.h, p.mi, p.s, 0);
    return csDateTimeST(st.s, dto._utcT, 0);
  }
  function dtoUtcDateTime(dto) { return csDateTimeST(dto._utcS, dto._utcT, 1); }
  function dtoGetter(name, fn) {
    Object.defineProperty(CsDateTimeOffset.prototype, name, { get: fn, enumerable: false, configurable: true });
  }
  dtoGetter('Year', function () { return dtoLocalParts(this).y; });
  dtoGetter('Month', function () { return dtoLocalParts(this).mo; });
  dtoGetter('Day', function () { return dtoLocalParts(this).d; });
  dtoGetter('Hour', function () { return dtoLocalParts(this).h; });
  dtoGetter('Minute', function () { return dtoLocalParts(this).mi; });
  dtoGetter('Second', function () { return dtoLocalParts(this).s; });
  dtoGetter('Millisecond', function () { return Math.floor(this._utcT / TICKS_PER_MS); });
  dtoGetter('DayOfWeek', function () { return dtoLocalParts(this).dow; });
  dtoGetter('DayOfYear', function () {
    var p = dtoLocalParts(this);
    var start = utcSecFromParts(p.y, 1, 1, 0, 0, 0);
    return Math.floor(((this._utcS + this._o * 60) - start) / 86400) + 1;
  });
  dtoGetter('Date', function () {
    var p = dtoLocalParts(this);
    var st = utcSTFromParts(p.y, p.mo, p.d, 0, 0, 0, 0);
    return csDateTimeST(st.s, 0, 0);
  });
  dtoGetter('TimeOfDay', function () {
    var p = dtoLocalParts(this);
    return tsFromTicks(((p.h * 3600 + p.mi * 60 + p.s) * TICKS_PER_SECOND) + this._utcT);
  });
  dtoGetter('Ticks', function () {
    return ((this._utcS + this._o * 60 + EPOCH_OFFSET_SECONDS) * TICKS_PER_SECOND) + this._utcT;
  });
  dtoGetter('UtcTicks', function () {
    return ((this._utcS + EPOCH_OFFSET_SECONDS) * TICKS_PER_SECOND) + this._utcT;
  });
  dtoGetter('Offset', function () { return tsFromTicks(this._o * 60 * TICKS_PER_SECOND); });
  dtoGetter('DateTime', function () { return dtoLocalDateTime(this); });
  dtoGetter('UtcDateTime', function () { return dtoUtcDateTime(this); });
  dtoGetter('LocalDateTime', function () {
    var utcMs = this._utcS * 1000 + Math.floor(this._utcT / TICKS_PER_MS);
    var localOff = localOffsetMinutesAtUtcMs(utcMs);
    var p = calendarPartsFromSeconds(this._utcS + localOff * 60);
    var st = utcSTFromParts(p.y, p.mo, p.d, p.h, p.mi, p.s, 0);
    return csDateTimeST(st.s, this._utcT, 2);
  });

  function dtoAddTicks(dto, deltaTicks) {
    deltaTicks = Math.round(Number(deltaTicks));
    if (!isFinite(deltaTicks)) throw new Error('ArgumentException: invalid TimeSpan delta.');
    var secPart = Math.floor(deltaTicks / TICKS_PER_SECOND);
    var rem = deltaTicks - secPart * TICKS_PER_SECOND;
    return dtoMake(dto._utcS + secPart, dto._utcT + rem, dto._o);
  }
  CsDateTimeOffset.prototype.AddDays = function (v) { return dtoAddTicks(this, Number(v) * TICKS_PER_DAY); };
  CsDateTimeOffset.prototype.AddHours = function (v) { return dtoAddTicks(this, Number(v) * 3600 * TICKS_PER_SECOND); };
  CsDateTimeOffset.prototype.AddMinutes = function (v) { return dtoAddTicks(this, Number(v) * 60 * TICKS_PER_SECOND); };
  CsDateTimeOffset.prototype.AddSeconds = function (v) { return dtoAddTicks(this, Number(v) * TICKS_PER_SECOND); };
  CsDateTimeOffset.prototype.AddMilliseconds = function (v) { return dtoAddTicks(this, Number(v) * TICKS_PER_MS); };
  CsDateTimeOffset.prototype.AddTicks = function (v) { return dtoAddTicks(this, v); };
  CsDateTimeOffset.prototype.AddMonths = function (months) {
    months = Number(months);
    if (!isFinite(months)) throw new Error('ArgumentException: AddMonths value is not finite.');
    months = Math.trunc(months);
    var p = dtoLocalParts(this);
    var total = p.y * 12 + (p.mo - 1) + months;
    var y = Math.floor(total / 12);
    var m = total - y * 12 + 1;
    if (y < 1 || y > 9999) throw new Error('ArgumentOutOfRangeException: The added months are out of range.');
    var day = Math.min(p.d, daysInMonth(y, m));
    var st = utcSTFromParts(y, m, day, p.h, p.mi, p.s, 0);
    return dtoMake(st.s - this._o * 60, this._utcT, this._o);
  };
  CsDateTimeOffset.prototype.AddYears = function (years) {
    years = Number(years);
    if (!isFinite(years)) throw new Error('ArgumentException: AddYears value is not finite.');
    return this.AddMonths(Math.trunc(years) * 12);
  };
  CsDateTimeOffset.prototype.Add = function (span) {
    if (!(span instanceof CsTimeSpan)) throw new TypeError('ArgumentException: DateTimeOffset.Add expects a TimeSpan.');
    return dtoAddTicks(this, span._ticks);
  };
  CsDateTimeOffset.prototype.Subtract = function (value) {
    if (value instanceof CsTimeSpan) return dtoAddTicks(this, -value._ticks);
    if (value instanceof CsDateTimeOffset) {
      return tsFromTicks((this._utcS - value._utcS) * TICKS_PER_SECOND + (this._utcT - value._utcT));
    }
    throw new TypeError('ArgumentException: DateTimeOffset.Subtract expects a TimeSpan or DateTimeOffset.');
  };
  CsDateTimeOffset.prototype.ToOffset = function (span) {
    var off = tsToOffsetMinutes(span);
    return dtoMake(this._utcS, this._utcT, off);
  };
  CsDateTimeOffset.prototype.ToUniversalTime = function () { return dtoMake(this._utcS, this._utcT, 0); };
  CsDateTimeOffset.prototype.ToLocalTime = function () {
    var utcMs = this._utcS * 1000;
    var off = localOffsetMinutesAtUtcMs(utcMs);
    return dtoMake(this._utcS, this._utcT, off);
  };
  CsDateTimeOffset.prototype.ToUnixTimeSeconds = function () { return this._utcS; };
  CsDateTimeOffset.prototype.ToUnixTimeMilliseconds = function () { return this._utcS * 1000 + Math.floor(this._utcT / TICKS_PER_MS); };
  CsDateTimeOffset.prototype.Equals = function (other) {
    return other instanceof CsDateTimeOffset && other._utcS === this._utcS && other._utcT === this._utcT;
  };
  CsDateTimeOffset.prototype.CompareTo = function (other) {
    if (!(other instanceof CsDateTimeOffset)) return 1;
    if (this._utcS !== other._utcS) return this._utcS < other._utcS ? -1 : 1;
    return this._utcT < other._utcT ? -1 : (this._utcT > other._utcT ? 1 : 0);
  };

  var DTO_FORMAT_MAP = {
    d: 'MM/dd/yyyy', D: 'dddd, MMMM d, yyyy', f: 'dddd, MMMM d, yyyy HH:mm', F: 'dddd, MMMM d, yyyy HH:mm:ss',
    g: 'MM/dd/yyyy HH:mm', G: 'MM/dd/yyyy HH:mm:ss', m: 'MMMM d', M: 'MMMM d',
    o: 'yyyy-MM-ddTHH:mm:ss.fffffffzzz', O: 'yyyy-MM-ddTHH:mm:ss.fffffffzzz',
    s: 'yyyy-MM-ddTHH:mm:ss', t: 'HH:mm', T: 'HH:mm:ss', y: 'yyyy MMMM', Y: 'yyyy MMMM'
  };
  var DTO_STANDARD_FORMATS = {
    d: 'MM/dd/yyyy', D: 'dddd, MMMM d, yyyy', f: 'dddd, MMMM d, yyyy HH:mm', F: 'dddd, MMMM d, yyyy HH:mm:ss',
    g: 'MM/dd/yyyy HH:mm', G: 'MM/dd/yyyy HH:mm:ss', m: 'MMMM d', M: 'MMMM d',
    o: 'yyyy-MM-ddTHH:mm:ss.fffffffzzz', O: 'yyyy-MM-ddTHH:mm:ss.fffffffzzz',
    s: 'yyyy-MM-ddTHH:mm:ss', u: 'yyyy-MM-dd HH:mm:ss"Z"', t: 'HH:mm', T: 'HH:mm:ss',
    y: 'yyyy MMMM', Y: 'yyyy MMMM', r: 'ddd, dd MMM yyyy HH:mm:ss "GMT"', R: 'ddd, dd MMM yyyy HH:mm:ss "GMT"'
  };
  function formatDateTimeOffset(dto, format) {
    if (format === undefined || format === null || format === '') return formatDateTimeOffset(dto, 'MM/dd/yyyy HH:mm:ss zzz');
    if (/^[a-zA-Z]$/.test(format)) {
      if (format === 'u') return formatDateCustom(dtoLocalDateTime(dto.ToUniversalTime()), 'yyyy-MM-dd HH:mm:ss"Z"');
      if (format === 'r' || format === 'R') return formatDateCustom(dtoLocalDateTime(dto.ToUniversalTime()), 'ddd, dd MMM yyyy HH:mm:ss "GMT"');
      format = DTO_FORMAT_MAP[format] || format;
    }
    return formatDateCustom(dtoLocalDateTime(dto), format, dto._o);
  }
  function dtoIsoString(dto) {
    var base = formatDateCustom(dtoLocalDateTime(dto), 'yyyy-MM-ddTHH:mm:ss');
    if (dto._utcT > 0) {
      var frac = padInt(dto._utcT, 7).replace(/0+$/, '');
      if (frac) base += '.' + frac;
    }
    return base + formatOffsetMinutes(dto._o, 3);
  }
  CsDateTimeOffset.prototype.ToString = function (format) { return formatDateTimeOffset(this, format); };
  CsDateTimeOffset.prototype.toString = CsDateTimeOffset.prototype.ToString;
  CsDateTimeOffset.prototype.valueOf = function () { return this._utcS * 1000 + this._utcT / TICKS_PER_MS; };

  function parseDateTimeOffsetValue(text) {
    if (typeof text !== 'string') return null;
    var s = text.trim();
    if (!s) return null;
    var m = /^(\d{4})[-\/](\d{1,2})[-\/](\d{1,2})(?:[ T](\d{1,2}):(\d{2})(?::(\d{2})(?:\.(\d{1,7}))?)?)?\s*(Z|z|[+-]\d{2}:?\d{2})?$/.exec(s);
    if (!m) return null;
    var y = +m[1], mo = +m[2], d = +m[3];
    var h = +(m[4] || 0), mi = +(m[5] || 0), sec = +(m[6] || 0);
    var frac = fracDigitsToTicks(m[7]);
    var off;
    if (m[8] === undefined) {
      off = localOffsetMinutesForWall(y, mo, d, h, mi, sec);
    } else if (m[8] === 'Z' || m[8] === 'z') {
      off = 0;
    } else {
      var os = m[8];
      var sign = os.charAt(0) === '-' ? -1 : 1;
      var digits = os.slice(1).replace(':', '');
      var oh = parseInt(digits.slice(0, 2), 10), om = parseInt(digits.slice(2, 4), 10);
      if (oh > 14 || om > 59 || (oh === 14 && om !== 0)) return null;
      off = sign * (oh * 60 + om);
    }
    try {
      var st = utcSTFromParts(y, mo, d, h, mi, sec, 0);
      return dtoMake(st.s - off * 60, frac, off);
    } catch (_) { return null; }
  }
  function dtoDefault() { return dtoMake(-EPOCH_OFFSET_SECONDS, 0, 0); }
  Object.defineProperty(CsDateTimeOffset, 'MinValue', { get: function () { return dtoMake(-EPOCH_OFFSET_SECONDS, 0, 0); }, enumerable: false });
  Object.defineProperty(CsDateTimeOffset, 'MaxValue', { get: function () { return dtoMake(253402300799, 9999999, 0); }, enumerable: false });
  Object.defineProperty(CsDateTimeOffset, 'Now', { get: function () {
    var nowMs = Date.now();
    return dtoFromEpochMs(nowMs, localOffsetMinutesAtUtcMs(nowMs));
  }, enumerable: false });
  Object.defineProperty(CsDateTimeOffset, 'UtcNow', { get: function () { return dtoFromEpochMs(Date.now(), 0); }, enumerable: false });
  CsDateTimeOffset.Parse = function (text) {
    var d = parseDateTimeOffsetValue(text);
    if (d === null) throw new Error("FormatException: String '" + text + "' was not recognized as a valid DateTimeOffset.");
    return d;
  };
  CsDateTimeOffset.TryParse = function (text, setter, def) {
    var d = parseDateTimeOffsetValue(text);
    if (d === null) { if (setter) setter(def === undefined ? dtoDefault() : def); return false; }
    if (setter) setter(d);
    return true;
  };
  function parseDateTimeOffsetExactOne(text, format) {
    var parts = parseExactParts(text, format, DTO_STANDARD_FORMATS);
    if (parts === null) return null;
    var off = parts.offsetMinutes;
    if (off === null || off === undefined) {
      if (format === 'u' || format === 'U' || format === 'r' || format === 'R') off = 0;
      else off = localOffsetMinutesForWall(parts.y, parts.mo, parts.d, parts.h, parts.mi, parts.sec);
    }
    try {
      return dtoMake(parts.clockS - off * 60, parts.fracTicks, off);
    } catch (_) { return null; }
  }
  function parseDateTimeOffsetExactValue(text, format) {
    if (Array.isArray(format)) {
      for (var i = 0; i < format.length; i++) {
        var one = parseDateTimeOffsetExactOne(text, format[i]);
        if (one !== null) return one;
      }
      return null;
    }
    return parseDateTimeOffsetExactOne(text, format);
  }
  CsDateTimeOffset.ParseExact = function (text, format) {
    var d = parseDateTimeOffsetExactValue(text, format);
    if (d === null) throw new Error("FormatException: String '" + text + "' was not recognized as a valid DateTimeOffset with format '" + format + "'.");
    return d;
  };
  CsDateTimeOffset.TryParseExact = function (text, format, setter, def) {
    var d = parseDateTimeOffsetExactValue(text, format);
    if (d === null) { if (setter) setter(def === undefined ? dtoDefault() : def); return false; }
    if (setter) setter(d);
    return true;
  };
  CsDateTimeOffset.Compare = function (a, b) { return a.CompareTo(b); };
  CsDateTimeOffset.Equals = function (a, b) { return a.Equals(b); };
  CsDateTimeOffset.Diff = function (a, b) { return a.Subtract(b); };
  CsDateTimeOffset.AddSpan = function (a, span) { return a.Add(span); };
  CsDateTimeOffset.SubtractSpan = function (a, span) { return a.Subtract(span); };

  // ---- SortedSet<T> (natural ordering via csCompare, value equality)

  function ssLowerBound(arr, v, compareFn) {
    var lo = 0, hi = arr.length;
    while (lo < hi) {
      var mid = (lo + hi) >> 1;
      if (compareFn(arr[mid], v) < 0) lo = mid + 1;
      else hi = mid;
    }
    return lo;
  }
  function SortedSet(items, comparer) {
    this._a = [];
    this._cmp = comparer || null;
    if (items !== undefined && items !== null) {
      var a = toArray(items);
      for (var i = 0; i < a.length; i++) this.Add(a[i]);
    }
  }
  SortedSet.prototype._compare = function (a, b) { return this._cmp ? this._cmp.Compare(a, b) : csCompare(a, b); };
  Object.defineProperty(SortedSet.prototype, 'Count', { get: function () { return this._a.length; }, enumerable: false, configurable: true });
  Object.defineProperty(SortedSet.prototype, 'Min', { get: function () {
    if (!this._a.length) throw new Error('InvalidOperationException: Sequence contains no elements');
    return this._a[0];
  }, enumerable: false, configurable: true });
  Object.defineProperty(SortedSet.prototype, 'Max', { get: function () {
    if (!this._a.length) throw new Error('InvalidOperationException: Sequence contains no elements');
    return this._a[this._a.length - 1];
  }, enumerable: false, configurable: true });
  SortedSet.prototype._bound = function (arr, v) {
    var self = this;
    return ssLowerBound(arr, v, function (x, y) { return self._compare(x, y); });
  };
  SortedSet.prototype.Add = function (v) {
    var a = this._a, i = this._bound(a, v);
    if (i < a.length && this._compare(a[i], v) === 0) return false;
    a.splice(i, 0, v);
    return true;
  };
  SortedSet.prototype.Remove = function (v) {
    var a = this._a, i = this._bound(a, v);
    if (i < a.length && this._compare(a[i], v) === 0) { a.splice(i, 1); return true; }
    return false;
  };
  SortedSet.prototype.Contains = function (v) {
    var a = this._a, i = this._bound(a, v);
    return i < a.length && this._compare(a[i], v) === 0;
  };
  SortedSet.prototype.Clear = function () { this._a.length = 0; };
  SortedSet.prototype.GetViewBetween = function (lowerValue, upperValue) {
    if (this._compare(lowerValue, upperValue) > 0) throw new Error('ArgumentException: lowerValue is greater than upperValue.');
    var out = new SortedSet(undefined, this._cmp);
    for (var i = 0; i < this._a.length; i++) {
      var v = this._a[i];
      if (this._compare(v, lowerValue) >= 0 && this._compare(v, upperValue) <= 0) out.Add(v);
    }
    return out;
  };
  SortedSet.prototype.UnionWith = function (other) {
    var a = toArray(other);
    for (var i = 0; i < a.length; i++) this.Add(a[i]);
  };
  SortedSet.prototype.IntersectWith = function (other) {
    var keep = new SortedSet(other, this._cmp);
    var self = this;
    this._a = this._a.filter(function (v) { return keep.Contains(v); });
  };
  SortedSet.prototype.ExceptWith = function (other) {
    var drop = new SortedSet(other, this._cmp);
    this._a = this._a.filter(function (v) { return !drop.Contains(v); });
  };
  SortedSet.prototype.SymmetricExceptWith = function (other) {
    var a = toArray(other), result = new SortedSet(this._a, this._cmp);
    for (var i = 0; i < a.length; i++) {
      if (result.Contains(a[i])) result.Remove(a[i]);
      else result.Add(a[i]);
    }
    this._a = result._a;
  };
  SortedSet.prototype.IsSubsetOf = function (other) {
    var o = new SortedSet(other, this._cmp);
    if (this._a.length > o._a.length) return false;
    for (var i = 0; i < this._a.length; i++) if (!o.Contains(this._a[i])) return false;
    return true;
  };
  SortedSet.prototype.IsSupersetOf = function (other) {
    var a = toArray(other);
    for (var i = 0; i < a.length; i++) if (!this.Contains(a[i])) return false;
    return true;
  };
  SortedSet.prototype.IsProperSubsetOf = function (other) {
    var o = new SortedSet(other, this._cmp);
    return this._a.length < o._a.length && this.IsSubsetOf(o);
  };
  SortedSet.prototype.IsProperSupersetOf = function (other) {
    var o = new SortedSet(other, this._cmp);
    return this._a.length > o._a.length && this.IsSupersetOf(o);
  };
  SortedSet.prototype.Overlaps = function (other) {
    var a = toArray(other);
    for (var i = 0; i < a.length; i++) if (this.Contains(a[i])) return true;
    return false;
  };
  SortedSet.prototype.SetEquals = function (other) {
    var o = new SortedSet(other, this._cmp);
    return this._a.length === o._a.length && this.IsSubsetOf(o);
  };
  SortedSet.prototype.RemoveWhere = function (pred) {
    var kept = [], removed = 0;
    for (var i = 0; i < this._a.length; i++) {
      if (pred(this._a[i])) removed++;
      else kept.push(this._a[i]);
    }
    this._a = kept;
    return removed;
  };
  SortedSet.prototype.ToArray = function () { return this._a.slice(); };
  SortedSet.prototype.ToList = function () { return new List(this._a.slice()); };
  SortedSet.prototype[Symbol.iterator] = function () { return this._a[Symbol.iterator](); };

  // ---- SortedDictionary<TKey,TValue> (sorted key iteration, insertion ordered map backing)

  function sdSortedKeys(dict) {
    var keys = Array.from(dict._m.keys());
    if (dict._cmp) {
      var cmp = dict._cmp;
      keys.sort(function (a, b) { return cmp.Compare(a, b); });
    } else {
      keys.sort(csCompare);
    }
    return keys;
  }
  function sdEntries(dict) {
    var keys = sdSortedKeys(dict);
    var out = [];
    for (var i = 0; i < keys.length; i++) out.push({ Key: keys[i], Value: dict._m.get(keys[i]) });
    return out;
  }
  function SortedDictionary(source, comparer) {
    this._m = new Map();
    this._cmp = comparer || null;
    this._norm = csKeyNormalizer(this._cmp);
    this._idx = new Map();
    if (source === undefined || source === null) return;
    if (source instanceof SortedDictionary || source instanceof Dictionary) {
      var self = this;
      source._m.forEach(function (v, k) { self.SetItem(k, v); });
      return;
    }
    var a = toArray(source);
    for (var i = 0; i < a.length; i++) {
      var e = a[i];
      if (Array.isArray(e) && e.length >= 2) this.SetItem(e[0], e[1]);
      else if (e && typeof e === 'object' && Object.prototype.hasOwnProperty.call(e, 'Key')) this.SetItem(e.Key, e.Value);
      else throw new TypeError('ArgumentException: unsupported SortedDictionary initializer entry.');
    }
  }
  Object.defineProperty(SortedDictionary.prototype, 'Count', { get: function () { return this._m.size; }, enumerable: false, configurable: true });
  Object.defineProperty(SortedDictionary.prototype, 'Keys', {
    get: function () { return new List(sdSortedKeys(this)); }, enumerable: false, configurable: true
  });
  Object.defineProperty(SortedDictionary.prototype, 'Values', {
    get: function () {
      var self = this;
      return new List(sdSortedKeys(this).map(function (k) { return self._m.get(k); }));
    }, enumerable: false, configurable: true
  });
  SortedDictionary.prototype._keyOf = function (k) {
    return this._norm ? this._norm(k) : csValueKey(k);
  };
  SortedDictionary.prototype._hasKey = function (k) {
    return this._idx.has(this._keyOf(k));
  };
  SortedDictionary.prototype._realKey = function (k) {
    return this._idx.get(this._keyOf(k));
  };
  SortedDictionary.prototype.Add = function (k, v) {
    if (this._hasKey(k)) throw new Error('ArgumentException: An item with the same key has already been added: ' + k);
    this.SetItem(k, v);
  };
  SortedDictionary.prototype.SetItem = function (k, v) {
    var nk = this._keyOf(k);
    if (this._idx.has(nk)) { this._m.set(this._idx.get(nk), v); return; }
    this._m.set(k, v);
    this._idx.set(nk, k);
  };
  SortedDictionary.prototype.GetItem = function (k) {
    if (!this._hasKey(k)) throw new Error('KeyNotFoundException: The given key ' + k + ' was not present in the dictionary.');
    return this._m.get(this._realKey(k));
  };
  SortedDictionary.prototype.Remove = function (k) {
    var nk = this._keyOf(k);
    if (!this._idx.has(nk)) return false;
    var orig = this._idx.get(nk);
    this._idx.delete(nk);
    return this._m.delete(orig);
  };
  SortedDictionary.prototype.Clear = function () { this._m.clear(); this._idx.clear(); };
  SortedDictionary.prototype.ContainsKey = function (k) { return this._hasKey(k); };
  SortedDictionary.prototype.ContainsValue = function (v) {
    var found = false;
    this._m.forEach(function (val) { if (val === v) found = true; });
    return found;
  };
  SortedDictionary.prototype.GetValueOrDefault = function (key, def) {
    if (this._hasKey(key)) return this._m.get(this._realKey(key));
    return def === undefined ? null : def;
  };
  SortedDictionary.prototype[Symbol.iterator] = function () { return sdEntries(this)[Symbol.iterator](); };

  // ---- System.Array helpers (Sort/IndexOf/Exists/FindIndex)

  function arraySort(arr, comparer) {
    arr.sort(toComparerFn(comparer, csCompare));
  }
  function arraySortRange(arr, index, length, comparer) {
    index = Number(index);
    length = Number(length);
    if (index < 0 || length < 0 || index + length > arr.length) throw new RangeError('ArgumentException: Index and length out of range.');
    var sub = arr.slice(index, index + length).sort(toComparerFn(comparer, csCompare));
    for (var i = 0; i < sub.length; i++) arr[index + i] = sub[i];
  }
  function arraySortPairsRange(keys, items, index, length, comparer) {
    index = Number(index);
    length = Number(length);
    if (index < 0 || length < 0 || index + length > keys.length) throw new RangeError('ArgumentException: Index and length out of range.');
    var cmp = toComparerFn(comparer, csCompare);
    var order = [];
    for (var i = 0; i < length; i++) order.push(i);
    order.sort(function (x, y) {
      var r = cmp(keys[index + x], keys[index + y]);
      return r !== 0 ? r : x - y;
    });
    var kCopy = keys.slice(index, index + length);
    var vCopy = items.slice(index, index + length);
    for (var j = 0; j < length; j++) {
      keys[index + j] = kCopy[order[j]];
      items[index + j] = vCopy[order[j]];
    }
  }
  function arraySortPairs(keys, items, comparer) {
    arraySortPairsRange(keys, items, 0, keys.length, comparer);
  }
  function arrayIndexOf(arr, value, start, count) {
    if (!Array.isArray(arr)) arr = toArray(arr);
    var s = start === undefined || start === null ? 0 : Number(start);
    var c = count === undefined || count === null ? arr.length - s : Number(count);
    for (var i = s; i < s + c && i < arr.length; i++) {
      if (arr[i] === value) return i;
    }
    return -1;
  }
  function arrayExists(arr, pred) {
    var a = toArray(arr);
    for (var i = 0; i < a.length; i++) if (pred(a[i])) return true;
    return false;
  }
  function arrayFindIndex(arr, pred) {
    var a = toArray(arr);
    for (var i = 0; i < a.length; i++) if (pred(a[i])) return i;
    return -1;
  }

  // ---- AwAUI.Platform.PreferencesStore shim: synchronous memory cache + wx/localStorage sync persistence
  var PREF_STORAGE_PREFIX = 'awa2wx.prefs.';
  var prefsCache = {};
  function prefsStorageGet(key) {
    try {
      if (typeof wx !== 'undefined' && wx && typeof wx.getStorageSync === 'function') {
        var exists = true;
        if (typeof wx.getStorageInfoSync === 'function') {
          try {
            var info = wx.getStorageInfoSync();
            exists = !info || !info.keys || info.keys.indexOf(key) >= 0;
          } catch (_) { /* assume present */ }
        }
        if (exists) return wx.getStorageSync(key);
        return undefined;
      }
      if (typeof localStorage !== 'undefined' && localStorage && typeof localStorage.getItem === 'function') {
        var raw = localStorage.getItem(PREF_STORAGE_PREFIX + key);
        return raw === null ? undefined : raw;
      }
    } catch (_) { }
    return undefined;
  }
  function prefsStorageSet(key, value) {
    try {
      if (typeof wx !== 'undefined' && wx && typeof wx.setStorageSync === 'function') {
        wx.setStorageSync(key, value);
      } else if (typeof localStorage !== 'undefined' && localStorage && typeof localStorage.setItem === 'function') {
        localStorage.setItem(PREF_STORAGE_PREFIX + key, value);
      }
    } catch (_) { }
  }
  function prefsStorageRemove(key) {
    try {
      if (typeof wx !== 'undefined' && wx && typeof wx.removeStorageSync === 'function') {
        wx.removeStorageSync(key);
      } else if (typeof localStorage !== 'undefined' && localStorage && typeof localStorage.removeItem === 'function') {
        localStorage.removeItem(PREF_STORAGE_PREFIX + key);
      }
    } catch (_) { }
  }
  function prefsGetRaw(key) {
    if (Object.prototype.hasOwnProperty.call(prefsCache, key)) return prefsCache[key];
    var stored = prefsStorageGet(key);
    if (stored !== undefined && stored !== null) {
      prefsCache[key] = String(stored);
      return prefsCache[key];
    }
    return undefined;
  }
  function prefsSetRaw(key, value) {
    prefsCache[key] = value;
    prefsStorageSet(key, value);
  }
  var prefsApi = {
    GetString: function (key, def) {
      var v = prefsGetRaw(key);
      if (v === undefined) return def === undefined ? null : def;
      return v;
    },
    SetString: function (key, value) { prefsSetRaw(key, str(value)); },
    Get: function (key, def) { return prefsApi.GetString(key, def); },
    Set: function (key, value) { prefsApi.SetString(key, value); },
    GetInt: function (key, def) {
      var v = prefsGetRaw(key);
      if (v === undefined) return def === undefined ? 0 : def;
      var n = parseInt(v, 10);
      return isNaN(n) ? (def === undefined ? 0 : def) : n;
    },
    SetInt: function (key, value) { prefsSetRaw(key, String(Math.trunc(Number(value)))); },
    GetLong: function (key, def) { return prefsApi.GetInt(key, def); },
    SetLong: function (key, value) { prefsApi.SetInt(key, value); },
    GetDouble: function (key, def) {
      var v = prefsGetRaw(key);
      if (v === undefined) return def === undefined ? 0 : def;
      var n = Number(v);
      return isNaN(n) ? (def === undefined ? 0 : def) : n;
    },
    SetDouble: function (key, value) { prefsSetRaw(key, String(Number(value))); },
    GetBool: function (key, def) {
      var v = prefsGetRaw(key);
      if (v === undefined) return def === undefined ? false : def;
      var s = String(v).toLowerCase();
      if (s === 'true' || s === '1') return true;
      if (s === 'false' || s === '0') return false;
      return def === undefined ? false : def;
    },
    SetBool: function (key, value) { prefsSetRaw(key, value ? 'true' : 'false'); },
    ContainsKey: function (key) { return prefsGetRaw(key) !== undefined; },
    Remove: function (key) {
      var had = prefsGetRaw(key) !== undefined;
      delete prefsCache[key];
      prefsStorageRemove(key);
      return had;
    },
    Clear: function () {
      Object.keys(prefsCache).forEach(function (k) {
        delete prefsCache[k];
        prefsStorageRemove(k);
      });
    },
    Flush: function () { }
  };

  // Exception helper: BCL exception constructors carry their type name so multi-catch
  // clauses can dispatch (source `class X : Exception` instances match by constructor name).
  function csError(typeName, message) {
    var text = message !== undefined && message !== null && typeof message !== 'object' ? String(message) : '';
    var err = new Error(text);
    err.csType = typeName;
    try { err.name = typeName; } catch (_) { /* ignore */ }
    return err;
  }

  function csIsException(err, typeName) {
    if (err === null || err === undefined) return false;
    if (!typeName) return true;
    var shortName = typeName.indexOf('.') >= 0 ? typeName.slice(typeName.lastIndexOf('.') + 1) : typeName;
    if (shortName === 'Exception' || shortName === 'SystemException' || shortName === 'Object' || shortName === 'object') return true;
    if (err.csType === shortName || err.name === shortName) return true;
    var cur = err;
    while (cur && cur !== Object.prototype) {
      var ctor = cur.constructor;
      if (ctor && ctor.name === shortName) return true;
      cur = Object.getPrototypeOf(cur);
    }
    // Common BCL exception hierarchy approximations.
    if (shortName === 'ArgumentException' && (err.csType === 'ArgumentNullException' || err.csType === 'ArgumentOutOfRangeException')) return true;
    if (shortName === 'IOException' && (err.csType === 'FileNotFoundException' || err.csType === 'DirectoryNotFoundException')) return true;
    if (shortName === 'SystemException') return true;
    return false;
  }

  function ensureStatic(cls) {
    if (cls && typeof cls.__awa2wxInitStatic === 'function' && !cls.__awa2wxStaticReady) {
      cls.__awa2wxInitStatic();
    }
  }

  // --- AwAUI.Charts model helpers (v0.14 Issue #13/#5) ---
  function chartColorChannel(v) {
    var n = Math.round(Math.max(0, Math.min(255, Number(v) || 0)));
    var h = n.toString(16);
    return h.length < 2 ? '0' + h : h;
  }
  function chartRgb(r, g, b) {
    return '#' + chartColorChannel(r) + chartColorChannel(g) + chartColorChannel(b);
  }
  function chartRgba(r, g, b, a) {
    var alpha = Number(a);
    if (!isFinite(alpha) || alpha >= 255) return chartRgb(r, g, b);
    return 'rgba(' + Math.round(Number(r) || 0) + ',' + Math.round(Number(g) || 0) + ',' + Math.round(Number(b) || 0) + ',' + (Math.max(0, alpha) / 255) + ')';
  }
  function chartHex(value) {
    var s = value === null || value === undefined ? '' : str(value).trim();
    if (!s) return null;
    if (s.charAt(0) !== '#') return s;
    var body = s.slice(1);
    if (body.length === 3 || body.length === 4) {
      body = body.split('').map(function (c) { return c + c; }).join('');
    }
    return '#' + body.toLowerCase();
  }
  var chartsApi = {
    rgb: chartRgb,
    rgba: chartRgba,
    hex: chartHex,
    pieSlice: function (label, value, color) {
      return {
        Label: label === null || label === undefined ? '' : str(label),
        Value: Number(value) || 0,
        Color: color === null || color === undefined ? null : color
      };
    },
    point: function (x, y, label, tag) {
      return {
        X: Number(x) || 0,
        Y: Number(y) || 0,
        Label: label === null || label === undefined ? null : label,
        Tag: tag === undefined ? null : tag
      };
    },
    padding: function () {
      var L = 0, T = 0, R = 0, B = 0;
      if (arguments.length === 1) {
        L = T = R = B = Number(arguments[0]) || 0;
      } else if (arguments.length === 2) {
        L = R = Number(arguments[0]) || 0;
        T = B = Number(arguments[1]) || 0;
      } else {
        L = Number(arguments[0]) || 0;
        T = Number(arguments[1]) || 0;
        R = Number(arguments[2]) || 0;
        B = Number(arguments[3]) || 0;
      }
      return { Left: L, Top: T, Right: R, Bottom: B };
    },
    series: function (name, values, color) {
      var points = [];
      if (values !== null && values !== undefined) {
        var arr = toArray(values);
        for (var i = 0; i < arr.length; i++) {
          var item = arr[i];
          if (item !== null && typeof item === 'object') {
            var y = item.Y !== undefined ? item.Y : item.y;
            var x = item.X !== undefined ? item.X : (item.x !== undefined ? item.x : i);
            points.push({
              X: Number(x) || 0,
              Y: Number(y) || 0,
              Label: item.Label !== undefined ? item.Label : (item.label !== undefined ? item.label : null),
              Tag: item.Tag !== undefined ? item.Tag : (item.tag !== undefined ? item.tag : null)
            });
          } else {
            points.push({ X: i, Y: Number(item) || 0, Label: null, Tag: null });
          }
        }
      }
      return {
        Name: name === null || name === undefined ? '' : str(name),
        Color: color === null || color === undefined ? null : color,
        Points: points,
        IsVisible: true,
        StrokeWidth: 2,
        ShowArea: false,
        AreaOpacity: 0.2,
        ShowMarkers: true,
        MarkerRadius: 4
      };
    }
  };

  var api = {
    str: str,
    fmt: fmt,
    error: csError,
    isException: csIsException,
    ensureStatic: ensureStatic,
    cat: cat,
    iter: iter,
    tuple: tuple,
    tupleEq: tupleEq,
    State: State,
    batch: batch,
    prefs: prefsApi,
    charts: chartsApi,
    get: get,
    set: set,
    update: update,
    size: size,
    idiv: idiv,
    compare: csCompare,
    isInfinity: isInfinity,
    indexFromEnd: indexFromEnd,
    atIndex: atIndex,
    throwIfNull: throwIfNull,
    rangeSlice: rangeSlice,
    arraySort: arraySort,
    arraySortRange: arraySortRange,
    arraySortPairs: arraySortPairs,
    arraySortPairsRange: arraySortPairsRange,
    arrayIndexOf: arrayIndexOf,
    arrayExists: arrayExists,
    arrayFindIndex: arrayFindIndex,
    defaultValue: defaultValue,
    array: array,
    init: init,
    withCopy: withCopy,
    List: List,
    Dictionary: Dictionary,
    HashSet: HashSet,
    SortedSet: SortedSet,
    SortedDictionary: SortedDictionary,
    StringComparer: StringComparerApi,
    char: CharApi,
    Uri: UriApi,
    linq: linq,
    math: math,
    String: StringApi,
    s: function (v) {
      if (v === null || v === undefined) throw new TypeError('NullReferenceException: string receiver is null');
      return new CsString(String(v));
    },
    parseInt: parseIntSafe,
    parseNumber: parseNumber,
    parseBool: parseBool,
    tryParseInt: tryParseInt,
    tryParseNumber: tryParseNumber,
    tryParseBool: tryParseBool,
    tryGetValue: tryGetValue,
    DateTime: CsDateTime,
    DateTimeOffset: CsDateTimeOffset,
    DateOnly: CsDateOnly,
    TimeOnly: CsTimeOnly,
    TimeSpan: CsTimeSpan,
    StringBuilder: CsStringBuilder,
    Regex: CsRegex,
    Convert: ConvertApi,
    Encoding: EncodingApi,
    Stopwatch: Stopwatch,
    Guid: GuidApi,
    json: jsonApi,
    reverseInPlace: reverseInPlace,
    enumParse: enumParse,
    enumTryParse: enumTryParse,
    enumNames: enumNames,
    enumValues: enumValues,
    enumIsDefined: enumIsDefined,
    enumName: enumName,
    Console: ConsoleApi,
    Task: TaskApi,
    wx: wxApi,
    platform: platformApi,
    toPlain: toPlain,
    toViewData: toViewData,
    createPage: createPage,
    createComponent: createComponent,
    emit: emit,
    invalidate: invalidate,
    syncPage: syncPage
  };

  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.__awaui = api;
})(typeof globalThis !== 'undefined' ? globalThis : this);
