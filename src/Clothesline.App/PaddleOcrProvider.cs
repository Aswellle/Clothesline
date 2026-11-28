using System.IO;
using Clothesline.Core;
using PaddleOCRSharp;

namespace Clothesline.App;

/// <summary>
/// Local OCR over Baidu's open-source PaddleOCR models via PaddleOCRSharp
/// (Apache-2.0; the Chinese PP-OCR model and CPU inference ship with the app).
/// Fully offline — pixels never leave the machine. The native engine loads its
/// model on first use (seconds) and is not documented thread-safe, so init and
/// inference are serialized; a failed init marks the provider unavailable for
/// this process and every caller degrades gracefully without touching the
/// capture chain.
/// </summary>
public sealed class PaddleOcrProvider : IOcrProvider
{
    private const int MaxOcrChars = 8000;

    private readonly SemaphoreSlim _engineLock = new(1, 1);
    private PaddleOCREngine? _engine;
    private bool _initFailed;

    /// <summary>True until a native init failure is observed (lazy model load).</summary>
    public bool IsAvailable => !_initFailed;

    public async Task<OcrRecognition?> RecognizeAsync(byte[] pngBytes, CancellationToken cancellationToken)
    {
        // Engine init loads the native models and takes seconds on first use;
        // keep it inside the worker — the manual "识别图中文字" entry calls in
        // from the UI thread and must not freeze while the model loads.
        var result = await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var engine = EnsureEngine();
            if (engine is null)
            {
                return null;
            }

            _engineLock.Wait(cancellationToken);
            try
            {
                return engine.DetectText(pngBytes);
            }
            finally
            {
                _engineLock.Release();
            }
        }, cancellationToken).ConfigureAwait(false);

        if (result?.TextBlocks is null || result.TextBlocks.Count == 0)
        {
            return null;
        }

        var text = string.Join(
            "\r\n",
            result.TextBlocks
                .Where(b => !string.IsNullOrWhiteSpace(b.Text))
                .Select(b => b.Text.Trim()));
        if (text.Length > MaxOcrChars)
        {
            text = text[..MaxOcrChars];
        }

        return text.Length == 0
            ? null
            : new OcrRecognition(text, "paddle-local");
    }

    private PaddleOCREngine? EnsureEngine()
    {
        _engineLock.Wait();
        try
        {
            if (_engine is not null || _initFailed)
            {
                return _engine;
            }

            try
            {
                // Bundled default (Chinese PP-OCR); English text is recognised too.
                _engine = new PaddleOCREngine(OCRModelConfig.Default);
            }
            catch (Exception ex) when (
                ex is InvalidOperationException
                    or DllNotFoundException
                    or EntryPointNotFoundException
                    or BadImageFormatException
                    or IOException
                    or TypeInitializationException
                    or NotSupportedException)
            {
                // Missing VC runtime / unsupported machine: OCR stays off for
                // this process; captures and every other feature are unaffected.
                _initFailed = true;
            }

            return _engine;
        }
        finally
        {
            _engineLock.Release();
        }
    }
}
