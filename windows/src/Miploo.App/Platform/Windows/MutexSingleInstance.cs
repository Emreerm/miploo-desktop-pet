using System.Runtime.Versioning;

namespace Miploo.App.Platform.Windows;

/// <summary>Claims a library root with the named mutex <c>Local\Miploo-&lt;digest&gt;</c>
/// (<see cref="InstanceKey"/>). The claim is the existence of the mutex: the first process creates it and keeps
/// the handle open, a later one (or a second claim in the same process) finds it already there. Windows destroys
/// the mutex when its last handle closes, so a crashed copy never leaves a stale claim.</summary>
[SupportedOSPlatform("windows")]
public sealed class MutexSingleInstance : ISingleInstance
{
    public IDisposable? TryAcquire(string dataRoot)
    {
        var name = InstanceKey.MutexName(dataRoot, isWindows: true);
        Mutex mutex;
        bool createdNew;
        try
        {
            mutex = new Mutex(initiallyOwned: false, name, out createdNew);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            // The name exists but this process may not open it: someone else holds it.
            return null;
        }
        if (!createdNew)
        {
            mutex.Dispose();
            return null;
        }
        return mutex;
    }
}
