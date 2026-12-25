# 支持的 `.awaui` 子集（v0.4）

awa2wx 面向**声明式 UI 骨架 + C# 组件/JS behavior 逻辑**。所有不支持的写法都会在编译期抛出 `CompileException`，而不是悄悄生成错误的小程序代码；`@code` 等 C# 逻辑块目前需要放到独立 `.cs` 文件（用 `component` 模式）或手写 JS behavior。模板表达式当前是 **JS 兼容子集**，尚未接入 Roslyn 语义编译（Issue #10）。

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
| `<AppIcon Name="..." Class="..." />` | `<view class="app-icon ai ai-<name> ...">` | 内置 CSS mask 图标；`Name` 可为静态或动态表达式 |
| 其他标签 | — | 编译错误：`Unsupported element <X>` |

> 仅部分基础标签 + `<AppIcon>` 已实现；自定义组件（`<FilterBar>`、`<LineChart>` 等）尚未支持。

## 2. 属性

- 支持：`class`、`style`（支持 `@expr` / `@(expr)` 混合插值，如 `style="height: @(b.h)%"`）、`id`、`placeholder`、`value`、`type`、`maxlength`、`disabled`、`name`、`password`、`placeholder-class`、`placeholder-style`、`confirm-type`、`scroll-x`、`scroll-y`、`enhanced`、`show-scrollbar`、`src`、`mode`。
- 明确丢弃（桌面/a11y 属性）：`role`、`tabindex`、`aria-*`、`title`、`alt`、`loading`、`decoding`（计入构建统计）。
- 其他未知属性：编译错误。`@key` 仅用于推导 `wx:key`，不会输出到 WXML。
- 文本/属性值中的 `& < >` 会自动转义。

## 3. 指令

| 写法 | 生成 |
| --- | --- |
| `@if (cond) { ... } else if (cond2) { ... } else { ... }` | `<block wx:if="{{cond}}">` / `<block wx:elif="{{cond2}}">` / `<block wx:else>` |
| `@foreach (var item in expr) { ... }` | `<block wx:for="{{expr}}" wx:for-item="item" wx:for-index="itemIdx" ...>` |
| `@key`（写在循环子元素上） | `@key="item.id"` → `wx:key="id"`；`@key="item"` → `wx:key="*this"`；其他表达式不输出 `wx:key` |
| `@* ... *@` | 注释，编译期剥离 |
| `@namespace` / `@using` 开头行 | 跳过 |
| `@code { ... }` | 编译错误（逻辑写到 behavior JS） |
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

- `@onclick` 对应 `bindtap`；`@oninput` → `bindinput`；还支持 `@onchange`、`@onconfirm`、`@onblur`、`@onfocus`、`@onlongpress`、`@onlongtap`。其他事件（如 `@onwheel`）编译报错。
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

- 不支持 `@onclick="() => Store.SetTab(...)"` 这类 lambda 表达式：编译期报错，提示把逻辑移入 behavior。

## 6. `<AppIcon>` 图标库

- `Name` 为图标键（静态字符串或动态表达式），`Class` 为附加样式类。
- 编译器内置 40+ 线性图标（`lens / upload / download / grid / table / pivot / trend-up / trend-down / sparkles / layers / database / clock / alert / filter / sun / moon / shield / refresh / x / plus / minus / check / chevron-* / search / bookmark / star / info / sliders / target / pie / file / globe / arrow-* / copy / eye`）。
- 实现为 `.app-icon.ai.ai-<name>`：16px 基准、继承 `currentColor`，使用 base64 SVG `mask-image`（在微信开发者工具模拟器已实测；真机 / Skyline 兼容性仍待验证）。
- 不存在的图标名不会报错，但渲染为空白。

## 7. CSS 抽取（`styleSheet`）

- 全局 Token：**所有只包含 `--*` 自定义属性声明的顶层规则**都会写入 `app.wxss`；`:root` 会改写成 `page`，其他选择器（`.lens-root`、`.lens-root.dark`、`.root.dark` 等）原样保留。
- 页内共享规则：按生成 WXML 中的 class + `extraClasses` 过滤顶层规则；只保留至少一个选择器命中的规则；跳过 `::-webkit-*`、`:root`、`html/body` 开头的选择器；忽略 `@media`、`@container`、`@supports` 等嵌套块；跳过 `@import`、`@theme`。
- 被保留规则中 `animation` / `animation-name` 引用的 `@keyframes` 会被复制。
- `pageWxss` 中的手写覆盖（移动端布局、`mp-*` 类、`sticky`、表格滚动等）原样追加在抽取规则之后。
- 微信对 WXSS 有自己的限制与差异；未识别的属性不会报错，但可能在真机上被忽略，建议在开发者工具 / 真机复核。

## 8. 预览器（`preview/`）

- 单页工程输出 `preview/index.html`；多页工程输出 `preview/<page>/index.html` 与索引页 `preview/index.html`。
- 由 `wxml-shim.js` 在浏览器里解释生成的 WXML 子集：`wx:if/elif/else`、`wx:for`（`wx:for-item` / `wx:for-index`）、`{{expr}}`、`bindtap` / `bindinput`、`data-*`、`<block>`。
- 通过内置 CommonJS loader 运行生成的 `page.js + data.js + runtime.js`（data/runtime 可缺省）；`Page()` / `setData()` 由 shim 提供，重新渲染 DOM 并保留输入框焦点。
- 地址栏参数可注入初始状态：`?sample=saas`、`?tab=table`、`?dark=1`（参数本身由页面 behavior 解释，shim 只负责派发对应的 Page 方法）。
- `awa2wx dev` / `awa2wx serve` 可启动零依赖本地服务器托管预览；它不是小程序运行时，不保证覆盖所有 WXML/WXSS 行为。

## 9. 编译期诊断

- 所有解析/语义错误抛 `CompileException`，CLI 打印单行错误并返回退出码 1 或 2。
- 可恢复的信息（丢弃的属性、无 `wx:key` 等）记录在 `CompileStats` / 构建报告里。
- 暂未提供源码行列级诊断与 source map（路线图 v0.2）。
