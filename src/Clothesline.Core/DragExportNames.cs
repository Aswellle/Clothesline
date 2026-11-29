namespace Clothesline.Core;

/// <summary>Names for files exported from the shelf to drag targets.</summary>
public static class DragExportNames
{
    /// <summary>Friendly image export name: 图片_yyyyMMdd_HHmmss_xxxxxxxx.png. The
    /// stamp must be the drag-start moment (not the card's last-copy time) and
    /// the trailing eight hex digits a per-drag session value: two drags of the
    /// same card mint different files, so the second drop can never land on the
    /// first drop's target file and raise an Explorer replace/skip dialog that
    /// blocks every later drop into that folder until answered.</summary>
    public static string ImageFileName(long dragStartedAtUtcMs, Guid dragSession) =>
        $"图片_{DateTimeOffset.FromUnixTimeMilliseconds(dragStartedAtUtcMs).ToLocalTime():yyyyMMdd_HHmmss}_{dragSession.ToString("N")[..8]}.png";
}
