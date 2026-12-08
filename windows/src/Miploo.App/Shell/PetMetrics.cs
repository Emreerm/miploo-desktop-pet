using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>Sizes and hit areas of a loaded pet in the core's point space (x right, y up; see
/// <see cref="ScreenSpace"/>). Ported from <c>PetController.pointsPerPixel(for:)</c>, <c>LoadedPet.size(of:)</c>,
/// <c>Sprite.hitRect(in:scale:)</c> and <c>PetController.present</c>.</summary>
public static class PetMetrics
{
    /// <summary>Swift <c>settings.petSize.walkHeightPoints / pet.walkContentHeight</c>.</summary>
    public static double PointsPerPixel(PetSize size, LoadedPet pet)
    {
        ArgumentNullException.ThrowIfNull(pet);
        return size.WalkHeightPoints / pet.WalkContentHeight;
    }

    /// <summary>The action's canvas drawn at <paramref name="pointsPerPixel"/> times its own scale (Swift
    /// <c>LoadedPet.size(of:pointsPerPixel:)</c>).</summary>
    public static SizeD FrameSize(LoadedAction action, double pointsPerPixel)
    {
        ArgumentNullException.ThrowIfNull(action);
        var scale = pointsPerPixel * action.Scale;
        return new SizeD(action.PixelWidth * scale, action.PixelHeight * scale);
    }

    /// <summary>Like <see cref="FrameSize(LoadedAction, double)"/>; zero for an action the pet does not have.</summary>
    public static SizeD FrameSize(LoadedPet pet, PetAction action, double pointsPerPixel)
    {
        ArgumentNullException.ThrowIfNull(pet);
        return pet.Actions.TryGetValue(action, out var loaded) ? FrameSize(loaded, pointsPerPixel) : new SizeD(0, 0);
    }

    /// <summary>Points from the frame's bottom edge to the lowest opaque row (Swift
    /// <c>CGFloat(loaded.bottomInset) * scale</c>, with <c>scale = pointsPerPixel * loaded.scale</c>).</summary>
    public static double BottomInsetPoints(LoadedAction action, double pointsPerPixel)
    {
        ArgumentNullException.ThrowIfNull(action);
        return action.BottomInset * pointsPerPixel * action.Scale;
    }

    /// <summary>The opaque area (alpha &gt;= 128) of frame <paramref name="index"/> for <paramref name="facing"/>,
    /// drawn into <paramref name="frame"/> (core points, y up, usually <see cref="WindowPlacement.Frame"/>). The pixel
    /// scale comes from the frame's height, as in Swift <c>present</c>: <c>frame.height / pixelSize.height</c>, so
    /// it matches what the snapped window actually shows. <see cref="RectD.Zero"/> for an empty frame or an index
    /// out of range.</summary>
    public static RectD HitRect(LoadedAction action, int index, Facing facing, RectD frame)
    {
        ArgumentNullException.ThrowIfNull(action);
        var bounds = facing == Facing.Left ? action.FlippedOpaqueBounds : action.OpaqueBounds;
        if (index < 0 || index >= bounds.Count || bounds[index] is not { } opaque || action.PixelHeight <= 0)
        {
            return RectD.Zero;
        }
        var scale = frame.Height / action.PixelHeight;
        // Swift Sprite: opaque bounds moved to a bottom-left origin, y = imageHeight - y - height.
        var height = action.Frames[index].Height;
        var fromBottom = height - opaque.Y - opaque.Height;
        return new RectD(frame.MinX + opaque.X * scale, frame.MinY + fromBottom * scale,
            opaque.Width * scale, opaque.Height * scale);
    }

    /// <summary>CGRect <c>contains</c>: min edges inside, max edges outside. An empty rect contains nothing.</summary>
    public static bool Contains(RectD rect, PointD point) =>
        rect.Width > 0 && rect.Height > 0
        && point.X >= rect.MinX && point.X < rect.MaxX && point.Y >= rect.MinY && point.Y < rect.MaxY;
}
