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

    /// <summary>One line about the rendering set-up for the diagnostic log (empty when there is nothing to say).</summary>
    string DescribeGraphics();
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

/// <summary>Window styles Avalonia does not expose. The contract for an overlay (pet or bubble) window:
/// <list type="number">
/// <item>The caller sets <c>ShowInTaskbar = false</c>, <c>ShowActivated = false</c> and <c>Topmost = true</c> (and
/// <c>SystemDecorations = None</c>, a transparent background and <c>TransparencyLevelHint = [Transparent]</c>) on
/// the Avalonia window before <c>Show</c>.</item>
/// <item>The caller calls <see cref="MakeOverlay"/> before <c>Show</c> (Avalonia creates the native window in the
/// <c>Window</c> constructor, so the handle exists) and again from the window's <c>Opened</c> event.</item>
/// <item>Per tick, the caller calls <see cref="SetClickThrough"/> and <see cref="SetHitArea"/>; each mode uses one of
/// them and ignores the other.</item>
/// </list>
/// Styles that decide the taskbar button are only changed on a hidden window; if they must change while it is
/// visible, the implementation hides it, changes them, and shows it again without activating it.</summary>
public interface IWindowStyler
{
    /// <summary>Tool window (not in the taskbar or Alt-Tab), never activated, topmost, plus whatever the click-through
    /// mode needs. Idempotent; does nothing when there is no native window.</summary>
    void MakeOverlay(Window window);

    /// <summary>When <paramref name="passThrough"/> is true, mouse input goes to whatever is below the window.</summary>
    void SetClickThrough(Window window, bool passThrough);

    /// <summary>The part of the window, in physical pixels relative to its top-left corner, that takes mouse input
    /// (the pet's hit rectangle); <c>null</c> for the whole window. Used by modes that shape the window instead of
    /// toggling click-through.</summary>
    void SetHitArea(Window window, PixelRect? area);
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
