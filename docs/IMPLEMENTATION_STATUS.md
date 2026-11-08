# Implementation Status

> Agent 必须按真实结果维护；不得把未实测的桌面行为标为通过。

## 当前状态

- Current milestone: Roadmap A complete; Roadmap B (clipboard listener) next
- Latest commit: solution skeleton
- Git status: clean
- Build: dotnet build -c Debug 全部项目通过（0 warning / 0 error）
- Unit tests: 4 个测试项目全部通过
- Windows desktop acceptance: 尚未开始（仅 --smoke-exit 启动退出验证通过）

## 已完成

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

## Blockers / Risks

- 开发机为 Windows 11 23H2 家庭中文版（CoreCountrySpecific），按 .NET 10 官方支持矩阵仅 23H2 Enterprise/Education 受支持；所有本机桌面验收结果需带此环境标注，正式发布声明需在受支持系统上复验（详见 DECISIONS.md ENV-001）。

## Next smallest task

- Roadmap B：Windows 项目实现隐藏 message-only HWND + AddClipboardFormatListener / WM_CLIPBOARDUPDATE，记录 sequence number，正确注销与销毁。
