namespace Clothesline.Core;

/// <summary>Names for files exported from the shelf to drag targets.</summary>
public static class DragExportNames
{
    /// <summary>Friendly image export name: 图片_yyyyMMdd_HHmmss_xxxx.png. Named
    /// by the entry's last-copy time, so re-copying an entry mints a fresh
    /// export file; the trailing four hex digits come from the clip id.</summary>
    public static string ImageFileName(long lastCopiedAtUtcMs, Guid id) =>
        $"图片_{DateTimeOffset.FromUnixTimeMilliseconds(lastCopiedAtUtcMs).ToLocalTime():yyyyMMdd_HHmmss}_{id.ToString("N")[..4]}.png";
}
