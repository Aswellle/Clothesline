using System.Threading.Channels;
using Clothesline.Core;

namespace Clothesline.Windows;

/// <summary>
/// Merges WM_CLIPBOARDUPDATE notifications into capture generations:
/// - the same sequence is handled once;
/// - the bounded channel applies backpressure by dropping stale sequences;
/// - each generation runs one reader attempt and hands accepted results to the sink;
/// - self write-backs (internal marker) and privacy-rejected generations never
///   reach the sink.
/// </summary>
public sealed class ClipboardCaptureCoordinator : IDisposable
{
    private const int ChannelCapacity = 8;

    private readonly IClipboardReader _reader;
    private readonly IClipHistorySink _sink;
    private readonly Channel<uint> _channel;
    private readonly CancellationTokenSource _cts = new();
    private readonly Thread _worker;

    private IClipboardListener? _listener;
    private uint _lastHandledSequence;
    private bool _disposed;

    /// <summary>When true, incoming generations are rejected as disabled (user pause).</summary>
    public volatile bool Paused;

    /// <summary>
    /// Optional diagnostics sink receiving decision codes only (never content).
    /// </summary>
    public Action<string>? Diagnostic;

    /// <summary>
    /// Raised after a generation was processed: the stored card on success, or
    /// the admission decision otherwise. UI consumers translate user-relevant
    /// failures (read failures, oversize) into visible feedback; privacy
    /// rejections stay silent by design.
    /// </summary>
    public event EventHandler<CaptureOutcome>? GenerationProcessed;

    public ClipboardCaptureCoordinator(IClipboardReader reader, IClipHistorySink sink)
    {
        _reader = reader;
        _sink = sink;
        _channel = Channel.CreateBounded<uint>(new BoundedChannelOptions(ChannelCapacity)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.DropOldest,
        });
        _worker = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "Clothesline.CaptureWorker",
        };
    }

    /// <summary>Subscribes to the listener and starts the capture worker.</summary>
    public void Start(IClipboardListener listener)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        AttachListener(listener);
        _worker.Start();
    }

    /// <summary>
    /// Swaps the notification source (e.g. after listener recovery). The worker
    /// keeps running; no generations are lost beyond the swap instant.
    /// </summary>
    public void AttachListener(IClipboardListener listener)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_listener is not null)
        {
            _listener.ClipboardChanged -= OnClipboardChanged;
        }

        _listener = listener;
        listener.ClipboardChanged += OnClipboardChanged;
    }

    private void OnClipboardChanged(object? sender, ClipboardChangedEventArgs args)
    {
        // The listener callback must stay lightweight: enqueue and return.
        if (args.Sequence == _lastHandledSequence)
        {
            return;
        }

        _channel.Writer.TryWrite(args.Sequence);
    }

    private void WorkerLoop()
    {
        // Blocking loop on the dedicated worker thread (no SynchronizationContext
        // here): Dispose can actually quiesce by completing the channel and
        // cancelling — the in-flight generation finishes before the loop exits.
        try
        {
            while (true)
            {
                try
                {
                    if (!_channel.Reader.WaitToReadAsync(_cts.Token).AsTask().GetAwaiter().GetResult())
                    {
                        break; // channel completed
                    }
                }
                catch (OperationCanceledException)
                {
                    break; // normal shutdown
                }

                while (_channel.Reader.TryRead(out var sequence))
                {
                    ProcessGeneration(sequence);
                }
            }
        }
        catch (Exception)
        {
            // The worker must never die silently; Dispose still joins the thread.
        }
    }

    /// <summary>
    /// Reads the generation, following sequence advances while the clipboard is
    /// still settling. Real producers (e.g. shells adding several formats) post
    /// one notification per mutation, so a notification's sequence is often stale
    /// by the time the worker runs; the documented merge rule is to capture the
    /// newest stable generation exactly once, not to drop it.
    /// </summary>
    private ClipboardReadResult ReadLatest(uint sequence)
    {
        const int maxSettleRetries = 4;
        var target = sequence;
        var result = _reader.ReadCurrent(target, _cts.Token);

        for (var attempt = 0; attempt < maxSettleRetries; attempt++)
        {
            if (result.Decision != ClipboardAdmissionDecision.RaceDetected)
            {
                break;
            }

            var newest = Math.Max(result.SequenceBefore, result.SequenceAfter);
            if (newest == target)
            {
                break; // the clipboard changed again during the read; last attempt wins
            }

            target = newest;
            Thread.Sleep(15); // let the producer finish its multi-format write
            result = _reader.ReadCurrent(target, _cts.Token);
        }

        return result;
    }

    private void ProcessGeneration(uint sequence)
    {
        try
        {
            // Burst duplicates may already be queued before the first processing
            // finished; drop them here as well as at enqueue time.
            if (sequence == _lastHandledSequence)
            {
                return;
            }

            if (Paused)
            {
                _lastHandledSequence = sequence;
                GenerationProcessed?.Invoke(this, new CaptureOutcome(null, ClipboardAdmissionDecision.RejectedDisabled, false, null));
                return;
            }

            var result = ReadLatest(sequence);
            _lastHandledSequence = Math.Max(_lastHandledSequence, Math.Max(result.SequenceBefore, result.SequenceAfter));

            if (result.Decision != ClipboardAdmissionDecision.Accepted)
            {
                Diagnostic?.Invoke($"generation seq={result.SequenceBefore} decision={result.Decision} code={result.FailureCode}");
                var userRelevant = result.Decision is ClipboardAdmissionDecision.ReadFailed
                    or ClipboardAdmissionDecision.RejectedTooLarge;
                GenerationProcessed?.Invoke(this, new CaptureOutcome(null, result.Decision, userRelevant, result.FailureCode));
                return;
            }

            var generation = new CapturedGeneration(
                result.SequenceBefore,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                result.SourceName,
                result.SourceExecutable,
                result.Payloads);

            var entry = _sink.CaptureAsync(generation, _cts.Token).GetAwaiter().GetResult();
            GenerationProcessed?.Invoke(this, new CaptureOutcome(entry, ClipboardAdmissionDecision.Accepted, false, null));
        }
        catch (OperationCanceledException)
        {
            // Shutdown.
        }
        catch (Exception ex)
        {
            // Capture must never take the worker down; diagnostics carry the
            // exception type only, never clipboard content.
            Diagnostic?.Invoke($"generation processing failed: {ex.GetType().Name}");
            GenerationProcessed?.Invoke(this, new CaptureOutcome(null, ClipboardAdmissionDecision.ReadFailed, true, "processing-exception"));
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_listener is not null)
        {
            _listener.ClipboardChanged -= OnClipboardChanged;
        }

        _cts.Cancel();
        _channel.Writer.TryComplete();
        // The worker observes cancellation only between generations, so this
        // join waits for any in-flight capture to finish (bounded).
        _worker.Join(TimeSpan.FromSeconds(10));
        _cts.Dispose();
    }
}
