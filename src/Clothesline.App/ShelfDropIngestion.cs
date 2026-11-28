using System.Windows;
using Clothesline.Core;

namespace Clothesline.App;

/// <summary>
/// Turns a drop on the shelf into a capture: builds validated payloads off the
/// UI thread, tags them with the "拖入" source, and routes an unrecognised or
/// rejected drop to the sticky status toast. Kept out of the app composition
/// so the flow can be tested without a live clipboard or database.
/// </summary>
public sealed class ShelfDropIngestion
{
    private readonly IClipHistorySink _sink;
    private readonly Action<string, ToastCategory, bool> _showStatus;

    public ShelfDropIngestion(IClipHistorySink sink, Action<string, ToastCategory, bool> showStatus)
    {
        _sink = sink;
        _showStatus = showStatus;
    }

    public async Task HandleAsync(IDataObject data, CancellationToken cancellationToken = default)
    {
        // Honour an already-cancelled token before touching the data object,
        // matching the pipeline's cancellation contract.
        cancellationToken.ThrowIfCancellationRequested();

        // IDataObject is an STA OLE object handed out by the Drop event, and
        // a dropped BitmapSource is not frozen: extraction (including the PNG
        // encode) must stay on the UI thread, or COM marshalling can fail and
        // turn a perfectly valid drop into a bogus "no recognisable content"
        // rejection.
        var payloads = ShelfDropPayloads.Build(data);
        if (payloads.Count == 0)
        {
            _showStatus("没有可识别的拖入内容", ToastCategory.Warning, true);
            return;
        }

        var generation = new CapturedGeneration(
            0,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            "拖入",
            null,
            payloads);

        ClipEntry? entry;
        try
        {
            // Payload staging (fsync writes) and retention run on a worker so
            // the UI thread only renders the outcome.
            entry = await Task.Run(
                async () => await _sink.CaptureAsync(generation, cancellationToken),
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // A storage failure must read as an honest rejection, not vanish
            // as an unobserved fire-and-forget task.
            entry = null;
        }

        if (entry is null)
        {
            _showStatus("拖入内容未采集", ToastCategory.Failure, true);
        }
    }
}
