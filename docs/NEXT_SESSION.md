# Next Session Snapshot

## Product / frozen decisions

- Product: Windows native clipboard clothesline (Clothesline, MVP 0.1.0).
- Stack: C# / WPF / .NET 10 / Win32 P/Invoke / SQLite（ADR-001…008 + ENV-001，见 docs/DECISIONS.md）。
- MVP: capture text/link/image/files; local history; non-activating shelf; search; pin/delete; clipboard write-back（无自动粘贴）。
- No network/telemetry; explicit SearchWindow; whitelist formats only.

## Repository state

- Latest commit SHA: 见 `git log --oneline -1`
- Current branch: main
- `git status --short`: clean（提交后）
- Solution structure: Clothesline.sln → src/{Core,Windows,Storage,App} + tests/{Core,Storage,Windows.Tests,Windows.Acceptance}
- 工具链：.NET SDK 10.0.403 位于 D:\AI\Prod\PasteLine\tools\dotnet-sdk（每条命令需先 `export PATH="/d/AI/Prod/PasteLine/tools/dotnet-sdk:$PATH"`；构建检查必须看 exit code，MSBuild 中文错误关键字是「错误」）

## Completed behavior（全部已提交）

- 剪贴板监听（listener + sequence 竞态 + 有界队列 + 去重）
- 隐私准入（markers/关键词/internal marker/类型开关/排除名单/暂停）
- 四类型采集（text/link/HDrop files/PNG/DIB/DIBV5）+ 420px 缩略图
- SQLite（WAL/migration/fingerprint dedup）+ payload 文件（staging/原子改名/SHA-256/孤儿清理）
- 非激活晾衣绳（NOACTIVATE/MA_NOACTIVATE、Per-MonitorV2、绳线/衣夹/四类卡片/空状态/主题）
- 热键 Ctrl+Alt+V（冲突报错、换键保留旧键）、托盘菜单、设置窗口、开机自启(HKCU)
- 搜索窗口（NFC/大小写过滤、键盘导航、Enter 复制）、pin/delete/clear（确认框）
- 点击卡片回写原始格式（先分配后 EmptyClipboard、internal marker、失败释放）
- 单实例 Mutex、隐私安全日志（logs/clothesline.log，仅决策码）
- Release self-contained portable 发布 + ZIP + SHA-256

## Last verified commands

| Command | Result | Date | Environment |
|---|---|---|---|
| `dotnet build -c Release` | exit 0 | 2026-11-09 | Win11 23H2 (22631) |
| `dotnet test -c Release` | exit 0，116/116 | 2026-11-09 | 同上 |
| `dotnet publish … -p:PublishReadyToRun=true` | exit 0 | 2026-11-09 | 同上 |
| 发布包 `--smoke-start` | exit 0 | 2026-11-09 | 同上 |

## Real Windows acceptance

- Passed: 服务层可自动验证项（热键注册/冲突、模拟 WM_CLIPBOARDUPDATE、存储/策略/解析全部单测）
- Not run（**待用户实机**）: DA-001…DA-015 交互验收（docs/IMPLEMENTATION_STATUS.md 有逐项表）
- Failed / known limitations:
  - shelf 键盘导航（Tab 焦点）未实现（FR-015 部分）
  - 无安装器（便携 ZIP）；未签名（SmartScreen 提示）
  - OS 环境不在 .NET 10 官方支持矩阵（ENV-001），发布声明需复验

## Current bugs / risks

- 无已知功能 bug；等待实机验收反馈。
- 卡片右键菜单在非激活窗口上仅鼠标可用（键盘不可达）——已在状态文件记录。

## Files and methods currently being changed

- 无进行中的未提交修改。

## Do not repeat

- 不要改用轮询剪贴板；不要读取 whitelist 之外格式；不要在 UI 线程解码/写库。
- 不要让测试触碰真实剪贴板（未经用户明确授权）。
- 不要把 DA 项标成"已通过"——只有用户实机确认后才能改状态。
- 不要忘记构建检查以 exit code 为准（中文 MSBuild 错误关键字「错误」grep 不可靠）。

## Next single task

- 等待/引导用户执行 DA-001…DA-015 实机验收并回填 docs/IMPLEMENTATION_STATUS.md；如有失败按最小修复循环处理。
