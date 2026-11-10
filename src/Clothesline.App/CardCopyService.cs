using Clothesline.Core;
using System.IO;
using Clothesline.Storage;
using Clothesline.Windows;

namespace Clothesline.App;

/// <summary>
/// Copies a stored card back to the system clipboard. Payloads are validated
/// (length + SHA-256) before the write; corrupt payloads are skipped and never
/// written back. All repository and file work runs off the UI thread.
/// </summary>
public sealed class CardCopyService
{
    private readonly ClipRepository _repository;
    private readonly PayloadStore _payloads;
    private readonly IClipboardWriter _writer;

    public CardCopyService(ClipRepository repository, PayloadStore payloads, IClipboardWriter writer)
    {
        _repository = repository;
        _payloads = payloads;
        _writer = writer;
    }

    /// <summary>Returns a user-presentable status string for the copy attempt.</summary>
    public async Task<string> CopyToClipboardAsync(Guid clipId, CancellationToken cancellationToken)
    {
        var prepared = await Task.Run(() => PrepareSnapshot(clipId, cancellationToken), cancellationToken);
        if (!prepared.Success)
        {
            return prepared.Status;
        }

        var result = await _writer.WriteAsync(new StoredClipboardSnapshot(prepared.Payloads!), cancellationToken);
        return result.Success ? "已复制到剪贴板" : "复制失败";
    }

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
