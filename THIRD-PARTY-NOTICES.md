# Third-party notices / 第三方组件说明

`awa2wx` 自身代码以 MIT License 发布（见 `LICENSE`）。以下内容来自第三方或以第三方为参考：

| 组件 / 内容 | 来源 | 许可 | 用途 |
| --- | --- | --- | --- |
| **AwaLens** 示例数据、样式表与页面结构 | <https://github.com/mrsealhh/awa-lens> | MIT | `samples/awalens-mini/` 中的 `styles/app.css`、改编的 `pages/Overview.awaui`、`logic/SnapshotData.cs`（由 AwaLens.Core 示例集生成）与界面设计语言 |
| **AwaLens.Core 源码副本（未修改）** | <https://github.com/mrsealhh/awa-lens>（commit `0744bff2ccee1da334dd51e5c79a1b310fc5b189`） | MIT（许可全文见 `samples/awalens-logic-mini/logic/AwaLens/LICENSE`） | `samples/awalens-logic-mini/logic/AwaLens/Core/` 下 11 个字节级未修改的 C# 源文件与内嵌于 `logic/AwaLensSamples.cs` 的上游 `orders.csv`/`saas.csv` 示例数据；文件清单与 SHA-256 见 `samples/awalens-logic-mini/logic/UPSTREAM.md` |
| **AwaLens LensStore 源码副本（未修改）** | <https://github.com/mrsealhh/awa-lens>（commit `0744bff2ccee1da334dd51e5c79a1b310fc5b189`） | MIT（许可全文见 `samples/awalens-store-mini/logic/AwaLens/LICENSE`） | `samples/awalens-store-mini/logic/AwaLens/LensStore.cs`、`LensStore.Trend.cs` 与 `Core/` 下 11 个字节级未修改的 C# 源文件（`logic/StubWorkbook.cs` 为工作簿解析桩）；文件清单与 SHA-256 见 `samples/awalens-store-mini/logic/UPSTREAM.md` |
| **AwaLens FilterBar 组件副本（未修改）** | <https://github.com/mrsealhh/awa-lens>（commit `0744bff2ccee1da334dd51e5c79a1b310fc5b189`） | MIT（许可全文见 `samples/awalens-store-mini/logic/AwaLens/LICENSE`） | `samples/awalens-store-mini/components/FilterBar.awaui` 为真实上游 FilterBar 组件标记与 `@code` 的字节级未修改副本（SHA-256 `5EA6889C569FEC5546828D73541CBDABDA862D018E2BBDAE8DFAFF0C0CDA25C1`，见该示例 `logic/UPSTREAM.md`） |
| **AwAUI** | <https://github.com/AwAUI/AwAUI> | 遵循 AwAUI 官方仓库许可 | `.awaui` 语法、设计 Token 命名与组件写法来源；本项目不包含 AwAUI 运行时 |
| **PigDesk（猪事办）** | <https://github.com/1don-ljy/PigDesk>（移植基于提交 `ed477a2`） | 上游仓库未附独立 LICENSE 文件；仅作本地学习/演示移植，版权归原作者 | `samples/pigdesk-mini/` 的 SVG 资源（`assets/`，取自上游 `Assets/`）与业务规则/界面布局移植（`logic/`、`pages/Desk.awaui`、`styles/desk.wxss`） |
| **Lucide** 图标造型参考 | <https://lucide.dev> | ISC License | `src/Awa2Wx.Core/IconLibrary.cs` 中 CSS mask 图标路径的造型参考（手写 SVG 路径，未打包图标字体或图标资源包） |
| **xUnit** / `xunit.runner.visualstudio` / `Microsoft.NET.Test.Sdk` | NuGet | Apache-2.0 / MIT | 仅开发/测试期使用 |
| **miniprogram-automator**（未随仓库分发） | 微信官方 npm 包 | 遵循官方许可 | 路线验证阶段在本地连接开发者工具自动化端口进行模拟器点击/输入测试 |
| **微信开发者工具** | 腾讯 | 腾讯软件许可 | 真实验证环境（模拟器） |

Lucide ISC 许可要点：允许为任何目的使用、复制、修改和/或分发本软件，前提是在所有副本中保留版权声明与本许可声明；软件按“原样”提供，不附带任何明示或暗示担保。完整条款见 <https://github.com/lucide-icons/lucide/blob/main/LICENSE>。

DevTools 模拟器截图由 `tools/devtools-verify` 在本地生成到 `artifacts/`（已忽略，不提交）；示例数据为虚构数据，不含真实用户信息。
