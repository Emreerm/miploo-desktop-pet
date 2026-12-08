namespace Miploo.Core;

/// <summary>Where a speech bubble goes relative to its pet, in Mac screen coordinates (origin bottom-left, y up), as
/// the Swift core. The Windows shell flips y when it converts to its top-left screen coordinates.</summary>
public static class BubbleLayout
{
    /// <param name="Origin">The bubble's bottom-left, tail included.</param>
    /// <param name="TailX">The tail's left edge, from the bubble's left edge.</param>
    public readonly record struct Placement(PointD Origin, double TailX);

    /// <summary><paramref name="petRect"/>: the pet's opaque area on screen. <paramref name="bodyInset"/>: the cap
    /// width the tail must stay inside of. Centers the tail over the pet, keeps the bubble inside
    /// <paramref name="screen"/>, lowers it when the pet is near the top. A bubble wider than the screen aligns to the
    /// screen's left edge. Results are whole points, rounded half away from zero as Swift's <c>rounded()</c>.</summary>
    public static Placement Place(RectD petRect, SizeD bubbleSize, double tailWidth, double bodyInset, double gap,
        RectD screen)
    {
        var x = Clamp(Rounded(petRect.MidX - bubbleSize.Width / 2), screen.MinX, screen.MaxX - bubbleSize.Width);
        var y = SwiftMath.Min(Rounded(petRect.MaxY + gap), screen.MaxY - bubbleSize.Height);
        var tailX = Clamp(Rounded(petRect.MidX - tailWidth / 2 - x), bodyInset, bubbleSize.Width - bodyInset - tailWidth);
        return new Placement(new PointD(x, y), tailX);
    }

    /// <summary>Where a pet's head is: the half of its opaque area on the side it faces (sprites are drawn facing right
    /// and mirrored when facing left). Pass it as the pet rectangle so the tail points at the head.</summary>
    public static RectD HeadArea(RectD petRect, Facing facing) =>
        petRect with
        {
            X = facing == Facing.Right ? petRect.MidX : petRect.X,
            Width = petRect.Width / 2,
        };

    private static double Rounded(double value) => Math.Round(value, MidpointRounding.AwayFromZero);

    /// <summary><paramref name="value"/> inside <paramref name="lower"/>...<paramref name="upper"/>;
    /// <paramref name="lower"/> wins when the range is empty (Swift <c>max(lower, min(value, upper))</c>).</summary>
    private static double Clamp(double value, double lower, double upper) =>
        SwiftMath.Max(lower, SwiftMath.Min(value, upper));
}
