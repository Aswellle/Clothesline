using Clothesline.Core;
using Clothesline.Storage;
using Xunit;

namespace Clothesline.Storage.Tests;

/// <summary>Settings persist as JSON in the settings table and survive a new store instance.</summary>
public class SettingsStoreTests
{
    private static (TempStorage Storage, SqliteDatabase Database) Create()
    {
        var storage = new TempStorage();
        var database = new SqliteDatabase(storage.Paths.DatabaseFile);
        database.Initialize();
        return (storage, database);
    }

    [Fact]
    public void App_settings_round_trip_through_a_new_store_instance()
    {
        var (storage, database) = Create();
        using var _ = storage;
        var settings = new AppSettings
        {
            ShowSourceName = false,
            ShowPreviewText = false,
            ShowImageThumbnails = false,
            MaskUrlQuery = true,
            HideFilePaths = true,
            HiddenContentStyle = "remove",
            AutoHideSeconds = 3,
            Theme = "dark",
            RopeTheme = "indigo",
            LastManualMonitor = @"\\.\DISPLAY2",
            ExcludedProcesses = new[] { "keepass.exe", "1password" },
        };

        new SettingsStore(database).SaveApp(settings);
        var restored = new SettingsStore(database).LoadApp();

        Assert.False(restored.ShowSourceName);
        Assert.False(restored.ShowPreviewText);
        Assert.False(restored.ShowImageThumbnails);
        Assert.True(restored.MaskUrlQuery);
        Assert.True(restored.HideFilePaths);
        Assert.Equal("remove", restored.HiddenContentStyle);
        Assert.Equal(3, restored.AutoHideSeconds);
        Assert.Equal("dark", restored.Theme);
        Assert.Equal("indigo", restored.RopeTheme);
        Assert.Equal(@"\\.\DISPLAY2", restored.LastManualMonitor);
        Assert.Equal(new[] { "keepass.exe", "1password" }, restored.ExcludedProcesses);
    }

    [Fact]
    public void Missing_settings_row_returns_defaults()
    {
        var (storage, database) = Create();
        using var _ = storage;

        var restored = new SettingsStore(database).LoadApp();

        Assert.True(restored.ShowPreviewText);
        Assert.Equal("blur", restored.HiddenContentStyle);
    }

    [Fact]
    public void Saving_again_replaces_the_previous_json()
    {
        var (storage, database) = Create();
        using var _ = storage;
        var store = new SettingsStore(database);

        store.SaveApp(new AppSettings { ShowPreviewText = false, HiddenContentStyle = "remove" });
        store.SaveApp(new AppSettings { ShowPreviewText = true, HiddenContentStyle = "blur" });

        var restored = store.LoadApp();
        Assert.True(restored.ShowPreviewText);
        Assert.Equal("blur", restored.HiddenContentStyle);
    }
}
