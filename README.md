# awa2wx

**awa2wx** 是一个独立的编译器项目：把 AwAUI 的 `.awaui` 声明式组件子集编译为**微信小程序原生 WXML / WXSS / JS / JSON**，并附带一个复用同一份生成代码的浏览器预览与构建报告。

> 不是 WebView 套壳，也不是把 AwAUI C# 运行时搬进小程序。awa2wx 走的是「编译期代码生成」路线：AwAUI 负责设计语言与组件写法，微信小程序负责视图渲染；业务逻辑暂由手写 JS behavior 承担。

本项目从 [awa-lens](https://github.com/mrsealhh/awa-lens) 的路线验证分支 `spike/awaui-miniprogram-demo` 沉淀而来，已独立成仓持续演进。

[![CI](https://github.com/mrsealhh/awa2wx/actions/workflows/ci.yml/badge.svg)](https://github.com/mrsealhh/awa2wx/actions/workflows/ci.yml)

## 当前状态：v0.1.0（实验性）

已通过真实验证：

- **27 个单元测试**（解析器 / WXML 生成 / 表达式校验 / CSS 抽取 / 端到端构建）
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

## 快速开始

环境要求：

- .NET SDK **10.0+**（仓库目标是 `net10.0`）
- Node.js 18+（仅用于示例逻辑回归，可选）
- 微信开发者工具（真实模拟器 / 真机预览，可选）

```powershell
# 1. 构建示例小程序项目（生成 miniprogram/ + preview/ + REPORT.md）
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --out dist/awalens-mini

# 2. 逻辑回归 + 生成代码静态检查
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
dotnet tool install --global Awa2Wx.Cli --add-source artifacts/packages --version 0.1.0
awa2wx build samples/awalens-mini --out dist/awalens-mini
```

Release 页面同样会提供 `Awa2Wx.Cli.0.1.0.nupkg` 和 `Awa2Wx.Core.0.1.0.nupkg`，下载到同一目录后以上述 `--add-source` 方式安装即可。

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
| `@code` / lambda / `Store.*` 等 C# 逻辑 | ❌ 编译期明确报错；行为写在 JS behavior |
| 自定义组件（除 AppIcon）、Canvas/Charts、多页预览 | ❌ 计划中 |
| 真机（iOS / Android / Skyline）| ⏳ 尚未验证 |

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
├─ src/Awa2Wx.Core/       核心库：解析器、WXML 生成、CSS 抽取、图标库、构建编排、预览生成
├─ src/Awa2Wx.Cli/        `awa2wx` 命令行与 .NET Tool 打包
├─ tests/Awa2Wx.Tests/    xUnit 单元 / 端到端测试
├─ samples/awalens-mini/  基于 AwaLens 的真实示例项目 + 逻辑回归脚本
├─ docs/                  配置、语法子集、架构、路线图、截图
└─ .github/workflows/ci.yml
```

## 已知边界

- **不做完整 C# → JS 编译器**：页面行为 JS 手写；表达式仅支持 JS 兼容子集。后续会通过 Roslyn 做受限的表达式/纯函数翻译，而不是移植 BCL。
- **不是像素级还原**：WXML/WXSS 由微信 WebView/Skyline 重新排版，不共享 AwAUI 的 Flex/Grid 布局与 OpenType 文本引擎。
- **自绘能力另立后端**：Charts / DrawingSurface / DataGrid 高频交互需要 Canvas 2D 或 WXWebAssembly 方案。
- **多页预览仅首屏页面**：小程序工程本身支持多页输出，预览器 v0.1 只预览第一页面。

## 参与演进

欢迎以 Issue / PR 参与。路线图见 [docs/roadmap.md](docs/roadmap.md)；提交前请确认：

```powershell
dotnet test Awa2Wx.slnx
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --out dist/awalens-mini
node samples/awalens-mini/verify.js dist/awalens-mini/miniprogram
```

## 许可与致谢

- 本项目代码以 **MIT License** 发布（见 [LICENSE](LICENSE)）。
- 示例来自 [AwaLens](https://github.com/mrsealhh/awa-lens)（MIT）与 [AwAUI](https://github.com/AwAUI/AwAUI)。
- 图标造型参考 [Lucide](https://lucide.dev)（ISC License）。
- 详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
