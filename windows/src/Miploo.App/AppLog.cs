using System.Globalization;

namespace Miploo.App;

/// <summary>A small diagnostic log, <c>miploo.log</c> in the data root, for checking a PC run afterwards. It holds
/// start-up facts (versions, rendering mode, window styles) and errors; no pet names or user content, and no
/// paths other than the data root. When the file passes <see cref="MaxBytes"/> it becomes <c>miploo.1.log</c>
/// (replacing an older one) and a new file starts, so at most twice the cap is kept. Lines written before
/// <see cref="Start"/> are dropped. Never throws: logging must not stop the app. Thread-safe.</summary>
public sealed class AppLog
{
    public const string FileName = "miploo.log";
    public const string PreviousFileName = "miploo.1.log";
    public const long DefaultMaxBytes = 256 * 1024;

    private readonly Lock _lock = new();
    private string? _path;

    public AppLog(long maxBytes = DefaultMaxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1);
        MaxBytes = maxBytes;
    }

    public long MaxBytes { get; }

    /// <summary>Starts writing to <c>&lt;dataRoot&gt;/miploo.log</c>. Call after the single-instance claim, so
    /// two copies never write one log.</summary>
    public void Start(string dataRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(dataRoot);
                _path = Path.Combine(dataRoot, FileName);
                RotateIfFull();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                _path = null;
            }
        }
    }

    public void Write(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (_lock)
        {
            if (_path is null)
            {
                return;
            }
            try
            {
                var line = string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ} {message}{Environment.NewLine}");
                File.AppendAllText(_path, line);
                RotateIfFull();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A full disk or a locked file must not stop the app; the line is lost.
            }
        }
    }

    private void RotateIfFull()
    {
        var file = new FileInfo(_path!);
        if (file.Exists && file.Length >= MaxBytes)
        {
            File.Move(_path!, Path.Combine(file.DirectoryName!, PreviousFileName), overwrite: true);
        }
    }
}
