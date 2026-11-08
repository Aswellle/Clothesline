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

    /// <summary>Raised with the stored card after a successful capture, or null when a generation was dropped; used for diagnostics/UI status.</summary>
    public event EventHandler<ClipEntry?>? GenerationProcessed;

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
        _listener = listener;
        listener.ClipboardChanged += OnClipboardChanged;
        _worker.Start();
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

    private async void WorkerLoop()
    {
        try
        {
            await foreach (var sequence in _channel.Reader.ReadAllAsync(_cts.Token))
            {
                ProcessGeneration(sequence);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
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
                GenerationProcessed?.Invoke(this, null);
                return;
            }

            var result = _reader.ReadCurrent(sequence, _cts.Token);
            _lastHandledSequence = Math.Max(_lastHandledSequence, result.SequenceBefore);

            if (result.Decision != ClipboardAdmissionDecision.Accepted)
            {
                Diagnostic?.Invoke($"generation seq={result.SequenceBefore} decision={result.Decision} code={result.FailureCode}");
                GenerationProcessed?.Invoke(this, null);
                return;
            }

            var generation = new CapturedGeneration(
                result.SequenceBefore,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                result.SourceName,
                result.SourceExecutable,
                result.Payloads);

            var entry = _sink.CaptureAsync(generation, _cts.Token).GetAwaiter().GetResult();
            GenerationProcessed?.Invoke(this, entry);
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
            GenerationProcessed?.Invoke(this, null);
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
        _worker.Join(TimeSpan.FromSeconds(2));
        _cts.Dispose();
    }
}
