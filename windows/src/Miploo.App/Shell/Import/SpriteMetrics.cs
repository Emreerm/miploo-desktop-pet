using Miploo.Core;

namespace Miploo.App.Shell.Import;

/// <summary>Canvas size of an action's frames and the transparent rows under the lowest opaque pixel (Swift
/// <c>SpriteMetrics</c>, ImportModel.swift:333-350), in pixels.</summary>
public sealed record SpriteMetrics(double Width, double Height, double BottomInset)
{
    /// <summary>Height of the visible part above the floor.</summary>
    public double StandingHeight => Height - BottomInset;

    /// <summary>The first frame's canvas and the smallest inset of the frames that have an opaque pixel (0 when none
    /// has); null when there are no frames.</summary>
    public static SpriteMetrics? Of(IReadOnlyList<RgbaImage> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (frames.Count == 0)
        {
            return null;
        }
        var insets = frames
            .Select(frame => frame.OpaqueBounds() is { } bounds ? frame.Height - bounds.Y - bounds.Height : (int?)null)
            .OfType<int>()
            .ToList();
        return new SpriteMetrics(frames[0].Width, frames[0].Height, insets.Count == 0 ? 0 : insets.Min());
    }
}
