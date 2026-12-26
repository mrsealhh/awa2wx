# Changelog

## 0.14.0 — 2026-12-26

主题：运行时接线真实 AwaLens 页面——组件活 C# 对象 prop + `State<T>` 跨 host 自动刷新并接入真实 `FilterBar.awaui`；补齐 AwAUI.Charts 模型/标签到内建 Canvas 2D 图表、AwaLens 缺失图标、`@ondblclick` 双击语义、`@onwheel` 明确诊断与 v0.14 import 差距报告。

### Added

- **活 C# 对象 prop + `State<T>` 跨组件刷新（Issue #13）**：
  - `CSharpTranspiler`/`CSharpModels` 对源类型组件属性在 `__props` 标记 `"live": true`；新增 `LivePropAnalysis.cs` + `Components.cs` 识别简单 owner 路径（`Store`/`Store.Sub`/`@Store`/`@(Store)`）并输出内部 live token；普通字符串/字面量属性不会被误判；非简单路径表达式告警并回退 JSON 拷贝；`TemplateLowering` 保留 live 路径不被 `__tpl_*` 改写
  - `csharp-runtime.js` 组件在 attached/observer 时通过 `selectOwnerComponent()`（页面根回退 `getCurrentPages()`/pageId）解析父级真实 C# 实例；支持嵌套 owner 链、父级替换 Store 重新下发、detach 清理、live prop 不进组件序列化 data；无法解析时告警并保留旧值；预览 `wxml-shim.js` 通过 `__owner` 建立父子关联
  - `State<T>` 改为访问器 + 订阅表（相等值/`NaN` 抑制、`Peek` 不通知、`Set`/`Update`、`toPlain` 不变）；`Reactive.Batch`/`__cs.batch` 支持嵌套合并；`createPage`/`createComponent` 视图同步读取 State 时登记 host 依赖，变更在事件/批处理结束后自动刷新受影响 host（host 级粗粒度，配合既有 JSON diff）
  - `samples/awalens-store-mini` 新增字节级复制上游 `FilterBar.awaui`（MIT，零修改，哈希见 `logic/UPSTREAM.md`），页面暴露 `public LensStore Store` 与 `<FilterBar Store="Store" />`；Node 回归覆盖唯一共享 Store 实例、picker/op/input/Add 后页面与组件视图自动刷新、直接改 `State<T>` 无需事件/`Invalidate()`、字符串 prop 安全性；原 23 场景 LensStore .NET parity 继续通过
  - 限制：仅简单 owner 路径；`State<T>` 为 host 级粗粒度刷新；真实微信页面根 owner 解析依赖 `getCurrentPages()` 回退，未真机/DevTools 验证
- **AwAUI.Charts 兼容与标签降级**：
  - `AwauiPrelude.cs` 新增 `AwAUI.Color`（`FromRgb/FromRgba/Parse/Black/White/Transparent`）与 `AwAUI.Charts.PieSlice`/`ChartSeries`/`ChartPoint`/`ChartPadding`；`MarkupCSharpSynthesizer` 隐式 `using AwAUI.Charts`；`CSharpEmitter` 映射构造/对象初始化/颜色静态成员到运行时 `chartsApi`
  - `WxmlEmitter`/`TemplateLowering` 将 `<PieChart>`/`<LineChart>`/`<BarChart>` 降级到既有 `awa-chart`（slices/series/xLabels/categories、`InnerRadiusRatio > 0` → donut、`Height`/`Width` 响应式、`@ontap`、`f` 后缀数值、语句块表达式）；未知图表标签/缺必填属性/未知属性/子节点明确报错；原 `<Chart>` 输出不变
  - `awa-chart.js`/`wxml-shim.js` 透传新属性；`awa2wx-canvas.js` 向后兼容支持 `Slices` 逐片颜色、`Series.Points/Values`/`IsVisible`、环形孔洞命中、padding、grid/value labels、圆角柱、多序列柱/折线
  - 限制：`ShowSliceLabels`/`UsePortalTooltip`/`Smooth`/`ShowCrosshair`/`MaxRenderPoints`/`Width` 接收但为 no-op；`DonutChart`/雷达/散点等其它图表与完整 AwAUI.Charts 控件未支持；DisplayList/缩放/拖拽/局部重绘仍属 Issue #5
- **图标 / 事件 / import**：
  - `IconLibrary` 新增 `arrow-down-right`/`arrow-up-right`/`edit`/`more`/`sort`/`trash`（45+）；静态 `<AppIcon Name>` 未知图标编译期报错；动态名保持不变
  - `@ondblclick` 实现 WXML 无原生 dblclick 的真实双 tap 语义：`bindtap="__awa2wx_dblclick"` + `data-dblclick`/`data-dblclick-id`，每个 host 320ms 待定 tap，不同 handler/目标不串触发，第二次触发一次并带 `type="dblclick"`；C# 页面/组件与 JS behavior 页面（按需包装 `Page(config)`）以及预览两次 click 均生效；hide/unload/detach 清理；自定义组件标签上的 `@ondblclick` 仍走 `bind:dblclick` 路径
  - `@onwheel` 保留明确 `CompileException`：说明 WXML 无 wheel 事件、`WheelEvent.DeltaY/PreventDefault` 无等价语义，指导改用显式按钮/触摸组件
  - `awa2wx import` 新增 `onDblClickEvents`/`onWheelEvents`/`externalCoreReferences`/`externalCoreNamespaces`/`externalCoreProjects` 检测；新 blocker `onwheel-event`、`external-core-dependencies`；`reactive-state-and-store` 为 partial；报告更新 v0.13/v0.14 能力边界、真实 AwaLens 迁移路径（`samples/awalens-store-mini` + live Store/Charts/事件状态），真实 dry import 记录 10 个 blocker 并如实保留构建错误
- **测试/文档**：新增 `V014LiveBindingTests.cs`（4）、`V014ChartsTests.cs`（5）、`V014IconEventTests.cs`（5）并扩展 `ImportTests.cs`（+1），总计 **205 tests**；刷新 README/AGENTS/llms/roadmap/architecture/csharp-subset/supported-subset/components/import/CHANGELOG、`THIRD-PARTY-NOTICES.md`、`samples/awalens-store-mini/{README,logic/UPSTREAM.md}` 与 `samples/chart-mini/AWAUI_CHARTS.md`

### Verification / Release

- `dotnet test`：205 passed；`scripts/verify.ps1` 全绿（9 示例 + Node 回归）
- Release 资产仅上传安装包（`Awa2Wx.Core.0.14.0.nupkg`、`Awa2Wx.Cli.0.14.0.nupkg`）；不附截图或额外资产

## 0.13.0 — 2026-12-26

主题：真实上游 `AwaLens.LensStore`/`LensStore.Trend` 零修改编译 + .NET 23 场景 parity；补齐 C# 正确性门禁（`is` 模式变量、懒静态初始化、多 catch、参数个数重载等）与模板属性嵌套引号/`Store.*` 简单路径包装。

### Added

- **真实 LensStore 零改写编译 + 样本 `samples/awalens-store-mini`**：
  - 字节级复制上游 `LensStore.cs`、`LensStore.Trend.cs`（MIT，commit `0744bff`，零修改）与真实 `AwaLens.Core` 11 文件；`SampleCatalog` adapter 与 `StubWorkbook.cs`（仅 `ImportBytes` 最小桩）明确标注非上游
  - `expected.json` 由仓库外 .NET 10 harness 引用真实上游源码 + AwAUI 0.3.8 运行生成；`verify.js` 在 Node 对比 23 个场景（`LoadSample` 两种重载、初始 orders 620×12、筛选/清除、搜索/排序/分页、透视聚合/配置、CSV/JSON 导出确定性、视图保存/应用、趋势粒度/窗口/缩放/聚合/归一化/周期、CSV 导入与空输入异常、`ImportBytes` stub 异常、页面事件、偏好持久化），数值容差 `1e-6 + 1e-9*|expected|`，时间戳/随机 id 归一化
  - `logic/UPSTREAM.md` 记录全部哈希与 fixture 生成方法；`scripts/verify.ps1` 接入构建与 Node 回归；限制：真实 Workbook/XLSX 解析未实现、UI 仅最小页面、真机/DevTools 未跑
- **C# 正确性门禁**：
  - `is` 模式变量声明块级提升 + 匹配条件内赋值（`is { } v`、`is not { } v`、`is int n`、属性模式绑定；短路失败不写入；表达式体/无提升位置明确报错），修复 `is not { } v` 生成未绑定变量的静默误编译
  - 多 `catch` 子句按异常类型分派（`__cs.error` 携带 `csType`、`__cs.isException` 匹配源码异常继承链与常见 BCL 层次近似，未命中原样重抛；`when` 过滤器仍拒绝）
  - 静态字段/静态自动属性惰性初始化：所有类声明后再定义 `Object.defineProperty` 访问器 + `__awa2wxInitStatic` 幂等守卫，静态方法/getter/setter 入口 `__cs.ensureStatic`，消除源码文件顺序 TDZ 与跨类型静态调用读到未初始化字段；`const` 直接延后赋值
  - `object.ReferenceEquals(a,b)`、`x as T` 类型擦除透传、`new List<T>(source) { items }`、非泛型 `Enum.IsDefined(typeof(TEnum), value)`/`Enum.Parse/GetName/GetNames/GetValues(typeof(TEnum), ...)`
  - **非泛型方法重载**：按参数个数/可选参数范围分派（`Name$N` + `Name(...args)` dispatcher），支持实例/静态及异步重载；参数个数区间重叠（默认参数/`params`）、跨继承重载与仅类型不同的同参数个数重载明确 `CompileException`；`LoadSample(string)`/`LoadSample(string, bool)` 零改写工作
- **模板修复**：
  - `AwauiParser` 属性扫描支持 `@Identifier(...)`/`@Obj.Fn(...)` 简写调用内嵌与属性同引号的字符串/字符实参（`class="@PickerClass("col")"`）
  - C# 模板模式下，顶层简单成员路径含 `Store.`/`LensText.`/`Invariant` 等禁止 token 时不再 `KeepSimple` 原样输出，而是合成 `__tpl_*`/`__tpl_cond_*` 包装属性（WXML 输出 `{{__tpl_N}}`）；普通 JS 兼容子集页面仍按禁止列表报错
  - 上游 `FilterBar.awaui` 原始 markup + `@code` 在最小桩逻辑下通过模板编译（WXML 无原始 `Store.`/`LensText.`）；真实共享 Store 活对象绑定、`@onwheel/@ondblclick`、AwAUI.Charts 适配仍未做（后续 issue）
- **测试/文档**：`V013CorrectnessTests.cs`（6 用例）+ `V013TemplateFilterTests.cs`（3 用例）；总计 **190 tests**；刷新 README/AGENTS/llms/roadmap/csharp-subset/supported-subset/import/architecture/CHANGELOG 与 `THIRD-PARTY-NOTICES.md`

### Verification / Release

- `dotnet test`：190 passed；`scripts/verify.ps1` 全绿（9 示例 + Node 回归）
- Release 资产仅上传安装包（`Awa2Wx.Core.0.13.0.nupkg`、`Awa2Wx.Cli.0.13.0.nupkg`）；不附截图或额外资产

## 0.12.0 — 2026-12-26

主题：解决 issue #4（CSS 嵌套与 `@media`）与 issue #2（动态 class 自动推导），并补充 DevTools pigdesk 场景。

### Added

- **CssTools 嵌套 CSS + `@media`（Issue #4）**：
  - 递归规则树 + 扁平化：后代嵌套、`&`（`:hover`/`>`/复合/反向/相邻）、多选择器笛卡尔积、声明与嵌套并存合并；顶层 token 规则保持；嵌套 `@media` 裸声明归属外层选择器
  - 顶层/规则内 `@media` 保留并按可达 class 逐规则过滤、空块丢弃、被引用 `@keyframes` 提升；预览 `ToPreviewCss` 兼容
  - 不支持的 at-rule（`@supports`/`@layer`/`@container`/`@import`/`@theme` 等）不再静默：安全跳过并记录 `CssAnalysis.Diagnostics`（`css-unsupported-at-rule`），`REPORT.md` 输出 `## CSS diagnostics`
  - 扁平 CSS 输出字节级回归锁定；`samples/awalens-mini` 因保留 4 个 `@media` 块增加规则（预期修复）；`CssNestedTests` 9 个用例
- **动态 class 自动推导（Issue #2）**：
  - 新增 `ClassInference.cs`：扫描页面 `data`/`runtime`/`behavior` JS 字符串/模板字面量片段，`component` 页 `csharp.sources` 与 `@code` C# 普通/逐字/原始/插值字符串字面量；提取合法 class token 并与 `styleSheet` class 选择器（含嵌套规则/`@media`）求交；命中项在 `CssTools.Analyze` 前加入 `UsedClasses`；`extraClasses` 并集保留；无 `styleSheet` 跳过；C# 提取按构建缓存
  - 可解释：`PageBuildResult.InferredClasses`（排序）、`BuildResult.InferenceWarnings`（独立于 `ConfigWarnings`，不影响 `--strict`）、`REPORT.md` 每页 `- Inferred dynamic classes:`；`ClassInferenceTests` 9 个用例
  - 限制：不拼接插值/字符串拼接片段（`$"tone-{state}"` 等需完整字面量或 `extraClasses`）；未加引号 JS 对象键不扫描；组件 WXSS 保留既有组件 C# token 启发式
- **DevTools 自动化**：新增 `pigdesk` 场景（模拟器真实操作 `samples/pigdesk-mini` 选餐/记账/账本/计时/养成/会员证 PNG 导出/睡眠弹层，0 异常）；文档更新

### Verification / Release

- `dotnet test`：180 passed（162 + 9 + 9）；`scripts/verify.ps1` 全绿（8 示例 + Node 回归）
- Release 资产仅上传安装包（`Awa2Wx.Core.0.12.0.nupkg`、`Awa2Wx.Cli.0.12.0.nupkg`）

## 0.11.0 — 2026-12-26

### Added

- 原生 WXML 容器标签（社区 PR #12 by @AnkitPorwal04，合并 `c593a3b`）：`textarea`、`label`、`swiper`、`swiper-item`、`picker` 内置映射；标签专用属性白名单；`textarea` 拒绝子内容并输出自闭合 `value` 写法；新增 `@onlinechange`/`@onkeyboardheightchange`/`@onanimationfinish`/`@ontransition`/`@oncancel`/`@oncolumnchange` 事件映射
- 浏览器预览：`wxml-shim.js` 修复自闭合 `<textarea />` 的 HTML 解析问题，支持 textarea 初始值/input 事件、label 关联与 swiper/picker 结构保留（结构性预览）
- 13 个 `EmitterTests` 回归用例；`docs/supported-subset.md` / `docs/configuration.md` / README 更新

### Notes

- 审核验证：`dotnet test` 162 passed；`scripts/verify.ps1` 全绿（8 示例 + Node 回归）；PR 合并后 main CI success；issue #1 自动关闭
- Release 资产仅上传安装包（`Awa2Wx.Core.0.11.0.nupkg`、`Awa2Wx.Cli.0.11.0.nupkg`）

## 0.10.0 — 2026-12-26

主题：语言 `out` 参数/元组/解构与 AwAUI State shim、自定义组件 M3、以及真实 `AwaLens.Core` 逻辑编译与 .NET parity 样本。

### Added

- **真实 AwaLens 逻辑样本 `samples/awalens-logic-mini`**：
  - 字节级零修改复制 `awa-lens`（commit `0744bff`，MIT）11 个逻辑源文件：`Contracts.cs`、`TimeSeriesContracts.cs`、`CellParsers.cs`、`CsvParser.cs`、`CsvImportImpl.cs`、`LensTextImpl.cs`、`DatasetBuilder.cs`、`InsightsBuilder.cs`、`QueryImpl.cs`、`TimeSeriesImpl.cs`、`TimeSeriesMathImpl.cs`；保留上游 LICENSE 与 `UPSTREAM.md`（SHA-256 记录）
  - `AwaLensSamples.cs` 仅替换反射/内嵌资源的 `SampleCatalog`（内嵌与上游一致的 `orders.csv`/`saas.csv`）；`LensLogicPage.cs` + `Logic.awaui` 展示透视表、洞察/画像循环、区域过滤事件、3 个 `<Chart>`
  - `verify.js` 驱动 6 个场景、对比 32 个视图成员与 .NET 生成的 `expected.json`：**0 diff**；真实路径覆盖 CSV 解析/引号/BOM、类型推断/画像/直方图/质量评分、洞察（缺失/重复/趋势/集中度/IQR 离群/相关性）、查询过滤与透视（Sum/Average/Count/Min/Max）、CSV/JSON 导出、时间序列构建/查询/同期对比/数学指标、LensText 格式化
- **真实代码驱动的编译器/运行时修复**（`RealLogicSliceTests`）：
  - 交错数组 `new T[n][]`、目标类型 `new(...)` 用于 BCL 类型、`ArgumentNullException.ThrowIfNull`、`Math.Round(x, MidpointRounding)`
  - 元素访问 `++`/`--` 读改写、`string.Trim/TrimStart/TrimEnd` 字符集参数
  - `DateTime`/`DateTimeOffset`/`DateOnly`/`TimeOnly`/`TimeSpan` 值类型作为 `HashSet`/`Dictionary`/`SortedDictionary` 键；`List<T>.AsReadOnly()` 活视图；`DateTime.Ticks` 亚秒按 128-tick 网格向下取整保证跨日边界
- **用户自定义 `out` 参数**（`V010LanguageTests`）：方法/局部函数 out 参数回调槽实现；`out var`/`out existing`/`out _`/多 out/`if`/`&&`/`||`/循环条件/命名实参
- **元组 / ValueTuple 与解构**：元组字面量与命名元素、`.ItemN`/命名访问、`(string Bg,string Fg)[]`/`List<(int,string)>`、`==`/`!=` 元素递归比较、`ValueTuple.Create`、`default((int,string))`；`var (a,b)`、`(int x,int y)`、`(a,b)=(b,a)` 交换、丢弃 `_`、嵌套解构、`foreach (var (k,v) in dict)`；JS 数组 + 非枚举别名，`toPlain`/JSON 为数组
- **AwAUI 兼容 shim**：`AwAUI.UI.State<T>`（`Value/Peek/Set/Update`、目标类型 `new(v)`）、`AwAUI.UI.Reactive.Batch`（同步执行）、`AwAUI.Platform.PreferencesStore`（`__cs.prefs` 内存 + `wx.*StorageSync`/`localStorage`）
- **自定义组件 M3**：
  - 真实小程序每实例独立 C# 状态（`createComponent(() => new C#())` 工厂 + 实例映射；旧对象形式兼容）
  - `async () => { await ... }` / `async () => Method()` / `(e) => ...` / `async (e) => ...` 组件事件 lambda；`ComponentEventDetailResolver` 从子组件 `TriggerEvent` payload 推断类型并生成强类型 `__evt_cN` 包装
  - `<slot>fallback</slot>` 与命名 slot fallback；组件动态 class 字面量纳入 WXSS 抽取（启发式）
  - `samples/component-mini` 升级 + `ComponentM3Tests`
- **测试/文档**：149 个 xUnit + 8 个示例构建/Node 回归；README/AGENTS/llms/roadmap/architecture/csharp-subset/supported-subset/components/THIRD-PARTY-NOTICES 刷新

### Notes

- Release 资产仅上传安装包（`Awa2Wx.Core.0.10.0.nupkg`、`Awa2Wx.Cli.0.10.0.nupkg`），不附截图或额外资产。

## 0.9.0 — 2026-12-26

主题：v0.8（模板 lowering M3、BCL M3、配置 Schema/CLI DX）+ v0.9（语言语法与 comparer/BCL 对齐、平台能力适配）合批发布。

### Added

- **语言语法/BCL 对齐（v0.9）**：
  - 命名实参（方法/构造函数/对象创建/扩展/LINQ/BCL 调用，位置+命名混用、可选参数默认值跳过、`params` 展开）
  - C# 12 集合表达式 `[]`/`[a,b]`/`[..items, x]` 目标类型化到数组/`List<T>`/`HashSet<T>`/`SortedSet<T>`/常用集合接口
  - 范围/索引 `a[^1]`、`a[1..3]`、`a[..^1]`、`s[1..^1]`（数组/string/List 读写与切片，越界 `RangeError`）
  - 用户 `Exception` 子类（JS `extends Error`、`base(message)`）、`throw` 表达式
  - `StringComparer.Ordinal/OrdinalIgnoreCase/InvariantCulture*`：`Dictionary`/`HashSet`/`SortedDictionary`/`SortedSet` 构造比较器，`List.Sort(comparer)`/`GetRange`，LINQ `ThenBy/ThenByDescending` 及 `OrderBy*`/`Distinct`/`Contains`/`ToDictionary`/`GroupBy` 比较器重载
  - `Array.Empty/Sort/IndexOf/Exists/Find/FindIndex`、`Enumerable.Range/Repeat/Empty`、`double/float.IsNaN/IsInfinity/IsFinite`、`char` 判定/大小写、`string.Compare/CompareOrdinal/Equals`、`Uri.EscapeDataString/UnescapeDataString`、`NumberStyles.AllowThousands` TryParse、`ToString("R")`
- **模板 lowering M3（v0.8）**：
  - `@for`/`@while`（1000 次上限）/`@switch`（常量标签+`default` → `wx:if/elif/else`）
  - 循环内 `@{ ... }` 语句块（每项字段，嵌套循环外层局部可用）
  - 分支语句块惰性执行（非活动分支不求值并重置字段）、顶层模式绑定单次求值缓存（`__tpl_eval_N`）
  - 事件包装捕获模式变量/块局部、顶层 `async` 块 lambda、循环内成员对象调用 `() => Store.Delete(item.Id)`
- **BCL M3（v0.8）**：
  - `DateTimeOffset`（UTC 时刻+偏移、解析/格式化/换算/Unix 时间/ISO JSON）、`DateOnly`/`TimeOnly`
  - `SortedSet<T>`/`SortedDictionary<K,V>`（自然顺序、集合操作/范围/按键序迭代；不支持自定义 `IComparer<T>`）
  - `TimeSpan.Parse/ParseExact/TryParseExact`；`Encoding.UTF8.GetBytes/GetString`（纯 JS UTF-8）与 Base64
  - `JsonSerializer`/`JsonDocument` 支持新类型与有序集合
- **配置 Schema / CLI DX（v0.8）**：
  - `schema/awa2wx.schema.json`（draft 2020-12，`$schema` 支持）
  - 未知配置字段警告（JSON 路径 + did-you-mean）、空 `csharp.sources` 警告、`--strict`、`BuildResult.ConfigWarnings`、`REPORT.md` Config warnings
  - `awa2wx analyze --json`（结构化 `AuditReport`）与 `awa2wx inspect <projectDir> [--json]`
- **平台能力适配（并发合入）**：`target`/`capabilities` 配置与 `capabilities.json`；`Wx.ExportCardPng`、`Wx.NotifyForeground`、`Wx.RequestSubscribeMessage`、`Wx.ChooseTextFile`、`Awa2Wx.Capabilities.Supports` 编译期折叠裁剪；`Platform.SetFloatingPet/SetTray/NotifyBackground` 微信目标编译期拒绝；见 `docs/capabilities.md`；`samples/pigdesk-mini` 增加导入导出/持久化兼容与 `PigImport`
- **测试/文档**：136 个 xUnit（`LangParityTests`、`TemplateLoweringM3Tests`、`BclM3Tests`、`ConfigDxTests`、`CapabilityTests` 等）；7 个示例构建 + Node 回归；README/AGENTS/llms/roadmap/configuration/csharp-subset/supported-subset/capabilities 刷新

### Notes

- 本版本合并了并行会话的 `capabilities`/`PigImport` 工作（已快照保留并解决冲突）。
- Release 资产仅上传安装包（`Awa2Wx.Core.0.9.0.nupkg`、`Awa2Wx.Cli.0.9.0.nupkg`），不附截图或额外资产。

## 0.7.0 — 2026-12-26

主题：模板 lowering M2 + BCL M2 / LINQ + 自定义组件 M2 + 静态资源与大型示例（PigDesk）。

### Added

- **模板 lowering M2**（`TemplateLowering.cs`）：
  - 任意层级嵌套 `@foreach`：外层包装项持有 `__loop_M` 子列表，子包装项持有 `__parent`；跨层表达式/条件/helper/`@key`/事件参数；同名嵌套变量报错
  - `@if` 模式变量绑定：`is { Length: > 0 } x`、`is { } x`、`is int n && ...`（顶层与循环内），生成匹配/绑定访问器 + 短路保护；嵌套子模式显式报错
  - 内联 `@{ ... }` 语句块：局部声明/赋值/表达式语句 → 生成字段 + `internal __tplRefresh()`（`toViewData` 前调用）；词法作用域；循环内明确报错
  - 顶层/输入事件块 lambda（`() => { ... }`）→ `__evt_N` 包装；循环内单方法块 lambda 降为 `__event`
  - 新增 `markup` AST 节点 `MarkupStatementBlock`，WXML 忽略该节点
- **BCL M2 / LINQ**：
  - `System.Text.Json`：`JsonSerializer.Serialize(value[, options])`（`WriteIndented`、`CamelCase`、`PropertyNameCaseInsensitive`）、`Deserialize<T>`（primitive/List/Dictionary/数组/HashSet/Guid/DateTime/源码 class 与 record 递归嵌套）、`JsonDocument.Parse` + `JsonElement` 最小 API（`ValueKind/GetProperty/TryGetProperty/Get*/EnumerateArray/EnumerateObject`）；不支持的 options/成员/目标类型编译期报错
  - `Guid`：`NewGuid/Empty/Parse/TryParse(out)/new Guid(str)/ToString("N"|"D"|"B"|"P")/Equals/CompareTo`；canonical 小写字符串表示
  - `HashSet<T>`：构造/集合初始化器、`Add/Remove/Contains/Clear/Count`、`UnionWith/IntersectWith/ExceptWith/SymmetricExceptWith/IsSubsetOf/IsSupersetOf/Overlaps/SetEquals/ToArray/ToList`、`foreach`/LINQ 源、`toPlain` 数组
  - `Enum` 辅助：`Parse<TEnum>/TryParse<TEnum>(out)`（ignoreCase/标志逗号）、`GetNames/GetValues/IsDefined/GetName`；枚举 `.ToString()`/插值/拼接输出成员名
  - `DateTime` M2：`ParseExact/TryParseExact(out)`（单格式或格式数组）、`SpecifyKind`、`ToUniversalTime/ToLocalTime`；`Now/Today` 改用设备本地时区墙钟（`UtcNow` 仍 UTC）；数值格式 `0.##` 可选小数位与 `00` 补零
  - LINQ 扩展：`SelectMany`（含结果选择器）、`GroupBy`（`{ Key, Values }`/`.Count()`）、`ToDictionary`、`Single/SingleOrDefault`、`ElementAt/ElementAtOrDefault`、`Contains`、`Reverse`、`Concat`、`SkipWhile/TakeWhile`、`DefaultIfEmpty`、`Cast`、默认值重载、`Dictionary.GetValueOrDefault`
- **自定义组件 M2**（`ComponentEventLowering.cs` / `WxmlEmitter.cs` / `wxml-shim.js`）：
  - `<slot>` / `<slot name="x">` → WXML `<slot>`（命名 slot 自动 `multipleSlots`）；父级 children 保留父级作用域；`slot="x"` 透传；无 slot/未知 named slot/fallback/页面 `<slot>` 明确报错
  - 组件事件 lambda/带参调用：`@onpick="() => OnPick('stat')"`、`() => _ = AsyncCall()`、块 lambda、`OnPick('stat')` → 生成 `__evt_cN()`（`<markup>.evt.g.cs` + `__bindings`，Task 返回 Task）；JS behavior 页面/非 partial 类/参数化 lambda/捕获 `@foreach` 变量明确报错
  - 有状态浏览器预览：预览打包组件 WXML/JS/WXSS，`Component()` 实例按节点路径持久化，支持 props observer/生命周期/内部事件/`triggerEvent` 派发/slot/嵌套组件/移除 detach；无定义时回退占位
  - `ComponentConfig.CSharpTemplates` 为外部 partial 组件类开启模板 lowering
- **静态资源与大型示例**：`awa2wx.json.assets` 原样复制文件/目录到 `miniprogram/` 与 `preview/`（防越界/冲突）；`AwAUI.UI.Component.Invalidate()` 手动刷新视图；新增 `samples/pigdesk-mini`（PigDesk 完整移植，46 SVG 资源，全流程 `verify.js`）
- **示例/测试/文档**：105 个 xUnit（BclM2Tests、TemplateLoweringM2Tests、ComponentM2Tests、assets 等）；`samples/component-mini` 增加 slot/事件 lambda/预览 smoke；`docs/components.md`/README/AGENTS/roadmap/配置/子集文档刷新

### Fixed

- `catch (Exception)` 无变量声明时生成非法 JS（改用 `$ex`）
- 数字格式 `0.##`/`00` 与千分位补零细节修正
- `Guid` 与 `DateTime` 在并发分支中的重复实现合并（统一 `GuidApi` + 本地时区 `DateTime.Now`）

## 0.6.0 — 2026-12-26

让真实 AwAUI 项目「可导入、可用 `@code`/模板 C# 写页面、可用 Canvas 图表与自定义组件」。

### Added

- **`awa2wx import <sourceDir> --out <targetDir> [--name n] [--force]`**：有界扫描 AwAUI 项目，生成可构建骨架 + `IMPORT_REPORT.md` + `import-manifest.json`；自动识别页面/样式/C# 逻辑、生成 `awa2wx.json`（`markup.imports`、组件绑定或 JS 占位）、逐页预检与构建尝试（失败原文如实上报）、gap → Issue 映射
  - `@namespace` + `@code` 页面自动绑定为 C# 组件；`_Imports.awaui` 自动写入 `markup.imports`
- **BCL + `out` 支持**：
  - `DateTime`（构造/Now/UtcNow/Today/Parse/TryParse/属性/Add*/ToString 常用格式/运算）、`TimeSpan`、`StringBuilder`、`Regex`（实例/静态/Options/命名组）、`Convert`、`Stopwatch`
  - `out var` / `out Type` / `out _`：`TryParse`（int/long/short/byte/sbyte/uint/ulong/double/float/decimal/bool/DateTime）与 `Dictionary.TryGetValue`；宿主表达式/条件内均可用
  - `List.Insert/RemoveAll`、discard 赋值 `_ = expr`
- **`.awaui` `@code` 组件编译**：
  - `AwauiParser.ParseDocument` 捕获 `@code`/`@namespace`/`@using`（C# 字符串/注释/插值感知括号匹配，保留行号）；`MarkupCSharpSynthesizer` 生成带 `#line` 映射的 partial class 源
  - `[State] _field` 自动生成 PascalCase 属性包装；嵌套 `record`/`class`/`enum` 扁平化 `Outer_Inner`
  - `AwAUI.UI.Component` 最小 prelude stub、`OnMount`/`OnUnmount` 生命周期映射、`base.OnMount()` 安全降级、私有处理器可由 WXML 绑定、错误定位 `.awaui:line`
- **模板 C# 表达式 lowering**（`@code` 页面自动启用；`"csharpTemplates": true` 可显式开启组件页）：
  - 顶层 C# 表达式 / `@if` 条件 → `__tpl_*` / `__tpl_cond_*`
  - 单层 `@foreach` → `__loop_N` 包装项：成员透传、每项 helper/条件/class/复杂 key 计算
  - 事件：方法/lambda/async/输入 lambda（`AwAUI.InputEvent`）→ `__event`/`__evt_*` + `__bindings` 运行时注册
  - 不支持项（嵌套循环、块 lambda、多参数 lambda、`@if` 模式绑定、内联 `@{...}`）报 `.awaui:line`
- **`<Chart>` → `awa-chart` Canvas 2D 组件**：`Data/Height/Kind/ShowLegend/@ontap`；`awa2wx-canvas.js` 纯渲染器（bar/stacked/line/pie/donut + hitTest/tooltip）；DPR；浏览器预览 HTML `<canvas>` 同源绘制与点击命中
- **自定义组件 M1**：`awa2wx.json.components` 或 `components/<Tag>.awaui` 自动发现；`components/<kebab>/<kebab>.{wxml,wxss,js,json}` + 页面/组件 `usingComponents`（含嵌套/传递依赖）；`__props` → `Component.properties` observer + `syncPage`；`TriggerEvent` → `triggerEvent`；`createComponent()` 生命周期；父页面事件 `e.detail` 适配；预览占位
- **示例**：`samples/notes-mini`（纯 `@code` + 模板表达式 + BCL + `Wx` 存储持久化）、`samples/chart-mini`、`samples/component-mini`；`verify.ps1/sh` 覆盖 6 个示例
- **DevTools 自动化**：新增 `notes` 场景
- **文档**：`docs/components.md`、`docs/import.md`；README/AGENTS/配置/支持子集/架构/路线图刷新

### Changed

- `createPage` 生命周期扩展 `OnMount`/`OnUnmount` 映射；异步方法首个 `await` 前状态立即 flush；事件参数支持 `e.detail` 字符串/数字/布尔/对象（保留 input 的 `e.detail.value`）
- 测试：78 个 xUnit（新增 BCL/out、@code 构建、模板 lowering、Chart 构建与预览、自定义组件、import 升级、Canvas 渲染器、discard/List 等）

## 0.5.0 — 2026-12-26

补齐现代 C# 常用语法与运行时语义，修复编译器/运行时评审发现的问题，并完善脚手架与文档。

### Added

- C# `?.` / `?[]` 空条件链；`switch` 表达式（关系/逻辑/类型/声明/`var`/递归属性/位置模式）与扩展 `is` 模式
- 局部函数（箭头函数保留 `this`）、方法组作为委托、record/对象 `with { ... }`、C# 12 primary constructor 参数捕获
- Nullable 值类型 `.HasValue`/`.Value`；`virtual`/`override`/`abstract` 方法与属性支持（修复 override 误判为重载、abstract 属性被初始化）
- 异常映射：`new XxxException(...)` → `Error`、`ex.Message`/`StackTrace`、`throw;` 重抛；`Task.WhenAll(...)` 正确收集参数
- `awa2wx init <dir> --csharp` 生成 C# 组件 starter（`logic/HelloPage.cs` + `component` 配置）
- `Wx.Request(url)` / `Wx.Request(url, method, body)` 微信请求桥（小程序走 `wx.request`，浏览器/Node 走 `fetch`）
- 生命周期：`OnLoad(options)`（query 参数）、`OnShow`、`OnReady`、`OnHide`、`OnUnload`；异步方法首个 `await` 前状态立即 flush 到页面
- 字符串补齐：`Equals/LastIndexOf/Insert/Remove/ToCharArray/CompareTo`、`StringComparison` 忽略大小写、字符 `Trim`、数组分隔符 `Split`
- 测试：新增模式/空条件、语义修复、局部函数/with、运行时生命周期用例，总计 42 个 xUnit

### Fixed

- 块体 lambda 生成非法 JS、匿名对象在表达式位置缺少括号
- `foreach` 迭代变量误用 `const`（赋值抛 `TypeError`）→ `let`
- 元素访问复合赋值（`a[i] /= 2`、`a[i] ??= v`、字符串 `+=`）与重复求值问题；`switch` 语句缺 `break` 导致的 fall-through
- `new List<T>(capacity)` 被误当作拷贝构造返回空列表；`params` 数组实参未展开
- 外部枚举常量（如 `MidpointRounding.AwayFromZero`）未折叠为字面量
- `toPlain` 共享引用被错误置 `null`（现在只打断祖先循环引用）
- `Math.Round` 未按 C# 默认银行家舍入；`LINQ Min/Max` 字符串返回 `NaN`/大数组栈溢出；`Average` 忽略 selector
- 对 `null` 字符串调用实例方法错误返回空串（现抛 `TypeError`）；`str()` 忽略自定义 `ToString()`
- `Wx.Request` 响应为对象时未序列化；`__event` 参数缺失时错位
- 文档：刷新 `README`/`AGENTS`/`docs/*` 中过时的 v0.1/v0.3 描述；`tools/snapshot-to-cs/README.md`；CI 增加 JS/Python 语法检查

## 0.4.0 — 2026-12-26

真实 AwaLens 页面切换为 **C# → JS 控制器驱动**，补齐异步与微信 API 桥，并修复大数据 C# 编译性能。

### Changed

- `samples/awalens-mini` 删除手写 JS `behavior/`、`runtime/`、`data/`；改为 `logic/OverviewPage.cs` + `logic/LensModels.cs` + `logic/SnapshotData.cs`，由 awa2wx 编译为 `generated/csharp.js` + 自动生成的 `pages/overview/overview.js`（`createPage`）
- `.awaui` 模板改写为 C# 视图模型（PascalCase 绑定、`@DarkClass`、`@Table.Summary` 等）
- `tools/snapshot-to-cs/snapshot_to_csharp.py`：从 AwaLens.Core 快照生成强类型 C# 数据（本版本生成 `SnapshotData.cs`，175 KB）
- AwaLens 示例包体约 276 KB；C# 编译 ~1.4s，整个示例构建约 2s

### Added

- C# `async`/`await`（方法/lambda），`Task` / `Task<T>` → Promise；`Task.Delay`、`Task.FromResult`、`Task.CompletedTask`
- 内置微信 API 静态桥 `Wx`（`ShowToast / ShowLoading / HideLoading / SetStorage / GetStorage / RemoveStorage / SetClipboard / GetClipboard / VibrateShort / ShowModal`）：小程序走真实 `wx.*`，浏览器/Node 走内存/console 降级
- 组件异步方法：Promise resolve 后自动 `syncPage()`；`OnLoad`/`OnShow` 支持异步
- `CSharpEmitter` 大型对象/集合初始化器语法快路径（避免 Roslyn 语义查询热点），修复大文件编译 196s → 1.4s
- 测试：37 个 xUnit（新增 async/Wx 桥测试、AwaLens C# 编译断言）
- 开发者工具 `tools/devtools-verify --scenario awalens` 适配 C# 页面模型并通过

### Verified

- 微信开发者工具 `2.02.2611301` 模拟器：AwaLens C# 页面（示例切换、搜索 174 行、SaaS、深色）与 Todo C# 页面（添加/切换/筛选）均通过，0 日志 / 0 异常
- `samples/awalens-mini`、`samples/todo-mini`、`samples/hello-mini` 构建 + Node 回归通过
- `scripts/verify.ps1` 全绿

## 0.3.0 — 2026-12-25

核心：基于 Roslyn 的**受限 C# → JS 编译**落地，页面逻辑不再必须手写 JS。

### Added

- `Awa2Wx.Core.CSharp`：Roslyn 解析/语义模型 + 类型/语句/表达式发射器
  - class / struct / record / static class / enum，字段/属性/计算属性/方法/构造函数
  - if / for / foreach / while / do / switch / try-catch / return / break / continue / throw
  - 字符串插值（含格式）、lambda、LINQ 子集、`List<T>` / `Dictionary<K,V>`、对象/集合初始化器、`is null`、casts
  - 不支持构造明确抛出 `CompileException`（async、重载、泛型方法、ref/out、装饰器等）
- `runtime/awa2wx-runtime.js`：`List` / `Dictionary` / LINQ / 字符串包装 / Math / 格式化 / `toPlain`
- 页面 `component` 模式：`public` 可读成员 → 视图 data；`public` 方法 → Page 事件包装；`__event` 按 `__methods` 做参数类型转换；`syncPage` 顶层 diff `setData`；`OnLoad` / `OnShow` 生命周期
- `samples/todo-mini`：C# 页面组件 + 模型的完整 Todo 示例（**无手写 JS behavior**），含 `verify.js`
- 同源一致性测试：同一段 C# 分别在 .NET 与编译后 JS 中执行并比较结果
- `tools/devtools-verify` 新增 `todo` 场景，在真实微信开发者工具模拟器验证 C# 编译页面（输入添加/切换/筛选，0 异常）
- `docs/csharp-subset.md` 详细说明支持范围、语义差异与限制

### Changed

- 版本号升级至 0.3.0；`core` 依赖 `Microsoft.CodeAnalysis.CSharp` 5.12
- `scripts/verify.ps1|sh` 增加 `samples/todo-mini` 构建与 Node 回归；CI 上传 todo 示例产物
- 文档/README/roadmap 同步 C# → JS 能力与边界

### Verified

- 36 个单元/端到端测试全部通过（含 C#→JS 与同源一致性）
- `samples/todo-mini`：输入、添加、完成切换、筛选、删除、清除已完成的生成页面逻辑回归通过
- 微信开发者工具 `2.02.2611301` 模拟器：`todo` 页面真实点击/输入验证通过，0 日志 / 0 异常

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
