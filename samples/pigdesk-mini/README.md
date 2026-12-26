# PigDesk（猪事办）小程序移植 · `samples/pigdesk-mini`

把 [1don-ljy/PigDesk](https://github.com/1don-ljy/PigDesk)（提交 `ed477a2`，胖猪手机版/手机端 `src/Mobile` + 共用 `src/Core` + `Assets/`）用 **awa2wx** 编译为一个可直接在微信开发者工具打开的单页小程序。

> 源码与素材来源见根目录 `THIRD-PARTY-NOTICES.md`。上游仓库未附独立 LICENSE 文件，这里仅作本地学习/演示移植。

## 为什么不是直接 `awa2wx import`？

- PigDesk 使用 **AwAUI 0.3.8 / AwA.Arc 0.4** 的 C# fluent UI（`Hall.cs`、`PhoneDesk.cs` 中以 `new Div{...}`、`AwA.Arc.Button/Input/ToggleGroup` 等在 C# 中构造全部界面），并非 `.awaui` 模板为主；`awa2wx import` 会如实报告 `@code`/`TemplateCSharp`、`<Svg>`、`Platform.*` 与 C# 编译 blocker（见 `artifacts/import-pigdesk/IMPORT_REPORT.md`）。
- 小程序没有桌面透明窗口、托盘、悬浮桌宠、原生文件选择器或后台常驻，因此本示例按 PigDesk **手机端**交互移植界面与业务规则，复用上游 SVG 插图（24 个根素材 + 9 个部门图标 + 13 个菜品图，共 46 个）与 `Mobile.css` 视觉语言，并针对 WXML/WXSS 重写样式。
- 业务规则（选餐复议、金额/日期校验、周/月/年统计与同比、年度报告、专注/摸鱼/睡务状态机、猪猪养成/成就/猪币、本地持久化）在 `logic/PigModels.cs`、`logic/DeskPage.cs` 中按 awa2wx C# 子集移植，并保留自动回归；旧版 `prototype.json` 由 `logic/PigImport.cs` 迁移。

## 文件结构

```
samples/pigdesk-mini/
  awa2wx.json             # 单页 desk + C# component + csharpTemplates + pageWxss + assets + target/capabilities
  pages/Desk.awaui        # 583 个元素、38 @if、18 @foreach、106 个事件（五页签 + 底部弹层）
  logic/PigModels.cs      # 数据模型与纯业务规则（Item/MealApproval/Spending/AnnualReport/SleepRules/PigProfile…）
  logic/PigImport.cs      # PigDesk 旧版 prototype.json DTO 与迁移转换（JsonSerializer）
  logic/DeskPage.cs       # 页面状态、事件处理、计时调度、存储编解码、视图模型、导出/迁移
  styles/desk.wxss        # 手机端样式（自 Mobile.css 移植并按 WXSS 适配，含深色/减少动效）
  assets/                 # PigDesk Assets/ 的 SVG（由 awa2wx assets 配置复制到 miniprogram 与 preview）
  verify.js               # 生成代码的 Node 端到端回归（约 600 行断言）
```

## 已实现功能

| 模块 | 内容 |
| --- | --- |
| 大厅 | 猪主任抽菜批复、最近回执、专注/摸鱼快捷读数、今日支出与金额遮罩、我的菜单/睡务快捷入口 |
| 干饭审批处 | 自定义菜单（添加 1–14 字、去重、整理删除、至少保留一道）、随机选餐、避开上一道、申请复议、就寝/午休前互斥、`就吃这个` / `去记账` 带入批文 |
| 财政管理处 | 周/月/年账本切换与前后翻页、每日/每周柱状图（可点选筛选明细）、5 类支出占比条、分类金额与占比、分页加载；记账数字键盘（最多 6 位整数 + 2 位小数）、金额/日期/分类/用途校验、补记、更正、删除（二次确认）；餐费关联批文回看 |
| 时间管理处 | 专注 15/25/45 分钟与自定义事项（≤24 字）、暂停/继续/放弃/完成自动归档；摸鱼时薪 0–999999 元（≤2 位小数、留空只计时）、暂停/结算、按时薪×有效整秒估算（四舍五入到分，不计入账本）；计时状态写入书签，退出/重进页面按墙钟恢复并补算经过时间 |
| 睡务管理处 | 夜间睡眠/午休登记、10/20/30 分钟午休预设、到点页面提示 + 震动（`Notify` 开关）、起床确认（入睡/起床时间可改）、撤销登记、补记、重叠/时长/未来时间/分钟精度校验、编辑已有睡眠回执、就寝提醒时间与开关 |
| 猪猪养成处 | 摸头/喂食（3 猪币，饱食度每整小时 -3、满 100 拒绝）、经验与等级（每 80 经验升级）、称号、6 项成就（每日任务印章去重 + 首次解锁奖励 5 猪币）、改名（1–6 字）、猪币/饱食度/等级条 |
| 我的 | 会员证卡面（SVG 插图/印章/条码）、改昵称（1–10 字）、综合档案室（按类型筛选 + 分页）、年度趣味报告（年份切换、称号、金额遮罩）、偏好设置（隐藏金额、避开重复菜、深色外观、减少动效、办事气泡、专注/午休提醒、每日就寝提醒 + 时间设置） |
| 回执 | 弹层签章回执（批文/账单/睡眠/专注/摸鱼）、前后弹层返回栈、删除确认、**保存图片**（Canvas 2D 纸面卡片 PNG）；金额随「隐藏大厅金额」偏好遮罩 |
| 导出与迁移 | 会员证/年度报告保存图片；存档文本复制到剪贴板、从剪贴板导入、经 `Wx.ChooseTextFile` 从聊天文件导入 `PIGDESK1` 备份；支持迁移 PigDesk 桌面/Android `prototype.json`（菜单/记录/睡务/猪猪/设置/计时书签） |
| 持久化 | `Wx.SetStorage/GetStorage` 单键 `pigdesk-mini.v1`（自定义转义文本格式），保存菜单/记录/猪猪成长/印章/设置/睡眠申请/计时书签；损坏或非法存档回退/拒绝并提示 |

## 为移植补齐的 awa2wx 能力

- `awa2wx.json` 新增 **`assets`** 配置：静态文件/目录原样复制到 `miniprogram/` 与 `preview/`（前置校验越界/冲突）。
- **平台能力适配（v0.9）**：`target`/`capabilities` 配置 → `capabilities.json` + `REPORT.md` 能力报告；`Capabilities.Supports` 编译期折叠并裁剪分支；`Platform.SetFloatingPet/SetTray/NotifyBackground` 编译期拒绝；`Wx.ExportCardPng / NotifyForeground / RequestSubscribeMessage / ChooseTextFile` 桥接（详见 `docs/capabilities.md`）。
- C#：`Guid`（`NewGuid/Parse/TryParse/Empty/ToString`）、`DateTime.Now/Today` 本地时区墙钟、`0.##` 可选小数与 `00` 补零数值格式、`AwAUI.UI.Component.Invalidate()`（后台计时异步回调刷新视图）、裸 `catch (Exception)` 生成修复；旧存档迁移使用 `JsonSerializer.Deserialize<LegacyClub>`。
- 预览：`wxml-shim` 正确渲染 `<image>` / `scroll-view`（`scroll-y/scroll-x`）；`ToPreviewCss` 将 WXSS 类型选择器 `view/text/image/scroll-view` 映射到预览 DOM。
- 详见 `docs/capabilities.md`、`docs/csharp-subset.md`、`docs/configuration.md`、`docs/roadmap.md`。

## 构建与验证

```powershell
# 构建小程序 + 浏览器预览
dotnet run --project src/Awa2Wx.Cli -c Release -- build samples/pigdesk-mini --out artifacts/pigdesk

# Node 端到端回归（虚拟时钟驱动生成页面代码）
node samples/pigdesk-mini/verify.js artifacts/pigdesk/miniprogram

# 浏览器预览（生成的 index.html 可点开；或用静态服务器）
dotnet run --project src/Awa2Wx.Cli -c Release -- serve artifacts/pigdesk --port 5173
```

本次实测：

- `verify.js` 全绿：初始状态 → 菜单增删/复议/拒绝重复 → 批文归档 → 带入记账/键盘/校验 → 账本周月年/分类/编辑/删除/导出回执 → 专注暂停/恢复/完成/放弃 → 摸鱼暂停/估算/结算 → 跨重启计时书签 → 午休到点前台提醒/起床确认/更正/撤销/补记与重叠校验 → 猪猪养成升级/成就/喂食边界 → 会员与偏好/改名/就寝时间 → 年度报告 → 保存图片（回执/会员证/年报）→ 剪贴板/文件备份恢复 → PigDesk `prototype.json` 迁移 → 非法/损坏存档处理。
- `capabilities.json` 列出 5 个支持能力、3 个不可用能力与 8 条实际桥接调用位置；`awa2wx build --strict` 同样通过（无配置警告）。
- 浏览器预览（无头 Chrome + CDP，430×900）：真实点击走通菜单加菜 → 抽菜批文 → 去记账 → 键盘输入 → 入账回执 → 账本 → 专注/养成/我的 → 档案室筛选 → 回执查看 → 睡眠弹层；17 张 SVG 图片全部加载、无 JS 异常、无横向溢出，13 张截图见 `artifacts/pigdesk/screenshots/`（已忽略，不提交仓库）。
- 微信开发者工具模拟器（`miniprogram-automator`；有效测试 AppID 仅在本机通过 `--appid` 传入，不写入仓库）：真实点击走通大厅 → 选餐批文 → 带入记账（键盘输入 `18.8`、购物分类）→ 入账回执 → 账本 → 专注/养成（摸头）/我的 → 会员证图片导出（真实离屏 Canvas 绘制与临时文件生成；首次相册授权弹窗无法被自动化点击，仅在该场景中临时隔离 `saveImageToPhotosAlbum`）→ 综合档案室/回执 → 睡务弹层；**0 异常 / 0 控制台日志**，11 张截图见 `artifacts/pigdesk-devtools/screenshots/`（已忽略，不提交仓库）。复现命令见 `tools/devtools-verify/README.md` 的 `pigdesk` 场景。

## 未移植的 PigDesk 能力（平台边界）

- Android 悬浮桌宠/快捷扇区、桌面透明窗口、托盘图标、单实例唤回、系统级后台通知（小程序仅前台提示 + 震动 + 可选订阅消息模板）、透明窗口输入区域——已在 capability profile 中标为 `rejected`，相关 `Platform.*` 调用编译期报错。
- 原生文件选择器/旧存档自动读取：改为 `Wx.ChooseTextFile` 选择聊天文件或剪贴板导入，支持 `PIGDESK1` 备份与旧版 `prototype.json` 迁移；不自动扫描本机 `%LOCALAPPDATA%`。
- 原桌面/Android 工程的 C# fluent/AwA.Arc UI 源码自动整页转换（需改写为 `.awaui` + awa2wx C# 子集或自定义组件，手工映射表见 `docs/capabilities.md`）。
- 与 AwAUI 原生渲染逐像素一致（保留设计语言与 PigDesk SVG 素材，布局按 WXSS 重写；导出 PNG 为统一纸面卡片绘制，非 WXML 像素截图）。
