# Implementation Status

> Agent 必须按真实结果维护；不得把未实测的桌面行为标为通过。

## 当前状态

- Current milestone: Roadmap A–D complete; Roadmap E (four content types) next
- Latest commit: shelf window + hotkey + tray + write-back
- Git status: clean
- Build: `dotnet build -c Debug` exit 0（0 warning，TreatWarningsAsErrors 开启）
- Unit tests: `dotnet test -c Debug` exit 0（Core 67 / Storage 20 / Windows 14 / Acceptance 1，共 102）
- Windows desktop acceptance: 真实剪贴板/焦点/热键项待用户实机验收（见下表）

## 已完成

- [x] Roadmap A：solution + 四 src 项目 + 四 test 项目 + 构建/测试全过
- [x] Roadmap B：Win32ClipboardListener（message-only HWND、专用消息循环线程、Add/RemoveClipboardFormatListener、WM_CLIPBOARDUPDATE 只读 sequence、可重入 Start/Stop）
- [x] Roadmap C：
  - Core 纯策略：ClipboardPolicy（私密 marker / CanIncludeInClipboardHistory DWORD fail-closed / 保守关键词 / internal marker / whitelist）、ClipFormats（格式与限额）、ClipClassifier（URL/Text、preview）、PayloadValidators（UTF-16 校验、PNG 签名、SHA-256）、RetentionPolicy、SearchQuery（NFC+大小写折叠）、ClipEntry/ClipFormatRecord、IClipboardReader/IClipHistorySink 抽象
  - Windows：NativeClipboardReader（OpenClipboard 有限退避 10/20/40/80/160ms、whitelist-only、GlobalSize 限额、GlobalLock/Copy/Unlock、前后 sequence 竞态检查、隐私检查先于任何 payload 读取）、ClipboardOwnerResolver（best-effort、失败返回 Unknown）、ClipboardCaptureCoordinator（sequence 去重、有界通道 DropOldest、暂停开关、异常不致 worker 退出）
  - Storage：SqliteDatabase（PRAGMA 全套、user_version 迁移、未来版本拒绝写入）、ClipRepository（事务、fingerprint 去重 upsert、pin、删除级联、清空保留 pin、容量淘汰）、PayloadStore（staging→原子 rename→hash 校验、路径穿越防护、孤儿清理）、StorageBootstrapper
  - App：CapturePipeline（验证→分类→指纹→staging→SQLite→retention 串行化）、App.xaml.cs 服务装配（%LOCALAPPDATA%\ClotheslineDev）、--smoke-start 诊断启动
- [x] 修复：Win32ClipboardListener 死锁（StartAsync 需要 ConfigureAwait(false)，WPF UI 线程阻塞调用场景）；SetWindowLongPtrW 返回值语义（LONG_PTR 非 BOOL，改为回读校验）
- [x] Roadmap D：
  - NativeClipboardWriter（分配先于 EmptyClipboard、成功后句柄归系统、失败释放、写入 Clothesline.Internal.v1 marker、有限重试 OpenClipboard）
  - GlobalHotkeyService（专用消息窗口线程、RegisterHotKey/UnregisterHotKey、冲突上报、换键先注册新再注销旧、失败保留旧键）
  - TrayIconService（Shell_NotifyIconW、右键弹出菜单 TPM_RETURNCMD、双击/单击激活事件、NIM_DELETE 清理）
  - ForegroundTargetTracker + MonitorAreaInfo（前台 HWND/PID 记录、目标显示器工作区物理像素 + Per-Monitor DPI）
  - App：ClotheslineWindow（WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW、WM_MOUSEACTIVATE=MA_NOACTIVATE、Show 不改变前台、按前台显示器工作区定位、卡片模板/衣夹/绳线/空状态/状态 toast、点击空白收起）、CardCopyService（payload hash 校验后回写）、托盘菜单（显示/暂停/退出）、热键 Ctrl+Alt+V 切换、ClipStored 实时上卡
- [x] --smoke-start 完整装配验证：services 392ms 启动、干净退出、无残留进程

## 进行中

- 无

## 待完成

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
| 2026-11-09 | Windows.Tests 监听器+协调器+热键 14 项 | 通过 | 同上 | 热键注册/冲突/换键保留旧键已验证；未发送按键、未修改剪贴板 |
| 2026-11-09 | `--smoke-start`（含托盘+热键+窗口装配） | exit 0，services 392ms | 同上 | 托盘图标短暂出现并清理 |
| 2026-11-09 | DA-006/007 真实复制→卡片 | **待用户实机验收** | - | 注册路径已验证；需真实桌面复制操作 |
| 2026-11-09 | DA-008 热键呼出不改变前台 | **待用户实机验收** | - | WS_EX_NOACTIVATE/MA_NOACTIVATE 已实现，需 GetForegroundWindow 对比实测 |
| 2026-11-09 | DA-009 卡片点击回写+Ctrl+V 粘贴 | **待用户实机验收** | - | Writer 代码符合契约（先分配后 EmptyClipboard），需真实粘贴验证 |
| 2026-11-09 | DA-010 暂停采集 / DA-013 热键冲突（托盘路径） | **待用户实机验收** | - | 服务层冲突测试已过；托盘交互需人工 |

## Blockers / Risks

- 开发机为 Windows 11 23H2 家庭中文版（CoreCountrySpecific），不在 .NET 10 官方支持矩阵（仅 23H2 Enterprise/Education）；本机验收结果带此标注，发布声明需在受支持系统复验（DECISIONS.md ENV-001）。
- MSBuild 中文本地化错误关键字为「错误」，构建检查必须以 exit code 为准（曾因此误判构建通过）。

## Next smallest task

- Roadmap E：CF_HDROP 文件列表（DROPFILES 解析、路径上限、Files 卡）；PNG / DIB / DIBV5（限制解码、缩略图 420px、Image 卡）；回写各格式；每类型单独提交。
