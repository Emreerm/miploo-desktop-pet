namespace Miploo.Core;

/// <summary>A point in screen points (CoreGraphics <c>CGPoint</c>). The core keeps the Mac convention where it
/// matters (<see cref="BubbleLayout"/>: origin bottom-left, y up).</summary>
public readonly record struct PointD(double X, double Y);

/// <summary>A size in screen points (CoreGraphics <c>CGSize</c>).</summary>
public readonly record struct SizeD(double Width, double Height);

/// <summary>A rectangle in screen points (CoreGraphics <c>CGRect</c>) with a non-negative size: origin
/// (<see cref="X"/>, <see cref="Y"/>) is the corner with the smallest coordinates.</summary>
public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public static RectD Zero => default;

    public double MinX => X;

    public double MidX => X + Width / 2;

    public double MaxX => X + Width;

    public double MinY => Y;

    public double MidY => Y + Height / 2;

    public double MaxY => Y + Height;

    /// <summary>True when <paramref name="other"/> lies entirely inside this rectangle, edges included
    /// (<c>CGRect.contains(_: CGRect)</c> for non-empty rectangles).</summary>
    public bool Contains(RectD other) =>
        other.MinX >= MinX && other.MaxX <= MaxX && other.MinY >= MinY && other.MaxY <= MaxY;
}
