# WeChat DevTools 模拟器验证（可选）

这是可选的 **真实微信开发者工具** 验证脚本（Linux CI 无法运行 DevTools，所以不放进 `dotnet test` / CI）。它通过官方 `miniprogram-automator` 连接开发者工具自动化端口，检查页面加载、真实点击/输入、控制台异常，并保存模拟器截图。

## 前置条件

1. 安装微信开发者工具（Windows / macOS），并在 设置 → 安全设置 中：
   - 打开 **服务端口**
   - 配置 **CLI token**
2. 安装 Node.js 18+ 和本目录依赖：

```powershell
cd tools/devtools-verify
npm install
```

3. 先生成带有效测试 AppID 的示例小程序工程（CLI 不接受 `touristappid`）：

```powershell
# 仓库根目录（示例可替换为 samples/pigdesk-mini 等）
dotnet run --project src/Awa2Wx.Cli -- build samples/awalens-mini --out dist/awalens-mini --appid wx你的测试AppID
```

## 运行

终端 1 —— 打开项目并启动自动化端点（保持该进程 / IDE 运行）：

```powershell
cli.bat auto --project "F:\gitlab\awa2wx\dist\awalens-mini\miniprogram" --auto-port 9424 --token <你的 token> --lang zh
```

终端 2 —— 运行验证脚本：

```powershell
cd tools/devtools-verify

# AwaLens 示例：Tab 切换、输入“华东”搜索、切换 SaaS 示例、深色主题
node verify.mjs --ws ws://127.0.0.1:9424 --scenario awalens --out ../../artifacts/devtools

# C# → JS 示例（Todo）：输入添加、切换完成、筛选
node verify.mjs --ws ws://127.0.0.1:9424 --scenario todo --out ../../artifacts/devtools-todo

# @code + 模板表达式示例（notes-mini）：输入添加（Regex/TryParse）、异步 Toggle、筛选 chip
node verify.mjs --ws ws://127.0.0.1:9424 --scenario notes --out ../../artifacts/devtools-notes

# PigDesk 完整移植（pigdesk-mini）：选餐批文 → 记账 → 账本 → 页签 → 会员证 PNG 导出 → 档案/回执 → 睡务
node verify.mjs --ws ws://127.0.0.1:9424 --scenario pigdesk --out ../../artifacts/devtools-pigdesk

# 任意项目：只检查页面加载、打印 data 字段、截图、收集异常
node verify.mjs --ws ws://127.0.0.1:9424 --scenario basic --out ../../artifacts/devtools
```

通过时输出 `OK devtools-verify ...`；有 JS 异常或断言失败则退出码非 0。

> 说明：Windows 下 Node 直接 spawn `cli.bat` 有兼容问题（且依赖 token/IDE 交互），所以脚本采用「手工 `cli.bat auto` 启动 + 连接 ws 端点」的两步式流程，不存储任何 token 或 AppID。
>
> 验证完成后，在终端 1 按 Ctrl+C 或执行 `cli.bat quit --token <token>` 关闭开发者工具。
