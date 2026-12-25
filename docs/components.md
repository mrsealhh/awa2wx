# 自定义组件（v0.6 M1）

把 AwAUI 组件（`.awaui` + C#）编译为微信小程序自定义组件：`miniprogram/components/<kebab>/<kebab>.{wxml,wxss,js,json}`，并在使用它的页面 `.json` 中自动生成 `usingComponents`。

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
      "pageWxss": "styles/badge.wxss"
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

**自动发现**：页面或组件 `.awaui` 中出现未配置的 **首字母大写** 标签（如 `<StatBadge ...>`）时，编译期自动查找 `components/<Tag>.awaui`（先精确文件名，再在 `components/` 中按大小写不敏感匹配）。找不到则抛 `CompileException`，带上 `markupPath:line` 与建议路径。小写未知标签仍按既有 `Unsupported element <tag>` 报错。

`components/<kebab>/<kebab>.json` 固定包含：

```json
{
  "component": true,
  "styleIsolation": "apply-shared",
  "usingComponents": {}
}
```

嵌套组件（组件 A 使用组件 B）会在各自 `.json` 的 `usingComponents` 中声明直接子组件；页面 `usingComponents` 会包含直接与传递依赖。

## 2. 属性（props）契约

组件 C# 类的 **public 可读且 public 可写、非静态** 实例属性/字段（排除 `__` 前缀与 init-only）会成为小程序属性：

- 元数据：`CSharpTranspiler` 填充 `CSharpTypeMetadata.Props`，`CSharpEmitter` 输出 `Class.__props = [{"name":"Count","type":"int"}, ...]`。
- 小程序属性键：C# 成员名首字母小写（`Label` → `label`，`Count` → `count`）。
- WXML 标签属性大小写不敏感匹配 C# 属性名；输出属性名为 lowerCamelCase：
  - `class` / `Class` → `class="..."`（宿主 class 透传，支持插值）。
  - 其他属性必须是已声明 prop，否则报 `Unknown property 'X' on component <Tag> at line N`。
  - 值包含 `@...` / `@(...)` 插值时转换为 `{{...}}`（如 `Count="@Apples"` → `count="{{Apples}}"`）。
  - 字面量：目标 prop 为数值/布尔类型且可解析时输出 `{{3}}` / `{{true}}`；否则转义为普通字符串属性（`Label="Apple"` → `label="Apple"`）。
- `createComponent` 为每个 prop 生成 `type: null`（接受任意 JSON）、`value: undefined`、`observer(newVal)`：非 null/undefined 时写入 C# 实例并按简单类型做基础转换（string/number/bool），然后 `syncPage` 刷新视图。`attached` 时还会把 `this.properties` 中的初始值补写进 C# 实例。
- 支持简单类型（string/bool/数值）与 JSON 形态的数组/对象；**不支持把 C# 对象引用作为可变的“活对象”跨组件传递**（跨边界只有 JSON 值拷贝）。

## 3. 事件契约

- 组件内部用 `AwAUI.UI.Component.TriggerEvent("pick", payload)`（或单参 `TriggerEvent("refresh")`）向父级发事件；编译为 `__cs.emit(this, name[, detail])`，运行时调用小程序 `triggerEvent(name, detail)`。
- 父级页面/组件用法：`@on<event>="Handler"` → WXML `bind:<event>="Handler"`。`Handler` **必须是纯方法名标识符**；带参数调用或 lambda（`OnPick('x')`、`() => ...`）在 M1 明确报错（`pages/Home.awaui:line: ... plain method name only`）。
- 父页面方法收到小程序事件 `e`；`createPage` 单参数适配：
  - `string`：优先 `e.detail` 为字符串；否则 `e.detail.value` 转字符串；否则 `String(e.detail)`（空对象事件回退旧 dataset/空串逻辑）。
  - 数值：`e.detail` 原始值或 `e.detail.value` 转为数字。
  - `bool`：`true/'true'/1/'1'` 为真。
  - 其他/对象类型：`e.detail` 存在时直接传入 `e.detail`，否则传原始事件对象。
  - `InputEvent` 参数仍取 `e.detail.value`（兼容既有 `input` 事件）。

## 4. 运行时映射（`Templates/csharp-runtime.js`）

`Component(__rt.createComponent(new __types["Ns.Component"]()))`：

- `properties`：来自 `Class.__props`（见上）。
- `data`：`toViewData(component)`（`__view` 公共可读成员，含计算属性与模板 lowering 生成的 `__tpl_N`）。
- `methods`：`__methods` 中的实例方法（排除生命周期 `OnLoad/OnShow/OnReady/OnHide/OnUnload/OnMount/OnUnmount/OnUpdate` 与 `__event`）按同名暴露，复用页面单参事件适配 + `invokeComponent`；`__bindings`（`__evt_*`）同样注册；另提供 `__event` 以支持 `Method(arg)` 形式（组件模板内）。
- `lifetimes`：
  - `attached`：应用初始 properties，调用 `OnLoad`、`OnShow`（若存在），否则 `syncPage`。
  - `ready`：调用 `OnMount`（仅一次）与 `OnReady`（若存在）。
  - `detached`：调用 `OnUnload` 与 `OnUnmount`（若存在）。
- 事件方法通过 `component.triggerEvent` 绑定到当前小程序组件实例；`__cs.emit(inst, name, detail)` 在 `inst.triggerEvent` 可用时调用，否则空操作。
- 组件与页面共享同一份 `generated/csharp.js`（共享类型与静态单例）；每个 C# 组件类在各自组件模块中实例化（非全局单例）。

## 5. 样式与模板

- 组件 `.wxml` 使用与页面相同的 `WxmlEmitter`；`@code` 组件复用 `TemplateLowering`（C# 模板表达式、`@if/@foreach`、事件 lowering）。
- 无 `@code` 的外部 C# 组件不做 C# 模板 lowering，模板仅接受 WXML 安全表达式；遇到 `.ToString(` 等 C# 构造会在编译期报错。
- 组件 `.wxss` 使用与页面相同的 CSS 管线（配置的 `styleSheet` 按组件 `UsedClasses` 抽取 + `pageWxss` 覆盖）；未配置 `styleSheet` 且首页面也没有时只输出 `pageWxss`/空壳。
- 组件模板中可使用 `<AppIcon>`、`@if/@foreach`、`@onclick/@oninput` 等既有子集；嵌套自定义组件也支持。

## 6. M1 限制（明确报错或未支持）

- **不支持 slot / children**：`<StatBadge>...</StatBadge>` 内出现非空白子节点会报 `Component <...> cannot have children ... slots/children are not supported yet`。
- **不支持组件事件参数/lambda**：见事件契约。
- **不支持 `ref/out` 属性绑定、双向绑定、`Component` 外部 JS behavior**。
- **预览仅占位**：`Templates/wxml-shim.js` 把自定义组件标签渲染为 `<div class="awa-component" data-component="<kebab>" ...>` 标签+属性占位（例如 `<stat-badge> label=Apple count=3`），不会执行组件状态/事件；完整有状态预览留待后续。
- **C# 对象引用不是活引用**：跨组件传递对象/数组是 JSON 快照，不是共享可变实例；`List<T>` 等深类型 prop 仅做 JSON 传递，不保证在组件内拥有 C# 集合方法。
- **组件 props 变更依赖 `observer` + `syncPage` 全量视图 diff**；尚无细粒度依赖追踪（roadmap）。
- 组件 CSS 中运行期动态生成的 class 需能静态出现在模板 class 属性字面量中，或等待后续 `extraClasses` 支持。
