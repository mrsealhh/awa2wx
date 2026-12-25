# awa2wx

**awa2wx** 是一个独立的编译器项目：把 AwAUI 的 `.awaui` 声明式组件子集编译为**微信小程序原生 WXML / WXSS / JS / JSON**，并附带一个复用同一份生成代码的浏览器预览与构建报告。

> 不是 WebView 套壳，也不是把 AwAUI C# 运行时搬进小程序。awa2wx 走的是「编译期代码生成」路线：AwAUI 负责设计语言与组件写法，微信小程序负责视图渲染；业务逻辑暂由手写 JS behavior 承担。

本项目从 [awa-lens](https://github.com/mrsealhh/awa-lens) 的路线验证分支 `spike/awaui-miniprogram-demo` 沉淀而来，已独立成仓持续演进。

[![CI](https://github.com/mrsealhh/awa2wx/actions/workflows/ci.yml/badge.svg)](https://github.com/mrsealhh/awa2wx/actions/workflows/ci.yml)

## 当前状态：v0.4.0（实验性）

**核心进展：真实 AwaLens 示例已整体切换到 C# → JS 编译驱动，无手写 JS behavior / runtime / data.js。**

- **AwaLens 示例**（`samples/awalens-mini`）：`OverviewPage.cs` + `LensModels.cs` + `SnapshotData.cs`（3 个 C# 文件，12 个 C# 类型）经 awa2wx 编译为 `generated/csharp.js`；页面事件、示例切换、主题、字段画像分页、表格搜索/构建全部由 C# 逻辑执行。已删除原 `behavior/`、`runtime/`、`data/` 目录——这不再是「把 JS 逻辑搬进来」，而是用 C# 写的控制器直接编译到小程序。
- **C# 运行时能力增强**：`async/await`、`Task.Delay/FromResult/CompletedTask`，以及内置 `Wx` 桥（`ShowToast / ShowLoading / HideLoading / SetStorage / GetStorage / RemoveStorage / SetClipboard / GetClipboard / VibrateShort / ShowModal`）在开发者工具调用真实 `wx.*`，在浏览器预览/Node 中自动走降级实现。
- **C# 编译性能**：修复大对象/集合初始化器的语义查询热点后，编译 175KB 的 `SnapshotData.cs` 从 ~196s 降到 **~1.8s**（整个构建 ~2s）。
- **AwaLens C# 页面已在微信开发者工具实测**：示例切换、输入「华东」搜索（匹配 174 行）、切 SaaS + 深色主题、Tab 切换全部通过，控制台 0 日志 / 0 异常。

已通过真实验证：

- **37 个单元测试**（含 C#→JS 编译、同源 .NET/JS 结果一致性、async/Wx 桥、AwaLens/Todo C# 组件端到端）
- **一条命令本地复现**：`./scripts/verify.ps1`（或 `sh scripts/verify.sh`）完成 restore → build → test → pack → 构建三个示例 → Node 逻辑回归
- **开箱即用的起点**：`awa2wx init my-app` 生成最小可运行项目；`awa2wx dev my-app --open` 构建并本地预览；`awa2wx serve dist --port 5173` 托管已有产物
- **真实开发者工具验证 C# 页面**：`samples/awalens-mini` 与 `samples/todo-mini` 均在微信开发者工具模拟器完成真实点击/输入验证，0 异常

> C# → JS 能力边界（支持的语法/BCL 子集、语义差异）详见 [docs/csharp-subset.md](docs/csharp-subset.md)。这不是把 .NET 运行时搬进小程序，而是把可覆盖的 C# 子集直接编译为 JS；不支持的构造会明确报错。
- **AwaLens 示例**端到端构建：179 个元素、8 个 `@foreach`、10 个 `@if`、10 个事件、29 个 `<AppIcon>`；小程序源码包约 **187.8 KB**（主包上限 2 MB）
- **微信开发者工具 `2.02.2611301` 真实模拟器**：`cli preview` 编译成功（CLI 统计 176.6 KB）；自动化点击 Tab、输入「华东」搜索（匹配 174 行）、切换 SaaS 示例与深色主题均通过，控制台 **0 日志 / 0 异常**
- 模拟器已验证 CSS 变量 / 深色 Token、CSS mask 图标、`position: sticky`、`scroll-view` 横向表格、受控 `input + setData`、`wx:if/wx:elif/wx:else`、`wx:for`
- **真机（iOS / Android、Skyline）尚未验证**，见[路线图](docs/roadmap.md)

| 开发者工具模拟器 · 总览 | 开发者工具模拟器 · 搜索 |
| --- | --- |
| ![DevTools overview](docs/devtools-overview.png) | ![DevTools search](docs/devtools-search.png) |

| 开发者工具模拟器 · 深色 | 浏览器预览（同一份生成代码） |
| --- | --- |
| ![DevTools dark](docs/devtools-dark.png) | ![Browser preview](docs/overview-light.png) |

**C# → JS 示例（`samples/todo-mini`，无手写 JS behavior，开发者工具模拟器实测）：**

| 初始状态（由 C# 构造函数初始化） | 切换完成后筛选（C# LINQ 计算） |
| --- | --- |
| ![Todo overview](docs/todo-overview.png) | ![Todo filter](docs/todo-filter.png) |

**AwaLens 示例（`samples/awalens-mini`）现在同样由 C# 控制器编译驱动**：`OverviewPage.cs` + `LensModels.cs` + `SnapshotData.cs` → `generated/csharp.js`，页面行为由 `createPage()` 自动生成，演示目录内已无 JS behavior/runtime/data 文件。

## 快速开始

环境要求：

- .NET SDK **10.0+**（仓库目标是 `net10.0`）
- Node.js 18+（仅用于示例逻辑回归，可选）
- 微信开发者工具（真实模拟器 / 真机预览，可选）

```powershell
# 一键验证（build + test + pack + 构建三个示例 + Node 回归）
./scripts/verify.ps1          # 或：sh scripts/verify.sh

# C# -> JS 示例：无手写 JS behavior，全校验包含它
dotnet run --project src/Awa2Wx.Cli -- build samples/todo-mini --out dist/todo-mini
node samples/todo-mini/verify.js dist/todo-mini/miniprogram

# 生成示例小程序项目（生成 miniprogram/ + preview/ + REPORT.md）
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --out dist/awalens-mini

# 本地预览（自动构建并托管 http://127.0.0.1:5173/）
./scripts/dev.ps1 -Project samples/awalens-mini -Port 5173 -Open

# 新建自己的最小项目（等价于仓库内置的 samples/hello-mini）
dotnet run --project src/Awa2Wx.Cli -- init my-app
dotnet run --project src/Awa2Wx.Cli -- dev my-app --port 5174 --open

# 逻辑回归 + 生成代码静态检查
node samples/awalens-mini/verify.js dist/awalens-mini/miniprogram
```

产物：

- `dist/awalens-mini/miniprogram/`：标准微信小程序工程，可直接导入微信开发者工具
- `dist/awalens-mini/preview/index.html`：浏览器预览（用 `wxml-shim.js` 解释执行生成的 WXML/WXSS/JS，支持 `?sample=saas&tab=table&dark=1`）
- `dist/awalens-mini/REPORT.md`：构建报告（页面统计、CSS 抽取统计、文件列表与体积）

### 用微信开发者工具查看

GUI：导入 `dist/awalens-mini/miniprogram/`，把 `project.config.json` 的 `appid` 换成本人可用的测试 AppID（或生成时直接指定）。

```powershell
# 生成时写入测试 AppID
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --out dist/awalens-mini --appid wx你的测试AppID

# CLI（需在 开发者工具 → 设置 → 安全设置 开启服务端口，并配置 token）
cli.bat open    --project dist/awalens-mini/miniprogram --token <token>
cli.bat preview --project dist/awalens-mini/miniprogram --token <token>
```

> 微信开发者工具 CLI 会校验 AppID，`touristappid` 会报「不存在此 AppID」；仓库默认仍为 `touristappid`。

### 作为 .NET Tool 安装（本地包 / Release 包）

```powershell
dotnet pack Awa2Wx.slnx -c Release -o artifacts/packages
dotnet tool install --global Awa2Wx.Cli --add-source artifacts/packages --version 0.4.0
awa2wx build samples/awalens-mini --out dist/awalens-mini
```

Release 页面同样会提供 `Awa2Wx.Cli.0.4.0.nupkg` 和 `Awa2Wx.Core.0.4.0.nupkg`，下载到同一目录后以上述 `--add-source` 方式安装即可。

### 分析现有 `.awaui`

```powershell
awa2wx analyze path/to/MainView.awaui
```

输出元素/指令/事件统计，以及 `Store.*`、`LensText.*`、lambda 等 C# 依赖信号，用于评估页面迁移成本。

## 项目配置 `awa2wx.json`

```json
{
  "name": "awalens-mini",
  "appId": "touristappid",
  "preview": true,
  "window": {
    "navigationBarTitleText": "AwaLens · 数据透视台",
    "navigationBarBackgroundColor": "#f7f4ee",
    "navigationBarTextStyle": "black",
    "backgroundColor": "#f7f4ee",
    "backgroundTextStyle": "light"
  },
  "pages": [
    {
      "name": "overview",
      "title": "AwaLens · 数据概览",
      "markup": "pages/Overview.awaui",
      "styleSheet": "styles/app.css",
      "extraClasses": ["insight-card", "tone-positive", "kind-chip", "ring-wrap", "warn"],
      "pageWxss": "styles/overview.wxss",
      "behavior": "behavior/overview.page.js",
      "runtime": "runtime/awaui-mp-runtime.js",
      "data": "data/snapshots.js"
    }
  ]
}
```

字段说明、路径约束、`behavior/data/runtime` 契约见 [docs/configuration.md](docs/configuration.md)。

## 支持范围（v0.1）

| 能力 | 状态 |
| --- | --- |
| `.awaui` 标签：`div / span / text / input / scroll-view / image / button` | ✅ |
| 指令：`@if / else if / else`、`@foreach`、`@key` | ✅ |
| 插值：`@expr`、`@(expr)`，动态 `class / style` | ✅（JS 兼容表达式子集） |
| 事件：`@onclick`、`@oninput`、`@onchange`、`@onconfirm` 等；`@onclick="Method(arg)"` 自动降级为 dataset 派发 | ✅ |
| `<AppIcon Name="..." Class="..." />` | ✅ 降级为 CSS mask 图标（内置 40+ 线性图标，源自 Lucide 造型） |
| CSS：从 AwAUI 风格样式表抽取 `:root` Token + 可达共享规则 + 引用到的 `@keyframes` | ✅ |
| **C# 逻辑 → JS**（类/record/struct/enum、集合、LINQ 子集、lambda、字符串/数学、控制流、属性/方法、页面组件自动绑定） | ✅ v0.3（受限子集；见 [docs/csharp-subset.md](docs/csharp-subset.md)） |
| C# `async/await`、定时器、HTTP / `wx.*` API 桥、完整 BCL | ❌ 计划中；遇到即明确报错 |
| 多页面输出 + 每页独立浏览器预览 | ✅（`preview/<page>/index.html` + 索引页） |
| `runtime` / `behavior` | 可选；配置 `component` 时自动生成 Page 行为（无需手写 JS） |
| 自定义组件（除 AppIcon）、Canvas/Charts | ❌ 计划中 |
| 真机（iOS / Android / Skyline）| ⏳ 尚未验证（模拟器已通过） |

完整语法与诊断规则见 [docs/supported-subset.md](docs/supported-subset.md)。

## 工作原理

```
awa2wx.json + .awaui + styleSheet + behavior/data/runtime
        │
        ├─ AwauiParser ──► Markup AST
        ├─ WxmlEmitter ──► WXML（span 智能降级为 text/view，AppIcon → view.app-icon，事件 → bindtap/dataset）
        ├─ CssTools    ──► Token 抽取 + 按可达 class 过滤规则 + keyframes
        ├─ 项目文件     ──► 复制 behavior → page.js、data → data.js、runtime → runtime/*.js
        └─ PreviewBuilder ► 同一份 WXML/WXSS/JS 的浏览器预览（wxml-shim.js + CommonJS loader）
        │
        ▼
miniprogram/（WXML/WXSS/JS/JSON）+ preview/index.html + REPORT.md
```

更详细的分层与扩展点见 [docs/architecture.md](docs/architecture.md)。

## 仓库结构

```
awa2wx/
├─ src/Awa2Wx.Core/           核心库：解析器、WXML 生成、CSS 抽取、图标库、C#→JS 编译器（CSharp/）、构建编排、脚手架、预览生成
├─ src/Awa2Wx.Cli/            `awa2wx` 命令行（build / dev / serve / init / analyze）与 .NET Tool 打包
├─ tests/Awa2Wx.Tests/        xUnit 单元 / 端到端测试（含 C#→JS 与同源一致性）
├─ samples/awalens-mini/      基于 AwaLens 的真实示例项目 + 逻辑回归脚本
├─ samples/hello-mini/        `awa2wx init` 生成的最小 starter（无 runtime / data）
├─ samples/todo-mini/         C# → JS 示例：TodoPage.cs + TodoModels.cs，无手写 JS behavior
├─ scripts/                   一键验证 + 本地预览脚本（pwsh / sh）
├─ tools/devtools-verify/     可选的微信开发者工具自动化验证（miniprogram-automator）
├─ docs/                      配置、语法子集、C# 子集、架构、路线图、截图
├─ CONTRIBUTING.md            本地复现、代码地图、贡献方向
└─ .github/                   CI、Issue / PR 模板
```

## 已知边界

- **不做完整 C# → JS 编译器**：页面行为 JS 手写；表达式仅支持 JS 兼容子集。后续会通过 Roslyn 做受限的表达式/纯函数翻译，而不是移植 BCL。
- **不是像素级还原**：WXML/WXSS 由微信 WebView/Skyline 重新排版，不共享 AwAUI 的 Flex/Grid 布局与 OpenType 文本引擎。
- **自绘能力另立后端**：Charts / DrawingSurface / DataGrid 高频交互需要 Canvas 2D 或 WXWebAssembly 方案。
- **多页预览仅首屏页面**：小程序工程本身支持多页输出，预览器 v0.1 只预览第一页面。

## 社区与参与演进

awa2wx 要走通生态，需要更多真实页面、组件映射和真机反馈一起进来。可以从这些入口开始：

- 阅读 [CONTRIBUTING.md](CONTRIBUTING.md)：本地复现命令、代码地图、贡献原则与 Good First Issues
- 提交 [Bug Report](.github/ISSUE_TEMPLATE/bug_report.yml) / [Feature Proposal](.github/ISSUE_TEMPLATE/feature_request.yml)，或直接认领 Issue
- 真实验证：`tools/devtools-verify/` 提供了可选的微信开发者工具模拟器自动化脚本（见其 [README](tools/devtools-verify/README.md)）
- 路线图：[docs/roadmap.md](docs/roadmap.md)

提交前请确认：

```powershell
./scripts/verify.ps1          # 或 sh scripts/verify.sh
```

## 许可与致谢

- 本项目代码以 **MIT License** 发布（见 [LICENSE](LICENSE)）。
- 示例来自 [AwaLens](https://github.com/mrsealhh/awa-lens)（MIT）与 [AwAUI](https://github.com/AwAUI/AwAUI)。
- 图标造型参考 [Lucide](https://lucide.dev)（ISC License）。
- 详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
