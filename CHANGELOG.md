# Changelog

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
