using System.IO;
using Clothesline.Core;
using Clothesline.Storage;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Clothesline.Windows.Acceptance;

/// <summary>Locates the app binary and creates isolated, disposable data roots.</summary>
internal static class TestEnvironment
{
    public static string AppExePath
    {
        get
        {
            var fromEnv = Environment.GetEnvironmentVariable("CLOTHESLINE_APP_EXE");
            if (!string.IsNullOrWhiteSpace(fromEnv) && File.Exists(fromEnv))
            {
                return fromEnv;
            }

            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null)
            {
                var candidate = Path.Combine(
                    dir.FullName, "src", "Clothesline.App", "bin", "Debug", "net10.0-windows", "Clothesline.App.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                var releaseCandidate = Path.Combine(
                    dir.FullName, "src", "Clothesline.App", "bin", "Release", "net10.0-windows", "Clothesline.App.exe");
                if (File.Exists(releaseCandidate))
                {
                    return releaseCandidate;
                }

                dir = dir.Parent;
            }

            throw new FileNotFoundException(
                "Clothesline.App.exe not found; build src/Clothesline.App or set CLOTHESLINE_APP_EXE.");
        }
    }
}

/// <summary>Isolated data root per test; deleted on dispose.</summary>
internal sealed class TempDataRoot : IDisposable
{
    public TempDataRoot()
    {
        Root = Path.Combine(Path.GetTempPath(), "clothesline-e2e", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    /// <summary>
    /// Starts the shipping app against this data root. The startup catch-up is
    /// switched OFF here: a real-clipboard suite cannot inherit whatever the
    /// previous test left on the clipboard, or that content would become a
    /// card and every count assertion would race it. Tests seed their own
    /// settings; this merges the switch into whatever they stored.
    /// </summary>
    public ClotheslineAppHost StartHost()
    {
        var database = new SqliteDatabase(Path.Combine(Root, "history.sqlite"));
        database.Initialize();
        var store = new SettingsStore(database);
        store.SaveApp(store.LoadApp() with { StartupCatchUpEnabled = false });
        return ClotheslineAppHost.Start(Root, TestEnvironment.AppExePath);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
