# Changelog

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

- 微信开发者工具 `2.02.2611301` 模拟器：`cli preview` 编译成功（176.6 KB）；自动化交互（Tab、搜索、示例切换、深色主题）通过，控制台 0 日志 / 0 异常
- AwaLens 示例构建：179 个元素 / 8 `@foreach` / 10 `@if` / 10 事件 / 29 AppIcon；小程序包约 187.8 KB
