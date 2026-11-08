# Implementation Status

> Agent 必须按真实结果维护；不得把未实测的桌面行为标为通过。

## 当前状态

- Current milestone: Roadmap A、B complete; Roadmap C (privacy admission + text capture + storage) next
- Latest commit: clipboard listener
- Git status: clean
- Build: dotnet build -c Debug 全部项目通过（0 warning / 0 error）
- Unit tests: 全部通过（Core 1 / Storage 1 / Windows 5 / Acceptance 1）
- Windows desktop acceptance: 未实测项见"真实 Windows 实测"表

## 已完成

- [x] Roadmap A：solution + 四 src 项目 + 四 test 项目 + 构建/测试全过
- [x] Roadmap B：Win32ClipboardListener（隐藏 message-only HWND、专用消息循环线程、AddClipboardFormatListener/RemoveClipboardFormatListener、WM_CLIPBOARDUPDATE 只读取 sequence、Start/Stop 可重入无泄漏）

- [x] 文档包复制入仓库（README、START_HERE、docs/00-13、prompts/）
- [x] git 仓库初始化（main 分支）
- [x] .gitignore / .editorconfig / Directory.Build.props / nuget.config（仓库级 nuget.org 源；用户全局 NuGet.Config 为空源，未改动）
- [x] docs/IMPLEMENTATION_STATUS.md、docs/DECISIONS.md 建立
- [x] .NET 10 SDK 10.0.403 安装到 D:\AI\Prod\PasteLine\tools\dotnet-sdk（用户目录，无需管理员）
- [x] Clothesline.sln + src 四项目（Core/Windows/Storage/App）+ tests 四项目（Core/Storage/Windows.Tests/Windows.Acceptance）
- [x] Nullable / ImplicitUsings / TreatWarningsAsErrors 固定于 Directory.Build.props
- [x] app.manifest 声明 PerMonitorV2 DPI
- [x] App.xaml 骨架（OnExplicitShutdown + --smoke-exit 启动冒烟参数）

## 待完成

- [ ] Environment and solution bootstrap（solution + 4 src + 3 test 项目）
- [ ] Clipboard listener vertical slice
- [ ] Privacy admission and text capture
- [ ] SQLite/payload persistence
- [ ] Non-activating shelf and hotkey
- [ ] Clipboard write-back
- [ ] URL / files / images
- [ ] Search / pin / delete / settings
- [ ] DPI / multi-monitor / reliability
- [ ] Release packaging and documentation

## 测试记录

| Date | Command / Acceptance ID | Result | Environment | Notes |
|---|---|---|---|---|
| 2026-11-09 | `dotnet --list-sdks` | 无 SDK | Windows 11 23H2 (22631, CoreCountrySpecific) | 仅 .NET 10.0.11 运行时；SDK 安装到 D:\AI\Prod\PasteLine\tools\dotnet-sdk |
| 2026-11-09 | `git init` | 成功 | 同上 | 空仓库，main 分支 |
| 2026-11-09 | `dotnet restore` | 全部 8 项目成功 | 同上（SDK 10.0.403） | 需仓库级 nuget.config 提供源 |
| 2026-11-09 | `dotnet build -c Debug` | 0 警告 / 0 错误 | 同上 | |
| 2026-11-09 | `dotnet test -c Debug` | 通过（4/4 项目） | 同上 | Core/Storage/Windows.Tests/Acceptance 占位测试 |
| 2026-11-09 | App 启动冒烟（--smoke-exit） | exit 0 | 同上 | WPF 应用可启动并正常退出 |
| 2026-11-09 | Windows.Tests 监听器 5 项 | 通过 | 同上 | 模拟 WM_CLIPBOARDUPDATE 投递，未修改真实剪贴板 |
| 2026-11-09 | 真实复制触发 WM_CLIPBOARDUPDATE（DA 部分） | **待用户实机验收** | - | AddClipboardFormatListener 注册成功已验证；真实通知投递需真实桌面复制操作 |

## Blockers / Risks

- 开发机为 Windows 11 23H2 家庭中文版（CoreCountrySpecific），按 .NET 10 官方支持矩阵仅 23H2 Enterprise/Education 受支持；所有本机桌面验收结果需带此环境标注，正式发布声明需在受支持系统上复验（详见 DECISIONS.md ENV-001）。

## Next smallest task

- Roadmap C：ClipboardPrivacyInspector 格式名枚举与 marker 策略（Core 纯函数）；NativeClipboardReader 读 CF_UNICODETEXT；sequence 竞态校验；ClipClassifier/ClipFingerprint；SqliteDatabase + ClipRepository + PayloadStore。
