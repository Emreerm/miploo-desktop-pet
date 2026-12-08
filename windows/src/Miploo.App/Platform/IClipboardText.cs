namespace Miploo.App.Platform;

/// <summary>Puts text on the system clipboard (the Mac's <c>NSPasteboard.general.setString</c>,
/// StatusMenu.swift:236-241). Call on the UI thread. Never throws: a failure (another program holds the clipboard,
/// no clipboard on this platform) is logged by the implementation and the text is simply not copied.</summary>
public interface IClipboardText
{
    void SetText(string text);
}

/// <summary>No clipboard: nothing is copied.</summary>
public sealed class NoClipboardText : IClipboardText
{
    public static NoClipboardText Instance { get; } = new();

    private NoClipboardText()
    {
    }

    public void SetText(string text) => ArgumentNullException.ThrowIfNull(text);
}
