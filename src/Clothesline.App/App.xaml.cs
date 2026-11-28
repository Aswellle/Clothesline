using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Clothesline.App.ViewModels;
using Clothesline.Core;
using Clothesline.Storage;
using Clothesline.Windows;

namespace Clothesline.App;

/// <summary>App data root under %LOCALAPPDATA%; overridable for tests and portable use.</summary>
public static class AppDataLocations
{
    public const string VendorFolderName = "ClotheslineDev";
    public const string DataRootEnvVar = "CLOTHESLINE_DATA_ROOT";

    public static string DefaultRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        VendorFolderName);

    /// <summary>
    /// Resolves the data root: --data-root argument, then CLOTHESLINE_DATA_ROOT,
    /// then %LOCALAPPDATA%\ClotheslineDev (portable/test override, no admin).
    /// </summary>
    public static string Resolve(string[] args)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--data-root", StringComparison.OrdinalIgnoreCase))
            {
                var value = args[i + 1].Trim().Trim('"');
                if (value.Length > 0)
                {
                    return Path.GetFullPath(value);
                }
            }
        }

        var env = Environment.GetEnvironmentVariable(DataRootEnvVar);
        return string.IsNullOrWhiteSpace(env) ? DefaultRoot : Path.GetFullPath(env.Trim());
    }
}

public partial class App : Application
{
    private SqliteDatabase? _database;
    private ClipRepository? _repository;
    private PayloadStore? _payloads;
    private CapturePipeline? _pipeline;
    private Win32ClipboardListener? _listener;
    private ClipboardCaptureCoordinator? _coordinator;
    private GlobalHotkeyService? _hotkey;
    private TrayIconService? _tray;
    private ClotheslineWindow? _shelfWindow;
    private SearchWindow? _searchWindow;
    private SettingsWindow? _settingsWindow;
    private CardCopyService? _copyService;
    private CardDragService? _dragService;
    private PaddleOcrProvider? _ocrProvider;
    private ImageOcrWorker? _ocrWorker;
    private SettingsStore? _settingsStore;
    private AppSettings _settings = new();
    private Mutex? _singleInstanceMutex;
    private SafeLog? _log;
    private string _dataRoot = AppDataLocations.DefaultRoot;
    private bool _e2eHeadless;
    private bool _paused;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _dataRoot = AppDataLocations.Resolve(e.Args);
        _e2eHeadless = e.Args.Contains("--e2e-headless", StringComparer.OrdinalIgnoreCase);

        // Single instance (FR-001); E2E hosts run isolated data roots side by side.
        if (!_e2eHeadless)
        {
            _singleInstanceMutex = new Mutex(initiallyOwned: true, @"Local\Clothesline.SingleInstance.9f3a", out var createdNew);
            if (!createdNew)
            {
                MessageBox.Show("Clothesline 已在运行。", "Clothesline", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown(0);
                return;
            }
        }

        if (e.Args.Contains("--smoke-exit"))
        {
            Shutdown(0);
            return;
        }

        var smokeStart = e.Args.Contains("--smoke-start");
        if (smokeStart)
        {
            SmokeTrace("startup-begin");
        }

        try
        {
            StartServices();
        }
        catch (Exception ex)
        {
            // Corrupt database, unwritable data directory, native registration
            // failure: report and exit cleanly instead of crashing unhandled.
            _log?.Error("startup", $"{ex.GetType().Name}: data layer unavailable");
            MessageBox.Show(
                $"Clothesline 启动失败：本地数据层不可用。\n\n{ex.GetType().Name}\n\n" +
                "请检查 %LOCALAPPDATA%\\ClotheslineDev 目录权限，或将其重命名后重试（历史数据保留）。",
                "Clothesline", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        if (smokeStart)
        {
            SmokeTrace("services-started");
            Thread.Sleep(1500);
            SmokeTrace("shutdown-begin");
            Shutdown(0);
            return;
        }

        ScheduleE2EQuitIfRequested(e.Args);
        WriteE2EReadyFileIfRequested(e.Args);
        OpenRequestedWindows(e.Args);
    }

    /// <summary>
    /// Automation entry points: --open-search / --open-settings / --show-shelf
    /// open the corresponding UI right after services start.
    /// </summary>
    private void OpenRequestedWindows(string[] args)
    {
        if (_e2eHeadless)
        {
            return;
        }

        if (args.Contains("--open-search", StringComparer.OrdinalIgnoreCase))
        {
            Dispatcher.BeginInvoke(OpenSearchWindow);
        }

        if (args.Contains("--open-settings", StringComparer.OrdinalIgnoreCase))
        {
            Dispatcher.BeginInvoke(OpenSettingsWindow);
        }

        if (args.Contains("--show-shelf", StringComparer.OrdinalIgnoreCase))
        {
            Dispatcher.BeginInvoke(() => EnsureShelfWindow().ShowShelf());
        }
    }

    /// <summary>Test hook: --e2e-ready &lt;path&gt; marks the moment services are live.</summary>
    private static void WriteE2EReadyFileIfRequested(string[] args)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--e2e-ready", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    File.WriteAllText(args[i + 1], DateTimeOffset.UtcNow.ToString("O"));
                }
                catch (IOException)
                {
                    // Readiness signalling must never break startup.
                }
            }
        }
    }

    /// <summary>Test hook: --quit-after &lt;ms&gt; exits cleanly after a bounded run.</summary>
    private void ScheduleE2EQuitIfRequested(string[] args)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--quit-after", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(args[i + 1], out var ms) && ms > 0)
            {
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    Shutdown(0);
                };
                timer.Start();
            }
        }
    }

    private void StartServices()
    {
        var paths = StorageBootstrapper.EnsureDirectories(_dataRoot);
        _log = new SafeLog(paths.Logs);

        _database = new SqliteDatabase(paths.DatabaseFile);
        _database.Initialize();
        _repository = new ClipRepository(_database);
        _payloads = new PayloadStore(paths);

        _settingsStore = new SettingsStore(_database);
        _settings = _settingsStore.LoadApp();

        var allClips = _repository.GetAll();
        _payloads.CleanupOrphans(
            allClips.Select(c => c.Id).ToHashSet(),
            allClips
                .Where(c => c.ThumbnailRelativePath is not null)
                .Select(c => Path.GetFileName(c.ThumbnailRelativePath!))
                .ToHashSet(StringComparer.OrdinalIgnoreCase));

        _pipeline = new CapturePipeline(_repository, _payloads, new WpfThumbnailProvider(paths.Thumbnails), () => _settings);
        _pipeline.ClipStored += OnClipStored;

        _listener = new Win32ClipboardListener();
        _listener.ListenerExited += OnListenerExited;
        _listener.StartAsync(CancellationToken.None).GetAwaiter().GetResult();

        // Writes are owned by the hidden listener window (docs/03 §5).
        _copyService = new CardCopyService(_repository, _payloads, new NativeClipboardWriter(() => _listener?.WindowHandle ?? IntPtr.Zero));
        _dragService = new CardDragService(_repository, _payloads);
        _ocrProvider = new PaddleOcrProvider();
        _ocrWorker = new ImageOcrWorker(
            _ocrProvider, _repository, _payloads, () => _settings,
            msg => _log?.Info("ocr", msg)); // timings and counts only, never content
        CardDragService.CleanupDragDirectory();

        _coordinator = new ClipboardCaptureCoordinator(new NativeClipboardReader(), _pipeline);
        _coordinator.Diagnostic = code => _log?.Info("capture", code);
        _coordinator.GenerationProcessed += OnGenerationProcessed;
        // The startup catch-up re-reads the clipboard's current state once:
        // content copied before launch (autostart + immediate copy) or while
        // the pipeline was still coming up is not silently lost. User can
        // turn this off in settings ("启动时捕获当前剪贴板").
        //
        // Start runs the whole catch-up synchronously (fsync writes, SHA-256,
        // thumbnail decode, SQLite) before the capture worker starts — heavy
        // work that must not run on the UI thread, so the start itself moves
        // to a worker while the rest of service startup continues. Inside
        // Start the ordering (catch-up first, then worker) still serializes
        // the pipeline exactly as before.
        _ = Task.Run(() =>
        {
            try
            {
                _coordinator.Start(_listener, runStartupCatchUp: _settings.StartupCatchUpEnabled);
            }
            catch (Exception ex)
            {
                _log?.Warn("capture", $"start failed: {ex.GetType().Name}");
            }
        });

        if (_e2eHeadless)
        {
            // Headless capture host: no hotkey, tray or shelf (tests drive the
            // real listener + pipeline + storage only).
            return;
        }

        _hotkey = new GlobalHotkeyService();
        _hotkey.Activated += OnHotkeyActivated;
        _hotkey.RegistrationFailed += (_, message) => Dispatcher.Invoke(() => ShowStatus($"快捷键注册失败：{message}", sticky: true, category: ToastCategory.Failure));
        _hotkey.HookInstallationFailed += (_, message) => _log?.Warn("hotkey", $"chord hook unavailable: degraded to RegisterHotKey ({message})");
        _hotkey.ServiceExited += (_, reason) => _log?.Warn("hotkey", $"service exited: {reason}");
        _hotkey.Start(new HotkeyCombination(_settings.HotkeyModifiers, _settings.HotkeyVirtualKey));

        _tray = new TrayIconService();
        _tray.Activated += OnHotkeyActivated;
        _tray.MenuSelected += OnTrayMenuSelected;
        _tray.TrayExited += (_, reason) => _log?.Warn("tray", $"exited: {reason}");
        _tray.Start("Clothesline 剪贴板晾衣绳", BuildTrayMenu());

        var shelf = EnsureShelfWindow();
        shelf.SetAutoHide(_settings.AutoHideSeconds);
        shelf.SetHotkeyHint(HotkeyText.Describe(_settings.HotkeyModifiers, _settings.HotkeyVirtualKey));
    }

    private IReadOnlyList<(int Id, string Label, bool Checked, bool Enabled)> BuildTrayMenu() => new[]
    {
        (1, $"显示晾衣绳（{HotkeyText.Describe(_settings.HotkeyModifiers, _settings.HotkeyVirtualKey)}）", false, true),
        (2, _paused ? "继续采集" : "暂停采集", _paused, true),
        (3, "搜索历史", false, true),
        (4, "设置", false, true),
        (5, "撤销最近移除", false, _lastRemoved is not null),
        (6, "退出", false, true),
    };

    private void OnTrayMenuSelected(object? sender, int id)
    {
        Dispatcher.Invoke(() =>
        {
            switch (id)
            {
                case 1:
                    {
                        // Manual show honours the display the user last chose;
                        // capture-triggered shows keep following the foreground.
                        var shelf = EnsureShelfWindow();
                        shelf.ShowShelfHere(_settings.LastManualMonitor);
                        RememberManualMonitor(shelf.LastShownMonitorDevice);
                        break;
                    }
                case 2:
                    TogglePaused();
                    break;
                case 3:
                    OpenSearchWindow();
                    break;
                case 4:
                    OpenSettingsWindow();
                    break;
                case 5:
                    _ = UndoLastRemovalAsync();
                    break;
                case 6:
                    Shutdown(0);
                    break;
            }
        });
    }

    private void TogglePaused()
    {
        _paused = !_paused;
        if (_coordinator is not null)
        {
            _coordinator.Paused = _paused;
        }

        _tray?.UpdateMenu(BuildTrayMenu());
        EnsureShelfWindow().SetPaused(_paused);
        ShowStatus(_paused ? "已暂停采集" : "已恢复采集", category: ToastCategory.Info);
    }

    private void OnHotkeyActivated(object? sender, EventArgs e)
    {
        // BeginInvoke, never Invoke: the ADR-015 chord hook raises this from a
        // low-level keyboard hook whose callback must return immediately — a
        // synchronous wait on the UI thread would stall input and get the
        // hook removed by the system.
        Dispatcher.BeginInvoke(() => EnsureShelfWindow().ToggleShelf());
    }

    private int _listenerRestarts;

    private void OnListenerExited(object? sender, string reason)
    {
        _log?.Warn("listener", $"exited: {reason}");
        if (_e2eHeadless)
        {
            // Headless capture host: no hotkey, tray or shelf — a listener
            // exit must not materialise the UI (its restart path calls
            // EnsureShelfWindow) inside the test host.
            return;
        }
        // The listener thread raises this synchronously from its own teardown
        // (Win32ClipboardListener.ThreadProc finally). It must NOT block on
        // this callback: a Dispatcher.Invoke here would deadlock — the UI
        // thread inside RestartListenerAsync joins the very thread that is
        // waiting for this call to return. BeginInvoke lets the listener
        // thread finish its exit while the UI picks the restart up after.
        Dispatcher.BeginInvoke(() =>
        {
            if (_listenerRestarts >= 3)
            {
                ShowStatus("剪贴板监听已停止，请重启应用", sticky: true, category: ToastCategory.Failure);
                return;
            }

            _listenerRestarts++;
            ShowStatus("剪贴板监听中断，正在恢复…", category: ToastCategory.Warning);
            _ = RestartListenerAsync();
        });
    }

    private async Task RestartListenerAsync()
    {
        try
        {
            var old = _listener;
            if (old is not null)
            {
                await old.StopAsync();
                await old.DisposeAsync();
            }

            var listener = new Win32ClipboardListener();
            listener.ListenerExited += OnListenerExited;
            await listener.StartAsync(CancellationToken.None);
            _listener = listener;
            _coordinator?.AttachListener(listener);

            _log?.Info("listener", "restarted");
            ShowStatus("剪贴板监听已恢复", category: ToastCategory.Success);
        }
        catch (Exception)
        {
            _log?.Error("listener", "restart-failed");
            ShowStatus("剪贴板监听恢复失败", sticky: true, category: ToastCategory.Failure);
        }
    }

    private ClotheslineWindow EnsureShelfWindow()
    {
        if (_shelfWindow is null)
        {
            var payloads = _payloads;
            var viewModel = new ClotheslineViewModel(
                entry => entry.Formats.Count > 0 && entry.Formats.All(f => payloads!.PayloadFileExists(f.RelativePath, f.ByteLength)),
                entry => payloads!.ResolveThumbnailFullPath(entry.ThumbnailRelativePath),
                () => _settings.ToDisplayOptions());

            // The copy handler reads _shelfWindow at invocation time (click),
            // after the field has been assigned.
            var dragService = _dragService;
            var dropIngestion = new ShelfDropIngestion(_pipeline!, (message, category, sticky) => ShowStatus(message, sticky, category));
            _shelfWindow = new ClotheslineWindow(
                viewModel,
                async card =>
                {
                    var copyService = _copyService;
                    var shelf = _shelfWindow;
                    if (copyService is null || shelf is null)
                    {
                        return;
                    }

                    var result = await copyService.CopyToClipboardAsync(card.Id, CancellationToken.None);

                    if (result.Succeeded && _settings.AutoPaste)
                    {
                        result = await AutoPasteService.TryPasteAfterCopyAsync(
                            shelf.LastForeground, result);
                    }

                    shelf.ShowStatus(result.Text, sticky: !result.Succeeded, category: result.Succeeded ? ToastCategory.Success : ToastCategory.Failure);
                },
                card => dragService?.BuildDragDataAsync(card, CancellationToken.None) ?? Task.FromResult<DataObject?>(null));
            _shelfWindow.SearchRequested += (_, _) => OpenSearchWindow();
            _shelfWindow.PinRequested += (_, card) => _ = GuardAsync(() => TogglePinAsync(card));
            _shelfWindow.DeleteRequested += (_, card) => _ = GuardAsync(() => DeleteCardAsync(card));
            _shelfWindow.ClearRequested += (_, _) => _ = GuardAsync(ClearUnpinnedAsync);
            _shelfWindow.ImagePreviewRequested += (_, card) => _ = GuardAsync(() => OpenImagePreviewAsync(card));
            _shelfWindow.FullTextRequested += (_, card) => _ = GuardAsync(() => OpenFullTextAsync(card));
            _shelfWindow.CopyPngRequested += (_, card) => _ = GuardAsync(() => CopyAsPngAsync(card));
            _shelfWindow.OcrRequested += (_, card) => _ = GuardAsync(() => RecognizeCardAsync(card));
            _shelfWindow.CopyOcrTextRequested += (_, card) => _ = GuardAsync(() => CopyOcrTextAsync(card));
            _shelfWindow.ShelfDropReceived += (_, data) => _ = GuardAsync(() => dropIngestion.HandleAsync(data));
            _shelfWindow.ApplyTheme(ThemeHelper.Resolve(_settings.Theme), _settings.RopeTheme);
            ThemeTokens.ApplyToApplication(ThemeHelper.Resolve(_settings.Theme));
            _shelfWindow.SetAutoHide(_settings.AutoHideSeconds);
            _ = GuardAsync(RefreshCardsAsync);
        }

        return _shelfWindow;
    }

    private Task TogglePinAsync(ViewModels.ClipCardViewModel card) => TogglePinByIdAsync(card.Id);

    private async Task TogglePinByIdAsync(Guid id)
    {
        if (_repository is null)
        {
            return;
        }

        var (pinAllowed, updated) = await Task.Run(() =>
        {
            var entry = _repository.GetById(id);
            if (entry is null)
            {
                return (false, (ClipEntry?)null);
            }

            if (!entry.Pinned && !RetentionPolicy.CanPin(_repository.GetAll(), new RetentionOptions()))
            {
                return (false, (ClipEntry?)null);
            }

            _repository.SetPinned(id, !entry.Pinned);
            entry.Pinned = !entry.Pinned;
            return (true, entry);
        });

        if (!pinAllowed || updated is null)
        {
            // A rejected pin is a failed user action: the sticky failure
            // makes App.ShowStatus raise the (possibly hidden) shelf so the
            // feedback is actually seen — a non-sticky warning fired while
            // the shelf is hidden (e.g. behind the search window) vanishes
            // without a trace.
            ShowStatus("置顶数量已达上限", sticky: true, category: ToastCategory.Failure);
            return;
        }

        // Surgical move: re-project just this card and slide it to the pinned
        // boundary instead of rebuilding the whole strip (no scroll jump).
        EnsureShelfWindow().ViewModel.ApplyCaptured(updated);
    }

    private ClipEntry? _lastRemoved;

    private Task DeleteCardAsync(ViewModels.ClipCardViewModel card) => DeleteByIdAsync(card.Id);

    private MessageBoxResult ShowDeleteConfirm() =>
        ShowConfirm("确定删除这条历史吗？可在托盘菜单撤销一次。");

    /// <summary>
    /// Which window a confirmation box should be owned by. Pure so the rule
    /// (search before shelf; a window mid exit-fade does not qualify; a
    /// window that never loaded never qualifies) is testable without a
    /// desktop. The search window outranks the shelf because the shelf stays
    /// interactive while a search-owned box is up — the box must follow the
    /// window the gesture came from.
    /// </summary>
    /// <param name="searchLoaded">The search window has finished loading.</param>
    /// <param name="searchVisible">The search window is shown and not fading out.</param>
    /// <param name="shelfLoaded">The shelf window has finished loading.</param>
    /// <param name="shelfVisible">The shelf window is shown and not fading out.</param>
    /// <returns>"search", "shelf", or null (no owner).</returns>
    internal static string? ChooseConfirmOwner(
        bool searchLoaded, bool searchVisible, bool shelfLoaded, bool shelfVisible)
    {
        if (searchLoaded && searchVisible)
        {
            return "search";
        }

        return shelfLoaded && shelfVisible ? "shelf" : null;
    }

    /// <summary>
    /// Owns a confirmation box to the window the user is looking at. An
    /// ownerless box opened from the shelf (a topmost WS_EX_NOACTIVATE tool
    /// window) can land behind the foreground app, where the user never sees
    /// it and a destructive action silently never runs; an owned box always
    /// sits above its owner and inherits its topmost state. While the box is
    /// up the shelf is held (and hides requested meanwhile are deferred), or
    /// the box would lose its owner the same way.
    /// </summary>
    private MessageBoxResult ShowConfirm(string text)
    {
        var ownerName = ChooseConfirmOwner(
            _searchWindow is { IsLoaded: true },
            _searchWindow is { Visibility: Visibility.Visible },
            _shelfWindow is { IsLoaded: true },
            _shelfWindow is { Visibility: Visibility.Visible, IsFadingOut: false });
        var owner = ownerName switch
        {
            "search" => (Window?)_searchWindow,
            "shelf" => _shelfWindow,
            _ => null,
        };
        var shelf = _shelfWindow;

        if (owner is null)
        {
            return MessageBox.Show(text, "Clothesline", MessageBoxButton.OKCancel,
                MessageBoxImage.Question, MessageBoxResult.Cancel, MessageBoxOptions.None);
        }

        using var _ = shelf?.HoldForModal();
        return MessageBox.Show(owner, text, "Clothesline", MessageBoxButton.OKCancel,
            MessageBoxImage.Question, MessageBoxResult.Cancel, MessageBoxOptions.None);
    }

    /// <summary>Deletes one history entry by id after confirmation; returns
    /// true when the row was actually removed (false = cancelled).</summary>
    private async Task<bool> DeleteByIdAsync(Guid id)
    {
        if (_repository is null || _payloads is null)
        {
            return false;
        }

        // A stale card (deleted elsewhere, shelf not yet refreshed) must not
        // open a confirm dialog or clobber the pending undo slot.
        var entry = await Task.Run(() => _repository.GetById(id));
        if (entry is null)
        {
            _shelfWindow?.ViewModel.Remove(id);
            return false;
        }

        var confirm = ShowDeleteConfirm();
        if (confirm != MessageBoxResult.OK)
        {
            return false;
        }

        // Keep payload files of the most recent removal for one-level undo;
        // the startup orphan sweep removes them when the app exits without undo.
        await Task.Run(() => _repository.Delete(id));

        var previous = _lastRemoved;
        _lastRemoved = entry;
        if (previous is not null)
        {
            // The superseded copy is now unrecoverable: drop its payload files
            // AND its thumbnail, otherwise the thumbnail lingers for the whole
            // session (the startup sweep only runs on the next launch).
            await Task.Run(() =>
            {
                _payloads.DeletePayloads(previous.Id);
                // The thumbnail is shared by content hash: only drop the file
                // when no surviving card still references it.
                if (!_repository.IsThumbnailReferenced(previous.ThumbnailRelativePath))
                {
                    _payloads.DeleteThumbnail(previous.ThumbnailRelativePath);
                }
            });
        }

        _tray?.UpdateMenu(BuildTrayMenu());
        _shelfWindow?.ViewModel.Remove(id);
        return true;
    }

    private async Task UndoLastRemovalAsync()
    {
        if (_repository is null || _payloads is null || _lastRemoved is null)
        {
            return;
        }

        var entry = _lastRemoved;
        var repo = _repository;
        var payloads = _payloads;
        try
        {
            await Task.Run(() =>
            {
                var existing = repo.FindByFingerprint(entry.Fingerprint);
                if (existing is not null)
                {
                    // Same content was captured again meanwhile: refresh it and
                    // discard the removed copy's payload files (and thumbnail —
                    // the refreshed row keeps its own, this one is a duplicate).
                    repo.UpsertByFingerprint(new ClipEntry
                    {
                        Id = existing.Id,
                        Fingerprint = existing.Fingerprint,
                        LastCopiedAtUtcMs = entry.LastCopiedAtUtcMs,
                        SourceName = entry.SourceName,
                        SourceExecutable = entry.SourceExecutable,
                    });
                    payloads.DeletePayloads(entry.Id);
                    // Same content hash means the surviving row may hold the
                    // very same thumbnail file — keep it while referenced.
                    if (!repo.IsThumbnailReferenced(entry.ThumbnailRelativePath))
                    {
                        payloads.DeleteThumbnail(entry.ThumbnailRelativePath);
                    }
                }
                else
                {
                    // Payload files were kept on disk, so the row restores as-is.
                    repo.InsertWithFormats(entry);
                }
            });

            _lastRemoved = null;
            _tray?.UpdateMenu(BuildTrayMenu());
            ShowStatus("已恢复上一条删除", category: ToastCategory.Success);
            _ = GuardAsync(RefreshCardsAsync);
        }
        catch (Exception)
        {
            ShowStatus("恢复失败：内容已不可用", sticky: true, category: ToastCategory.Failure);
        }
    }

    private async Task ClearUnpinnedAsync()
    {
        if (_repository is null || _payloads is null)
        {
            return;
        }

        var confirm = ShowConfirm("确定清空所有未置顶的历史吗？此操作不可撤销。");
        if (confirm != MessageBoxResult.OK)
        {
            return;
        }

        var (_, paths, thumbnails) = await Task.Run(() => _repository.ClearUnpinned());
        await Task.Run(() =>
        {
            foreach (var path in paths)
            {
                TryDeletePayloadFile(path);
            }

            foreach (var thumbnail in thumbnails)
            {
                // Pinned cards survive the clear and may share this file.
                if (!_repository.IsThumbnailReferenced(thumbnail))
                {
                    _payloads.DeleteThumbnail(thumbnail);
                }
            }
        });

        _ = GuardAsync(RefreshCardsAsync);
    }

    private void TryDeletePayloadFile(string relativePath)
    {
        try
        {
            var fullPath = Path.Combine(_dataRoot, relativePath);
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
                var dir = Path.GetDirectoryName(fullPath);
                if (dir is not null && Directory.GetFiles(dir).Length == 0 &&
                    dir.StartsWith(Path.Combine(_dataRoot, "payloads"), StringComparison.OrdinalIgnoreCase))
                {
                    Directory.Delete(dir);
                }
            }
        }
        catch (IOException)
        {
            // Payload cleanup is best-effort; startup orphan cleanup will retry.
        }
    }

    private void OpenSearchWindow()
    {
        // Graceful handoff: let the shelf finish its exit before the search
        // panel rises, so the two never fight for attention.
        var shelfWasVisible = _shelfWindow is { Visibility: Visibility.Visible };
        _shelfWindow?.HideShelf();
        if (_searchWindow is null || !_searchWindow.IsLoaded)
        {
            var payloads = _payloads;

            // Original source paths in file cards can point at dead network
            // shares; probing them takes seconds. Cache answers per search
            // session so repeated keystrokes re-project instantly (a fresh
            // search window rebuilds the cache and re-checks).
            var sourceProbeCache = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>(StringComparer.Ordinal);

            _searchWindow = new SearchWindow(
                () => Task.Run(() => _repository?.GetRecent(300) ?? (IReadOnlyList<ClipEntry>)Array.Empty<ClipEntry>()),
                entry => entry.Formats.Count > 0 && entry.Formats.All(f =>
                    payloads!.PayloadFileExists(f.RelativePath, f.ByteLength)),
                entry => payloads!.ResolveThumbnailFullPath(entry.ThumbnailRelativePath),
                () => _settings.ToDisplayOptions(),
                async card =>
                {
                    var copyService = _copyService;
                    return copyService is null
                        ? CopyResult.Failure("复制服务不可用")
                        : await copyService.CopyToClipboardAsync(card.Id, CancellationToken.None);
                },
                ReportSearchOutcome,
                async row => await TogglePinByIdAsync(row.Id),
                async row => await DeleteByIdAsync(row.Id),
                path => sourceProbeCache.GetOrAdd(path, p => File.Exists(p) || Directory.Exists(p)));
        }

        if (shelfWasVisible)
        {
            // Wait for the shelf's exit fade to finish before the panel rises.
            var open = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(ClotheslineWindow.FadeOutMilliseconds + 30),
            };
            open.Tick += (_, _) =>
            {
                open.Stop();
                ShowSearchWindow();
            };
            open.Start();
        }
        else
        {
            ShowSearchWindow();
        }
    }

    private void ShowSearchWindow()
    {
        if (_searchWindow is null)
        {
            return;
        }

        _searchWindow.Show();
        _searchWindow.Activate();
        _searchWindow.Focus();
        Win32.BringToForeground(new System.Windows.Interop.WindowInteropHelper(_searchWindow).Handle);
        _ = GuardAsync(() => _searchWindow.ViewModel.ReloadAsync());
    }

    /// <summary>Reports a search outcome on the shelf so the toast is visible
    /// where the user's attention returns after the panel closes.</summary>
    private void ReportSearchOutcome(CopyResult result)
    {
        var shelf = EnsureShelfWindow();
        shelf.ShowShelf();
        shelf.ShowStatus(result.Text, sticky: !result.Succeeded, category: result.Succeeded ? ToastCategory.Success : ToastCategory.Failure);
    }

    private async Task OpenFullTextAsync(ViewModels.ClipCardViewModel card)
    {
        var copyService = _copyService;
        if (copyService is null)
        {
            return;
        }

        var text = await copyService.GetTextAsync(card.Id, CancellationToken.None);
        if (string.IsNullOrEmpty(text))
        {
            ShowStatus("内容不可用", category: ToastCategory.Warning);
            return;
        }

        var title = card.Kind == ClipKind.Link ? card.DisplayTitle : (card.PreviewText ?? "文本");
        var viewer = new FullTextWindow(text, title);
        viewer.Show();
    }

    private async Task OpenImagePreviewAsync(ViewModels.ClipCardViewModel card)
    {
        var copyService = _copyService;
        if (copyService is null)
        {
            return;
        }

        var png = await copyService.GetPreviewPngAsync(card.Id, CancellationToken.None);
        if (png is null)
        {
            ShowStatus("图片不可用", category: ToastCategory.Warning);
            return;
        }

        var viewer = await ImagePreviewWindow.CreateAsync(
            png, card.DisplayTitle.Length > 0 ? card.DisplayTitle : "图片");
        viewer.Show();
    }

    private async Task CopyAsPngAsync(ViewModels.ClipCardViewModel card)
    {
        var copyService = _copyService;
        var shelf = _shelfWindow;
        if (copyService is null || shelf is null)
        {
            return;
        }

        var result = await copyService.CopyAsPngAsync(card.Id, CancellationToken.None);
        shelf.ShowStatus(result.Text, sticky: !result.Succeeded, category: result.Succeeded ? ToastCategory.Success : ToastCategory.Failure);
    }

    /// <summary>
    /// Runs local OCR on demand for one image card (right-click → 识别图中文字).
    /// Works regardless of the OcrSearchEnabled default so the user can try the
    /// feature before enabling background recognition; results join search.
    /// </summary>
    private async Task RecognizeCardAsync(ViewModels.ClipCardViewModel card)
    {
        var provider = _ocrProvider;
        var payloads = _payloads;
        var repository = _repository;
        var shelf = _shelfWindow;
        if (provider is null || shelf is null || payloads is null || repository is null)
        {
            return;
        }

        // Sticky feedback throughout: first-use model loading takes seconds,
        // and the shelf auto-hides (default 8s) — a transient toast would land
        // on a hidden window and the user would see nothing at all. Sticky
        // also keeps the shelf raised for the whole operation.
        shelf.ShowStatus("正在识别图中文字…", sticky: true, category: ToastCategory.Info);
        var png = await Task.Run(() => ImagePayloadReader.TryReadPng(
            repository.GetById(card.Id), payloads, CancellationToken.None));
        if (png is null)
        {
            shelf.ShowStatus("图片不可用", sticky: true, category: ToastCategory.Warning);
            return;
        }

        var recognition = await provider.RecognizeAsync(png, CancellationToken.None);
        if (recognition is null || string.IsNullOrWhiteSpace(recognition.Text))
        {
            shelf.ShowStatus("未能识别出文字", sticky: true, category: ToastCategory.Warning);
            return;
        }

        // The SQLite write stays off the UI thread; the continuation after
        // this await returns to the dispatcher for the shelf update.
        await Task.Run(() => repository.SetOcrText(card.Id, recognition.Text));
        shelf.ShowStatus($"已识别 {recognition.Text.Length} 字，可搜索或复制", sticky: true, category: ToastCategory.Success);
        await RefreshCardsAsync();
    }

    /// <summary>
    /// Wraps a fire-and-forget card action so an exception becomes a failure
    /// toast instead of an unobserved task; the menu click cannot surface it.
    /// </summary>
    private async Task GuardAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            // Cancellation is not an operation failure — nothing to report.
        }
        catch (Exception)
        {
            _shelfWindow?.ShowStatus("操作失败", sticky: true, category: ToastCategory.Failure);
        }
    }

    /// <summary>Copies the recognised text of an image card to the clipboard.</summary>
    private async Task CopyOcrTextAsync(ViewModels.ClipCardViewModel card)
    {
        var repository = _repository;
        var shelf = _shelfWindow;
        if (shelf is null || repository is null)
        {
            return;
        }

        var writer = new NativeClipboardWriter(() => _listener?.WindowHandle ?? IntPtr.Zero);
        // Match the file-wide convention: repository reads run on a worker.
        var text = await Task.Run(() => repository.GetById(card.Id)?.OcrText);
        if (string.IsNullOrEmpty(text))
        {
            shelf.ShowStatus("该卡片还没有识别文字", category: ToastCategory.Warning);
            return;
        }

        var bytes = System.Text.Encoding.Unicode.GetBytes(text + "\0");
        var result = await writer.WriteAsync(
            new StoredClipboardSnapshot(new[]
            {
                new ClipboardPayload(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT", bytes),
            }),
            CancellationToken.None);
        shelf.ShowStatus(result.Success ? "已复制识别文字" : "复制失败",
            sticky: !result.Success, category: result.Success ? ToastCategory.Success : ToastCategory.Failure);
    }

    private async Task RefreshCardsAsync()
    {
        var repo = _repository;
        if (repo is null)
        {
            return;
        }

        // Repository read runs off the UI thread; the VM update lands back on it.
        var entries = await Task.Run(() => repo.GetRecent(300));
        EnsureShelfWindow().ViewModel.Reset(entries);
    }

    private void OnGenerationProcessed(object? sender, CaptureOutcome outcome)
    {
        // Stored entries are handled once, via CapturePipeline.ClipStored —
        // that event covers every sink path (listener generations, catch-up
        // and drops), while this one would deliver the same entry a second
        // time and duplicate the shelf rebuild and OCR enqueue.
        if (!outcome.UserRelevantFailure || _e2eHeadless)
        {
            return; // privacy rejections and pause stay silent by design
        }

        var message = CaptureFailureText.For(outcome.Decision, outcome.FailureCode);

        _log?.Warn("capture", $"user-visible capture failure: {outcome.Decision} code={outcome.FailureCode}");
        // Go through the app wrapper: a sticky failure must bring the shelf on
        // screen, otherwise the message is written onto a hidden window.
        Dispatcher.BeginInvoke(() => ShowStatus(message, sticky: true, category: ToastCategory.Failure));
    }

    private void OnClipStored(object? sender, ClipEntry entry)
    {
        if (entry is null)
        {
            return;
        }

        // OCR runs in the background even for headless capture hosts, so the
        // E2E suite can exercise the whole recognise → store → search chain.
        if (entry.Kind == ClipKind.Image)
        {
            _ocrWorker?.Enqueue(entry.Id);
        }

        if (_e2eHeadless)
        {
            return; // headless capture host has no UI to update
        }

        Dispatcher.Invoke(() =>
        {
            var shelf = EnsureShelfWindow();
            shelf.ViewModel.ApplyCaptured(entry);
            // Auto-show yields to games and presentations; hotkey always works.
            if (_settings.AutoShowOnCopy && !FullscreenDetection.IsForegroundFullscreen())
            {
                shelf.ShowShelf();
            }
        });
    }

    private void OpenSettingsWindow()
    {
        if (_settingsWindow is null || !_settingsWindow.IsLoaded)
        {
            _settingsWindow = new SettingsWindow(
                () => _settings,
                async settings =>
                {
                    var hotkeyChanged = settings.HotkeyModifiers != _settings.HotkeyModifiers ||
                                        settings.HotkeyVirtualKey != _settings.HotkeyVirtualKey;

                    if (hotkeyChanged && _hotkey is not null &&
                        !_hotkey.TryChangeCombination(new HotkeyCombination(settings.HotkeyModifiers, settings.HotkeyVirtualKey)))
                    {
                        return false; // keep old settings
                    }

                    var ocrTurnedOn = settings.OcrSearchEnabled && !_settings.OcrSearchEnabled;
                    _settings = settings;
                    // The SQLite write stays off the UI thread; the settings
                    // window awaits this callback before it closes.
                    await Task.Run(() => _settingsStore?.SaveApp(settings));
                    if (ocrTurnedOn)
                    {
                        // Backfill reads the whole table before its first await;
                        // keep that off the UI thread.
                        var queued = await Task.Run(() => _ocrWorker?.Backfill() ?? 0);
                        if (queued > 0)
                        {
                            EnsureShelfWindow().ShowStatus($"已开始为 {queued} 张历史图片识别文字", ToastCategory.Info);
                        }
                    }
                    AutoStartHelper.SetEnabled(settings.AutoStart);
                    _tray?.UpdateMenu(BuildTrayMenu());
                    var shelf = EnsureShelfWindow();
                    shelf.ApplyTheme(ThemeHelper.Resolve(settings.Theme), settings.RopeTheme);
                    ThemeTokens.ApplyToApplication(ThemeHelper.Resolve(settings.Theme));
                    shelf.SetAutoHide(settings.AutoHideSeconds);
                    shelf.SetHotkeyHint(HotkeyText.Describe(settings.HotkeyModifiers, settings.HotkeyVirtualKey));
                    _ = GuardAsync(RefreshCardsAsync);
                    await Task.CompletedTask;
                    return true;
                });
        }

        _settingsWindow.Show();
        _settingsWindow.Activate();
        Win32.BringToForeground(new System.Windows.Interop.WindowInteropHelper(_settingsWindow).Handle);
    }

    private void ShowStatus(string message, bool sticky = false, ToastCategory category = ToastCategory.Info)
    {
        var shelf = EnsureShelfWindow();
        if (sticky)
        {
            // A failure the user cannot see is not sticky — bring the shelf up.
            shelf.ShowShelf();
        }

        shelf.ShowStatus(message, category, sticky);
    }

    /// <summary>
    /// Persists the display the user explicitly asked the shelf onto (docs/01
    /// §5 P2: 显示器布局记忆). Copy-triggered shows never write this field, so
    /// they keep following the foreground window.
    /// </summary>
    private void RememberManualMonitor(string? device)
    {
        if (string.IsNullOrWhiteSpace(device) || device == _settings.LastManualMonitor)
        {
            return;
        }

        _settings = _settings with { LastManualMonitor = device };
        var settings = _settings;
        var store = _settingsStore;
        if (store is null)
        {
            return;
        }

        // SQLite write on a worker thread; failures degrade to a log line so
        // the fire-and-forget task never becomes unobserved.
        _ = Task.Run(() =>
        {
            try
            {
                store.SaveApp(settings);
            }
            catch (Exception ex)
            {
                _log?.Warn("settings", $"monitor memory write failed: {ex.GetType().Name}");
            }
        });
    }

    private static void SmokeTrace(string message)
    {
        try
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "clothesline-smoke.log"),
                $"{DateTime.Now:HH:mm:ss.fff} {message}\n");
        }
        catch (Exception)
        {
            // Tracing must never break startup.
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _log?.Info("app", "exiting");
        _tray?.Dispose();
        _hotkey?.Dispose();
        _coordinator?.Dispose();
        if (_listener is not null)
        {
            _listener.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
            _listener.DisposeAsync().GetAwaiter().GetResult();
        }

        base.OnExit(e);
    }
}
