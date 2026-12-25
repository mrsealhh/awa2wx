# 参与贡献 awa2wx

> 首次参与 / AI Agent 请先读 **[AGENTS.md](AGENTS.md)**（架构地图、命令、改动指南、陷阱与边界）；本文说明社区协作流程与贡献方向。

感谢愿意一起把 AwAUI → 微信小程序这条路走通。awa2wx 是一个**实验性、边界清晰**的编译器：先把声明式 UI 与 C# 子集稳定编译到小程序，再通过社区逐步补齐组件、Canvas 与 DevTools 工具链。

## 本地复现（提交前必跑）

```powershell
# 一键：restore → build → test → pack → build samples → node 逻辑回归
./scripts/verify.ps1
```

```bash
# Linux / macOS / Git Bash
sh scripts/verify.sh
```

本地交互调试：

```powershell
# 生成示例并启动浏览器预览 http://127.0.0.1:5173/
./scripts/dev.ps1 -Project samples/awalens-mini -Port 5173 -Open

# 新建自己的最小项目
dotnet run --project src/Awa2Wx.Cli -- init my-app
dotnet run --project src/Awa2Wx.Cli -- dev my-app --port 5174 --open
```

微信开发者工具验证（可选但推荐，见 `tools/devtools-verify/README.md`）：

```powershell
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --out dist/awalens-mini --appid wx你的测试AppID
cli.bat auto --project dist/awalens-mini/miniprogram --auto-port 9424 --token <token>
cd tools/devtools-verify; npm install; node verify.mjs --ws ws://127.0.0.1:9424 --scenario awalens --out ../../artifacts/devtools
```

> 绝不要把 CLI token、AppID 之外的密钥或本机绝对路径提交进仓库；`devtools-verify` 只接受 `--ws` 与 `--out`，不读取任何凭据文件。

## 代码地图

- `src/Awa2Wx.Core/AwauiParser.cs`：`.awaui` 子集解析（标签、属性、`@if/@foreach`、插值、注释）
- `src/Awa2Wx.Core/Expr.cs`：表达式黑名单 / 赋值校验 / 事件参数切分
- `src/Awa2Wx.Core/WxmlEmitter.cs`：AST → WXML（标签映射、`span` 降级、AppIcon、事件、`wx:key`）
- `src/Awa2Wx.Core/CssTools.cs`：Token 抽取（全自定义属性规则）、可达共享规则、keyframes、预览 CSS 转换
- `src/Awa2Wx.Core/CSharp/`：**C# → JS 编译器**（Roslyn 前端、类型/语句/表达式发射、元数据）
- `src/Awa2Wx.Core/Templates/csharp-runtime.js`：C# 运行时（List/Dictionary/LINQ/字符串/`createPage`）
- `src/Awa2Wx.Core/Awa2WxCompiler.cs`：配置校验、C# 编译编排、两阶段构建、预览打包、报告
- `src/Awa2Wx.Core/Scaffolding.cs`：`awa2wx init` 模板
- `src/Awa2Wx.Core/IconLibrary.cs`：CSS mask 图标集
- `src/Awa2Wx.Cli/Program.cs`：`build / dev / serve / init / analyze`
- `src/Awa2Wx.Cli/PreviewServer.cs`：零依赖静态预览服务器
- `samples/awalens-mini/`：真实 AwaLens 示例；`samples/hello-mini/`：最小 starter
- `samples/todo-mini/`：C# → JS 示例（无手写 JS behavior）
- `samples/awalens-mini/`：AwaLens 示例，已切换为 `OverviewPage.cs` + `LensModels.cs` + `SnapshotData.cs` 编译驱动（无 JS behavior/runtime/data）
- `tools/snapshot-to-cs/snapshot_to_csharp.py`：AwaLens 快照 → 强类型 C# 数据生成器
- `tools/devtools-verify/`：可选的微信开发者工具自动化脚本（`basic` / `awalens` / `todo`）
- `docs/csharp-subset.md`：C# 支持范围、语义差异与限制（扩展 C# 子集前必读）

## 贡献原则

1. **明确报错优于沉默降级**：不支持的语法/能力必须抛出 `CompileException`；不要假装兼容完整 C#。
2. **本地可复现**：每个功能/修复附带测试或示例回归；提交前跑 `scripts/verify.ps1|sh`。
3. **依赖边界**：`Awa2Wx.Core` 只依赖 BCL + `Microsoft.CodeAnalysis.CSharp`（C#→JS 前端）；CLI 仅依赖 Core；`miniprogram-automator` 只能作为可选开发工具依赖。
4. **文档同步**：修改配置/子集/边界时同步 `README.md`、`docs/configuration.md`、`docs/supported-subset.md`。
5. **控制范围**：欢迎先开 Issue 对齐设计；大改动请拆分为可独立评审的小 PR。

## 适合社区上手的方向（Good First Issues）

- 补充 `IconLibrary` 图标 / 为图标名加编译期校验
- 增加更多 `.awaui` 标签映射（`textarea`、`label`、`swiper`、`picker` 等）及测试
- 把 `CssTools` 的顶层规则解析从简单扫描升级为完整嵌套规则/媒体查询支持
- 从 C# 源码/运行时数据自动推导动态 class，减少手工 `extraClasses`
- 预览器增强：更多 WXML 事件、`wx:model`、多主题切换、错误浮层
- C# → JS 扩展：`@code` 块与模板 C# 表达式（Issue #10）、更多 BCL（Issue #9）、泛型/重载/接口（Issue #11）
- 用同一段 C# 补充更多 .NET 与 JS 结果一致性测试（字符串格式、LINQ、数值边界）
- `samples/` 增加真实小项目（Dashboard、表单流、API 对接）作为示例集
- 文档翻译（English）与快速上手视频/GIF

完整规划见 [`docs/roadmap.md`](docs/roadmap.md)。也欢迎直接认领已有 Issue。

## 提交 PR

- 标题建议：`feat: ...` / `fix: ...` / `docs: ...` / `test: ...`
- 说明动机、行为变化、验证命令与结果；如改变生成物，附上示例构建差异
- 涉及新语法时，同时更新 `docs/supported-subset.md` 和测试

## 行为准则

保持友善、就事论事；不攻击个人、不做无关推广。维护者会以技术可行性与路线一致性为准决定是否合并。
