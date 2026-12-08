namespace Miploo.App.Shell;

/// <summary>Keeps a repeating error from flooding the log: the first occurrence of each key (a pet and a message) is
/// written at once; later ones are counted and written at most once per <see cref="Interval"/>, with how many there
/// were. Something failing on every tick (30 a second) costs one log line a minute.</summary>
/// <remarks>Not thread-safe: the UI thread only.</remarks>
public sealed class ErrorThrottle
{
    /// <summary>Seconds between two lines for the same key.</summary>
    public const double Interval = 60;

    /// <summary>Keys remembered at most; past it they are forgotten (and the next occurrence of each is new again).</summary>
    private const int MaxKeys = 256;

    private readonly Func<double> _now;
    private readonly Action<string> _write;
    private readonly Dictionary<string, (double LastWritten, int Unwritten)> _keys = [];

    /// <param name="now">Monotonic seconds.</param>
    /// <param name="write">Writes one line.</param>
    public ErrorThrottle(Func<double> now, Action<string> write)
    {
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(write);
        _now = now;
        _write = write;
    }

    /// <summary>Reports one occurrence of <paramref name="line"/> under <paramref name="key"/>; returns whether a line
    /// was written.</summary>
    public bool Report(string key, string line)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(line);
        var now = _now();
        if (!_keys.TryGetValue(key, out var seen))
        {
            if (_keys.Count >= MaxKeys)
            {
                _keys.Clear();
            }
            _keys[key] = (now, 0);
            _write(line);
            return true;
        }
        var unwritten = seen.Unwritten + 1;
        // A clock that went backwards (or is not finite) counts as time passed rather than silencing the key.
        var elapsed = now - seen.LastWritten;
        if (double.IsFinite(elapsed) && elapsed >= 0 && elapsed < Interval)
        {
            _keys[key] = (seen.LastWritten, unwritten);
            return false;
        }
        _keys[key] = (now, 0);
        _write(FormattableString.Invariant($"{line} (x{unwritten} since the last line)"));
        return true;
    }
}
