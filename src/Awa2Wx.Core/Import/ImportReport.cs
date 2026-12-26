using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Awa2Wx.Core.Import;

public sealed class ImportResult
{
    public string SourceDirectory { get; init; } = string.Empty;
    public string TargetDirectory { get; init; } = string.Empty;
    public string ProjectName { get; init; } = string.Empty;
    public string UiProjectRoot { get; init; } = string.Empty;
    public List<string> ExternalCoreProjects { get; init; } = new();
    public string ReportPath { get; init; } = string.Empty;
    public string ManifestPath { get; init; } = string.Empty;
    public string? ExistingConfigPath { get; init; }

    public int FilesScanned { get; init; }
    public int OtherFilesIgnored { get; init; }
    public int CopiedFileCount { get; init; }
    public List<string> SkippedDirectories { get; init; } = new();
    public List<SkippedFile> SkippedFiles { get; init; } = new();
    public List<ImportedFile> EmittedFiles { get; init; } = new();

    public List<ImportedPage> Pages { get; init; } = new();
    public List<ImportedComponent> Components { get; init; } = new();
    public List<ImportedFile> LogicFiles { get; init; } = new();
    public ImportedStyles Styles { get; init; } = new();

    public ImportFeatureCounts Features { get; init; } = new();
    public List<ImportBlocker> Blockers { get; init; } = new();

    public bool PlaceholderPageEmitted { get; init; }
    public bool BuildAttempted { get; init; }
    public bool BuildSucceeded { get; init; }
    public string? BuildError { get; init; }
    public List<string> BuiltPageNames { get; init; } = new();
    public long BuiltMiniProgramBytes { get; init; }
}

public sealed class ImportedFile
{
    public string RelativePath { get; init; } = string.Empty;
    public string SourcePath { get; init; } = string.Empty;
    public string Role { get; init; } = string.Empty;
    public long Bytes { get; init; }
}

public sealed class ImportedPage
{
    public string Name { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string SourcePath { get; init; } = string.Empty;
    public string MarkupPath { get; init; } = string.Empty;
    public bool Active { get; init; }
    public bool PreflightOk { get; init; }
    public string? PreflightError { get; init; }
    public string? ComponentClass { get; init; }
    public string? BehaviorPath { get; init; }
    public bool PlaceholderBehavior { get; init; }
    public string? PageWxss { get; init; }
}

public sealed class ImportedComponent
{
    public string SourcePath { get; init; } = string.Empty;
    public string TargetPath { get; init; } = string.Empty;
    public string Kind { get; init; } = "component";
}

public sealed class ImportedStyles
{
    public string? StyleSheet { get; init; }
    public string? StyleSheetSource { get; init; }
    public List<ImportedFile> Files { get; init; } = new();
}

public sealed class SkippedFile
{
    public string Path { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
}

public sealed class ImportBlocker
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public int Count { get; init; }
    public string Issue { get; init; } = string.Empty;
    public string Roadmap { get; init; } = string.Empty;
    public string Status { get; init; } = "manual";
    public string Detail { get; init; } = string.Empty;
}

public sealed class ImportFeatureCounts
{
    public int PageFiles { get; set; }
    public int ComponentFiles { get; set; }
    public int CodeBlocks { get; set; }
    public int InjectDirectives { get; set; }
    public int Interpolations { get; set; }
    public int TemplateCSharpExpressions { get; set; }
    public int TemplateHelperCalls { get; set; }
    public int EventLambdas { get; set; }
    public int OnDblClickEvents { get; set; }
    public int OnWheelEvents { get; set; }
    public int LambdaCount { get; set; }
    public int StateAttributes { get; set; }
    public int StateGenericReferences { get; set; }
    public int ComputedReferences { get; set; }
    public int InjectMemberReferences { get; set; }
    public int ComponentBaseClasses { get; set; }
    public int StoreReferences { get; set; }
    public int PlatformReferences { get; set; }
    public int AwauiUsings { get; set; }
    public int ExternalCoreReferences { get; set; }
    public List<string> ExternalCoreNamespaces { get; set; } = new();
    public int ChartReferences { get; set; }
    public int FileIoReferences { get; set; }
    public int NetworkReferences { get; set; }
    public int BclRiskyReferences { get; set; }
    public int NativeInteropReferences { get; set; }
    public SortedDictionary<string, int> CustomTags { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> Charts { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> Css { get; set; } = new(StringComparer.Ordinal);
}

public static class ImportReportWriter
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static void WriteManifest(string path, ImportResult result)
    {
        var manifest = new
        {
            schemaVersion = 1,
            generator = "awa2wx " + Awa2WxCompiler.Version,
            name = result.ProjectName,
            sourceDir = result.SourceDirectory,
            uiProjectRoot = result.UiProjectRoot,
            externalCoreProjects = result.ExternalCoreProjects,
            existingConfig = result.ExistingConfigPath,
            placeholderPage = result.PlaceholderPageEmitted,
            summary = new
            {
                filesScanned = result.FilesScanned,
                otherFilesIgnored = result.OtherFilesIgnored,
                copiedFiles = result.CopiedFileCount,
                skippedFiles = result.SkippedFiles.Count,
                pages = result.Pages.Count,
                activePages = result.Pages.Count(p => p.Active),
                components = result.Components.Count,
                logicFiles = result.LogicFiles.Count,
                styles = result.Styles.Files.Count,
            },
            pages = result.Pages.Select(p => new
            {
                p.Name,
                p.Title,
                source = p.SourcePath,
                markup = p.MarkupPath,
                p.Active,
                p.PreflightOk,
                preflightError = p.PreflightError,
                component = p.ComponentClass,
                behavior = p.BehaviorPath,
                placeholderBehavior = p.PlaceholderBehavior,
                pageWxss = p.PageWxss,
            }).ToList(),
            components = result.Components.Select(c => new { c.SourcePath, c.TargetPath, c.Kind }).ToList(),
            logicFiles = result.LogicFiles.Select(f => new { f.RelativePath, source = f.SourcePath, f.Bytes }).ToList(),
            styles = new
            {
                styleSheet = result.Styles.StyleSheet,
                styleSheetSource = result.Styles.StyleSheetSource,
                files = result.Styles.Files.Select(f => new { f.RelativePath, source = f.SourcePath, f.Bytes }).ToList(),
            },
            features = result.Features,
            blockers = result.Blockers.Select(b => new { b.Id, b.Title, b.Count, b.Issue, b.Roadmap, b.Status, b.Detail }).ToList(),
            build = new
            {
                attempted = result.BuildAttempted,
                succeeded = result.BuildSucceeded,
                pages = result.BuiltPageNames,
                miniProgramBytes = result.BuiltMiniProgramBytes,
                error = result.BuildError,
            },
            skippedFiles = result.SkippedFiles.Select(s => new { path = s.Path, reason = s.Reason }).ToList(),
            skippedDirectories = result.SkippedDirectories,
            emittedFiles = result.EmittedFiles.Select(f => f.RelativePath).ToList(),
        };
        string json = JsonSerializer.Serialize(manifest, ManifestJsonOptions) + "\n";
        File.WriteAllText(path, json, Utf8NoBom);
    }

    public static string BuildMarkdown(ImportResult result)
    {
        ImportFeatureCounts f = result.Features;
        var sb = new StringBuilder();
        sb.AppendLine("# awa2wx 导入报告（IMPORT_REPORT）");
        sb.AppendLine();
        sb.AppendLine($"- 源目录：`{result.SourceDirectory}`");
        sb.AppendLine($"- 目标目录：`{result.TargetDirectory}`");
        sb.AppendLine($"- AwAUI UI 项目根：`{result.UiProjectRoot}`");
        sb.AppendLine($"- 项目名：`{result.ProjectName}`");
        sb.AppendLine($"- 生成配置：`awa2wx.json`、`import-manifest.json`");
        sb.AppendLine($"- 源目录已有 `awa2wx.json`：{(result.ExistingConfigPath == null ? "未发现" : "`" + result.ExistingConfigPath + "`（未复用，已重新生成骨架配置）")}");
        sb.AppendLine();

        sb.AppendLine("## 1. 构建状态（骨架）");
        sb.AppendLine();
        int activePages = result.Pages.Count(p => p.Active);
        if (result.PlaceholderPageEmitted)
        {
            sb.AppendLine("- 导入页面可编译数：**0**；已生成占位页 `pages/ImportPending.awaui`（page `import-pending`）保证骨架可构建。");
            sb.AppendLine("- 注意：**骨架可构建（或仅完成构建尝试）不等于导入页面已完成迁移**，请先处理下方 blocker 并替换占位页。");
        }
        else
        {
            sb.AppendLine($"- 已启用页面：**{activePages} / {result.Pages.Count}**（未通过子集预检的页面仍复制在 `pages/`，但未写入 `awa2wx.json`）");
        }
        if (!result.BuildAttempted)
        {
            sb.AppendLine("- 自动构建尝试：未执行");
        }
        else if (result.BuildSucceeded)
        {
            sb.AppendLine($"- 自动构建尝试（`Awa2WxCompiler.Build`，输出到临时目录）：✅ **成功**，生成 {result.BuiltPageNames.Count} 个页面，小程序包体约 {(result.BuiltMiniProgramBytes / 1024.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} KB。");
            sb.AppendLine("- 成功页面：" + string.Join("、", result.BuiltPageNames.Select(n => "`" + n + "`")));
        }
        else
        {
            sb.AppendLine("- 自动构建尝试（`Awa2WxCompiler.Build`，输出到临时目录）：❌ **失败**（骨架已尽量产出，但当前不可直接构建）");
        }
        if (!string.IsNullOrEmpty(result.BuildError))
        {
            sb.AppendLine();
            sb.AppendLine("构建错误原文（`CompileException`）：");
            sb.AppendLine();
            sb.AppendLine("```text");
            sb.AppendLine(result.BuildError);
            sb.AppendLine("```");
            if (!result.BuildSucceeded && IsAwaLensImport(result))
            {
                sb.AppendLine();
                sb.AppendLine("- 说明：上方是导入骨架（页面 + 当前 `awa2wx.json`）的真实构建结果；`LensStore`/`AwaLens.Core` 本身在补齐上下文后可由 v0.13 原样编译（见 `samples/awalens-store-mini`），不要据此判断 Store 逻辑不受支持。");
            }
        }
        sb.AppendLine();

        sb.AppendLine("## 2. 源文件摘要");
        sb.AppendLine();
        sb.AppendLine($"- 相关文件扫描：**{result.FilesScanned}**（`.awaui` / `.css` / `.wxss` / `.cs` / `awa2wx.json`）；忽略的其他文件：{result.OtherFilesIgnored}");
        sb.AppendLine($"- 复制/生成的文件：**{result.CopiedFileCount}**；跳过的相关文件：**{result.SkippedFiles.Count}**");
        if (result.SkippedDirectories.Count > 0)
        {
            sb.AppendLine("- 跳过的目录（bin/obj/.git/tests 等）：" + string.Join("、", result.SkippedDirectories.Select(d => "`" + d + "`")));
        }
        sb.AppendLine();
        sb.AppendLine("### 复制的源文件");
        sb.AppendLine();
        if (result.Pages.Count == 0 && result.Components.Count == 0 && result.LogicFiles.Count == 0 && result.Styles.Files.Count == 0)
        {
            sb.AppendLine("- （无）");
        }
        foreach (ImportedPage p in result.Pages)
        {
            if (p.SourcePath.Length == 0)
            {
                sb.AppendLine($"- （自动生成占位页）`{p.MarkupPath}`（page `{p.Name}`，已启用，用于验证骨架可构建）");
            }
            else
            {
                sb.AppendLine($"- `{p.SourcePath}` → `{p.MarkupPath}`（page `{p.Name}`，{(p.Active ? "已启用" : "未启用")}）");
            }
        }
        foreach (ImportedComponent c in result.Components)
        {
            sb.AppendLine($"- `{c.SourcePath}` → `{c.TargetPath}`（{(c.Kind == "directive" ? "指令/导入文件，不是页面" : "自定义组件，已复制但未自动接入页面/组件配置")}）");
        }
        foreach (ImportedFile file in result.LogicFiles)
        {
            sb.AppendLine($"- `{file.SourcePath}` → `{file.RelativePath}`（{file.Bytes} B）");
        }
        foreach (ImportedFile file in result.Styles.Files)
        {
            sb.AppendLine($"- `{file.SourcePath}` → `{file.RelativePath}`（{file.Bytes} B）{(file.RelativePath == result.Styles.StyleSheet ? " · `styleSheet`" : string.Empty)}");
        }
        sb.AppendLine();
        sb.AppendLine("### 跳过的相关文件");
        sb.AppendLine();
        if (result.SkippedFiles.Count == 0)
        {
            sb.AppendLine("- （无）");
        }
        foreach (SkippedFile s in result.SkippedFiles)
        {
            sb.AppendLine($"- `{s.Path}` — {s.Reason}");
        }
        sb.AppendLine();

        sb.AppendLine("## 3. 检测到的 AwAUI 特性 / 复杂度");
        sb.AppendLine();
        sb.AppendLine("| 特性 | 数量 | 说明 |");
        sb.AppendLine("| --- | ---: | --- |");
        sb.AppendLine($"| `.awaui` 页面 / 组件文件 | {f.PageFiles} / {f.ComponentFiles} | 组件文件复制到 `components/`，不进入 `awa2wx.json` |");
        sb.AppendLine($"| `@code` 块 | {f.CodeBlocks} | v0.6 已支持：带 `@namespace` 的页面自动编译为 C# 组件（外部依赖仍需人工补齐） |");
        sb.AppendLine($"| `@inject` 指令 | {f.InjectDirectives} | 不支持，需改为显式传参/Store |");
        sb.AppendLine($"| 模板插值（`@expr` / `@(expr)`） | {f.Interpolations} | 简单数据路径保留在 WXML；C# 表达式由模板 lowering 计算 |");
        sb.AppendLine($"| 模板 C# 风格表达式 | {f.TemplateCSharpExpressions} | v0.6 支持常见表达式（`ToString`/`string.`/`?.`/`switch` 等）；v0.13 支持简写属性内嵌套引号（`class=\"@PickerClass(\"col\")\"`）与顶层简单 `Store.*`/`LensText.*`/`Invariant` 路径的 `__tpl_*` 包装；复杂/跨组件表达式仍需人工 |");
        sb.AppendLine($"| 模板 helper 调用 `@Fn(...)` | {f.TemplateHelperCalls} | v0.6 支持顶层与单层 `@foreach` 内 helper 调用（嵌套循环等需人工） |");
        sb.AppendLine($"| 事件 lambda（`@on*=...=>...`） | {f.EventLambdas} | 简单事件 lambda 由 lowering 支持；复杂块 lambda 需改写 |");
        sb.AppendLine($"| 事件：`@ondblclick` / `@onwheel` | {f.OnDblClickEvents} / {f.OnWheelEvents} | `@ondblclick` 由 v0.14 double-tap lowering 支持；`@onwheel` 在 WXML 无滚轮事件，v0.14 显式报错，需改为显式按钮/触摸手势 |");
        sb.AppendLine($"| 标记/代码中的 `=>` 总数 | {f.LambdaCount} | — |");
        sb.AppendLine($"| `[State]` / `State<T>` | {f.StateAttributes} / {f.StateGenericReferences} | `[State] _name` 生成 PascalCase 属性；`State<T>` 由 prelude shim 编译，v0.13 真实 LensStore 已验证；v0.14 支持访问器订阅、批处理合并与 host 级读取依赖自动刷新（非精确属性级 diff），骨架页面仍可能需人工接线 |");
        sb.AppendLine($"| `Computed` / `Inject` 成员 | {f.ComputedReferences} / {f.InjectMemberReferences} | 源生成器语义未支持 |");
        sb.AppendLine($"| `Component` 基类 | {f.ComponentBaseClasses} | v0.6 提供 `AwAUI.UI.Component` 最小 stub；其它外部基类需拆解 |");
        sb.AppendLine($"| `Store.*` 引用 | {f.StoreReferences} | v0.13 可编译真实 `LensStore` 等 Store 类（模板中顶层简单路径自动降级为 `__tpl_*`）；v0.14 源类型组件 prop 的简单 owner 路径（如 `<FilterBar Store=\"Store\" />`）可 live 绑定到父级真实对象并随 `State<T>` 变化刷新（见 `samples/awalens-store-mini`）；非简单路径/循环项仍回退 JSON 拷贝，导入骨架不会自动重写为 live 接线 |");
        sb.AppendLine($"| `Platform.*` 引用 | {f.PlatformReferences} | 平台服务需走 `Wx.*` 桥 / PlatformServices 适配层 |");
        string externalCoreProjectsCell = result.ExternalCoreProjects.Count == 0
            ? "（未定位到独立 Core 工程）"
            : "（工程：" + string.Join("、", result.ExternalCoreProjects.Select(p => "`" + p + "`")) + "）";
        sb.AppendLine($"| 外部 Core 依赖（`using *.Core` / 上游 Core 工程） | {f.ExternalCoreReferences}{externalCoreProjectsCell} | import 只复制 UI 工程根；真实 LensStore 可参考 `samples/awalens-store-mini` 补齐 Core 源码与 `StubWorkbook.cs` |");
        sb.AppendLine($"| `using AwAUI...` | {f.AwauiUsings} | v0.14 prelude 提供 `AwAUI.UI`（`Component`/`State<T>`/`Reactive`）、`AwAUI.Platform.PreferencesStore`、`AwAUI.Color` 与 `AwAUI.Charts` 模型（`PieSlice`/`ChartSeries`/`ChartPadding`）最小 shim；其它 AwAUI 类型（完整 Charts/Graphics/控件）仍需适配或移除 |");
        sb.AppendLine($"| 图表引用（LineChart/BarChart/PieChart/ChartSeries/DisplayList） | {f.ChartReferences} | v0.14 自动：`<PieChart>/<LineChart>/<BarChart>` + `AwAUI.Color`/`PieSlice`/`ChartSeries`/`ChartPadding` 降级到 `awa-chart`（多序列/逐片颜色/环形/圆角等）；仍需人工：完整 AwAUI.Charts 控件/交互、DisplayList、十字线/缩放/拖拽及 `ShowSliceLabels`/`Smooth`/`UsePortalTooltip` 等 no-op 选项；明细分项：{(f.Charts.Count == 0 ? "无" : string.Join("、", f.Charts.Select(p => $"{p.Key}×{p.Value}")))} |");
        sb.AppendLine($"| 自定义标签/组件 | {f.CustomTags.Values.Sum()} | {(f.CustomTags.Count == 0 ? "无" : string.Join("、", f.CustomTags.Select(p => $"`<{p.Key}>`×{p.Value}" + (ProjectImporter.IsChartTag(p.Key) ? "（v0.14 内建图表标签，降级到 `awa-chart`）" : string.Empty))))} |");
        sb.AppendLine($"| C# 文件 IO / 网络 | {f.FileIoReferences} / {f.NetworkReferences} | 小程序需改为 `Wx.*` / 云端/本地存储能力（Issue #9） |");
        sb.AppendLine($"| BCL 高风险 API（DateTime/Regex/JSON/StringBuilder 等） | {f.BclRiskyReferences} | 未支持或部分支持（Issue #9） |");
        sb.AppendLine($"| P/Invoke / Process 等原生互操作 | {f.NativeInteropReferences} | 小程序不可用，必须重写 |");
        sb.AppendLine();
        if (f.Css.Count > 0)
        {
            sb.AppendLine("样式表特征（选中 `styleSheet`）：");
            sb.AppendLine();
            sb.AppendLine("| CSS 特征 | 数量 |");
            sb.AppendLine("| --- | ---: |");
            foreach (var pair in f.Css)
            {
                sb.AppendLine($"| `{pair.Key}` | {pair.Value} |");
            }
            sb.AppendLine();
        }

        sb.AppendLine("## 4. 页面映射");
        sb.AppendLine();
        if (result.Pages.Count == 0)
        {
            sb.AppendLine("- 未发现可分派为页面的 `.awaui` 文件。");
        }
        else
        {
            sb.AppendLine("| 源 `.awaui` | page name | 状态 | 逻辑绑定 | 预检 |");
            sb.AppendLine("| --- | --- | --- | --- | --- |");
            foreach (ImportedPage p in result.Pages)
            {
                string status = p.Active ? "已启用" : "未启用（预检失败）";
                string logic = p.ComponentClass != null
                    ? "C# 组件 `" + p.ComponentClass + "`"
                    : "JS 占位 behavior `" + p.BehaviorPath + "`（placeholder，需手写逻辑）";
                string preflight = p.PreflightOk ? "通过" : "失败：" + EscapeCell(p.PreflightError ?? "unknown");
                string sourceCell = p.SourcePath.Length == 0 ? "（自动生成占位页）" : "`" + p.SourcePath + "`";
                sb.AppendLine($"| {sourceCell} | `{p.Name}` | {status} | {logic} | {preflight} |");
            }
        }
        if (result.PlaceholderPageEmitted)
        {
            sb.AppendLine();
            sb.AppendLine("- 额外生成占位页：`pages/ImportPending.awaui`（page `import-pending`）+ `behavior/import-pending.page.js`");
        }
        if (result.Components.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("未作为页面导入的 `.awaui`：");
            foreach (ImportedComponent c in result.Components)
            {
                sb.AppendLine($"- `{c.SourcePath}` → `{c.TargetPath}`（{(c.Kind == "directive" ? "指令/导入文件" : "自定义组件，未自动接入页面")}）");
            }
        }
        sb.AppendLine();

        bool awaLens = IsAwaLensImport(result);
        bool hasExternalCore = f.ExternalCoreReferences > 0 || result.ExternalCoreProjects.Count > 0;
        int externalCoreSignals = f.ExternalCoreReferences > 0 ? f.ExternalCoreReferences : result.ExternalCoreProjects.Count;

        sb.AppendLine("## 5. Gap 映射（已自动处理 vs 需人工迁移）");
        sb.AppendLine();
        sb.AppendLine("| Gap | 检测数量 | Roadmap / Issue | 处理方式 |");
        sb.AppendLine("| --- | ---: | --- | --- |");
        sb.AppendLine($"| `@code` 块 | {f.CodeBlocks} | Issue #10 / Issue #13（v0.6 已支持；v0.13 验证真实 LensStore） | 自动：`@namespace` + `@code` 编译为 C# 组件；需人工补齐外部 Core/控件/Platform 依赖与页面 live 绑定 |");
        sb.AppendLine($"| 模板 C# 表达式 / helper 调用 | {f.TemplateCSharpExpressions + f.TemplateHelperCalls} | Issue #10 / Issue #13（v0.6 + v0.13 模板 lowering） | 自动：顶层与单层 `@foreach` 内表达式/`@if`/简单事件 lambda；v0.13 支持简写属性嵌套引号（`class=\"@PickerClass(\"col\")\"`）与顶层简单 `Store.*`/`LensText.*`/`Invariant` 路径的 `__tpl_*` 包装。部分/需人工：导入骨架尚未自动接入 live Store，复杂/嵌套模板表达式与跨组件依赖仍需改写（Issue #13） |");
        sb.AppendLine($"| `[State]`/`State<T>`/`Computed`/`Inject`/`Component`/`Store.*` | {f.StateAttributes + f.StateGenericReferences + f.ComputedReferences + f.InjectMemberReferences + f.ComponentBaseClasses + f.StoreReferences} | Issue #13 + 路线图响应式状态 | 部分自动：`[State] _field` 生成属性；`AwAUI.UI.Component`/`State<T>`/`Reactive` 由 prelude shim 提供，v0.13 已让真实 `LensStore` 原样编译，v0.14 支持源类型组件 live prop（简单 owner 路径）与 `State<T>` 访问器/批处理/host 级读取依赖自动刷新。需人工：骨架页的非简单路径/循环项 live 接线、精确属性级依赖与 `Computed`/`Inject` 源生成器语义 |");
        sb.AppendLine($"| 事件：`@ondblclick` / `@onwheel` | {f.OnDblClickEvents} / {f.OnWheelEvents} | Issue #13 / v0.14 事件 lowering | `@ondblclick` 自动：v0.14 降级为 `bindtap` double-tap detector（支持方法与参数化 handler）；`@onwheel` 需人工：WXML 没有滚轮事件，v0.14 显式报错，改为显式按钮/触摸手势或自定义组件 |");
        sb.AppendLine($"| 自定义组件/标签 | {f.CustomTags.Values.Sum()} | v0.6 自定义组件 M1 + v0.14 图表标签内建 / Issue #13 | 基础 props/events 可由组件管线生成，源类型简单 owner 路径可 live 绑定（v0.14）；slot/children/非简单路径对象/ref/out prop 需人工；`<PieChart>`/`<LineChart>`/`<BarChart>` v0.14 自动降级为 `awa-chart`，其他自定义标签需确认组件定义 |");
        sb.AppendLine($"| 图表（LineChart/BarChart/PieChart/ChartSeries/DisplayList） | {f.ChartReferences} | Issue #5 / Issue #13（v0.14 图表标签与模型降级） | 自动（v0.14）：`<PieChart>/<LineChart>/<BarChart>` 与 `Color`/`PieSlice`/`ChartSeries`/`ChartPadding` 降级到 `awa-chart`（多序列/逐片颜色/环形/圆角/网格/值标签）；需人工：完整 AwAUI.Charts 控件/交互、DisplayList、十字线/缩放/拖拽与 no-op 选项（`ShowSliceLabels`/`Smooth`/`MaxRenderPoints`/`UsePortalTooltip`）；其它图表类型需适配为内建 `<Chart>` |");
        sb.AppendLine($"| BCL（DateTime/Regex/JSON/StringBuilder）+ 文件 IO/网络 | {f.BclRiskyReferences + f.FileIoReferences + f.NetworkReferences} | Issue #9（v0.6 BCL 扩展） | 部分自动：DateTime/TimeSpan/StringBuilder/Regex/Convert/Stopwatch 已支持；JSON/文件 IO/网络需人工改用 `Wx.*` 或受支持子集 |");
        sb.AppendLine($"| `Platform.*` / 原生互操作 | {f.PlatformReferences + f.NativeInteropReferences} | 路线图 PlatformServices 适配层 / Issue #9 | 需人工：替换为 `Wx.*` 能力或删除平台专属逻辑（常用 `AwAUI.Platform` prelude shim 除外） |");
        sb.AppendLine("| 重载/泛型/接口多态 | 见构建错误（如有） | Issue #11 | 自动：按参数个数分派的非泛型重载（v0.13，如 `LoadSample(string)` / `LoadSample(string, bool)`）；需人工：同参数个数仅类型不同/跨继承的重载、泛型方法/泛型类型、接口多态 |");
        sb.AppendLine($"| 外部 Core 依赖（`using *.Core` / 上游 Core 工程） | {(hasExternalCore ? externalCoreSignals.ToString(System.Globalization.CultureInfo.InvariantCulture) : "—")} | Issue #13 / Issue #11（v0.13 `samples/awalens-store-mini`） | 需人工补齐上下文：import 只复制 UI 工程根；真实 AwaLens 可参考 `samples/awalens-store-mini` 复制 `AwaLens.Core` 源码、补 `StubWorkbook.cs` 与最小页面/控制器 |");
        sb.AppendLine("| 真机 iOS/Android/Skyline 验证 | — | Issue #6 | 需人工：微信开发者工具模拟器 + 真机回归 |");
        sb.AppendLine();
        sb.AppendLine("已自动处理（含 v0.13 / v0.14 编译器能力，不代表导入骨架已自动完成页面迁移）：");
        sb.AppendLine();
        sb.AppendLine("- 有界、确定性扫描源目录（跳过 `bin/obj/.git/tests/...` 等），复制页面/样式/选定 C# 到 `pages/`、`styles/`、`logic/`；");
        sb.AppendLine("- 按 awa2wx 页面命名规则生成 `awa2wx.json`（小写 page 名、页面级 `styleSheet`/`pageWxss`）；");
        sb.AppendLine("- 检测与页面同名的 C# 组件类（`<FileBase>Page` / `<FileBase>`）并写入 `component` 绑定，否则生成 `behavior/<page>.page.js` 占位 behavior；");
        sb.AppendLine("- 逐页执行 `.awaui` 子集预检，失败的页面保留在 `pages/` 但暂不启用，避免阻断其他页面；");
        sb.AppendLine("- 自动执行 `Awa2WxCompiler.Build`（输出到临时目录）并把真实构建结果/错误写入本报告与 `import-manifest.json`；");
        sb.AppendLine("- v0.13：按参数个数分派的非泛型重载、模式匹配、多 catch、懒静态初始化、`AwAUI.UI`/`AwAUI.Platform` 常用 prelude shim、模板简写属性嵌套引号、顶层简单 `Store.*`/`LensText.*`/`Invariant` 路径的 `__tpl_*` 包装（真实 `LensStore` + `AwaLens.Core` 见 `samples/awalens-store-mini`）；");
        sb.AppendLine("- v0.14：源类型组件属性简单 owner 路径 live binding + `State<T>` 访问器/批处理/host 级读取依赖自动刷新（真实 `FilterBar.awaui` + `LensStore` 样本）；`AwAUI.Color`/`AwAUI.Charts` 模型与 `<PieChart>/<LineChart>/<BarChart>` → `awa-chart`；AwaLens 缺失图标；`@ondblclick` double-tap lowering（`@onwheel` 仍为显式诊断，需手工替换）。");
        sb.AppendLine();

        if (hasExternalCore || awaLens)
        {
            sb.AppendLine("### 上游 Core / Store 依赖说明（v0.13/v0.14 能力边界）");
            sb.AppendLine();
            if (hasExternalCore)
            {
                string namespaces = f.ExternalCoreNamespaces.Count > 0
                    ? string.Join("、", f.ExternalCoreNamespaces.Select(n => $"`{n}`"))
                    : "（未发现 `using *.Core`）";
                string projects = result.ExternalCoreProjects.Count > 0
                    ? string.Join("、", result.ExternalCoreProjects.Select(p => $"`{p}`"))
                    : "（未在源目录定位到独立 Core 工程）";
                sb.AppendLine($"- 检测到 UI 工程根之外的 Core 依赖：命名空间 {namespaces}、Core 工程 {projects}；`import` 只复制 UI 工程根内的 C#，不会自动带入这些源码（见 Blocker `external-core-dependencies`）。");
            }
            sb.AppendLine("- **已支持（v0.13）**：真实上游 `LensStore.cs` + `LensStore.Trend.cs` 在补齐 `AwaLens.Core` 源码与最小 `StubWorkbook.cs` 后可不修改直接编译；`samples/awalens-store-mini` 验证了按参数个数分派的重载（`LoadSample(string)` / `LoadSample(string, bool)`）、模式匹配、多 catch、懒静态初始化、模板简写属性嵌套引号（`class=\"@PickerClass(\"col\")\"`）与顶层简单 `Store.*`/`LensText.*`/`Invariant` 路径的 `__tpl_*` 包装。");
            sb.AppendLine("- **v0.14 已支持**：源类型组件属性简单 owner 路径的 live 绑定（`<FilterBar Store='Store' />` 经内部 token 解析父级真实 C# 实例）与 `State<T>` 访问器/订阅/批处理/host 级读取依赖自动刷新；真实 `FilterBar.awaui` 已接入 `samples/awalens-store-mini` 并在 Node 验证页面+组件联动；`AwAUI.Color`/`AwAUI.Charts` 与 `<PieChart>/<LineChart>/<BarChart>` 自动降级到 `awa-chart`；AwaLens 缺失图标与 `@ondblclick` double-tap 已支持。");
            sb.AppendLine("- **仍需人工（Issue #13 / #5 / #6）**：导入骨架不会自动把 `MainView.awaui` 接到 live `LensStore`，非简单路径/循环项 live prop 回退 JSON 拷贝；`State<T>` 为 host 级粗粒度刷新而非精确属性 diff；`@onwheel` 因 WXML 无滚轮事件保留显式诊断；AwAUI.Charts 交互选项（`ShowCrosshair`/`Smooth`/`MaxRenderPoints`/`ShowSliceLabels`/portal tooltip）为 no-op，DisplayList/缩放/局部重绘未实现；页面 `Store` 作为 public 属性会进入 page.data（可用 internal/private 引用规避）；真机/DevTools 未验证。");
            if (awaLens)
            {
                sb.AppendLine(@"- **LensStore/FilterBar 基线**：以 `samples/awalens-store-mini` 为基线，已包含真实 `LensStore.cs`/`LensStore.Trend.cs`/`FilterBar.awaui`、`AwaLens.Core` 源码副本 + `AwaLensSamples.cs` 适配器 + `StubWorkbook.cs`；迁移页面时可直接使用 `public LensStore Store` + `<FilterBar Store='Store' />` 的 live prop 模式（目录与控制器参考 `LensStorePage.cs` + `pages/Store.awaui`），复杂 MainView/Update Center 仍需人工拆解。");
            }
            else
            {
                sb.AppendLine("- 参考 `samples/awalens-store-mini` 的目录与配置模式：把缺失 Core 源码加入 `logic/` 与 `awa2wx.json` 的 `csharp.sources`，为反射/IO/Workbook 等子集外能力提供最小桩，并用最小页面/控制器先验证编译。");
            }
            sb.AppendLine();
        }

        if (result.Blockers.Count > 0)
        {
            sb.AppendLine("### Blocker 明细");
            sb.AppendLine();
            foreach (ImportBlocker b in result.Blockers)
            {
                sb.AppendLine($"- **{b.Title}**（数量 {b.Count}，{b.Issue}，{b.Status}）：{b.Detail}");
            }
            sb.AppendLine();
        }

        sb.AppendLine("## 6. 生成的产物");
        sb.AppendLine();
        foreach (ImportedFile file in result.EmittedFiles)
        {
            sb.AppendLine($"- `{file.RelativePath}` — {file.Role}");
        }
        sb.AppendLine("- `IMPORT_REPORT.md` — 本报告");
        sb.AppendLine("- `import-manifest.json` — 机器可读清单");
        sb.AppendLine();

        sb.AppendLine("## 7. 下一步");
        sb.AppendLine();
        sb.AppendLine("```powershell");
        sb.AppendLine($"awa2wx build \"{result.TargetDirectory}\" --out dist");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("1. 处理上方 blocker（尤其是 `@code`/模板 C# 表达式/外部 Core 依赖/图表/`@onwheel`/Platform/C# 编译错误）；");
        sb.AppendLine("2. 将 `pages/` 中未启用的页面迁移到支持子集后加入 `awa2wx.json`，或者用 C# 组件替换占位 behavior；");
        sb.AppendLine("3. 重新运行 `awa2wx build`，在微信开发者工具中验证（真机见 Issue #6）。");
        sb.AppendLine();
        if (awaLens)
        {
            sb.AppendLine("### 真实 AwaLens / LensStore 建议路径");
            sb.AppendLine();
            sb.AppendLine("1. **LensStore 基线**：使用 `samples/awalens-store-mini` 作为 LensStore 基线；真实上游 `LensStore.cs` + `LensStore.Trend.cs` + `AwaLens.Core` 在补齐 `StubWorkbook.cs` 后可由 v0.13 原样编译，不要在 Store 层重写。");
            sb.AppendLine("2. **补齐 Core / 桩**：将 `src/AwaLens.Core` 所需源码复制到 `logic/` 并加入 `awa2wx.json` 的 `csharp.sources`；`SampleCatalog.cs` 的反射/嵌入资源需替换为 `AwaLensSamples.cs` 适配器，并补 `StubWorkbook.cs`（XLS/XLSX/CFB Workbook 解析不在 C# 子集内）。");
            sb.AppendLine("3. **页面迁移**：`import` 生成的 `MainView.awaui` 骨架未自动接到 live Store；可在迁移后采用 `samples/awalens-store-mini` 的 `public LensStore Store` + `<FilterBar Store=\"Store\" />` live prop 模式（v0.14 支持简单 owner 路径与 `State<T>` 自动刷新），或保留最小页面/控制器先验证 Store/FilterBar 链路；复杂 MainView/Update Center 仍需人工拆解。");
            sb.AppendLine("4. **图表与事件**：`<LineChart>`/`<BarChart>`/`<PieChart>` 已由 v0.14 自动降级为 `awa-chart`（`ShowCrosshair`/`Smooth`/`MaxRenderPoints`/`ShowSliceLabels`/portal tooltip 为 no-op，交互/缩放/DisplayList 见 Issue #5）；`@onwheel` 需改为显式按钮/触摸手势（WXML 无 wheel 事件，v0.14 显式诊断），`@ondblclick` 已由 v0.14 double-tap lowering 支持。");
            sb.AppendLine();
        }
        else if (hasExternalCore || f.OnWheelEvents > 0 || f.ChartReferences > 0)
        {
            sb.AppendLine("### 补充建议");
            sb.AppendLine();
            if (hasExternalCore)
            {
                sb.AppendLine("- 复制缺失的 Core 源码到 `logic/` 并加入 `awa2wx.json` 的 `csharp.sources`，为反射/IO 等子集外能力提供最小桩，并添加最小页面/控制器验证编译（可参考 `samples/awalens-store-mini` 模式）。");
            }
            if (f.ChartReferences > 0)
            {
                sb.AppendLine("- `<PieChart>/<LineChart>/<BarChart>` 已在 v0.14 自动降级为 `awa-chart`（多序列/环形等）；其它图表类型或完整 Charts 交互需适配为内建 `<Chart>` 或等待 Issue #5；`@ondblclick` 已自动支持，`@onwheel` 需改显式按钮/触摸手势。");
            }
            if (f.OnWheelEvents > 0)
            {
                sb.AppendLine("- 将 `@onwheel` 替换为显式按钮/触摸手势（WXML 没有滚轮事件，v0.14 会直接报错）。");
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static bool IsAwaLensImport(ImportResult result)
    {
        return ProjectImporter.IsAwaLensLike(result.Features, result.ExternalCoreProjects)
            || result.LogicFiles.Any(f => Path.GetFileName(f.RelativePath).StartsWith("LensStore", StringComparison.OrdinalIgnoreCase));
    }

    private static string EscapeCell(string text)
    {
        return text.Replace("\r", " ").Replace("\n", " ").Replace("|", "\\|");
    }
}
