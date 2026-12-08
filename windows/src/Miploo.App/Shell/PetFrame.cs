using Miploo.Core;
using DipSize = Avalonia.Size;
using ScreenPixelPoint = Avalonia.PixelPoint;
using ScreenPixelRect = Avalonia.PixelRect;

namespace Miploo.App.Shell;

/// <summary>Everything a pet window needs for one tick, decided by <see cref="PetController"/>. The view applies it
/// as it is, without knowing any rule.</summary>
/// <param name="Action">The action whose frame to draw.</param>
/// <param name="FrameIndex">The frame of <paramref name="Action"/> to draw, always a valid index.</param>
/// <param name="FacingLeft">Draw the mirrored frame (<see cref="LoadedAction.Flipped"/>).</param>
/// <param name="WindowPosition">The window's top-left corner in physical screen pixels (<c>Window.Position</c>).</param>
/// <param name="WindowSize">The window's size in DIPs (<c>Width</c>/<c>Height</c>); the whole canvas is stretched over
/// it nearest-neighbour (see <see cref="ScreenSpace.InsetPixels"/>).</param>
/// <param name="ClickThrough">Mouse input passes to whatever is below the window (Swift
/// <c>ignoresMouseEvents = !isDragging &amp;&amp; !hitRect.contains(mouseLocation)</c>).</param>
/// <param name="HitArea">The part of the window that takes mouse input, in physical pixels relative to its top-left
/// corner, for <c>IWindowStyler.SetHitArea</c>: the drawn frame's opaque area, an empty rect when the frame has no
/// opaque pixel, and null (the whole window) while the pet is dragged.</param>
public readonly record struct PetFrame(
    PetAction Action,
    int FrameIndex,
    bool FacingLeft,
    ScreenPixelPoint WindowPosition,
    DipSize WindowSize,
    bool ClickThrough,
    ScreenPixelRect? HitArea);
