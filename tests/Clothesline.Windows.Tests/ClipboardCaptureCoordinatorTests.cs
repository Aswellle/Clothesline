using Clothesline.Core;
using Clothesline.Windows;
using Xunit;

namespace Clothesline.Windows.Tests;

/// <summary>
/// Coordinator logic tests use a fake reader and fake sink; the real system
/// clipboard is never touched.
/// </summary>
public class ClipboardCaptureCoordinatorTests
{
    private sealed class FakeReader : IClipboardReader
    {
        public required ClipboardReadResult Result { get; set; }

        public int Reads { get; private set; }

        public ClipboardReadResult ReadCurrent(uint expectedSequence, CancellationToken cancellationToken)
        {
            Reads++;
            return Result;
        }
    }

    private sealed class FakeSink : IClipHistorySink
    {
        public List<CapturedGeneration> Captured { get; } = new();

        public Task<ClipEntry?> CaptureAsync(CapturedGeneration generation, CancellationToken cancellationToken)
        {
            Captured.Add(generation);
            return Task.FromResult<ClipEntry?>(null);
        }
    }

    private sealed class FakeListener : IClipboardListener
    {
        public event EventHandler<ClipboardChangedEventArgs>? ClipboardChanged;

        public void Emit(uint sequence) => ClipboardChanged?.Invoke(this, new ClipboardChangedEventArgs(sequence));

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static ClipboardReadResult AcceptedResult(uint sequence, string text = "payload") =>
        new(
            ClipboardAdmissionDecision.Accepted,
            sequence,
            sequence,
            "test-source",
            null,
            new[] { new ClipboardPayload(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT", System.Text.Encoding.Unicode.GetBytes(text + "\0")) },
            null);

    [Fact]
    public async Task Accepted_generation_reaches_sink_once()
    {
        var reader = new FakeReader { Result = AcceptedResult(1) };
        var sink = new FakeSink();
        using var coordinator = new ClipboardCaptureCoordinator(reader, sink);
        var listener = new FakeListener();
        coordinator.Start(listener);

        var outcomes = new List<CaptureOutcome>();
        coordinator.GenerationProcessed += (_, outcome) => outcomes.Add(outcome);

        listener.Emit(1);
        listener.Emit(1); // duplicate notification for the same generation

        await WaitForCondition(() => outcomes.Count == 1);

        // A sentinel generation drained after the duplicate proves the queue
        // has fully passed both notifications; one outcome for the pair is
        // the dedupe guarantee (a fixed delay would race the worker).
        reader.Result = AcceptedResult(2);
        listener.Emit(2);
        await WaitForCondition(() => outcomes.Count == 2);

        Assert.Equal(2, sink.Captured.Count);
        Assert.Single(sink.Captured, c => c.Sequence == 1);
        var sentinel = Assert.Single(sink.Captured, c => c.Sequence == 2);
        Assert.Equal("test-source", sentinel.SourceName);
    }

    [Fact]
    public async Task Race_detected_generation_is_dropped()
    {
        var reader = new FakeReader
        {
            Result = ClipboardReadResult.Failure(ClipboardAdmissionDecision.RaceDetected, 2, "race"),
        };
        var sink = new FakeSink();
        using var coordinator = new ClipboardCaptureCoordinator(reader, sink);
        var listener = new FakeListener();
        coordinator.Start(listener);

        var outcomes = new List<CaptureOutcome>();
        coordinator.GenerationProcessed += (_, outcome) => outcomes.Add(outcome);

        listener.Emit(2);

        await WaitForCondition(() => outcomes.Count == 1);
        Assert.Equal(ClipboardAdmissionDecision.RaceDetected, outcomes[0].Decision);
        Assert.Empty(sink.Captured);
    }

    [Fact]
    public async Task Private_marker_generation_never_reaches_sink()
    {
        var reader = new FakeReader
        {
            Result = ClipboardReadResult.Failure(ClipboardAdmissionDecision.RejectedPrivate, 3, "private-marker"),
        };
        var sink = new FakeSink();
        using var coordinator = new ClipboardCaptureCoordinator(reader, sink);
        var listener = new FakeListener();
        coordinator.Start(listener);

        var outcomes = new List<CaptureOutcome>();
        coordinator.GenerationProcessed += (_, outcome) => outcomes.Add(outcome);

        listener.Emit(3);

        await WaitForCondition(() => outcomes.Count == 1);
        Assert.Equal(ClipboardAdmissionDecision.RejectedPrivate, outcomes[0].Decision);
        Assert.Empty(sink.Captured);
    }

    [Fact]
    public async Task Paused_state_rejects_generations()
    {
        var reader = new FakeReader { Result = AcceptedResult(4) };
        var sink = new FakeSink();
        using var coordinator = new ClipboardCaptureCoordinator(reader, sink);
        var listener = new FakeListener();
        coordinator.Start(listener);
        coordinator.Paused = true;

        var outcomes = new List<CaptureOutcome>();
        coordinator.GenerationProcessed += (_, outcome) => outcomes.Add(outcome);

        listener.Emit(4);

        await WaitForCondition(() => outcomes.Count == 1);
        Assert.Equal(ClipboardAdmissionDecision.RejectedDisabled, outcomes[0].Decision);
        Assert.Empty(sink.Captured);

        coordinator.Paused = false;
        listener.Emit(5); // a new generation after resuming capture
        await WaitForCondition(() => sink.Captured.Count == 1);
    }

    [Fact]
    public async Task Rapid_generations_are_handled_without_loss_of_newest()
    {
        var reader = new FakeReader { Result = AcceptedResult(1) };
        var sink = new FakeSink();
        using var coordinator = new ClipboardCaptureCoordinator(reader, sink);
        var listener = new FakeListener();
        coordinator.Start(listener);

        for (uint i = 1; i <= 50; i++)
        {
            reader.Result = AcceptedResult(i);
            listener.Emit(i);
        }

        // Older sequences beyond channel capacity may be dropped by design;
        // the newest generation must still be processed.
        await WaitForCondition(
            () => sink.Captured.Count > 0 && sink.Captured.Max(g => g.Sequence) == 50,
            TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Sink_failure_does_not_kill_the_worker()
    {
        var reader = new FakeReader { Result = AcceptedResult(9) };
        var throwingSink = new ThrowingSink();
        using var coordinator = new ClipboardCaptureCoordinator(reader, throwingSink);
        var listener = new FakeListener();
        coordinator.Start(listener);

        var outcomes = new List<CaptureOutcome>();
        coordinator.GenerationProcessed += (_, outcome) => outcomes.Add(outcome);

        listener.Emit(9);
        await WaitForCondition(() =>
            outcomes.Any(o => o.FailureCode == "processing-exception"));

        // Worker must still be alive: a later generation is processed normally.
        reader.Result = AcceptedResult(10);
        listener.Emit(10);
        await WaitForCondition(() => throwingSink.Succeeded == 1);
    }

    private sealed class ThrowingSink : IClipHistorySink
    {
        public int Succeeded { get; private set; }

        public Task<ClipEntry?> CaptureAsync(CapturedGeneration generation, CancellationToken cancellationToken)
        {
            if (generation.Sequence == 9)
            {
                throw new InvalidOperationException("simulated storage failure");
            }

            Succeeded++;
            return Task.FromResult<ClipEntry?>(null);
        }
    }

    [Fact]
    public async Task Dispose_waits_for_the_in_flight_generation_to_finish()
    {
        var sink = new SlowSink(delay: TimeSpan.FromMilliseconds(300));
        var reader = new FakeReader { Result = AcceptedResult(7) };
        var coordinator = new ClipboardCaptureCoordinator(reader, sink);
        var listener = new FakeListener();
        coordinator.Start(listener);

        listener.Emit(7);
        await WaitForCondition(() => sink.Started); // generation is being processed

        coordinator.Dispose(); // must block until the in-flight capture completes

        Assert.Equal(1, sink.Completed);
    }

    private sealed class SlowSink : IClipHistorySink
    {
        private readonly TimeSpan _delay;

        public SlowSink(TimeSpan delay) => _delay = delay;

        public bool Started { get; private set; }
        public int Completed { get; private set; }

        public async Task<ClipEntry?> CaptureAsync(CapturedGeneration generation, CancellationToken cancellationToken)
        {
            Started = true;
            await Task.Delay(_delay, CancellationToken.None);
            Completed++;
            return null;
        }
    }

    [Fact]
    public async Task Stale_notification_is_retried_with_the_newer_sequence()
    {
        // Real producers bump the sequence while writing several formats; the
        // notification we received is stale, but the newest generation must
        // still be captured (registry: PowerShell Set-Clipboard / shell copies).
        var reader = new SequenceAdvancingReader(stale: 10, fresh: 11);
        var sink = new FakeSink();
        using var coordinator = new ClipboardCaptureCoordinator(reader, sink);
        var listener = new FakeListener();
        coordinator.Start(listener);

        listener.Emit(10);

        await WaitForCondition(() => sink.Captured.Count == 1);
        Assert.Equal(11u, sink.Captured[0].Sequence);
        Assert.Equal(2, reader.ReadCount);
    }

    /// <summary>Reports RaceDetected for the stale sequence, then accepts the newer one.</summary>
    private sealed class SequenceAdvancingReader : IClipboardReader
    {
        private readonly uint _stale;
        private readonly uint _fresh;

        public SequenceAdvancingReader(uint stale, uint fresh)
        {
            _stale = stale;
            _fresh = fresh;
        }

        public int ReadCount { get; private set; }

        public ClipboardReadResult ReadCurrent(uint expectedSequence, CancellationToken cancellationToken)
        {
            ReadCount++;
            if (expectedSequence == _stale)
            {
                return new ClipboardReadResult(
                    ClipboardAdmissionDecision.RaceDetected, _fresh, _fresh,
                    "source", null, Array.Empty<ClipboardPayload>(), "stale-notification");
            }

            return AcceptedResult(expectedSequence, "settled");
        }
    }

    [Fact]
    public async Task Startup_catchup_reads_the_current_state_on_launch()
    {
        // Content copied before launch or while the pipeline was still starting
        // must not be lost: one catch-up read runs through the normal path.
        var reader = new FakeReader { Result = AcceptedResult(12) };
        var sink = new FakeSink();
        using var coordinator = new ClipboardCaptureCoordinator(reader, sink, sequenceProbe: () => 12);
        var listener = new FakeListener();
        coordinator.Start(listener, runStartupCatchUp: true);

        await WaitForCondition(() => sink.Captured.Count == 1);
        Assert.Equal(12u, sink.Captured[0].Sequence);
        Assert.True(sink.Captured[0].IsCatchUp);
    }

    [Fact]
    public async Task Startup_catchup_failure_stays_silent()
    {
        // A failed catch-up read reports no user-facing toast: there is no user
        // action behind it, and the next real copy works through the listener.
        var reader = new FakeReader
        {
            Result = ClipboardReadResult.Failure(ClipboardAdmissionDecision.ReadFailed, 12, "clipboard-open-failed"),
        };
        var sink = new FakeSink();
        var outcomes = new List<CaptureOutcome>();
        using var coordinator = new ClipboardCaptureCoordinator(reader, sink, sequenceProbe: () => 12);
        coordinator.GenerationProcessed += (_, outcome) => outcomes.Add(outcome);
        var listener = new FakeListener();
        coordinator.Start(listener, runStartupCatchUp: true);

        await WaitForCondition(() => outcomes.Count == 1);
        Assert.Empty(sink.Captured);
        Assert.Single(outcomes);
        Assert.False(outcomes[0].UserRelevantFailure);
    }

    [Fact]
    public async Task Startup_catchup_skips_while_capture_is_paused()
    {
        var reader = new FakeReader { Result = AcceptedResult(12) };
        var sink = new FakeSink();
        using var coordinator = new ClipboardCaptureCoordinator(reader, sink, sequenceProbe: () => 12);
        coordinator.Paused = true;
        var listener = new FakeListener();
        coordinator.Start(listener, runStartupCatchUp: true);

        // Start runs the catch-up synchronously: the assertion needs no wait.
        Assert.Empty(sink.Captured);
        Assert.Equal(0, reader.Reads);
    }

    private static async Task WaitForCondition(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(25);
        }

        Assert.True(condition(), "Condition was not met within the timeout.");
    }
}
