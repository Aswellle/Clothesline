# 02 · 技术架构与模块契约

## 1. 技术决策

C# / WPF / XAML，Target Framework `net10.0-windows`；Win32 P/Invoke 用于剪贴板 listener、全局热键、窗口样式、进程来源、DPI 和 Shell 拖拽；SQLite 使用 `Microsoft.Data.Sqlite`，payload 使用应用数据目录内文件存储；不引入 Electron、React、Tauri、Rust、WebView、服务端或联网依赖；不使用大型 MVVM 框架，采用轻量 `INotifyPropertyChanged` / `ObservableCollection<T>`。

## 2. Solution 结构

```text
Clothesline.sln
src/
  Clothesline.App/             # WPF 启动、窗口、ViewModel、资源、托盘
  Clothesline.Core/            # 纯业务模型、策略、分类、搜索、限额
  Clothesline.Windows/         # Win32 P/Invoke 与 Windows 适配器
  Clothesline.Storage/         # SQLite repository、blob store、migration
tests/
  Clothesline.Core.Tests/
  Clothesline.Storage.Tests/
  Clothesline.Windows.Tests/
  Clothesline.Windows.Acceptance/
docs/
```

### 项目职责与引用方向

| 项目 | 引用 | 禁止职责 |
|---|---|---|
| Core | 无 UI / Win32 / SQLite 依赖 | 不触碰系统剪贴板，不访问文件系统 |
| Windows | Core | 不引用 WPF ViewModel，不持久化历史 |
| Storage | Core | 不调用 Win32，不操作窗口 |
| App | Core + Windows + Storage | 不把所有规则写进 code-behind |
| Tests | 被测项目 | 不在常规单测中修改用户真实剪贴板 |

引用方向：`App → (Core, Windows, Storage)`；`Windows → Core`；`Storage → Core`。Core 不得反向引用其他项目。

## 3. 组件清单

### Core

- `ClipEntry`：卡片业务实体。
- `ClipKind`：Text / Link / Image / Files。
- `ClipboardSnapshot`：一次采集的格式列表、sequence、source 与时间。
- `ClipboardFormatPayload`：允许保存的格式名称、字节数组、长度与 SHA-256。
- `ClipboardAdmissionDecision`：Accepted / RejectedPrivate / RejectedUnsupported / RejectedTooLarge / RaceDetected / ReadFailed。
- `ClipboardPolicy`：纯函数规则，不调用系统 API。
- `ClipClassifier`：识别 URL、文本、图片或文件。
- `ClipFingerprint`：稳定内容指纹。
- `RetentionPolicy`：最大记录数、总容量、单条容量、置顶豁免。
- `SearchQuery`：Unicode 规范化及匹配。

### Windows

- `ClipboardListenerWindow`：隐藏 HWND，注册/注销 listener，接收 WM_CLIPBOARDUPDATE。
- `ClipboardCaptureCoordinator`：sequence 合并、读取排队、竞态重试。
- `NativeClipboardReader`：只读取 whitelist 格式；复制 HGLOBAL 内容到托管内存；释放句柄。
- `NativeClipboardWriter`：把存储 payload 重新写回系统剪贴板。
- `ClipboardPrivacyInspector`：枚举格式名并检查排除 marker。
- `ClipboardOwnerResolver`：获取 owner HWND、PID、进程名/路径和图标；失败返回 Unknown。
- `GlobalHotkeyService`：RegisterHotKey / UnregisterHotKey。
- `ForegroundTargetTracker`：记录展开前台窗口轻量身份信息（HWND/PID），不读目标控件文字。
- `ShellDragSource`：OLE DoDragDrop（后续实现）。
- `DpiMonitorService`：monitor 与 DPI 适配。

### Storage

- `SqliteDatabase`：连接、PRAGMA、事务、schema 迁移。
- `ClipRepository`：元数据 CRUD、按时间排序、pin、清理。
- `PayloadStore`：payload staging、hash 命名、原子移动、删除、孤儿清理。
- `StorageBootstrapper`：创建目录、检查权限、启动修复。

### App

- `App.xaml.cs`：单实例与应用生命周期。
- `TrayIconService`：托盘菜单、显示/暂停/退出。
- `ClotheslineWindow`：透明顶部 overlay，不激活前台。
- `SearchWindow`：显式搜索时激活并聚焦输入框；与 overlay 分离。
- `SettingsWindow`：快捷键、捕获类型、容量、排除名单。
- `ClotheslineViewModel` / `ClipCardViewModel` / `SettingsViewModel`。

## 4. 线程模型

### UI 线程

只负责 WPF 渲染、ViewModel 更新、动画和窗口生命周期。不执行剪贴板格式读取、大型图片解码、OCR 或 SQLite 同步操作。

### Listener HWND 线程

建议专用 STA 线程建立隐藏 `HwndSource` / message-only HWND 并注册 listener。WM_CLIPBOARDUPDATE 回调只读取 sequence、将其放入有界并发队列、合并相同 sequence，然后立即返回。可根据真实实现改用 UI Dispatcher，但回调必须保持轻量，变更需写 ADR。

### Capture Worker

- 有界队列；背压时丢弃过期 sequence，不无限排队。
- 读取前记录 sequence，读取后再次检查；变化则丢弃整份 snapshot。
- `OpenClipboard` 失败有限退避（建议 10/20/40/80/160ms），最多五次。
- 不在持有 clipboard lock 时执行解码、hash 大文件、写 SQLite 或等待 UI。
- 原生格式读取先复制到托管 buffer，再关闭 clipboard，之后解码和持久化。

### Storage Worker

单一异步队列串行化 SQLite 写操作。WAL 可支持读写并发，但 repository 必须保证事务和连接生命周期一致。不要跨线程并发共享单个 SQLite connection。

## 5. 数据流

```text
External App Copy
       ↓
WM_CLIPBOARDUPDATE
       ↓
ClipboardListenerWindow
       ↓ sequence number
ClipboardCaptureCoordinator
       ↓
Privacy format inspection (before payload reads)
       ↓
NativeClipboardReader (whitelisted formats only)
       ↓
Validate payload size / handles / clipboard sequence
       ↓
Core classification + fingerprint
       ↓
PayloadStore staging → SQLite transaction
       ↓
ClipRepository event / immutable UI projection
       ↓
ClotheslineWindow cards
```

## 6. 关键服务接口（建议签名）

```csharp
public interface IClipboardListener : IAsyncDisposable
{
    event EventHandler<ClipboardChangedEventArgs>? ClipboardChanged;
    Task StartAsync(CancellationToken cancellationToken);
}

public interface IClipboardReader
{
    Task<ClipboardReadResult> ReadCurrentAsync(
        uint expectedSequence,
        CancellationToken cancellationToken);
}

public interface IClipboardWriter
{
    Task<ClipboardWriteResult> WriteAsync(
        StoredClipboardSnapshot snapshot,
        CancellationToken cancellationToken);
}

public interface IClipRepository
{
    Task<IReadOnlyList<ClipEntry>> GetRecentAsync(int limit, CancellationToken ct);
    Task UpsertAsync(ClipEntry entry, CancellationToken ct);
    Task SetPinnedAsync(Guid id, bool pinned, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
    Task ClearUnpinnedAsync(CancellationToken ct);
    Task ApplyRetentionAsync(RetentionOptions options, CancellationToken ct);
}
```

接口不得泄漏 Win32 handle 或 WPF 类型到 Core。

## 7. 异常策略

- 捕获失败：不终止应用；记录结构化错误代码，不记录剪贴板正文。
- DB 暂时不可写：保留短期有限内存队列，显示非阻塞提示；不可无限占内存。
- Blob 文件缺失：卡片显示不可用状态，允许删除；启动时执行孤儿/缺失文件诊断。
- 热键注册失败：显示冲突提示和修改快捷键入口。
- Clipboard busy：有限重试后放弃该 generation；不阻塞 UI。
- 解码异常：跳过预览但不得崩溃；原始 payload 只有通过准入策略才可保留。

## 8. 资源预算

后台空闲接近 0 CPU，不运行周期性全历史扫描；图片原图存 Blob，UI 使用缩略图；不把完整高分辨率位图绑定到全部卡片；搜索限制到默认 300 条，不引入全文搜索引擎；所有队列有界。
