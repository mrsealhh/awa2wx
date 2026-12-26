# 架构

## 1. 管线总览

```
awa2wx.json（项目配置；可选 "$schema"）
        │  Awa2WxProject.Load(strict?) -> 未知字段/语义 ConfigWarnings / ValidateProject
        ▼
页面输入（每个 page）
  ├─ markup      .awaui ──► AwauiParser ──► Markup AST
  │                              │
  │                         WxmlEmitter ──► WXML (+ CompileStats / UsedClasses)
  ├─ styleSheet  app.css ──► ClassInference（data/runtime/behavior/C# 字面量 ∩ styleSheet class）──► UsedClasses ──► CssTools.Analyze ──► TokensCss + SharedCss + Keyframes
  ├─ pageWxss    *.wxss  ──► 追加在 SharedCss 之后 ──► page.wxss
  ├─ behavior    *.js    ──► 原样复制为 page.js（附加生成头注释）
  ├─ data        *.js    ──► 可选，复制为 pages/<name>/data.js
  └─ runtime     *.js    ──► 可选，复制为 runtime/<文件名>
        │
        ▼
Phase 1  全部页面在内存完成解析/生成（失败不留半成品）
Phase 2  写 miniprogram/：app.json / app.js / app.wxss / project.config.json / sitemap.json
                       + pages/<name>/* + runtime/*
Phase 3  写 preview/：单页 → index.html；多页 → <page>/index.html × N + 索引页
                    每个预览包含 index.html / preview.css / modules.js / templates.js /
                    wxml-shim.js / preview-boot.js
Phase 4  写 REPORT.md + 返回 BuildResult
```

## 2. 代码结构

```
src/Awa2Wx.Core/
  Configuration.cs    Awa2WxProject / WindowConfig / PageConfig（awa2wx.json 模型）；未知字段检测/拼写建议/ConfigWarning/严格模式
  BuildModels.cs      BuildResult（含 ConfigWarnings / InferenceWarnings）/ PageBuildResult（含 InferredClasses）
  Models.cs           MarkupNode AST、CompileStats、Diagnostic、CompileException
  AwauiParser.cs      手写递归下降解析器（元素/属性/@if/@foreach/插值/注释）
  Expr.cs             表达式校验（黑名单 + 赋值检测）、事件参数切分
  WxmlEmitter.cs      AST → WXML；标签映射、span 降级、AppIcon、事件 dataset、wx:key 推导
  CssTools.cs         CSS 规则树解析、嵌套规则/`@media` 扁平化、Token/共享规则/keyframes 抽取、at-rule 诊断、page→body 预览转换
  ClassInference.cs   动态 class 启发式推导（JS/C# 字面量 token 提取、CSS class 选择器提取（含嵌套）、与 styleSheet 求交）
  IconLibrary.cs      CSS mask 图标集合（base64 SVG，45+ 图标，v0.14 补 AwaLens 缺失图标与静态名校验）
  ProjectAudit.cs     .awaui 静态审计（元素/指令/事件/标签/class/C# 依赖信号/迁移提示）+ JSON 报告 DTO（analyze --json）
  Import/             `awa2wx import`：ProjectImporter 扫描/筛选/骨架生成/构建尝试，ImportReport 写出 IMPORT_REPORT.md + import-manifest.json
  Scaffolding.cs      `awa2wx init` 最小 starter 模板
  CSharp/             受限 C# → JS 编译器（Roslyn 前端 + 发射器 + @code 合成 + AwAUI/Charts prelude stub + v0.14 LivePropAnalysis）
  Components.cs       自定义组件发现/命名/props 绑定（usingComponents）
  TemplateAssets.cs   读取内嵌模板资源
  Templates/          csharp-runtime.js / wxml-shim.js / preview-boot.js / awa2wx-canvas.js / awa-chart.* / TemplateLowering.cs
  Awa2WxCompiler.cs   配置校验、组件发现、模板 lowering、C# 编译、两阶段构建、多页面/组件/预览打包、报告生成

src/Awa2Wx.Cli/
  Program.cs          awa2wx build / dev / serve / init / import / analyze / inspect；--strict / --json；PackAsTool = awa2wx
  PreviewServer.cs    零依赖 TcpListener 静态预览服务器（127.0.0.1 only）

schema/awa2wx.schema.json   awa2wx.json JSON Schema（draft 2020-12），编辑器校验/补全

tests/Awa2Wx.Tests/   解析、生成、CSS/表达式（含 v0.12 嵌套 CSS 与 `@media`）、C#→JS（v0.9 语法/BCL 对齐 + v0.10 out/元组/State shim + v0.13 正确性门禁/重载/静态惰性初始化 + v0.14 live binding/State 刷新）、模板 lowering（M3 + v0.13 嵌套引号/Store 包装 + v0.14 双击/Charts 标签）、BCL/out/JSON/Guid/HashSet/Enum/DateTimeOffset/DateOnly/Sorted*、Chart（v0.14 AwAUI.Charts 模型/多序列/环形）、组件（M3 + v0.14 活对象 prop）、真实 AwaLens.Core/LensStore/FilterBar parity、原生 WXML 容器标签（PR #12）、动态 class 推导（v0.12）、图标/事件（v0.14）、capabilities、配置 DX、import 与端到端构建测试（205 个）

samples/awalens-mini/
  awa2wx.json
  pages/Overview.awaui      取自 AwaLens MainView 的移动端 Overview 改编
  styles/app.css            来自 AwaLens 的真实样式表（用于 Token / 共享规则抽取）
  styles/overview.wxss      移动端覆盖与 mp-* 组件样式
  logic/LensModels.cs       C# 视图模型
  logic/OverviewPage.cs     C# 页面控制器（状态/事件/表格/LINQ）
  logic/SnapshotData.cs     由 AwaLens.Core 示例数据生成的强类型 C# 数据
  verify.js                 Node 逻辑回归脚本（执行生成的 C# → JS 页面）
```

## 3. 关键设计决策

### 3.1 为什么是「编译到 WXML/WXSS/JS」而不是移植 AwAUI 运行时

- AwAUI 是纯 C# 自绘引擎（CSS 引擎 + Flex/Grid + OpenType + DisplayList + GPU/软件光栅）。小程序逻辑层是受限 JS 运行时，视图层是另一套 WebView/Skyline 渲染，无法直接承载 C# 运行时或自绘管线。
- NativeAOT 二进制不能在小程序加载；WASM 虽可用 `WXWebAssembly`，但包体、内存、线程与视图接入都不适合作为完整 UI 运行时。
- 因此把 `.awaui` 当作**声明式中间语言**，直接生成小程序原生文件，是最可控的演进路径。

### 3.2 两阶段构建

- Phase 1 只做读取/解析/生成到内存，所有 `CompileException` 在写盘前抛出，避免旧的 `miniprogram/` 被清空后留下半成品。
- Phase 2+ 只清理输出目录下自己的 `miniprogram/` 与 `preview/`，不破坏同目录用户文件（例如截图）。

### 3.3 AST 与迭代器

- `AwauiParser` 是一个小型手写解析器，刻意不依赖 XML DOM 或 Razor：`.awaui` 的属性值允许 `@(...)` 内嵌任意 JS 表达式与引号，标准 XML 解析器不适用。
- 空白文本节点在解析阶段丢弃；`AwauiParser` 不尝试解析 `@code`，而是明确报错。
- `Expr.Validate` 只做**保守黑名单**：允许 JS 表达式，拒绝 lambda、`new`、`Store.*`、赋值等；真正的 JS 语法/语义校验由后续 Roslyn/JS 工具承担（见路线图）。
- `WxmlEmitter` 的 `span` 智能降级是为了遵守 WXML `<text>` 只能包含文本的限制：空 span（装饰点/柱条）与含元素子节点的 span 统一输出 `<view>`，纯文本 span 输出 `<text>`。

### 3.4 事件与 `__event`

- 没有参数的事件直接 `bindtap="Method"`（零中间层）。
- 带参数的事件生成 `bindtap="__event" data-evt="Method" data-arg0="{{...}}"`；`__event` 由 behavior 提供，负责从 `data-*` 组装事件对象并分派。这避免为每个事件生成一个专用包装函数，也减少了 WXML 体积。
- 最多支持 4 个参数（`arg0..arg3`），参数必须是 JS 兼容表达式。

### 3.5 CSS 抽取

- `CssTools` 递归解析 CSS 规则树（逐字符扫描并处理字符串、括号、注释），不依赖第三方 CSS 解析器；支持任意深度嵌套样式规则、嵌套/顶层 `@media`，再扁平化为标准 WXSS 选择器（`&` 展开、多选择器笛卡尔积、嵌套 `@media` 声明归属外层选择器）。`@keyframes` 保持原始文本。
- Token 规则（所有直接声明都是 CSS 自定义属性的顶层规则，如 `:root` / `.lens-root` / `.root.dark`）单独抽取到 `app.wxss`，`:root` 改写为 `page`；共享规则（含扁平化后的嵌套规则与 `@media` 内规则）按 class 命中过滤，媒体块无命中规则则整体丢弃；`@keyframes` 按保留规则（含媒体块内规则）的动画名引用保留并提升输出。
- 不支持的 at-rule（`@import`/`@theme`/`@supports`/`@layer`/`@container` 等）安全跳过并记录 `CssAnalysis.Diagnostics`（`css-unsupported-at-rule`），构建报告 `REPORT.md` 输出 `## CSS diagnostics` 章节，不静默丢失。
- 为什么不直接复制整份 `app.css`：AwAUI 样式表包含 Tailwind 指令、桌面布局、hover/scrollbar、媒体查询等，直接给 WXSS 会引入无关体积与行为差异；按可达 class 抽取让设计系统可复用且体积可控。

### 3.6 预览器

- 预览不是另一份实现：它加载生成的 `overview.wxml`（序列化进 `templates.js`）、`overview.wxss`（`page` → `body` 后写入 `preview.css`）与生成的 JS 模块（`modules.js` 内置 CommonJS loader）。
- `wxml-shim.js` 用浏览器 DOM 解释 WXML 子集：
  - `block` 透明渲染；`wx:for` 构造子作用域（支持自定义 `wx:for-item` / `wx:for-index`）；`wx:if/elif/else` 维护兄弟链状态；
  - 属性/文本插值用 `new Function('__scope', 'with (__scope) { return (...) }')` 求值并缓存；
  - `bindtap` / `bindinput` 映射到 DOM 事件，构造 `currentTarget.dataset` 与 `detail`；`data-*` 按 WXML 规则转 camelCase；
  - `Page()` / `setData()` 由 shim 提供；每次 `setData` 轻量整体重绘，并保留焦点与输入选区（仅预览用）。
- 预览的启动参数（`?sample=saas&tab=table&dark=1`）由 `preview-boot.js` 读取并通过行为方法注入初始状态，便于截图与调试。

### 3.7 图标库

- `IconLibrary` 内置 45+ 图标的手写/改编 SVG 路径（造型参考 Lucide，ISC），以 base64 data-URI 写进 WXSS `mask-image`，通过 `background-color: currentColor` 继承文字颜色。v0.14 补 `arrow-down-right`/`arrow-up-right`/`edit`/`more`/`sort`/`trash`，静态 `<AppIcon Name="...">` 未知名称编译期报错。
- 选择 mask 而不是 iconfont/PNG：无需额外字体与图片资源、任意颜色、单一 CSS 文件；风险是 Skyline / 低版本 WebView 的支持度需要真机验证（模拟器已通过）。
- v0.14 图表：`AwAUI.Prelude` 提供 `AwAUI.Color`/`PieSlice`/`ChartSeries`/`ChartPoint`/`ChartPadding` 语义与运行时 `chartsApi` helper；`WxmlEmitter` 将 `<PieChart>/<LineChart>/<BarChart>` 降级到同一 `awa-chart`（`awa-chart.js`/`wxml-shim.js` 透传 slices/series/xLabels/categories/kind=donut 等，`awa2wx-canvas.js` 保持旧 payload 兼容并新增多序列/环形/圆角/值标签/padding）。

### 3.8 模板内嵌

- 运行时需要随 NuGet 发布的预览模板（`index.html`、`wxml-shim.js`、`preview-boot.js`）作为 `EmbeddedResource` 打进 `Awa2Wx.Core`，`LogicalName = Awa2Wx.Templates.<file>`，CLI 无需依赖源码树路径。
- 预览 boot 的页面模块路径与 HTML 标题在构建时以占位符替换。

### 3.9 C# → JS 编译（v0.3）

```
csharp.sources (.cs)
   │  Roslyn ParseText + CSharpCompilation（TPA 引用，无需 NuGet 依赖声明）
   │    ├─ 语法/语义错误 → CompileException（带 file:line）
   ▼
CSharpEmitter（限制子集）
   ├─ 类型：class / record / struct / static class / enum；JS 类 + 静态元数据
   │    Class.__view    = ["PublicProp", ...]       // 视图成员（public 实例可读成员）
   │    Class.__methods = { "Add": [], "Toggle": ["int"], ... }
   ├─ 表达式：语义模型识别 string 拼接/整数除法/ToString/LINQ 扩展/BCL 静态方法
   │          → __cs.cat / __cs.idiv / __cs.linq.* / __cs.math.* / __cs.s(...)
   └─ 输出 generated/csharp.js（CommonJS，require("./runtime/awa2wx-runtime.js")）
   │
   ├─ runtime/awa2wx-runtime.js：List / Dictionary / LINQ / 字符串 / Math / 格式 / toPlain / chartsApi
   │      + v0.14 State<T> 访问器/订阅/批处理 + host 级读取依赖刷新
   │      + createPage(component) + syncPage()（顶层 JSON diff → setData）+ live prop 解析
   │      + @ondblclick 双击包装（__awa2wx_dblclick）
   │
   └─ 页面 component 模式：
         pages/<name>/<name>.js = Page(__rt.createPage(new __types["Ns.Component"]()))
         public 方法 → Page 同名包装方法（input 事件可自动取 e.detail.value）
         带参 @onclick → __event 按 __methods 参数类型转换 dataset 后派发
         每次事件后 syncPage() 读取 __view 成员 → toPlain → 仅 setData 变化字段
```

- `async`/`await` 直接映射 JS 异步函数；`Task.Delay/FromResult/CompletedTask` 映射运行时 `__cs.Task`；`Task` 返回的组件方法由 `invokeComponent()` 在 Promise 完成后再次 `syncPage()`。
- 编译时自动注入轻量 prelude（`namespace Awa2Wx { public static class Wx { ... } }`），`Wx.ShowToast/SetStorage/GetStorage/...` 调用会发射为 `__cs.wx.*`：
  - 小程序中调用真实 `wx.*`（Promise 包装）
  - 浏览器预览 / Node 中回退到内存存储、console、`confirm` 等模拟实现
- 预览器把 `generated/csharp.js` 与 `runtime/awa2wx-runtime.js` 一起打进 `preview/modules.js`，因此浏览器预览与小程序共用同一份 C# 编译产物。
- 真实示例 `samples/awalens-mini` 的 C# 数据（`logic/SnapshotData.cs`，175KB）由 `tools/snapshot-to-cs/snapshot_to_csharp.py` 从 AwaLens.Core 快照生成；`CSharpEmitter` 对大型对象/集合初始化器走语法快路径，整个 C# 编译约 1.4s。
- 受限语法、BCL 子集与语义差异见 [csharp-subset.md](csharp-subset.md)。不支持项在编译期失败，不生成“看似可用”的错误代码。

## 4. 扩展点（面向演进）

| 扩展点 | 位置 | 计划 |
| --- | --- | --- |
| 语法/语义前端 | `AwauiParser` / `Expr` | 将 `.awaui` 模板表达式也交给 Roslyn 语义模型（当前模板表达式仍为 JS 兼容子集） |
| C# → JS | `CSharp/CSharpTranspiler.cs` / `CSharpEmitter.cs` / `LivePropAnalysis.cs` | 扩展 BCL、`async/await`、WX API 桥、方法重载分派（v0.13 参数个数分派）、v0.14 源类型 live prop 元数据、泛型/接口支持 |
| 组件/模板复用 | `Awa2WxCompiler.DiscoverComponents` / `WxmlEmitter` 组件注册表 / `Templates/ComponentEventLowering.cs` / `csharp-runtime.js createComponent` / `wxml-shim.js` 组件实例运行时 | 自定义组件（props/事件/slot+children/事件 lambda 包装/有状态预览）+ v0.14 live 对象 prop（简单 owner 路径）、`State<T>` 跨 host 刷新、`@ondblclick`；待后续：非简单路径 live、ref/out prop、组件 CSS 动态 class、真机多实例验证 |
| CSS 处理 | `CssTools.Analyze` | 嵌套规则与 `@media` 已完成（v0.12，Issue #4）；`rpx` 转换、更多 CSS 兼容诊断待做 |
| 数据与样式推断 | `ClassInference` / `Awa2WxCompiler` | v0.12 已实现页面动态 class 字面量推导（JS/C#/@code ∩ styleSheet class，`InferredClasses`/`InferenceWarnings`）；后续：跨表达式拼接/模板片段推导与更多源 |
| 多页与预览 | `Awa2WxCompiler` | 每页独立 preview；共享 layout/app 级样式 |
| 自绘/Gesture | 新增 `Awa2Wx.Canvas` 层 | Canvas 2D 桥、DisplayList 序列化、WXS 手势 |
| DevTools 验证 | 独立脚本（可选依赖 `miniprogram-automator`） | CI 内跑模拟器截图/断言门禁 |
| 包发布 | `Awa2Wx.Cli` / `Awa2Wx.Core` | NuGet.org 发布、GitHub Action 发布 |

## 5. 已知风险

| 风险 | 说明 | 缓解 |
| --- | --- | --- |
| 布局/字体不一致 | 微信渲染引擎与 AwAUI 布局/OpenType 不同 | 语义/设计系统一致而非像素一致；以真实模拟器截图回归 |
| WXML `<text>` 限制 | 元素不能嵌在 `<text>` 中 | Emitter 对 span 做智能降级；生成前统计/测试覆盖 |
| CSS 变量与 mask | Skyline / 低版本基础库支持差异 | 已在 WebView 模拟器验证；真机门禁待补，可替换 PNG/iconfont |
| C# 逻辑不可复用 | v0.1 不翻译 C# | 明确报错；行为手写 JS；后续 Roslyn 受限转译 |
| 预览与小程序差异 | shim 只解释子集且会整体重绘；自定义组件实例按节点路径持久化（状态保留）但 `triggerEvent` 不模拟冒泡、`wx:for` 重排可能复用错位 | 定位为开发辅助；以 DevTools / 真机验收为准 |
| 包体增长 | 大量数据/样式/图标会膨胀主包 | 构建报告展示体积；后续分包与按需注入 |
