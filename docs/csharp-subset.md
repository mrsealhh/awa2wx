# C# → JS 编译子集（v0.5，实验性）

awa2wx 从 v0.3 起提供基于 **Roslyn** 的受限 C# → JavaScript 编译器；v0.4 用它把真实 AwaLens 示例 (`samples/awalens-mini`) 整体切换到 C# 驱动；v0.5 补齐现代 C# 常用语法（`?.`、`switch` 表达式与模式、局部函数、方法组、record `with`、异常类型语义、`override`）与更强的运行时语义。目标不是把整个 .NET 运行时搬进小程序，而是让**页面状态、事件方法、纯业务逻辑**直接用 C# 编写、编译为 JS 后在小程序 WebView / 浏览器预览 / 微信开发者工具中运行。

> 这是真正的源码级 C# → JS 转换：`samples/awalens-mini`（`OverviewPage.cs` + `LensModels.cs` + `SnapshotData.cs`）与 `samples/todo-mini`（`TodoPage.cs` + `TodoModels.cs`）**没有任何手写 JS behavior**。

## 1. 接入方式

### `awa2wx.json`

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

- `csharp.sources`：参与编译的 C# 文件（相对项目目录，必须存在且不能越界）。
- `csharp.output`：编译后的 CommonJS 模块路径，默认 `generated/csharp.js`。
- 页面配置用 `component` 替代 `behavior`：
  - 编译器生成 `pages/<name>/<name>.js`（`Page(createPage(new Component()))`）；
  - 同时生成 `runtime/awa2wx-runtime.js`（集合 / 字符串 / LINQ / 视图数据等 JS 运行时）；
  - 页面不再需要手写 JS。

### 组件绑定约定（`component`）

| C# 成员 | 生成行为 |
| --- | --- |
| public 字段 / 可读属性（含计算属性） | 进入视图快照，通过 `setData` 同步到 WXML；WXML 表达式直接引用同名成员 |
| private 字段 / 方法 | 内部状态与实现细节，不进入 `data` |
| public 实例方法 | 自动生成同名 Page 方法；`@onclick="AddTodo"` 直接调用 |
| 带参事件 `@onclick="ToggleTodo(item.Id)"` | WXML 生成 `bindtap="__event" data-evt="ToggleTodo" data-arg0="{{item.Id}}"`；`__event` 按 `__methods` 元数据做类型转换后派发 |
| `@oninput="OnNewTitleInput"`（`string value` 参数） | Page 包装方法自动传入 `event.detail.value` |
| `OnLoad()` / `OnShow()` | 映射为 Page 生命周期回调 |
| 参数转换 | 根据 `__methods` 参数类型把 dataset 字符串转换为 int / double / bool 等 |

每次事件方法返回后，运行时 `invokeComponent()` 重新读取 public 可读成员并生成视图快照，对比顶层 key 后只 `setData` 变化字段。若方法返回 `Task`/Promise，会在 Promise 完成后再次 `syncPage()`；`async` 事件方法同样适用。

### 异步与微信 API 示例

```csharp
using System.Threading.Tasks;
using Awa2Wx;

public class NotePage
{
    public string Status { get; set; } = "idle";

    public async Task SaveAsync()
    {
        Status = "saving";
        await Wx.ShowLoading("保存中");
        await Wx.SetStorage("note-status", Status);
        string saved = await Wx.GetStorage("note-status");
        await Wx.HideLoading();
        Status = saved == "saving" ? "saved" : "failed";
    }
}
```

> 组件事件方法返回异步 Promise 时，异常会在运行时 `console.error` 并同步一次视图；如果需要 UI 级错误提示，请在 C# 内 `try/catch` 处理并更新状态字段。

## 2. 支持的 C# 语言子集

### 类型声明

- `class`、`struct`、`record record(...)`（位置参数 record 生成构造参数与同名属性）、`static class`、`enum`。
- 继承：仅支持继承**同一批编译源码中定义**的类；`base(...)` / `base.Method()`、`virtual`/`override`、`abstract` 方法与 `abstract` 属性可用（`abstract` 成员不生成实现，`override` 不再被误判为重载）；不支持继承 BCL 类型。
- C# 12 primary constructor（`class Foo(int x) { ... }`）可捕获参数为 `this.x`。
- 访问修饰符（`public/private/...`）只用于判断视图成员与导出方法；JS 层不做封装。
- 不支持：嵌套类型、接口实现、委托类型声明（可忽略）、事件、索引器、运算符重载、析构函数。

### 成员

- 字段（含初始化器；实例字段默认值会按类型初始化为 `0/false/null`）；`const`/`static` 字段。
- 自动属性（`get; set;` / `init`，支持初始化器）。
- 计算属性（`=> expr` 或 `get { ... }` / `set { ... }`）。
- 方法：实例/静态、表达式体、可选参数、默认参数值、`params` 参数（数组/列表实参自动展开）、`async`/`await`、`virtual`/`override`/`abstract`。
- 局部函数（箭头函数赋值，保留 `this` 捕获，支持递归与 `async`）；方法组可作委托传入（如 `xs.Select(Transform)`、`xs.Select(obj.Method)`）。
- 构造函数：每个类型**至多一个**构造函数；支持 `: base(...)`，不支持 `: this(...)`。
- 不支持：方法重载、泛型方法、`ref`/`out`/`in` 参数与实参、扩展方法（LINQ 内置除外）。

### 语句

- 局部变量（显式类型或 `var`，数组/List 初始化器）、表达式语句。
- `if / else if / else`、`for`、`foreach`（迭代变量用 `let`）、`while`、`do ... while`、`switch`（仅常量 case；各 section 末尾自动补 `break`，不 fall-through）、`break` / `continue`、`return`。
- `try / catch`（至多 1 个无过滤器 catch）、`finally`、`throw <expr>`、`throw;` 重抛。`new Exception(...)`/`new InvalidOperationException(...)` 等映射为 `new Error(...)`；`ex.Message`/`ex.StackTrace` 映射为 `.message`/`.stack`。
- 不支持：`using` 语句、`lock`、`yield`、`goto`、标签、`checked`/`unsafe`/`fixed`。

### 表达式

- 字面量（数字/字符串/字符/布尔/null/`default`）、`nameof`、字符串插值（含格式说明符，如 `{Count:N0}`；不支持对齐子句）。
- 成员访问、对象/集合初始化器、数组创建、匿名对象（表达式位置自动加括号）、`new List<T>()`（容量构造安全忽略容量）/ `new Dictionary<K,V>()`。
- 算术/比较/逻辑/位运算、复合赋值（含元素访问 `a[i] /= 2`、`a[i] ??= v`、字符串 `+=` 与单次求值）、`++`/`--`、三元、`??`、`??=`、`is` 模式（`null` / 常量 / 关系 / 类型 / 递归属性 / `not` / `and` / `or`）。
- `?.` 与 `?[]` 空条件链（如 `text?.Trim().ToUpper()`、`items?.Count`、`s?.ToUpper()`；`null` 返回 `null`，不会调用右侧）。
- `switch` 表达式：常量、关系（`>= 90`）、逻辑（`and`/`or`/`not`）、`_`、`var`、声明（`int n`）、递归属性（`{ Length: > 0 }`，`Length`/`Count` 自动映射）、位置模式（按索引近似）；无 `when` 子句。
- Nullable 值类型：`x.HasValue` / `x.Value` 按运行时 null 判定；`int?` 实际仍用 JS `number|null` 表示。
- `with` 表达式（record / 对象浅拷贝后覆盖属性，如 `p with { X = 1 }`）。
- 强转（数值转整数会截断 `Math.trunc`；其余引用转换透传）。
- Lambda（表达式体与块体，支持 `async` lambda；块体与匿名对象返回均正确加括号）。
- LINQ 子集：`Where`、`Select`、`OrderBy`、`OrderByDescending`、`Count`、`Any`、`All`、`First`、`FirstOrDefault`、`Last`、`LastOrDefault`、`Take`、`Skip`、`Sum`、`Min`、`Max`、`Average`、`ToList`、`ToArray`、`Distinct`（`Min`/`Max` 支持字符串比较，不依赖 `apply` 栈）。
- `await`（映射为 JS `await`；`async Task` / `Task<T>` 方法映射为 JS `async` 函数 / Promise；`Task.WhenAll(a, b)` 正确收集为数组）。
- 不支持：元组、`switch` 表达式中的 `when` 子句、`typeof`/`sizeof`、范围 `..`、`out var`/`TryParse` 模式、`ref` 表达式、`checked`、`throw` 表达式、`nameof` 之外的反射。

## 3. 支持的 BCL / 运行时子集

编译产物依赖 `runtime/awa2wx-runtime.js`，提供：

- **集合**：`List<T>`（`Add/AddRange/Remove/RemoveAt/Clear/Contains/IndexOf/ToArray/Find/FindIndex/Sort/Reverse/Count`、索引器）、`Dictionary<K,V>`（`Add/Remove/Clear/ContainsKey/Count/Keys/Values`、索引器；`foreach` 产出 `{ Key, Value }`）。
- **字符串**：`Length`、`ToLower/ToUpper`（含 Invariant）、`Trim`（含字符集）/`TrimStart/TrimEnd`、`Contains/StartsWith/EndsWith`（支持 `StringComparison` 忽略大小写）、`Replace`、`Split`（含字符数组/分隔选项）、`Substring`（越界抛 `RangeError`）、`IndexOf`（起始位置/忽略大小写）、`LastIndexOf`、`Insert`、`Remove`、`ToCharArray`、`Equals`、`CompareTo`、`PadLeft/PadRight`、`ToString`；静态 `string.IsNullOrEmpty/IsNullOrWhiteSpace/Join/Concat`。对 `null` 字符串调用实例方法会抛 `TypeError`（对齐 C# 空引用）。
- **LINQ**：上述方法提供者（`ToArray/ToList` 等返回 JS 数组或 `List`）。
- **数学**：`Math.Abs/Max/Min/Round/Floor/Ceiling/Pow/Sqrt/Clamp/Truncate/Sign/PI/E`；`Math.Round` 默认银行家舍入（`ToEven`），支持 `MidpointRounding.AwayFromZero`。
- **转换**：`int.Parse`、`double.Parse`、`decimal.Parse`、`bool.Parse`。
- **调试**：`Console.WriteLine/Write`。
- **异步 / 任务**：`async`/`await`、`Task.Delay(ms)`、`Task.FromResult(v)`、`Task.CompletedTask`、`Task.WhenAll(...)`。
- **微信小程序 API 桥（内置 `Wx`）**：`ShowToast(title)`、`ShowLoading(title)`、`HideLoading()`、`SetStorage(key,value)`、`GetStorage(key)`、`RemoveStorage(key)`、`SetClipboard(text)`、`GetClipboard()`、`VibrateShort()`、`ShowModal(title,content)`、`Request(url)` / `Request(url, method, body)`（返回原始响应字符串，全部返回 `Task` / `Task<T>`，可 `await`）。在微信小程序里调用真实 `wx.*`；在浏览器预览 / Node 测试中走 localStorage/内存/console/fetch 降级实现。
- **数值**：整数除法与整数复合除使用截断（`Math.trunc`）；其余为 JS IEEE-754 数字。
- 不支持：`DateTime`、`TimeSpan`、`Regex`、`StringBuilder`、`HttpClient`、文件 IO、强类型 JSON/请求头/鉴权封装、反射、`Guid`、`decimal` 精确十进制语义、`BigInteger` 等。

## 4. 语义差异与注意事项

- **数字**：所有数值在 JS 中都是 IEEE-754 double；`long` 超过 2^53 会丢精度，`decimal` 不保证金融级精确。需要精确十进制的场景应在 C#/服务端完成。
- **字符串**：C# `null` 映射为 JS `null`；`+` / 插值 / `ToString()` 统一经过 `__cs.str()`（`null → ""`，`bool → "True"/"False"`，对象优先调用自定义 `ToString()`）。
- **相等**：`==`/`!=` 编译为严格比较 `===`/`!==`（字符串值比较、数字/布尔、引用比较符合常规预期；不支持自定义 `operator ==`，record 仍是引用相等）。
- **异常**：`try/catch` 捕获 JS `Error` 对象；C# 异常类型层次/类型过滤不保留（单 catch），但 `Message` 与 `throw;` 语义正确。
- **属性/字段访问**：类内非静态成员自动加 `this.`；lambda 与局部函数均保留 `this`。
- **视图数据**：`toPlain()` 会把 `List`/数组转数组、`Dictionary` 转普通对象、类/record 按 `__view` 元数据读取 public 成员；只打断**祖先循环引用**（变为 `null`），多个属性共享同一对象引用会分别正常序列化。
- **生命周期与异步**：`createPage` 接入 `OnLoad(options)`（query 对象）、`OnShow`、`OnReady`、`OnHide`、`OnUnload`；异步方法在首个 `await` 前写入的状态会立即 flush 到页面，Promise 完成/失败后再次 `syncPage()` 并记录错误。
- **性能**：每次事件后全量读取 public 成员并比较顶层 JSON；大数据列表后续需路径级 diff / 增量更新。
- **平台 API**：通过内置 `Wx` 桥调用 `wx.showToast/showModal/setStorage/getStorage/setClipboardData/getClipboardData/vibrateShort/request` 等；完整微信能力与类型化封装仍在路线图中。

## 5. 错误处理

不支持的 C# 构造会抛出带位置的 `CompileException`，例如：

```text
awa2wx: error: Unsupported C# construct (TupleExpression) at line 12: Tuples are not supported yet.
awa2wx: error: Overloaded method 'Calculator.Add' is not supported yet ...
awa2wx: error: C# compile error: Input.cs(3,5): ... [CS...]
```

原则：**不支持的语法直接失败，不做静默降级或偷偷生成错误语义。**

## 6. 验证方式

- `tests/Awa2Wx.Tests/CSharpTranspilerTests.cs`：
  - 30+ 行 C# 逻辑编译为 JS 后在 Node 中执行断言
  - **同源一致性测试**：同一段 C# 分别通过 Roslyn 在 .NET 进程内执行与编译为 JS 在 Node 执行，结果 JSON 完全一致
  - 不支持语法的错误信息断言
- `samples/todo-mini/verify.js`：生成的页面 JS（`createPage` + `generated/csharp.js`）通过 Page stub 执行完整交互：输入、添加、切换完成、筛选、删除、清除已完成。
- `tools/devtools-verify/verify.mjs --scenario todo`：在真实微信开发者工具模拟器中验证 C# 编译页面（输入添加、切换、筛选）通过，0 异常。
- `tools/devtools-verify/verify.mjs --scenario awalens`：真实 AwaLens 页面的 C# 控制器（`OverviewPage.cs` + `LensModels.cs` + `SnapshotData.cs`）在开发者工具模拟器通过示例切换、搜索 174 行、主题切换，0 异常。
- 性能回归：175KB 的 `logic/SnapshotData.cs` 编译到 JS 约 1.4s（整个示例构建约 1.9s），见 `CSharpEmitter` 对大型对象/集合初始化器的语法快路径。

## 7. 与「完整 C# → JS」的距离

当前实现解决的是「**AwAUI 组件与页面逻辑无需改写成 JS**」：真实 C# 类/结构/集合/LINQ/字符串/数学逻辑直接编译为 JS，并支持 `async/await`、`Task`、基础 `Wx` 桥以及常见现代 C# 语法（`?.`、`switch` 表达式/模式、局部函数、方法组、record `with`、`override`）。尚未覆盖：
- 模板 `.awaui` 中 `@code` 块 / C# 表达式语义化（Issue #10）；
- 完整 BCL（`DateTime`、`Regex`、`JsonSerializer`、`StringBuilder` 等，Issue #9）；
- 泛型方法/泛型类实例化、重载、接口多态、反射、自定义 `operator`、`out var`/`TryParse`（Issue #11）；
- record 值相等/`ToString` 合成与 `with` 之外的不可变语义；
- 强类型 `Wx.Request`（headers/JSON/错误模型）、WebSocket/文件/设备 API；
- 增量/路径级 `setData` 与虚拟列表优化。

这些会按 `docs/roadmap.md` 逐步补齐；欢迎社区认领对应 Issue。
