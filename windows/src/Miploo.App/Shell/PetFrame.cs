using Miploo.Core;
using DipSize = Avalonia.Size;
using ScreenPixelPoint = Avalonia.PixelPoint;
using ScreenPixelRect = Avalonia.PixelRect;
using ScreenPixelSize = Avalonia.PixelSize;

namespace Miploo.App.Shell;

/// <summary>Everything a pet window needs for one tick, decided by <see cref="PetController"/>. The view applies it
/// as it is, without knowing any rule.</summary>
/// <param name="Action">The action whose frame to draw.</param>
/// <param name="FrameIndex">The frame of <paramref name="Action"/> to draw, always a valid index.</param>
/// <param name="FacingLeft">Draw the mirrored frame (<see cref="LoadedAction.Flipped"/>).</param>
/// <param name="WindowPosition">The window's top-left corner in physical screen pixels (<c>Window.Position</c>).</param>
/// <param name="WindowSize">The window's size in DIPs at the PRIMARY monitor's scale, for information only: a window
/// on a monitor with another scale has another DIP size. Size the window from <paramref name="WindowPixelSize"/>.</param>
/// <param name="ClickThrough">Mouse input passes to whatever is below the window (Swift
/// <c>ignoresMouseEvents = !isDragging &amp;&amp; !hitRect.contains(mouseLocation)</c>).</param>
/// <param name="WindowRegion">For <c>IWindowStyler.SetHitArea</c>, whose region mode clips drawing as well as input:
/// the bounds of every pixel the frame draws (alpha &gt; 0, both facings) after the nearest-neighbour stretch, in
/// physical pixels relative to the window's top-left corner, one pixel wider on each side and clipped to the window
/// (<see cref="ScreenSpace.DrawnRegion"/>). Null (the whole window) while the pet is pressed or dragged and for a
/// fully transparent frame; never an empty rect, which would hide the pet. Click-through and hover use the opaque
/// hit rect (alpha &gt;= 128), not this.</param>
/// <param name="WindowPixelSize">The window's size in physical pixels (<see cref="WindowPlacement.PixelSize"/>): what
/// the view sizes the window to, on whichever monitor it is (Width = pixels / the window's own render scaling). The
/// whole canvas is stretched over it nearest-neighbour (see <see cref="ScreenSpace.InsetPixels"/>), and
/// <paramref name="WindowRegion"/> lies inside it.</param>
public readonly record struct PetFrame(
    PetAction Action,
    int FrameIndex,
    bool FacingLeft,
    ScreenPixelPoint WindowPosition,
    DipSize WindowSize,
    bool ClickThrough,
    ScreenPixelRect? WindowRegion,
    ScreenPixelSize WindowPixelSize);
