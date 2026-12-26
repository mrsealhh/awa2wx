# 路线图

## v0.14.0 — 活 Store prop + State 跨组件刷新 + AwAUI.Charts/图标/双击事件 + import 报告（当前版本）

主题：把 v0.13 的真实 LensStore 接入真实 `FilterBar.awaui`，实现活 C# 对象 prop 与 `State<T>` 变更刷新；补齐 AwAUI.Charts 标签/模型到内建 Canvas 2D 图表的适配、AwaLens 缺失图标与 `@ondblclick` 双击语义，并刷新 `awa2wx import` 差距报告。

### 运行时接线：活对象 prop / State / 真实 FilterBar
- [x] **活 C# 对象 prop（v0.14）**：`CSharpTranspiler` 为源类型组件属性在 `__props` 标记 `"live": true`；新增 `LivePropAnalysis.cs` + `Components.cs` 识别简单 owner 路径（`Store` / `Store.Sub` / `@Store` / `@(Store)`）；`WxmlEmitter` 对 live prop 输出保留 token（`__awa2wx_live__:<path>`），普通字符串/字面量属性不误判；非路径表达式给警告并回退 JSON 拷贝；`TemplateLowering` 在 C# 模板页阻止 `@(...)`/`__tpl_*` 改写吞掉 live 路径
- [x] **运行时解析与降级**：`csharp-runtime.js` 在组件 attached/observer 时通过 `selectOwnerComponent()`（页面根组件回退 `getCurrentPages()`/pageId）解析 owner C# 实例上的真实对象；支持嵌套组件 owner 链、父级替换 Store 后重新下发、detach 清理；无法解析时打印明确警告并保留旧值；live prop 不进入组件序列化视图 data
- [x] **`State<T>` 通知与跨 host 刷新**：`State<T>` 改为访问器存储 + 订阅表，`Set`/`Update`/直接 `.Value =` 在值实际变化时通知（`Peek` 不通知；`NaN`/相等值抑制）；`Reactive.Batch`/`__cs.batch` 支持嵌套合并；`createPage`/`createComponent` 的 view sync 读取 State 时登记 host 依赖，变更在事件/批处理结束后自动刷新受影响 host（并非细粒度属性 diff，coarse host-level + 既有 JSON diff 跳过相同数据）
- [x] **预览 shim**：`wxml-shim.js` 组件实例暴露 `__owner`/`selectOwnerComponent()`，渲染时建立/更新父子 host 关系；预览中活 prop 与 State 自动刷新同样生效
- [x] **真实 FilterBar 样本**：`samples/awalens-store-mini` 新增字节级复制上游 `components/FilterBar.awaui`（MIT，SHA-256 记录在 `logic/UPSTREAM.md`）；页面控制器暴露 `public LensStore Store`、渲染 `<FilterBar Store="Store" />`；`verify.js` 用 fake WeChat host 驱动真实编译组件验证唯一共享 Store 实例、选择列/操作符/输入/Add 后页面与组件视图自动刷新、直接改 State 无需事件/`Invalidate()`、字符串 prop 不被 token 化；原 23 场景 LensStore .NET parity 继续通过
- [ ] 限制：真实微信 `selectOwnerComponent()` 对页面根组件返回 `null`，实现依赖 `getCurrentPages()`/pageId 回退，**尚未真机/DevTools 验证**（Issue #6）；非简单路径表达式回退 JSON 拷贝；`Store` 作为 public 只读视图属性仍会进入 page.data（约 80KB，生产可用 internal/private 引用规避）

### AwAUI.Charts 兼容与标签降级
- [x] **C# 模型兼容（`AwauiPrelude.cs`）**：`AwAUI.Color`（`FromRgb/FromRgba/Parse/Black/White/Transparent`）、`AwAUI.Charts.PieSlice`（`Label/Value/Color`）、`ChartSeries`（`Name/Color/Points/IsVisible/...`）、`ChartPoint`、`ChartPadding`；`MarkupCSharpSynthesizer` 隐式 `using AwAUI.Charts`；`CSharpEmitter` 将构造/对象初始化器/颜色静态成员映射到运行时 `chartsApi` helper
- [x] **标签 lowering（`WxmlEmitter`/`TemplateLowering`/`Awa2WxCompiler`）**：内建识别 `<PieChart>`/`<LineChart>`/`<BarChart>` 输出既有 `awa-chart` 组件（不产生未知自定义组件）；支持 `f` 后缀数值、布尔、路径、`@expr`/`@(...)`/语句块局部；缺失必填属性/未知属性/子节点/错误 `@ontap`/未知 AwAUI 图表标签（`RadarChart`/`ScatterChart` 等）明确报错；原 `<Chart>` 输出字节级保持不变
- [x] **数据与后端**：`awa-chart.js`/`wxml-shim.js` 透传 `slices`/`series`/`xLabels`/`categories`/`kind=donut` 等属性；`awa2wx-canvas.js` 向后兼容支持 `Slices` 对象数组（逐片颜色）、`Series.Points/Values`、`IsVisible`、环形内半径与孔洞命中、padding、grid/value labels/圆角柱；多序列柱状/折线、饼/环形渲染与命中回归
- [ ] 限制/未生效参数：`Width` 仅响应式 100%、`ShowSliceLabels`/`UsePortalTooltip`/`Smooth`/`ShowCrosshair`/`MaxRenderPoints` 接收但不改变渲染（十字线/缩放/平移/局部重绘仍属 Issue #5）；完整 AwAUI.Charts 控件/颜色成员未模拟；标题、Y 轴范围等未支持属性明确拒绝

### 图标 / 事件 / import 报告
- [x] **IconLibrary 补齐**：新增 `arrow-down-right`、`arrow-up-right`、`edit`、`more`、`sort`、`trash`；静态 `<AppIcon Name="...">` 名称校验（未知图标明确报错，动态名保持不变）；覆盖 WXML/app.wxss mask/预览模板测试
- [x] **`@ondblclick` 双击/双 tap**：WXML 无原生 dblclick，降级为 `bindtap="__awa2wx_dblclick"` + `data-dblclick`/`data-dblclick-id`（320ms 窗口，每个 host 一个待定 tap，不同 handler/目标不串触发；第二次匹配触发一次并传入 `type="dblclick"` 事件）；C# 页面/组件注册 `__awa2wx_dblclick` 并在 hide/unload/detach 清理；JS behavior 页面仅在用到时包装 `Page(config)`；预览两次 click 同样工作；自定义组件标签上的 `@ondblclick` 仍走原 `bind:dblclick` 路径（上游用于原生 div，不受影响）
- [x] **`@onwheel` 决策**：保留明确 `CompileException` 并在错误中说明 WXML 无 wheel 事件、`WheelEvent.DeltaY/PreventDefault` 无等价语义，建议显式按钮或专用触摸组件；不静默伪造触摸事件
- [x] **`awa2wx import` 报告刷新**：新增 `onDblClickEvents`/`onWheelEvents`/`externalCoreReferences`/`externalCoreNamespaces` 与 `externalCoreProjects`；新增 blocker `onwheel-event`/`external-core-dependencies`，`reactive-state-and-store` 改为 partial；报告区分 v0.13/v0.14 已支持能力与仍为 manual 的活 Store/State 细粒度/Charts/事件/泛型等，针对真实 AwaLens 给出 `samples/awalens-store-mini` 迁移路径；真实 `F:\gitlab\awa-lens` dry import 记录 10 个 blocker（图表标签仍为真实构建 blocker，报告明确解释）
- [x] **测试/文档**：新增 `V014LiveBindingTests.cs`（4 用例）、`V014ChartsTests.cs`（5 用例）、`V014IconEventTests.cs`（5 用例）并扩展 `ImportTests.cs`（+1），总计 **205 tests**；`scripts/verify.ps1` 9 示例 + Node 回归全绿；更新 README/AGENTS/llms/roadmap/architecture/csharp-subset/supported-subset/components/import/CHANGELOG、`THIRD-PARTY-NOTICES.md` 与 `samples/awalens-store-mini/{README,logic/UPSTREAM.md}`

## v0.13.0 — 真实 LensStore 零改写编译 + C# 正确性门禁（上一版本）

主题：把审计发现的真实 `AwaLens.LensStore` 编译阻塞全部打通（保留诚实报错边界），以惰性静态初始化消除源码顺序导致的 TDZ/跨类型初始化隐患，并补齐按参数个数分派的非泛型重载与模板属性值嵌套引号/`Store.*` 简单路径问题。

### 真实 LensStore 零改写编译
- [x] **阻塞修复**：`object.ReferenceEquals` → `===`；`x as T` 类型擦除透传；`new List<T>(source) { items }` 支持构造实参+集合初始化器；非泛型 `Enum.IsDefined(typeof(TEnum), value)`/`Enum.Parse/GetName/GetNames/GetValues(typeof(TEnum), ...)`；多 `catch` 子句按类型分派（`__cs.error`/`__cs.isException` 与源码异常继承链，未命中重抛）；`is` 模式变量声明（`is { } v` / `is not { } v` / `is int n` / 属性模式绑定）块级提升并在匹配条件内赋值，表达式体等无法提升位置显式报错（修复 v0.12 的 `LensStore.Trend.cs:540` 静默误编译）
- [x] **重载**：按参数个数/可选参数范围分派的非泛型方法重载（`Name$N` + `Name(...args)` dispatcher；如 `LoadSample(string)` / `LoadSample(string, bool)`）；参数个数区间重叠（默认参数/`params`）、跨继承重载与仅类型不同的同参数个数重载仍明确报错
- [x] **静态初始化**：静态字段/自动属性初始化器延后到所有类声明后；非 `const` 字段经 `Object.defineProperty` 惰性访问器 + `__awa2wxInitStatic` 幂等守卫 + 静态方法/getter 入口 `ensureStatic`，源码文件顺序与跨类型静态方法链不再触发 TDZ 或读到未初始化值；`const` 在类声明后直接赋值
- [x] **真实样本 `samples/awalens-store-mini`**：字节级复制上游 `LensStore.cs` + `LensStore.Trend.cs`（MIT，commit `0744bff`，零修改）与真实 AwaLens.Core 11 文件 + `SampleCatalog` adapter + Workbook 最小桩；`expected.json` 由仓库外 .NET 10 harness 引用真实上游源码生成，`verify.js` 在 Node 回归并对比 **23 个场景**（两种 `LoadSample` 重载、筛选、透视、分页、CSV/JSON 导出、视图保存/应用、趋势窗口/粒度/归一化/周期、CSV 导入异常分支、stub `ImportBytes` 异常与偏好持久化；数值容差 `1e-6 + 1e-9*r`，时间/随机 id 归一化）；`logic/UPSTREAM.md` 记录全部 SHA-256 与 fixture 生成方法；不提交 .NET/二进制依赖
- [x] **测试/文档**：新增 `tests/Awa2Wx.Tests/V013CorrectnessTests.cs`（6 个用例）与 `V013TemplateFilterTests.cs`（3 个用例），全量 **190 tests** 通过；`scripts/verify.ps1|sh` 接入新示例并全绿（9 示例）；更新 `docs/csharp-subset.md`、`docs/import.md`、README/AGENTS/llms

### 模板与真实页面迁移
- [x] **属性值嵌套引号与 `Store.*` 简单路径包装（v0.13）**：`AwauiParser` 属性扫描支持 `@Identifier(...)`/`@Obj.Fn(...)` 简写调用内嵌与属性同引号的 C# 字符串/字符字面量（如 `class="@PickerClass("col")"`），不再误判 `Unterminated method call`；C# 模板模式下含 `Store.`/`LensText.`/`Invariant` 等禁止 token 的顶层简单成员路径不再走 `KeepSimple` 原样输出，而是生成 `__tpl_*`/`__tpl_cond_*` 包装属性（WXML 输出 `{{__tpl_N}}`，生成组件内按 `Store` 求值）；普通 JS 兼容子集页面的禁止 token 报错保持不变；`V013TemplateFilterTests` 3 个用例，上游 `FilterBar.awaui` 原始 markup 在最小桩逻辑下完整通过模板编译（WXML 无原始 `Store.`/`LensText.`）
- [x] **v0.14 已落地（见上）**：活 AwAUI 对象/共享 `Store` prop、`State<T>` 主机级依赖刷新、`@ondblclick` 双击与 `@onwheel` 明确诊断、AwAUI.Charts 模型与 `<PieChart>/<LineChart>/<BarChart>` 降级、AwaLens 缺失图标补齐；完整 `MainView` 自动迁移仍是非目标

## v0.12.0 — CssTools 嵌套 CSS & `@media`（Issue #4）+ 动态 class 推导（Issue #2）（上一版本）

### CssTools 嵌套 CSS & `@media`
- [x] **嵌套 CSS 扁平化**：递归规则树解析任意深度嵌套；后代、`&`（hover/子代/复合/反向/相邻）、多选择器笛卡尔积展开为 WXSS 标准选择器；并列声明保留在父规则；Token 仅顶层抽取；嵌套 `@media` 中的裸声明归属外层选择器。
- [x] **`@media` 支持**：顶层与规则内嵌套媒体块逐条执行可达 class 过滤，无命中规则时整块丢弃；媒体块内被引用 `@keyframes` 提升保留；预览 `ToPreviewCss` 兼容扁平规则与媒体块。
- [x] **at-rule 诊断**：`@supports`/`@layer`/`@container`/`@import`/`@theme` 等不支持 at-rule 安全跳过并记录 `CssAnalysis.Diagnostics`（`warning` / `css-unsupported-at-rule`），`REPORT.md` 输出 `## CSS diagnostics`，不再静默吞掉。
- [x] **测试/文档**：`tests/Awa2Wx.Tests/CssNestedTests.cs`（9 用例）；更新 `docs/supported-subset.md`、`docs/architecture.md`、README；`awalens-mini` 因支持 `@media` 新增 4 个媒体块属预期修复。

### 动态 class 推导
- [x] **页面动态 class 自动推导**：新增 `src/Awa2Wx.Core/ClassInference.cs`，在 `CssTools.Analyze` 前收集页面候选 class（`data`/`runtime`/`behavior` JS 字符串/模板字面量片段；`component` 页全部 `csharp.sources` 与 markup `@code` 块合成的 C# 源中的普通/逐字/原始/插值字符串字面量），与 `styleSheet` class 选择器（忽略注释、声明值、字符串，兼容嵌套规则/`@media` 块）求交；仅匹配项加入 `UsedClasses`，`extraClasses` 保持并集，无 `styleSheet` 时跳过；C# 源 token 按构建缓存
- [x] **可解释性/诊断**：`PageBuildResult.InferredClasses`（ordinal 排序）、`BuildResult.InferenceWarnings`（每页一条启发式提示，独立于 `ConfigWarnings`，不会触发 `--strict`）、`REPORT.md` 每页 `- Inferred dynamic classes: ...` / `none`
- [x] **测试/文档**：`tests/Awa2Wx.Tests/ClassInferenceTests.cs`（9 个用例）；更新 `docs/configuration.md`、`docs/supported-subset.md`、`docs/architecture.md`、README/AGENTS/llms.txt
- [ ] 限制：不拼接插值/字符串拼接片段（`$"tone-{state}"`、`` `tone-${state}` ``、`"tone-" + state` 不会推导为 `tone-warning`），不做表达式求值或跨变量传播；未加引号的 JS 对象键不扫描；字面量按空白分词（带标点/拼接文本不拆分）；仍需完整字面量或 `extraClasses` 覆盖动态拼接类名；组件 WXSS 继续使用既有组件 C# token 启发式

## v0.11.0 — 原生 WXML 容器标签（PR #12，上一版本）

- [x] 内建标签 `textarea`/`label`/`swiper`/`swiper-item`/`picker`（含属性和 children 规则、textarea 子内容明确报错）；新增事件 `linechange`/`keyboardheightchange`/`animationfinish`/`transition`/`cancel`/`columnchange`
- [x] 浏览器预览 `wxml-shim.js` 修复自闭合 `<textarea />` HTML 解析问题，保留 `label`/`swiper`/`picker` 结构与基础交互（结构性预览，不模拟微信原生轮播/选择器弹层）
- [x] 13 个回归测试（`EmitterTests`），文档更新；社区贡献 PR #12 已审核合并（本地 162 tests + 8 samples + verify.ps1 全绿，CI 通过）

## v0.10.0 — 自定义组件 M3 + out 参数/元组/State shim + 真实 AwaLens.Core 逻辑样本

主题：让自定义组件在真实小程序里具备独立实例状态与更强事件能力；补齐真实 `AwaLens.Core` 逻辑依赖的 `out` 参数/元组/解构和最小 `State<T>`/`Reactive.Batch`/`PreferencesStore` 兼容层；用真实上游逻辑与 .NET parity 验证编译器。

### 真实 AwaLens.Core 逻辑样本
- [x] **`samples/awalens-logic-mini`**：从 `awa-lens` commit `0744bff` 字节级零修改复制 11 个 MIT 逻辑源文件（`Contracts`/`TimeSeriesContracts`/`CellParsers`/`CsvParser`/`CsvImportImpl`/`LensTextImpl`/`DatasetBuilder`/`InsightsBuilder`/`QueryImpl`/`TimeSeriesImpl`/`TimeSeriesMathImpl`）；`AwaLensSamples.cs` 仅替换依赖反射/内嵌资源的 `SampleCatalog`（内嵌与上游一致的 `orders.csv`/`saas.csv`）；`LensLogicPage.cs` + `pages/Logic.awaui` 展示透视表/洞察/画像/区域过滤/3 个 `<Chart>`；`verify.js` 6 场景 × 32 视图成员与 .NET `expected.json` 全部一致（0 diff）
- [x] **真实代码驱动的编译器/运行时修复**（带 `RealLogicSliceTests` 与 .NET parity）：交错数组 `new T[n][]`、BCL 目标类型 `new(...)`、`ArgumentNullException.ThrowIfNull`、`Math.Round(x, MidpointRounding)`、元素访问 `++`/`--`、字符串 `Trim` 字符集、日期时间值类型作为 `HashSet`/`Dictionary`/`SortedDictionary` 键、`List<T>.AsReadOnly()`、`DateTime.Ticks` 亚秒 128-tick 向下取整（跨日边界稳定）
- [ ] 尚未复制：`SampleCatalog` 反射/嵌入资源加载、`Workbook*.cs`/`LensWorkbook.cs` 二进制 XLSX/XLS/CFB 解析（明确不自动迁移）；`samples/awalens-logic-mini` 尚未做 DevTools/真机验证

### 自定义组件 M3
- [x] **真实小程序每实例 C# 状态隔离**：组件 JS 改为 `Component(__rt.createComponent(() => new __types["Ns.Component"]()))`；`createComponent` 接受工厂函数并按微信组件实例 `this`（`WeakMap`/列表映射）懒创建独立 C# 对象（props/data/observer/事件方法/`OnMount` 一次性标记/`triggerEvent` 全部按实例隔离）；仍兼容旧的 `createComponent(componentObject)` 共享对象形式
- [x] **`async` 组件事件 lambda**：支持 `async () => { await ...; ... }`、`async () => await ...`、`async () => Method()`（表达式体按语句包装）与无 await 的 async 块；生成 `async Task __evt_cN()` 包装并返回 Promise；`() => { await ...; }` 与既有零参/`Task` lambda 行为保持
- [x] **带参数组件事件 lambda + detail 类型推断**：`(e) => Handler(e)`、`e => ...`、`(e) => { ... }`、`async (e) => { ... }`、`(e) => _ = TaskCall(e)`；`ComponentEventDetailResolver` 扫描子组件 C# 类 `TriggerEvent("event", payload)` 调用并用 Roslyn 解析 payload 类型（string/数值/bool/char/object/枚举/源码 class/struct/record；无 payload 事件推断为 `object`），生成带类型参数的 `__evt_cN(type e)` 包装并在 `__bindings` 写入参数类型元数据；未知事件/动态事件名/多类型冲突/无 payload 混用/不支持类型/显式类型不匹配均带 `.awaui:行号` 报错
- [x] **slot fallback content**：组件 `<slot>fallback</slot>` / `<slot name="x">fallback</slot>` 允许子标记（走模板 lowering 与组件作用域、class 参与 WXSS 抽取），WXML 输出 `<slot>fallback</slot>`；禁止 fallback 内嵌套 `<slot>`；浏览器预览 shim 在父级未传对应 slot 时渲染 fallback（真实微信 WXML 对 `<slot>` 子节点是否作 fallback 取决于基础库，已文档化说明）
- [x] **组件 CSS 动态 class 字面量保留**：组件 WXSS 抽取前扫描组件 C# 类（`@code` 合成源/外部组件类）字符串字面量 token 加入 `UsedClasses`，保留 `.stat-badge-hot`/`.stat-badge-calm`/`.chip-on`/`.chip-off` 等运行期 class 规则（启发式，已文档化）
- [x] **测试/示例/文档**：`tests/Awa2Wx.Tests/ComponentM3Tests.cs`（6 个用例）；`samples/component-mini` 升级；`docs/components.md`/`supported-subset.md`/`roadmap.md`/README/AGENTS 刷新
- [ ] 仍未做：捕获 `@foreach` 变量的组件事件 lambda（明确报错）、多参数组件事件 lambda、`ref/out` 属性与活对象 prop、外部 JS `Component` behavior、真机/DevTools 多实例与 slot fallback 验证

### 用户自定义 out 参数 + 元组/解构 + AwAUI State shim
- [x] **用户自定义 `out` 参数**：源码方法/局部函数 `out` 参数以额外回调槽（`$out_<name>`）编译；方法 prologue 声明局部默认值，方法内赋值与再次转传 `out` 调用同步回调调用方；调用方支持 `out var`/`out 类型 var`（提升到块级作用域）、`out existing`（局部/参数/字段）、`out _`、多个 `out`、`if`/`&&`/`||`/循环条件与命名/可选实参；带 `out` 参数方法不进入 `__methods` 事件元数据
- [x] **元组 / ValueTuple 与解构**：元组字面量与命名元素、`(string Bg, string Fg)[]`/`List<(int,string)>` 等类型、`.ItemN`/命名访问、`==`/`!=` 元素递归比较、`default((int,string))`、`ValueTuple.Create`；局部 `var (a,b)`/`(int x,int y)`、交换赋值 `(a,b)=(b,a)`、丢弃 `_`、嵌套解构、`foreach (var (k,v) in dict)`（`KeyValuePair`）与元组集合；运行时数组 + 非枚举别名，`toPlain`/JSON 为数组
- [x] **AwAUI 兼容 shim**：`AwAUI.UI.State<T>`（`new State<T>(v)`/目标类型 `new(v)`/`Value`/`Peek`/`Set`/`Update`，`toPlain` 取 `Value`）、`AwAUI.UI.Reactive.Batch`（同步执行无批合并）、`AwAUI.Platform.PreferencesStore`（`GetString/SetString` 等映射 `__cs.prefs` 同步内存 + `wx.getStorageSync/setStorageSync` / `localStorage`）
- [x] **显式错误**：`ref`/`in` 参数、构造函数 `out` 参数、表达式体成员/表达式 Lambda 中的 `out var`/解构声明、自定义 `Deconstruct` 方法、8+ 元素元组、`params`+`out` 组合均抛带行号 `CompileException`
- [x] **测试与文档**：新增 `tests/Awa2Wx.Tests/V010LanguageTests.cs`（Node 执行、.NET/JS 一致性、错误用例）；更新 `docs/csharp-subset.md`；真实 `AwaLens.Core` `CellParsers.cs` + `TimeSeriesMathImpl.cs` 冒烟编译通过

### 真实 AwaLens.Core 逻辑示例（v0.10）
- [x] **`samples/awalens-logic-mini`**：字节级复制上游 `AwaLens.Core`（MIT，commit `0744bff2ccee1da334dd51e5c79a1b310fc5b189`）11 个纯逻辑源码（`Contracts.cs`/`TimeSeriesContracts.cs`/`Internal/CellParsers.cs`/`CsvParser.cs`/`CsvImportImpl.cs`/`LensTextImpl.cs`/`DatasetBuilder.cs`/`InsightsBuilder.cs`/`QueryImpl.cs`/`TimeSeriesImpl.cs`/`TimeSeriesMathImpl.cs`，SHA-256 全部与上游一致、零改动；见 `logic/UPSTREAM.md` 与 `logic/AwaLens/LICENSE`）
- [x] **最小 adapter**：仅 `logic/AwaLensSamples.cs` 替换依赖 `System.Reflection`/嵌入资源流的 `Internal/SampleCatalog.cs`（内嵌与上游逐字节一致的 `orders.csv` 620 行 / `saas.csv` 72 行，仍走真实 `CsvImportImpl`→`CsvParser`→`DatasetBuilder`）；`logic/LensLogicPage.cs` 仅调用公共 API，同一文件既被 awa2wx 编译也被 .NET 上游项目引用
- [x] **真实管线**：CSV 解析（引号/分隔符/BOM/异常）→ 列类型推断/画像/直方图/质量评分 → 自动洞察（缺失+重复合并/趋势/集中度/IQR离群/相关性）→ 过滤/透视（Sum/Average/Count/Min/Max）/CSV+JSON 导出/建议 → 时间序列 TryBuild/Query/ComparePeriods/Normalize/Pearson/Overlap/Compare → `LensText` 格式化；页面含 3 个 `<Chart>`（透视柱状、列占比饼图、趋势折线）、嵌套透视表与区域筛选事件
- [x] **编译器/运行时补齐**（均有 `tests/Awa2Wx.Tests/RealLogicSliceTests.cs` 覆盖）：交错数组创建 `new T[n][]`、目标类型 `new(...)` 映射 BCL 构造（`DateTime` 等）、`ArgumentNullException.ThrowIfNull`、`Math.Round(x, MidpointRounding)` / 3 参重载正确映射、数组/List 元素 `++/--` 读改写、`string.Trim/TrimStart/TrimEnd` 字符集、`HashSet/Dictionary/SortedDictionary` 的 `DateTime`/`DateTimeOffset`/`DateOnly`/`TimeOnly`/`TimeSpan` 值键、`List<T>.AsReadOnly()`、`DateTime.Ticks` 在 >2^53 时向下取整到 128-tick 网格避免边界上溢
- [x] **.NET 上游 parity**：`expected.json` 由仓库外临时 harness 引用真实上游 `AwaLens.Core.csproj` 运行同一 `LensLogicPage.cs` 生成（6 场景 × 32 视图成员）；`verify.js` 通过 `Page` stub 执行生成页面、`deepStrictEqual` 全部成员、驱动 `data-evt` 区域筛选/聚合切换/样本切换，并验证导出类型、真实 `CsvParser.ParseTable` 分号/引号解析与 `<Chart>` Canvas 渲染
- [x] 接入 `scripts/verify.ps1|sh`、CI（build + verify + `node --check` + artifact 上传）、README/AGENTS/`docs/csharp-subset.md`/`THIRD-PARTY-NOTICES.md`
- [ ] 仍未做：`SampleCatalog` 的真实反射/嵌入资源加载、`Workbook*.cs` 与 `LensWorkbook.cs` 二进制 XLSX/XLS/CFB 解析、weather/live 示例数据内嵌、`Ticks` 超过 2^53 的精确大整数语义、`Math.Round` 十进制中点与 .NET 二进制中点完全一致的边界（如 `1.255`）
- [ ] 剩余：ref/in 参数与 ref-return 传递、用户扩展方法（`this` 参数）、自定义 `Deconstruct`、元组按值复制语义/8+ 元素、`Range`/`Index` 值、集合/LINQ 自定义 `IComparer<T>`、AwAUI 细粒度响应式状态追踪与 `Computed`/`Inject`、`PreferencesStore.Changed` 事件（其余真实 AwaLens 文件仍可能受这些/Workbook/反射限制）

## v0.9.0 — 语言语法 + comparer/BCL 对齐 + 平台能力适配（上一版本）

主题：补齐 AwaLens.Core 等真实业务代码依赖的 C# 语法与 BCL 缺口，并保持不支持项显式报错。

- [x] **命名实参**：方法/构造函数/对象创建/扩展与 LINQ 调用按参数名重排到声明顺序；处理位置+命名混用、跳过可选参数默认值、`params` 集合展开；`DateTime`/`Guid`/`StringBuilder` 等 BCL 构造与常用 BCL 调用同样支持
- [x] **集合表达式（C# 12）**：`[]`、`[a, b]`、`[..items, x]` 目标类型化为数组/`List<T>`/`HashSet<T>`/`SortedSet<T>` 与常用集合接口；支持变量/赋值/返回/实参/对象初始化器/三元/强转；不支持目标（字典/自定义/`Span`/无目标）明确 `CompileException`
- [x] **范围与索引**：`a[^1]`、`a[1..3]`、`a[..^1]`、`a[..]`、`s[1..^1]` 支持数组/string/List（切片语义、新数组/子串/新 List、`^` 读写与复合赋值、越界 `RangeError`）
- [x] **异常子类与语法补齐**：用户类继承 `System.Exception`/BCL 异常（JS `extends Error`、`base(message)`、`throw new XxxException`、单 catch 语义）；`throw` 表达式（`??`/三元等表达式位置）
- [x] **BCL 小接口**：`Array.Empty/Sort`（含 keys/items 与 index/length 重载）/`IndexOf`/`Exists`/`Find`/`FindIndex`；`Enumerable.Range/Repeat/Empty`；`double`/`float.IsNaN/IsInfinity/IsFinite/...`；`char.IsAsciiDigit/IsDigit/IsWhiteSpace/IsLetter/ToLowerInvariant/...`；`string.Compare/CompareOrdinal/Equals`；`Uri.EscapeDataString/UnescapeDataString`
- [x] **StringComparer 与比较器感知集合/LINQ**：`StringComparer.Ordinal/OrdinalIgnoreCase/InvariantCulture*`；`Dictionary`/`HashSet`/`SortedDictionary`/`SortedSet` 构造比较器（容量/枚举/源字典 + comparer，忽略大小写保留原始键大小写）；`List.Sort(comparer/comparison)`/`GetRange`；LINQ `ThenBy/ThenByDescending` 与 `OrderBy*`/`Distinct`/`Contains`/`ToDictionary`/`GroupBy` 的 `StringComparer` 重载；其他自定义比较器显式报错
- [x] **解析/格式一致性**：`tryParseNumber`/`tryParseInt` 尊重 `NumberStyles.AllowThousands`（默认严格）；`double/float.ToString("R")` 输出最短往返表示
- [x] **测试与文档**：新增 `tests/Awa2Wx.Tests/LangParityTests.cs`（Node 执行、.NET/JS 同源一致性、错误用例）；刷新 `docs/csharp-subset.md` / `docs/roadmap.md`；真实 AwaLens `Contracts.cs`/`CsvParser.cs` 模式可编译
- [ ] 剩余语法/BCL：`Range`/`Index` 值、集合/LINQ 自定义 `IComparer<T>`、`BigInteger`、完整 `JsonSerializer` 选项、`DateTime` 完整时区/日历（元组/解构与用户自定义 `out` 参数已在 v0.10 完成基础切片，`ref`/`in` 与自定义 `Deconstruct` 等仍待后续）

## v0.8.0 — 模板 lowering M3 + BCL M3 + 配置 Schema / CLI DX（同批合入 v0.9.0）

主题：补齐 `.awaui` 模板控制流与词法块/事件捕获、现代 .NET 日期/有序集合/解析/编码 BCL，并让编辑器与 AI/工具直接消费 awa2wx 配置与审计结果。

### 模板 lowering M3
- [x] **`@for` / `@while` / `@switch` 标记控制流**：解析新 AST 节点（`MarkupFor`/`MarkupWhile`/`MarkupSwitch`，JS 兼容子页面仍明确 `CompileException`）；`@for` 单变量声明 + probe 校验条件/递增，逐行生成包装项与 `@key`/表达式/事件参数快照；`@while` 生成有界循环（最多 1000 次，超出清晰运行时错误）；`@switch` 支持字符串/数字/枚举/字符常量与 `default`、可选 `break;`，lower 为 `wx:if`/`wx:elif`/`wx:else`，`when`/范围/关系/类型标签明确报 `.awaui:line` 错误
- [x] **循环内 `@{ ... }` 语句块**：单层/嵌套 `@foreach`/`@for`/`@while` 体中的局部声明/赋值/表达式语句按项执行并存于包装项字段，供循环内表达式/条件/事件参数读取；外层循环局部可被内层循环使用
- [x] **条件分支语句块惰性刷新**：`@if`/`@switch` 分支内 `@{ ... }` 仅在分支条件成立（含模式绑定/链式 `else if`/`else`）时执行，非活动分支跳过副作用并重置字段为默认值；顶层/循环内均生效
- [x] **模式绑定单次求值（顶层）**：`__tplRefresh()` 重置缓存，`__tpl_eval_N()` 一次计算匹配结果与绑定值，`__tpl_match_N()`/`__tpl_bind_N()` 读取缓存；循环内访问器按调用求值（部分解决，已文档化）
- [x] **事件捕获与更丰富 lambda**：顶层/输入事件包装 lambda（含块 lambda）可捕获 `@if` 模式变量与内联块局部（改写为绑定访问器/生成字段）；支持顶层 `async () => { await ...; }` 块 lambda 与 `async () => await ...` 表达式 lambda；循环内单调用/单调用块 lambda 扩展成员对象调用 `() => Store.Delete(item.Id)`（数据参数派发到生成的 `__evt_N(arg0, ...)` 包装，接收者不可依赖循环变量/局部）
- [x] **测试与文档**：`tests/Awa2Wx.Tests/TemplateLoweringM3Tests.cs`（5 个用例：@for/@switch/@while/循环块/异步与成员事件、嵌套循环局部、事件捕获与缓存、惰性分支、错误行号）；更新 `docs/supported-subset.md`、`docs/roadmap.md`、README/AGENTS 能力边界
- [ ] 后续：循环内模式绑定每项缓存、`@switch` 选择器缓存、循环内多语句/`async`/输入 lambda、循环内成员接收者依赖循环值、`@for` 多变量声明

### BCL M3
- [x] **`DateTimeOffset`**：UTC 时刻 + 偏移分钟表示；`Now/UtcNow/MinValue/MaxValue`、`Parse/TryParse/ParseExact/TryParseExact/Compare/Equals`、属性 `Year/Month/Day/Hour/Minute/Second/Millisecond/DayOfWeek/DayOfYear/Date/TimeOfDay/Ticks/UtcTicks/Offset/DateTime/UtcDateTime/LocalDateTime`、`Add*/Subtract/ToOffset/ToUniversalTime/ToLocalTime/ToUnixTimeSeconds/ToUnixTimeMilliseconds/ToString(fmt)`；比较/加减运算符（按 UTC 时刻比较）；`toPlain`/JSON 为带偏移 ISO 8601（如 `2026-12-26T10:30:45+08:00`）
- [x] **`DateOnly` / `TimeOnly`**：构造、`FromDateTime`/`FromDayNumber`/`FromTimeSpan`、`MinValue/MaxValue/Today`、`Parse/TryParse`（`DateOnly` 另含 `ParseExact/TryParseExact`）、日期/时间属性与 `DayNumber/Ticks`、`AddDays/AddMonths/AddYears/ToDateTime(TimeOnly)`、`Add/AddHours/AddMinutes/ToTimeSpan`（24 小时回绕）、比较运算符与 `ToString(fmt)`；`toPlain`/JSON 为 `yyyy-MM-dd` / `HH:mm:ss[.fffffff]`
- [x] **`SortedSet<T>` / `SortedDictionary<K,V>`**：自然比较器排序（数字数值、字符串 ordinal、日期时间按时间、bool `false<true`）；`SortedSet` 支持集合运算/`Min`/`Max`/`GetViewBetween`/`RemoveWhere`/`ToArray`/`ToList`；`SortedDictionary` 支持按键序 `foreach`/`Keys`/`Values`、索引器、`TryGetValue(out)`、`GetValueOrDefault`、集合初始化与字典/序列构造、LINQ、`toPlain`/JSON；均不支持自定义 `IComparer<T>`（编译期报错）
- [x] **`TimeSpan` 解析**：`Parse/TryParse`（`[-][d.]hh:mm[:ss[.fffffff]]`）、`ParseExact/TryParseExact`（`c`/`g`/`G` 与 `hh\:mm\:ss` 等自定义格式，支持格式数组）
- [x] **UTF-8 / Base64**：`Encoding.UTF8.GetBytes/GetString/GetByteCount`（纯 JS UTF-8 编解码，不依赖 `TextEncoder`/`TextDecoder`）、`Convert.ToBase64String/FromBase64String`（纯 JS 标准 Base64）
- [x] **JSON M3**：`JsonSerializer` 序列化/反序列化支持 `DateTimeOffset`/`DateOnly`/`TimeOnly`/`SortedSet<T>`/`SortedDictionary<string,T>`；新类型成员白名单校验（未知成员带成员名与行号 `CompileException`）
- [x] **测试与文档**：`tests/Awa2Wx.Tests/BclM3Tests.cs`（8 个用例，含 .NET/JS 同源一致性与错误用例）；刷新 `docs/csharp-subset.md`
- [ ] BCL 后续：`BigInteger`、自定义 `JsonConverter`、`Serialize(value, Type)`/`Deserialize(string, Type)`、流式 JSON、`TimeOnly.ParseExact`、集合自定义 `IComparer<T>`、`DateTime` 完整时区/日历

### 配置 Schema / CLI DX
- [x] **JSON Schema**：`schema/awa2wx.schema.json`（draft 2020-12）覆盖 `awa2wx.json` 全部字段与嵌套对象（类型、默认值、pattern/enum）；`$schema` 属性静默接受；`docs/configuration.md` 记录编辑器校验用法
- [x] **配置诊断**：未知顶层/嵌套字段默认产生带 JSON path 与 Did-you-mean 建议的 `ConfigWarning`；`csharp.sources` 空数组警告；`BuildResult.ConfigWarnings`；`REPORT.md` 增加 `## Config warnings` 章节；`build/dev --strict`（`Load(dir, strict)` / `Build(..., strict)`）把所有配置警告汇总为 `CompileException`
- [x] **`awa2wx analyze --json`**：`AuditReport`（`version` / `summary` / `files[]`），每文件含元素、指令、事件与 `eventsByType`、`codeBlocks`、`tags/customTags/classNames`、C# 表达式/helper/lambda 信号与迁移提示；不加 `--json` 时人类可读输出不变
- [x] **`awa2wx inspect <projectDir> [--json]`**：不编译，打印解析后的项目摘要（页面/组件/C#/markup/assets/配置警告）
- [x] **测试与文档**：`tests/Awa2Wx.Tests/ConfigDxTests.cs`（schema 覆盖样例配置、未知字段路径/建议、严格模式、空 sources 警告、analyze JSON 计数与汇总）；README/AGENTS/configuration/architecture/roadmap/llms.txt 刷新

## v0.7.0 — BCL M2 / LINQ 扩展 + 模板 lowering M2 + 自定义组件 M2（当前版本）

主题：补齐 JSON/Guid/集合/LINQ 常用 C# 写法，并让真实 AwaLens `MainView.awaui` 这类复杂标记更接近直接编译。

### BCL / LINQ
- [x] **`System.Text.Json`**：`JsonSerializer.Serialize(value[, options])`（`JsonSerializerOptions.WriteIndented` 2 空格缩进、`PropertyNamingPolicy = JsonNamingPolicy.CamelCase`、`PropertyNameCaseInsensitive`）、`Deserialize<T>`（primitive/List/Dictionary/数组/HashSet/Guid/DateTime/源码 class 与 record 递归嵌套、缺失属性忽略、null → null/default、options 传入）、`JsonDocument.Parse` + `JsonElement` 最小 API（`ValueKind/GetProperty/TryGetProperty/Get*/EnumerateArray/EnumerateObject`）；不支持的 options/成员/目标类型编译期报错
- [x] **`Guid`**：`NewGuid/Empty/Parse/TryParse(out)/ToString("N"|"D"|"B"|"P")/Equals/CompareTo`，canonical 小写字符串表示，`toPlain`/JSON 为字符串
- [x] **`HashSet<T>`**：`Add/Remove/Contains/Clear/Count/UnionWith/IntersectWith/ExceptWith/SymmetricExceptWith/IsSubsetOf/IsSupersetOf/Overlaps/SetEquals/ToArray/ToList`、`foreach`、LINQ 源、`toPlain` 数组
- [x] **`Enum` 辅助**：`Parse<TEnum>`/`TryParse<TEnum>`（含 `ignoreCase`、标志逗号）、`GetNames<TEnum>`、`GetValues<TEnum>`、`IsDefined<TEnum>`、`GetName<TEnum>`；枚举 `.ToString()`/插值/拼接输出成员名
- [x] **`DateTime` M2**：`ParseExact`/`TryParseExact(out)`（单格式或格式数组，常用格式与标准符）、`SpecifyKind`、`ToUniversalTime`/`ToLocalTime`（UTC 墙钟下为无操作）
- [x] **LINQ 扩展**：`SelectMany`（含结果选择器）、`GroupBy`（分组对象 `{ Key, Values }`/`.Count()`/可枚举）、`ToDictionary`、`Single`/`SingleOrDefault`、`ElementAt`/`ElementAtOrDefault`、`Contains`、`Reverse`、`Concat`、`SkipWhile`/`TakeWhile`、`DefaultIfEmpty`、`Cast`、`FirstOrDefault`/`LastOrDefault`/`SingleOrDefault` 默认值重载、`Dictionary.GetValueOrDefault`
- [x] **测试与文档**：`tests/Awa2Wx.Tests/BclM2Tests.cs`（含 .NET/JS 一致性、错误用例）；刷新 `docs/csharp-subset.md`
- [ ] JSON 完整选项与常用扩展：自定义 `JsonConverter`、`JsonSerializerDefaults.Web`、`JsonDocumentOptions`、`JsonElement.GetDateTime/Clone`、`Serialize(value, Type)`、流式 `Utf8JsonWriter`/`JsonSerializer.DeserializeAsync`
- [x] 更多 BCL：`DateTimeOffset`、`DateOnly`/`TimeOnly`、`SortedSet<T>`/`SortedDictionary`、`TimeSpan.ParseExact` 已在 v0.8 BCL M3 落地；`BigInteger`、`DateTime` 时区/日历仍待做

### 模板 lowering
- [x] **嵌套 `@foreach`**：任意层级包装类/嵌套列表（外层包装项持有 `__loop_M`、子包装项持有 `__parent`），跨层表达式/条件/helper/`@key`/事件参数/三层及以上嵌套；同名嵌套迭代变量明确报错
- [x] **`@if` 模式变量绑定**：`is { Length: > 0 } x`、`is { } x`、`is int n && ...` 在顶层与循环内均可 lowered 为匹配/绑定访问器 + 短路保护；嵌套子模式绑定显式报错
- [x] **内联 `@{ ... }` 语句块**：局部声明/赋值/表达式语句 → 生成字段 + `internal __tplRefresh()`；运行时 `toViewData` 读取 `__view` 前调用；词法作用域；循环内显式报错
- [x] **块 lambda 事件**：顶层/输入块 lambda 生成 `__evt_N` 包装方法；循环内单组件方法调用块 lambda 降为 `__event` 派发；多参数/async lambda 仍明确报错
- [x] 测试与文档：`TemplateLoweringM2Tests`（嵌套三层循环/模式绑定/内联块/块 lambda/错误行号），更新 `docs/supported-subset.md`、路线图
- [x] 模板 lowering 后续：`@for`/`@while`/`@switch` 标记控制流、事件包装 lambda 捕获模板变量、分支内语句块按条件惰性刷新、模式条件单次求值（v0.8 模板 lowering M3 完成，见上）

### 自定义组件 M2
- [x] **slot / children**：组件 `<slot>` / `<slot name="x">` → WXML `<slot>`；命名 slot 自动 `"options": { "multipleSlots": true }`；父级 `<StatBadge>...</StatBadge>` children 保留父级作用域并走正常 lowering；`slot="x"` 属性透传；无 slot/错误命名 slot/fallback content/页面 `<slot>` 均带 `path:line` 明确报错
- [x] **组件事件 lambda / 带参调用**：`@onpick="() => OnPick('stat')"`、`() => _ = AsyncCall()`、块 lambda、`OnPick('stat')` → `ComponentEventLowering` 生成 `__evt_cN()` 包装（`<markup>.evt.g.cs`，`__bindings` 注册，Task 表达式返回 `Task`）；与 `TemplateLowering` 协作；JS behavior 页面、非 `partial` 外部类、带参/async lambda、捕获 `@foreach` 变量明确报错
- [x] **有状态浏览器预览**：预览打包组件 WXML/JS/WXSS（`__AWUI_COMPONENT_DEFS`、组件 modules、`__previewRequireFresh`）；`wxml-shim.js` 实现 `Component()` 实例表（按节点路径持久化）、props observer、生命周期、内部事件、`triggerEvent` 派发、slot/命名 slot、嵌套组件、移除 detach；无预览定义时保留占位回退
- [x] **外部组件 `csharpTemplates`**：`ComponentConfig.CSharpTemplates` 支持为无 `@code` 的外部 partial 组件类开启模板 lowering
- [x] **示例/测试/文档**：`samples/component-mini`（slot child + `() => OnPick('stat')` + async lambda + 预览 smoke）、`tests/Awa2Wx.Tests/ComponentM2Tests.cs`（7 个用例）、`docs/components.md`/`supported-subset.md`/`roadmap.md` 刷新
- [x] 组件 M2 后续中的带参/async lambda、slot fallback content、组件 CSS 动态 class 推导、真实小程序多实例独立状态已在 v0.10 组件 M3 完成；ref/out 属性、活对象 prop、真实 DevTools/真机验证仍待后续

## v0.6.0 — 导入、`@code`/模板表达式、BCL、Chart、自定义组件

主题：让真实 AwAUI 项目「可自动导入、可用 C# 写页面与组件、可画 Canvas 图表」。

- [x] **`awa2wx import`**：扫描已有 AwAUI 项目，产出可构建骨架 + `IMPORT_REPORT.md` + `import-manifest.json`；自动识别页面/样式/组件/逻辑，生成 `awa2wx.json`（含 `markup.imports`、C# 组件绑定或 JS 占位 behavior）、逐页预检与自动构建尝试（失败原文如实上报）；`@namespace`+`@code` 页面自动绑定 C# 组件；gap 映射 Issue #5/#6/#9/#10/#11
- [x] **BCL + `out`**：`DateTime`、`TimeSpan`、`StringBuilder`、`Regex`、`Convert`、`Stopwatch`；`TryParse`（int/long/short/byte/double/float/decimal/bool/DateTime）与 `Dictionary.TryGetValue` 的 `out var`/`out _`；带 .NET/JS 一致性测试
- [x] **`@code` 编译管线**：`.awaui` `@code` 块 → 带 `#line` 映射的 partial C# 组件；`[State] _field` → PascalCase 属性包装；嵌套 record/class/enum 扁平化；`AwAUI.UI.Component` stub、`OnMount/OnUnmount` 生命周期、私有处理器可绑定、错误定位到 `.awaui:line`
- [x] **模板 C# 表达式 lowering**（含 `@code` 页面自动启用 / `"csharpTemplates": true`）：顶层表达式与 `@if` 条件 → `__tpl_*`/`__tpl_cond_*`；单层 `@foreach` → `__loop_N` 包装项（成员透传、每项 helper/条件/class/复杂 key）；方法/lambda/async/输入事件 → `__event`/`__evt_*` + `__bindings` + `InputEvent` 适配；不支持项报 `.awaui:line`
- [x] **`<Chart>` 内建标签 + `awa-chart` Canvas 2D 组件（M1）**：`Data/Height/Kind/ShowLegend/@ontap`、`usingComponents` 自动接入、`runtime/awa2wx-canvas.js`（柱状/堆叠/折线/饼图/环形 + hitTest/tooltip）、预览 HTML `<canvas>` 同源绘制
- [x] **自定义组件 M1**：`components/<Tag>.awaui` 自动发现 + `awa2wx.json.components`、`components/<kebab>/<kebab>.{wxml,wxss,js,json}`、`usingComponents`（含嵌套/传递依赖）、`__props` → `Component.properties`（observer + `syncPage`）、`TriggerEvent` → `__cs.emit` → `triggerEvent`、`createComponent()` 生命周期、组件事件参数适配、预览占位
- [x] **示例**：新增 `samples/notes-mini`（纯 `@code` + 模板表达式 + BCL + 异步持久化）、`samples/chart-mini`、`samples/component-mini`；`verify.ps1/sh` 覆盖 6 个示例
- [x] **测试与文档**：78 个 xUnit；`docs/components.md`、`docs/import.md`、README/AGENTS/配置/支持子集/架构/路线图刷新；DevTools `notes` 场景脚本
- [x] 自定义组件 M2（v0.7）：slot/children、组件事件 lambda/带参调用、有状态浏览器预览（见 v0.7 节）；ref 活对象 prop 与组件 CSS 动态 class 自动推导仍待后续
- [ ] Canvas 图表 M2：更多图表类型/交互（缩放、拖拽、局部重绘、WebSocket 实时更新）、真机与 Skyline 验证（Issue #5/#6）
- [ ] 更多 BCL / 类型化 `Wx.*` 桥（Issue #9）

## v0.6.x — PigDesk 小程序移植补齐（2026-12）

主题：把真实 AwAUI 项目 PigDesk（猪事办）迁移为微信小程序，并在移植过程中补齐编译器/预览缺口。

- [x] **静态资源管线**：`awa2wx.json` 新增 `assets`（文件/目录，原样复制到 `miniprogram/` 与 `preview/`），PigDesk 的 46 个 SVG 插图/部门图标/菜品图直接复用
- [x] **C# 运行时/编译器**：`Guid`（`NewGuid/Parse/TryParse/Empty/ToString`）；`DateTime.Now/Today` 改为本地时区墙钟（`UtcNow` 仍为 UTC）；数值格式补齐 `0.##` 可选小数与 `00` 整数补零；`AwAUI.UI.Component.Invalidate()` 支持后台定时器/异步回调主动刷新视图；修复无变量 `catch (Exception)` 生成的非法 JS
- [x] **预览器**：`wxml-shim` 正确承载 `<image>`（HTML 解析为 `<img>`）与 `scroll-view` 的 `scroll-y/scroll-x`；`ToPreviewCss` 将 `view/text/image/scroll-view` 类型选择器映射到预览 DOM
- [x] **示例 `samples/pigdesk-mini`**：PigDesk 手机版完整移植（五页签 + 底部弹层）：选餐批文/菜单、记账键盘与更正、周/月/年账本/分类占比、专注与摸鱼计时/暂停/跨重启书签、睡务登记/午休倒计时/补记与重叠校验、猪猪养成与成就、会员证/改名、年度报告、设置与本地存储；`verify.js` 约 500 行全流程断言；无头 Chrome 预览实测 13 张截图 0 异常
- [ ] PigDesk 平台专属能力（透明悬浮桌宠、托盘/系统通知、导出 PNG、桌面/Android 原生宿主）在小程序内未移植；C# fluent AwAUI 页面（`Hall.cs` 等）不在 `awa2wx` 自动迁移范围

## v0.9.0 — 平台能力适配（Capability Profile / 桥接 / 存档迁移）

主题：把桌面/Android 项目里“小程序没有的能力”变成显式能力清单、编译期诊断与可验证桥接。

- [x] **能力配置/报告**：`awa2wx.json` 新增 `target`、`capabilities`；`capabilities.json` + `REPORT.md` Capability 小节；未知/不可开启能力产生配置警告，`--strict` 升级失败；`inspect` 输出 target/capabilities
- [x] **编译期门控**：`Capabilities.Supports("id")` 常量折叠（`if`/取反/三元裁剪不可达分支）；`Platform.SetFloatingPet/SetTray/NotifyBackground` 在微信目标下编译期报错（含能力 id、文件:行号、替代建议）；关闭已映射能力后调用对应桥接报错
- [x] **运行时桥接**：`Wx.ExportCardPng`（offscreen Canvas 2D → 相册；浏览器 PNG data URL/下载；Node SVG data URL）、`Wx.NotifyForeground`、`Wx.RequestSubscribeMessage`、`Wx.ChooseTextFile`；浏览器/Node 降级
- [x] **PigDesk 落地**：回执/会员证/年度报告保存图片；睡眠/就寝前台提醒走 `NotifyForeground`；存档备份（剪贴板/文件）与 PigDesk `prototype.json` 旧存档迁移（`PigImport.cs` 通过 `JsonSerializer` 解析菜单/记录/睡务/养成/设置/书签）
- [x] **文档与测试**：`docs/capabilities.md`、schema/配置/子集文档更新；CapabilityTests 覆盖编译折叠/裁剪/拒绝/构建清单/strict/运行时桥接；PigDesk `verify.js` 增加导出、剪贴板/文件备份恢复、旧 JSON 迁移回归
- [ ] AwA.Arc/C# fluent UI 整页自动转换（当前显式标记为手工移植，映射表见 capabilities.md）
- [ ] 强类型 `Wx.Request`、WebSocket/设备 API 等其余 Issue #9 桥接

## v0.5.0 — 现代 C# 语法子集 + 运行时语义修复

主题：让真实 AwAUI / C# 业务代码更少改写就能编译，并修复评审发现的语义缺陷。

- [x] `?.` / `?[]` 空条件链（属性、方法、索引、LINQ、`Count`/`Length`）
- [x] `switch` 表达式：关系/逻辑/类型/声明/`var`/递归属性/位置模式；`is` 模式扩展
- [x] 局部函数（保留 `this` 的箭头函数）、方法组作为委托（`Select(Transform)` / `Select(obj.Method)`）
- [x] record / 对象 `with { ... }` 浅拷贝覆盖
- [x] `virtual`/`override`/`abstract`：修复 override 被误判为重载、abstract 属性被初始化的问题；C# 12 primary constructor 参数捕获
- [x] Nullable 值类型 `.HasValue`/`.Value`；`List<T>(capacity)` 构造；`params` 数组实参展开
- [x] 异常：`new XxxException(...)` → `Error`，`ex.Message`/`StackTrace` 映射，`throw;` 重抛；`Task.WhenAll` 参数收集
- [x] 元素访问复合赋值单次求值（`a[i] /= 2`、`a[i] ??= v`、字符串 `+=`）；`switch` 语句自动 `break`
- [x] 运行时：`toPlain` 仅打断祖先循环引用（共享引用不再变 `null`）、银行家 `Math.Round`、`Min`/`Max` 字符串与栈安全、`Average` 选择器、字符串补齐（`Equals/LastIndexOf/Insert/Remove/ToCharArray/CompareTo`/忽略大小写/字符 `Trim`）、`null` 接收者抛错、`str` 尊重自定义 `ToString`
- [x] `createPage` 生命周期 `OnLoad(options)/OnShow/OnReady/OnHide/OnUnload`；异步方法首个 `await` 前状态立即 flush；`__event` 参数按索引对齐
- [x] `awa2wx init --csharp`：C# 组件 starter；`Wx.Request(url[, method, body])` 桥
- [x] 文档刷新：README/AGENTS/配置/支持子集/架构/快照工具说明；CI 增加 JS/Python 语法检查
- [x] 测试：42 个 xUnit（新增模式/空条件、语义修复、局部函数/with、运行时生命周期用例）

## v0.4.0 — AwaLens C# 迁移 + 异步/Wx 桥

主题：用真实的 AwAUI 项目验证「C# 写一次，编译到小程序」，补齐小程序常用底层能力。

- [x] `samples/awalens-mini` 整体切换为 **C# → JS 控制器**：`OverviewPage.cs` + `LensModels.cs` + `SnapshotData.cs`
  - 删除手写 `behavior/overview.page.js`、`runtime/awaui-mp-runtime.js`、`data/snapshots.js`
  - 示例切换、主题、字段画像分页、表格搜索/构建、LINQ 过滤全部在 C# 中实现并由 awa2wx 编译为 `generated/csharp.js`
- [x] `tools/snapshot-to-cs/snapshot_to_csharp.py`：AwaLens.Core 快照 → 强类型 C# 数据（可复现生成 `SnapshotData.cs`）
- [x] C# 编译器性能优化：大型对象/集合初始化器语法快路径，`SnapshotData.cs`（175KB）编译从 ~196s 降至 ~1.4s
- [x] `async`/`await`（`Task` / `Task<T>` → Promise）、`Task.Delay`、`Task.FromResult`、`Task.CompletedTask`
- [x] 内置 `Wx` 静态 API 桥：`ShowToast / ShowLoading / HideLoading / SetStorage / GetStorage / RemoveStorage / SetClipboard / GetClipboard / VibrateShort / ShowModal`；小程序走真实 `wx.*`，浏览器/Node 降级
- [x] 异步组件方法：Promise resolve 后自动 `syncPage()`；`OnLoad` / `OnShow` 同样支持异步
- [x] 真实微信开发者工具模拟器验证：AwaLens C# 页面与 Todo C# 页面均 0 异常（CLI 统计 AwaLens 预览包约 212 KB）
- [x] 测试：37 个 xUnit（含 async/Wx 桥、同源一致性、AwaLens C# 端到端）

## v0.3.0 — C# → JS（Roslyn）

- [x] `csharp.sources` + 受限 Roslyn 前端（语法/语义错误带位置报错）
- [x] class / struct / record / static class / enum；字段、自动属性、计算属性、方法、构造函数
- [x] 控制流：if / for / foreach / while / do / switch / try-catch / throw
- [x] 表达式：字符串插值、可选参数、lambda、LINQ 子集、集合/对象初始化器、`is null`、casts
- [x] JS 运行时：`List`、`Dictionary`、LINQ、字符串、Math、`__cs.fmt` 格式、`toPlain`
- [x] `component` 页面模式：public 成员 → data，public 方法 → 事件，参数类型转换，顶层 diff `setData`
- [x] `samples/todo-mini`：无手写 JS behavior，C# 页面组件 + 模型 + 样式 + 验证脚本
- [x] 同源一致性测试：同一段 C# 在 .NET 与编译后 JS 执行结果一致
- [x] 微信开发者工具模拟器实测 C# 页面交互通过

## v0.2.0 — 工程化与多页

- [x] `awa2wx init` 最小 starter + 仓库内置 `samples/hello-mini`
- [x] `awa2wx dev` / `awa2wx serve` 零依赖本地预览服务器
- [x] 多页面独立预览 + 索引页
- [x] 通用 CSS Token 抽取（所有仅含自定义属性的顶层规则）
- [x] `runtime` 配置可选
- [x] `scripts/verify.ps1` / `scripts/verify.sh` 一键复现；`scripts/dev.ps1`
- [x] DevTools 自动化脚本（`tools/devtools-verify/`）
- [x] GitHub Action 产出 `.nupkg` + 示例构建 artifact
- [x] 社区基础设施：`CONTRIBUTING.md`、Issue / PR 模板、初始 Good First Issues
- [x] `awa2wx.json` JSON Schema + 更细配置诊断（v0.8：`schema/awa2wx.schema.json`、未知字段警告、`ConfigWarnings`）
- [ ] 模板/源码行列级诊断；配置 `--strict` 模式已在 v0.8 完成

## v0.1.0 — 路线验证与独立工具

- [x] `.awaui` 子集解析、WXML 生成、CSS 抽取、AppIcon CSS mask、预览器、构建报告
- [x] 从 awa-lens 路线验证分支抽取为独立仓库并发布

## 下一步（v0.7+）

### C# 与 AwAUI 兼容
- [ ] `[State]` 之外的 AwAUI 源生成器语义：`State<T>` / `[Computed]` / `[Inject]` 映射到 `state` + `syncPage`
- [ ] 复用 AwAUI 的响应式状态依赖追踪（细粒度 `setData` / 局部重建）
- [x] **模板 lowering M2（v0.7）**：嵌套 `@foreach`、`@if` 模式变量绑定、内联 `@{ ... }` 语句块（`__tplRefresh` hook）、块/输入事件 lambda；仍不支持 `@for`/`@while`/`@switch`、多参数/async lambda、循环内成员对象事件调用、事件包装捕获模板变量
- [x] **BCL M2（v0.7）**：`JsonSerializer`/`JsonDocument`、`DateTime` `ParseExact`、`HashSet`、`Enum` 辅助、`Guid`、LINQ 扩展；本地时区 `DateTime.Now/Today`、`0.##`/`00` 数值格式、`AwAUI.UI.Component.Invalidate()` 手动刷新
- [x] **自定义组件 M2（v0.7）**：slot/children（默认/命名）、组件事件 lambda/带参调用（`__evt_cN` + `__bindings`）、有状态浏览器预览（组件 markup/props/事件/实例复用）、`csharpTemplates` 外部组件开关
- [x] **静态资源复制与大型示例**：`awa2wx.json.assets` 原样复制到 `miniprogram/` 与 `preview/`；新增 `samples/pigdesk-mini`（PigDesk 完整移植：1 个 C# 模板驱动页面 + 46 SVG + 全流程 `verify.js`）
- [x] **BCL M3（v0.8）**：`DateTimeOffset`、`DateOnly`/`TimeOnly`、`SortedSet<T>`/`SortedDictionary<K,V>`、`TimeSpan.Parse/TryParse/ParseExact/TryParseExact`、`Encoding.UTF8`、Base64 转换与 JSON 形状；详见 v0.8 节
- [ ] BCL 后续：`BigInteger`、自定义 `JsonConverter`、流式 JSON、`TimeOnly.ParseExact`、自定义集合比较器
- [ ] 元组、`throw` 表达式、`using var`/`await using`、record 值相等与 `ToString` 合成、`yield`
- [ ] 强类型 `Wx.Request`（headers/JSON/错误模型）、WebSocket / File / 设备能力桥；小程序 PlatformServices 适配层
- [ ] 泛型方法/泛型类、仅按参数类型区分/参数个数重叠/跨继承的重载、接口多态、继承 BCL 类型（按参数个数/可选范围分派的非泛型重载已在 v0.13 落地；真实 `LensStore` 的 `LoadSample` 重载可零改写编译）
- [ ] 增量/路径级 `setData` diff 与大列表虚拟化（recycle-view 思路）
- [ ] 与 AwaLens 桌面端共享更多业务模块（过滤器、透视构建、趋势计算）的 C#→JS 编译

### UI 与渲染
- [x] **自定义组件 M2（v0.7）**：slot/children（默认/命名）、组件事件零参 lambda/带参调用包装、有状态浏览器预览、外部组件 `csharpTemplates`；剩余：ref/out props、组件 CSS 动态 class 推导、真实小程序多实例隔离
- [ ] 组件 M2 剩余项：带参/async lambda、slot fallback、ref/out 活对象 prop、组件 CSS 动态 class 自动推导、真实 DevTools 多实例验证
- [ ] 更多 `.awaui` 标签/属性（textarea、form、label、swiper、picker、rich-text）
- [x] CssTools 嵌套规则 / `@media` / 兼容性诊断（v0.12，Issue #4；`rpx` 转换与更多诊断待做）
- [x] **自动从 data/runtime/C# 推导动态 class（v0.12，Issue #2）**：扫描 `data`/`runtime`/`behavior` JS 字面量与 `component` 页 `csharp.sources`/`@code` C# 字符串字面量，按空白切分合法 class token 并与 `styleSheet` class 选择器（含嵌套规则/@media）求交，命中项加入 `UsedClasses`；`extraClasses` 仍并集生效；无 `styleSheet` 跳过；`PageBuildResult.InferredClasses`（排序）、`BuildResult.InferenceWarnings`（非致命，不影响 `--strict`）与 `REPORT.md` 可解释；插值/拼接片段不拼接，需完整字面量或 `extraClasses`（见 `docs/configuration.md`）
- [ ] 预览器增强：多页切换、更多 WXML 事件、错误浮层、热刷新

### 自绘与高频交互（Canvas 桥）
- [ ] `<canvas type="2d">` 通用运行时桥：DPR、局部重绘、触摸事件转发
- [x] **M1（v0.6）**：`<Chart>` 内建标签 → `awa-chart` 组件；共享纯渲染器 `Templates/awa2wx-canvas.js`（柱状/折线/饼图/环形、图例、堆叠、坐标轴、命中测试/tooltip）；小程序端 `createSelectorQuery` + DPR 绘制；预览端 HTML `<canvas>` 同源绘制；`samples/chart-mini` 回归
- [ ] **M2（待做）**：更多图表类型（面积图/散点/仪表等）、缩放/拖拽/十字线、局部重绘与增量数据更新、性能基准；真机 iOS/Android/Skyline 验证
- [ ] DisplayList / 绘制指令序列化协议
- [ ] 高频手势/缩放由 WXS 承载，避免每帧 `setData`
- [ ] 评估 `WXWebAssembly` 承载纯计算/光栅模块与分包策略

### 真机矩阵与产品化
- [ ] iOS / Android 真机（WebView + Skyline）兼容性矩阵与 golden 截图回归；`notes/chart/component-mini` DevTools 与真机实测
- [ ] 基础库版本兼容策略、CSS mask → PNG/iconfont 降级
- [ ] 模板市场 / 组件库与文档站
- [ ] NuGet.org 正式发布与 v1.0 稳定版语义

## 非目标（明确不做）

- 不把 .NET NativeAOT 二进制或完整 AwAUI C# 运行时放进小程序
- 不追求 AwAUI 与小程序像素级一致（两套渲染引擎）
- 不把 AwAUI 的完整 CSS/Tailwind 运行时搬进 WXSS；只做可静态抽取的子集
- 不承诺无需改写的全量 MainView 一键迁移（AwAUI 专属特性与自绘组件需要显式适配）

## 演进原则

1. **构建期静态化优先**：能在编译期确定的就不放进运行时；`setData` 负载与包体积作为一级指标。
2. **边界显式**：不支持的语法/能力直接报错，不用“沉默降级”换取虚假兼容。
3. **真实验证**：每个里程碑至少在微信开发者工具模拟器跑通，能用真机就补真机；截图/日志纳入回归。
4. **可组合架构**：Core 负责解析/CSS/C#→JS/预览/图标，CLI 只做编排，便于社区替换前端与增加 Canvas 后端。
