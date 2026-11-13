# Next Session Snapshot

## Product / frozen decisions

- Product: Windows native clipboard clothesline (Clothesline, MVP 0.1.0).
- Stack: C# / WPF / .NET 10 / Win32 P/Invoke / SQLite（ADR-001…014，见 docs/DECISIONS.md）。
- MVP: capture text/link/image/files; local history; non-activating shelf; search; pin/delete; clipboard write-back（无自动粘贴）。
- No network/telemetry; explicit SearchWindow; whitelist formats only.
- 拖出粘连预览（ADR-014）：自绘点击穿透窗口 + 光标跟随，内容走卡片隐私投影。

## Repository state

- Latest commit SHA: 见 `git log --oneline -1`
- Current branch: main
- `git status --short`: clean（tests/TestingFiles/ 为用户二进制，不入库）
- Solution structure: Clothesline.sln → src/{Core,Windows,Storage,App} + tests/{Core,Storage,Windows.Tests,Windows.Acceptance}
- 工具链：.NET SDK 10.0.403 位于 D:\AI\Prod\PasteLine\tools\dotnet-sdk（每条命令需先 `export PATH="/d/AI/Prod/PasteLine/tools/dotnet-sdk:$PATH"`；构建检查必须看 exit code）

## Completed behavior（全部已提交）

- 剪贴板监听、隐私准入、四类型采集、SQLite、非激活晾衣绳、热键/托盘/设置、
  搜索、pin/delete/clear、复制回写、单实例、日志、便携发布（见
  docs/IMPLEMENTATION_STATUS.md 历轮记录）。
- OCR（PaddleOCR，默认关闭）：右键识别/复制识别文字、后台回填、搜索命中、徽标。
- **拖出粘连预览（第二十一轮）**：`DragGhostPlacement`（Core 纯数学）、
  `DragGhostContent`（隐私投影）、`DragGhostWindow`（点击穿透跟随窗口）、
  `MonitorGeometry`（Windows：光标显示器全矩形 + DPI）、`ThemeTokens`（共享明暗
  画刷）。实机四类卡 + 落地 + 边缘翻转 + 连续拖拽全部通过
  （ACCEPTANCE_CHECKLIST §14，证据 `artifacts/evidence/drag-ghost/`，
  注入脚本 `artifacts/drag-ghost-check/scripts/drag.ps1` 可复用）。

## Last verified commands

| Command | Result | Date | Environment |
|---|---|---|---|
| `dotnet build -c Debug / -c Release` | exit 0 | 2026-11-14 | Win11 23H2 (22631) |
| `dotnet test -c Debug / -c Release` | exit 0，465 通过 + 51 opt-in 跳过 | 2026-11-14 | 同上 |
| `dotnet publish … -p:PublishReadyToRun=true` | exit 0 | 2026-11-14 | 同上 |
| 发布包 `--smoke-exit` | exit 0 | 2026-11-14 | 同上 |
| 实机拖拽注入验证（图片/文件/文本/颜色卡） | 通过 | 2026-11-14 | 1920×1080 @150% |

## Current bugs / risks

- **拖到资源管理器预览窗格松手会挂起拖拽**（第二轮实机发现）：Explorer 侧对
  被拒 drop 的处理未返回，UI 线程卡在 `DoDragDrop`（dump 栈证据，dump 已删），
  ghost 冻结、自动收起停摆，只能结束进程。三次正常 drop 无此现象；注入环境与
  真实鼠标差异未知，待用户真实鼠标复验（CHECKLIST §14.3）。
- 已知功能限制不变：shelf 键盘导航（FR-015 部分）、无安装器、未签名。

## Files and methods currently being changed

- 无进行中的未提交修改。

## Do not repeat

- 不要改用轮询剪贴板；不要读取 whitelist 之外格式；不要在 UI 线程解码/写库。
- 不要让测试触碰真实剪贴板（未经用户明确授权）；注入拖拽脚本不要移动真实
  光标到用户正在使用的窗口上。
- 不要把 DA/验收项标成"已通过"——只有实机确认后才能改状态。
- 不要给拖拽加自动粘贴语义；ghost 内容不得绕过 `ClipProjection` 隐私规则。
- 合成注入触发 DoDragDrop 需要"按下前 1px 晃动 + 按住 250ms"，缺一不可；
  不要再得出"注入无法触发拖拽"的结论。
- 不要把 dump 文件（数百 MB）留在仓库或提交入库。

## Next single task

- 用户真实鼠标复验：①拖图片卡到 Explorer 预览窗格松手（是否挂起，§14.3）；
  ②Esc 取消拖拽（G22）；③隐私设置下 ghost 脱敏（G21）；④深色主题 ghost
  （G23）；⑤真实聊天软件拖出（G11）。结果回填 ACCEPTANCE_CHECKLIST §14。
