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
    private readonly Func<uint> _sequenceProbe;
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

    public ClipboardCaptureCoordinator(
        IClipboardReader reader,
        IClipHistorySink sink,
        Func<uint>? sequenceProbe = null)
    {
        _reader = reader;
        _sink = sink;
        _sequenceProbe = sequenceProbe ?? NativeMethods.GetClipboardSequenceNumber;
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

    /// <summary>Subscribes to the listener and starts the capture worker. With
    /// <paramref name="runStartupCatchUp"/> the current clipboard state is read
    /// once through the normal generation path (privacy filter, dedup and
    /// format whitelists all apply): content copied before launch or while the
    /// pipeline was still coming up is not silently lost. The catch-up
    /// generation is marked as such, so an already-stored card keeps its
    /// original timestamps instead of pretending the user copied it again;
    /// read failures stay silent — no user action to report at launch time.</summary>
    public void Start(IClipboardListener listener, bool runStartupCatchUp = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // The subscription happens synchronously: a notification arriving
        // right after Start must not be missed.
        AttachListener(listener);

        // The catch-up runs as the worker's FIRST work item — off the caller's
        // (usually UI) thread, but strictly before any queued notification, so
        // the whole pipeline still observes catch-up → notifications in order
        // and the shared sequence state stays single-threaded.
        _catchUpPending = runStartupCatchUp && !Paused;
        _worker.Start();
    }

    private bool _catchUpPending;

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
            if (_catchUpPending)
            {
                _catchUpPending = false;
                Diagnostic?.Invoke("startup catch-up: reading the current clipboard state");
                ProcessGeneration(_sequenceProbe(), isCatchUp: true);
            }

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
        catch (Exception ex)
        {
            // The worker must never die silently: report why it stopped so a
            // dead capture pipeline is at least diagnosable from the log.
            Diagnostic?.Invoke($"capture worker stopped: {ex.GetType().Name}");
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

    private void ProcessGeneration(uint sequence, bool isCatchUp = false)
    {
        try
        {
            // Burst duplicates may already be queued before the first processing
            // finished; drop them here as well as at enqueue time. The catch-up
            // read never deduplicates: it runs once, before the worker starts.
            if (!isCatchUp && sequence == _lastHandledSequence)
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
            // Advance only to the sequence this read actually attempted.
            // Promoting to the observed newest on a failed settle would make
            // the exact-equality dedupe (here and at enqueue) swallow the
            // notification for that very sequence — the newest copy would be
            // dropped without any toast when its sibling notifications were
            // already consumed.
            _lastHandledSequence = Math.Max(_lastHandledSequence, result.SequenceBefore);

            if (result.Decision != ClipboardAdmissionDecision.Accepted)
            {
                Diagnostic?.Invoke($"generation seq={result.SequenceBefore} decision={result.Decision} code={result.FailureCode}");
                // Catch-up reads run once at launch with no user action behind
                // them, so their failures stay silent by design.
                var userRelevant = !isCatchUp && result.Decision is ClipboardAdmissionDecision.ReadFailed
                    or ClipboardAdmissionDecision.RejectedTooLarge;
                GenerationProcessed?.Invoke(this, new CaptureOutcome(null, result.Decision, userRelevant, result.FailureCode));
                return;
            }

            var generation = new CapturedGeneration(
                result.SequenceBefore,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                result.SourceName,
                result.SourceExecutable,
                result.Payloads)
            {
                IsCatchUp = isCatchUp,
            };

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
            // exception type only, never clipboard content. Catch-up failures
            // stay silent like the non-exception path: there is no user action
            // behind them, and a transient startup race must not greet the
            // user with a sticky failure toast at login.
            Diagnostic?.Invoke($"generation processing failed: {ex.GetType().Name}");
            GenerationProcessed?.Invoke(this, new CaptureOutcome(null, ClipboardAdmissionDecision.ReadFailed, !isCatchUp, "processing-exception"));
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
