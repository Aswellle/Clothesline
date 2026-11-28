using System.IO;
using System.Text;
using Xunit;

namespace Clothesline.Windows.Acceptance;

/// <summary>
/// Privacy boundary end-to-end: marker-bearing generations must not reach
/// storage, and no clipboard body may appear in the diagnostic log.
/// </summary>
public class PrivacyE2ETests
{
    private const string SecretToken = "SECRET-E2E-TOKEN-9f3a1";

    [RealClipboardFact]
    public void ExcludeContentFromMonitorProcessing_blocks_capture_and_logs_no_body()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetTextPlus(
            SecretToken,
            ("ExcludeClipboardContentFromMonitorProcessing", Array.Empty<byte>()));

        // Wait for the rejection decision in the log instead of a fixed
        // sleep: an undispatched notification would otherwise pass the
        // zero-clip assertion for the wrong reason (vacuous pass).
        Assert.True(host.WaitForLogLine("decision=RejectedPrivate"),
            "the privacy rejection never reached the capture diagnostic log.");
        Assert.Equal(0, host.CountClips());
        AssertLogHasNoBody(host);
    }

    [RealClipboardFact]
    public void CanIncludeInClipboardHistory_zero_blocks_capture()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetTextPlus(
            SecretToken,
            ("CanIncludeInClipboardHistory", new byte[] { 0, 0, 0, 0 }));

        // Wait for the rejection decision in the log instead of a fixed
        // sleep: an undispatched notification would otherwise pass the
        // zero-clip assertion for the wrong reason (vacuous pass).
        Assert.True(host.WaitForLogLine("decision=RejectedPrivate"),
            "the privacy rejection never reached the capture diagnostic log.");
        Assert.Equal(0, host.CountClips());
        AssertLogHasNoBody(host);
    }

    [RealClipboardFact]
    public void CanIncludeInClipboardHistory_one_allows_capture()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetTextPlus(
            "allowed-by-flag",
            ("CanIncludeInClipboardHistory", new byte[] { 1, 0, 0, 0 }));

        Assert.True(host.WaitForClipCount(1));
        Assert.Equal("allowed-by-flag", host.Single()!.PreviewText);
    }

    [RealClipboardFact]
    public void Nspasteboard_concealed_marker_blocks_capture()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetTextPlus(
            SecretToken,
            ("org.nspasteboard.ConcealedType", Encoding.UTF8.GetBytes("1")));

        // Wait for the rejection decision in the log instead of a fixed
        // sleep: an undispatched notification would otherwise pass the
        // zero-clip assertion for the wrong reason (vacuous pass).
        Assert.True(host.WaitForLogLine("decision=RejectedPrivate"),
            "the privacy rejection never reached the capture diagnostic log.");
        Assert.Equal(0, host.CountClips());
        AssertLogHasNoBody(host);
    }

    [RealClipboardFact]
    public void Internal_writeback_marker_blocks_self_capture()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetTextPlus(
            SecretToken,
            ("Clothesline.Internal.v1", new byte[] { 1, 0, 0, 0 }));

        // Wait for the rejection decision in the log instead of a fixed
        // sleep: an undispatched notification would otherwise pass the
        // zero-clip assertion for the wrong reason (vacuous pass).
        Assert.True(host.WaitForLogLine("decision=RejectedPrivate"),
            "the privacy rejection never reached the capture diagnostic log.");
        Assert.Equal(0, host.CountClips());
    }

    [RealClipboardFact]
    public void Password_like_format_name_blocks_capture()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetTextPlus(
            SecretToken,
            ("com.vendor.PasswordField", new byte[] { 1 }));

        // Wait for the rejection decision in the log instead of a fixed
        // sleep: an undispatched notification would otherwise pass the
        // zero-clip assertion for the wrong reason (vacuous pass).
        Assert.True(host.WaitForLogLine("decision=RejectedPrivate"),
            "the privacy rejection never reached the capture diagnostic log.");
        Assert.Equal(0, host.CountClips());
    }

    private static void AssertLogHasNoBody(ClotheslineAppHost host)
    {
        var logPath = Path.Combine(host.DataRoot, "logs", "clothesline.log");
        if (!File.Exists(logPath))
        {
            return;
        }

        var log = File.ReadAllText(logPath);
        Assert.DoesNotContain(SecretToken, log, StringComparison.Ordinal);
    }
}
