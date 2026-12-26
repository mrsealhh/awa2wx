# 平台能力适配（Capability Adaptation）

awa2wx 的目标是把 AwAUI/AwA.Arc 项目编译到微信小程序；对桌面/Android 专属能力，不做“静默空实现”，而是用**能力清单 + 编译期折叠/拒绝 + 运行时桥接**显式适配。

## 1. 配置：`target` 与 `capabilities`

```json
{
  "name": "pigdesk-mini",
  "target": "wechat",
  "capabilities": {
    "floatingWindow": false,
    "tray": false,
    "backgroundNotify": false,
    "foregroundNotify": true,
    "subscribeMessage": true,
    "exportImage": true,
    "importFile": true,
    "storage": true
  }
}
```

| 能力 id | 微信小程序默认 | 可配置 | 处理策略 |
| --- | --- | --- | --- |
| `floatingWindow` | `false` | 否 | **rejected**：跨应用悬浮桌宠/透明窗口不存在；引用 `Platform.SetFloatingPet` 编译期报错，建议改用应用内养成页/浮层 |
| `tray` | `false` | 否 | **rejected**：托盘/单实例不存在；引用 `Platform.SetTray` 编译期报错 |
| `backgroundNotify` | `false` | 否 | **rejected**：关闭小程序后的后台常驻通知不存在；`Platform.NotifyBackground` 编译期报错，建议前台提醒 + 订阅消息 |
| `foregroundNotify` | `true` | 是 | **mapped**：`Wx.NotifyForeground` → `wx.showToast` + `wx.vibrateShort` |
| `subscribeMessage` | `true` | 是 | **mapped**：`Wx.RequestSubscribeMessage` → `wx.requestSubscribeMessage`（需在微信后台配置真实模板 ID） |
| `exportImage` | `true` | 是 | **mapped**：`Wx.ExportCardPng` → offscreen Canvas 2D → `canvasToTempFilePath` → `saveImageToPhotosAlbum` |
| `importFile` | `true` | 是 | **mapped**：`Wx.ChooseTextFile` → `wx.chooseMessageFile` + `FileSystemManager.readFile` |
| `storage` | `true` | 是 | **mapped**：`Wx.SetStorage/GetStorage/RemoveStorage` → `wx.*Storage` |

- 支持的能力可在 `capabilities` 中设为 `false` 关闭；关闭后调用对应桥接会在**编译期**报错。
- 不可用的能力不能设为 `true`：会产生 `capabilities.<id>` 配置警告；`--strict` 下直接构建失败。
- 未知能力 key 产生 `capabilities.<key>` 警告；未知 `target` 直接报错（当前支持 `wechat`）。
- 配置警告同时出现在 `awa2wx inspect`、`REPORT.md` 的 `Config warnings` 与 `--strict` 错误中。

## 2. 编译产物：`capabilities.json` 与 `REPORT.md`

每次构建都会写出 `miniprogram/capabilities.json`（预览目录同步一份），记录：

```json
{
  "target": "wechat",
  "capabilities": { "floatingWindow": false, "exportImage": true },
  "definitions": [{ "Id": "exportImage", "State": "mapped", "Summary": "...", "Replacement": "..." }],
  "usages": [
    {
      "capability": "exportImage",
      "api": "Wx.ExportCardPng",
      "status": "mapped",
      "location": "logic/DeskPage.cs:2778",
      "detail": "Wx.ExportCardPng -> offscreen canvas + saveImageToPhotosAlbum ..."
    }
  ],
  "summary": { "supported": 5, "unavailable": 3, "mappedUsages": 8, "queries": 0 }
}
```

`REPORT.md` 同步生成 `## Capabilities (wechat)` 小节：能力状态表 + 实际用到的桥接/查询位置。

## 3. C# API 与编译期行为

### 3.1 条件能力查询（编译期折叠）

```csharp
if (Awa2Wx.Capabilities.Supports("floatingWindow"))
{
    Awa2Wx.Platform.SetFloatingPet(true); // 条件为 false：整个分支不会发射，也不会触发拒绝
}
else
{
    Hint("小程序内使用应用内养成页与猪猪互动。");
}
```

- `Capabilities.Supports("id")` 必须是字符串字面量；编译期替换为 `true/false` 并记录一条 `query` usage。
- `if (Capabilities.Supports(...))`、`!Capabilities.Supports(...)` 与三元表达式会在发射阶段按结果裁剪不可达分支；被裁剪的不可用 API 不会导致构建失败。
- 未知能力 id 在编译期报错并列出全部合法 id。

### 3.2 不可用平台 API（编译期拒绝）

```csharp
Awa2Wx.Platform.SetFloatingPet(true);                 // floatingWindow
Awa2Wx.Platform.SetTray(true);                        // tray
await Awa2Wx.Platform.NotifyBackground("标题", "内容"); // backgroundNotify
```

错误示例：

```text
Capability 'floatingWindow' is not available for target 'wechat' at logic/PhoneDesk.cs:42: Platform.SetFloatingPet. Use an in-app pet page or overlay instead; mini programs cannot float above other apps.
```

错误信息包含能力 id、目标平台、`文件:行号` 以及替代建议。

### 3.3 可映射运行期桥接

```csharp
using Awa2Wx;

// 前台提醒（运行期间）
await Wx.NotifyForeground("午休时间到", "醒来后请确认。");

// 订阅消息授权（需真实模板 ID；未授权/无 wx 返回 false）
bool accepted = await Wx.RequestSubscribeMessage("你的模板ID");

// 导出 PNG 卡片：返回文件路径（微信）、PNG data URL（浏览器）或 SVG data URL（Node/无 Canvas）
string path = await Wx.ExportCardPng(
    "签章回执", "财政管理处 · 2026-12-26 09:30",
    "事项：买苹果\n结果：¥ 18.80", "pigdesk-receipt.png", true);

// 从微信聊天文件选择文本（如存档）；返回文件文本，取消/失败返回 ""
string text = await Wx.ChooseTextFile("txt,json,save");
```

| API | 微信小程序 | 浏览器预览 | Node/无 wx 降级 |
| --- | --- | --- | --- |
| `Wx.NotifyForeground(title, content)` | `wx.showToast` + `wx.vibrateShort` | 同微信降级（resolve `true`） | resolve `true` |
| `Wx.RequestSubscribeMessage(templateId)` | `wx.requestSubscribeMessage`，返回 `accept` 布尔 | `false` | `false` |
| `Wx.ExportCardPng(title, subtitle, body, fileName, saveToAlbum)` | `wx.createOffscreenCanvas({type:'2d'})` 绘制纸面卡片 → `wx.canvasToTempFilePath` → 可选 `wx.saveImageToPhotosAlbum`，返回临时路径 | Canvas 2D → `toDataURL('image/png')`，`saveToAlbum=true` 时触发 `<a download>` | 生成含标题/副标题/换行正文的 SVG data URL |
| `Wx.ChooseTextFile(extensionsCsv)` | `wx.chooseMessageFile` + `FileSystemManager.readFile(encoding:'utf8')` | `<input type=file>` + `FileReader.readAsText` | 返回 `""` |

说明：

- `ExportCardPng` 是**统一纸面卡片渲染**（标题/副标题/虚线/正文自动换行/红章装饰），不是 WXML DOM 截图；复杂自定义版式需在业务侧扩展绘制器。
- `RequestSubscribeMessage` 需要小程序后台配置的真实模板 ID；没有模板 ID 时不要调用或按能力关闭。
- 所有这些调用都会被记录到 `capabilities.json` 的 `usages`；关闭对应能力后调用会得到带位置的 `CompileException`。
- 非阻塞/普通 `Wx.ShowToast/ShowModal/SetStorage/GetStorage/...` 继续沿用原桥接；`SetStorage/GetStorage/RemoveStorage` 同时受 `storage` 能力控制。

## 4. PigDesk 小程序落地示例

`samples/pigdesk-mini` 已接入：

- 能力配置：`floatingWindow/tray/backgroundNotify=false`，其余桥接开启；`capabilities.json` 可见 8 条 mapped 使用记录。
- 睡眠到点/就寝提醒改走 `Wx.NotifyForeground`（前台提示 + 页面通知条 + 震动），不承诺退出小程序后提醒。
- 回执、会员证、年度报告支持 **保存图片**：`ExportReceiptAsync / ExportMemberCardAsync / ExportAnnualAsync` → `Wx.ExportCardPng`。
- 存档迁移：`logic/PigImport.cs` 用 `JsonSerializer.Deserialize<LegacyClub>` 解析桌面/Android `prototype.json`，把菜单、记录、睡务、猪猪养成、设置、计时书签转换为小程序模型；Mine 页支持剪贴板导入/导出与 `Wx.ChooseTextFile` 文件导入（`PIGDESK1` 备份或旧版 `prototype.json`）。
- 不可用能力在 UI 中明确说明（“小程序内不支持跨应用悬浮桌宠”），无假开关。

## 5. AwA.Arc / AwAUI fluent 控件与显式边界

编译器当前**不**自动把 C# fluent UI（`new Div { ... }`、`AwA.Arc.Button` 等）翻译成 WXML；这类界面仍需移植为 `.awaui` 标记或自定义组件。推荐映射：

| AwA.Arc / AwAUI | 小程序写法 |
| --- | --- |
| `AwA.Arc.Button` / `ButtonStyle` | `<div class="tap action primary|tonal|plain|outlined">` 或自定义组件 |
| `AwA.Arc.Input` / `FormField` | `<input class="field" value="..." @oninput="...">` |
| `AwA.Arc.ToggleGroup` | 一组 `.segment > .option.chosen`（`@foreach` + 选中 class） |
| `AwA.Arc.Switch` | 自定义 `.switch/.knob` 行 + 点击切换 |
| `AwA.Arc.Progress` | CSS 进度条或 `<Chart Kind="bar">` 数据驱动 |
| `Switch` / 弹层 / `WindowManager` | 页面级 `@if (HasSheet)` 条件弹层；窗口/托盘/悬浮能力见上表 |
| `State<T>` / `Component` 自动订阅 | `@code` / 部分类 `AwAUI.UI.Component` + 显式 `Invalidate()`（或模板 `@code` 表达式） |

此类 C# fluent 页面在 `awa2wx import` 报告中会被标为 blocker；`docs/import.md` 的 gap 表与 capability 报告会提示手工迁移。
