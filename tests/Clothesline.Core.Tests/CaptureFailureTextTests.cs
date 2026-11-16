using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

/// <summary>Wording for user-visible capture failures.</summary>
public class CaptureFailureTextTests
{
    [Fact]
    public void File_list_path_limit_gets_its_own_message()
    {
        Assert.Equal(
            "一次复制的文件超过 100 个，未采集",
            CaptureFailureText.For(
                ClipboardAdmissionDecision.RejectedTooLarge,
                CaptureFailureText.FileListTooManyPathsCode));
    }

    [Fact]
    public void Oversized_payload_keeps_the_size_message()
    {
        Assert.Equal(
            "有一条内容过大，未采集",
            CaptureFailureText.For(ClipboardAdmissionDecision.RejectedTooLarge, "payload-too-large"));
    }

    [Fact]
    public void Read_failure_and_fallback_are_distinct()
    {
        Assert.Equal(
            "有一条内容未能读取，未采集",
            CaptureFailureText.For(ClipboardAdmissionDecision.ReadFailed, "open-clipboard-failed"));
        Assert.Equal(
            "有一条内容未能采集",
            CaptureFailureText.For(ClipboardAdmissionDecision.RejectedUnsupported, "readable-formats-empty"));
    }
}
