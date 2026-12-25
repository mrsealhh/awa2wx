Page({
  data: {
    dark: false,
    count: 0
  },

  Add: function () {
    this.setData({ count: this.data.count + 1 });
  },

  ToggleTheme: function () {
    this.setData({ dark: !this.data.dark });
  }
});