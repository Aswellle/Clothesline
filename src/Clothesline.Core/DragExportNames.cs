namespace Clothesline.Core;

/// <summary>Names for files exported from the shelf to drag targets.</summary>
public static class DragExportNames
{
    /// <summary>Friendly image export name: 图片_yyyyMMdd_HHmmss_xxxx.png, where
    /// the trailing four hex digits come from the clip id to disambiguate.</summary>
    public static string ImageFileName(long capturedAtUtcMs, Guid id) =>
        $"图片_{DateTimeOffset.FromUnixTimeMilliseconds(capturedAtUtcMs).ToLocalTime():yyyyMMdd_HHmmss}_{id.ToString("N")[..4]}.png";
}
