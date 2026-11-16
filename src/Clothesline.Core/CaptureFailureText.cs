namespace Clothesline.Core;

/// <summary>
/// User-facing text for a capture generation that produced no card. Kept in
/// Core so the wording for each admission decision is testable without a WPF
/// message loop; the shelf only supplies the toast surface.
/// </summary>
public static class CaptureFailureText
{
    /// <summary>Failure code raised by the reader when CF_HDROP exceeds the
    /// 100-path limit (distinct from a payload that is simply too large).</summary>
    public const string FileListTooManyPathsCode = "file-list-too-many-paths";

    public static string For(ClipboardAdmissionDecision decision, string? failureCode) => decision switch
    {
        ClipboardAdmissionDecision.RejectedTooLarge when failureCode == FileListTooManyPathsCode
            => "一次复制的文件超过 100 个，未采集",
        ClipboardAdmissionDecision.RejectedTooLarge => "有一条内容过大，未采集",
        ClipboardAdmissionDecision.ReadFailed => "有一条内容未能读取，未采集",
        _ => "有一条内容未能采集",
    };
}
