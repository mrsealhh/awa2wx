// Boots the browser preview: loads the compiled page module, then starts the WXML shim.
(function () {
  'use strict';
  try {
    window.__previewRequire(__PAGE_MODULE__);
    window.__AwauiPreview.start(
      window.__WXML,
      document.getElementById('app'),
      new URLSearchParams(window.location.search)
    );
  } catch (err) {
    console.error(err);
    var box = document.getElementById('app');
    if (box) {
      box.innerHTML = '<pre style="padding:16px;color:#b94a3d;white-space:pre-wrap;">预览启动失败：' + String(err && err.stack || err) + '</pre>';
    }
  }
})();
