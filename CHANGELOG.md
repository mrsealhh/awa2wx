# Changelog

## 0.2.0 — 2026-12-25

面向本地复现与社区生态的迭代。

### Added

- `awa2wx init <dir>`：生成最小可运行 starter（现在仓库内置 `samples/hello-mini`）
- `awa2wx dev` / `awa2wx serve`：零依赖本地静态预览服务器（`TcpListener`，无需管理员 / URL ACL），支持 `--port`、`--open`
- 通用 CSS Token 抽取：任意「只含自定义属性」的顶层规则都进入 `app.wxss`（不再只识别 AwAUI 固定类名），支持 starter 的 `.root.dark` 等自定义主题写法
- 多页面预览：多页面工程自动输出 `preview/<page>/index.html` 与索引页 `preview/index.html`
- `runtime` 配置改为可选；无 runtime 的最小页面可直接运行
- `scripts/verify.ps1` / `scripts/verify.sh`（本地与 CI 共用的一键验证脚本）
- `scripts/dev.ps1` 本地预览启动脚本
- `tools/devtools-verify/`：可选的微信开发者工具模拟器自动化验证脚本（`miniprogram-automator`，scenarios: `basic` / `awalens`）
- 社区协作基础设施：`CONTRIBUTING.md`、Issue 模板、PR 模板

### Changed

- 版本号升级至 0.2.0
- CI 改为直接执行 `scripts/verify.sh` 并上传 `.nupkg` 与示例构建产物

### Verified

- 29 个 xUnit 测试通过
- `samples/awalens-mini` 与 `samples/hello-mini` 端到端构建通过；AwaLens 示例 Node 逻辑回归通过
- 独立版 CLI 在微信开发者工具 `2.02.2611301` 上 `cli preview` 编译成功（176.6 KB）

## 0.1.0 — 2026-12-25

首个独立发布版本：把 AwaLens 路线验证 PoC 抽取为通用 `awa2wx` 编译器项目。

### Added

- `Awa2Wx.Core`：`.awaui` 子集解析、WXML 生成、CSS Token/共享规则/keyframes 抽取、内置 CSS mask 图标库、项目构建与报告生成
- `Awa2Wx.Cli`（`awa2wx`）：`build` / `analyze` / `version` / `help`，可打包为 .NET Tool
- `awa2wx.json` 项目配置：多页面、样式表、`extraClasses`、页面 WXSS、behavior / runtime / data
- 浏览器预览（复用生成的 WXML/WXSS/JS，内置 CommonJS loader 与 WXML shim）
- 示例 `samples/awalens-mini`：基于 AwaLens 的真实页面、样式、数据与手写 behavior
- 27 个 xUnit 测试 + Node 示例回归脚本
- GitHub Actions CI 与 v0.1.0 Release 包（`Awa2Wx.Core.0.1.0.nupkg`、`Awa2Wx.Cli.0.1.0.nupkg`）

### Verified

- 微信开发者工具 `2.02.2611301` 模拟器：`cli preview` 编译成功（176.5 KB）；自动化交互（Tab、搜索、示例切换、深色主题）通过，控制台 0 日志 / 0 异常
- AwaLens 示例构建：179 个元素 / 8 `@foreach` / 10 `@if` / 10 事件 / 29 AppIcon；小程序包约 187.8 KB
