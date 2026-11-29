# AGENTS.md · Clothesline 工作区指南

Windows 原生剪贴板晾衣绳：把最近复制的文本/链接/图片/文件列表挂成桌面顶部卡片。
技术栈冻结为 C# / WPF / .NET 10 / Win32 P/Invoke / SQLite，本地优先、无网络、无遥测。

详细规格、ADR、验收矩阵与实现状态保存在本地 `docs/` 目录，不随公开仓库发布；
下文出现的 `docs/*` 均指这些仅维护者可见的文件。

## 开工前先读

1. `docs/IMPLEMENTATION_STATUS.md` —— 当前真实状态、已实现行为、最新构建/测试结果。
2. `docs/README-devdocs.md` 的阅读顺序；按改动面读 `docs/01`–`docs/08` 对应章节。
3. 改架构或依赖前读 `docs/DECISIONS.md` 与 `docs/adr/`；改桌面行为前读
   `docs/ACCEPTANCE_CHECKLIST.md`；动验收测试前读 `docs/E2E_TEST_PLAN.md`。
4. `git status --short`，确认没有混入用户未提交改动。

## 目录与依赖方向

| 目录 | 职责 |
|---|---|
| `src/Clothesline.Core` | 纯规则：分类、准入、指纹、淘汰、搜索、投影、滚动数学。无 Win32 / WPF / SQLite |
| `src/Clothesline.Windows` | P/Invoke：listener、热键、托盘、剪贴板读写、DPI、拖拽 |
| `src/Clothesline.Storage` | SQLite schema/仓库、payload 文件与缩略图 |
| `src/Clothesline.App` | WPF UI、组合根、托盘/架子/搜索/设置/查看器/OCR 调度 |
| `tests/*` | xUnit；按层单测 + `Clothesline.Windows.Acceptance` 真实进程 E2E |

依赖只允许：`App → {Core, Windows, Storage}`，`Windows → Core`，`Storage → Core`。
Core 不得反向引用，接口不得把 HWND 或 WPF 类型漏进 Core。

`tests/TestingFiles/` 是本地自备的样本二进制，保持不跟踪、不提交。`artifacts/`、`bin/`、
`obj/` 均被忽略，不提交构建产物或 dump。

## 构建与测试

需要 .NET 10 SDK（`global.json` 要求 10.0.403+，同一 major.minor 下允许更高 feature band）。
若 `dotnet --list-sdks` 找不到 10.x，先把 SDK 目录加入 PATH：

```bash
export PATH="/c/path/to/dotnet-sdk:$PATH"

dotnet build -c Debug
dotnet test  -c Debug
dotnet build -c Release
dotnet test  -c Release
```

- `TreatWarningsAsErrors`：任何警告都算构建失败，不要用 `NoWarn` 绕过。
- 构建前先结束正在运行的实例，否则 bin 被占用（MSB3021/MSB3027）：
  `taskkill //IM Clothesline.App.exe //F`（Git Bash 写法）。
- 便携发布与冒烟：

```bash
dotnet publish src/Clothesline.App/Clothesline.App.csproj -c Release -r win-x64 \
  --self-contained true -p:PublishReadyToRun=true -o artifacts/portable/win-x64
artifacts/portable/win-x64/Clothesline.App.exe --smoke-exit
```

- 常规 `dotnet test` 永不碰真实剪贴板。E2E 必须显式开启，且运行前退出托盘实例：

```bash
export CLOTHESLINE_REAL_CLIPBOARD_TESTS=1
dotnet test -c Release tests/Clothesline.Windows.Acceptance
```

## 不可违反的约束

- 采集只用 Win32 clipboard format listener，禁止定时轮询；回调只取 sequence 并入队。
- 读 payload 前先检查隐私 marker；被拒的代整代不读取、不落盘、日志无正文。
- 日志（`SafeLog`）只写决策码与错误串；不得出现剪贴板正文、URL token、文件路径、
  窗口标题。OCR 日志只写耗时与数量。
- 无网络、无账号、无云同步、无遥测；OCR 仅本机运行且默认关闭，像素不出机器。
- 架子是非激活窗口（`WS_EX_NOACTIVATE`），不得抢前台焦点；剪贴板读取、大图解码、
  OCR、SQLite 同步写都不得放在 UI 线程。
- 不新增 NuGet 依赖或改技术栈，除非先写 ADR；不为通过测试删断言或把未实测的桌面
  行为标成已通过。
- 不用 `catch { }` 吞系统 API 错误，转成显式结果并保留诊断上下文。
- 不递归扫描/修改用户文件，不申请管理员权限，不覆盖用户真实剪贴板（E2E 显式 opt-in 除外）。

## 代码约定

- `.editorconfig`：UTF-8、LF、4 空格（md/json/xml 为 2）、文件末尾换行、去尾随空格。
- `Nullable` + `ImplicitUsings` 开启；file-scoped namespace；公共类型写 XML 文档注释。
- 业务规则放 Core 纯函数并配单测；ViewModel 承担呈现逻辑，code-behind 只做视图连接。
- 卡片与搜索行共用 `ClipProjection` 隐私投影，不要在 XAML/VM 里另写一套脱敏规则。
- 颜色走 `DynamicResource` 主题画刷（如 `SurfaceBrush`），不要硬编码白/黑；动效时长与
  视觉规范见 `docs/06-ui-ux.md`。界面文案为中文。

## 提交与文档

- 小而聚焦的提交，每个提交都能编译；标题用英文（纯 ASCII、≤ 72 字符），正文用中文
  说明改动与原因，例如 `fix(storage): clean orphaned payload files`。
- 提交信息不得包含优先级、`P0`、批次、阶段编号等标签，也不添加 AI 署名。
- 行为/UI 变化同步更新 `CHANGELOG.md` 与本地 `docs/IMPLEMENTATION_STATUS.md`；
  桌面验收只有拿到证据才写通过，否则明确标注「待用户实机验收」。

## 已知坑

- 单实例互斥锁；E2E 用 `--e2e-headless` 可并行。数据根默认
  `%LOCALAPPDATA%\ClotheslineDev`，用 `--data-root` 或 `CLOTHESLINE_DATA_ROOT` 隔离。
- App 参数：`--smoke-exit`、`--smoke-start`、`--e2e-headless`、`--e2e-ready <file>`、
  `--show-shelf`、`--open-search`、`--open-settings`、`--quit-after <seconds>`。
- 架子的菜单/模态保持由 `ShelfHoldState` 状态机处理，自动收起要延后重放，别绕开。
- toast 的表现由 `ToastPolicy.For(category)` 统一决定；失败提示常驻并可点击关闭。
- 孤儿清扫只在启动时跑；删除卡片必须同时清理 payload 与缩略图，撤销被取代的槽位也要清。
- App 测试用 `tests/Clothesline.App.Tests/StaHarness.cs` 跑 STA + Dispatcher；
  验收项目通过 `InternalsVisibleTo` 访问内部类型，OCR 用嵌入资源 fixture。
- `Paddle.Runtime.win_x64` 必须与 `PaddleOCRSharp` 同时引用，否则原生 OCR DLL 不复制。
