using Clothesline.Core;
using Clothesline.Storage;

namespace Clothesline.App;

/// <summary>
/// Composes capture into storage: validate payloads (Core validators), classify,
/// fingerprint-dedup, stage payload files, atomically promote, insert into SQLite
/// and apply retention. Serialized by a semaphore — SQLite writes stay single-writer.
/// </summary>
public sealed class CapturePipeline : IClipHistorySink
{
    private readonly ClipRepository _repository;
    private readonly PayloadStore _payloads;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly RetentionOptions _retentionOptions = new();

    /// <summary>Raised after a card was created or refreshed (capture worker thread).</summary>
    public event EventHandler<ClipEntry>? ClipStored;

    public CapturePipeline(ClipRepository repository, PayloadStore payloads)
    {
        _repository = repository;
        _payloads = payloads;
    }

    public async Task<ClipEntry?> CaptureAsync(CapturedGeneration generation, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return CaptureCore(generation, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private ClipEntry? CaptureCore(CapturedGeneration generation, CancellationToken cancellationToken)
    {
        var textPayload = generation.Payloads.FirstOrDefault(p =>
            p.FormatId == ClipboardFormats.CfUnicodeText);

        if (textPayload is null)
        {
            return null; // Only text is captured in this slice.
        }

        if (!PayloadValidators.TryValidateUnicodeText(textPayload.Data, out var text, out _))
        {
            return null;
        }

        if (text is null || ClipClassifier.IsWhitespaceOnly(text))
        {
            return null;
        }

        var kind = ClipClassifier.ClassifyText(text);
        var preview = ClipClassifier.BuildTextPreview(text);
        var fingerprint = ClipboardPolicy.ComputeFingerprint(kind,
            generation.Payloads.Select(p => (p.FormatName, p.Data)));

        cancellationToken.ThrowIfCancellationRequested();

        // Content dedup: same fingerprint refreshes the existing card.
        var existing = _repository.FindByFingerprint(fingerprint);
        if (existing is not null)
        {
            var refreshed = new ClipEntry
            {
                Id = existing.Id,
                Fingerprint = existing.Fingerprint,
                Kind = existing.Kind,
                PreviewText = existing.PreviewText,
                DisplayTitle = existing.DisplayTitle,
                SourceName = generation.SourceName,
                SourceExecutable = generation.SourceExecutable,
                CopiedAtUtcMs = existing.CopiedAtUtcMs,
                LastCopiedAtUtcMs = generation.CopiedAtUtcMs,
                Pinned = existing.Pinned,
                PayloadBytes = existing.PayloadBytes,
                ThumbnailRelativePath = existing.ThumbnailRelativePath,
                FileListJson = existing.FileListJson,
                Formats = existing.Formats,
            };
            _repository.UpsertByFingerprint(new ClipEntry
            {
                Id = existing.Id,
                Fingerprint = existing.Fingerprint,
                LastCopiedAtUtcMs = generation.CopiedAtUtcMs,
                SourceName = generation.SourceName,
                SourceExecutable = generation.SourceExecutable,
            });
            ClipStored?.Invoke(this, refreshed);
            return refreshed;
        }

        // New card: stage files first, promote, then insert inside one flow.
        var entry = new ClipEntry
        {
            Fingerprint = fingerprint,
            Kind = kind,
            PreviewText = preview,
            DisplayTitle = kind == ClipKind.Link && Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri)
                ? ClipClassifier.BuildLinkTitle(uri)
                : null,
            SourceName = generation.SourceName,
            SourceExecutable = generation.SourceExecutable,
            CopiedAtUtcMs = generation.CopiedAtUtcMs,
            LastCopiedAtUtcMs = generation.CopiedAtUtcMs,
            PayloadBytes = generation.Payloads.Sum(p => (long)p.Data.Length),
        };

        var staged = _payloads.StagePayloads(entry.Id,
            generation.Payloads.Select(p => (p.FormatId, p.FormatName, p.Data)).ToList());
        try
        {
            entry.Formats = staged.Select(s => new ClipFormatRecord(s.FormatId, s.FormatName, s.RelativePath, s.ByteLength, s.Sha256)).ToList();
            _payloads.PromoteStaging(entry.Id);
            _repository.InsertWithFormats(entry);
        }
        catch
        {
            // Compensation: never leave valid metadata without complete payloads.
            _payloads.AbortStaging(entry.Id);
            _payloads.DeletePayloads(entry.Id);
            throw;
        }

        ApplyRetention();
        ClipStored?.Invoke(this, entry);
        return entry;
    }

    private void ApplyRetention()
    {
        foreach (var (id, paths) in _repository.ApplyRetention(_retentionOptions))
        {
            _payloads.DeletePayloads(id);
            _ = paths;
        }
    }
}
