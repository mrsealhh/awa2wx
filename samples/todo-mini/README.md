# Todo · C# → JS 示例（`samples/todo-mini`）

这是 awa2wx v0.3 的 **C# 页面逻辑直编 JS** 示例：

- `logic/TodoModels.cs`（`TodoItem`）与 `logic/TodoPage.cs`（`TodoPage`）是普通 C# 类
- 页面 `pages/Todo.awaui` 的 `@onclick` / `@oninput` / `@foreach` 直接绑定 `TodoPage` 的 public 成员与方法
- `awa2wx.json` 用 `"component": "TodoMini.TodoPage"` 声明页面组件
- **没有手写 JS behavior**：`pages/todo/todo.js` 由 awa2wx 自动生成（`Page(createPage(new TodoPage()))`），`generated/csharp.js` 由 Roslyn 前端把 C# 编译成 JS，`runtime/awa2wx-runtime.js` 提供 `List` / LINQ / 字符串 / 视图数据运行时

## 覆盖的 C# 能力

- 类、构造函数、自动属性、计算属性（`Items` / `TotalCount` / `VisibleItems` / `Summary` 等）
- `List<T>`、`foreach`、`for`、LINQ（`Where` / `Select` / `Count` / `OrderBy` / `ToList`）
- 字符串插值、`Trim`、`IsNullOrWhiteSpace`、`??`、三元表达式、整数运算
- 集合与列表的删除 / 切换、条件筛选

详细支持范围与语义差异见 [docs/csharp-subset.md](../../docs/csharp-subset.md)。

## 本地验证

```powershell
dotnet run --project src/Awa2Wx.Cli -- build samples/todo-mini --out dist/todo-mini
node samples/todo-mini/verify.js dist/todo-mini/miniprogram

# 浏览器预览
dotnet run --project src/Awa2Wx.Cli -- dev samples/todo-mini --out dist/todo-mini --port 5175 --open
```

`verify.js` 执行生成的 Page 代码（带 Page stub）并验证：初始状态、输入、添加（Trim / 空值校验）、切换完成、筛选、删除、清除已完成。

## 微信开发者工具模拟器实测

使用 `tools/devtools-verify` 的 `todo` 场景在微信开发者工具 `2.02.2611301` 模拟器实测通过：

```powershell
# 先生成带测试 AppID 的工程
dotnet run --project src/Awa2Wx.Cli -- build samples/todo-mini --out dist/todo-mini --appid wx你的测试AppID
# 另一个终端启动自动化（示例端口 9425）
cli.bat auto --project dist/todo-mini/miniprogram --auto-port 9425 --token <token> --lang zh
# 运行真实点击/输入验证
cd tools/devtools-verify
node verify.mjs --ws ws://127.0.0.1:9425 --scenario todo --out ../../artifacts/devtools-todo
```

覆盖：输入并添加待办、切换第一条完成状态、筛选「已完成」；结果与 C# 逻辑一致、控制台 0 异常。截图：`docs/todo-overview.png`、`docs/todo-filter.png`。

## 文件

| 文件 | 作用 |
| --- | --- |
| `logic/TodoModels.cs` | `TodoItem` 模型（自动属性、构造函数） |
| `logic/TodoPage.cs` | 页面组件（状态、计算属性、事件方法、LINQ 筛选） |
| `pages/Todo.awaui` | 声明式模板（绑定 C# 成员与方法） |
| `styles/theme.css` | 设计 Token（`:root`）+ 共享样式规则 |
| `awa2wx.json` | 配置 `csharp.sources` 与 `component` |
| `verify.js` | Node 逻辑回归 |
