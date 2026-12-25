// Hand-written page behavior for the AwaLens sample (the compiled part is WXML + WXSS + page data).
// Mirrors the event handler names referenced from pages/Overview.awaui.
// Business logic stays in JS here on purpose: awa2wx v0.1 does not attempt C# -> JS translation.

var snapshots = require('./data.js');
var rt = require('../../runtime/awaui-mp-runtime.js');

var state = {
  activeId: snapshots.samples[0].id,
  tab: 'overview',
  dark: false,
  profileShown: rt.PROFILE_STEP,
  search: ''
};

Page({
  data: {},

  onLoad: function () {
    this.ApplyView();
  },

  ApplyView: function () {
    // Field-level patch (top-level keys only). Production runtime: path-level setData diffing.
    this.setData(rt.buildView(snapshots, state));
  },

  SelectSample: function (e) {
    var id = e && e.currentTarget && e.currentTarget.dataset ? e.currentTarget.dataset.arg0 : '';
    if (!snapshots.datasets[id]) return;
    state.activeId = id;
    state.profileShown = rt.PROFILE_STEP;
    state.search = '';
    this.ApplyView();
  },

  ToggleTheme: function () {
    state.dark = !state.dark;
    this.ApplyView();
  },

  SwitchTab: function (e) {
    var tab = e && e.currentTarget && e.currentTarget.dataset ? e.currentTarget.dataset.arg0 : '';
    if (['overview', 'table', 'pivot', 'trend'].indexOf(tab) < 0) return;
    state.tab = tab;
    this.ApplyView();
  },

  ShowMoreProfiles: function () {
    var ds = snapshots.datasets[state.activeId];
    state.profileShown = Math.min(state.profileShown + rt.PROFILE_STEP, Math.min(rt.PROFILE_MAX, ds.profiles.length));
    this.ApplyView();
  },

  CollapseProfiles: function () {
    state.profileShown = rt.PROFILE_STEP;
    this.ApplyView();
  },

  OnSearchInput: function (e) {
    state.search = e && e.detail && e.detail.value ? e.detail.value : '';
    this.ApplyView();
  },

  ClearSearch: function () {
    state.search = '';
    this.ApplyView();
  },

  // Generic dispatcher for @onclick="Method(arg0, arg1)" generated event bindings.
  __event: function (e) {
    var ds = e.currentTarget.dataset || {};
    var name = ds.evt;
    var args = [];
    for (var i = 0; i < 4; i++) {
      var key = 'arg' + i;
      if (Object.prototype.hasOwnProperty.call(ds, key)) args.push(ds[key]);
    }
    var fn = this[name];
    if (typeof fn === 'function') {
      fn.apply(this, [{ currentTarget: { dataset: ds }, detail: {} }].concat(args.slice(1)));
    }
  }
});
