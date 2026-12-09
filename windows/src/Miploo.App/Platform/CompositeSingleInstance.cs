namespace Miploo.App.Platform;

/// <summary>Holds several claims on one root at once: all are taken in order, or none (a claim taken before a
/// refused one is released at once). Disposing releases them in reverse order. Windows uses the named mutex
/// first (cheap, answers a second copy at once) and the lock file second (covers other spellings of the folder
/// and other logon sessions, which the session-local mutex name cannot).</summary>
public sealed class CompositeSingleInstance : ISingleInstance
{
    private readonly ISingleInstance[] _parts;

    public CompositeSingleInstance(params ISingleInstance[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentOutOfRangeException.ThrowIfZero(parts.Length);
        _parts = [.. parts];
    }

    public IDisposable? TryAcquire(string dataRoot) => TryAcquire(dataRoot, dataRoot);

    /// <summary>Each part gets both roots and uses the one its kind of claim needs.</summary>
    public IDisposable? TryAcquire(string dataRoot, string sharedRoot)
    {
        var held = new List<IDisposable>(_parts.Length);
        try
        {
            foreach (var part in _parts)
            {
                var claim = part.TryAcquire(dataRoot, sharedRoot);
                if (claim is null)
                {
                    ReleaseAll(held);
                    return null;
                }
                held.Add(claim);
            }
        }
        catch
        {
            ReleaseAll(held);
            throw;
        }
        return new Claim(held);
    }

    private static void ReleaseAll(List<IDisposable> held)
    {
        for (var i = held.Count - 1; i >= 0; i--)
        {
            held[i].Dispose();
        }
        held.Clear();
    }

    private sealed class Claim(List<IDisposable> held) : IDisposable
    {
        private readonly Lock _lock = new();

        public void Dispose()
        {
            lock (_lock)
            {
                ReleaseAll(held);
            }
        }
    }
}
