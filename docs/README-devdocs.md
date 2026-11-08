# Windows Clipboard Clothesline — AI Agent 开发文档包

> 工作名称：Windows Clipboard Clothesline（正式产品名待定）
> 产品目标：Windows 原生、轻量、隐私优先的剪贴板晾衣绳。
> 技术基线：C# / WPF / .NET 10 LTS / Win32 / SQLite。
> 文档版本：1.0 · 2026-11-06

这是一套供 Claude Code、Codex 等能读取和修改本地仓库的 AI Agent 执行的工程规格，不是泛化创意说明。它固定产品范围、架构、Windows API、剪贴板隐私规则、数据模型、UI、测试、构建发布和 Agent 工作纪律。

项目应当**独立实现**，不复制 ClipLine、ClipBoardLine、Snapline 或 Clothesline 的源代码、图标、品牌名称及截图素材。竞品仓库只用于理解交互与系统边界。

## 文档阅读顺序

| 顺序 | 文档 | 用途 |
|---|---|---|
| 1 | `docs/00-audit-and-baseline.md` | 原始 ClipLine 和 Windows 竞品静态源码审计 |
| 2 | `docs/01-product-requirements.md` | 产品目标、MVP 范围、行为验收 |
| 3 | `docs/02-architecture.md` | solution、模块边界、依赖方向、线程模型 |
| 4 | `docs/03-windows-native-contracts.md` | Win32 剪贴板、窗口、快捷键、拖拽与 DPI 契约 |
| 5 | `docs/04-clipboard-data-policy.md` | 格式准入、隐私检查、限制、分类和日志规则 |
| 6 | `docs/05-storage-model.md` | SQLite、payload 文件、迁移、淘汰与崩溃恢复 |
| 7 | `docs/06-ui-ux.md` | 晾衣绳视觉、卡片、动效、可访问性 |
| 8 | `docs/07-implementation-roadmap.md` | 按可运行垂直切片逐步开发 |
| 9 | `docs/08-testing-acceptance.md` | 单测、集成测试、真实 Windows 验收 |
| 10 | `docs/09-build-release.md` | 构建、便携发布、安装包和发布检查 |
| 11 | `docs/10-agent-operating-rules.md` | Agent 纪律、小步提交、上下文快照和安全边界 |
| 12 | `docs/11-decisions-and-open-questions.md` | 架构决策和未决事项 |
| 13 | `docs/12-reference-links.md` | 原项目、竞品与官方 API 参考 |
| 14 | `docs/13-local-environment-setup.md` | Windows 版本检查及磁盘空间建议 |
| 15 | `prompts/GOAL_PROMPT.md` | 可直接复制给 Goal 模式的简短总控提示词 |
| 16 | `prompts/START_HERE.md` | 启动流程与首次 Agent 指令 |

## 产品定义

把用户最近复制的文本、链接、图片和文件变成可视化卡片，挂在 Windows 桌面顶部的晾衣绳上；用户按快捷键即可查看、搜索、复制和管理，数据完全保存在本机。

## 技术基线

- Target Framework：`net10.0-windows`
- UI：WPF / XAML
- Native integration：P/Invoke、HWND、Win32 clipboard listener、global hotkey、Shell OLE drag-and-drop
- Storage：SQLite（`Microsoft.Data.Sqlite`）+ 本地 payload 文件目录
- Tests：xUnit；Windows 原生行为需真实 Windows 桌面会话验收
- Package：先交付 x64 self-contained portable folder/ZIP；稳定后再加入安装器
- 默认不联网、不上传、不做云同步、不接入遥测

**环境提示：** .NET 10 的 Windows 支持矩阵需以实际开发日期的 Microsoft Learn 为准。当前官方矩阵列出 Windows 11 26H1、25H2、24H2，以及 23H2 Enterprise/Education；不能假定 Windows 11 23H2 Home 也受支持。参考：<https://learn.microsoft.com/en-us/dotnet/core/install/windows>。

## 第一次执行

1. 新建一个空 Git 仓库，把整套文档放到仓库根目录。
2. 在 Agent 中打开仓库根目录，不要在下载包内直接编码。
3. 先读本 README 和 `docs/01` 至 `docs/05`，再读其余文档。
4. 执行 `dotnet --info`、`dotnet --list-sdks`、`git status --short`，检查 Windows / SDK / Git 状态。
5. 创建 solution 和项目骨架，先实现「剪贴板通知 → 纯文本安全采集 → SQLite → 快捷键显示最小非激活窗口」的闭环。
6. 按 `docs/07-implementation-roadmap.md` 推进；每个小功能通过测试后单独提交。
7. 持续维护 `docs/IMPLEMENTATION_STATUS.md`、`docs/DECISIONS.md`；上下文将满时更新 `docs/NEXT_SESSION.md` 再开启新会话。

## 基本命令（solution 创建后）

```powershell
dotnet restore
dotnet build -c Debug
dotnet test -c Debug
dotnet publish src/Clothesline.App/Clothesline.App.csproj -c Release -r win-x64 --self-contained true -o artifacts/portable/win-x64
```

## 冻结约束

- 不得擅自改为 Electron、Tauri、React、MAUI 或 WinUI 3；若认为必须变更，先写 ADR 和可复现证据。
- 不得引入服务端、账号、云端 API、遥测或自动联网更新。
- 不得在 clipboard listener 的 Win32 消息回调中执行慢速解码、磁盘操作或同步 UI 更新。
- 不得在隐私格式检查之前读取剪贴板正文/图片 payload。
- 不得让主界面因大型图片、OCR、SQLite 或文件 I/O 卡顿。
- 不得提前实现完整 Library、视频、向量搜索、云同步和插件体系。
- 不得把真实系统剪贴板当作自动化测试的无风险 fixture。
- 每次修改都要更新或新增测试；不能以“编译通过”替代验收。
- 小步提交；提交信息只描述实际改动，不出现优先级、批次或阶段标签。

## 目标差异化

Windows 端已有较完整的剪贴板 shelf 产品。因此项目的价值不在于“ClipLine 的 Windows 移植”，而在于原生 Windows、低常驻开销、快速呼出、不意外抢焦点、可靠多格式还原、明确隐私策略和稳定多屏幕 DPI 行为。

## MVP 最终验收

用户解压后，无需安装 Node.js、Python、Rust、Visual Studio 或其他开发环境即可运行；复制文本/链接/图片/文件后出现卡片；快捷键可呼出晾衣绳；卡片可搜索、置顶、移除并准确复制回剪贴板；重启后历史仍在；隐私策略生效；应用不联网、不上传内容；关键真实 Windows 桌面验收通过。
