using Avalonia;
using Avalonia.Controls;

namespace Miploo.App.Platform;

/// <summary>Everything the app needs from the operating system beyond Avalonia. Windows has a real
/// implementation (<see cref="Windows.WindowsPlatform"/>); <see cref="FallbackPlatform"/> keeps the app running on
/// macOS for development.</summary>
public interface IPlatform
{
    IWindowStyler Windows { get; }
    IPointer Pointer { get; }
    IMonotonicClock Clock { get; }
    ISingleInstance SingleInstance { get; }

    /// <summary>The user's preferred UI languages, most preferred first (BCP 47 names such as <c>tr-TR</c>).
    /// Called on every string lookup through <c>L10n.SetSystemLanguages</c>, so it must be cheap and
    /// thread-safe.</summary>
    IReadOnlyList<string> PreferredUiLanguages();
}

/// <summary>One process per library root. This is a storage safety rule: the core recovers interrupted writes
/// on reads that do not take the library lock, which is only safe when no other process writes the same root.</summary>
public interface ISingleInstance
{
    /// <summary>Claims <paramref name="dataRoot"/> for this process; <c>null</c> when another holder already
    /// has it. Dispose the result to release it. Spellings of one folder (trailing separator, <c>..</c>, and
    /// letter case on Windows) are the same root.</summary>
    IDisposable? TryAcquire(string dataRoot);
}

/// <summary>Window styles Avalonia does not expose.</summary>
public interface IWindowStyler
{
    /// <summary>Tool window (not in the taskbar or Alt-Tab), never activated, layered, topmost. Call after the
    /// window has opened (it needs the native handle).</summary>
    void MakeOverlay(Window window);

    /// <summary>When <paramref name="passThrough"/> is true, mouse input goes to whatever is below the window.</summary>
    void SetClickThrough(Window window, bool passThrough);
}

/// <summary>The global mouse state, read by polling (a mouse-up released over another window still ends a
/// press).</summary>
public interface IPointer
{
    /// <summary>The cursor in physical screen pixels.</summary>
    PixelPoint Position { get; }

    /// <summary>The left, right or middle button is down.</summary>
    bool AnyButtonDown { get; }
}

/// <summary>Seconds since an arbitrary start, never going backwards (not wall-clock time).</summary>
public interface IMonotonicClock
{
    double Seconds { get; }
}
