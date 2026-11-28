using System.IO;
using Clothesline.Core;
using Clothesline.Storage;
using Xunit;

namespace Clothesline.Windows.Acceptance;

/// <summary>
/// Persistence, restart and capacity end-to-end: history survives process
/// restarts, retention evicts oldest unpinned entries, pinned entries survive.
/// </summary>
public class PersistenceAndRetentionE2ETests
{
    private static void SeedSettings(string dataRoot, AppSettings settings)
    {
        Directory.CreateDirectory(dataRoot);
        var database = new SqliteDatabase(Path.Combine(dataRoot, "history.sqlite"));
        database.Initialize();
        new SettingsStore(database).SaveApp(settings);
    }

    [RealClipboardFact]
    public void History_survives_application_restart()
    {
        using var temp = new TempDataRoot();

        using (var host = temp.StartHost())
        {
            ClipboardDriver.SetText("persist across restart");
            Assert.True(host.WaitForClipCount(1));
        }

        using (var restarted = temp.StartHost())
        {
            // No clipboard change after restart: the row must come from SQLite.
            Assert.True(restarted.WaitFor(() => restarted.CountClips() == 1));
            Assert.Equal("persist across restart", restarted.Single()!.PreviewText);
        }
    }

    [RealClipboardFact]
    public void Restart_does_not_duplicate_existing_history()
    {
        using var temp = new TempDataRoot();

        using (var host = temp.StartHost())
        {
            ClipboardDriver.SetText("single copy only");
            Assert.True(host.WaitForClipCount(1));
        }

        using (var restarted = temp.StartHost())
        {
            // FIFO ordering: once a brand-new copy is stored, the startup
            // catch-up (which reads the same clipboard state) has already run.
            // A duplicated history row would make the total three.
            ClipboardDriver.SetText("after-restart");
            Assert.True(restarted.WaitFor(() => restarted.CountClips() == 2),
                $"unexpected row count after restart: {restarted.CountClips()}");

            Assert.Equal(
                1,
                restarted.AllRows().Count(r => r.PreviewText == "single copy only"));
        }
    }

    [RealClipboardFact]
    public void Retention_evicts_oldest_unpinned_entries()
    {
        using var temp = new TempDataRoot();
        SeedSettings(temp.Root, new AppSettings { MaxEntries = 3 });

        using var host = temp.StartHost();

        // Copy one at a time and wait until the value is visible in storage:
        // rapid blind overwrites may legally coalesce into the newest
        // generation, which would make the retained set timing-dependent.
        for (var i = 1; i <= 5; i++)
        {
            var value = $"retention-{i}";
            ClipboardDriver.SetText(value);
            var expectedCount = Math.Min(i, 3);
            Assert.True(
                host.WaitFor(() =>
                    host.AllRows().Any(r => r.PreviewText == value) &&
                    host.CountClips() == expectedCount),
                $"retention-{i} was not captured with {expectedCount} retained rows");
        }

        Assert.True(
            host.WaitFor(() =>
            {
                var rows = host.AllRows();
                return rows.Count == 3 &&
                       rows.Any(r => r.PreviewText == "retention-5") &&
                       rows.Any(r => r.PreviewText == "retention-3");
            }),
            $"unexpected retained set: {string.Join(", ", host.AllRows().Select(r => r.PreviewText))}");

        var previews = host.AllRows().Select(r => r.PreviewText).ToList();
        Assert.Contains("retention-5", previews);
        Assert.Contains("retention-4", previews);
        Assert.Contains("retention-3", previews);
        Assert.DoesNotContain("retention-1", previews);
    }

    [RealClipboardFact]
    public void Pinned_entries_are_exempt_from_retention()
    {
        using var temp = new TempDataRoot();
        SeedSettings(temp.Root, new AppSettings { MaxEntries = 2 });

        using var host = temp.StartHost();

        ClipboardDriver.SetText("pinned-entry");
        Assert.True(host.WaitForClipCount(1));

        using (var connection = host.OpenDatabase())
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "UPDATE clips SET pinned = 1 WHERE preview_text = 'pinned-entry';";
            Assert.Equal(1, cmd.ExecuteNonQuery());
        }

        ClipboardDriver.SetText("after-pin-1");
        Assert.True(
            host.WaitFor(() => host.AllRows().Any(r => r.PreviewText == "after-pin-1")),
            "after-pin-1 was not captured");
        ClipboardDriver.SetText("after-pin-2");

        // Retention limits now govern the unpinned history only: with
        // MaxEntries = 2 both unpinned copies stay under the limit and the
        // pinned card is exempt on top of them.
        Assert.True(
            host.WaitFor(() =>
            {
                var current = host.AllRows();
                return current.Count == 3 &&
                       current.Any(r => r.PreviewText == "after-pin-1") &&
                       current.Any(r => r.PreviewText == "after-pin-2") &&
                       current.Any(r => r.PreviewText == "pinned-entry" && r.Pinned);
            }),
            $"unexpected retained set: {string.Join(", ", host.AllRows().Select(r => r.PreviewText))}");

        var rows = host.AllRows();
        Assert.Contains(rows, r => r.PreviewText == "pinned-entry" && r.Pinned);
        Assert.Contains(rows, r => r.PreviewText == "after-pin-2");
        // Both unpinned copies sit under MaxEntries = 2; the pinned card is
        // exempt on top of them.
        Assert.Contains(rows, r => r.PreviewText == "after-pin-1");
    }

    [RealClipboardFact]
    public void Pinned_state_survives_restart()
    {
        using var temp = new TempDataRoot();

        using (var host = temp.StartHost())
        {
            ClipboardDriver.SetText("pin me across restart");
            Assert.True(host.WaitForClipCount(1));

            using var connection = host.OpenDatabase();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = "UPDATE clips SET pinned = 1;";
            cmd.ExecuteNonQuery();
        }

        using (var restarted = temp.StartHost())
        {
            Assert.True(restarted.WaitFor(() => restarted.CountClips() == 1));
            Assert.True(restarted.Single()!.Pinned);
        }
    }

    [RealClipboardFact]
    public void Corrupt_payload_is_reported_unavailable_while_metadata_survives()
    {
        using var temp = new TempDataRoot();
        string payloadPath;
        string fingerprint;

        using (var host = temp.StartHost())
        {
            ClipboardDriver.SetText("payload will be corrupted");
            Assert.True(host.WaitForClipCount(1));
            var row = host.Single()!;
            fingerprint = row.Fingerprint;

            using var connection = host.OpenDatabase();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT relative_path FROM clip_formats WHERE clip_id = (SELECT id FROM clips LIMIT 1);";
            payloadPath = Path.Combine(host.DataRoot, (string)cmd.ExecuteScalar()!);
        }

        File.WriteAllText(payloadPath, "corrupted");

        using (var restarted = temp.StartHost())
        {
            Assert.True(restarted.WaitFor(() => restarted.CountClips() == 1));
            Assert.Equal(fingerprint, restarted.Single()!.Fingerprint);

            // The availability check must now report the payload as unavailable.
            var store = new PayloadStore(StoragePaths.FromRoot(restarted.DataRoot));
            using var connection = restarted.OpenDatabase();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT relative_path, byte_length, sha256 FROM clip_formats LIMIT 1;";
            using var reader = cmd.ExecuteReader();
            Assert.True(reader.Read());
            Assert.False(store.ValidatePayload(reader.GetString(0), reader.GetInt64(1), reader.GetString(2)));
        }

        GC.KeepAlive(temp);
    }
}
