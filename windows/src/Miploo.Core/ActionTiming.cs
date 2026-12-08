namespace Miploo.Core;

/// <summary>How an imported action animates.</summary>
public readonly record struct ActionTiming(int FrameCount, double Fps)
{
    /// <summary>Frame to draw <paramref name="elapsed"/> seconds into an action. Loops, or holds the last
    /// frame when not looping. (Swift free function <c>frameIndex(elapsed:timing:loops:)</c>.)</summary>
    public static int FrameIndex(double elapsed, ActionTiming timing, bool loops)
    {
        if (timing.FrameCount <= 0 || !(timing.Fps > 0) || !double.IsFinite(timing.Fps)
            || !double.IsFinite(elapsed) || !(elapsed > 0))
        {
            return 0;
        }
        double count = timing.FrameCount;
        var raw = Math.Floor(elapsed * timing.Fps);
        if (!double.IsFinite(raw))
        {
            return loops ? 0 : timing.FrameCount - 1;
        }
        if (loops)
        {
            // C# % on doubles is fmod, the same as Swift truncatingRemainder(dividingBy:).
            return (int)(raw % count);
        }
        return (int)SwiftMath.Min(raw, count - 1);
    }

    /// <summary><paramref name="drawn"/> seconds rounded up to whole <paramref name="cycle"/>s, so a looping
    /// animation ends at the end of a cycle. Keeps <paramref name="drawn"/> when the rounding is not finite or
    /// one cycle is longer than <paramref name="maximum"/> (a hand-edited timing with an absurd fps), so the
    /// step never stretches past <paramref name="maximum"/> plus one cycle or freezes the pet.</summary>
    internal static double WholeCycleLength(double drawn, double cycle, double maximum)
    {
        if (!(cycle > 0) || !(cycle <= maximum))
        {
            return drawn;
        }
        var rounded = Math.Ceiling(drawn / cycle) * cycle;
        return double.IsFinite(rounded) ? rounded : drawn;
    }
}
