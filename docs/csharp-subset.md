# C# → JS 编译子集（v0.10 用户 out 参数 + 元组/解构 + AwAUI State shim，实验性）

awa2wx 从 v0.3 起提供基于 **Roslyn** 的受限 C# → JavaScript 编译器；v0.4 用它把真实 AwaLens 示例 (`samples/awalens-mini`) 整体切换到 C# 驱动；v0.5 补齐现代 C# 常用语法（`?.`、`switch` 表达式与模式、局部函数、方法组、record `with`、异常类型语义、`override`）；v0.6 补齐常用 BCL（`DateTime`/`TimeSpan`/`StringBuilder`/`Regex`/`Convert`/`Stopwatch`）、`out var`/`TryParse`/`TryGetValue`、`[State]` 组件与模板表达式 lowering、组件 `TriggerEvent`/`createComponent` 运行时；v0.7 BCL M2 增加 `JsonSerializer`/`JsonDocument`/`JsonElement`、`Guid`、`HashSet`、`Enum` 辅助、`DateTime.ParseExact/TryParseExact` 与更完整的 LINQ；v0.8 BCL M3 增加 `DateTimeOffset`、`DateOnly`/`TimeOnly`、`SortedSet<T>`/`SortedDictionary<K,V>`、`TimeSpan.Parse/TryParse/ParseExact/TryParseExact`、`Encoding.UTF8` 与 Base64 转换；v0.9 补齐命名实参、集合表达式、范围/索引、异常子类与 `throw` 表达式、`StringComparer` 与比较器感知的集合/LINQ，以及 `Array`/`Enumerable`/浮点与 `char`/`string.Compare`/`Uri`/千分位 `TryParse`/`ToString("R")` 等 BCL 对齐；v0.10 增加用户自定义 `out` 参数（回调槽实现）、元组/值元组与解构（局部、赋值、`foreach`、`KeyValuePair`），以及最小 `AwAUI.UI.State<T>` / `Reactive.Batch` / `AwAUI.Platform.PreferencesStore` 兼容 shim。目标不是把整个 .NET 运行时搬进小程序，而是让**页面状态、事件方法、纯业务逻辑**直接用 C# 编写、编译为 JS 后在小程序 WebView / 浏览器预览 / 微信开发者工具中运行。

> 这是真正的源码级 C# → JS 转换：`samples/awalens-mini`（`OverviewPage.cs` + `LensModels.cs` + `SnapshotData.cs`）与 `samples/todo-mini`（`TodoPage.cs` + `TodoModels.cs`）**没有任何手写 JS behavior**。v0.10 新增 `samples/awalens-logic-mini`：直接编译**字节级未修改**的上游 `AwaLens.Core`（MIT，commit `0744bff`）11 个业务逻辑源码（CSV 解析/画像/洞察/过滤透视/时间序列/数学），并用从真实上游 .NET 项目运行生成的 `expected.json` 做逐字段 parity 校验（详见该示例 README 与 `logic/UPSTREAM.md`）。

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
- 继承：仅支持继承**同一批编译源码中定义**的类，以及 BCL 异常类型（`System.Exception` 及其派生，如 `sealed class CsvImportException : Exception`）；`base(...)` / `base.Method()`、`virtual`/`override`、`abstract` 方法与 `abstract` 属性可用（`abstract` 成员不生成实现，`override` 不再被误判为重载）。异常子类在 JS 中生成 `extends Error`，`base(message)` 传给 `super`，可作为 `throw new XxxException("...")` 抛出并读取 `.Message`；其他 BCL 基类仍不支持。
- C# 12 primary constructor（`class Foo(int x) { ... }`）可捕获参数为 `this.x`。
- 访问修饰符（`public/private/...`）只用于判断视图成员与导出方法；JS 层不做封装。
- 不支持：嵌套类型、接口实现、委托类型声明（可忽略）、事件、索引器、运算符重载、析构函数。

### 成员

- 字段（含初始化器；实例字段默认值会按类型初始化为 `0/false/null`）；`const`/`static` 字段。`static` 字段与静态自动属性在类声明后首次访问时惰性初始化（带 `__awa2wxInitStatic` 幂等守卫），源码文件顺序不会触发 JS 类 TDZ，也不要求跨类型静态初始化按声明顺序排列；`const` 在类声明后直接赋值。
- 自动属性（`get; set;` / `init`，支持初始化器）。
- 计算属性（`=> expr` 或 `get { ... }` / `set { ... }`）。
- 方法：实例/静态、表达式体、可选参数、默认参数值、`params` 参数（数组/列表实参自动展开）、`async`/`await`、`virtual`/`override`/`abstract`。非泛型**重载**按参数个数/可选参数范围分派：每个重载生成为 `Name$N`，同名的 `Name(...args)` 分派器根据 `args.length` 调用匹配实现（如 `LoadSample(string)` 与 `LoadSample(string, bool)`）；参数个数区间重叠（含默认参数/`params`）、跨继承重载或同参数个数的类型重载显式 `CompileException`。
- 局部函数（箭头函数赋值，保留 `this` 捕获，支持递归与 `async`）；方法组可作委托传入（如 `xs.Select(Transform)`、`xs.Select(obj.Method)`）。
- 构造函数：每个类型**至多一个**构造函数；支持 `: base(...)`，不支持 `: this(...)`。
- 不支持：参数个数重叠/仅按参数类型区分的重载、跨继承重载、泛型方法、`ref`/`in` 参数声明与调用、构造函数 `out` 参数、扩展方法（LINQ 内置与 `CollectionExtensions.GetValueOrDefault`/`MemoryExtensions` 除外）。用户自定义 `out` 参数方法可用（见下）。

### 语句

- 局部变量（显式类型或 `var`，数组/List 初始化器）、表达式语句。
- `if / else if / else`、`for`、`foreach`（迭代变量用 `let`）、`while`、`do ... while`、`switch`（仅常量 case；各 section 末尾自动补 `break`，不 fall-through）、`break` / `continue`、`return`。
- `try / catch`（任意数量 `catch`，按声明顺序匹配类型：BCL `Exception`/无类型 catch 兜底，其他 `catch (XxxException ex)` 通过 `__cs.isException(err, "XxxException")` 判定并支持源码异常类继承链，未命中则继续匹配或原样重抛；`finally`；不支持 `when` 异常过滤器）、`throw <expr>`、`throw;` 重抛。`new Exception(...)`/`new InvalidOperationException(...)` 等映射为带 `csType` 的 `__cs.error("TypeName", message)`；用户异常子类生成 `extends Error` 并保留构造函数名；`ex.Message`/`ex.StackTrace` 映射为 `.message`/`.stack`。BCL 异常层次为常用近似（`ArgumentNullException`/`ArgumentOutOfRangeException` 可被 `catch (ArgumentException)` 捕获）。
- `throw` 表达式（如 `x ?? throw new ArgumentException("missing")`、`cond ? a : throw new CsvImportException("zero")`）在表达式位置经 IIFE 抛出。
- 不支持：`using` 语句、`lock`、`yield`、`goto`、标签、`checked`/`unsafe`/`fixed`。

### 表达式

- 字面量（数字/字符串/字符/布尔/null/`default`）、`nameof`、字符串插值（含格式说明符，如 `{Count:N0}`、`{Amount:0.##}`、`{N:00}`；不支持对齐子句）。
- 成员访问、对象/集合初始化器、数组创建（含交错数组 `new T[n][]`，每格初始为 `null`/默认值，再逐行赋 `new T[m]`；矩形多维 `new T[m,n]` 仍显式报错）、目标类型 `new(...)`（支持 BCL `DateTime`/`DateTimeOffset`/`DateOnly`/`TimeOnly`/`TimeSpan`/`StringBuilder`/`Regex`/`Stopwatch` 与 `State<T>`）、匿名对象（表达式位置自动加括号）、`new List<T>()`（容量构造安全忽略容量）/`new List<T>(source) { item }`（拷贝源后追加集合初始化器）/ `new Dictionary<K,V>()`；`object.ReferenceEquals(a, b)` 映射为严格引用比较 `a === b`；`x as T` 为类型擦除透传（`null` 保持 `null`，不做运行时类型检查）。
- **命名实参**：方法/构造函数/对象创建/扩展与 LINQ 调用按参数名重排到声明顺序；支持混用位置与命名实参、跳过可选参数（按类型默认值补齐）、`params` 单个集合实参展开；`DateTime`/`Guid`/`StringBuilder` 等 BCL 构造与常用 BCL 调用同样支持。未知参数名/目标符号无法解析时编译期抛 `CompileException`。
- **集合表达式（C# 12）**：`[]`、`[a, b, c]`、`[..items, x]` 按语义模型目标类型生成数组 / `List<T>` / `HashSet<T>` / `SortedSet<T>`；`IReadOnlyList<T>`/`IReadOnlyCollection<T>`/`IEnumerable<T>` 等接口按数组、`IList<T>`/`ICollection<T>` 按 `List`、`ISet<T>`/`IReadOnlySet<T>` 按 `HashSet` 处理。可用于变量声明、赋值、返回、实参、对象初始化器、三元与强转上下文。字典/自定义类型/`Span<T>` 等不支持的 target 或无目标类型的 `[]` 抛 `CompileException`；C# 本身要求 `foreach` 中的集合表达式有目标类型（可强转或先赋给有类型的变量）。
- **范围与索引**：`a[^1]`、`a[1..3]`、`a[..^1]`、`a[..]`、`s[1..^1]` 支持数组、`string`、`List<T>`（数组切片返回新数组、字符串返回子串、`List<T>` 返回新 `List`）；支持读写与复合赋值（`a[^1] = v`、`a[^2] += 1`）；越界抛 `RangeError`。`Range`/`Index` 作为值或作用于其他类型编译期抛 `CompileException`。
- 算术/比较/逻辑/位运算、复合赋值（含元素访问 `a[i] /= 2`、`a[i] ??= v`、字符串 `+=` 与单次求值）、`++`/`--`（元素访问 `a[i]++`/`++a[i]` 走 `__cs.get`/`__cs.set` 读改写并只求值一次接收者与下标）、三元、`??`、`??=`、`is` 模式（`null` / 常量 / 关系 / 类型 / 递归属性 / `not` / `and` / `or`）。块语句中的 `is` 模式变量声明（`x is { } v`、`x is not { } v`、`x is int n && n > 0`、`x is { Length: > 0 } s` 等）会提升 `let v = default;` 并在模式匹配条件内写入（`not` 取反仍保留子模式已完成的绑定副作用，短路失败时不写）；表达式体成员/无法执行块级提升的位置显式报错，不生成未绑定变量。
- `?.` 与 `?[]` 空条件链（如 `text?.Trim().ToUpper()`、`items?.Count`、`s?.ToUpper()`；`null` 返回 `null`，不会调用右侧）。
- `switch` 表达式：常量、关系（`>= 90`）、逻辑（`and`/`or`/`not`）、`_`、`var`、声明（`int n`）、递归属性（`{ Length: > 0 }`，`Length`/`Count` 自动映射）、位置模式（按索引近似）；无 `when` 子句。
- Nullable 值类型：`x.HasValue` / `x.Value` 按运行时 null 判定；`int?` 实际仍用 JS `number|null` 表示。
- `with` 表达式（record / 对象浅拷贝后覆盖属性，如 `p with { X = 1 }`）。
- 强转（数值转整数会截断 `Math.trunc`；其余引用转换透传）。
- Lambda（表达式体与块体，支持 `async` lambda；块体与匿名对象返回均正确加括号）。
- LINQ 子集：`Where`、`Select`、`SelectMany`、`OrderBy`、`OrderByDescending`、`ThenBy`、`ThenByDescending`、`GroupBy`、`ToDictionary`、`Count`、`Any`、`All`、`First`、`FirstOrDefault`、`Last`、`LastOrDefault`、`Single`、`SingleOrDefault`、`Take`、`Skip`、`TakeWhile`、`SkipWhile`、`ElementAt`、`ElementAtOrDefault`、`Contains`、`Reverse`、`Concat`、`DefaultIfEmpty`、`Sum`、`Min`、`Max`、`Average`、`ToList`、`ToArray`、`Distinct`、`Cast`；`FirstOrDefault`/`LastOrDefault`/`SingleOrDefault` 支持谓词与默认值重载。`Min`/`Max` 支持字符串比较，不依赖 `apply` 栈。`GroupBy` 返回分组对象数组，分组形如 `{ Key, Values }`（`Values` 为 `List`），支持 `.Key`、`.Count()`、`.Select(...)`、`foreach`/LINQ 枚举与 `ToArray()`。`OrderBy`/`OrderByDescending`/`ThenBy`/`ThenByDescending`/`Distinct`/`Contains`/`ToDictionary`/`GroupBy` 支持 `StringComparer` 重载；其他自定义比较器委托/类型编译期报 `CompileException`。`ThenBy` 依赖前一个 `OrderBy` 结果携带的排序条件（数组上隐藏属性），保持 LINQ 稳定排序语义。
- `await`（映射为 JS `await`；`async Task` / `Task<T>` 方法映射为 JS `async` 函数 / Promise；`Task.WhenAll(a, b)` 正确收集为数组）。
- `out` 实参与用户自定义 `out` 参数：支持 BCL 内置 (`int/long/short/byte/sbyte/uint/ulong/double/float/decimal.TryParse`、`bool.TryParse`、`DateTime/DateTimeOffset/DateOnly/TimeOnly/TimeSpan.TryParse(Exact)`、`Guid.TryParse`、`Enum.TryParse<TEnum>`、`JsonElement.TryGetProperty`、`Dictionary/SortedDictionary.TryGetValue`) 以及**源码中声明的方法/局部函数**的 `out` 参数（支持任意多个 `out`、可选参数与命名实参）。实参可为已声明变量/字段（`out existing`）、`out var x`、`out int x` 或 `out _`；`out var`/`out int` 会提升为所在语句块顶部的 `let x = default;`，因此可在 `if` 条件、`&&`/`||`、赋值表达式、普通表达式与循环条件中使用。编译为 JS 时，每个 `out` 参数变成一个回调槽参数（`$out_<name>`），方法开头声明 `let <name> = default;`，方法内对 `out` 变量的赋值/写入（含再次转传给 BCL 或源码 `out` 调用）同时调用回调更新调用方；`out _` 传空操作回调。`TryParse` 的 `NumberStyles`、`CultureInfo`、`DateTimeStyles` 参数会被语义校验；数值 `TryParse` 会尊重 `NumberStyles.AllowThousands`（如 `"1,234.5"` → `1234.5`，未设置时默认严格拒绝千分位），`CultureInfo` 与日期/时间样式仍按 invariant/常见格式解析。带 `out` 参数的方法不进入组件 `__methods`/事件元数据。不支持 `ref`/`in` 参数或实参（含构造函数 `out` 参数）、表达式 Lambda 或表达式体成员中的 `out var`/解构声明（均抛带位置的 `CompileException`）；`params` 与用户 `out` 组合也显式报错。
- **元组 / ValueTuple 与解构**：支持元组字面量 `(a, b)`、命名元素 `(x: 1, y: 2)`，元组类型用于局部、字段/属性、参数与返回值（如 `(string Bg, string Fg)[]`、`List<(int Rank, string Name)>`、`Dictionary<K, (int, string)>`）与集合表达式/数组/列表；元素访问 `.Item1..Item7` 与命名元素（`t.Name`）按语义模型映射到数组下标；`==`/`!=` 按元素递归比较（`__cs.tupleEq`）；`default((int, string))` 生成默认元素元组；`ValueTuple.Create(a, b, ...)`（1..7 个元素）映射为元组构造。运行时元组是 JS 数组 + 非枚举的 `ItemN`/命名别名（`__cs.tuple`），`toPlain`/JSON 保持数组形状。解构支持局部声明 `var (a, b) = expr;`、带类型 `(int x, int y) = expr;`、解构赋值 `(a, b) = (b, a);`（RHS 只求值一次）、丢弃 `_`、嵌套解构（`var (a, (b, c))`）、`foreach (var (k, v) in dict)`（`KeyValuePair` 取 `.Key/.Value`）与元组集合 `foreach`，以及 `var (k, v) = kvp`。限制：元组元素超过 7 个、自定义 `Deconstruct` 方法、解构到索引器、元组复制按值语义（JS 数组为引用）、`JsonSerializer.Deserialize<T>` 元组目标均显式 `CompileException`；解构声明只能在块体语句列表/块 Lambda 中使用（表达式体成员/表达式 Lambda 报错）。
- 不支持：`switch` 表达式中的 `when` 子句、`typeof`/`sizeof`、`Range`/`Index` 值（仅元素访问内可用）、`ref` 表达式、`checked`、`nameof` 之外的反射；元组/解构的上述已注明限制。

## 3. 支持的 BCL / 运行时子集

编译产物依赖 `runtime/awa2wx-runtime.js`，提供：

- **集合**：`List<T>`（`Add/AddRange/Remove/RemoveAt/RemoveAll/Insert/GetRange/AsReadOnly/Clear/Contains/IndexOf/ToArray/Find/FindIndex/Sort/Reverse/Count`、索引器；`AsReadOnly()` 返回引用同一底层数组的只读视图，反映后续 List 变更；`Sort` 支持默认比较、比较器委托 `Comparison<T>` 与 `StringComparer` 对象）。`Dictionary<K,V>`（`new Dictionary<K,V>([capacity,][comparer])` / `(dict, comparer)` / 集合初始化器、`Add/Remove/Clear/ContainsKey/Count/Keys/Values/GetValueOrDefault`、索引器；`foreach` 产出 `{ Key, Value }`；键按值比较：primitive/字符串以及 `DateTime`/`DateTimeOffset`/`DateOnly`/`TimeOnly`/`TimeSpan` 按值相等，其它对象按引用）。`HashSet<T>`（`new HashSet<T>([capacity|IEnumerable<T>,][StringComparer])`/集合初始化器、`Add/Remove/Contains/Clear/Count/UnionWith/IntersectWith/ExceptWith/SymmetricExceptWith/IsSubsetOf/IsSupersetOf/Overlaps/SetEquals/ToArray/ToList`、`foreach`、LINQ 源；`toPlain` 序列化为数组；同样支持日期时间值类型去重）。**SortedSet<T>**：按自然顺序（数字数值、字符串 ordinal、DateTime/DateTimeOffset/DateOnly/TimeOnly/TimeSpan 按时间、bool `false<true`）或 `StringComparer` 去重排序，支持 `Add/Remove/Contains/Clear/Count/Min/Max/GetViewBetween/RemoveWhere/UnionWith/IntersectWith/ExceptWith/SymmetricExceptWith/IsSubsetOf/IsSupersetOf/IsProperSubsetOf/IsProperSupersetOf/Overlaps/SetEquals/ToArray/ToList`、集合/枚举构造与可选 `StringComparer`、`foreach`、LINQ、`toPlain`/JSON 数组；**SortedDictionary<K,V>**：按键排序的 `Add/Remove/Clear/ContainsKey/ContainsValue/Count/Keys/Values/GetValueOrDefault/TryGetValue(out)`、索引器读写（`GetItem/SetItem`）、字典/序列构造与可选 `StringComparer`、集合初始化 `{ { k, v } }` 或 `{ [k] = v }`、`foreach` 按键序产出 `{ Key, Value }`、LINQ、`toPlain`/JSON 对象（按排序键插入；整数样式字符串键受 JS 对象枚举规则影响会按数值序）。`StringComparer.Ordinal`/`OrdinalIgnoreCase`/`InvariantCulture`/`InvariantCultureIgnoreCase`/`CurrentCulture`/`CurrentCultureIgnoreCase` 作为比较器对象；忽略大小写键查找/删除按大小写不敏感匹配，但 `Keys`/`foreach`/`toPlain` 保留首次插入的键大小写（`InvariantCulture*`/`CurrentCulture*` 以 ordinal/忽略大小写近似）。集合构造仅支持 `StringComparer`，传其他 `IComparer<T>`/`Comparer<T>.Default` 编译期报错。
- **Array / Enumerable 静态**：`Array.Empty<T>()`、`Array.Sort(array[, comparer])`、`Array.Sort(array, index, length[, comparer])`、`Array.Sort(keys, items[, comparer])`、`Array.Sort(keys, items, index, length[, comparer])`、`Array.IndexOf(array, value[, start[, count]])`、`Array.Exists`、`Array.Find`、`Array.FindIndex`；`Enumerable.Range(start, count)`、`Enumerable.Repeat(element, count)`、`Enumerable.Empty<T>()`。
- **数值 / 字符 / 字符串 / Uri 辅助**：`double`/`float` 静态 `IsNaN`/`IsInfinity`/`IsPositiveInfinity`/`IsNegativeInfinity`/`IsFinite`/`IsNegative`/`IsPositive` 与常量 `NaN`/`PositiveInfinity`/`NegativeInfinity`；`char.IsAsciiDigit/IsAsciiLetter/IsAsciiLetterOrDigit/IsAsciiHexDigit/IsDigit/IsLetter/IsLetterOrDigit/IsWhiteSpace/IsUpper/IsLower/IsControl/IsPunctuation/IsSymbol/IsNumber/IsSeparator/ToLowerInvariant/ToUpperInvariant/ToLower/ToUpper`（含 `char.IsX(string, index)` 重载）；`string.Compare(a, b[, StringComparison|bool ignoreCase])`、`string.CompareOrdinal`、`string.Equals(a, b[, StringComparison])`；`Uri.EscapeDataString`/`Uri.UnescapeDataString`；`double/float.ToString("R")` 输出 JS 最短可往返表示（指数大写 `E`）。
- **字符串**：`Length`、`ToLower/ToUpper`（含 Invariant）、`Trim`（含字符集/多字符参数）/`TrimStart/TrimEnd`（无参去空白、带 `char`/`char[]` 参数按字符集合裁剪）、`Contains/StartsWith/EndsWith`（支持 `StringComparison` 忽略大小写）、`Replace`、`Split`（含字符数组/分隔选项）、`Substring`（越界抛 `RangeError`）、`IndexOf`（起始位置/忽略大小写）、`LastIndexOf`、`Insert`、`Remove`、`ToCharArray`、`Equals`、`CompareTo`、`PadLeft/PadRight`、`ToString`；静态 `string.IsNullOrEmpty/IsNullOrWhiteSpace/Join/Concat`。对 `null` 字符串调用实例方法会抛 `TypeError`（对齐 C# 空引用）。
- **LINQ**：上述方法提供者（`ToArray/ToList` 等返回 JS 数组或 `List`）。
- **数学**：`Math.Abs/Max/Min/Round/Floor/Ceiling/Pow/Sqrt/Clamp/Truncate/Sign/PI/E`；`Math.Round` 默认银行家舍入（`ToEven`），支持 `MidpointRounding.AwayFromZero`（1 参 / `(x, mode)` / `(x, digits)` / `(x, digits, mode)` 重载正确区分位数与舍入模式；中点判定保留约 `1e-9` 容差近似，`1.255` 这类二进制略低于中点的值与 .NET 精确二进制舍入可能差 1 ulp）。
- **转换**：`int/long/short/byte/double/float/decimal/bool.Parse`、`Convert.ToInt32/ToInt64/ToInt16/ToByte/ToDouble/ToSingle/ToDecimal/ToBoolean/ToString/ToChar/ToDateTime/ToBase64String/FromBase64String`（含 `ToString(value, toBase)` 2/8/10/16 进制；`Convert.ToInt32` 对浮点按银行家舍入，数字字符串必须是整数格式）。**Encoding**：`Encoding.UTF8.GetBytes(string)`/`GetString(byte[])`/`GetByteCount(string)`（纯 JS UTF-8 编解码，不依赖 `TextEncoder`/`TextDecoder`；无效字节替换为 U+FFFD，保留 BOM 字符）；`Convert.ToBase64String(byte[])`/`FromBase64String(string)` 使用纯 JS 标准 Base64（解码忽略空白并校验填充）。
- **Decimal/数值**：`decimal` 仍用 JS number 表示。自定义数值格式支持 `0.##` 可选小数位（不强行补零）、`00` 整数补零与 `#,##0.00` 千分位。
- **DateTime / TimeSpan**：`new DateTime(y,m,d[,h,min,s[,ms]])`、`new DateTime(ticks)`；静态 `Now/UtcNow/Today/MinValue/MaxValue/Parse/ParseExact/TryParse/TryParseExact/IsLeapYear/DaysInMonth/Compare/SpecifyKind`；实例属性 `Year/Month/Day/Hour/Minute/Second/Millisecond/DayOfWeek/DayOfYear/Date/TimeOfDay/Ticks/Kind`；方法 `AddDays/AddHours/AddMinutes/AddSeconds/AddMilliseconds/AddTicks/AddMonths/AddYears/Add/Subtract/ToUniversalTime/ToLocalTime/ToString(fmt)`（支持常用自定义格式如 `yyyy-MM-dd HH:mm:ss`、`yyyyMMdd`、`MMMM/MMM/dddd/ddd`、`HH:mm`、`o`、`s`、`g`、`G` 等与常见标准格式符）以及 `ToShortDateString` 等；比较运算符 `< <= > >= == !=`、`DateTime - DateTime` → `TimeSpan`、`DateTime ± TimeSpan`、`DateTime.Add(TimeSpan)`。`ParseExact`/`TryParseExact` 支持单个格式字符串或格式字符串数组（`yyyy-MM-dd`、`yyyy-MM-dd HH:mm:ss`、`yyyyMMdd`、`HH:mm`、`yyyy-MM-ddTHH:mm:ss`、`o`/`s` 等常用格式）。`TimeSpan`：`new TimeSpan(ticks)`/`(h,m,s)`/`(d,h,m,s)`/`(d,h,m,s,ms)`、`FromDays/FromHours/FromMinutes/FromSeconds/FromMilliseconds/FromTicks`、`Zero/MinValue/MaxValue`、`TotalDays/TotalHours/TotalMinutes/TotalSeconds/TotalMilliseconds`、`Days/Hours/Minutes/Seconds/Milliseconds/Ticks`、`Add/Subtract/Negate/Duration`、`ToString()` 与比较/加减运算符；常量 `TimeSpan.TicksPerMillisecond/Minute/...` 保持字面量。`TimeSpan.Parse/TryParse` 支持 `[-][d.]hh:mm[:ss[.fffffff]]`（如 `1.02:03:04.5`、`-00:30:00`、`12:34:56`）；`ParseExact/TryParseExact` 支持标准 `c`/`g`/`G` 与自定义格式（`hh\:mm\:ss`、`d\.hh\:mm\:ss`、`\.f`/`f`/`F` 等，支持格式数组）；`DateTime` 的 `Parse` 支持 ISO-8601、`yyyy-MM-dd`、`yyyy-MM-dd HH:mm[:ss[.fff]]`、`MM/dd/yyyy HH:mm:ss`、`yyyyMMdd` 与 RFC 1123；`DateTime.Now`/`Today` 取运行环境本地时区墙钟（与 .NET 一致），`UtcNow` 取 UTC，解析忽略输入偏移量（按墙钟处理）；`SpecifyKind`/`ToUniversalTime`/`ToLocalTime` 为无操作并返回原值。
- **DateTimeOffset / DateOnly / TimeOnly**：`DateTimeOffset` 内部保存 UTC 时刻（秒 + 100ns tick）+ 偏移分钟；`new DateTimeOffset(DateTime[, TimeSpan])`、`new DateTimeOffset(y,m,d,h,min,s[,ms], TimeSpan offset)`、`new DateTimeOffset(ticks, offset)`；`Now/UtcNow/MinValue/MaxValue`、`Parse/TryParse/ParseExact/TryParseExact`（ISO 8601 偏移 `Z`/`+hh:mm`；格式 `zzz`/`z`/`K`，`o`/`O` 输出 `yyyy-MM-ddTHH:mm:ss.fffffffzzz`；缺失偏移按本地时区）、`Compare/Equals`；属性 `Year/Month/Day/Hour/Minute/Second/Millisecond/DayOfWeek/DayOfYear/Date/TimeOfDay/Ticks/UtcTicks/Offset/DateTime/UtcDateTime/LocalDateTime`；方法 `AddDays/AddHours/AddMinutes/AddSeconds/AddMilliseconds/AddTicks/AddMonths/AddYears/Add/Subtract/ToOffset/ToUniversalTime/ToLocalTime/ToUnixTimeSeconds/ToUnixTimeMilliseconds/ToString(fmt)/Equals/CompareTo`；运算符 `== != < <= > >=` 按同一 UTC 时刻比较、`DateTimeOffset - DateTimeOffset` → `TimeSpan`、`DateTimeOffset ± TimeSpan` → `DateTimeOffset`；`Date` 属性仍为 `DateTime`。`DateOnly`：`new DateOnly(y,m,d)`、`FromDateTime/FromDayNumber/Today/MinValue/MaxValue`、`Parse/TryParse/ParseExact/TryParseExact`（`yyyy-MM-dd` 等）、属性 `Year/Month/Day/DayOfWeek/DayOfYear/DayNumber`、方法 `AddDays/AddMonths/AddYears/ToDateTime(TimeOnly[, DateTimeKind])/ToString/Equals/CompareTo`、比较运算符；`TimeOnly`：`new TimeOnly(h,m[,s[,ms]])`、`FromDateTime/FromTimeSpan/MinValue/MaxValue`、`Parse/TryParse`（`HH:mm[:ss[.fffffff]]`）、属性 `Hour/Minute/Second/Millisecond/Ticks`、方法 `Add(TimeSpan)/AddHours/AddMinutes/ToTimeSpan/ToString/Equals/CompareTo`（运算按 24 小时回绕）、比较运算符。`ToPlain`/JSON：`DateTimeOffset` 为带偏移 ISO `yyyy-MM-ddTHH:mm:ss[.fffffff]+HH:mm`（小数尾零省略，零偏移输出 `+00:00`），`DateOnly` 为 `yyyy-MM-dd`，`TimeOnly` 为 `HH:mm:ss[.fffffff]`（小数尾零省略）。
- **StringBuilder**：`new StringBuilder([capacity|string])`、`Append/AppendLine/AppendFormat/Insert/Remove/Replace/Clear/ToString([start,length])`、`Length`（可读写）、`Capacity`、索引器 `sb[i]`（读写）。
- **Regex**：`new Regex(pattern[, RegexOptions])`（`IgnoreCase`/`Multiline`/`Singleline`/`IgnorePatternWhitespace` 生效，其余忽略），实例与静态 `IsMatch/Match/Matches/Replace/Split`、静态 `Escape/Unescape`。`Match`/`Group` 提供 `Success/Value/Index/Length/Groups`（`Groups[n]` 与 `Groups["name"]`）；`MatchCollection`/`Matches` 可 `foreach`、索引、`.Count` 及 LINQ。.NET 专有构造仅做 best-effort 翻译（`\A/\z/\Z`、`(?<name>...)` 命名组、`(?P<name>...)`）；不支持平衡组、条件匹配、内联选项与超时。
- **Stopwatch**：`Stopwatch.StartNew()`、`Start/Stop/Reset/Restart`、`ElapsedMilliseconds/Elapsed/ElapsedTicks/IsRunning`（`Elapsed` 返回 `TimeSpan`）。
- **JSON（`System.Text.Json`）**：
  - `JsonSerializer.Serialize(value)` / `Serialize(value, options)` → `JSON.stringify`（经 `toPlain` 同源投影：class/record 按 `__view`、`List`/`HashSet`/`SortedSet`/数组为数组、`Dictionary`/`SortedDictionary` 为对象、`DateTime` 为无偏移 ISO、`DateTimeOffset` 为带偏移 ISO、`DateOnly` 为 `yyyy-MM-dd`、`TimeOnly` 为 `HH:mm:ss[.fffffff]`）；`JsonSerializerOptions { WriteIndented = true }` 输出 2 空格缩进；`PropertyNamingPolicy = JsonNamingPolicy.CamelCase` 支持 camelCase 键；`PropertyNameCaseInsensitive` 接受但不改变宽松匹配策略；其他 options 属性抛带属性名与行号的 `CompileException`。
  - `JsonSerializer.Deserialize<T>(json[, options])`：支持 primitive（`string/int/long/double/float/decimal/bool`）、`List<T>`、`Dictionary<string,T>`、`SortedDictionary<string,T>`、`T[]`、`HashSet<T>`、`SortedSet<T>`、`Guid`、`DateTime`、`DateTimeOffset`、`DateOnly`、`TimeOnly`、源码 `class`/`record`（按 public 可写/`init` 属性与 public 字段递归填充，缺失/多余属性忽略，嵌套源码类型递归）与 `JsonElement`；JSON `null` 返回 null 或值类型默认值（`0/false/Guid.Empty/DateTime.MinValue/DateTimeOffset.MinValue/DateOnly.MinValue/TimeOnly.MinValue`）。源码类型通过编译期生成的 `Type.__json` 描述符转换；不支持的 `Deserialize<T>` 目标类型（如 `StringBuilder`/`Regex`/非 `string` 键 `Dictionary`/`SortedDictionary`）或 `Deserialize(string, Type)` 抛带类型名与行号的 `CompileException`。
  - `JsonDocument.Parse(string)`（忽略可选 `JsonDocumentOptions`）→ `JsonDocument`：`RootElement`、`Dispose()`；`JsonElement`：`ValueKind`（与 `JsonValueKind` 数值常量对齐：`Undefined=0, Object=1, Array=2, String=3, Number=4, True=5, False=6, Null=7`）、`GetProperty`、`TryGetProperty`（`out`）、`GetString/GetInt32/GetInt64/GetDouble/GetSingle/GetDecimal/GetBoolean`、`GetRawText`、`GetArrayLength`、`EnumerateArray()`（返回 `List<JsonElement>`）、`EnumerateObject()`（返回 `List<JsonProperty>`，元素为 `{ Name, Value }`）、`ToString()`。
- **Guid**：以 canonical 小写字符串（`xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx`）表示；`Guid.NewGuid()`、`Guid.Empty`、`Guid.Parse`、`Guid.TryParse`（`out`）、`ToString()`/`ToString("N"|"D"|"B"|"P")`、`Equals`、`CompareTo`；解析接受 32 位十六进制、带/不带连字符、花括号 `{...}`、圆括号 `(...)` 形式；`==`/`!=` 按字符串值比较；`toPlain`/JSON 序列化为字符串。
- **Enum 辅助**：`Enum.Parse<TEnum>(string[, bool ignoreCase])`（支持名称、数值字符串与逗号分隔标志名按位或）、`Enum.TryParse<TEnum>(string[, bool ignoreCase], out TEnum)`、`Enum.GetNames<TEnum>()`、`Enum.GetValues<TEnum>()`（按数值升序）、`Enum.IsDefined<TEnum>(value)`、`Enum.GetName<TEnum>(value)`，以及非泛型 `Enum.Parse(typeof(TEnum), ...)`、`Enum.IsDefined(typeof(TEnum), value)`、`Enum.GetName(typeof(TEnum), value)`、`Enum.GetNames(typeof(TEnum))`、`Enum.GetValues(typeof(TEnum))`；枚举实例 `.ToString()`、字符串插值与字符串拼接输出成员名（未定义数值回退为数字字符串）。仅支持编译源码中声明的 enum；其他 `Enum` 成员与未知枚举类型抛 `CompileException`。
- **调试**：`Console.WriteLine/Write`。
- **异步 / 任务**：`async`/`await`、`Task.Delay(ms)`、`Task.FromResult(v)`、`Task.CompletedTask`、`Task.WhenAll(...)`。
- **微信小程序 API 桥（内置 `Wx`）**：`ShowToast(title)`、`ShowLoading(title)`、`HideLoading()`、`SetStorage(key,value)`、`GetStorage(key)`、`RemoveStorage(key)`、`SetClipboard(text)`、`GetClipboard()`、`VibrateShort()`、`ShowModal(title,content)`、`Request(url)` / `Request(url, method, body)`（返回原始响应字符串，全部返回 `Task` / `Task<T>`，可 `await`）。在微信小程序里调用真实 `wx.*`；在浏览器预览 / Node 测试中走 localStorage/内存/console/fetch 降级实现。
- **异常与参数校验**：`throw <expr>`、`throw;`、`try/catch/finally`；`ArgumentNullException.ThrowIfNull(value)` / `(value, paramName)` 映射为 `__cs.throwIfNull`（null 抛含 `ArgumentNullException` 与参数名的 `Error`）。
- **AwAUI 兼容 shim（v0.14）**：`AwAUI.UI.State<T>` 在 prelude 中为语义桩（`State()` / `State(T)`、`T Value { get; set; }`、`Peek()`、`Set(T)`、`Update(Func<T,T>)`），对象创建编译为 `new __cs.State(initial)`（含目标类型 `new(initial)` 与 `new State<int>(0)`）。运行时（v0.14）采用隐藏存储 + 访问器：`Value`/`Set`/`Update` 在值实际变化时通知订阅者（相等值/`NaN` 抑制，`Peek` 不通知），`toPlain` 序列化为当前 `Value`；页面/组件视图同步读取 State 时登记 host 依赖，跨 host 变更在事件/批处理结束后自动刷新（host 级粗粒度，非精确属性 diff）。`AwAUI.UI.Reactive.Batch(Action)` / `Batch<T>(Func<T>)` 编译为 `__cs.batch(fn)`，同步执行并支持嵌套批处理合并通知。`AwAUI.Platform.PreferencesStore` 为 prelude 语义桩，实例创建/成员调用映射到运行时 `__cs.prefs` 同步内存缓存（微信端尝试 `wx.getStorageSync/setStorageSync`，浏览器预览回退 `localStorage`，Node 仅内存；支持 `GetString/SetString` 及别名 `Get/Set`、`GetInt/SetInt`、`GetLong/SetLong`、`GetDouble/SetDouble`、`GetBool/SetBool`、`ContainsKey/Remove/Clear/Flush`）；不提供 `Changed` 事件/跨端文件持久化。v0.14 还提供 `AwAUI.Color`（`FromRgb/FromRgba/Parse/Black/White/Transparent` → CSS 字符串）与 `AwAUI.Charts` 模型桩（`PieSlice`/`ChartSeries`/`ChartPoint`/`ChartPadding`，映射为运行时 `__cs.charts.*` 对象）供 AwAUI 图表页面编译。
- **能力桥接（v0.9）**：`Wx.NotifyForeground(title, content)`（前台提示 + 震动）、`Wx.RequestSubscribeMessage(templateId)`（订阅消息授权，需真实模板 ID）、`Wx.ExportCardPng(title, subtitle, body, fileName, saveToAlbum)`（Canvas 2D 纸面卡片 → 相册/下载/`data:` URL）、`Wx.ChooseTextFile(extensionsCsv)`（聊天文件读取文本存档）；`Awa2Wx.Capabilities.Supports("id")` 编译期折叠并可裁剪 `if`/三元不可达分支；`Awa2Wx.Platform.SetFloatingPet/SetTray/NotifyBackground` 在小程序目标下编译期拒绝并给出替代建议。`awa2wx.json` 的 `target`/`capabilities` 与生成的 `capabilities.json` 详见 [capabilities.md](capabilities.md)。
- **数值**：整数除法与整数复合除使用截断（`Math.trunc`）；其余为 JS IEEE-754 数字。
- 不支持：`HttpClient`、文件 IO、强类型请求头/鉴权封装、反射、精确十进制语义、`BigInteger`、完整 `Regex` 语法、`DateTime` 时区/日历/`ToBinary`/`ToFileTime` 等冷门成员、`JsonSerializer` 自定义 converter/源生成/`Serialize(value, Type)`/`Deserialize(string, Type)`/`JsonDocumentOptions`/`JsonElement.GetDateTime`/`Clone`/元组目标、`JsonSerializerOptions` 的 `DefaultIgnoreCondition`/`Converters`/`MaxDepth` 等其他选项、`DateTimeOffset` 的 `FromUnixTimeSeconds`/`ToFileTime` 等冷门成员、`TimeOnly.ParseExact`/`DateOnly` 日历构造、`SortedSet`/`SortedDictionary`/集合构造的其他自定义 `IComparer<T>`（仅支持 `StringComparer`）、LINQ 自定义比较器委托/`IComparer<T>`、`SortedDictionary` 非 `string` 键的 JSON 反序列化、自定义 `Deconstruct` 方法、8 个及以上元素的元组、用户自定义 `ref`/`in` 参数与构造函数 `out` 参数（访问未实现的 BCL 成员会抛带成员名与行号的 `CompileException`）。

## 4. 语义差异与注意事项

- **数字**：所有数值在 JS 中都是 IEEE-754 double；`long` 超过 2^53 会丢精度，`decimal` 不保证金融级精确。需要精确十进制的场景应在 C#/服务端完成。
- **日期时间**：`DateTime` 内部按「Unix 秒 + 秒内 100ns tick」保存，毫秒精度准确；`Ticks` 属性在现代日期上以 JS number 表示会有精度损失（远小于 1ms 的亚毫秒运算可能近似）——`Ticks` 会把秒内 tick 向下取整到 128-tick 网格（约 12.8μs，仍在同一秒内），避免 IEEE 舍入把 `23:59:59.9999999` 上溢成次日 `00:00` 而破坏按 tick 范围查询的端点（如 `AddDays(1).AddTicks(-1)`）。`DateTime.Now`/`Today` 使用运行环境本地时区墙钟，`UtcNow` 为 UTC；日期值按无时区墙钟做加减/比较，无本地时区/夏令时换算；解析 ISO 字符串时忽略偏移量。`toPlain` 将 `DateTime` 序列化为 ISO 字符串（`yyyy-MM-ddTHH:mm:ss.fffffff`），`TimeSpan`/`StringBuilder`/`Regex` 序列化为 `ToString()` 结果，`Stopwatch` 序列化为 `{ ElapsedMilliseconds, IsRunning }`。
- **时间跨度**：`TimeSpan` 以 100ns tick 的 JS number 保存，约 ±28 年范围内整数精确；`TimeSpan.ToString()` 采用默认 `c` 格式（`[-][d.]hh:mm:ss[.fffffff]`）；`TimeSpan.Parse` 支持 `[-][d.]hh:mm[:ss[.fffffff]]`，`ParseExact` 支持 `c` 与常见自定义格式（`hh\:mm\:ss` 等）。
- **DateTimeOffset / DateOnly / TimeOnly**：`DateTimeOffset` 按「UTC 时刻 + 偏移分钟」保存，`==`/`CompareTo` 只比较 UTC 时刻（同一时刻不同偏移相等），`Ticks` 为本地墙钟 tick（大数精度同 `DateTime`），`UtcDateTime` 为 UTC 墙钟 `DateTime`（Kind=Utc），`DateTime` 为本地偏移墙钟 `DateTime`（Kind=Unspecified）；`Now`/`LocalDateTime`/`ToLocalTime` 使用设备本地时区偏移；`Parse` 缺失偏移时按本地时区解释；`DateOnly`/`TimeOnly` 为纯值对象，`TimeOnly` 加减按 24 小时回绕；`DateOnly.ToString()`/`TimeOnly.ToString()` 默认输出 `yyyy-MM-dd`/`HH:mm`（与 .NET 当前区域文化默认格式可能不同，建议显式格式）；`TimeSpan`/`DateOnly`/`TimeOnly` 的 `Parse` 会修剪首尾空白。
- **有序集合 / 比较器**：`SortedSet<T>`/`SortedDictionary<K,V>` 默认使用运行时自然比较器，传 `StringComparer` 时按 `StringComparer` 排序/去重；`StringComparer.OrdinalIgnoreCase` 等忽略大小写比较器在 `Dictionary`/`HashSet`/`Sorted*` 中查找/删除不区分大小写但保留首次插入键/元素的原始大小写；`InvariantCulture*`/`CurrentCulture*` 不实现完整区域性排序规则，按 ordinal/忽略大小写近似；`SortedSet` 去重按比较器相等；`SortedDictionary.Keys/Values` 返回排序后的 `List`；`SortedDictionary` `foreach` 按键序产出 `{ Key, Value }`；其 `toPlain`/JSON 对象按键序插入，但 JS 对象会将整数样式字符串键按数值升序枚举（与插入顺序无关）；`Dictionary` 保持插入顺序。
- **范围/索引语义**：`a[i]`/`a[i] = v` 与 `a[^1]` 越界抛 `RangeError`（对应 `IndexOutOfRangeException`/`ArgumentOutOfRangeException` 语义）；range `a[1..3]` 为左闭右开，`a[..^1]` 等省略端点按首尾补齐，越界/start > end 抛 `RangeError`；数组→新数组、字符串→子串、`List<T>`→新 `List<T>`（原集合不变）。
- **BCL 成员校验**：`DateTime/DateTimeOffset/DateOnly/TimeOnly/TimeSpan/StringBuilder/Regex/Match/Group/Stopwatch/Convert/Guid/JsonElement/JsonDocument/JsonSerializerOptions/JsonSerializer/Enum/Encoding/SortedSet<T>/SortedDictionary<TKey,TValue>` 的受支持成员为白名单，访问其他成员在编译期报 `CompileException`（不会静默生成缺失的 JS 方法）。
- **字符串**：C# `null` 映射为 JS `null`；`+` / 插值 / `ToString()` 统一经过 `__cs.str()`（`null → ""`，`bool → "True"/"False"`，对象优先调用自定义 `ToString()`）。
- **相等**：`==`/`!=` 编译为严格比较 `===`/`!==`（字符串值比较、数字/布尔、引用比较符合常规预期；不支持自定义 `operator ==`，record 仍是引用相等）。
- **异常**：`try/catch` 支持多个按类型匹配的 `catch` 子句与 JS `Error` 对象；用户异常子类继承 `Error` 并可 `: base(message)`，BCL 异常构造带 `csType` 标记，`__cs.isException` 按源码构造函数链与常见 BCL 层次近似判定，未匹配到任何 catch 时原样重抛；不支持 `when` 过滤器与完整 .NET 异常层次/序列化。
- **属性/字段访问**：类内非静态成员自动加 `this.`；lambda 与局部函数均保留 `this`。
- **元组语义**：元组以 JS 数组表示，元素别名（`ItemN` 与命名别名）为不可枚举属性，`toPlain`/JSON 序列化为普通数组；元组变量复制共享同一数组（不模拟 ValueTuple 值复制），但元素读取/写入、相等性比较与解构按 C# 语义生成；元组字段默认值初始化为默认元素数组。
- **AwAUI shim**：`State<T>` 在 v0.14 提供访问器/订阅/批处理合并/host 级依赖刷新，但不是 AwAUI 完整细粒度响应式系统（没有属性级依赖图/精确 diff/`Computed`/`Inject` 源生成器）；视图同步读取 `State<T>` 的 host 会登记依赖，任意变更会刷新依赖该 State 的页面/组件 host，读取 State 以外的普通对象属性不会追踪。`PreferencesStore` 为运行时单例缓存（不同实例共享同一存储），微信端使用同步 Storage API。`State<T>` 若作为 public 成员进入视图，`toPlain` 输出其 `Value`。`AwAUI.Color` 运行时为 CSS 字符串（`WithAlpha`/`R/G/B/A` 等未实现映射）；`AwAUI.Charts` 仅提供模型与 `<PieChart>/<LineChart>/<BarChart>` 到 `awa-chart` 的降级，不包含完整控件/交互库。
- **JSON 形状**：`JsonSerializer` 序列化不输出 `null` 以外的额外元数据，键名默认保持 C# 名称（PascalCase），顺序为声明顺序（`Dictionary` 按插入顺序）；反序列化源码类型时按精确键名、camelCase policy 映射、大小写不敏感与首字母小写宽松匹配依次查找目标 public 属性/字段，因此后端 camelCase JSON 无需显式 options 也可填充，但复杂/不公开成员会被忽略；`DateTime` JSON 使用 ISO `yyyy-MM-ddTHH:mm:ss[.fffffff]`（无时区后缀，小数尾零省略），`DateTimeOffset` 为带偏移 ISO `yyyy-MM-ddTHH:mm:ss[.fffffff]+HH:mm`（小数尾零省略），`DateOnly` 为 `yyyy-MM-dd`，`TimeOnly` 为 `HH:mm:ss[.fffffff]`（小数尾零省略），`TimeSpan`/`StringBuilder`/`Regex` 走 `ToString()`，`HashSet`/`SortedSet` 为数组，`SortedDictionary` 为按键序对象，`JsonElement` 为原始 JSON 值。`GroupBy` 分组对象同时提供 `.Key`、`.Count()`、`.Values`（`List`）并可直接 `foreach`/LINQ/`ToArray()`。
- **视图数据**：`toPlain()` 会把 `List`/`HashSet`/`SortedSet`/数组转数组、`Dictionary`/`SortedDictionary` 转普通对象、`Guid` 保持字符串、`DateTimeOffset`/`DateOnly`/`TimeOnly` 转 ISO 字符串、`JsonElement` 还原为普通 JSON 值、类/record 按 `__view` 元数据读取 public 成员；只打断**祖先循环引用**（变为 `null`），多个属性共享同一对象引用会分别正常序列化。
- **生命周期与异步**：`createPage` 接入 `OnLoad(options)`（query 对象）、`OnShow`、`OnReady`、`OnHide`、`OnUnload`；异步方法在首个 `await` 前写入的状态会立即 flush 到页面，Promise 完成/失败后再次 `syncPage()` 并记录错误。继承 `AwAUI.UI.Component` 的组件可调用 `Invalidate()` 在定时器/后台异步回调中主动刷新视图（运行时通过 `__sync` 触发 `syncPage`，对应 `__cs.invalidate(this)`）。
- **性能**：每次事件后全量读取 public 成员并比较顶层 JSON；大数据列表后续需路径级 diff / 增量更新。
- **平台 API**：通过内置 `Wx` 桥调用 `wx.showToast/showModal/setStorage/getStorage/setClipboardData/getClipboardData/vibrateShort/request` 等；完整微信能力与类型化封装仍在路线图中。

## 5. 错误处理

不支持的 C# 构造会抛出带位置的 `CompileException`，例如：

```text
awa2wx: error: Unsupported C# construct (Parameter) at line 12: ref/in parameters are not supported yet.
awa2wx: error: Unsupported C# construct (TupleExpression) at line 12: Tuples with more than 7 elements are not supported yet.
awa2wx: error: Overloaded method 'Calculator.Add' has overlapping arity/default/params arguments, which is not supported yet ...
awa2wx: error: C# compile error: Input.cs(3,5): ... [CS...]
```

原则：**不支持的语法直接失败，不做静默降级或偷偷生成错误语义。**

## 6. 验证方式

- `tests/Awa2Wx.Tests/CSharpTranspilerTests.cs`：
  - 30+ 行 C# 逻辑编译为 JS 后在 Node 中执行断言
  - **同源一致性测试**：同一段 C# 分别通过 Roslyn 在 .NET 进程内执行与编译为 JS 在 Node 执行，结果 JSON 完全一致
  - 不支持语法的错误信息断言
- `tests/Awa2Wx.Tests/BclM2Tests.cs` / `BclM3Tests.cs`：BCL 各切片的 Node 执行断言、错误用例与 .NET/JS 同源一致性（v0.8 新增 `DateTimeOffset`、`DateOnly`/`TimeOnly`、`SortedSet`/`SortedDictionary`、`TimeSpan` 解析、UTF-8/Base64）。
- `tests/Awa2Wx.Tests/LangParityTests.cs`：v0.9 命名实参、集合表达式、范围/索引、异常子类与 `throw` 表达式、`StringComparer` 集合/LINQ、Array/Enumerable/浮点/`char`/`string.Compare`/`Uri`、千分位 `TryParse`、`ToString("R")` 的 Node 断言、.NET/JS 同源一致性与错误用例（含真实 AwaLens `Contracts.cs`/`CsvParser.cs` 模式片段）。
- `tests/Awa2Wx.Tests/V010LanguageTests.cs`：v0.10 用户自定义 `out` 参数（多 out、`out existing`/`out _`/条件与 `&&`、字段目标）、元组（命名/Item 访问、相等性、嵌套、数组/列表、`ValueTuple.Create`、default）、解构（局部/类型声明/交换/丢弃/嵌套/foreach 字典与元组集合）、`State<T>`/`Reactive.Batch`/`PreferencesStore` shim、.NET/JS 一致性，以及 ref/in、构造函数 out、表达式体/表达式 Lambda `out var`、自定义 `Deconstruct`、超长元组的错误用例。
- `tests/Awa2Wx.Tests/RealLogicSliceTests.cs`：真实 AwaLens.Core 逻辑切片所需的编译器/运行时修复（交错数组 `new T[n][]`、目标类型 `new(...)` BCL 构造与 `Ticks` 边界、`ArgumentNullException.ThrowIfNull`、`Math.Round` 模式/位数重载、元素 `++/--`、`Trim/TrimStart/TrimEnd` 字符集、`DateTime` 值键集合/`List.AsReadOnly`）Node 执行断言与 .NET/JS 一致性。
- `tests/Awa2Wx.Tests/V013CorrectnessTests.cs`：v0.13 正确性门禁（`is` 模式变量绑定与表达式体拒绝、`ReferenceEquals`/`as`/`List(source)+initializer`/`Enum.IsDefined(typeof(T))`、多 `catch` 类型分派与重抛、按参数个数分派的方法重载与重叠/`params` 拒绝、静态字段惰性初始化跨类型依赖顺序，Node 执行断言）。
- `samples/awalens-store-mini/verify.js`：编译真实上游 `LensStore.cs` + `LensStore.Trend.cs` + `FilterBar.awaui`（MIT，零修改）+ 真实 AwaLens.Core 文件，按 23 个场景与仓库外 .NET 10 harness 从真实上游生成的 `expected.json` 做容差 parity（`LoadSample` 两种重载、筛选/透视/分页、CSV/JSON 导出确定性、视图保存/应用、趋势窗口/粒度/归一化/周期、CSV 导入与空输入异常、stub `ImportBytes` 异常、页面事件和偏好持久化）；并驱动真实 FilterBar 组件验证活 Store 单实例共享、选择/输入/Add 事件后页面+组件自动刷新、直接改 State 无需事件以及字符串 prop 不被误认 live token。
- `samples/awalens-logic-mini/verify.js`：执行 awa2wx 编译的真实未修改 AwaLens.Core 源码生成页面，按 6 个交互场景 × 32 个视图成员与上游 .NET 生成的 `expected.json` 做 `deepStrictEqual` parity，并校验导出类型/真实 `CsvParser`/图表渲染。
- `samples/todo-mini/verify.js`：生成的页面 JS（`createPage` + `generated/csharp.js`）通过 Page stub 执行完整交互：输入、添加、切换完成、筛选、删除、清除已完成。
- `tools/devtools-verify/verify.mjs --scenario todo`：在真实微信开发者工具模拟器中验证 C# 编译页面（输入添加、切换、筛选）通过，0 异常。
- `tools/devtools-verify/verify.mjs --scenario awalens`：真实 AwaLens 页面的 C# 控制器（`OverviewPage.cs` + `LensModels.cs` + `SnapshotData.cs`）在开发者工具模拟器通过示例切换、搜索 174 行、主题切换，0 异常。
- `tests/Awa2Wx.Tests/V013TemplateFilterTests.cs`：v0.13 模板修复（属性值简写调用嵌套引号、`Store.*`/`LensText.*`/`Invariant` 简单路径包装为 `__tpl_*` 且 WXML 不含原始 token、普通 JS 子集仍拒绝禁止 token）3 个用例。
- `tests/Awa2Wx.Tests/V014LiveBindingTests.cs`、`V014ChartsTests.cs`、`V014IconEventTests.cs`：v0.14 活对象 prop（owner 链/替换/解绑/未解析告警）、`State<T>` 通知/批处理/NaN/跨 host 刷新、预览 shim 联动、AwAUI.Charts 构造/标签降级/多序列/环形/命中/错误用例、缺失图标/静态图标校验、`@ondblclick` 双击窗口/不同 handler 隔离/参数派发与 `@onwheel` 明确诊断（共 14 个用例）。
- 性能回归：175KB 的 `logic/SnapshotData.cs` 编译到 JS 约 1.4s（整个示例构建约 1.9s），见 `CSharpEmitter` 对大型对象/集合初始化器的语法快路径。

## 7. 与「完整 C# → JS」的距离

当前实现解决的是「**AwAUI 组件与页面逻辑无需改写成 JS**」：真实 C# 类/结构/集合/LINQ/字符串/数学逻辑直接编译为 JS，并支持 `async/await`、`Task`、基础 `Wx` 桥以及常见现代 C# 语法（`?.`、`switch` 表达式/模式、局部函数、方法组、record `with`、`override`）。尚未覆盖：
- 模板 lowering（v0.8 M3 已补齐 `@for`/`@while`/`@switch`、循环内 `@{ ... }`、分支惰性语句块、顶层模式绑定单次求值缓存、事件包装捕获模式变量/块局部、顶层 `async` 块 lambda、循环内成员对象调用包装）；仍缺：多参数/循环内 `async` lambda、循环内模式绑定每项缓存、`@switch` `when`/范围/类型模式标签、`Computed`/`Inject` 源生成器语义（Issue #10）；v0.14 已补 `@ondblclick` 双击包装与 AwAUI.Charts 标签降级；
- 周期 `DateTime/TimeSpan/StringBuilder/Regex/Convert/Stopwatch` 与 `TryParse`/`TryGetValue`/`out var` 已作为 v0.6 BCL 切片落地，v0.7 BCL M2 已补充 `JsonSerializer`/`JsonDocument`、`Guid`、`HashSet`、`Enum` 辅助、`ParseExact`、LINQ 扩展、本地时区 `DateTime.Now/Today` 与 `Invalidate()`；v0.8 BCL M3 已补充 `DateTimeOffset`、`DateOnly`/`TimeOnly`、`SortedSet<T>`/`SortedDictionary<K,V>`、`TimeSpan.Parse/ParseExact`、`Encoding.UTF8` 与 Base64；v0.9 补齐命名实参、集合表达式、范围/索引、异常子类/`throw` 表达式、`StringComparer` 集合/LINQ、Array/Enumerable/数值/`char`/`Uri` 等 BCL 对齐；
- 完整 BCL（`HttpClient`/强类型网络、`BigInteger`、`DateTime` 完整时区/日历、完整 `JsonSerializer` 选项与自定义 converter、流式 JSON、完整 `Regex`、`TimeOnly.ParseExact`、集合/LINQ 自定义比较器、`Range`/`Index` 作为一等值等，Issue #9）；
- 元组/值元组与解构、用户自定义 `out` 参数已在 v0.10 落地基础切片；仍缺 `Deconstruct` 自定义方法、8+ 元素元组、元组按值复制语义、`ref`/`in` 参数与 ref-return 传递、用户扩展方法（`this` 参数）。
- 泛型方法/泛型类实例化、仅按参数类型区分的重载与跨继承重载、接口多态、反射、自定义 `operator`（Issue #11；v0.13 已支持按参数个数/可选参数范围分派的非泛型重载，真实 `LensStore` 的 `LoadSample` 重载可零改写编译）；
- AwAUI 响应式 `State<T>`：v0.14 已有访问器订阅、批合并与 host 级视图读取依赖刷新；仍缺属性级细粒度依赖图/精确 diff、`Computed`/`Inject` 源生成器与真机/DevTools 验证；
- record 值相等/`ToString` 合成与 `with` 之外的不可变语义；
- 强类型 `Wx.Request`（headers/JSON/错误模型）、WebSocket/文件/设备 API；
- 增量/路径级 `setData` 与虚拟列表优化。

这些会按 `docs/roadmap.md` 逐步补齐；欢迎社区认领对应 Issue。
