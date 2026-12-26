# 支持的 `.awaui` 子集（v0.8）

awa2wx 面向**声明式 UI 骨架 + C# 组件/JS behavior 逻辑**。所有不支持的写法都会在编译期抛出 `CompileException`，而不是悄悄生成错误的小程序代码。

模板表达式有两种模式：
- **旧版 JS 兼容子集**（默认，无 `@code` 且未开启 `csharpTemplates`）：保持原样，按 JS 语义输出 `{{expr}}`（见第 4 节）。
- **C# 模板模式**（页面有 `@code` 自动启用；或 `component` 页面在 `awa2wx.json` 设置 `"csharpTemplates": true`）：表达式、条件、循环成员与 lambda 事件经 Roslyn 语义编译为生成的 C# 成员（`<markup>.tpl.g.cs`）与 WXML 安全表达式（见第 5 节）。

`@code` 块会作为 partial 组件类的一部分进入 C# 编译（需 `@namespace` 或在配置中指定 `component`）。

## 1. 元素与标签映射

| `.awaui` 写法 | 生成 WXML | 说明 |
| --- | --- | --- |
| `<div ...>` | `<view ...>` | 通用容器 |
| `<span ...>` 无子元素 | `<view ...>` | 块级/可设宽高（圆点、直方图柱等） |
| `<span ...>` 仅含文本 | `<text ...>` | 叶子文本容器 |
| `<span ...>` 含元素/指令子节点 | `<view ...>` | WXML `<text>` 只能放文本，因此降级为 `<view>`（flex chip 等） |
| `<text ...>` | `<text ...>` | 仅应包含文本与插值 |
| `<input ... />` | `<input ... />` | 自闭合；属性见下 |
| `<scroll-view ...>` | `<scroll-view ...>` | 例如 `scroll-x="true"` |
| `<image ... />` | `<image ... />` | `src / mode` |
| `<button ...>` | `<button ...>` | — |
| `<textarea ... />` | `<textarea ... />` | 与 input 类似，空的成对写法也输出自闭合；内容通过 `value`，不允许子节点 |
| `<label ...>` | `<label ...>` | 保留 children 和 `for` |
| `<swiper ...>` / `<swiper-item ...>` | 同名标签 | 保留嵌套、循环和事件 |
| `<picker ...>` | `<picker ...>` | 保留触发器 children，透传选择器相关属性 |
| `<AppIcon Name="..." Class="..." />` | `<view class="app-icon ai ai-<name> ...">` | 内置 CSS mask 图标；`Name` 可为静态或动态表达式 |
| `<Chart ... />` | `<awa-chart ...>` | 内置 Canvas 2D 图表组件；需要 `usingComponents`，见第 7 节 |
| `<StatBadge ... />` 等大写标签 | `<stat-badge ...></stat-badge>` | 自定义组件（`awa2wx.json.components` 或自动发现 `components/<Tag>.awaui`）；支持 props、事件（含 `async`/带参数 lambda）、slot/children 与 fallback、嵌套组件、真实小程序每实例独立 C# 状态；详见 [components.md](components.md) |
| `<slot>` / `<slot name="x">`（仅组件 markup） | `<slot></slot>` / `<slot name="x"></slot>` 或 `<slot>fallback 标记</slot>` | 默认/命名 slot（v0.10 M3 支持 fallback 子标记，走模板 lowering 与组件作用域；预览保证渲染 fallback，真实小程序 WXML 是否渲染 `<slot>` 子节点取决于基础库，未真机验证）；`name` 必须静态；fallback 内禁止嵌套 `<slot>`；命名 slot 组件 JSON 自动加 `"options": { "multipleSlots": true }`；页面内使用报错 |
| 其他标签 | — | 编译错误：`Unsupported element <X>` |

> 基础标签 + `<AppIcon>` + `<Chart>` + 自定义组件（v0.10 M3：slots/children + fallback、组件事件异步/带参数 lambda、每实例独立 C# 状态、动态 class 字面量保留、有状态预览）已实现；完整组件契约与剩余限制见 [components.md](components.md)。

## 2. 属性

- 支持：`class`、`style`（支持 `@expr` / `@(expr)` 混合插值，如 `style="height: @(b.h)%"`）、`id`、`placeholder`、`value`、`type`、`maxlength`、`disabled`、`name`、`password`、`placeholder-class`、`placeholder-style`、`confirm-type`、`scroll-x`、`scroll-y`、`enhanced`、`show-scrollbar`、`src`、`mode`、`slot`（静态 slot 名，用于自定义组件 children 的命名 slot 分发，透传到 WXML）。
- 新增组件专用属性（支持同样的插值，仅对应标签）：
  - `textarea`：`auto-height`、`focus`、`fixed`、`cursor-spacing`、`cursor`、`show-confirm-bar`、`selection-start`、`selection-end`、`adjust-position`。
  - `label`：`for`。
  - `swiper`：`indicator-dots`、`indicator-color`、`indicator-active-color`、`autoplay`、`current`、`current-item-id`、`interval`、`duration`、`circular`、`vertical`、`previous-margin`、`next-margin`、`display-multiple-items`；`swiper-item`：`item-id`。
  - `picker`：`range`、`range-key`、`start`、`end`、`fields`、`custom-item`（`mode` / `value` / `disabled` 已在通用列表）。
- 浏览器 preview 中 textarea / label 使用 HTML 对应元素（支持 textarea 的初始 value 与 input 事件），swiper / swiper-item / picker 仅保留结构、属性与 children；轮播手势、选择弹层及小程序特有事件需要微信环境验证，preview 不模拟。
- 明确丢弃（桌面/a11y 属性）：`role`、`tabindex`、`aria-*`、`title`、`alt`、`loading`、`decoding`（计入构建统计）。
- 其他未知属性：编译错误。`@key` 仅用于推导 `wx:key`，不会输出到 WXML。
- 文本/属性值中的 `& < >` 会自动转义。

## 3. 指令

| 写法 | 生成 |
| --- | --- |
| `@if (cond) { ... } else if (cond2) { ... } else { ... }` | `<block wx:if="{{cond}}">` / `<block wx:elif="{{cond2}}">` / `<block wx:else>` |
| `@foreach (var item in expr) { ... }` | `<block wx:for="{{expr}}" wx:for-item="item" wx:for-index="itemIdx" ...>` |
| `@for (var i = 0; cond; incr) { ... }`（仅 C# 模板模式） | `<block wx:for="{{__loop_N}}" wx:for-item="i" ...>`；C# `for` 预计算每行包装项（含循环变量 `i`、`@key`/表达式/局部块快照） |
| `@while (cond) { ... }`（仅 C# 模板模式） | `<block wx:for="{{__loop_N}}" ...>`；C# `while` 生成行，最多 1000 次迭代（超出抛清晰运行时错误） |
| `@switch (expr) { case Const: ... default: ... }`（仅 C# 模板模式） | `<block wx:if>` / `<block wx:elif>` / `<block wx:else>` 分支；支持字符串/数字/枚举/字符常量标签与可选 `break;`；`when`/范围/关系/类型模式明确报错 |
| `@key`（写在循环子元素上） | `@key="item.id"` → `wx:key="id"`；`@key="item"` → `wx:key="*this"`；其他表达式不输出 `wx:key` |
| `@{ ... }`（C# 模板模式） | 内联 C# 语句块，不输出 WXML；顶层/条件分支/循环体局部声明与赋值（见 5.5） |
| `@* ... *@` | 注释，编译期剥离 |
| `@namespace` / `@using` 开头行 | 捕获进 C# 编译；不会输出到 WXML |
| `@code { ... }` | 捕获为 C# partial 组件类成员并自动启用 C# 模板模式 |
| `@inject` | 编译错误 |

空白文本节点会自动忽略；文本中的换行/连续空白折叠为单个空格。

## 4. 表达式（JS 兼容子集）

- 文本插值：`@expr`（成员路径）与 `@(任意 JS 表达式)`；输出为 `{{expr}}`。
  - 例：`@active.name` → `{{active.name}}`；`@(dark ? 'sun' : 'moon')` → `{{dark ? 'sun' : 'moon'}}`。
- 属性插值同样支持：`class="@(dark ? 'lens-root dark' : 'lens-root')"`、`style="--dot: @s.accent"`、`value="@search"`。属性值中的简写方法调用可包含与属性同引号的字符串/字符实参（v0.13）：`class="@PickerClass("col")"`、`@Obj.Fn('x')`；属性解析器会跳过 `@Identifier(...)` 链的平衡括号与内部引号，需配合 C# 模板模式（`@code`/`csharpTemplates`）使用。
- 允许的语法按 JS 语义书写：成员访问、`[]`、算术/比较/逻辑、三元表达式、字符串字面量（单引号或双引号）、数组/对象字面量、`Math.*` 等。
- **明确禁止**的 C# 构造：`=>` lambda、`new `、`Store.`、`LensText.`、`Invariant`、`.ToString(`、`await `、`string.`、`System.`、`?.`、`typeof `、`lock (`、`using (`，以及赋值号 `=`（比较 `==` / `!=` 允许）。**v0.13 C# 模板模式例外**：顶层简单成员路径若含上述禁止 token（例如 `value="@Store.DraftValue.Value"`）不再原样输出，而是与其他 C# 模板表达式一样生成 `__tpl_*`/`__tpl_cond_*` 包装属性（WXML 输出 `{{__tpl_N}}`，由生成的 C# 组件访问 `Store` 计算）；普通 JS 兼容子集页面仍按黑名单报错。
- 这些限制是有意为之：awa2wx 不会假装能翻译完整 C# 表达式；需要复杂计算时请在 behavior/runtime 中预处理成数据字段，或启用 C# 模板模式。

## 5. 事件

- `@onclick` 对应 `bindtap`；`@oninput` → `bindinput`；还支持 `@onchange`、`@onconfirm`、`@onblur`、`@onfocus`、`@onlongpress`、`@onlongtap`。还支持原生组件的 `@onlinechange`、`@onkeyboardheightchange`（textarea）、`@onanimationfinish`、`@ontransition`（swiper）、`@oncancel`、`@oncolumnchange`（picker），映射为同名 `bind...`。v0.14 新增 `@ondblclick`：WXML 无原生 dblclick，降级为 `bindtap="__awa2wx_dblclick"` + `data-dblclick`/`data-dblclick-id`，每个 host 维护待定 tap（320ms 窗口），单次 tap 不触发，第二次匹配触发一次并传入 `type="dblclick"` 事件；不同 handler/目标不串触发；C# 页面/组件在 `hide/unload/detach` 清理，JS behavior 页面仅在用到时包装 `Page(config)`，预览两次 click 同样生效。自定义组件标签上的 `@ondblclick` 仍走原 `bind:dblclick` 组件事件路径。`@onwheel` 无 WXML 等价事件，保留明确编译错误并说明 `WheelEvent.DeltaY/PreventDefault` 无原生语义，不静默降级。
- 处理器两种写法：

```html
<!-- 无参数：直接绑定方法名 -->
<div @onclick="ToggleTheme">...</div>

<!-- 带 1~4 个参数：自动生成 dataset 派发 -->
<div @onclick="SelectSample(s.id)">...</div>
<!-- 生成：<view bindtap="__event" data-evt="SelectSample" data-arg0="{{s.id}}"> -->

<!-- input 事件：behavior 里从 e.detail.value 读取 -->
<input value="@search" @oninput="OnSearchInput" />
```

- JS behavior 模式下通常实现统一派发（示例见 `samples/hello-mini/behavior/hello.page.js`）；C# `component` 模式由内置 `createPage` 自动生成包装与 `__event` 派发：

```js
__event: function (e) {
  var ds = e.currentTarget.dataset || {};
  var fn = this[ds.evt];
  if (typeof fn === 'function') {
    fn.call(this, { currentTarget: { dataset: ds }, detail: {} });
  }
}
```

- 不支持 `@onclick="() => Store.SetTab(...)"` 这类 lambda 表达式（旧版 JS/纯 component 无模板模式）：编译期报错；C# 模板模式见第 5 节。
- 自定义组件标签上的 `@on<event>`：除纯方法名外，支持零参数 lambda（`() => OnPick('stat')`、`() => _ = RefreshAsync()`）、`async` lambda（`async () => { await ...; OnPick('x'); }`、`async () => await PickAsync()` 等多语句/表达式形式）、带参数 lambda（`(e) => OnPick(e)`、`e => ...`、`(e) => { ... }`、`async (e) => { ... }`）和方法调用（`OnPick('stat')`）——由 `ComponentEventLowering` 生成 `__evt_cN` 包装方法并绑定 `bind:<event>="__evt_cN"`（C# 页面/组件类需为 `partial`；JS behavior 页面仍只接受纯方法名）。带参数 lambda 通过扫描子组件 C# 类中 `TriggerEvent("event", payload)` 推断 detail 类型（string/数值/bool/枚举/源码 class/object；无 payload 事件推断为 `object`），无法推断/类型冲突/不支持类型/显式类型不匹配均带 `.awaui:行号` 报错；仍不支持多参数 lambda 与捕获 `@foreach` 变量（明确报错）。细节见 [components.md](components.md)。

## 5. C# 模板模式（`@code` 自动启用 / `csharpTemplates` 显式开启）

在 C# 模板模式下，模板里的表达式/条件/事件按 **C# 语义**经 Roslyn 编译；不再应用旧版 JS 兼容子集的禁用词表。生成的 WXML 只引用安全的数据路径（`__tpl_*` / `item.__tpl_*`）和组件/包装方法。

### 5.1 支持的表达式与条件
- 文本/属性插值：`@expr` 简写既支持成员路径也支持方法调用（如 `@Format(Count)`、`@Rows.ToString("N0", CultureInfo.InvariantCulture)`），以及 `@(任意 C# 表达式)`（三元、`?.`、字符串方法、`switch` 表达式、LINQ 等 C# 子集支持的表达式）。
- 顶层（不在循环内）表达式编译为 `public object __tpl_N => expr;` 只读属性，条件编译为 `public object __tpl_cond_N => cond;`（条件必须是 `bool`）；随组件 `__view` 自动同步到 `page.data`。
- 顶层简单的 public 属性/字段路径（如 `@Label`、`@if (ShowNote)`）直接保留原 WXML 表达式以兼容既有页面。
- 模板 `@for` / `@while` / `@switch` 仅 C# 模板模式支持（JS 兼容子页面仍明确报错）；循环体内表达式/条件/`@key`/事件参数按每项包装项 eager 快照计算（`item.__tpl_N` / `item.__tpl_cond_N`），`@while` 每次迭代可看到前序内联语句块对状态/块局部的修改。
- 未解析的符号/语法错误报告为 `CompileException`，定位到 `.awaui:行号`。

### 5.2 循环包装 `@foreach` / `@for` / `@while`（支持嵌套）
- `@foreach (var item in CollectionExpr)` 生成私有嵌套包装类 `__LoopNItem` 与顶层列表属性 `__loop_N`（嵌套循环属性在外层包装项上，WXML 为 `wx:for="{{outer.__loop_M}}"`，任意层级嵌套）。
- `@for (var i = 0; i < N; i++) { ... }` 将 C# `for` 头（单变量声明 + 初始化器、条件、递增表达式）经 Roslyn probe 校验后由组件上的 `__loopSrc_N` 执行并生成包装项；循环变量 `i`、表达式、条件、`@key`、事件参数都按行预计算（eager 快照）。
- `@while (condition) { ... }` 由 `__loopSrc_N` 以 `while` 执行并生成包装项，内置最多 1000 次迭代保护（超出抛带 `.awaui` 行号的运行时错误）；条件必须是 `bool`，可在循环体内用 `@{ ... }` 修改状态/顶层块局部（每次迭代按文档顺序快照表达式）。
- 每项表达式/条件/`@key` 生成包装计算属性（`item.__tpl_N` / `item.__tpl_cond_N` / `item.__key_N`），`@item.Name` / `@outer.Name` 等简单成员透传为 `__src.Name`；嵌套循环源方法与调用参数自动带上外层循环变量/局部变量。
- 循环体内的 `@{ ... }` 局部块按项执行：局部声明存到包装项字段（helper/表达式/事件参数可读），块语句按文档顺序在每项构造时执行，分支内块仅在该分支条件成立时执行（否则字段重置默认值）。
- `@key="item.Id"` 生成 `wx:key="Id"`；复杂/直接变量 key 生成 `item.__key_N` 与 `wx:key="__key_N"`；嵌套循环不允许与外层同名迭代变量（明确报错）。

### 5.3 事件与 lambda
- `@onclick="Handler"` 直接绑定；`@onclick="Method(arg, ...)"`（含循环内 `Select(item.Id)` 与 `() => Select(item.Id)` 这类简单方法调用 lambda）生成 `__event` + `data-argN` 派发。
- 顶层复杂 lambda（`() => Store.ClearFilters()`、`() => Store.Count++`、`() => _ = LoadAsync()`）、方法组（`Store.ClearFilters`）生成组件包装方法 `__evt_N`（异步 Task lambda 生成 `async Task` 包装），通过 `__bindings` 元数据注册到 Page；WXML 直接绑定 `__evt_N`。
- 块 lambda：顶层 `@onclick="() => { Count++; }"` 等语句块 lambda 生成 `__evt_N` 包装方法（支持多条语句/赋值/调用）；输入块/表达式 lambda `e => { Query = e.Value; }` 生成 `__evt_N(AwAUI.InputEvent e)`，运行时从 `e.detail.value` 构造 `InputEvent`。
- 顶层/输入事件包装 lambda 可捕获 `@if` 模式变量（改写为 `__tpl_bind_N()` 访问器）和内联 `@{ ... }` 块局部（改写为生成字段）；分支不成立时访问器返回默认值且不会执行危险源表达式。
- 支持顶层 `async () => { await SaveAsync(); Done = true; }` 块 lambda（生成 `async Task __evt_N()`，运行时返回 Task/Promise）；`async () => await Foo()` 表达式 lambda 同样支持。
- 循环内块 lambda 仅支持单个组件方法调用语句/表达式（`() => Pick(item.Id)`、`() => { Pick(item.Id); }`），并扩展到成员对象调用 `() => Store.Delete(item.Id)`（接收者不能引用循环变量/循环局部变量）：参数作为 `data-argN` 传入，运行时派发到生成的 `__evt_N(arg0, ...)` 包装方法（方法体调用 `Store.Delete(__p0)`）。
- 仍不支持：多参数 lambda、输入 lambda 在循环内、`async` lambda 在循环内、循环内多语句块 lambda、循环内依赖循环变量/局部变量的成员接收者调用；均报告 `.awaui:行号` 的 `CompileException`。

### 5.4 `@if` 模式变量绑定
- 支持顶层与循环内 `is` 模式绑定并在分支内使用绑定变量：`@if (RepoStarsText() is { Length: > 0 } starsText)`、`@if (x is { } nonNull)`、`@if (x is int n && n > 0)`；绑定变量可用于文本/属性插值、复杂表达式、嵌套 `@if`/循环、事件参数以及事件包装 lambda 捕获。
- Lowering：条件改为生成布尔属性/包装条件，绑定值生成带类型的内部访问器（`__tpl_bind_N()`）与匹配判定（`__tpl_match_N()`），绑定变量引用改写为访问器调用；条件不成立时引用绑定变量的表达式不会执行（空值/短路保护），运行时随 `__view` 同步更新。
- 单次求值：顶层模式绑定每次 refresh 只求值一次源表达式（`__tplRefresh()` 重置缓存，`__tpl_eval_N()` 同时生成匹配结果与绑定值，后续 `__tpl_match_N()`/`__tpl_bind_N()` 读取缓存）；循环内绑定访问器仍按调用传循环参数求值（未做每项缓存，属部分解决）。
- 绑定变量类型来自 Roslyn probe 语义模型；嵌套在属性子模式中的绑定（如 `is { Inner: { } v }`）或非 `@if` 条件中的 `is` 绑定变量会明确报错，不会静默降级。

### 5.5 内联语句块 `@{ ... }`
- 支持顶层、`@if`/`@switch` 分支内以及 `@foreach`/`@for`/`@while` 循环体内的内联 C# 语句块；块不输出 WXML。
- 支持：局部声明（`var x = expr;` 或显式类型，必须有初始化器）、赋值表达式语句、方法/表达式语句；`await`、`out var`、嵌套控制流语句等会明确报 `.awaui:line` 错误。
- 顶层/分支块：局部变量生成私有字段（按 probe 解析类型，字段名带块前缀防冲突），语句改写为字段赋值/表达式并生成 `internal void __tplRefresh()`；运行时在读取 `__view` 前调用 `__tplRefresh()`（`toViewData` → `config.data` / `syncPage` 自动刷新）。`__tplRefresh` 不会暴露为页面方法。分支内语句块按分支条件惰性执行（`if (guard) { ... } else { fields = default; }`），非活动分支不再产生副作用且其字段重置为默认值。
- 循环内块：局部变量与语句生成到包装项上（`__tplL_<block>_<name>`），在 `__loopSrc_N` 逐项构造时按文档顺序执行；后续表达式/条件/事件参数按项快照读取，分支内块同样按当前项的分支条件惰性执行并重置字段。
- 局部变量在标记词法作用域内可见（同一块/后续兄弟节点/子树）；同名重复声明/与循环变量冲突会明确报错。

### 5.6 其他限制
- 循环元素类型为匿名类型时暂不支持（请在 `@code` 中定义具名类型）。
- `@for` 仅支持单个带初始化器的循环变量声明；`@while` 最多 1000 次迭代；两者条件/递增表达式需为 probe 可校验的 C# 表达式。
- `@switch` 仅支持常量 `case` 标签（字符串/数字/枚举/字符）与 `default`，可选 `break;`；不支持 `when`、范围 `..`、关系/类型/模式标签（明确报错）。每个分支条件独立求值选择器（未缓存选择器结果）。
- 循环内模式绑定访问器未做每项缓存（见 5.4）；循环内成员对象事件调用接收者不能引用循环变量/局部变量；`async`/多参数 lambda 与循环内多语句块 lambda 仍报错。
- 动态 class 的 CSS 保留为启发式：页面会在 `CssTools.Analyze` 前扫描 `data`/`runtime`/`behavior` JS 与组件页 `csharp.sources`/`@code` 的字符串字面量，与 `styleSheet` class 选择器求交后保留对应规则（v0.12，显式 `extraClasses` 仍并集生效）；仅按空白切分完整 token，插值/拼接片段（如 `$"tone-{state}"`、`` `tone-${state}` ``、`"tone-" + state`）不会被拼接推导，请写出完整字面量或放入 `extraClasses`。组件 WXSS 仍只扫描组件 C# 字符串字面量 token。

## 6. `<AppIcon>` 图标库

- `Name` 为图标键（静态字符串或动态表达式），`Class` 为附加样式类。
- 编译器内置 45+ 线性图标（`lens / upload / download / grid / table / pivot / trend-up / trend-down / sparkles / layers / database / clock / alert / filter / sun / moon / shield / refresh / x / plus / minus / check / chevron-* / search / bookmark / star / info / sliders / target / pie / file / globe / arrow-* / arrow-down-right / arrow-up-right / edit / more / sort / trash / copy / eye`）。
- 实现为 `.app-icon.ai.ai-<name>`：16px 基准、继承 `currentColor`，使用 base64 SVG `mask-image`（在微信开发者工具模拟器已实测；真机 / Skyline 兼容性仍待验证）。
- 静态 `<AppIcon Name="...">` 会校验图标名，不存在的图标在编译期明确报错；动态表达式名（`@...`）运行时为空时仍渲染空白。

## 7. `<Chart>` 图表组件（Canvas 2D）

`<Chart>` 是编译器内建的自闭合标签，输出共享自定义组件 `<awa-chart>`（`components/awa-chart/`），绘制由 `runtime/awa2wx-canvas.js` 完成（无业务逻辑，纯渲染 + 命中测试）。仅当项目使用 `<Chart>` 时才写出组件与运行时文件，并自动在对应页面的 `.json` 写入 `"usingComponents": { "awa-chart": "../../components/awa-chart/awa-chart" }`。

| 属性 | 必填 | 生成 WXML | 说明 |
| --- | --- | --- | --- |
| `Data` | 是 | `chart-data="{{...}}"` | 数据路径（`ChartData` / `@ChartData`）或 `@(expr)`；只允许 WXML 安全路径/表达式。C# 模板模式（`@code` 或 `csharpTemplates`）下可为 `@Helper()`，自动降为 `{{__tpl_N}}` |
| `Height` | 否 | `height="{{220}}"` | 正数 px（默认 220）或 `@expr`（如 `@ChartHeight`） |
| `Kind` | 否 | `kind="bar"` | `bar` / `line` / `pie` / `donut`，覆盖 payload 内的 `kind` |
| `ShowLegend` | 否 | `show-legend="{{true}}"` | `true` / `false` 或 `@expr`，默认 `true` |
| `@ontap` | 否 | `bind:tap="Handler"` | 仅支持方法名；带参调用/lambda 明确报错 |

- 不支持子元素（如 `<Chart ...><div/></Chart>`）、未知属性、非法 `Kind`/`Height`/`Data`，均抛带行号的 `CompileException`。
- 生成结构：`<awa-chart chart-data="{{ChartData}}" height="{{220}}" kind="bar" show-legend="{{true}}" bind:tap="OnTap" style="display:block;width:100%;"></awa-chart>`；内部 `<canvas type="2d">` 使用 DPR 缩放、`createSelectorQuery().select('#chart-canvas').fields({ node, size, rect })` 绘制，`onTap` 做命中测试并绘制 tooltip，同时 `triggerEvent('tap', ...)` 通知页面。
- payload（大小写兼容：`kind`/`Kind`、`categories`/`Categories`、`series`/`Series`、`labels`/`Labels`、`values`/`Values`，`showLegend`/`ShowLegend`）：

```json
{
  "kind": "bar",
  "categories": ["1月", "2月", "3月"],
  "series": [
    { "name": "订单", "color": "#d97706", "values": [12, 18, 24] },
    { "name": "复购", "color": "#0f766e", "values": [4, 6, 9] }
  ],
  "stacked": false,
  "showLegend": true
}
```

- 饼图/环形图简便写法：`{ "kind": "pie", "labels": ["小程序", "App", "网页"], "values": [46, 28, 18] }`（或 `slices` + `labels`）。C# 侧用普通 class/record（如 `ChartPayload` + `ChartSeriesView`）经 `toPlain()` 序列化即可，示例见 `samples/chart-mini/`。
- 预览器会把 `<awa-chart>` 渲染为 HTML `<canvas>` 并复用同一 `awa2wx-canvas.js` 绘制与点击命中测试。
- **AwAUI.Charts 标签（v0.14）**：`<PieChart>`、`<LineChart>`、`<BarChart>` 内建识别并同样降级为 `<awa-chart>`（不生成未知自定义组件）；C# 侧支持 `AwAUI.Color`、`AwAUI.Charts.PieSlice`/`ChartSeries`/`ChartPoint`/`ChartPadding`。
  - `PieChart`：`Slices` → slices；`InnerRadiusRatio > 0` 选 `kind="donut"` 并传 `inner-radius-ratio`；支持 `ShowSliceLabels`、`ShowLegend`、`Padding`、`UsePortalTooltip`、`Height`、`Width`（响应式 100%）、`@ontap`。
  - `LineChart`：`Series` → series，`XLabels` → x-labels；接受 `Smooth`、`ShowGridLines`、`ShowCrosshair`、`MaxRenderPoints`、`ShowLegend`、`Padding`、`UsePortalTooltip`、`Height`、`Width`、`@ontap`。
  - `BarChart`：`Series` → series，`Categories`（必填）→ categories；接受 `ShowGridLines`、`ShowValueLabels`、`CornerRadius`、`ShowLegend`、`Padding`、`UsePortalTooltip`、`Height`、`Width`、`@ontap`。
  - 多序列 `ChartSeries` 支持 `Points`/`Values`、`Color`、`IsVisible`（隐藏系列不渲染）；`awa2wx-canvas.js` 支持 `Slices` 逐片颜色、环形孔洞命中、padding、网格/值标签/圆角柱；旧 payload 形状保持兼容。
  - 限制：`ShowSliceLabels`/`UsePortalTooltip`/`Smooth`/`ShowCrosshair`/`MaxRenderPoints`/`Width` 接收但当前渲染为 no-op；`<DonutChart>` 及 `RadarChart`/`ScatterChart`/`CandlestickChart`/`StreamingLineChart` 等不支持；`BarChart` 的 `Title`/`StartAngleDegrees`/`YMin/YMax` 等未支持属性明确拒绝；`AwAUI.Color` 为 CSS 字符串（`WithAlpha/R/G/B/A` 未映射）。

## 8. CSS 抽取（`styleSheet`）

- 全局 Token：**所有只包含 `--*` 自定义属性声明的顶层规则**都会写入 `app.wxss`；`:root` 会改写成 `page`，其他选择器（`.lens-root`、`.lens-root.dark`、`.root.dark` 等）原样保留。嵌套规则中的自定义属性只作为普通共享规则扁平化，不会升级为全局 Token。
- 嵌套 CSS / CSS Nesting（v0.12，Issue #4）：顶层规则内可嵌套样式规则与 `@media`，抽取前扁平化为标准 WXSS 选择器（WXSS 对嵌套语法支持不可靠）：
  - 后代嵌套：`.card { .title { ... } }` → `.card .title`；支持任意深度。
  - `&` 展开：`&:hover` → `.card:hover`、`& > .x` → `.card > .x`、`&.active` → `.card.active`、`.dark &` → `.dark .card`、`& + &` → `.card + .card`；子选择器不含 `&` 时等价于后代选择器。
  - 多选择器笛卡尔积：`.a, .b { & > .c, .x { ... } }` → `.a > .c, .b > .c, .a .x, .b .x`。
  - 与嵌套规则并列的声明保留在父规则中（按声明顺序合并到父规则）；只有嵌套子规则、没有自身声明的父选择器不输出空规则。
  - 嵌套在规则内的 `@media` 中可直接写声明（作用于外层选择器）或继续嵌套规则/`&` 选择器。
- `@media` 支持（v0.12）：顶层与规则内嵌套的 `@media <condition> { ... }` 都会保留条件并输出 `@media ... { ... }`；内部规则同样参与可达 class 过滤，媒体块内没有任何规则命中时整个块被丢弃；媒体块内引用的 `@keyframes` 若被保留规则引用会提升到共享规则区顶部输出；媒体块内的嵌套 `@media` 保持结构嵌套（条件不做合并）。
- 页内共享规则：按生成 WXML 中的 class + `extraClasses` + 自动推导的动态 class 过滤每个扁平原规则；只保留至少一个选择器命中的规则；跳过 `::-webkit-*`、包含 `:root`、`html`/`body` 开头以及不含 class 的选择器（媒体块内同样适用）。
- 动态 class 推导（v0.12，Issue #2）：扫描页面 `data`/`runtime`/`behavior` JS 字符串/模板字面量片段及 `component` 页 `csharp.sources` + `@code` 块字符串字面量，按空白切分合法类名 token，仅保留确实作为 class 选择器出现在 `styleSheet` 中（含嵌套规则内选择器；忽略声明值与字符串）的 token，在分析前加入 `UsedClasses`；无 `styleSheet` 则跳过。`PageBuildResult.InferredClasses`（排序）与 `BuildResult.InferenceWarnings`（非致命，不影响 `--strict`）/`REPORT.md` 的 `- Inferred dynamic classes: ...` 记录结果。插值/拼接片段不拼接，需要完整字面量或 `extraClasses`。
- 被保留规则（含 `@media` 内保留规则）中 `animation` / `animation-name` 引用的 `@keyframes` / `@-webkit-keyframes` 会被复制，未被引用的关键帧丢弃。
- 其他 at-rule（`@import`、`@theme`、`@supports`、`@layer`、`@container`、`@font-face` 等）：**不会静默吞掉**——安全跳过整个 at-rule，在 `CssAnalysis.Diagnostics` 记录 `warning` / `css-unsupported-at-rule` 诊断（包含 at-rule 文本），并在构建报告 `REPORT.md` 的 `## CSS diagnostics` 章节列出；不会写入 WXSS。当前这些 at-rule 的块内容不做内部扁平化或降级。
- `pageWxss` 中的手写覆盖（移动端布局、`mp-*` 类、`sticky`、表格滚动等）原样追加在抽取规则之后（不经过嵌套/`@media` 处理）。
- 预览 CSS 转换（`ToPreviewCss`）会处理扁平化后的规则与 `@media` 块：`page` → `body`，`view/text/image/scroll-view` → 预览 HTML 标签。
- 已知限制：嵌套声明在父规则内按源码声明顺序合并，父规则整体输出在嵌套子规则之前（极端的“嵌套规则后再覆盖同名属性”级联顺序会归一化）；不支持的 at-rule 内部规则直接跳过；`rpx` 自动转换与完整 CSS 兼容诊断仍待后续。
- 微信对 WXSS 有自己的限制与差异；未识别的属性不会报错，但可能在真机上被忽略，建议在开发者工具 / 真机复核。

## 9. 预览器（`preview/`）

- 单页工程输出 `preview/index.html`；多页工程输出 `preview/<page>/index.html` 与索引页 `preview/index.html`。
- 由 `wxml-shim.js` 在浏览器里解释生成的 WXML 子集：`wx:if/elif/else`、`wx:for`（`wx:for-item` / `wx:for-index`）、`{{expr}}`、`bindtap` / `bindinput`、`bind:tap`、`data-*`、`<block>`。
- `<awa-chart>` 在预览中渲染为 HTML `<canvas>`，经 `preview/awa2wx-canvas.js` 绘制，点击会命中测试并重绘 tooltip（同时派发页面 `@ontap`）。
- 通过内置 CommonJS loader 运行生成的 `page.js + data.js + runtime.js`（data/runtime 可缺省）；`Page()` / `setData()` 由 shim 提供，重新渲染 DOM 并保留输入框焦点。
- 地址栏参数可注入初始状态：`?sample=saas`、`?tab=table`、`?dark=1`（参数本身由页面 behavior 解释，shim 只负责派发对应的 Page 方法）。
- `awa2wx dev` / `awa2wx serve` 可启动零依赖本地服务器托管预览；它不是小程序运行时，不保证覆盖所有 WXML/WXSS 行为。

## 10. 编译期诊断

- 所有解析/语义错误抛 `CompileException`，CLI 打印单行错误并返回退出码 1 或 2。
- 可恢复的信息（丢弃的属性、无 `wx:key` 等）记录在 `CompileStats` / 构建报告里。
- 暂未提供源码行列级诊断与 source map（路线图 v0.2）。
