using Clothesline.Core;

namespace Clothesline.App;

/// <summary>
/// Payload/thumbnail cleanup shared by the delete, undo and clear-unpinned
/// paths. Extracted from the App composition so the orchestration — which
/// file goes, which shared thumbnail must survive — is covered by tests
/// instead of living only inside private WPF handlers.
/// </summary>
internal static class CardCleanup
{
    /// <summary>Drops the payload directory and thumbnail of a card whose
    /// database row is already gone. The thumbnail is content-hash shared:
    /// the file is kept while any surviving card still references it.</summary>
    public static void DropCardFiles(
        IClipRepository repository,
        IPayloadStore payloads,
        Guid clipId,
        string? thumbnailRelativePath)
    {
        payloads.DeletePayloads(clipId);
        if (!repository.IsThumbnailReferenced(thumbnailRelativePath))
        {
            payloads.DeleteThumbnail(thumbnailRelativePath);
        }
    }

    /// <summary>Drops a batch of payload files and thumbnails whose rows were
    /// just deleted (clear-unpinned). Payload files go through the store's
    /// validated delete path; thumbnails survive while still referenced.</summary>
    public static void DropOrphanedFiles(
        IClipRepository repository,
        IPayloadStore payloads,
        IEnumerable<string> payloadPaths,
        IEnumerable<string> thumbnailPaths)
    {
        foreach (var path in payloadPaths)
        {
            payloads.DeletePayloadFile(path);
        }

        foreach (var thumbnail in thumbnailPaths)
        {
            if (!repository.IsThumbnailReferenced(thumbnail))
            {
                payloads.DeleteThumbnail(thumbnail);
            }
        }
    }
}
