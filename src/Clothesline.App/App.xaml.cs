using System.IO;
using System.Windows;
using Clothesline.Core;
using Clothesline.Storage;
using Clothesline.Windows;

namespace Clothesline.App;

/// <summary>App data root under %LOCALAPPDATA%; overridable for tests and portable use.</summary>
public static class AppDataLocations
{
    public const string VendorFolderName = "ClotheslineDev";

    public static string DefaultRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        VendorFolderName);
}

public partial class App : Application
{
    private SqliteDatabase? _database;
    private ClipRepository? _repository;
    private PayloadStore? _payloads;
    private CapturePipeline? _pipeline;
    private Win32ClipboardListener? _listener;
    private ClipboardCaptureCoordinator? _coordinator;

    protected override void OnStartup(StartupEventArgs e)
    {
        SmokeTrace($"on-startup args=[{string.Join(' ', e.Args)}]");
        base.OnStartup(e);

        if (e.Args.Contains("--smoke-exit"))
        {
            Shutdown(0);
            return;
        }

        if (e.Args.Contains("--smoke-start"))
        {
            // Diagnostic startup: full service wiring, brief soak, clean shutdown.
            SmokeTrace("startup-begin");
            try
            {
                StartServices();
                SmokeTrace("services-started");
                Thread.Sleep(1500);
            }
            finally
            {
                SmokeTrace("shutdown-begin");
                Shutdown(0);
            }

            return;
        }

        StartServices();
    }

    private void StartServices()
    {
        var paths = StorageBootstrapper.EnsureDirectories(AppDataLocations.DefaultRoot);

        _database = new SqliteDatabase(paths.DatabaseFile);
        _database.Initialize();
        _repository = new ClipRepository(_database);
        _payloads = new PayloadStore(paths);
        _payloads.CleanupOrphans(_repository.GetAllIds());

        _pipeline = new CapturePipeline(_repository, _payloads);

        _coordinator = new ClipboardCaptureCoordinator(new NativeClipboardReader(), _pipeline);
        _listener = new Win32ClipboardListener();
        _listener.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        _coordinator.Start(_listener);
    }

    private static void SmokeTrace(string message)
    {
        try
        {
            File.AppendAllText(@"C:\Users\welle\AppData\Local\Temp\clothesline-smoke.log",
                $"{DateTime.Now:HH:mm:ss.fff} {message}\n");
        }
        catch (Exception)
        {
            // Tracing must never break startup.
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _coordinator?.Dispose();
        if (_listener is not null)
        {
            _listener.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
            _listener.DisposeAsync().GetAwaiter().GetResult();
        }

        base.OnExit(e);
    }
}
