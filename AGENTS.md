# AGENTS.md — awa2wx 项目入口（人类 + AI 协作者）

> **先读这一页**。目标：用最短上下文让 Agent 能定位代码、做修改、跑验证、不破坏边界。
> 仓库：`awa2wx`（AwAUI `.awaui` + C# → 微信小程序 WXML/WXSS/JS/JSON）。当前版本 `0.14.0`。

## 1. 一句话与成功标准

- 输入：一个项目目录，含 `awa2wx.json`、`.awaui`、可选 `app.css`/WXSS、JS behavior 或 **C# 组件**（`csharp.sources` + `component`）。
- 输出：`miniprogram/`（标准小程序工程）、`preview/`（浏览器预览，同一份生成代码）、`REPORT.md`。
- 成功标准：**本地可复现**（`scripts/verify.ps1|sh` 全绿）、**不支持的东西明确 `CompileException`**、**真实微信开发者工具可验证**，不是“AI 重写一份 JS”。

## 2. 一键命令（改动前先跑基线）

```powershell
# 仓库根目录；Windows
./scripts/verify.ps1                      # restore/build/test/pack + 9 示例 + Node 回归
./scripts/dev.ps1 -Project samples/awalens-mini -Port 5173 -Open

# Linux/macOS/Git Bash
sh scripts/verify.sh

# 仅跑单测
dotnet test Awa2Wx.slnx -c Release

# 构建单个示例
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --out artifacts/sample
node samples/awalens-mini/verify.js artifacts/sample/miniprogram

# 配置/审计辅助（v0.8 DX）
dotnet run --project src/Awa2Wx.Cli -- inspect samples/awalens-mini --json
dotnet run --project src/Awa2Wx.Cli -- analyze --json samples/awalens-mini/pages/Overview.awaui
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --strict --out artifacts/sample-strict
```

可选真实验证（需微信开发者工具 + 测试 AppID + CLI token，见 `tools/devtools-verify/README.md`）：

```powershell
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --out dist/awalens-mini --appid wx你的测试AppID
cli.bat auto --project dist/awalens-mini/miniprogram --auto-port 9424 --token <token> --lang zh
cd tools/devtools-verify; node verify.mjs --ws ws://127.0.0.1:9424 --scenario awalens --out ../../artifacts/devtools
# scenarios: basic | awalens | todo | notes | pigdesk（pigdesk 构建 samples/pigdesk-mini）
```

> 开发者工具 CLI 会校验 AppID，`touristappid` 会报「不存在此 AppID」。CLI token / 密钥**不要**提交进仓库。

## 3. 代码地图

| 路径 | 职责 | 改动时优先看 |
| --- | --- | --- |
| `src/Awa2Wx.Core/Configuration.cs` | `awa2wx.json` 模型、`$schema` 忽略、未知字段检测（JSON path + 拼写建议）、语义警告、`Load(dir, strict)` | `Awa2WxProject.Load`、`CollectUnknownPropertyWarnings` |
| `src/Awa2Wx.Core/Capabilities.cs` | 能力 profile（target/overrides/warnings）、`capabilities.json` manifest、usage 记录、mapped/degraded/rejected 定义 | `CapabilityProfile`、`CapabilityIds`、`CapabilityUsage` |
| `src/Awa2Wx.Core/Awa2WxCompiler.cs` | 构建编排：配置校验/警告透传、自定义组件发现/编译、C# 编译、WXML/WXSS/JS 写出、多页预览、报告（含 Config warnings） | `Build(..., strict)`、`DiscoverComponents`、`GenerateComponentBehavior`、`EmitPreviewPage` |
| `src/Awa2Wx.Core/Components.cs` | 自定义组件命名（kebab/lowerCamel）、`ComponentBinding`/props 绑定与 `ComponentSlotInfo` slot 分析 | `ComponentNaming`、`ComponentBinding`、`ComponentSlotInfo.Analyze` |
| `src/Awa2Wx.Core/AwauiParser.cs` | `.awaui` 子集 AST 解析 | 元素/属性/`@if`/`@foreach`/插值 |
| `src/Awa2Wx.Core/WxmlEmitter.cs` | AST → WXML；`span` 降级、事件、`wx:key`、AppIcon | `EmitElement`、`EmitEvent`、`DeriveKey` |
| `src/Awa2Wx.Core/Expr.cs` | 模板表达式黑名单 + 赋值检测 + 事件参数切分 | `Validate` |
| `src/Awa2Wx.Core/CssTools.cs` | CSS 顶层规则解析、Token（纯自定义属性规则）、可达规则、keyframes | `Analyze`、`IsTokenRule` |
| `src/Awa2Wx.Core/ClassInference.cs` | v0.12 动态 class 推导：从 data/runtime/behavior JS 与组件页 C#/@code 字面量提取空白分隔 class token，与 `styleSheet` class 选择器（含嵌套规则）求交（不改 `CssTools`） | `ExtractJavaScriptClasses`、`ExtractCSharpClasses`、`ExtractStyleSheetClasses`、`InferClasses` |
| `src/Awa2Wx.Core/CSharp/LivePropAnalysis.cs` / `Components.cs` | v0.14 live prop 分析：源类型组件属性，识别 owner 简单路径（`Store`/`Store.Sub`/`@Store`）、生成 live token、约束普通字符串不被误判 | `Analyze`、`ComponentBinding`、live token 前缀 |
| `src/Awa2Wx.Core/CSharp/CSharpTranspiler.cs` | Roslyn 编译、prelude（`Wx`/AwAUI 桩）、类型元数据 `__view`/`__props`（含 live 标记）/`__methods`/`__bindings`、诊断（mapped line） | `PreludeSource`、`BuildMetadata`、`CollectProps` |
| `src/Awa2Wx.Core/CSharp/CSharpEmitter.cs` | C# AST → JS（类/语句/表达式/模式/BCL/`out`/LINQ/Task/Wx/TriggerEvent 映射） | `EmitClass`、`EmitInvocation`、`EmitObjectCreation`（性能快路径！） |
| `src/Awa2Wx.Core/CSharp/MarkupCSharpSynthesizer.cs` | `@code` 块 → 带 `#line` 的 partial class 源 + `[State]` 属性包装源 | `Synthesize` |
| `src/Awa2Wx.Core/CSharp/AwauiPrelude.cs` / `AwAUI.Prelude` 逻辑 | `AwAUI.StateAttribute`、`InputEvent`、`AwAUI.UI.Component`、`AwAUI.UI.State<T>`/`Reactive`/`PreferencesStore`、v0.14 `AwAUI.Color` 与 `AwAUI.Charts`（`PieSlice`/`ChartSeries`/`ChartPoint`/`ChartPadding`）stub | 只做语义编译，不生成 JS；运行时经 `CSharpEmitter` 映射到 `__cs` |
| `src/Awa2Wx.Core/Templates/TemplateLowering.cs` | 模板 C# 表达式/条件/循环包装/事件 lambda → 生成 `__tpl_*`/`__loop_N` 源 + lowered AST（支持嵌套循环、模式绑定、内联 `@{}`、块 lambda） | 模板模式、Roslyn probe、`.awaui:line` 报错 |
| `src/Awa2Wx.Core/Templates/ComponentEventLowering.cs` | 自定义组件事件 lambda/带参调用 → 生成 `__evt_cN(...)` 包装（`__bindings` 注册、`<markup>.evt.g.cs`）；`ComponentEventDetailResolver` 扫描子组件 `TriggerEvent("evt", payload)` 解析 detail 类型 | 组件事件包装（零参/async/带参）、类型推断、`partial` 要求、错误诊断 |
| `src/Awa2Wx.Core/Templates/ComponentEventLowering.cs` | 自定义组件标签上的 `@on<event>` 零参 lambda / 带参调用 → 父组件 `__evt_cN()` 包装（`<markup>.evt.g.cs`，走 `__bindings`）；在 TemplateLowering 之前运行 | C# probe、partial 校验、`.awaui:line` 报错 |
| `src/Awa2Wx.Core/Templates/csharp-runtime.js` | C# JS 运行时：`List`/`Dictionary`/LINQ/`CsString`/Math/`Task`/`wx`/`platform`/`createPage`/`createComponent`（每实例隔离、live prop 解析、State 订阅与跨 host 刷新、`__awa2wx_dblclick` 双击包装）/`emit`/`syncPage`；`chartsApi`（v0.14 颜色/饼片/系列/点/padding）与能力桥接 | `createPage`、`createComponent`、`State`、`includeLiveProps`/live 解析、`syncPage`、`chartsApi` |
| `src/Awa2Wx.Core/Templates/wxml-shim.js` | 浏览器预览版 WXML 解释器（`wx:if/for`、`{{}}`、`bindtap/bindinput`）+ 有状态自定义组件运行时（`Component()`、实例表、props observer、slot/命名 slot、`triggerEvent`、`__owner`/`selectOwnerComponent()` 活对象关联与 State 刷新）；无预览定义时回退占位 | 仅预览用，非小程序运行时 |
| `src/Awa2Wx.Core/Templates/awa2wx-canvas.js` | 纯 Canvas 2D 图表渲染器：`render/hitTest/tooltipText/drawTooltip/normalize/computeLayout`；v0.14 `Slices`/`Series.Points`/rings/padding/grid/value labels/corner radius 向后兼容 | 仅渲染逻辑，勿在组件/预览重复实现 |
| `src/Awa2Wx.Core/Templates/awa-chart.{js,wxml,wxss,json}` | `<Chart>` 与 v0.14 `<PieChart>/<LineChart>/<BarChart>` 生成的 `awa-chart` 组件模板（`createSelectorQuery` + DPR + tooltip） | 组件属性 `chartData/height/kind/showLegend` + v0.14 透传属性 |
| `src/Awa2Wx.Core/Templates/preview-boot.js` | 预览启动（加载页面模块 + shim） | 占位符 `__PAGE_MODULE__` |
| `src/Awa2Wx.Core/Scaffolding.cs` | `awa2wx init` starter 模板（JS 模式与 `--csharp` 组件模式） | 修改 starter 后同步 `samples/hello-mini` 可重生成 |
| `src/Awa2Wx.Core/IconLibrary.cs` | CSS mask 图标集（base64 SVG） | `Templates` 通过 `app.wxss` 输出 |
| `src/Awa2Wx.Core/ProjectAudit.cs` | `awa2wx analyze` 审计 + `--json` 结构化 DTO（`CreateReport`/`ToJson`） | 新字段需同步 `schema/awa2wx.schema.json` 与 `ConfigDxTests` |
| `src/Awa2Wx.Core/Import/ProjectImporter.cs` | `awa2wx import`：有界扫描、页面/样式/C# 筛选、组件绑定/JS 占位、骨架生成、构建尝试 | 筛选规则、页面预检、配置写出 |
| `src/Awa2Wx.Core/Import/ImportReport.cs` | `IMPORT_REPORT.md` + `import-manifest.json` 模型与报告生成 | Gap → Issue 映射、blocker 明细 |
| `src/Awa2Wx.Cli/Program.cs` | `init/build/dev/serve/import/analyze/inspect` 命令（build/dev 支持 `--strict`，analyze/inspect 支持 `--json`） | 命令参数 |
| `schema/awa2wx.schema.json` | `awa2wx.json` JSON Schema（draft 2020-12）：全部配置字段、默认值、类型/pattern/enum，`$schema` 可用 | `target`/`capabilities` 字段已纳入；新增配置字段时同步更新 |
| `docs/capabilities.md` | 平台能力适配：capability 配置、编译期折叠/拒绝、`Wx` 桥接、`capabilities.json`、AwA.Arc 手工映射表 | 新增桥接/能力时同步 |
| `src/Awa2Wx.Cli/PreviewServer.cs` | `TcpListener` 静态预览服务器（无管理员依赖） | 开发用途 |
| `samples/awalens-mini/` | **旗舰示例**：C# 控制器 `logic/OverviewPage.cs` + `LensModels.cs` + `SnapshotData.cs`；无 JS behavior/runtime/data | 页面绑定范式 |
| `samples/notes-mini/` | `@code` C# 组件示例（`Notes.awaui` 内嵌 C# + 模板表达式） | 模板 lowering 回归 |
| `samples/chart-mini/` | Canvas 2D 图表示例：`ChartPage.cs` + `ChartModels.cs` + `<Chart>`（柱状/折线/饼图）→ `awa-chart` 组件；`verify.js` 执行组件与渲染器 | `<Chart>` 属性/`awa2wx-canvas.js` 回归 |
| `samples/component-mini/` | 自定义组件 M3 示例：`components/StatBadge.awaui`（`<slot>` fallback、独立 `Taps` 状态）、`FilterChip.awaui`（自动发现）+ `pages/Home.awaui`（slot child、`() => OnPick('stat')`、`(e) => OnPick(e)`、`() => _ = RefreshAsync()`、`async () => { await ... }`）+ `logic/HomePage.cs`（`partial`）；`verify.js` 覆盖静态 WXML、双实例 `createComponent` 隔离运行、事件包装、动态 class CSS 与预览有状态 smoke | `usingComponents`/props/slot+fallback/事件 lambda/多实例隔离/有状态预览回归 |
| `samples/pigdesk-mini/` | **PigDesk（猪事办）手机版完整移植**：`pages/Desk.awaui` 单页五页签/弹层 + `logic/PigModels.cs`、`logic/PigImport.cs`、`logic/DeskPage.cs` + 46 个 SVG 资源（`assets` 配置）；`verify.js` 回归选餐/记账/账本/计时/睡眠/养成/设置/持久化/导出/旧存档迁移；DevTools `pigdesk` 场景已实测 | 模板 lowering/资产复制/定时刷新/`Guid`/本地时间/能力桥接回归 |
| `samples/awalens-logic-mini/` | **真实 AwaLens.Core 逻辑示例（v0.10）**：字节级复制上游 `AwaLens.Core`（MIT，commit `0744bff`）11 个纯逻辑源码（`Contracts`/`TimeSeriesContracts`/`CellParsers`/`CsvParser`/`CsvImportImpl`/`LensTextImpl`/`DatasetBuilder`/`InsightsBuilder`/`QueryImpl`/`TimeSeriesImpl`/`TimeSeriesMathImpl`）+ `AwaLensSamples.cs`（替换依赖反射/嵌入资源的 `SampleCatalog`，内嵌与上游逐字节一致的 `orders.csv`/`saas.csv`）+ `logic/LensLogicPage.cs`；`expected.json` 由 .NET 上游项目运行同一页面类生成，`verify.js` 对 6 场景 × 32 视图成员 deepEqual + 导出类型/`CsvParser`/`<Chart>` 渲染断言 | 真实业务逻辑编译 parity/交错数组/目标类型 `new()`/`ThrowIfNull`/`Math.Round` 重载/元素 `++--`/字符串 Trim 字符集/DateTime 值键/`Ticks` 边界 |
| `samples/awalens-store-mini/` | **真实 LensStore 零改写编译（v0.13）**：字节级复制上游 `LensStore.cs` + `LensStore.Trend.cs`（MIT，commit `0744bff`，零修改）+ 11 个 `AwaLens.Core` 文件 + `SampleCatalog` adapter + Workbook 最小桩；`expected.json` 由仓库外 .NET harness 生成，`verify.js` 在 Node 对比 23 个场景（两种 `LoadSample` 重载、筛选/透视/分页/导出/视图/趋势/导入异常/Workbook 桩/偏好持久化） | 重载分派/静态惰性初始化/多 catch/`is` 模式变量/真实 Store parity 回归 |
| `samples/todo-mini/` | 最小 C# 组件示例（`TodoPage.cs` + `TodoModels.cs`） | C# 子集示例 |
| `samples/hello-mini/` | 最小 JS starter（无 C#） | `awa2wx init` 产物 |
| `tools/snapshot-to-cs/snapshot_to_csharp.py` | AwaLens 快照 JS/JSON → 强类型 C# 数据 | 重新生成 `SnapshotData.cs` |
| `tools/devtools-verify/verify.mjs` | 可选 DevTools 模拟器自动化（`basic/awalens/todo/notes/pigdesk`） | 依赖 `miniprogram-automator` |
| `docs/csharp-subset.md` | **C# 子集支持范围、差异、限制（扩展 C# 前必读）** | — |
| `docs/capabilities.md` | 平台能力适配（target/capabilities、桥接 API、AwA.Arc 手工映射） | — |
| `docs/supported-subset.md` | `.awaui` 语法子集与 CSS 抽取规则 | — |
| `docs/configuration.md` | `awa2wx.json` 配置规范 | — |
| `docs/components.md` | 自定义组件（v0.10 M3）：配置/自动发现、props、slot/children+fallback、事件契约（零参/async/带参数 lambda + detail 类型推断）、每实例 `createComponent` 状态、动态 class CSS 保留、有状态预览、限制 | — |
| `docs/import.md` | `awa2wx import` 用法、自动化范围与 gap 映射 | — |
| `docs/architecture.md` | 数据流、各层设计、扩展点 | — |
| `docs/roadmap.md` | 已完成/下一步/非目标 | — |

## 4. 核心架构（30 秒版）

```
awa2wx.json
  ├─ .awaui ──AwauiParser──► CST/AST ──WxmlEmitter──► .wxml
  ├─ styleSheet (app.css) ──CssTools──► app.wxss(Token) + page.wxss(可达规则+覆盖)
  ├─ csharp.sources ──Roslyn──► CSharpEmitter ──► generated/csharp.js ──► runtime/awa2wx-runtime.js
  │     元数据: Class.__view（public 可读成员→data） / Class.__props（public 可写成员→组件 properties） / Class.__methods（public 方法→事件包装）
  ├─ page.component ──► 自动生成 pages/<name>/<name>.js:
  │     const c = new __types["Ns.Component"](); Page(__rt.createPage(c));
  │     事件调用 → invokeComponent() → Promise 完成后再 syncPage() → toPlain → 顶层 diff setData
  ├─ page.behavior（JS 模式，与 component 二选一）→ 复制为 page.js
  └─ preview/：modules.js(CommonJS loader) + templates.js(WXML) + preview.css + wxml-shim.js
```

关键点：
- **值语义**：`toPlain()` 按 `Class.__view` 只序列化 public 可读成员；`internal`/`private` 成员（如 `DatasetView.Rows`）**不会进入 data**（保持 `setData` 负载小）。
- **C# 运行时**通过 `__cs` 引用（`List/Dictionary/linq/math/String/s/Task/wx`），模板/生成 JS 可 `require` 相对路径：页面 JS `require("../../runtime/awa2wx-runtime.js")`、`require("../../generated/csharp.js")`。
- **预编译数据**：`samples/awalens-mini/logic/SnapshotData.cs`（~175KB，1600+ 行对象图）由 `tools/snapshot-to-cs/snapshot_to_csharp.py` 生成；**不要手改**。
- **性能坑（已修复，勿回退）**：`CSharpEmitter.EmitObjectCreation` 对已知类型/List/Dictionary 走**语法快路径**，不要为每个节点调用 `SemanticModel.GetTypeInfo`；否则 175KB 数据编译会从 ~1.4s 退化到 ~196s。

## 5. 当前能力与明确边界

**可用（v0.14.0）**
- **运行时接线 / Charts / 图标事件（v0.14）**：组件源类型属性 live binding（简单 owner 路径 → token → `selectOwnerComponent()`/`getCurrentPages()` 解析真实 C# 对象；预览对应 `__owner`）；`State<T>` 访问器 + 订阅 + `Reactive.Batch` 合并 + host 级读取依赖自动刷新；真实 `FilterBar.awaui` 接入 `samples/awalens-store-mini`；`AwAUI.Charts` 模型与 `<PieChart>/<LineChart>/<BarChart>` → `awa-chart`（多序列/环形/颜色/圆角/网格/值标签）；`IconLibrary` 补齐 AwaLens 缺失图标并校验静态名称；`@ondblclick` 320ms 双击降级（C#/JS/预览，hide/unload/detach 清理）；`@onwheel` 保留明确诊断；`awa2wx import` 新增事件/外部 Core 检测与迁移指导。
- **C# 正确性与真实 LensStore（v0.13）**：`is` 模式变量声明（块级提升 + 条件内赋值，表达式体/无提升位置显式报错）、`object.ReferenceEquals`、`x as T` 类型擦除透传、`new List<T>(source) { ... }`、非泛型 `Enum.IsDefined(typeof(TEnum), ...)` 等、多 `catch` 类型分派（`__cs.error`/`__cs.isException` + 未命中重抛）、按参数个数/可选范围分派的非泛型重载（`Name$N` + dispatcher；重叠/跨继承仍报错）、静态字段/自动属性惰性初始化（`Object.defineProperty` 访问器 + `__awa2wxInitStatic` 幂等守卫 + 静态方法/getter 入口 `ensureStatic`，消除 TDZ 与跨类型顺序问题）；真实上游 `LensStore.cs` + `LensStore.Trend.cs` 零改写编译并在 `samples/awalens-store-mini` 回归。
- `.awaui`: `div/span/text/input/scroll-view/image/button`、`@if/else if/else`、`@foreach`、`@key`、`@expr`/`@(expr)`、`@onclick/@oninput/...`、`@ondblclick`（v0.14 双击包装）、`<AppIcon>`；`<Chart Data="..." Height="220" Kind="bar|line|pie|donut" ShowLegend="true" @ontap="Method" />` 与 v0.14 `<PieChart>/<LineChart>/<BarChart>` → `<awa-chart>` 组件 + `runtime/awa2wx-canvas.js`（仅使用图表时写出，页面 `.json` 自动 `usingComponents`，预览用 `<canvas>` 绘制）；`@onwheel` 无 WXML 等价事件，编译期明确报错。
- 模板表达式：普通页面仍是 JS 兼容子集；**含 `@code` 的页面**或 `"csharpTemplates": true` 的组件页走 `TemplateLowering.cs`：顶层 C# 表达式/`@if` 生成 `__tpl_*`/`__tpl_cond_*`，`@if` 模式绑定变量生成匹配/绑定访问器（顶层每次 refresh 单次求值缓存），`@foreach`/`@for`/`@while` 生成 `__loop_N` 包装项（成员透传 + 每项 eager 快照的表达式/条件/key/局部块），`@switch` lower 为 `wx:if`/`wx:elif`/`wx:else`，内联 `@{ ... }` 语句块支持顶层/分支/循环体（分支惰性执行、循环按项字段），事件 lambda/块 lambda 生成 `__evt_*` 包装（`__bindings`，可捕获模式变量/块局部，支持顶层 `async` 块 lambda），`e => ...` 输入 lambda 适配 `AwAUI.InputEvent`，循环内成员对象调用 `() => Store.Delete(item.Id)` 生成 `data-arg` 派发包装；同名嵌套迭代变量、多参数/循环内 `async` lambda、嵌套子模式绑定、`@switch` `when`/范围标签、循环内依赖循环变量的成员接收者等显式报 `.awaui:line` 错误。
- `@code` 块：自动合成 partial C# 组件（`MarkupCSharpSynthesizer`），`[State] _field` → PascalCase 属性，嵌套类型扁平化 `Outer_Inner`，`AwAUI.UI.Component` prelude stub + `OnMount/OnUnmount` 生命周期，`#line` 映射错误到 `.awaui` 行。
- 自定义组件（v0.10 M3）：`components/<Tag>.awaui` 或 `awa2wx.json.components`；大写未知标签自动发现；`components/<kebab>/<kebab>.{wxml,wxss,js,json}` + 页面/组件 `usingComponents`（含嵌套/传递依赖）；`__props` → `Component.properties`（observer 写回当前实例的 C# 对象 + `syncPage`）；`TriggerEvent(name[, detail])` → `__cs.emit` → `triggerEvent`；组件 JS 用 `Component(__rt.createComponent(() => new __types[...]()))`，运行时按微信组件实例隔离 C# 对象（props/data/事件/生命周期/`triggerEvent`），旧对象形式仍兼容；生命周期 `attached/ready/detached` 映射 `OnLoad/OnShow/OnMount/OnReady/OnUnload/OnUnmount`。**M3**：组件 `<slot>` / `<slot name="x">` 支持 fallback 内容（WXML 输出 `<slot>fallback</slot>`，走模板 lowering/组件作用域；禁止嵌套 `<slot>`；预览保证渲染 fallback，真实 WXML 是否渲染取决于基础库，未真机验证）与父级 children（保留父级作用域；无 slot / 错误命名 / 页面 `<slot>` 明确报错）；组件标签上 `@on<event>` 支持零参/`async` lambda（`async () => { await ...; }`、`async () => await ...`）、带参数 lambda（`(e) => Handler(e)`，扫描子组件 `TriggerEvent("evt", payload)` 经 Roslyn 推断 detail 类型 string/数值/bool/枚举/源码 class/object；无 payload 事件为 `object`；未知/冲突/不支持/显式类型不匹配带 `.awaui:line` 报错）、`OnPick('stat')` → `__evt_cN(...)` 包装（`<markup>.evt.g.cs`，需 `partial` C# 类；JS behavior 页面仍仅纯方法名；多参数/捕获 `@foreach` 变量仍报错）；组件 WXSS 抽取前启发式加入组件 C# 字符串字面量 class token（动态 class 规则保留）；预览打包组件 WXML/JS/WXSS（`__AWUI_COMPONENT_DEFS`、`__previewRequireFresh`），`wxml-shim.js` 真实渲染组件并持久化实例状态（props/slots+fallback/嵌套/生命周期/`triggerEvent`，移除时 detach；无定义时占位回退）；`ComponentConfig.CSharpTemplates` 支持外部组件 opt-in 模板 lowering。仍有限制：捕获 `@foreach` 变量的组件事件 lambda、多参数 lambda、非简单路径 live prop（v0.14 仅简单 owner 路径，其余告警回退 JSON 拷贝）、ref/out 属性、外部 JS `Component` behavior、真机/DevTools 验证；见 `docs/components.md`。
- C# 子集：class/struct/record/static class/enum；字段/自动属性/计算属性/构造/方法（含 C# 12 primary constructor）/继承与 `override`/局部函数/方法组；if/for/foreach/while/do/switch（自动 `break`）/try-catch/throw（异常构造映射 `Error`，`ex.Message`→`.message`，`throw;` 重抛，用户 `Exception` 子类与 `throw` 表达式）；命名实参、C# 12 集合表达式 `[...]`、范围/索引 `{ a[^1] }`/`a[1..3]`、`?.`/`?[]`、`switch` 表达式与模式匹配（常量/关系/属性/类型/声明/`var`/`not`/`and`/`or`/`_`）、record `with`、nullable `.HasValue/.Value`、字符串插值/格式化、lambda、LINQ（含 `SelectMany/GroupBy/ToDictionary/ThenBy*/Single/ElementAt/Contains/Reverse/Concat` 与 `StringComparer` 重载）、`List<T>`/`Dictionary<K,V>`/`HashSet<T>`/`SortedSet<T>`/`SortedDictionary<K,V>`、`Array.Empty/Sort/IndexOf`、`Enumerable.Range/Repeat`、`async/await`、`Task.Delay/FromResult/CompletedTask/WhenAll`、`Wx.*` 桥（含 `Wx.NotifyForeground/RequestSubscribeMessage/ExportCardPng/ChooseTextFile` 等 v0.9 能力桥与 `Capabilities.Supports` 编译期折叠）。
- 生命周期：`OnLoad(options)`（query 参数传入）、`OnShow`、`OnReady`、`OnHide`、`OnUnload`；异步方法在首个 `await` 前写入的状态会立即 flush 到页面，resolve 后再 sync。
- `awa2wx import`（v0.14）：从已有 AwAUI 项目生成可构建骨架 + `IMPORT_REPORT.md` + `import-manifest.json`，列出 `@code`/模板表达式/图表/`Platform` 等 blocker；v0.14 新增外部 Core 依赖（`externalCoreProjects`/`externalCoreNamespaces`）、`@ondblclick`/`@onwheel` 检测、`onwheel-event`/`external-core-dependencies` blocker 与真实 AwaLens 迁移路径指导（见 `docs/import.md`）。
- BCL / 运行时（v0.6）：`DateTime`/`TimeSpan`/`StringBuilder`/`Regex`/`Convert`/`Stopwatch`、`out var`/`out _` 的 `TryParse`（int/long/short/byte/sbyte/uint/ulong/double/float/decimal/bool/DateTime）与 `Dictionary.TryGetValue`、`List.Insert/RemoveAll`、`Task.WhenAll`、`Wx.Request`；详见 `docs/csharp-subset.md`。
- 不支持（**必须明确抛 `CompileException`**）：仅按参数类型区分/参数个数区间重叠/跨继承的方法重载、泛型方法/泛型类型、接口实现/外部基类（`AwAUI.UI.Component` stub 与 BCL `Exception` 子类除外）、用户自定义 `ref`/`in` 参数、`State<T>`/`Computed`/`Inject` 源生成器语义、文件 IO/网络、`BigInteger`、自定义 `JsonConverter`/流式 JSON、`DateTime` 完整时区/日历、`Range`/`Index` 一等值、集合/LINQ 自定义 `IComparer<T>`、`yield`/`using var`、自定义 `Deconstruct`、record 值相等/`ToString` 合成、同名嵌套迭代变量、多参数/循环内 `async` lambda、循环内多语句块 lambda、`@switch` `when`/范围/类型模式标签、循环内依赖循环变量的成员接收者、嵌套子模式绑定；循环内模式绑定未做每项缓存（顶层已缓存）；组件事件捕获 `@foreach` 变量或多参数 lambda（带参/`async` lambda 已由 M3 支持，需可推断 detail 类型）、非简单路径 live prop、动态拼接类名的组件 CSS。`@onwheel` 无 WXML 等价事件（明确诊断而非误报支持）；AwAUI.Charts 的 `ShowCrosshair`/`Smooth`/`MaxRenderPoints`/`ShowSliceLabels`/portal tooltip 暂为 no-op；`State<T>` 采用 host 级粗粒度读取依赖刷新，非精确属性 diff。

**动态 class 推导（v0.12）为启发式**：页面 `styleSheet` 存在时，在 `CssTools.Analyze` 前把 `data`/`runtime`/`behavior` JS 与 `component` 页 `csharp.sources`/`@code` 字符串字面量按空白切分，仅保留 `styleSheet` class 选择器中存在的 token 加入 `UsedClasses`；`extraClasses` 仍并集生效，无 `styleSheet` 跳过；`PageBuildResult.InferredClasses`（排序）、`BuildResult.InferenceWarnings`（非致命、不影响 `--strict`）与 `REPORT.md` 每页 `- Inferred dynamic classes:` 可解释。限制：不拼接插值/拼接片段（`$"tone-{state}"`、`` `tone-${state}` ``、`"tone-" + state` 不会推导为 `tone-warning`），不扫描未加引号 JS 对象键，带标点/拼接文本不拆分；此类动态 class 需完整字面量或 `extraClasses`；组件 WXSS 仍只扫组件 C# token。

**非目标（不要尝试）**
- 把 .NET/NativeAOT 二进制或完整 AwAUI C# 引擎塞进小程序。
- 用 WebView 套壳替代 WXML/WXSS 编译。
- 追求与 AwAUI 像素级一致（渲染器不同）；自绘图表走独立 Canvas 2D 后端（Issue #5）。
- 用“沉默降级”掩盖不支持语法（必须报错）。

## 6. 改动指南（Recipe）

**A. 新增 `.awaui` 标签/属性/事件**
1. `WxmlEmitter.cs` 的 `TagMap`/`PassthroughAttrs`/`EventMap`/`EmitElement` 增加映射。
2. 在 `tests/Awa2Wx.Tests/EmitterTests.cs` / `ParserTests.cs` 加测试；更新 `docs/supported-subset.md`。

**B. 扩展 C# 语法 / 运行时**
1. 先读 `docs/csharp-subset.md` 的边界；在 `CSharpEmitter.cs` 加发射分支（不支持构造用 `Unsupported(node, msg)`）。
2. 需要的运行时 helper 加到 `src/Awa2Wx.Core/Templates/csharp-runtime.js`，并在文件末尾 `api` 导出。
3. 测试：`tests/Awa2Wx.Tests/CSharpTranspilerTests.cs`（Node 执行编译产物，含与 .NET 同源一致性模式 `Same_csharp_logic_runs_in_dotnet_and_compiled_js_with_identical_results`）。
4. 新增 `Wx` API：`CSharpTranspiler.PreludeSource` 增加桩方法 + `CSharpEmitter.EmitInvocation`（搜索 `Awa2Wx.Wx` / `__cs.wx`）映射 + `csharp-runtime.js` `wxApi` 增加真实 `wx.*`/降级实现 + 文档。

**C. 新增示例**
1. 新建 `samples/<name>/awa2wx.json`（C# 模式：`csharp.sources` + 页面 `component`，不要写 `behavior`）。
2. 组件类约定：public 可读字段/属性 → 视图；public 实例方法 → 事件；`OnLoad/OnShow` 生命周期；页面事件可用直接 `@onclick="Method"` 或带参 `@onclick="Method(arg)"`。
3. 添加 `samples/<name>/verify.js`（用 `global.Page = cfg => ...` 执行生成的 `pages/<name>/<name>.js`）并加入 `scripts/verify.ps1|sh` 与 CI artifact。
4. 首次构建用 `awa2wx build samples/<name> --out artifacts/<name>`，不要提交 `dist/` / `artifacts/`。

**D. 生成/更新 AwaLens 数据**
```powershell
python tools/snapshot-to-cs/snapshot_to_csharp.py samples/awalens-mini/data/snapshots.js samples/awalens-mini/logic/SnapshotData.cs
```
（`data/snapshots.js` 在 v0.4 已移除；原始快照可由 awa-lens 的 `AwaLens.Core` 示例数据导出，或参见 `tools/snapshot-to-cs/`。）

## 7. 验证清单（提交前）

- [ ] `./scripts/verify.ps1`（或 `sh scripts/verify.sh`）全绿（205 tests + 9 samples + Node 回归）
- [ ] 新增语言/语法特性有失败用例（验证不支持的报错）与成功用例
- [ ] 涉及 UI 输出时检查 `artifacts/sample/REPORT.md` 包体变化，保持主包 < 2MB
- [ ] 涉及模板/CSS/事件时更新对应 docs（`supported-subset.md` / `configuration.md` / `csharp-subset.md`）
- [ ] 不在仓库/日志/文档写入 CLI token、AppSecret、个人 AppID 之外的敏感信息
- [ ] 编码：UTF-8 无 BOM；C# 文件沿用 file-scoped namespace + nullable + 4 空格；JS/MD 2 空格

## 8. Agent 工作约定

- 每次先 `git status`，不要覆盖/删除用户未提交改动。
- **仓库整洁 / 敏感信息**：只提交源码、文档与必要配置；不要提交截图/媒体/压缩包/`*.nupkg`/`artifacts/`/`dist/`/日志等非代码产出（`*.png` 等已在 `.gitignore`）。示例 `appId` 保持 `touristappid`，测试用 `test-appid-not-real`；真实测试 AppID / CLI token / AppSecret 只在本地 `--appid`/环境变量传入，绝不写入仓库或日志。DevTools 截图输出到已忽略的 `artifacts/`。
- **Worktree 位置**：只创建在 `F:\gitlab\awa2wx-worktrees\<name>`（不要放在仓库目录内）；合并后及时清理。
- 小步修改 + 就地测试；尽量用 `dotnet run --project src/Awa2Wx.Cli` 直接验证。
- 修改生成器后重跑 `scripts/verify.ps1`；不要只改 `artifacts/` 或 `dist/`。
- Windows 下避免 `&&`（Windows PowerShell 5 不支持），用换行或 `;` 分隔命令。
- 变更建议拆成“编译器逻辑 / 测试 / 文档 / 示例”可独立评审的提交。
- 不确定的 C#/小程序差异（如 Skyline 样式支持）先记录到 Issue，不要假设已在真机验证。

## 9. 文档索引

- [README.md](README.md) 快速开始与示例
- [docs/configuration.md](docs/configuration.md) `awa2wx.json` / 样式与组件契约 / JSON Schema / 配置诊断与 `--strict`
- [schema/awa2wx.schema.json](schema/awa2wx.schema.json) `awa2wx.json` JSON Schema（draft 2020-12）
- [docs/import.md](docs/import.md) `awa2wx import` 导入已有 AwAUI 项目与差距报告
- [docs/supported-subset.md](docs/supported-subset.md) `.awaui` 子集与 CSS 规则
- [docs/csharp-subset.md](docs/csharp-subset.md) C# → JS 子集、差异、异步与 `Wx` 桥
- [docs/architecture.md](docs/architecture.md) 架构与设计决策
- [docs/roadmap.md](docs/roadmap.md) 路线图 / 当前版本 / 非目标
- [CONTRIBUTING.md](CONTRIBUTING.md) 社区贡献指南
- [tools/devtools-verify/README.md](tools/devtools-verify/README.md) 真实开发者工具验证
- [samples/awalens-mini/README.md](samples/awalens-mini/README.md) 旗舰示例说明
