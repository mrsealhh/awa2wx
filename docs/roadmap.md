# 路线图

## v0.1.0 — 路线验证与独立工具（当前）

- [x] 抽取独立仓库 `awa2wx`（Core 库 + `awa2wx` CLI + .NET Tool 打包）
- [x] `.awaui` 子集解析：元素/属性、`@if/@foreach`、JS 兼容表达式、事件、`<AppIcon>`
- [x] WXML 生成：标签映射、`span` 智能降级、`wx:if/elif/else`、`wx:for` + `wx:key`、事件 dataset 派发
- [x] CSS 抽取：`:root`/深色 Token、按可达 class 过滤共享规则、保留引用 `@keyframes`
- [x] 项目配置 `awa2wx.json`、路径安全校验、两阶段构建
- [x] 浏览器预览（复用生成代码，支持 URL 状态参数）
- [x] `awa2wx analyze` 静态审计
- [x] 27 个 xUnit 测试 + AwaLens 示例 Node 逻辑回归
- [x] 微信开发者工具真实模拟器验证（CLI preview 编译 + automator 交互，0 异常）
- [x] GitHub Actions CI、GitHub Release v0.1.0

## v0.2 — 工程化与多页（当前版本）

主题：让工具适用于真实项目，而不是单个演示页。

- [x] `awa2wx init` 最小 starter + 仓库内置 `samples/hello-mini`（无 runtime/data 也能跑）
- [x] `awa2wx dev` / `awa2wx serve` 零依赖本地预览服务器
- [x] 多页面独立预览（`preview/<page>/index.html` + 索引页）
- [x] 通用 CSS Token 抽取（所有仅含自定义属性的顶层规则，不再写死 AwAUI 类名）
- [x] `runtime` 配置可选
- [x] `scripts/verify.ps1` / `scripts/verify.sh` 本地与 CI 共用一键复现；`scripts/dev.ps1`
- [x] DevTools 自动化脚本（`tools/devtools-verify/`，可选依赖 `miniprogram-automator`）
- [x] GitHub Action 产出 `.nupkg` + 示例构建 artifact
- [x] 社区基础设施：`CONTRIBUTING.md`、Issue / PR 模板、初始 Good First Issues
- [ ] `awa2wx.json` JSON Schema（`$schema` 支持）+ 配置校验诊断
- [ ] 行列级诊断（`file:line:col`）、警告分级、`--strict` 模式
- [ ] 更多标签/属性：`textarea`、`form`、`label`、`swiper`、`picker`、`rich-text`、条件 class 简写
- [ ] 自定义组件 v0：`usingComponents` 映射 + 模板 partial（`<FilterBar />` 形式保留为小程序组件）
- [ ] 多 `styleSheet` 合并/去重；`rpx` 单位转换选项
- [ ] 从 `data.js` / runtime 自动推导动态 class（弱化 `extraClasses`）
- [ ] NuGet.org 正式发布 `Awa2Wx.Core` / `Awa2Wx.Cli`

## v0.3 — 受限 C# 前端（Roslyn）

主题：降低 `.awaui` 迁移成本，但不做完整 C# 运行时。

- [ ] 用 Roslyn 解析 `.awaui` 中的 C# 表达式，支持 `string.IsNullOrEmpty` 等少量安全帮助方法映射
- [ ] 纯函数 / 计算属性子集转译为 JS（无反射、无 async、无泛型集合依赖）
- [ ] `@code` 中简单状态字段 + 事件方法（仅基础类型/字符串/数组）生成 JS behavior 骨架
- [ ] 复杂逻辑明确诊断并提示手写 JS（保持边界清晰）
- [ ] 与 AwAUI 源生成器共享语义模型（可选）

## v0.4 — 自绘与高频交互（Canvas 桥）

主题：覆盖 Charts、DrawingSurface、趋势缩放等桌面端能力。

- [ ] `<canvas type="2d">` 运行时桥：分辨率/DPR、局部重绘、触摸事件转发
- [ ] DisplayList / 绘制指令序列化协议（C# 侧或 JS 侧重绘）
- [ ] Charts（折线/柱状/环形）小程序 2D 实现，支持 tooltip / 缩放 / 平移
- [ ] 高频交互用 WXS 处理手势 / 滚动，避免每帧 `setData`
- [ ] 大列表/数据表格虚拟滚动方案（`scroll-view`/自定义 recycle）
- [ ] 评估 `WXWebAssembly` 承载纯计算/光栅模块的分包策略与体积门禁

## v0.5 — 真机矩阵与产品化

- [ ] iOS / Android 真机（WebView + Skyline）兼容性矩阵与 golden 截图回归
- [ ] 基础库版本兼容策略、降级样式（CSS mask → PNG/iconfont）
- [ ] 性能预算：启动时间、setData 大小/频次、主包/分包体积
- [ ] 模板市场 / 组件库（Shadcn-like 小程序原生组件集）
- [ ] 文档站与示例集（Todo、Dashboard、表单、趋势图）
- [ ] 稳定版 v1.0 语义版本与迁移指南

## 非目标（明确不做）

- 不把 .NET / NativeAOT 二进制或完整 AwAUI C# 运行时放进小程序
- 不追求 AwAUI 与小程序像素级一致（两套渲染引擎）
- 不把 AwAUI 的完整 CSS/Tailwind 运行时搬进 WXSS；只做可静态抽取的子集
- 不承诺无需改写的全量 MainView 一键迁移（业务逻辑与自绘组件必须显式适配）

## 演进原则

1. **构建期静态化优先**：能在编译期确定的就不放进运行时；`setData` 负载与包体积作为一级指标。
2. **边界显式**：不支持的语法/能力直接报错，不用“沉默降级”换取虚假兼容。
3. **真实验证**：每个里程碑至少在微信开发者工具模拟器跑通，能用真机就补真机；截图/日志纳入回归。
4. **可组合架构**：Core 只依赖 BCL；解析、CSS、预览、图标各自独立，便于后续替换前端与增加 Canvas 后端。
