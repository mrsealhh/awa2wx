# 配置参考：`awa2wx.json`

每个被编译的目录需要一个 `awa2wx.json`，所有文件路径都相对于该目录，**必须是项目目录内的相对路径**（绝对路径或 `..` 越界会被拒绝）。

```json
{
  "name": "awalens-mini",
  "appId": "touristappid",
  "preview": true,
  "window": {
    "navigationBarTitleText": "AwaLens · 数据透视台",
    "navigationBarBackgroundColor": "#f7f4ee",
    "navigationBarTextStyle": "black",
    "backgroundColor": "#f7f4ee",
    "backgroundTextStyle": "light"
  },
  "csharp": {
    "sources": ["logic/LensModels.cs", "logic/OverviewPage.cs", "logic/SnapshotData.cs"],
    "output": "generated/csharp.js"
  },
  "pages": [
    {
      "name": "overview",
      "title": "AwaLens · 数据概览",
      "markup": "pages/Overview.awaui",
      "styleSheet": "styles/app.css",
      "extraClasses": ["insight-card", "tone-positive", "kind-chip", "ring-wrap", "warn"],
      "pageWxss": "styles/overview.wxss",
      "component": "AwaLensMini.OverviewPage"
    }
  ]
}
```

> 页面用 `component`（C# 组件，推荐）或 `behavior`（JS 文件，二选一）。`runtime` / `data` 均为可选；`awa2wx init <dir> --csharp` 会生成最小 C# 组件 starter，`awa2wx init <dir>` 会生成 JS starter。

## 顶层字段

| 字段 | 必填 | 说明 |
| --- | --- | --- |
| `name` | 是 | 项目名；用于默认输出目录 `dist/<name>` 与 `project.config.json` 的 `projectname`。仅允许字母、数字、`.`、`_`、`-` |
| `appId` | 否 | 写入 `project.config.json`；默认 `touristappid`。CLI 可用 `--appid` 覆盖；微信开发者工具 CLI 需要有效测试 AppID |
| `preview` | 否 | 是否生成浏览器预览，默认 `true`；CLI `--no-preview` 可覆盖 |
| `window` | 否 | 写入 `app.json` 的 `window` 配置；缺省值见 `WindowConfig` |
| `csharp` | 否 | C# → JS 编译配置：`sources`（相对路径数组）、`output`（模块输出路径，默认 `generated/csharp.js`）；详见 [csharp-subset.md](csharp-subset.md) |
| `pages` | 是 | 至少 1 个页面；页面 `name` 必须匹配 `^[a-z][a-z0-9-]*$` 且不重复 |
| `components` | 否 | 自定义组件配置数组（见下方「组件字段 `ComponentConfig`」）；未列出但页面中使用的大写标签会按 `components/<Tag>.awaui` 自动发现，详见 [components.md](components.md) |
| `assets` | 否 | 静态资源文件/目录的相对路径数组（如 `["assets"]`），原样复制到 `miniprogram/` 与 `preview/` 下相同相对路径，供 `<image src="/assets/...">` 等引用；越界、不存在或覆盖生成文件会报错 |

### 组件字段 `ComponentConfig`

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

| 字段 | 必填 | 说明 |
| --- | --- | --- |
| `tag` | 否 | `.awaui` 中的 PascalCase 标签；默认取 `markup` 文件名（不含扩展名）。输出目录/标签为 kebab-case（`StatBadge` → `stat-badge`） |
| `markup` | 是 | 组件 `.awaui` 相对路径；编译为 `components/<kebab>/<kebab>.{wxml,wxss,js,json}` |
| `component` | 否 | C# 组件类全名；默认 `<markup @namespace>.<文件名>`（无 `@code` 时必须显式配置；类需可无参构造） |
| `styleSheet` | 否 | 组件样式抽取源；省略时沿用首个页面的 `styleSheet` |
| `pageWxss` | 否 | 追加到组件共享规则之后的 WXSS 覆盖 |
| `csharpTemplates` | 否 | 对没有 `@code` 块的外部组件类显式启用 C# 模板 lowering（默认 `false`；有 `@code` 自动启用）。组件类需为 `partial`，生成成员写入 `<markup>.tpl.g.cs` |

组件 props/事件/slot/children 契约、`usingComponents` 生成、嵌套组件、有状态预览与剩余限制见 [components.md](components.md)。组件事件 lambda 生成的包装方法写入 `<markup>.evt.g.cs`（外部 C# 页面类/组件类需声明 `partial`）。

### C# 组件模式示例

```json
{
  "name": "todo-mini",
  "csharp": {
    "sources": ["logic/TodoModels.cs", "logic/TodoPage.cs"],
    "output": "generated/csharp.js"
  },
  "pages": [
    {
      "name": "todo",
      "markup": "pages/Todo.awaui",
      "styleSheet": "styles/theme.css",
      "component": "TodoMini.TodoPage"
    }
  ]
}
```

配置 `component` 后不需要 `behavior`；awa2wx 会编译 C# 并生成 `pages/<name>/<name>.js` 与 `runtime/awa2wx-runtime.js`。C# 子集与绑定约定见 [csharp-subset.md](csharp-subset.md)。

## 页面字段 `PageConfig`

| 字段 | 必填 | 输出/作用 |
| --- | --- | --- |
| `name` | 是 | 路由 `pages/<name>/<name>` |
| `title` | 否 | 页面 `.json` 的 `navigationBarTitleText`；默认用 `name` |
| `markup` | 是 | `.awaui` 源文件 → 生成 `<name>.wxml`；标签与属性见 [supported-subset.md](supported-subset.md#1-元素与标签映射) |
| `styleSheet` | 否 | AwAUI 风格样式表（如 `app.css`）；用于抽取 `:root` / `.lens-root.dark` Token 与按可达 class 过滤共享规则 |
| `extraClasses` | 否 | 运行期动态生成、但 WXML 静态扫描不到的 class（如 `insight-card tone-positive`），用于让 CSS 抽取保留对应规则 |
| `pageWxss` | 否 | 追加到共享规则之后的 WXSS（移动端布局覆盖、`mp-*` 等自有类） |
| `behavior` | 二选一 | 页面逻辑 JS（`Page({...})`），原样复制为 `pages/<name>/<name>.js` |
| `component` | 二选一 | C# 页面组件全名（如 `TodoMini.TodoPage`）；与 `behavior` 互斥，配置后自动生成 Page 行为并调用 `createPage()` |
| `csharpTemplates` | 否 | 对没有 `@code` 块的 `component` 页面显式启用 C# 模板表达式/循环/事件 lowering（默认 `false`；有 `@code` 时自动启用）。组件类必须声明为 `partial`，生成成员写入 `<markup>.tpl.g.cs` |
| `runtime` | 否 | 运行时 JS，复制为 `runtime/<文件名>`；所有页面可共用。`component` 模式自动使用内置 `runtime/awa2wx-runtime.js` |
| `data` | 否 | 数据模块，复制为 `pages/<name>/data.js` |

### 样式抽取规则

1. `styleSheet` 中**所有只包含 CSS 自定义属性（`--*`）声明的顶层规则**都会进入 `app.wxss` 作为全局 Token：`:root` 会改写为 `page`，其他选择器（如 `.lens-root`、`.lens-root.dark`、`.root.dark`、`.theme[data-theme="dark"]`）原样保留。
2. 对每个页面，只保留选择器中包含「WXML 使用到的 class ∪ `extraClasses`」的顶层规则；同时过滤掉 `::-webkit-*`、`@media`、`@import`、`@theme` 等小程序不需要/不支持的顶层块。
3. 规则中 `animation` 引用到的 `@keyframes` 会被一并保留。
4. `pageWxss` 位于共享规则之后，可覆盖桌面样式，实现移动端布局。
5. 取第一个配置了 `styleSheet` 的页面作为全局 Token 来源；多页面共享同一设计系统时保持简单。

> 为什么需要 `extraClasses`？WXML 里像 `class="@ins.toneClass"` 这样的动态 class 无法在编译期从模板直接看到；把运行期会出现的 class 列在 `extraClasses` 中，抽取器才能保留 `.insight-card.tone-positive` 等规则。未来版本会从 data/runtime 自动推导。

## JS 模式（`behavior / runtime / data`）契约

JS 模式仍可用，但 v0.4 起推荐使用 C# `component` 模式。awa2wx **不翻译**手写 JS，只按约定复制：

- `pages/<name>/<name>.js`（来自 `behavior`）：
  - 调用全局 `Page({...})`；事件方法名与 `.awaui` 中 `@onclick="Method"` 对应；
  - 对于 `@onclick="Method(arg)"`，编译器输出 `bindtap="__event" data-evt="Method" data-arg0="{{arg}}"`，behavior 中实现 `__event(e)` 做派发（参考 `samples/hello-mini/behavior/hello.page.js` 与 C# 模式的 `createPage` 自动派发）；
  - `@oninput` 等直接绑定为 `bindinput="Handler"`，`Handler(e)` 从 `e.detail.value` 取值；
  - 通过 `require('./data.js')` 读取数据模块；通过 `require('../../runtime/<runtime 文件名>')` 读取运行时。
- `runtime/<文件名>`（来自 `runtime`）：纯 CommonJS 模块；所有页面共用（同名文件内容必须一致）。
- `pages/<name>/data.js`（来自 `data`）：纯 CommonJS 模块，用 `module.exports = {...}` 导出可序列化数据。

预览器会用内置 CommonJS loader 把页面 JS、data/runtime 以及 C# 模式的 `generated/csharp.js`、`runtime/awa2wx-runtime.js` 一起打包进 `preview/modules.js`。

## CLI

```text
awa2wx init <dir> [--name <project-name>] [--csharp]
awa2wx build <projectDir> [--out <dir>] [--appid <wx...|touristappid>] [--no-preview]
awa2wx dev <projectDir> [--out <dir>] [--appid <...>] [--port 5173] [--open]
awa2wx serve <buildOutputDir> [--port 5173] [--open]
awa2wx analyze <file.awaui> [more.awaui ...]
awa2wx version | help
```

- `--out` 默认 `./dist/<project name>`；不能与项目目录相同。
- 生成时只清理输出目录里的 `miniprogram/` 与 `preview/`，保留输出目录中的其他文件（如 `screenshots/`）。
- 多页面工程的预览输出为 `preview/<page>/index.html` 加索引页 `preview/index.html`；单页工程仍在 `preview/index.html`。
- `dev` = `build`（强制生成预览）+ `serve`；`serve` 使用零依赖 `TcpListener` 静态服务器（仅监听 `127.0.0.1`，开发用途）。
- 构建失败返回非零退出码；用户输入错误抛 `CompileException` 并在 stderr 输出清晰原因。
