using System.IO;

namespace Clothesline.App;

/// <summary>
/// Privacy-safe structured log: callers pass decision codes and error strings
/// only — never clipboard content, URL tokens, file paths or window titles
/// (docs/04 §9). Single file with size-capped rotation.
/// </summary>
public sealed class SafeLog
{
    private const long MaxBytes = 512 * 1024;
    private readonly object _gate = new();
    private readonly string _logFile;
    private readonly bool _verbose;

    public SafeLog(string logsDirectory, bool verbose = false)
    {
        _logFile = Path.Combine(logsDirectory, "clothesline.log");
        _verbose = verbose;
        RotateIfOversized();
    }

    public void Info(string category, string message) => Write("INFO", category, message);

    public void Warn(string category, string message) => Write("WARN", category, message);

    public void Error(string category, string message) => Write("ERROR", category, message);

    private void Write(string level, string category, string message)
    {
        try
        {
            lock (_gate)
            {
                var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {category}: {message}\n";
                File.AppendAllText(_logFile, line);
                if (new FileInfo(_logFile).Length > MaxBytes)
                {
                    RotateIfOversized();
                }
            }
        }
        catch (Exception)
        {
            // Logging must never break the app — not on IO errors and not on
            // ACL or path-format surprises either.
        }
    }

    private void RotateIfOversized()
    {
        try
        {
            if (File.Exists(_logFile) && new FileInfo(_logFile).Length > MaxBytes)
            {
                var old = _logFile + ".old";
                File.Delete(old);
                File.Move(_logFile, old);
            }
        }
        catch (Exception)
        {
            // Same policy as Write: rotation failure must not propagate —
            // the next Write retries the size check anyway.
        }
    }
}
