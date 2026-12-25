# hello-mini

由 `awa2wx init` 生成的最小可运行项目。

```powershell
awa2wx build . --out dist
awa2wx serve dist --port 5173   # 浏览器打开 http://127.0.0.1:5173/
```

- 页面源文件：`pages/Hello.awaui`
- 样式与设计 Token：`styles/theme.css`、`styles/hello.wxss`
- 页面行为：`behavior/hello.page.js`
- 小程序工程输出：`dist/miniprogram/`（导入微信开发者工具，换成自己的测试 AppID）
