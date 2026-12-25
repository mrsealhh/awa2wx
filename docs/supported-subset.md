# 支持的 `.awaui` 子集（v0.7）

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
| `<StatBadge ... />` 等大写标签 | `<stat-badge ...></stat-badge>` | 自定义组件（`awa2wx.json.components` 或自动发现 `components/<Tag>.awaui`）；支持 props、事件、slot/children（`<StatBadge>...</StatBadge>`）、嵌套组件；详见 [components.md](components.md) |
| `<slot>` / `<slot name="x">`（仅组件 markup） | `<slot></slot>` / `<slot name="x"></slot>` | 默认/命名 slot；`name` 必须静态；不支持 fallback content；命名 slot 组件 JSON 自动加 `"options": { "multipleSlots": true }`；页面内使用报错 |
| 其他标签 | — | 编译错误：`Unsupported element <X>` |

> 基础标签 + `<AppIcon>` + `<Chart>` + 自定义组件（v0.7 M2：slots/children、组件事件 lambda、有状态预览）已实现；完整组件契约与剩余限制见 [components.md](components.md)。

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
| `@key`（写在循环子元素上） | `@key="item.id"` → `wx:key="id"`；`@key="item"` → `wx:key="*this"`；其他表达式不输出 `wx:key` |
| `@{ ... }`（C# 模板模式） | 内联 C# 语句块，不输出 WXML；声明/赋值在 `__tplRefresh` 中执行并供子树表达式引用（见 5.5） |
| `@* ... *@` | 注释，编译期剥离 |
| `@namespace` / `@using` 开头行 | 捕获进 C# 编译；不会输出到 WXML |
| `@code { ... }` | 捕获为 C# partial 组件类成员并自动启用 C# 模板模式 |
| `@inject` / `@for` / `@while` / `@switch` | 编译错误 |

空白文本节点会自动忽略；文本中的换行/连续空白折叠为单个空格。

## 4. 表达式（JS 兼容子集）

- 文本插值：`@expr`（成员路径）与 `@(任意 JS 表达式)`；输出为 `{{expr}}`。
  - 例：`@active.name` → `{{active.name}}`；`@(dark ? 'sun' : 'moon')` → `{{dark ? 'sun' : 'moon'}}`。
- 属性插值同样支持：`class="@(dark ? 'lens-root dark' : 'lens-root')"`、`style="--dot: @s.accent"`、`value="@search"`。
- 允许的语法按 JS 语义书写：成员访问、`[]`、算术/比较/逻辑、三元表达式、字符串字面量（单引号或双引号）、数组/对象字面量、`Math.*` 等。
- **明确禁止**的 C# 构造：`=>` lambda、`new `、`Store.`、`LensText.`、`Invariant`、`.ToString(`、`await `、`string.`、`System.`、`?.`、`typeof `、`lock (`、`using (`，以及赋值号 `=`（比较 `==` / `!=` 允许）。
- 这些限制是有意为之：awa2wx 不会假装能翻译完整 C# 表达式；需要复杂计算时请在 behavior/runtime 中预处理成数据字段。

## 5. 事件

- `@onclick` 对应 `bindtap`；`@oninput` → `bindinput`；还支持 `@onchange`、`@onconfirm`、`@onblur`、`@onfocus`、`@onlongpress`、`@onlongtap`。还支持原生组件的 `@onlinechange`、`@onkeyboardheightchange`（textarea）、`@onanimationfinish`、`@ontransition`（swiper）、`@oncancel`、`@oncolumnchange`（picker），映射为同名 `bind...`。其他事件（如 `@onwheel`）编译报错。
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
- 自定义组件标签上的 `@on<event>`：除纯方法名外，v0.7 起支持零参数 lambda（`() => OnPick('stat')`、`() => _ = RefreshAsync()`）和方法调用（`OnPick('stat')`）——由 `ComponentEventLowering` 生成 `__evt_cN()` 包装方法并绑定 `bind:<event>="__evt_cN"`（C# 页面/组件类需为 `partial`；JS behavior 页面仍只接受纯方法名；带参 lambda / `async () =>` / 捕获 `@foreach` 变量均明确报错；细节见 [components.md](components.md)）。

## 5. C# 模板模式（`@code` 自动启用 / `csharpTemplates` 显式开启）

在 C# 模板模式下，模板里的表达式/条件/事件按 **C# 语义**经 Roslyn 编译；不再应用旧版 JS 兼容子集的禁用词表。生成的 WXML 只引用安全的数据路径（`__tpl_*` / `item.__tpl_*`）和组件/包装方法。

### 5.1 支持的表达式与条件
- 文本/属性插值：`@expr` 简写既支持成员路径也支持方法调用（如 `@Format(Count)`、`@Rows.ToString("N0", CultureInfo.InvariantCulture)`），以及 `@(任意 C# 表达式)`（三元、`?.`、字符串方法、`switch` 表达式、LINQ 等 C# 子集支持的表达式）。
- 顶层（不在 `@foreach` 内）表达式编译为 `public object __tpl_N => expr;` 只读属性，条件编译为 `public object __tpl_cond_N => cond;`（条件必须是 `bool`）；随组件 `__view` 自动同步到 `page.data`。
- 顶层简单的 public 属性/字段路径（如 `@Label`、`@if (ShowNote)`）直接保留原 WXML 表达式以兼容既有页面。
- 未解析的符号/语法错误报告为 `CompileException`，定位到 `.awaui:行号`。

### 5.2 `@foreach` 循环包装（支持嵌套）
- `@foreach (var item in CollectionExpr)` 会生成私有嵌套包装类 `__LoopNItem` 与列表属性：
  - 顶层循环属性 `__loop_N` 在组件上；嵌套循环属性 `__loop_M` 在外层包装项上，WXML 为 `wx:for="{{outer.__loop_M}}"`，支持任意层级嵌套（内层变量与外层变量可同时用于表达式/条件/helper/key/事件参数）；
  - 集合表达式与循环表达式/条件/方法调用在对应作用域上下文中求值；`@item.Name` / `@outer.Name` 等简单成员通过包装属性透传，WXML 保留成员路径；
  - 复杂表达式/条件/key 生成包装计算属性（`item.__tpl_N` / `item.__tpl_cond_N` / `item.__key_N`）；嵌套 helper 自动接收外层+内层循环变量；
  - `@key="item.Id"` 生成 `wx:key="Id"`；复杂/直接变量 key 生成 `item.__key_N` 与 `wx:key="__key_N"`；
  - 嵌套循环不允许与外层循环同名迭代变量（明确报错），避免作用域歧义。

### 5.3 事件与 lambda
- `@onclick="Handler"` 直接绑定；`@onclick="Method(arg, ...)"`（含循环内 `Select(item.Id)` 与 `() => Select(item.Id)` 这类简单方法调用 lambda）生成 `__event` + `data-argN` 派发。
- 顶层复杂 lambda（`() => Store.ClearFilters()`、`() => Store.Count++`、`() => _ = LoadAsync()`）、方法组（`Store.ClearFilters`）生成组件包装方法 `__evt_N`（异步 Task lambda 生成 `async Task` 包装），通过 `__bindings` 元数据注册到 Page；WXML 直接绑定 `__evt_N`。
- 块 lambda：顶层 `@onclick="() => { Count++; }"` 等语句块 lambda 生成 `__evt_N` 包装方法（支持多条语句/赋值/调用）；输入事件块 lambda `e => { Query = e.Value; }` 生成 `__evt_N(AwAUI.InputEvent e)`；`@foreach` 内块 lambda 仅支持单个组件方法调用语句（如 `() => { Pick(item.Id); }`），否则明确报错。
- 输入事件 lambda `e => OnSearch(e.Value)` 生成 `__evt_N(AwAUI.InputEvent e)`，运行时从 `e.detail.value` 构造 `InputEvent`。
- 仍不支持：多参数 lambda、`async` 关键字 lambda、循环内成员对象事件调用（如 `() => Store.ApplyView(v)`）、事件包装 lambda 捕获模板模式变量/内联局部变量；均报告 `.awaui:行号` 的 `CompileException`。

### 5.4 `@if` 模式变量绑定
- 支持顶层 `is` 模式绑定并在分支内使用绑定变量：`@if (RepoStarsText() is { Length: > 0 } starsText)`、`@if (x is { } nonNull)`、`@if (x is int n && n > 0)`；绑定变量可用于文本/属性插值、复杂表达式、嵌套 `@if`/`@foreach` 以及直接组件事件参数。
- Lowering：条件改为生成布尔属性/包装条件，绑定值生成带类型的内部访问器（`__tpl_bind_N()`）与匹配判定（`__tpl_match_N()`），绑定变量引用改写为访问器调用；条件不成立时引用绑定变量的表达式不会执行（空值/短路保护），运行时随 `__view` 同步更新。
- 绑定变量类型来自 Roslyn probe 语义模型；嵌套在属性子模式中的绑定（如 `is { Inner: { } v }`）或非 `@if` 条件中的 `is` 绑定变量会明确报错，不会静默降级。条件表达式可能被重复求值，建议保持纯函数/属性访问。

### 5.5 内联语句块 `@{ ... }`
- 支持顶层及 `@if` 分支内的内联 C# 语句块，例如 `@{ var page = Store.BuildTablePage(); var columns = page.Columns; }`；块不输出 WXML。
- 支持：局部声明（`var x = expr;` 或显式类型，必须有初始化器）、赋值表达式语句、方法/表达式语句；`await`、`out var`、嵌套控制流语句等会明确报 `.awaui:line` 错误。
- Lowering：声明局部变量生成私有字段（按 probe 解析类型，字段名带块前缀防冲突），语句改写为字段赋值/表达式并生成 `internal void __tplRefresh()`；运行时在读取 `__view` 前调用 `__tplRefresh()`（`toViewData` → `config.data` / `syncPage` 自动刷新）。`__tplRefresh` 不会暴露为页面方法。
- 局部变量在标记词法作用域内可见（同一块/后续兄弟节点/子树）；`@foreach` 内的 `@{ ... }` 暂不支持并明确报错。分支内的语句块按文档顺序在每次 refresh 时求值（不按分支条件惰性跳过），请避免有副作用的无保护语句。

### 5.6 其他限制
- 循环元素类型为匿名类型时暂不支持（请在 `@code` 中定义具名类型）。
- `@for` / `@while` / `@switch` 标记循环/分支暂不支持；模板事件包装 lambda 尚不能捕获模式变量/内联块局部变量（直接调用参数或 `__event` 参数可以）。

## 6. `<AppIcon>` 图标库

- `Name` 为图标键（静态字符串或动态表达式），`Class` 为附加样式类。
- 编译器内置 40+ 线性图标（`lens / upload / download / grid / table / pivot / trend-up / trend-down / sparkles / layers / database / clock / alert / filter / sun / moon / shield / refresh / x / plus / minus / check / chevron-* / search / bookmark / star / info / sliders / target / pie / file / globe / arrow-* / copy / eye`）。
- 实现为 `.app-icon.ai.ai-<name>`：16px 基准、继承 `currentColor`，使用 base64 SVG `mask-image`（在微信开发者工具模拟器已实测；真机 / Skyline 兼容性仍待验证）。
- 不存在的图标名不会报错，但渲染为空白。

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

## 8. CSS 抽取（`styleSheet`）

- 全局 Token：**所有只包含 `--*` 自定义属性声明的顶层规则**都会写入 `app.wxss`；`:root` 会改写成 `page`，其他选择器（`.lens-root`、`.lens-root.dark`、`.root.dark` 等）原样保留。
- 页内共享规则：按生成 WXML 中的 class + `extraClasses` 过滤顶层规则；只保留至少一个选择器命中的规则；跳过 `::-webkit-*`、`:root`、`html/body` 开头的选择器；忽略 `@media`、`@container`、`@supports` 等嵌套块；跳过 `@import`、`@theme`。
- 被保留规则中 `animation` / `animation-name` 引用的 `@keyframes` 会被复制。
- `pageWxss` 中的手写覆盖（移动端布局、`mp-*` 类、`sticky`、表格滚动等）原样追加在抽取规则之后。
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
