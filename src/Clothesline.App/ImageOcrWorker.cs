using System.Diagnostics;
using Clothesline.Core;

namespace Clothesline.App;

/// <summary>
/// Background queue that runs local OCR for newly captured image cards
/// (docs/00 §5.2 P2: 独立本地 worker，不阻塞采集链). Gated by the
/// OcrSearchEnabled setting; results land in clips.ocr_text and participate
/// in search. Logs carry timings and counts only — never recognised content.
/// </summary>
public sealed class ImageOcrWorker
{
    private readonly IOcrProvider _provider;
    private readonly IClipRepository _repository;
    private readonly IPayloadStore _payloads;
    private readonly Func<AppSettings> _settings;
    private readonly Action<string>? _log;
    private readonly object _lock = new();
    private readonly Queue<Guid> _queue = new();
    private bool _running;

    public ImageOcrWorker(
        IOcrProvider provider,
        IClipRepository repository,
        IPayloadStore payloads,
        Func<AppSettings> settings,
        Action<string>? log = null)
    {
        _provider = provider;
        _repository = repository;
        _payloads = payloads;
        _settings = settings;
        _log = log;
    }

    private readonly HashSet<Guid> _pending = new();

    public void Enqueue(Guid clipId)
    {
        lock (_lock)
        {
            // Dedup protects against double storage events for one capture
            // and keeps the set small: only unprocessed ids stay in it.
            if (!_pending.Add(clipId))
            {
                return;
            }

            _queue.Enqueue(clipId);
            if (_running)
            {
                return;
            }

            _running = true;
        }

        // RunAsync's synchronous prefix reads the database and decodes the
        // payload image before its first await; start it on a worker so those
        // steps never land on the caller's (usually UI) thread.
        _ = Task.Run(RunAsync);
    }

    /// <summary>
    /// Queues every stored image card that has no OCR text yet (bounded), so
    /// turning the feature on also covers history instead of only new copies.
    /// Returns how many cards were queued.
    /// </summary>
    public int Backfill(int maxCards = 200)
    {
        var queued = 0;
        foreach (var entry in _repository.GetAll())
        {
            if (queued >= maxCards)
            {
                break;
            }

            if (entry.Kind == ClipKind.Image && entry.OcrText is null)
            {
                Enqueue(entry.Id);
                queued++;
            }
        }

        return queued;
    }

    private async Task RunAsync()
    {
        try
        {
            while (true)
            {
                Guid clipId;
                lock (_lock)
                {
                    if (!_queue.TryDequeue(out clipId))
                    {
                        _pending.Clear();
                        _running = false;
                        return;
                    }

                    // The id stays in _pending until processed, so an enqueue
                    // racing with the in-flight recognition cannot re-queue it.
                }

                try
                {
                    await ProcessAsync(clipId).ConfigureAwait(false);
                }
                finally
                {
                    lock (_lock)
                    {
                        _pending.Remove(clipId);
                    }
                }
            }
        }
        catch (Exception)
        {
            // The loop itself must never take the app down. Drop every queued
            // id and the dedup set with it — a survivor would be permanently
            // swallowed by the pending check once the loop restarts.
            lock (_lock)
            {
                _queue.Clear();
                _pending.Clear();
            }

            _running = false;
        }
    }

    private async Task ProcessAsync(Guid clipId)
    {
        try
        {
            if (!_settings().OcrSearchEnabled)
            {
                return;
            }

            var entry = _repository.GetById(clipId);
            if (entry is null || entry.Kind != ClipKind.Image || entry.OcrText is not null)
            {
                return;
            }

            var png = ImagePayloadReader.TryReadPng(entry, _payloads, CancellationToken.None);
            if (png is null)
            {
                return;
            }

            var start = Stopwatch.StartNew();
            var recognition = await _provider.RecognizeAsync(png, CancellationToken.None).ConfigureAwait(false);
            start.Stop();

            if (recognition is null || string.IsNullOrWhiteSpace(recognition.Text))
            {
                _log?.Invoke("skip: engine unavailable or nothing read");
                return;
            }

            _repository.SetOcrText(clipId, recognition.Text);
            _log?.Invoke($"done chars={recognition.Text.Length} elapsed={start.ElapsedMilliseconds}ms lang={recognition.LanguageTag}");
        }
        catch (Exception ex)
        {
            _log?.Invoke($"failed {ex.GetType().Name}");
        }
    }
}
