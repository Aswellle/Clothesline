using System.IO;
using System.Text.Json;

namespace Clothesline.Core;

/// <summary>
/// Composes capture into storage: validate payloads (Core validators), classify
/// with Files &gt; Image &gt; Link &gt; Text priority, fingerprint-dedup, stage payload
/// files, atomically promote, insert into the repository and apply retention.
/// Serialized by a semaphore — storage writes stay single-writer. All storage
/// access goes through Core interfaces so the pipeline is unit-testable.
/// </summary>
public sealed class CapturePipeline : IClipHistorySink
{
    private readonly IClipRepository _repository;
    private readonly IPayloadStore _payloads;
    private readonly IThumbnailProvider _thumbnails;
    private readonly Func<AppSettings> _settingsProvider;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Raised after a card was created or refreshed (capture worker thread).</summary>
    public event EventHandler<ClipEntry>? ClipStored;

    public CapturePipeline(
        IClipRepository repository,
        IPayloadStore payloads,
        IThumbnailProvider thumbnails,
        Func<AppSettings> settingsProvider)
    {
        _repository = repository;
        _payloads = payloads;
        _thumbnails = thumbnails;
        _settingsProvider = settingsProvider;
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
        var settings = _settingsProvider();

        // User exclusion list and per-type switches gate before anything persists.
        if (settings.IsProcessExcluded(generation.SourceName, generation.SourceExecutable))
        {
            return null;
        }

        // 1. Validate the payloads that determine the kind (priority: Files > Image > Link > Text).
        var hdrop = generation.Payloads.FirstOrDefault(p => p.FormatId == ClipboardFormats.CfHDrop);
        var png = generation.Payloads.FirstOrDefault(p => p.FormatName.Equals(ClipboardFormats.PngFormatName, StringComparison.OrdinalIgnoreCase));
        var dib = generation.Payloads.FirstOrDefault(p => p.FormatId == ClipboardFormats.CfDib);
        var dibV5 = generation.Payloads.FirstOrDefault(p => p.FormatId == ClipboardFormats.CfDibV5);
        var textPayload = generation.Payloads.FirstOrDefault(p => p.FormatId == ClipboardFormats.CfUnicodeText);

        if (hdrop is not null &&
            settings.CaptureFiles &&
            FileDropParser.TryParse(hdrop.Data, out var paths, out _))
        {
            return CaptureFiles(generation, paths, cancellationToken);
        }

        ClipboardPayload? imagePayload = null;
        var imageWidth = 0;
        var imageHeight = 0;
        if (png is not null && PayloadValidators.TryValidatePng(png.Data, out var pngW, out var pngH, out _))
        {
            imagePayload = png;
            imageWidth = pngW;
            imageHeight = pngH;
        }
        else if (dib is not null && DibValidator.TryValidate(dib.Data, allowV5Header: false, out var dibW, out var dibH, out _))
        {
            imagePayload = dib;
            imageWidth = dibW;
            imageHeight = dibH;
        }
        else if (dibV5 is not null && DibValidator.TryValidate(dibV5.Data, allowV5Header: true, out var dibV5W, out var dibV5H, out _))
        {
            imagePayload = dibV5;
            imageWidth = dibV5W;
            imageHeight = dibV5H;
        }

        if (imagePayload is not null)
        {
            return settings.CaptureImage
                ? CaptureImage(generation, imagePayload, imageWidth, imageHeight, cancellationToken)
                : null;
        }

        if (textPayload is not null &&
            settings.CaptureText &&
            PayloadValidators.TryValidateUnicodeText(textPayload.Data, out var text, out _) &&
            !string.IsNullOrEmpty(text) &&
            !ClipClassifier.IsWhitespaceOnly(text))
        {
            return CaptureText(generation, textPayload, text!, cancellationToken);
        }

        return null;
    }

    private ClipEntry? CaptureFiles(CapturedGeneration generation, string[] paths, CancellationToken cancellationToken)
    {
        var fingerprint = ClipboardPolicy.ComputeFingerprint(ClipKind.Files,
            generation.Payloads.Select(p => (p.FormatName, p.Data)));

        var existing = _repository.FindByFingerprint(fingerprint);
        if (existing is not null)
        {
            return RefreshExisting(existing, generation);
        }

        var fileListJson = JsonSerializer.Serialize(paths);
        var entry = new ClipEntry
        {
            Fingerprint = fingerprint,
            Kind = ClipKind.Files,
            PreviewText = string.Join("\n", paths.Take(2)),
            DisplayTitle = ClipClassifier.BuildFilesTitle(paths),
            SourceName = generation.SourceName,
            SourceExecutable = generation.SourceExecutable,
            CopiedAtUtcMs = generation.CopiedAtUtcMs,
            LastCopiedAtUtcMs = generation.CopiedAtUtcMs,
            PayloadBytes = generation.Payloads.Sum(p => (long)p.Data.Length),
            FileListJson = fileListJson,
        };

        return InsertNew(entry, generation, cancellationToken);
    }

    private ClipEntry? CaptureImage(CapturedGeneration generation, ClipboardPayload imagePayload, int width, int height, CancellationToken cancellationToken)
    {
        var fingerprint = ClipboardPolicy.ComputeFingerprint(ClipKind.Image,
            generation.Payloads.Select(p => (p.FormatName, p.Data)));

        var existing = _repository.FindByFingerprint(fingerprint);
        if (existing is not null)
        {
            return RefreshExisting(existing, generation);
        }

        var entry = new ClipEntry
        {
            Fingerprint = fingerprint,
            Kind = ClipKind.Image,
            SourceName = generation.SourceName,
            SourceExecutable = generation.SourceExecutable,
            CopiedAtUtcMs = generation.CopiedAtUtcMs,
            LastCopiedAtUtcMs = generation.CopiedAtUtcMs,
            PayloadBytes = generation.Payloads.Sum(p => (long)p.Data.Length),
        };

        // Thumbnail generation runs on the capture worker thread with decoder-level caps.
        var hash = PayloadValidators.ComputeSha256(imagePayload.Data);
        var thumbnail = _thumbnails.TryCreate(imagePayload, width, height, hash);
        if (thumbnail is not null)
        {
            entry.ThumbnailRelativePath = thumbnail.RelativePath;
            entry.DisplayTitle = $"{thumbnail.PixelWidth}×{thumbnail.PixelHeight}";
        }
        else
        {
            entry.PreviewText = "图片过大，无法生成预览";
        }

        return InsertNew(entry, generation, cancellationToken);
    }

    private ClipEntry? CaptureText(CapturedGeneration generation, ClipboardPayload textPayload, string text, CancellationToken cancellationToken)
    {
        var kind = ClipClassifier.ClassifyText(text);
        var preview = ClipClassifier.BuildTextPreview(text);
        var fingerprint = ClipboardPolicy.ComputeFingerprint(kind,
            generation.Payloads.Select(p => (p.FormatName, p.Data)));

        var existing = _repository.FindByFingerprint(fingerprint);
        if (existing is not null)
        {
            return RefreshExisting(existing, generation);
        }

        var entry = new ClipEntry
        {
            Fingerprint = fingerprint,
            Kind = kind,
            PreviewText = preview,
            DisplayTitle = kind switch
            {
                ClipKind.Link when Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri)
                    => ClipClassifier.BuildLinkTitle(uri),
                // The canonical colour form identifies the card without exposing
                // more of the payload than the value itself.
                ClipKind.Color when ColorToken.TryParse(text, out var colour) => colour.Canonical,
                _ => null,
            },
            SourceName = generation.SourceName,
            SourceExecutable = generation.SourceExecutable,
            CopiedAtUtcMs = generation.CopiedAtUtcMs,
            LastCopiedAtUtcMs = generation.CopiedAtUtcMs,
            PayloadBytes = generation.Payloads.Sum(p => (long)p.Data.Length),
        };

        return InsertNew(entry, generation, cancellationToken);
    }

    private ClipEntry? RefreshExisting(ClipEntry existing, CapturedGeneration generation)
    {
        // The startup catch-up re-reads content that may already be stored: the
        // user did not copy it again, so the card keeps its original timestamps
        // and source — the read only guarantees nothing was lost.
        if (generation.IsCatchUp)
        {
            return existing;
        }

        _repository.UpsertByFingerprint(new ClipEntry
        {
            Id = existing.Id,
            Fingerprint = existing.Fingerprint,
            LastCopiedAtUtcMs = generation.CopiedAtUtcMs,
            SourceName = generation.SourceName,
            SourceExecutable = generation.SourceExecutable,
        });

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
        ClipStored?.Invoke(this, refreshed);
        return refreshed;
    }

    private ClipEntry? InsertNew(ClipEntry entry, CapturedGeneration generation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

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
            // Compensation is best-effort and must never mask the root cause:
            // each step runs under its own narrow guard (a locked staged file
            // would otherwise abort the chain and replace the exception), and
            // the original failure always propagates. The startup sweep
            // reclaims anything the guards had to leave behind.
            try
            {
                _payloads.AbortStaging(entry.Id);
            }
            catch (Exception cleanupEx) when (cleanupEx is IOException or UnauthorizedAccessException)
            {
                // Left for the startup orphan sweep.
            }

            try
            {
                _payloads.DeletePayloads(entry.Id);
            }
            catch (Exception cleanupEx) when (cleanupEx is IOException or UnauthorizedAccessException)
            {
                // Left for the startup orphan sweep.
            }

            throw;
        }

        foreach (var (id, paths, thumbnailPath) in _repository.ApplyRetention(_settingsProvider().ToRetentionOptions()))
        {
            _payloads.DeletePayloads(id);
            // Thumbnails are content-hash named and shared: an evicted row's
            // thumbnail may still belong to a surviving (e.g. pinned) card.
            // The rows are already deleted, so the reference check sees the
            // remaining store.
            if (!_repository.IsThumbnailReferenced(thumbnailPath))
            {
                _payloads.DeleteThumbnail(thumbnailPath);
            }

            _ = paths;
        }

        ClipStored?.Invoke(this, entry);
        return entry;
    }
}
