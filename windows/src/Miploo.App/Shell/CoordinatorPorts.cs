using Avalonia.Input;
using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>A pet's window as the coordinator sees it. The real one is <c>Views.PetWindow</c>; tests use a fake.</summary>
public interface IPetWindow
{
    /// <summary>Applies the controller's current frame and shows the window without activating it.</summary>
    void ShowPet();

    /// <summary>Applies <paramref name="frame"/> (position, size, bitmap, region, click-through); does nothing when it
    /// equals the last applied frame.</summary>
    void Apply(PetFrame frame);

    /// <summary>Hides the window without closing it (out of the way of a full-screen app); <see cref="ShowPet"/> shows
    /// it again. Drops a held press. Does nothing when closed or already hidden.</summary>
    void HidePet();

    /// <summary>Closes the window for good and releases its bitmaps.</summary>
    void ClosePet();

    /// <summary>The pointer type of a press the window forwarded to the controller and holds captured, until the
    /// release, the capture is lost, or <see cref="DropStalePress"/>; null while none is held.</summary>
    PointerType? HeldPointer { get; }

    /// <summary>Forgets a held press the controller no longer has (it ended the press itself, for example on a polled
    /// button-up) and releases the pointer capture.</summary>
    void DropStalePress();
}

public interface IPetWindowFactory
{
    /// <summary>A window for <paramref name="controller"/>'s pet, not yet shown. The window forwards pointer input to
    /// the controller and reports anything that throws while doing so to <paramref name="onFailure"/>.</summary>
    IPetWindow Create(PetController controller, Action<Exception> onFailure);
}

/// <summary>The primary screen as a <see cref="ScreenSpace"/>, and a signal when screens change (resolution, display
/// scale, taskbar moved or resized).</summary>
public interface IScreenSource
{
    /// <summary>The primary screen's work area and scale; null when there is no usable screen.</summary>
    ScreenSpace? Primary { get; }

    event EventHandler? Changed;
}

/// <summary>The UI thread as the coordinator sees it (Avalonia's dispatcher in the app; tests use a fake).</summary>
public interface IUiThread
{
    /// <summary>The caller is on the UI thread.</summary>
    bool CheckAccess();

    /// <summary>Runs <paramref name="action"/> on the UI thread later.</summary>
    void Post(Action action);
}
