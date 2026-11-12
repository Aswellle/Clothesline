# E2E / 联调测试方案与执行记录

> 目标：把「真实进程 + 真实系统剪贴板 + 真实 SQLite + 真实桌面交互」作为一条链路验证，
> 而不是只验证 mock 单元。所有真实剪贴板用例均为**显式开启**，默认不运行（docs/08 §7）。

## 1. 分层与命令

| 层 | 项目 | 数量 | 触及真实剪贴板 |
|---|---|---:|---|
| Core 单元 | `tests/Clothesline.Core.Tests` | 270 | 否 |
| App 投影/服务单元 | `tests/Clothesline.App.Tests` | 72 | 否 |
| Storage 集成 | `tests/Clothesline.Storage.Tests` | 27 | 否 |
| Windows 服务 | `tests/Clothesline.Windows.Tests` | 19 | 否（模拟 WM_CLIPBOARDUPDATE） |
| **E2E 联调** | `tests/Clothesline.Windows.Acceptance` | 47 | **是（opt-in）** |
| 实机 GUI 走查 | 本文件 §5（computer-use + 截图证据） | 10 流程 | 是 |

```powershell
# 常规回归（不会动你的剪贴板）
dotnet test -c Release

# E2E（会覆盖系统剪贴板，需显式开启）
$env:CLOTHESLINE_REAL_CLIPBOARD_TESTS = "1"
dotnet test -c Debug tests/Clothesline.Windows.Acceptance
```

未设置该变量时，`RealClipboardFact` 用例显示为 skipped，普通 `dotnet test` 永不静默覆盖用户剪贴板。

> 运行真实剪贴板 E2E 前请先退出正在运行的 Clothesline 实例（托盘 → 退出）。
> 否则该实例会按设计监听到测试写入的内容并挂到它自己的数据目录里，造成演示/日常历史
> 出现测试噪声；测试隔离的是数据目录，不是系统剪贴板本身。

## 2. E2E 隔离机制

每个用例启动**真实的 `Clothesline.App.exe`**，但：

- `--data-root <临时目录>` + `CLOTHESLINE_DATA_ROOT`：历史库、payload、缩略图、日志全部隔离，用完删除；
- `--e2e-headless`：只装配 listener + 协调器 + 采集管线 + SQLite，不建托盘/热键/窗口（互不干扰）；
- `--e2e-ready <文件>`：服务可用后写就绪文件，测试据此等待（不靠 sleep）；
- 测试直接以只读/读写方式查询该临时库，并校验 payload 的 SHA-256。

GUI 走查额外使用 `--show-shelf` / `--open-search` / `--open-settings` 打开对应窗口。

## 3. 场景覆盖矩阵（E2E 42 项）

### 3.1 采集矩阵（`AppCaptureE2ETests`，26 项）

| 场景 | 断言 |
|---|---|
| ASCII 文本 | 卡片 kind=text、预览一致、payload>0 |
| 中日韩 + emoji + 换行 | 文本无损、不出现乱码 |
| 独立 URL（含大写域名/query） | kind=link、display_title=host |
| URL 内嵌用户名密码 | 仍为 text |
| 纯空白文本 | 不产生卡片 |
| 文本 + HTML + RTF 同时存在 | 三种格式全部入库（格式保真） |
| PNG 图片 | kind=image、`W×H`、缩略图文件存在 |
| CF_DIB 图片 | kind=image、尺寸正确 |
| CF_DIBV5 图片 | kind=image |
| CF_HDROP 两个文件 | kind=files、`2 files`、路径 JSON |
| 文本 + PNG 同时存在 | 分类优先级：kind=image（Files > Image > Text） |
| 文本 + CF_HDROP 同时存在 | 分类优先级：kind=files |
| 文本 + PNG + CF_HDROP 三者同时存在 | 分类优先级：kind=files |
| 整段文本为颜色值（#FF7F50） | kind=color、display_title=规范形式 |
| 文件夹路径的 HDROP | kind=files、路径 JSON 保留文件夹 |
| 100 个文件的列表（上限） | kind=files、`100 files`、JSON 保留全部路径 |
| 101 个文件的列表（超限） | 0 卡片（解析拒绝），不崩溃 |
| 超 1 MiB 文本 | 0 卡片（RejectedTooLarge），不崩溃 |
| 空 CF_HDROP（0 个路径） | 0 卡片（解析拒绝） |
| 30 个文件的列表 | kind=files、`30 files`、JSON 保留全部路径（超过汇总探测上限） |
| 同一文件列表复制两次 | 仅 1 张卡、fingerprint 不变 |
| 同内容复制两次 | 仅 1 张卡、fingerprint 不变 |
| 快速连续 20 次复制 | 最新一代必定入库、数量 ≤20、不崩溃 |
| payload 完整性 | 文件长度与 SHA-256 = 数据库记录 |
| （另含 CJK 组合与空白用例） | — |

### 3.2 隐私边界（`PrivacyE2ETests`，6 项）

| 场景 | 断言 |
|---|---|
| `ExcludeClipboardContentFromMonitorProcessing` | 0 卡片，日志不含正文 |
| `CanIncludeInClipboardHistory=0` | 0 卡片，日志不含正文 |
| `CanIncludeInClipboardHistory=1` | 正常采集（不误杀） |
| `org.nspasteboard.ConcealedType` | 0 卡片，日志不含正文 |
| 内部写回标记 `Clothesline.Internal.v1` | 0 卡片（不自我采集） |
| 格式名含 `PasswordField` | 0 卡片 |

### 3.3 读写器契约（`ClipboardWriterReaderAcceptanceTests`，11 项）

writer：Unicode 文本往返 + 写入内部标记、覆盖旧内容不混写、CF_HDROP 往返、
PNG 字节原样、CF_DIB 字节原样、空快照拒绝且不动剪贴板。
reader：当前代采集、陈旧序列 → RaceDetected、私密代 → 无 payload、超 1 MiB → RejectedTooLarge。

### 3.4 持久化与容量（`PersistenceAndRetentionE2ETests`，6 项）

重启后历史保留、重启不重复、超限淘汰最旧未置顶、置顶豁免、置顶状态跨重启、
payload 损坏后元数据仍在且可用性检查报告不可用。

## 4. 实机 GUI 联调（computer-use）覆盖流程

| 流程 | 结果 | 证据 |
|---|---|---|
| 复制文本 → 卡片 1 秒内挂上晾衣绳 | 通过 | `shelf-visible.png` |
| 文本卡正文/类型/时间/来源显示 | 通过（修复后） | `shelf-fixed.png` |
| 链接卡显示域名 + URL | 通过（修复后） | `shelf-fixed.png` |
| 点击卡片 → 写回剪贴板 | 通过（Get-Clipboard 校验） | `click-copy.png` |
| 右键菜单（置顶/删除/清空） | 通过 | `context-menu.png` |
| 置顶 → DB pinned=1 且排首位 | 通过 | `hotkey-shown.png` |
| 热键 Ctrl+Alt+V 收起 / 展开 | 通过 | `hotkey-hidden.png` / `hotkey-shown.png` |
| 搜索窗口过滤 + Enter 复制 + 确认框 | 通过（修复后） | `search-open-full.png` / `search-enter.png` |
| 设置窗口勾选自动粘贴、切深色主题、保存并持久化 | 通过（修复后） | `dark-theme-fixed2.png` |
| 图片卡（960×520）+ 原图预览置顶显示 | 通过（修复后） | `image-card.png` / `preview-topmost.png` |
| 新版查看器：适应/100%（物理像素 1:1）/缩放/旋转/居中 | 通过 | `viewer-v3.png` |
| 查看器复制 PNG（剪贴板出现 PNG + internal marker） | 通过 | 剪贴板格式列表 |
| 挂接圆环 + 衣夹 + 绳的连接链 | 通过 | `ring-zoom.png` / `ui-v3.png` |
| 文件卡缺失文件警示 | 通过 | `files-missing.png` |
| 缩略图渲染（含 32bpp α=0 的 DIB） | 通过（修复后） | `final-shelf.png` |
| 拟物图钉（金属球头/高光/领口/针） | 通过 | `final-shelf.png` / `ring-zoom.png` |
| 查看器默认物理像素 1:1 | 通过 | `viewer-100b.png` |
| 隐私显示开关（隐藏来源/预览） | 通过 | `privacy-masked.png` |
| 3 秒自动收起 | 通过 | `autohide-after.png` |
| 来源识别回退（不再 Idle） | 通过 | 数据库 source_name=powershell / ZCode |
| 隐私脱敏：模糊遮罩 / 完全移除 / 按卡片类型徽章 | 通过 | `privacy-check/05–08b` |
| 文件卡类型封面（含多文件叠板、隐藏名称中性封面） | 通过 | `privacy-check/05` / `e2e-check/06` |
| 超 1 MiB 文本 → 失败提示自动上屏（修复后） | 通过（修复后） | `e2e-check/02` |
| 隐藏文件名 + 缺失文件：只保留数量与警示 | 通过 | `e2e-check/03` |
| 30 个文件列表：数量汇总、类型徽章、叠板封面 | 通过 | `e2e-check/06` |
| 设置面板滚轮一格 30 DIP（UIA 实测偏移 459→429） | 通过 | `privacy-check/03` |
| 滚轮悬停下拉框只滚页面不改值 | 通过 | `privacy-check/03b` |
| 排除列表文本框保留自己的滚轮（UIA 实测 48 vs 页面 0） | 通过 | `e2e-check/05` |
| 颜色卡：hex/rgba/命名颜色 → 色块 + 规范形式 | 通过 | `p2-check/01` |
| 代码卡：C#/JSON 徽章 + 等宽预览 | 通过 | `p2-check/01–02` |
| 16 种类型文件列表：徽章、封面、路径显示 | 通过 | `ft-check/01` |
| 新组封面实机（3D/电子书/镜像） | 通过 | `ft-check/02` |
| 颜色卡右键菜单（仅基础项） | 通过 | `ft-check/03` |
| 颜色卡点击 → 剪贴板还原原始 token | 通过 | `ft-check/04` |
| 搜索"颜色"类型筛选 → 仅颜色卡 | 通过 | `ft-check/05–06` |

说明：晾衣绳是 `WS_EX_NOACTIVATE` + 分层透明窗口，Windows UI Automation / CUA 的
窗口捕获对其不可见（`capture_app` 返回 no tree），因此该窗口的交互用**屏幕坐标点击 +
全屏截图**验证；搜索、设置、预览等普通窗口由 computer-use 直接驱动（元素级点击/输入）。

## 5. 实机联调发现并修复的缺陷（6 项，均有提交）

1. **采集丢失**：外部程序（PowerShell `Set-Clipboard`）多格式写入时最后一次通知到达即 stale，
   整代被丢弃（日志 `RaceDetected stale-notification`，clips=0）。
   修复：stale 时按最新序列最多重试 4 次（15ms 间隔），采集稳定代。
2. **搜索窗口崩溃**：XAML 初始化时 `ComboBoxItem IsSelected` 触发 `SelectionChanged`，
   `_viewModel` 尚未赋值 → NullReferenceException，应用退出。
   修复：事件处理器空值保护。
3. **卡片文字重叠**：「原始内容不可用」标记与正文同一区域叠字；链接卡预览区对 Link 不可见
   （链接卡空白）。
   修复：模板可见性改为 `Text|Link`，不可用标记仅在 `!IsAvailable` 时出现在文本区内。
4. **主题不生效**：卡片用 `StaticResource` 捕获旧画刷，且启动时从未应用已保存主题。
   修复：画刷改 `DynamicResource`，创建晾衣绳时统一 `ApplyTheme`。
5. **置顶顺序与窗口遮挡**：新卡片插到置顶卡之上；预览/搜索/设置窗口被置顶的晾衣绳遮挡、
   顶部越出工作区。
   修复：按置顶分组插入；子窗口 Topmost + 前台化 + 夹取到工作区。
6. **采集失败提示写在隐藏窗口上**：`OnGenerationProcessed` 直接调用窗口的 `ShowStatus`，
   绕过了"sticky 先上屏"的 App 包装器——超限文本被拒绝后用户永远看不到原因
   （日志有 `RejectedTooLarge`，屏幕无提示）。
   修复：统一走 `App.ShowStatus`，失败提示先 `ShowShelf` 再显示；实机复测
   `e2e-check/02` 确认晾衣绳自动带出。

## 6. 未自动化 / 待实机确认

- 自动粘贴的焦点恢复在提权/UWP/远程桌面下的行为（ADR-009，默认关闭）：需人工在目标应用验证。
- OLE 拖出到 Explorer/Office/微信等目标的真实接收：需人工拖拽验证（本次未覆盖）。
- 托盘图标右键菜单的鼠标操作：托盘由 Explorer 承载，CUA 无法稳定绑定；服务层菜单构建已由冒烟与单测覆盖。
- 多显示器混合 DPI、任务栏停靠位置：需实机切换显示器验证（DA-012）。
