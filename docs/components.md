# 自定义组件（v0.10 M3）

把 AwAUI 组件（`.awaui` + C#）编译为微信小程序自定义组件：`miniprogram/components/<kebab>/<kebab>.{wxml,wxss,js,json}`，并在使用它的页面 `.json` 中自动生成 `usingComponents`。
M3 在 M2（slot/children、组件事件 lambda、有状态预览）之上新增：**真实小程序多实例 C# 状态隔离**、**`async` / 带参数组件事件 lambda（自动推断 detail 类型）**、**slot fallback 内容**、**组件动态 class 字面量 CSS 保留**。

## 1. 配置与自动发现

`awa2wx.json` 可选 `components` 数组（字段均可省略，按默认值推导）：

```json
{
  "components": [
    {
      "tag": "StatBadge",
      "markup": "components/StatBadge.awaui",
      "component": "MyApp.Components.StatBadge",
      "styleSheet": "styles/theme.css",
      "pageWxss": "styles/badge.wxss",
      "csharpTemplates": false
    }
  ]
}
```

| 字段 | 默认值 | 说明 |
| --- | --- | --- |
| `tag` | markup 文件名（不含扩展名） | `.awaui` 中的 PascalCase 标签，如 `StatBadge`；输出 kebab 目录 `stat-badge` |
| `markup` | 必填 | 组件 `.awaui` 路径（项目内相对路径） |
| `component` | `<markup @namespace>.<文件名>` | C# 组件类全名；无 `@code` 时需显式指定，类需可无参构造 |
| `styleSheet` | 首个页面的 `styleSheet` | 组件 WXSS 也用 `CssTools.Analyze` 按组件 `UsedClasses` 抽取共享规则 |
| `pageWxss` | 无 | 追加在组件 WXSS 末尾的覆盖样式 |
| `csharpTemplates` | `false` | 对没有 `@code` 块的外部组件类显式启用 C# 模板 lowering（表达式/循环/事件）；组件类必须声明为 `partial`，生成成员写入 `<markup>.tpl.g.cs` |

**自动发现**：页面或组件 `.awaui` 中出现未配置的 **首字母大写** 标签（如 `<StatBadge ...>`）时，编译期自动查找 `components/<Tag>.awaui`（先精确文件名，再在 `components/` 中按大小写不敏感匹配）。找不到则抛 `CompileException`，带上 `markupPath:line` 与建议路径。小写未知标签仍按既有 `Unsupported element <tag>` 报错。

`components/<kebab>/<kebab>.json` 固定包含：

```json
{
  "component": true,
  "styleIsolation": "apply-shared",
  "usingComponents": {}
}
```

使用 **命名 slot**（`<slot name="...">`）时额外生成 `"options": { "multipleSlots": true }`；只用默认 slot 或不用 slot 的组件 JSON 保持原样。

嵌套组件（组件 A 使用组件 B）会在各自 `.json` 的 `usingComponents` 中声明直接子组件；页面 `usingComponents` 会包含直接与传递依赖。

## 2. 属性（props）契约

组件 C# 类的 **public 可读且 public 可写、非静态** 实例属性/字段（排除 `__` 前缀与 init-only）会成为小程序属性：

- 元数据：`CSharpTranspiler` 填充 `CSharpTypeMetadata.Props`，`CSharpEmitter` 输出 `Class.__props = [{"name":"Count","type":"int"}, ...]`。
- 小程序属性键：C# 成员名首字母小写（`Label` → `label`，`Count` → `count`）。
- WXML 标签属性大小写不敏感匹配 C# 属性名；输出属性名为 lowerCamelCase：
  - `class` / `Class` → `class="..."`（宿主 class 透传，支持插值）。
  - `slot` → `slot="..."`（静态 slot 名，仅用于作为父组件子节点时；见第 3 节）。
  - 其他属性必须是已声明 prop，否则报 `Unknown property 'X' on component <Tag> at line N`。
  - 值包含 `@...` / `@(...)` 插值时转换为 `{{...}}`（如 `Count="@Apples"` → `count="{{Apples}}"`）。
  - 字面量：目标 prop 为数值/布尔类型且可解析时输出 `{{3}}` / `{{true}}`；否则转义为普通字符串属性（`Label="Apple"` → `label="Apple"`）。
- `createComponent` 为每个 prop 生成 `type: null`（接受任意 JSON）、`value: undefined`、`observer(newVal)`：非 null/undefined 时写入**当前小程序实例对应的 C# 实例**并按简单类型做基础转换（string/number/bool），然后 `syncPage` 刷新该实例视图。`attached` 时还会把 `this.properties` 中的初始值补写进该实例的 C# 对象。
- 支持简单类型（string/bool/数值）与 JSON 形态的数组/对象；**v0.14 支持源类型组件的活对象 prop**：当组件 C# 属性类型是编译源码中的类（如 `public LensStore Store { get; set; }`）且标签属性是父级 owner 的简单路径（`Store="Store"`，也接受 `@Store`/`@(Store)`/`Store.Sub`）时，`CSharpTranspiler` 在 `__props` 标记 `"live": true`，`WxmlEmitter` 输出内部 live token（`__awa2wx_live__:<path>`）而不是 JSON 拷贝；组件运行时在 `attached`/`observer` 阶段通过 `selectOwnerComponent()` 解析父级真实 C# 对象（页面根组件回退 `getCurrentPages()`/pageId；预览 shim 用 `__owner` 建立父子关联），支持嵌套组件 owner 链与父级替换 Store 后重新下发；live prop 不进入序列化视图 data，组件 `State<T>` 变化可触发页面/组件视图自动刷新。
- **活对象 prop 的限制**：仅支持源类型组件属性 + 简单 owner 路径；非简单路径表达式（如循环项 `item.Store`）会在编译/运行时告警并回退 JSON 拷贝（不是活引用）；无法解析 owner/path 时打印明确警告并保留旧值，不静默置空；普通 string prop 不会被误判为 live token；`ref`/`out` 属性、外部 JS `Component` behavior 仍不支持；真实微信页面根 owner 解析依赖 `getCurrentPages()` 回退，**尚未真机/DevTools 验证**。`State<T>` 采用 host 级读取依赖刷新（读取 State 的 host 在变化时 sync），不是精确属性级 diff。

## 3. Slots / children（v0.10 M3：支持 fallback）

组件 `.awaui` 内可使用 `<slot>`（默认 slot）或 `<slot name="x">`（命名 slot），`<slot>` 内可写 **fallback 内容**：

```html
<!-- components/PanelCard.awaui -->
<div class="card">
  <div class="card-head"><slot name="header"><text class="card-title">@Title</text></slot></div>
  <div class="card-body"><slot><text class="card-empty">暂无内容</text></slot></div>
</div>
```

- 输出 WXML：无 fallback 时仍是 `<slot></slot>` / `<slot name="header"></slot>`；有 fallback 时输出 `<slot>fallback 标记</slot>` / `<slot name="header">fallback 标记</slot>`。
- fallback 标记走与普通组件模板相同的管线（`@expr`/`@if`/`@foreach`/事件/模板 lowering 均可用），并使用组件自身的作用域；fallback 中出现的 class 同样参与组件 WXSS 抽取。
- **真实小程序注意**：浏览器预览 shim 在父级未传对应 slot 内容时**一定**渲染 fallback；真实微信小程序 WXML 是否渲染 `<slot>` 内的子节点取决于基础库行为（本项目未在真机/DevTools 验证）。若目标基础库忽略 `<slot>` 子节点，fallback 不会显示；需要真机也稳定时，可改用 prop/`@if` 在组件内表达默认态，或由父级显式传入默认 children。
- `<slot>` 只允许出现在组件 markup 中；页面里写 `<slot>` 会报 `<slot> is only allowed inside component markup at line N`。
- `<slot>` 只支持可选 `name` 属性；`name` 必须是静态标识符（不允许 `@` 插值/空值，否则报错）。
- fallback 内禁止嵌套 `<slot>`（报 `Nested <slot> inside <slot> fallback content is not supported at line N`）。
- slot 标签不参与 CSS class 抽取（不会把 `slot` 当 class）；fallback 内的普通标签会参与。
- 组件只要有命名 slot，`<kebab>.json` 自动加入 `"options": { "multipleSlots": true }`。

父级（页面或组件）在自定义组件标签内传递 children：

```html
<PanelCard Title="@Title">
  <div slot="header"><text>Head @Title</text></div>
  <text>Body @Count</text>
  <ChildTag Label="inside" />
</PanelCard>
<PanelCard Title="Empty" />
```

编译为：

```xml
<panel-card title="{{Title}}">
  <view slot="header"><text>Head {{Title}}</text></view>
  <text>Body {{Count}}</text>
  <child-tag label="inside"></child-tag>
</panel-card>
<panel-card title="Empty"></panel-card>
```

- children 保持在 **父级作用域** 中求值与编译；父级是 `@code`/模板 lowering 页面时，children 照常走模板 lowering/WXML 管线；children 内的嵌套组件/指令/插值均可用，并计入父级的 `usingComponents` 依赖。
- 元素上的 `slot="name"` 属性可透传到 WXML（父级 children 中用于命名 slot 分发）；只接受静态标识符。
- **校验**（带 `markupPath:line`）：
  - 组件没有任何 `<slot>` 但父级传了 children → `Component <Tag> has no <slot> but children were provided at line N.`
  - 组件只有命名 slot 但父级传了未命名 children → `Component <Tag> has no default <slot> but unnamed children were provided ...`
  - 父级使用了组件未声明的命名 slot → `Component <Tag> has no <slot name="footer"> ...`
- 只有空白文本的 children 视为没有 children；无 children 时保持原来的单行 `<kebab ...></kebab>` 输出。

## 4. 事件契约（v0.10 M3：async / 带参数 lambda）

- 组件内部用 `AwAUI.UI.Component.TriggerEvent("pick", payload)`（或单参 `TriggerEvent("refresh")`）向父级发事件；编译为 `__cs.emit(this, name[, detail])`，运行时调用当前小程序组件实例的 `triggerEvent(name, detail)`。
- 父级页面/组件用法（自定义组件标签上的 `@on<event>`）：
  - **纯方法名**：`@onpick="OnPick"` → `bind:pick="OnPick"`。父级方法收到小程序事件 `e`；`createPage`/`createComponent` 单参数适配：
    - `string`：优先 `e.detail` 为字符串；否则 `e.detail.value` 转字符串；否则 `String(e.detail)`（空对象事件回退旧 dataset/空串逻辑）。
    - 数值：`e.detail` 原始值或 `e.detail.value` 转为数字。
    - `bool`：`true/'true'/1/'1'` 为真。
    - 其他/对象类型：`e.detail` 存在时直接传入 `e.detail`，否则传原始事件对象。
    - `InputEvent` 参数仍取 `e.detail.value`（兼容既有 `input` 事件）。
  - **零参数 lambda**：`() => OnPick('stat')`、`() => _ = RefreshAsync()`、`() => { OnPick('a'); }`。编译期生成父组件 partial 类上的 `public __evt_cN()` 包装方法（文件 `<markup>.evt.g.cs`），由 `__bindings` 注册到页面/父组件；WXML 绑定 `bind:pick="__evt_cN"`。返回 `Task` 的表达式（如 `() => _ = RefreshAsync()`）生成返回 `Task` 的包装，运行时 `invokeComponent` 等 Promise resolve 后再 `syncPage`。
  - **`async` lambda（M3）**：`async () => { await Task.Delay(1); OnPick('x'); }`、`async () => await PickAsync('x')`、`async () => OnPick('x')`、`async () => { OnPick('x'); }` 均生成 `public async System.Threading.Tasks.Task __evt_cN()` 包装（表达式体按语句包装执行），运行时返回 Promise 并在 resolve 后同步视图；块内多个 `await`/语句按顺序执行。
  - **带参数 lambda（M3）**：`(e) => OnPick(e)`、`e => OnPick(e)`、`(e) => { ... }`、`async (e) => { await ...; OnPick(e); }`、`(e) => _ = PickAsync(e)`。编译期扫描**子组件 C# 类**（`@code` 合成源或外部 `csharp.sources` 类）中该事件的 `TriggerEvent("<event>", payload)` 调用，并用 Roslyn 解析 `payload` 表达式的类型：
    - 只找到一种一致类型且受支持（`string`/`int`/`long`/`short`/`byte`/`double`/`float`/`decimal`/`bool`/`char`/`object`、枚举、源码定义的 class/struct/record）时，生成带该类型参数的包装方法（如 `public void __evt_c1(string e)`、`public System.Threading.Tasks.Task __evt_c1(int e)`、`public async System.Threading.Tasks.Task __evt_c2(string e)`），并在 `__bindings` 中写入参数类型元数据，运行时把 `e.detail` 适配为该类型（数值/布尔/字符串/对象）。
    - 该事件的所有 `TriggerEvent("evt")` 都**没有 payload** 时，参数类型推断为 `object`，包装接收 detail/事件对象。
    - 无法推断时在 `.awaui:行号` 明确报错：事件未在子组件 C# 类中以字面量名 `TriggerEvent("evt", ...)` 触发（含动态事件名）、同一事件多次触发且 payload 类型不一致、payload 与无 payload 混用、payload 类型不受支持（如 `List<T>`、数组、`DateTime` 等）、或显式写的 lambda 参数类型与推断类型不匹配。
    - 可显式写与推断一致的类型：`(string e) => OnPick(e)`；类型不匹配报错。
  - **方法调用带参数**：组件标签上的 `@onpick="OnPick('stat')"` 同样生成 `__evt_cN()` 包装。
  - 字符串字面量：属性里的单引号字符串（`@onpick="() => OnPick('stat')"`）会按 AwAUI 习惯规范化为 C# 字符串字面量；也可以使用单引号属性包裹 C# 双引号字符串：`@onpick='() => OnPick("stat")'`。
- **要求**：lambda / 带参调用只支持 **C# 组件页面/组件**（有 `component` 或 `@code`）；JS behavior 页面遇到组件事件 lambda 会明确报错（`JS behavior pages must use a plain method name`）。
- 无 `@code` 的外部 C# 页面类/组件类在使用组件事件 lambda（含带参/async）时必须声明为 `partial`（如 `public partial class HomePage`）；否则报 `requires C# component '...' to be declared partial`。
- 与模板 lowering 协作：组件事件 lambda 在 `TemplateLowering` 之前被 `ComponentEventLowering` 改写为纯方法名 `__evt_cN`，之后 `TemplateLowering` 照常处理页面里的 `@code` 模板表达式/循环/其他事件；两者生成的 partial 成员互不冲突。
- 仍明确不支持（均带 `.awaui:行号` 报错）：
  - 多参数 lambda：`(a, b) => ...`（`more than one parameter`）。
  - 捕获 `@foreach` 迭代变量的组件事件 lambda/调用（`references @foreach iteration variable ...`）——包装方法是类级方法，不能捕获循环变量；请在循环内使用纯方法名或把逻辑移入组件方法/页面方法。
  - 值类型/表达式不是合法语句表达式（如 `() => 1 + 2`）会以 Roslyn 诊断映射到 `.awaui:行号` 报错。

## 5. 运行时映射（`Templates/csharp-runtime.js`）

`Component(__rt.createComponent(() => new __types["Ns.Component"]()))`：

- **每个小程序组件实例一个独立 C# 组件对象（M3）**：运行时接收工厂函数，按微信组件实例 `this`（`WeakMap`/列表映射）在首次 `observer`/方法/`attached` 时调用工厂创建独立 C# 实例；`properties`、`data`、事件方法、`triggerEvent`、`OnMount` 只执行一次标记均按实例隔离，实例间不共享 C# 状态。`config.data` 取工厂 prototype 实例的初始公共视图；`attached` 时再按当前实例 props 同步。
- 兼容旧形式 `createComponent(componentObject)`（v0.9 及之前产物）：单对象共享模式保持不变。
- `properties`：来自 `Class.__props`（见上）；observer 写入当前实例的 C# 对象并 `syncPage` 仅刷新该实例。
- `data`：`toViewData(component)`（`__view` 公共可读成员，含计算属性与模板 lowering 生成的 `__tpl_N`）。
- `methods`：`__methods` 中的实例方法（排除生命周期 `OnLoad/OnShow/OnReady/OnHide/OnUnload/OnMount/OnUnmount/OnUpdate` 与 `__event`）按同名暴露，复用页面单参事件适配 + `invokeComponent`；`__bindings`（`__evt_*` / `__evt_c*`，含参数类型元数据）同样注册；另提供 `__event` 以支持 `Method(arg)` 形式（组件模板内）。
- `lifetimes`：
  - `attached`：应用初始 properties，调用 `OnLoad`、`OnShow`（若存在），否则 `syncPage`。
  - `ready`：调用 `OnMount`（仅每实例一次）与 `OnReady`（若存在）。
  - `detached`：调用 `OnUnload` 与 `OnUnmount`（若存在）。
- 事件方法通过 `component.triggerEvent` 绑定到**所属小程序组件实例**；`__cs.emit(inst, name, detail)` 在 `inst.triggerEvent` 可用时调用，否则空操作。
- 组件与页面共享同一份 `generated/csharp.js`（共享类型与静态单例）；每个组件**实例**拥有自己的 C# 组件对象（类静态字段仍按模块共享，属 C# 语义）。

## 6. 样式与模板

- 组件 `.wxml` 使用与页面相同的 `WxmlEmitter`；`@code` 组件复用 `TemplateLowering`（C# 模板表达式、`@if/@foreach`、事件 lowering）。
- 无 `@code` 的外部 C# 组件默认不做 C# 模板 lowering，模板仅接受 WXML 安全表达式；可在 `awa2wx.json.components` 中配置 `"csharpTemplates": true`（组件类需 `partial`）显式启用。
- 组件 `.wxss` 使用与页面相同的 CSS 管线（配置的 `styleSheet` 按组件 `UsedClasses` 抽取 + `pageWxss` 覆盖）；未配置 `styleSheet` 且首页面也没有时只输出 `pageWxss`/空壳。
- **动态 class 字面量保留（M3）**：组件 WXSS 抽取前，会把组件 C# 类（`@code` 合成源/外部组件类）字符串字面量中的标识符 token 加入 `UsedClasses` 启发式集合。例如 `BadgeClass => Count >= 5 ? "stat-badge-hot" : "stat-badge-calm"` 会保留 `.stat-badge-hot`/`.stat-badge-calm` 规则。该方式是启发式：可能多保留个别未用规则，但不会漏掉字面量类名；通过拼接生成的类名（如 `"tone-" + state`）不在覆盖范围内，请把完整类名写成字面量或放进模板 class 属性。
- 组件模板中可使用 `<AppIcon>`、`@if/@foreach`、`@onclick/@oninput`、`<slot>`（含 fallback）等既有子集；嵌套自定义组件也支持。

## 7. 有状态浏览器预览

预览构建（`preview/`）携带自定义组件的 WXML、JS 模块与 WXSS：

- `templates.js`：`window.__WXML`（页面）+ `window.__AWUI_COMPONENT_DEFS`（`<kebab> -> { module, wxml }`）。
- `modules.js`：CommonJS loader 额外打包 `components/<kebab>/<kebab>.js`；`window.__previewRequireFresh(id)` 为每个组件实例重新求值组件模块（进一步保证实例状态隔离）。
- `preview.css`：拼接所有组件 WXSS（再拼页面 WXSS，页面规则优先）。
- `wxml-shim.js`：实现轻量 `window.Component(config)` 捕获与组件运行时：
  - 按组件节点路径（`p/view[0]/stat-badge[1]`）维护 **持久组件实例表**；父页面 `setData` 重渲染时复用同一实例，只把新 props 通过 `observer` 写入（不重新 `attached/ready`），因此组件内部状态（如展开态、计数）在父级刷新之间保留。
  - 首次挂载创建实例：从 `__previewRequireFresh` 取得 `createComponent()` 配置，`attached` → 渲染组件 WXML → `ready`；`OnMount/OnLoad/OnShow/OnUnmount/OnUnload` 生命周期照常运行（含异步 `Task`）。
  - 组件模板用组件自己的 `data` 作用域渲染真实 WXML；`<slot>` 渲染父级传入的 children（保持父级作用域与父级事件处理器）；默认/命名 slot 都支持；**父级未传对应 slot 时渲染 `<slot>` 内的 fallback 子节点**（M3）。
  - 组件内 `bindtap`/`bindinput` 等事件调用组件方法（`this` 为组件实例，`setData` 触发重渲染）；`TriggerEvent` → `triggerEvent` 派发到父级标签上的 `bind:<event>` 处理器（页面方法或父组件方法）。
  - 支持嵌套组件（路径逐层嵌套、各自状态持久化）；`wx:if` 移除节点时调用 `detached` 并清理实例，重新出现时创建全新实例。
  - 仅当标签没有预览组件定义/模块时（例如手写 shim 测试或自定义非 `.awaui` 组件）才回退到 `<div class="awa-component" data-component="...">` 占位标签。
- 预览限制（仅预览层，不影响小程序产物）：组件实例路径按模板节点索引生成（动态 `wx:for` 列表重排可能复用错位）；`triggerEvent` 不模拟事件冒泡（只调用直接父级绑定）；组件样式在预览里是全局拼接（无样式隔离）；预览不模拟 `selectComponent`/`createSelectorQuery` 等完整组件 API。

## 8. 仍存在的限制

- **组件事件 lambda**：带参数 lambda 需要能从子组件 `TriggerEvent` 静态推断 detail 类型；仍不支持多参数 lambda、捕获 `@foreach` 迭代变量（见第 4 节）；JS behavior 页面只能写纯方法名。
- **slot**：fallback 在预览层保证渲染；真实小程序 WXML 中 `<slot>` 子节点是否作为 fallback 展示取决于基础库（未真机验证，见第 3 节）；slot 名必须静态；fallback 内不能嵌套 `<slot>`；页面里不能直接用 `<slot>`。
- **不支持 `ref/out` 属性绑定、双向绑定、`Component` 外部 JS behavior**。
- **C# 对象引用不是活引用**：跨组件传递对象/数组是 JSON 快照，不是共享可变实例；`List<T>` 等深类型 prop 仅做 JSON 传递，不保证在组件内拥有 C# 集合方法。
- **组件 props 变更依赖 `observer` + `syncPage` 全量视图 diff**；尚无细粒度依赖追踪（roadmap）。
- **组件 CSS 动态 class**：仅启发式扫描组件 C# 字符串字面量；拼接类名需自行写成完整字面量或模板 class 属性。
