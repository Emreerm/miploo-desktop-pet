using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace Miploo.App.Platform;

/// <summary>The clipboard through Avalonia. Avalonia 12 hands the clipboard out only through a window
/// (<c>TopLevel.Clipboard</c>; its platform registration is not public API) and the app has no main window, so one
/// window is created for it at the first copy and never shown. On Win32 every window hands out the same clipboard
/// object (Avalonia 12.2.1's <c>Win32Platform.Initialize</c> registers one <see cref="IClipboard"/>). Setting text is
/// asynchronous: a failure is logged when it happens, never thrown.</summary>
public sealed class AvaloniaClipboardText : IClipboardText
{
    private readonly Func<IClipboard?> _clipboard;
    private readonly Func<IClipboard, string, Task> _set;
    private readonly Action<string>? _warn;
    /// <summary>The never-shown window the clipboard is taken from; created on the UI thread at the first copy.</summary>
    private Window? _window;

    /// <param name="warn">Gets one line per failed copy (any thread).</param>
    public AvaloniaClipboardText(Action<string>? warn)
    {
        _clipboard = () => (_window ??= new Window()).Clipboard;
        _set = Set;
        _warn = warn;
    }

    /// <param name="clipboard">Where the clipboard comes from at each copy; null when there is none.</param>
    /// <param name="set">Tests: replaces the setting of the text (Avalonia's clipboard cannot be implemented by user
    /// code).</param>
    internal AvaloniaClipboardText(Func<IClipboard?> clipboard, Action<string>? warn,
                                   Func<IClipboard, string, Task>? set = null)
    {
        ArgumentNullException.ThrowIfNull(clipboard);
        _clipboard = clipboard;
        _set = set ?? Set;
        _warn = warn;
    }

    private static Task Set(IClipboard clipboard, string text) => clipboard.SetTextAsync(text);

    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Task copy;
        try
        {
            if (_clipboard() is not { } clipboard)
            {
                _warn?.Invoke("copy: no clipboard on this platform; nothing copied");
                return;
            }
            copy = _set(clipboard, text);
        }
#pragma warning disable CA1031 // Never thrown to the menu: a clipboard failure is logged and the copy is lost.
        catch (Exception error)
#pragma warning restore CA1031
        {
            Failed(error);
            return;
        }
        _ = copy.ContinueWith(
            done => Failed(done.Exception?.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.NotOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void Failed(Exception? error) =>
        _warn?.Invoke($"copy: the clipboard refused the text ({(error is null ? "cancelled" : LogText.Failure(error))}); nothing copied");
}
