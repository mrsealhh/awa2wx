# AwaLens 示例（`samples/awalens-mini`）—— C# 控制器编译为小程序

这是 awa2wx 的旗舰示例：基于 [AwaLens](https://github.com/mrsealhh/awa-lens) 的真实界面与示例数据，**页面状态与交互全部由 C# 编写并编译为 JS**，目录里没有手写 JS behavior / runtime / data。

## 组成

| 文件 | 作用 |
| --- | --- |
| `pages/Overview.awaui` | 移动端概览页模板（总览 / 数据表 / 透视占位 / 趋势占位） |
| `logic/LensModels.cs` | C# 视图模型（`DatasetView` / `ProfileView` / `BarView` / `TableView` 等） |
| `logic/OverviewPage.cs` | C# 页面控制器：状态、切换示例/Tab、分页、搜索、表格构建、LINQ 过滤与统计 |
| `logic/SnapshotData.cs` | 由 AwaLens.Core 示例数据生成的强类型 C# 数据快照（`tools/snapshot-to-cs/snapshot_to_csharp.py` 生成） |
| `styles/app.css` | AwaLens 真实样式表：抽取 `:root`/深色 Token 与 110 条可达共享规则 |
| `styles/overview.wxss` | 移动端布局与 `mp-*` 样式 |
| `awa2wx.json` | `csharp.sources` + `"component": "AwaLensMini.OverviewPage"` |
| `verify.js` | Node 逻辑回归：执行生成的 Page 代码（C# → JS）验证示例切换/主题/画像分页/表格搜索等 |

## 本地构建与验证

```powershell
# 约 2 秒完成 C# 编译与小程序工程生成
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --out dist/awalens-mini
node samples/awalens-mini/verify.js dist/awalens-mini/miniprogram

# 浏览器预览
dotnet run --project src/Awa2Wx.Cli -- dev samples/awalens-mini --out dist/awalens-mini --port 5173 --open
```

构建产物：`miniprogram/`（约 276 KB，含 `generated/csharp.js` + `runtime/awa2wx-runtime.js`）、`preview/`、`REPORT.md`。

## 微信开发者工具实测

- 工具版本：`2.02.2611301`
- `cli.bat preview` 编译成功（CLI 统计约 212 KB）
- `tools/devtools-verify` 的 `awalens` 场景通过：Tab 切换、输入「华东」搜索（匹配 174 行）、切换 SaaS 示例、深色主题，**0 日志 / 0 异常**
- 截图：`docs/devtools-overview.png`、`docs/devtools-search.png`、`docs/devtools-dark.png`

## 与 AwAUI/LensStore 的关系

- `.awaui` 模板与 `app.css` 设计系统沿用 AwaLens；数据快照来自 AwaLens.Core（虚构示例数据）。
- 页面控制器 `OverviewPage.cs` 是 是 **C#**，使用 awa2wx 支持的 C# 子集（类、自动/计算属性、LINQ、集合、字符串方法、插值、`Math`）。
- 完整 AwaLens 桌面端的 `LensStore.cs` / `MainView.awaui` 仍包含大量 AwAUI 专属特性（`[State]` 源生成器、跨平台 Platform 服务、Chart 自绘等），尚未全部纳入 awau2wx 子集；本示例展示的是「**一个真实 AwAUI 页面的数据与交互逻辑可以不改写为 JS、由 C# 直接编译运行**」。
- 透明边界：透视/趋势图表仍为占位页（Canvas 2D 后端在路线图 v0.4+）；`SnapshotData.cs` 为编译期静态数据（Dynamic API/HTTP 数据接入见 `Wx` 桥与路线图）。
