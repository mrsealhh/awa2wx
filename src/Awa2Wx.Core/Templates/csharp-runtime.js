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
    if (typeof v === 'boolean' || typeof v === 'string' || v === null || v === undefined) return str(v);
    var n = Number(v);
    if (!isFinite(n)) return String(v);
    var m = /^([A-Za-z])(\d*)$/.exec(spec);
    if (m) {
      var kind = m[1].toUpperCase();
      var digits = m[2] ? parseInt(m[2], 10) : 2;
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
      var decimals = parts[1] ? parts[1].length : 0;
      var out = n.toFixed(decimals);
      if (parts[0].indexOf(',') >= 0) {
        var neg = out.charAt(0) === '-';
        if (neg) out = out.slice(1);
        var pieces = out.split('.');
        pieces[0] = pieces[0].replace(/\B(?=(\d{3})+(?!\d))/g, ',');
        out = (neg ? '-' : '') + pieces.join('.');
      }
      return out;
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
    return obj[key];
  }

  function set(obj, key, value) {
    if (obj === null || obj === undefined) throw new TypeError('Cannot index null/undefined');
    if (obj instanceof List) { obj.SetItem(key, value); return value; }
    if (obj instanceof Dictionary) { obj.SetItem(key, value); return value; }
    obj[key] = value;
    return value;
  }

  function update(obj, key, fn) {
    return set(obj, key, fn(get(obj, key)));
  }

  function size(x) {
    if (x === null || x === undefined) return 0;
    if (x instanceof List) return x.Count;
    if (x instanceof Dictionary) return x.Count;
    if (typeof x.length === 'number') return x.length;
    if (typeof x.Count === 'number') return x.Count;
    return Object.keys(x).length;
  }

  function idiv(a, b) { return Math.trunc(a / b); }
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

  function List(items) {
    this._a = items ? items.slice() : [];
  }
  List.prototype.GetItem = function (i) { return this._a[i]; };
  List.prototype.SetItem = function (i, v) { this._a[i] = v; };
  Object.defineProperty(List.prototype, 'Count', { get: function () { return this._a.length; } });
  List.prototype.Add = function (v) { this._a.push(v); };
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
  List.prototype.ToArray = function () { return this._a.slice(); };
  List.prototype.Find = function (pred) {
    for (var i = 0; i < this._a.length; i++) if (pred(this._a[i])) return this._a[i];
    return null;
  };
  List.prototype.FindIndex = function (pred) {
    for (var i = 0; i < this._a.length; i++) if (pred(this._a[i])) return i;
    return -1;
  };
  List.prototype.Sort = function (cmp) {
    if (cmp) this._a.sort(cmp);
    else this._a.sort(function (a, b) { return a < b ? -1 : a > b ? 1 : 0; });
  };
  List.prototype.Reverse = function () { this._a.reverse(); };
  List.prototype[Symbol.iterator] = function () { return this._a[Symbol.iterator](); };

  function Dictionary(entries) {
    this._m = new Map();
    if (entries) {
      for (var i = 0; i < entries.length; i++) this._m.set(entries[i][0], entries[i][1]);
    }
  }
  Object.defineProperty(Dictionary.prototype, 'Count', { get: function () { return this._m.size; } });
  Object.defineProperty(Dictionary.prototype, 'Keys', { get: function () { return new List(Array.from(this._m.keys())); } });
  Object.defineProperty(Dictionary.prototype, 'Values', { get: function () { return new List(Array.from(this._m.values())); } });
  Dictionary.prototype.Add = function (k, v) {
    if (this._m.has(k)) throw new Error('An item with the same key has already been added: ' + k);
    this._m.set(k, v);
  };
  Dictionary.prototype.SetItem = function (k, v) { this._m.set(k, v); };
  Dictionary.prototype.GetItem = function (k) {
    if (!this._m.has(k)) throw new Error('Key not found: ' + k);
    return this._m.get(k);
  };
  Dictionary.prototype.ContainsKey = function (k) { return this._m.has(k); };
  Dictionary.prototype.Remove = function (k) { return this._m.delete(k); };
  Dictionary.prototype.Clear = function () { this._m.clear(); };
  Dictionary.prototype[Symbol.iterator] = function () {
    var entries = [];
    this._m.forEach(function (v, k) { entries.push({ Key: k, Value: v }); });
    return entries[Symbol.iterator]();
  };

  function toArray(x) {
    if (x === null || x === undefined) return [];
    if (Array.isArray(x)) return x;
    if (x instanceof List) return x._a;
    if (typeof x === 'string') return x.split('');
    if (typeof x[Symbol.iterator] === 'function') return Array.from(x);
    return [];
  }

  var linq = {
    where: function (src, pred) { return toArray(src).filter(function (v, i) { return pred(v, i); }); },
    select: function (src, fn) { return toArray(src).map(function (v, i) { return fn(v, i); }); },
    orderBy: function (src, keyFn, asc) {
      var a = toArray(src).slice();
      a.sort(function (x, y) {
        var kx = keyFn(x), ky = keyFn(y);
        var r = kx < ky ? -1 : kx > ky ? 1 : 0;
        return asc === false ? -r : r;
      });
      return a;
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
    distinct: function (src) {
      var a = toArray(src), out = [];
      for (var i = 0; i < a.length; i++) if (out.indexOf(a[i]) < 0) out.push(a[i]);
      return out;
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
  CsString.prototype.Trim = function (ch) {
    if (ch === undefined || ch === null) return this.value.trim();
    var c = String(ch);
    var s = this.value;
    var a = 0, b = s.length;
    while (a < b && c.indexOf(s.charAt(a)) >= 0) a++;
    while (b > a && c.indexOf(s.charAt(b - 1)) >= 0) b--;
    return s.slice(a, b);
  };
  CsString.prototype.TrimStart = function () { return this.value.replace(/^\s+/, ''); };
  CsString.prototype.TrimEnd = function () { return this.value.replace(/\s+$/, ''); };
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

  var StringApi = {
    IsNullOrEmpty: function (v) { return v === null || v === undefined || v === ''; },
    IsNullOrWhiteSpace: function (v) { return v === null || v === undefined || String(v).trim() === ''; },
    Join: function (sep, items) {
      var rest = Array.prototype.slice.call(arguments, 1);
      var arr = rest.length === 1 ? toArray(rest[0]) : rest;
      return arr.map(str).join(str(sep));
    },
    Concat: function () { return cat.apply(null, arguments); }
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
    }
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
      } else if (v instanceof Dictionary) {
        out = {};
        v._m.forEach(function (val, key) { out[String(key)] = toPlain(val, stack); });
      } else if (Array.isArray(v)) {
        out = v.map(function (x) { return toPlain(x, stack); });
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

  function toViewData(component) {
    var view = component.constructor && component.constructor.__view ? component.constructor.__view : [];
    var out = {};
    for (var i = 0; i < view.length; i++) {
      var k = view[i];
      out[k] = toPlain(component[k]);
    }
    return out;
  }

  function createPage(component, options) {
    var cls = component.constructor;
    var methods = (cls && cls.__methods) || {};
    var config = {};
    config.data = toViewData(component);

    Object.keys(methods).forEach(function (name) {
      if (name === '__event' || name === 'onLoad' || name === 'onShow' || name === 'onReady' || name === 'onHide' || name === 'onUnload') return;
      config[name] = function (e) {
        var fn = component[name];
        if (typeof fn !== 'function') return undefined;
        var params = methods[name] || [];
        var args = [];
        if (params.length === 1) {
          var pt = params[0];
          if (pt === 'string') {
            if (e && e.detail && e.detail.value !== undefined) args = [String(e.detail.value)];
            else if (e && e.currentTarget && e.currentTarget.dataset && e.currentTarget.dataset.arg0 !== undefined) args = [String(e.currentTarget.dataset.arg0)];
            else if (e && e.target && e.target.dataset && e.target.dataset.arg0 !== undefined) args = [String(e.target.dataset.arg0)];
            else if (typeof e === 'string' || typeof e === 'number') args = [String(e)];
            else args = [''];
          } else if (pt === 'number' || pt === 'int' || pt === 'long' || pt === 'double' || pt === 'float' || pt === 'decimal') {
            var raw = e && e.detail ? e.detail.value : e;
            args = [Number(raw)];
          } else {
            args = [e];
          }
        }
        return invokeComponent(this, component, fn, args);
      };
    });

    config.__event = function (e) {
      var ds = e && e.currentTarget && e.currentTarget.dataset ? e.currentTarget.dataset : {};
      var name = ds.evt;
      var fn = component[name];
      if (typeof fn === 'function') {
        var params = methods[name] || [];
        var args = [];
        var count = Math.max(params.length, 4);
        for (var i = 0; i < count; i++) {
          var k = 'arg' + i;
          var has = Object.prototype.hasOwnProperty.call(ds, k);
          if (!has && i >= params.length) continue;
          var v = has ? ds[k] : undefined;
          var pt = params[i];
          if (pt === 'int' || pt === 'long' || pt === 'short' || pt === 'byte' || pt === 'double' || pt === 'float' || pt === 'decimal' || pt === 'number') {
            args.push(has ? Number(v) : 0);
          } else if (pt === 'bool' || pt === 'boolean') {
            args.push(has ? (v === true || v === 'true' || v === 1 || v === '1') : false);
          } else if (pt === 'string') {
            args.push(has && v !== null && v !== undefined ? String(v) : '');
          } else {
            args.push(v);
          }
        }
        return invokeComponent(this, component, fn, args);
      }
      syncPage(this, component);
      return undefined;
    };

    function lifecycle(upper, lower) {
      config[lower] = function (options) {
        var fn = typeof component[upper] === 'function' ? component[upper] : (typeof component[lower] === 'function' ? component[lower] : null);
        if (fn) {
          var args = lower === 'onLoad' ? [options === undefined ? {} : options] : (lower === 'onShow' ? [options === undefined ? {} : options] : []);
          return invokeComponent(this, component, fn, args);
        }
        syncPage(this, component);
        return undefined;
      };
    }
    lifecycle('OnLoad', 'onLoad');
    lifecycle('OnShow', 'onShow');
    lifecycle('OnReady', 'onReady');
    lifecycle('OnHide', 'onHide');
    lifecycle('OnUnload', 'onUnload');
    return config;
  }

  function invokeComponent(page, component, fn, args) {
    var out = fn.apply(component, args);
    if (out && typeof out.then === 'function') {
      // Async methods run synchronously up to their first await; flush that state immediately
      // so loading flags and optimistic updates are visible before the promise settles.
      syncPage(page, component);
      return out.then(function (value) {
        syncPage(page, component);
        return value;
      }, function (err) {
        if (typeof console !== 'undefined' && console.error) console.error('[awa2wx] async component method failed:', err);
        syncPage(page, component);
        return undefined;
      });
    }
    syncPage(page, component);
    return out;
  }

  function syncPage(page, component) {
    var next = toViewData(component);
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
  }

  var api = {
    str: str,
    fmt: fmt,
    cat: cat,
    iter: iter,
    get: get,
    set: set,
    update: update,
    size: size,
    idiv: idiv,
    defaultValue: defaultValue,
    array: array,
    init: init,
    withCopy: withCopy,
    List: List,
    Dictionary: Dictionary,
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
    Console: ConsoleApi,
    Task: TaskApi,
    wx: wxApi,
    toPlain: toPlain,
    toViewData: toViewData,
    createPage: createPage,
    syncPage: syncPage
  };

  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.__awaui = api;
})(typeof globalThis !== 'undefined' ? globalThis : this);
