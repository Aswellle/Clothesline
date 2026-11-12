using Clothesline.Core;
using System.IO;
using Clothesline.Windows;

namespace Clothesline.App;

/// <summary>
/// Copies a stored card back to the system clipboard. Payloads are validated
/// (length + SHA-256) before the write; corrupt payloads are skipped and never
/// written back. All repository and file work runs off the UI thread.
/// Storage is consumed through its contracts so copy outcomes can be tested
/// against fakes instead of a live database.
/// </summary>
public sealed class CardCopyService
{
    private readonly IClipRepository _repository;
    private readonly IPayloadStore _payloads;
    private readonly IClipboardWriter _writer;

    public CardCopyService(IClipRepository repository, IPayloadStore payloads, IClipboardWriter writer)
    {
        _repository = repository;
        _payloads = payloads;
        _writer = writer;
    }

    /// <summary>Copies the card back to the clipboard and reports the outcome.</summary>
    public async Task<CopyResult> CopyToClipboardAsync(Guid clipId, CancellationToken cancellationToken)
    {
        var prepared = await Task.Run(() => PrepareSnapshot(clipId, cancellationToken), cancellationToken);
        if (!prepared.Success)
        {
            return CopyResult.Failure(prepared.Status);
        }

        var result = await _writer.WriteAsync(new StoredClipboardSnapshot(prepared.Payloads!), cancellationToken);
        return result.Success ? CopyResult.Success("已复制到剪贴板") : CopyResult.Failure("复制失败");
    }

    /// <summary>
    /// Copies an image card as PNG (docs/00 §5.2 P1: 复制为 PNG). PNG payloads
    /// pass through; DIB/DIBV5 are converted.
    /// </summary>
    public async Task<CopyResult> CopyAsPngAsync(Guid clipId, CancellationToken cancellationToken)
    {
        var png = await GetPreviewPngAsync(clipId, cancellationToken);
        if (png is null)
        {
            return CopyResult.Failure("图片不可用");
        }

        var result = await _writer.WriteAsync(
            new StoredClipboardSnapshot(new[] { new ClipboardPayload(0, "PNG", png) }), cancellationToken);
        return result.Success ? CopyResult.Success("已复制为 PNG") : CopyResult.Failure("复制失败");
    }

    /// <summary>Returns the stored Unicode text of a text/link card for the
    /// full-text viewer; null when the entry is gone (preview fallback kept).</summary>
    public Task<string?> GetTextAsync(Guid clipId, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return TextPayloadReader.Read(_repository.GetById(clipId), _payloads);
        }, cancellationToken);

    /// <summary>Returns the image payload as PNG bytes for preview/copy; null when unavailable.</summary>
    public Task<byte[]?> GetPreviewPngAsync(Guid clipId, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var entry = _repository.GetById(clipId);
            if (entry is null)
            {
                return null;
            }

            foreach (var format in entry.Formats)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Only image representations qualify: an entry that also keeps
                // text or other formats must never be exported as PNG bytes.
                var isDib = format.FormatId is ClipboardFormats.CfDib or ClipboardFormats.CfDibV5;
                var isPng = format.FormatName.Equals(ClipboardFormats.PngFormatName, StringComparison.OrdinalIgnoreCase);
                if (!isDib && !isPng)
                {
                    continue;
                }

                if (!_payloads.ValidatePayload(format.RelativePath, format.ByteLength, format.Sha256))
                {
                    continue;
                }

                var bytes = _payloads.ReadPayload(format.RelativePath);
                if (isDib)
                {
                    var converted = CardDragService.ConvertDibToPng(bytes);
                    if (converted is not null)
                    {
                        return converted;
                    }
                }
                else
                {
                    return bytes; // PNG payload passes through
                }
            }

            return null;
        }, cancellationToken);

    private (bool Success, string Status, List<ClipboardPayload>? Payloads) PrepareSnapshot(Guid clipId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var entry = _repository.GetById(clipId);
        if (entry is null)
        {
            return (false, "该卡片已被删除", null);
        }

        var payloads = new List<ClipboardPayload>();
        foreach (var format in entry.Formats)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!_payloads.ValidatePayload(format.RelativePath, format.ByteLength, format.Sha256))
            {
                continue; // missing/corrupt: skip this representation
            }

            try
            {
                payloads.Add(new ClipboardPayload(format.FormatId, format.FormatName, _payloads.ReadPayload(format.RelativePath)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }
        }

        if (payloads.Count == 0)
        {
            return (false, "原始内容不可用", null);
        }

        return (true, string.Empty, payloads);
    }
}
