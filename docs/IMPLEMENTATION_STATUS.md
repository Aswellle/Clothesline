# Implementation Status

> Agent 必须按真实结果维护；不得把未实测的桌面行为标为通过。

## 当前状态

- Current milestone: Roadmap A、B、C complete; Roadmap D (hotkey + non-activating shelf + write-back) next
- Latest commit: clipboard capture + storage vertical slice
- Git status: clean
- Build: `dotnet build -c Debug` exit 0（0 warning，TreatWarningsAsErrors 开启）
- Unit tests: `dotnet test -c Debug` exit 0（Core 67 / Storage 20 / Windows 11 / Acceptance 1，共 99）
- Windows desktop acceptance: 真实剪贴板相关项待用户实机验收（见下表）

## 已完成

- [x] Roadmap A：solution + 四 src 项目 + 四 test 项目 + 构建/测试全过
- [x] Roadmap B：Win32ClipboardListener（message-only HWND、专用消息循环线程、Add/RemoveClipboardFormatListener、WM_CLIPBOARDUPDATE 只读 sequence、可重入 Start/Stop）
- [x] Roadmap C：
  - Core 纯策略：ClipboardPolicy（私密 marker / CanIncludeInClipboardHistory DWORD fail-closed / 保守关键词 / internal marker / whitelist）、ClipFormats（格式与限额）、ClipClassifier（URL/Text、preview）、PayloadValidators（UTF-16 校验、PNG 签名、SHA-256）、RetentionPolicy、SearchQuery（NFC+大小写折叠）、ClipEntry/ClipFormatRecord、IClipboardReader/IClipHistorySink 抽象
  - Windows：NativeClipboardReader（OpenClipboard 有限退避 10/20/40/80/160ms、whitelist-only、GlobalSize 限额、GlobalLock/Copy/Unlock、前后 sequence 竞态检查、隐私检查先于任何 payload 读取）、ClipboardOwnerResolver（best-effort、失败返回 Unknown）、ClipboardCaptureCoordinator（sequence 去重、有界通道 DropOldest、暂停开关、异常不致 worker 退出）
  - Storage：SqliteDatabase（PRAGMA 全套、user_version 迁移、未来版本拒绝写入）、ClipRepository（事务、fingerprint 去重 upsert、pin、删除级联、清空保留 pin、容量淘汰）、PayloadStore（staging→原子 rename→hash 校验、路径穿越防护、孤儿清理）、StorageBootstrapper
  - App：CapturePipeline（验证→分类→指纹→staging→SQLite→retention 串行化）、App.xaml.cs 服务装配（%LOCALAPPDATA%\ClotheslineDev）、--smoke-start 诊断启动
- [x] 修复：Win32ClipboardListener 死锁（StartAsync 需要 ConfigureAwait(false)，WPF UI 线程阻塞调用场景）；SetWindowLongPtrW 返回值语义（LONG_PTR 非 BOOL，改为回读校验）

## 进行中

- 无

## 待完成

- [ ] Roadmap D：全局热键 Ctrl+Alt+V、ClotheslineWindow 非激活 overlay、托盘、卡片点击回写 CF_UNICODETEXT
- [ ] Roadmap E：URL(已部分支持分类) / CF_HDROP 文件 / PNG / DIB/DIBV5 采集与回写
- [ ] Roadmap F：SearchWindow、pin/unpin UI、删除/清空 UI、容量淘汰接线
- [ ] Roadmap G：动效、明暗主题、设置窗口、右键菜单、多显示器/混合 DPI
- [ ] Roadmap H：可靠性边界加固（clipboard busy 已有基础重试；delayed rendering、损坏 payload、热键冲突回滚、日志系统）
- [ ] Release：self-contained portable 发布 + 发布清单 + README/隐私说明/LICENSE

## 测试记录

| Date | Command / Acceptance ID | Result | Environment | Notes |
|---|---|---|---|---|
| 2026-11-09 | `dotnet --list-sdks` | 无 SDK | Windows 11 23H2 (22631, CoreCountrySpecific) | .NET 10.0.11 运行时已有；SDK 10.0.403 装至 D:\AI\Prod\PasteLine\tools\dotnet-sdk |
| 2026-11-09 | `dotnet restore` | 8 项目成功 | 同上 | 仓库级 nuget.config 提供 nuget.org 源（用户全局 NuGet.Config 为空，未改动） |
| 2026-11-09 | `dotnet build -c Debug` | exit 0 | 同上 | 0 警告 0 错误（TreatWarningsAsErrors） |
| 2026-11-09 | `dotnet test -c Debug` | exit 0，99 通过 | 同上 | Core 67 / Storage 20 / Windows 11 / Acceptance 1 |
| 2026-11-09 | `--smoke-exit` | exit 0 | 同上 | WPF 启动退出 |
| 2026-11-09 | `--smoke-start`（完整服务装配） | exit 0，~130ms 启动 | 同上 | SQLite/WAL 创建于 %LOCALAPPDATA%\ClotheslineDev；listener 注册成功；干净退出 |
| 2026-11-09 | Windows.Tests 监听器+协调器 11 项 | 通过 | 同上 | 模拟 WM_CLIPBOARDUPDATE，未修改真实剪贴板 |
| 2026-11-09 | 真实复制→WM_CLIPBOARDUPDATE→卡片（DA-006/007 相关） | **待用户实机验收** | - | 注册路径已验证；真实通知投递需桌面复制操作 |

## Blockers / Risks

- 开发机为 Windows 11 23H2 家庭中文版（CoreCountrySpecific），不在 .NET 10 官方支持矩阵（仅 23H2 Enterprise/Education）；本机验收结果带此标注，发布声明需在受支持系统复验（DECISIONS.md ENV-001）。
- MSBuild 中文本地化错误关键字为「错误」，构建检查必须以 exit code 为准（曾因此误判构建通过）。

## Next smallest task

- Roadmap D：Windows 项目 GlobalHotkeyService（RegisterHotKey/WM_HOTKEY/冲突报错）；App 项目 ClotheslineWindow（WS_EX_NOACTIVATE+WM_MOUSEACTIVATE=MA_NOACTIVATE、Show 不改变前台、显示器顶部定位）；NativeClipboardWriter（EmptyClipboard 前完成分配、internal marker、失败释放）；托盘菜单。
