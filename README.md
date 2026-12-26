# awa2wx

把 **AwAUI `.awaui` 页面 + C# 逻辑** 编译成 **微信小程序原生的 WXML / WXSS / JS / JSON**，并生成可本地运行的浏览器预览与构建报告。

> 目标：**C# 写一次，编译运行到小程序**，减少微信端重复开发。不是 WebView 套壳，也不是把 .NET 运行时塞进小程序。
>
> **AI / Agent 请先读 [AGENTS.md](AGENTS.md)**（仓库地图、命令、改动指南、验证清单与边界）。

[![CI](https://github.com/mrsealhh/awa2wx/actions/workflows/ci.yml/badge.svg)](https://github.com/mrsealhh/awa2wx/actions/workflows/ci.yml)
[最新版本 v0.14.0](https://github.com/mrsealhh/awa2wx/releases/tag/v0.14.0)

## 现在能做什么

- **C# → JS**：Roslyn 受限子集编译器，支持类/record/enum、属性、控制流、LINQ（`SelectMany`/`GroupBy`/`ToDictionary`/`Single`/`ElementAt` 等）、集合（`List`/`Dictionary`/`HashSet`）、字符串、数学、`async/await`、`Task`、`Wx.*` 桥；现代语法支持 `?.`/`?[]`、`switch` 表达式与模式匹配、`is` 模式变量绑定、局部函数、方法组、record `with`、异常语义与 `throw;`；**v0.13** 补齐多 `catch` 类型分派、按参数个数分派的方法重载、`ReferenceEquals`/`as`、`new List<T>(source) { ... }`、`Enum.IsDefined(typeof(T), ...)` 与静态字段惰性初始化；BCL 支持 `DateTime`/`TimeSpan`/`StringBuilder`/`Regex`/`Convert`/`Stopwatch`/`Guid`/`Enum` 辅助、`System.Text.Json`（`JsonSerializer`/`JsonDocument`）、`out var`/`TryParse`/`TryGetValue`；遇到不支持的 C# 构造直接报错。
- **`.awaui` → 小程序**：`@if/@foreach/@for/@while/@switch`、插值、事件、原生 `textarea/label/swiper/swiper-item/picker`、`<AppIcon>`、`<Chart>` → WXML；`app.css` Token 与可达规则 → WXSS；页面 `@code` 编译为 partial C# 组件，并支持 C# 模板表达式（v0.8 M3：`@for/@while/@switch`、循环内 `@{ ... }` 局部、条件分支惰性语句块、顶层模式绑定单次求值缓存、事件捕获与顶层 `async` 块 lambda、循环成员对象调用包装）；静态资源可通过 `awa2wx.json.assets` 原样复制到小程序与预览。
- **动态 class 自动推导（v0.12，issue #2）**：在 CSS 抽取前自动扫描页面 `data`/`runtime`/`behavior` JS 与 `component` 页 `csharp.sources`/`@code` 的字符串/模板字面量，按空白切分合法 class token 并与 `styleSheet` class 选择器（含嵌套规则）求交，命中项加入 `UsedClasses` 保留对应规则；`extraClasses` 仍可并集补充。`PageBuildResult.InferredClasses`（排序）、`BuildResult.InferenceWarnings`（非致命，不影响 `--strict`）与 `REPORT.md` 每页 `- Inferred dynamic classes:` 记录结果；插值/拼接片段（`$"tone-{state}"`、`"tone-" + state`）不拼接，需完整字面量或 `extraClasses`。
- **Canvas 2D 图表**：`<Chart Data="..." Height="220" Kind="bar|line|pie|donut" @ontap="OnTap" />` 输出 `<awa-chart>` 组件（`components/awa-chart/` + `runtime/awa2wx-canvas.js`），支持柱状/折线/饼图/环形、图例、DPR、选中 tooltip 与 `usingComponents` 自动接入；预览器同样用 `<canvas>` 绘制。
- **CSS 嵌套与 `@media`（v0.12，Issue #4）**：`styleSheet` 中的嵌套规则（后代/`&`/复合/多选择器/任意深度）与顶层/规则内 `@media` 在抽取前扁平化为标准 WXSS 选择器，保持可达 class 过滤、Token 与关键帧引用；`@supports`/`@layer`/`@container`/`@import` 等不支持 at-rule 安全跳过并产生 `css-unsupported-at-rule` 诊断（`REPORT.md` 的 `## CSS diagnostics`）。
- **自定义组件（v0.10 M3）**：`components/<Tag>.awaui`（或 `awa2wx.json` 的 `components`）编译为 `components/<kebab>/<kebab>.{wxml,wxss,js,json}`；页面 `<StatBadge Label="Apple" Count="@Apples" @onpick="OnPick" />` → `<stat-badge label="Apple" count="{{Apples}}" bind:pick="OnPick">`，自动写入 `usingComponents`；C# 属性经 `__props` 生成小程序 `properties`，`TriggerEvent("pick", payload)` → `triggerEvent`，`createComponent()` 映射生命周期/事件。**M3 新增**：每个真实小程序组件实例通过 `createComponent(() => new __types[...]())` 拥有独立 C# 状态；组件 `<slot>`/`<slot name="x">` 支持 fallback 内容（预览保证渲染，真实 WXML 取决于基础库，见文档）与父级 children；组件事件支持零参/`async`（`async () => { await ...; }`、`async () => await ...`）/带参数 lambda（`(e) => Handler(e)`，自动从子组件 `TriggerEvent` 推断 detail 类型）；组件 C# 字符串字面量中的动态 class 会保留对应 WXSS 规则；预览真实渲染 props/slots/嵌套组件/生命周期/`triggerEvent` 并持久化实例状态；外部组件可配 `csharpTemplates`（见 [docs/components.md](docs/components.md)）。
- **页面自动绑定**：配置 `component` 后，C# 的 `public` 可读成员 → 视图 data，`public` 方法 → 事件方法，自动 `setData` diff，无需手写 JS behavior。
- **配置与 CLI DX**：`schema/awa2wx.schema.json`（draft 2020-12，支持 `"$schema"` 编辑器校验）；未知字段给出带 JSON 路径与拼写建议的警告（`BuildResult.ConfigWarnings`、`REPORT.md`、`--strict` 严格模式）；`analyze --json` 与 `inspect --json` 提供机器可读输出。
- **语言/BCL parity（v0.9）**：命名实参、C# 12 集合表达式 `[a, b]` / `[..items]`、范围/索引 `a[^1]`/`a[1..3]`、用户 `Exception` 子类、`throw` 表达式、`StringComparer` 感知的 `Dictionary`/`HashSet`/`Sorted*`/LINQ（`ThenBy*`/`Distinct`/`OrderBy` 等）、`Array.Empty/Sort/IndexOf`、`Enumerable.Range/Repeat`、`string.Compare`、`Uri.Escape/UnescapeDataString`、`double.IsNaN/IsInfinity` 等；BCL M3 支持 `DateTimeOffset`、`DateOnly`/`TimeOnly`、`SortedSet`/`SortedDictionary`、`TimeSpan.Parse/ParseExact`、`Encoding.UTF8` 与 Base64。
- **平台能力适配（v0.9）**：`awa2wx.json` 的 `target`/`capabilities` → `capabilities.json` 与编译期 usage（mapped/degraded/rejected）；`Wx.ExportCardPng`（Canvas 2D 纸面卡片→相册/下载）、`Wx.NotifyForeground`、`Wx.RequestSubscribeMessage`、`Wx.ChooseTextFile`、`Awa2Wx.Capabilities.Supports` 编译期折叠裁剪；`Platform.SetFloatingPet/SetTray/NotifyBackground` 在微信目标编译期拒绝；详见 [docs/capabilities.md](docs/capabilities.md)。
- **语言/组件 v0.10**：用户自定义 `out` 参数、元组/ValueTuple 与解构（`var (a,b)`/交换/`foreach (var (k,v) in dict)`）、`AwAUI.UI.State<T>`/`Reactive.Batch`/`PreferencesStore` 最小兼容层；自定义组件 M3（真实小程序每实例独立状态、`async`/带参组件事件 lambda + detail 类型推断、slot fallback、动态 class CSS 保留）；新增 **`samples/awalens-logic-mini`**：11 个字节级复制且零修改的真实 `AwaLens.Core` MIT 源文件（CSV 解析/数据集画像/洞察/查询透视/时间序列/数学）编译为 JS，并与 .NET `expected.json` 做 32 项视图 × 6 场景 parity 回归（0 diff）。
- **真实 AwaLens.Core 逻辑示例（v0.10）**：`samples/awalens-logic-mini` 直接编译未修改的 AwaLens.Core（MIT，commit `0744bff`）CSV 解析/画像/洞察/查询/时间序列源码为 JS；`verify.js` 对 6 个交互场景的 32 个视图成员与 .NET 上游运行生成的 `expected.json` 逐字段比对，并测试真实导出类型、`CsvParser` 解析与 `<Chart>` 渲染。
- **AwAUI 运行时接线（v0.14，Issue #13）**：源类型组件属性在 `__props` 标记 `live`，`<FilterBar Store="Store" />` 等简单 owner 路径通过内部 token 在组件 attached/observer 时解析为父级真实 C# 对象（`selectOwnerComponent()`，页面根回退 `getCurrentPages()`；预览 shim 建立父子 host 关联），不再序列化 JSON 拷贝；`State<T>` 为访问器 + 订阅，`Set`/`Update`/`.Value =` 变化通知，`Reactive.Batch` 合并；`createPage`/`createComponent` 的视图同步按读取依赖登记 host，共享 Store 在子组件/兄弟组件变化后自动刷新相关视图；`samples/awalens-store-mini` 已接入真实上游 `FilterBar.awaui` 并在 Node 验证共享 Store 与自动刷新。限制：host 级粗粒度跟踪；非简单路径回退 JSON 拷贝并告警；真机/DevTools 尚未验证。
- **AwAUI.Charts 兼容（v0.14）**：支持 `AwAUI.Color`、`AwAUI.Charts.PieSlice`/`ChartSeries`/`ChartPoint`/`ChartPadding` 语义与运行时对象；`<PieChart>`/`<LineChart>`/`<BarChart>` 自动降级到内建 `awa-chart` Canvas 2D 组件（slices/series/xLabels/categories、多序列、环形、颜色、图例、圆角柱、命中提示），原 `<Chart>` 保持不变；`Width` 响应式 100%，`ShowCrossline`/`Smooth`/`MaxRenderPoints` 等选项暂为 no-op（见 `samples/chart-mini/AWAUI_CHARTS.md`）。
- **图标 / 双击 / import（v0.14）**：`IconLibrary` 新增 `arrow-down-right`/`arrow-up-right`/`edit`/`more`/`sort`/`trash`，静态 `<AppIcon Name>` 未知名称明确报错；`@ondblclick` 通过 320ms 双 tap 运行时包装（C# 页面/组件与 JS behavior 页面、预览均适用）；`@onwheel` 保留明确诊断并说明 WXML 无 wheel 语义；`awa2wx import` 新增外部 Core 依赖/`@ondblclick`/`@onwheel` 检测与 v0.14 差距报告/迁移路径。
- **真实 AwaLens 逻辑零改写（v0.13）**：`samples/awalens-store-mini` 字节级复制真实上游 `LensStore.cs` + `LensStore.Trend.cs`（MIT，零修改）、11 个 `AwaLens.Core` 文件与 `FilterBar.awaui`，经修复后的编译器直接编译为 JS；`expected.json` 由仓库外 .NET 10 harness 引用真实上游源码生成，`verify.js` 在 Node 中对比 23 个场景（两种 `LoadSample` 重载、筛选、透视、分页、CSV/JSON 导出、视图保存/应用、趋势窗口/粒度/归一化/周期、CSV 导入异常分支、`ImportBytes` stub 异常）并做容差 parity，另验证真实 FilterBar 活 Store 绑定与自动刷新；`samples/awalens-logic-mini` 继续提供 6 场景 × 32 视图成员的 .NET parity。
- **真实示例**：`samples/awalens-mini`、`samples/todo-mini` 与 `samples/pigdesk-mini` **均无手写 JS behavior**，已在微信开发者工具模拟器验证 0 异常（PigDesk 含会员证 PNG 导出链路）。

## 快速开始

要求：**.NET SDK 10+**；Node.js 18+（验证脚本）；微信开发者工具（真机/模拟器验证可选）。

```powershell
# 1) 一键验证（restore/build/test/pack + 示例构建 + Node 回归）
./scripts/verify.ps1          # Linux/macOS/Git Bash: sh scripts/verify.sh

# 2) 构建 AwaLens C# 示例并本地预览
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --out dist/awalens-mini
dotnet run --project src/Awa2Wx.Cli -- dev samples/awalens-mini --out dist/awalens-mini --port 5173 --open

# 3) 用微信开发者工具查看（CLI 需要有效测试 AppID）
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --out dist/awalens-mini --appid wx你的测试AppID
cli.bat preview --project dist/awalens-mini/miniprogram --token <token>
```

更多入口：

```powershell
# 新建最小项目（JS starter；--csharp 生成 C# 组件 starter）
dotnet run --project src/Awa2Wx.Cli -- init my-app
dotnet run --project src/Awa2Wx.Cli -- init my-cs-app --csharp
dotnet run --project src/Awa2Wx.Cli -- dev my-app --port 5174 --open

# 托管已有构建产物（零依赖静态服务器）
dotnet run --project src/Awa2Wx.Cli -- serve dist/awalens-mini --port 5173

# 静态审计任意 .awaui（迁移工作量评估；--json 输出机器可读结构）
dotnet run --project src/Awa2Wx.Cli -- analyze path/to/MainView.awaui
dotnet run --project src/Awa2Wx.Cli -- analyze --json path/to/MainView.awaui

# 查看解析后的项目配置摘要（--json 供 AI/工具使用）
dotnet run --project src/Awa2Wx.Cli -- inspect my-app --json

# 从已有 AwAUI 项目生成 awa2wx 骨架 + 差距报告（IMPORT_REPORT.md）
dotnet run --project src/Awa2Wx.Cli -- import path/to/AwAUIProject --out my-imported-app
```

### 作为 .NET Tool 安装

从 [Releases](https://github.com/mrsealhh/awa2wx/releases) 下载 `Awa2Wx.Cli.*.nupkg` + `Awa2Wx.Core.*.nupkg` 到同一目录（或本地 `dotnet pack` 生成）：

```powershell
dotnet tool install --global Awa2Wx.Cli --add-source artifacts/packages --version 0.14.0
awa2wx build samples/awalens-mini --out dist/awalens-mini
```

## 命令

| 命令 | 作用 |
| --- | --- |
| `scripts/verify.ps1 \| sh` | 本地/CI 共用一键验证 |
| `awa2wx init <dir> [--name <n>] [--csharp]` | 生成最小可运行 starter（JS 或 C# 组件模式） |
| `awa2wx build <projectDir> [--out <dir>] [--appid <id>] [--no-preview] [--strict]` | 编译产出 `miniprogram/` + `preview/` + `REPORT.md`；`--strict` 把配置警告视为错误 |
| `awa2wx dev <projectDir> [--port 5173] [--open] [--strict]` | 构建并启动本地预览服务器 |
| `awa2wx serve <buildOutDir> [--port 5173] [--open]` | 托管已有预览 |
| `awa2wx import <sourceDir> --out <targetDir> [--name <n>] [--force]` | 扫描已有 AwAUI 项目，生成骨架 + `IMPORT_REPORT.md` + `import-manifest.json`（如实记录 blocker 与构建状态） |
| `awa2wx analyze [--json] <file.awaui...>` | 输出元素/指令/事件/迁移成本审计；`--json` 输出含 `summary` 与逐文件统计的结构化结果 |
| `awa2wx inspect <projectDir> [--json]` | 打印解析后的 `awa2wx.json` 摘要（页面/组件/C#/资源/配置警告） |

## 示例

以下 9 个示例均可直接 `awa2wx build samples/<name>` 编译（`scripts/verify.ps1|sh` 会全部构建并运行各自的 `verify.js`）。

| 示例 | 说明 |
| --- | --- |
| [`samples/awalens-mini`](samples/awalens-mini/README.md) | **旗舰**：AwaLens 真实界面/数据；`OverviewPage.cs` + `LensModels.cs` + `SnapshotData.cs` 编译为 JS，无手写 JS 逻辑文件 |
| [`samples/awalens-logic-mini`](samples/awalens-logic-mini/README.md) | **真实 AwaLens.Core 逻辑**：字节级复制上游 11 个 MIT 源码（CSV 解析/画像/洞察/透视/时间序列）直接编译为 JS，`expected.json` 由 .NET 上游运行生成并在 `verify.js` 逐字段 parity（6 场景 × 32 视图成员） |
| [`samples/awalens-store-mini`](samples/awalens-store-mini/README.md) | **真实 LensStore + FilterBar 零改写编译**：字节级复制上游 `LensStore.cs` + `LensStore.Trend.cs` + `FilterBar.awaui`（MIT，零修改）与真实 AwaLens.Core 逻辑；`.NET` `expected.json` 23 场景容差 parity + 真实组件活 Store 绑定/State 自动刷新/Workbook 桩/持久化回归 |
| [`samples/todo-mini`](samples/todo-mini/README.md) | 最小 C# → JS 页面组件（`TodoPage.cs` + `TodoModels.cs`），无手写 JS |
| [`samples/hello-mini`](samples/hello-mini/README.md) | `awa2wx init` 生成的最小 starter（JS behavior 模式） |
| `samples/notes-mini` | **纯 `@code` 单文件示例**（`Notes.awaui` 内嵌 C# + 模板表达式/循环包装/lambda 事件）；演示 `[State]`、嵌套 record/class、`Regex`、`int.TryParse(out var)`、`StringBuilder`、`DateTime`、async 事件、`Wx` 存储持久化 |
| `samples/chart-mini` | Canvas 2D 图表示例：`ChartPage.cs` + `ChartPayload` → `<Chart>` 柱状/折线/饼图，`awa-chart` 组件 + 预览命中测试 |
| `samples/component-mini` | 自定义组件 M3 示例：`components/StatBadge.awaui` / `FilterChip.awaui` + 页面 `Home.awaui`（`usingComponents`、props、`TriggerEvent`、双实例独立 Taps 状态、slot child + fallback、零参/`async` 块/带参数 lambda、动态 class CSS、有状态预览 smoke） |
| [`samples/pigdesk-mini`](samples/pigdesk-mini/README.md) | **PigDesk（猪事办）手机版完整移植**：1 个 C# 模板驱动页面 + 3 个业务/迁移/页面 C# 文件 + 46 个 SVG 静态资源；覆盖选餐批文、菜单、记账键盘、周/月/年账本与分类占比、专注/摸鱼计时与跨重启书签、睡务登记/补记/校验、猪猪养成、会员证、年度报告、PNG 导出、存档迁移与本地持久化；`verify.js` 跑通全流程回归，微信开发者工具模拟器实测含导出链路 0 异常 |

实测（微信开发者工具 `2.02.2611301` 模拟器）：AwaLens C# 页面、Todo C# 页面与 PigDesk 完整移植均通过真实点击/输入，**0 日志 / 0 异常**；其中 PigDesk 场景覆盖选餐批文 → 记账/键盘 → 账本 → 专注/养成/我的 → 会员证 PNG 导出 → 档案/回执 → 睡眠弹层，测试 AppID 仅通过本地 `--appid` 传入、不入库；`notes-mini` / `chart-mini` / `component-mini` / `pigdesk-mini` 均由 `scripts/verify.ps1` 的 Node 回归与预览测试覆盖（`pigdesk-mini` 另经无头 Chrome 驱动真实预览页面完成全流程交互并截图）；DevTools 场景 `notes` / `pigdesk` 已就绪，真机验证仍待补。

## 文档入口

| 想了解 | 文档 |
| --- | --- |
| **AI / Agent 协作入口** | **[AGENTS.md](AGENTS.md)** |
| 导入已有 AwAUI 项目（`awa2wx import`） | [docs/import.md](docs/import.md) |
| 配置 `awa2wx.json`（含 [JSON Schema](schema/awa2wx.schema.json)、配置警告与 `--strict`） | [docs/configuration.md](docs/configuration.md) |
| 平台能力适配（capability 配置/`capabilities.json`/导出 PNG/通知/文件导入/编译期拒绝） | [docs/capabilities.md](docs/capabilities.md) |
| 自定义组件（配置/自动发现/props/事件 lambda/slot+fallback/多实例状态/有状态预览/限制） | [docs/components.md](docs/components.md) |
| `.awaui` 支持语法 | [docs/supported-subset.md](docs/supported-subset.md) |
| C# → JS 支持范围与差异 | [docs/csharp-subset.md](docs/csharp-subset.md) |
| 架构与扩展点 | [docs/architecture.md](docs/architecture.md) |
| 路线图与已知边界 | [docs/roadmap.md](docs/roadmap.md) |
| 参与贡献 / 认领方向 | [CONTRIBUTING.md](CONTRIBUTING.md) |
| 真实 DevTools 自动化验证 | [tools/devtools-verify/README.md](tools/devtools-verify/README.md) |

## 当前边界（v0.14.0）

- C# 是**受限子集**而非完整 .NET：不支持泛型方法/泛型类型、仅按参数类型区分或参数个数重叠/跨继承的重载、接口实现/外部基类（`AwAUI.UI.Component` 与 BCL `Exception` 子类除外）、record 值相等/`ToString` 合成、`yield`/`using var`、`ref`/`in` 参数与自定义 `Deconstruct`、`Range`/`Index` 作为一等值、集合/LINQ 自定义 `IComparer<T>`；`as` 仅类型擦除透传；BCL 缺少文件 IO/网络、`BigInteger`、自定义 `JsonConverter`、流式 JSON、`DateTime` 完整时区/日历、部分 `Regex` 高级语法（Issue #9/#11）。真实 `LensStore`/`LensStore.Trend` 已可零改写编译运行，但 `AwaLens.Core` 的反射资源加载/Workbook 二进制解析仍需 adapter/桩。
- **实时 AwAUI 运行时仍有边界**：活对象 prop 仅支持源类型组件属性 + 简单 owner 路径（`Store`/`Store.Sub`）；非简单路径/循环项路径告警并回退 JSON 拷贝；`State<T>` 为 host 级粗粒度依赖刷新（读取时登记 host，非精确属性依赖/diff），`Computed`/`Inject` 源生成器仍未实现；真实微信页面根 owner 解析依赖 `getCurrentPages()` 回退，**未在真机/DevTools 验证**。`@onwheel` 因 WXML 无原生 wheel 事件保留明确诊断（替代方案见文档）；AwAUI.Charts 标签已映射到 `<Chart>`，但 `ShowCrosshair`/`Smooth`/`MaxRenderPoints`/`ShowSliceLabels`/portal tooltip 为 no-op，缩放/拖拽/局部重绘仍待 Issue #5；完整 `MainView`（Update Center 等）一键迁移仍是非目标（Issue #13 跟踪剩余项）。
- `@code` 与模板 C# 表达式（v0.8 M3）：支持 `@namespace` + `@code` 组件、`@State` 字段包装、顶层/嵌套 `@foreach`/`@for`/`@while` 循环与 `@switch` 分支、`@if` 模式变量绑定（顶层单次求值缓存）、顶层/分支/循环内 `@{ ... }` 语句块（条件分支惰性执行）、块 lambda/事件 lambda/顶层 `async` 块 lambda、事件包装捕获模式变量与块局部、循环内成员对象调用包装、`e => ...` 输入事件；**仍不支持多参数/循环内 `async` lambda、循环内多语句块 lambda 与依赖循环变量的成员接收者、循环内模式绑定每项缓存、`@switch` `when`/范围/类型模式标签、`State<T>`/`Computed`/`Inject` 源生成器语义**；详见 [docs/supported-subset.md](docs/supported-subset.md) 与 [docs/csharp-subset.md](docs/csharp-subset.md)。
- **日期时间** 的 `Now`/`Today` 使用设备本地时区墙钟（与 .NET 一致），`UtcNow` 使用 UTC；`DateTimeOffset` 保存 UTC 时刻 + 偏移（`toPlain`/JSON 为带偏移 ISO 8601），`DateOnly`/`TimeOnly` 为纯值对象；无完整时区/夏令时换算。数值格式支持 `0.##` 可选小数位与 `00` 补零。`AwAUI.UI.Component.Invalidate()` 可在异步/定时器回调后手动刷新页面数据。`Guid` 以规范字符串表示并支持 `NewGuid/Parse/TryParse/Empty/ToString`。`JsonSerializer`/`JsonDocument`、`HashSet`/`SortedSet`/`SortedDictionary`、`TimeSpan.Parse/ParseExact`、`Encoding.UTF8`/Base64、`Enum` 辅助与扩展 LINQ 见 [docs/csharp-subset.md](docs/csharp-subset.md)。
- `Wx.Request(url[, method, body])` 返回原始响应字符串，强类型 JSON/请求头/错误模型封装待补。
- **平台能力适配**：`target` + `capabilities` 配置与 `capabilities.json` 报告；`Wx.ExportCardPng`（Canvas 2D 纸面卡片 → 相册/下载）、`Wx.NotifyForeground`、`Wx.RequestSubscribeMessage`（需真实模板 ID）、`Wx.ChooseTextFile` 桥接；`Capabilities.Supports` 编译期折叠 + 分支裁剪，`Platform.SetFloatingPet/SetTray/NotifyBackground` 在微信目标下编译期拒绝；详见 [docs/capabilities.md](docs/capabilities.md)。AwA.Arc/C# fluent UI 仍需手工移植为 `.awaui` 或自定义组件，不做自动整页翻译。
- 图表：Canvas 2D 后端 M1（柱状/折线/饼图/环形）并支持 AwAUI `<PieChart>/<LineChart>/<BarChart>` 标签与 `PieSlice`/`ChartSeries`/`ChartPadding`/`Color` 模型（v0.14）；更多图表类型、取消/十字线/缩放/拖拽、局部重绘与真机 iOS/Android/Skyline 验证待做（Issue #5/#6）。
- 自定义组件为 M3+：支持 props/事件/`usingComponents`/嵌套组件/自动发现、slot/children（默认/命名，含 fallback）、组件事件零参/`async`/带参数 lambda（带参数需能从子组件 `TriggerEvent` 静态推断 detail 类型；捕获 `@foreach` 变量与多参数 lambda 仍明确报错；JS behavior 页面仍仅纯方法名）、真实小程序每实例独立 C# 状态、源对象活 prop（v0.14 简单 owner 路径）、`State<T>` 跨 host 自动刷新、组件 C# 字符串字面量动态 class 的 WXSS 保留、有状态浏览器预览；**仍不支持非简单路径活对象（回退 JSON 拷贝）、ref/out 属性、外部 JS `Component` behavior；slot fallback 在真实小程序 WXML 的渲染取决于基础库（未真机验证，预览保证渲染）**；详见 [docs/components.md](docs/components.md)。
- **动态 class 推导（v0.12）为启发式**：只匹配 `styleSheet` 中实际存在的 class 选择器，不执行项目代码、不做表达式求值/跨变量传播，也不拼接插值或字符串拼接片段（`$"tone-{state}"`、`` `tone-${state}` ``、`"tone-" + state` 不会推导为 `tone-warning`）；未加引号的 JS 对象键与按空白分词后的带标点文本不扫描；此类动态类名请写完整字面量或保留在 `extraClasses`。`BuildResult.InferenceWarnings` 与 `PageBuildResult.InferredClasses` 独立于配置警告，不会导致 `--strict` 失败。
- WXML/WXSS 由微信重新排版，设计语言一致但非像素级还原。

## 许可

MIT（见 [LICENSE](LICENSE)）。示例与设计来自 [AwaLens](https://github.com/mrsealhh/awa-lens)（MIT）；图标造型参考 Lucide（ISC）；详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
