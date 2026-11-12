using System.IO;
using System.Windows;
using Clothesline.App;
using Clothesline.Core;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>Drop-to-capture flow without a live clipboard or database.</summary>
public class ShelfDropIngestionTests
{
    [Fact]
    public async Task An_unrecognised_drop_reports_and_never_captures()
    {
        var sink = new FakeSink();
        var status = new StatusRecorder();

        await new ShelfDropIngestion(sink, status.Record).HandleAsync(new DataObject());

        Assert.Equal(0, sink.Calls);
        Assert.Equal("没有可识别的拖入内容", status.Message);
        Assert.Equal(ToastCategory.Warning, status.Category);
        Assert.True(status.Sticky);
    }

    [Fact]
    public async Task A_text_drop_enters_the_capture_pipeline_with_the_drop_source()
    {
        var sink = new FakeSink();
        var status = new StatusRecorder();
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, "拖入文本");

        await new ShelfDropIngestion(sink, status.Record).HandleAsync(data);

        Assert.Equal(1, sink.Calls);
        var generation = Assert.IsType<CapturedGeneration>(sink.Generation);
        Assert.Equal("拖入", generation.SourceName);
        Assert.Null(generation.SourceExecutable);
        Assert.Equal(0u, generation.Sequence);
        Assert.True(generation.CopiedAtUtcMs > 0);
        var payload = Assert.Single(generation.Payloads);
        Assert.Equal(ClipboardFormats.CfUnicodeText, payload.FormatId);
        Assert.Null(status.Message);
    }

    [Fact]
    public async Task A_rejected_capture_reports_a_sticky_failure()
    {
        var sink = new FakeSink { Result = null };
        var status = new StatusRecorder();
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, "hello");

        await new ShelfDropIngestion(sink, status.Record).HandleAsync(data);

        Assert.Equal("拖入内容未采集", status.Message);
        Assert.Equal(ToastCategory.Failure, status.Category);
        Assert.True(status.Sticky);
    }

    [Fact]
    public async Task A_storage_failure_is_reported_instead_of_vanishing()
    {
        var sink = new FakeSink { Throw = new IOException("disk full") };
        var status = new StatusRecorder();
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, "hello");

        await new ShelfDropIngestion(sink, status.Record).HandleAsync(data);

        Assert.Equal("拖入内容未采集", status.Message);
        Assert.Equal(ToastCategory.Failure, status.Category);
        Assert.True(status.Sticky);
    }

    [Fact]
    public async Task Cancellation_is_not_reported_as_a_capture_failure()
    {
        var sink = new FakeSink();
        var status = new StatusRecorder();
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, "hello");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new ShelfDropIngestion(sink, status.Record).HandleAsync(data, cancellation.Token));

        Assert.Null(status.Message);
    }

    private sealed class FakeSink : IClipHistorySink
    {
        public int Calls { get; private set; }

        public CapturedGeneration? Generation { get; private set; }

        public ClipEntry? Result { get; init; } = new() { Fingerprint = "fp" };

        public Exception? Throw { get; init; }

        public Task<ClipEntry?> CaptureAsync(CapturedGeneration generation, CancellationToken cancellationToken)
        {
            Calls++;
            Generation = generation;
            return Throw is not null
                ? Task.FromException<ClipEntry?>(Throw)
                : Task.FromResult(Result);
        }
    }

    private sealed class StatusRecorder
    {
        public string? Message { get; private set; }

        public ToastCategory Category { get; private set; }

        public bool Sticky { get; private set; }

        public void Record(string message, ToastCategory category, bool sticky)
        {
            Message = message;
            Category = category;
            Sticky = sticky;
        }
    }
}
