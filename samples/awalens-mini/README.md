# AwaLens 示例（`samples/awalens-mini`）

这是 awa2wx 的参考示例项目，源自 [AwaLens](https://github.com/mrsealhh/awa-lens) 的移动端小程序路线验证（分支 `spike/awaui-miniprogram-demo`）。它演示了：

- 真实 `.awaui` 页面（`pages/Overview.awaui`，从 `MainView.awaui` 的 Overview 改编为移动端）→ WXML
- 真实 `styles/app.css` → 抽取 `:root` / `.lens-root.dark` Token + 113 条可达共享规则 + 引用的 `@keyframes`
- 移动端 WXSS 覆盖（`styles/overview.wxss`）与 `mp-*` 组件样式
- 手写页面行为（`behavior/overview.page.js`）与轻量运行时（`runtime/awaui-mp-runtime.js`）
- 4 个真实示例集（电商订单 / SaaS 订阅 / 城市气温 / 门店流水）的字段画像、自动洞察、质量评分与表格快照（`data/snapshots.js`，由 `AwaLens.Core` 生成）

## 构建与验证

```powershell
# 在仓库根目录
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --out dist/awalens-mini
node samples/awalens-mini/verify.js dist/awalens-mini/miniprogram
```

产物：

- `dist/awalens-mini/miniprogram/`：导入微信开发者工具
- `dist/awalens-mini/preview/index.html`：浏览器预览（`?sample=saas&tab=table&dark=1`）
- `dist/awalens-mini/REPORT.md`：编译统计与文件清单

## 微信开发者工具实测

在微信开发者工具 `2.02.2611301` 模拟器上已通过：

- `cli.bat preview` 编译成功，CLI 统计包体 **176.5 KB**
- `miniprogram-automator` 自动化验证：首屏渲染、切到数据表（50 行）、输入「华东」搜索（匹配 174 行）、切换 SaaS 示例与深色主题全部通过，**控制台 0 日志 / 0 异常**

CLI 使用有效测试 AppID（CLI 不接受 `touristappid`）：

```powershell
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --out dist/awalens-mini --appid wx你的测试AppID
cli.bat preview --project dist/awalens-mini/miniprogram --token <token>
```

## 示例边界

- 页面逻辑是手写 JS（awa2wx v0.1 不翻译 C#）；
- 透视 / 趋势页是明确标注的边界占位页（图表需要 Canvas 2D 后端）；
- 数据表只使用每份示例前 400 行快照；概览页的画像与洞察是完整的；
- 深色主题下原生导航栏仍为浅色（`app.json` 静态配置），后续可用 `wx.setNavigationBarColor` 跟随；
- 真机（iOS / Android、Skyline）尚未验证。

## 文件

| 文件 | 作用 |
| --- | --- |
| `awa2wx.json` | awa2wx 项目配置（页面、样式、behavior、runtime、data） |
| `pages/Overview.awaui` | 声明式页面源文件 |
| `styles/app.css` | AwaLens 原始样式表（Token / 共享规则抽取来源） |
| `styles/overview.wxss` | 移动端布局覆盖 |
| `behavior/overview.page.js` | 页面事件与状态（JS） |
| `runtime/awaui-mp-runtime.js` | 视图数据构建 / setData 载荷裁剪 |
| `data/snapshots.js` | 示例数据快照（CommonJS） |
| `verify.js` | Node 静态检查 + 页面逻辑回归 |

数据与样式遵循 AwaLens 的 MIT 许可，详见仓库根目录 `THIRD-PARTY-NOTICES.md`。
