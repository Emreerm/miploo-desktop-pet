namespace Miploo.Core;

/// <summary>Speed envelope of one moving step, as a fraction of the step's full speed. It rises linearly from
/// <see cref="StartLevel"/> to 1 over <see cref="RampTime"/>, holds, and falls to <see cref="EndLevel"/> over the
/// last <see cref="RampTime"/>; a level of 1 means no ramp at that end. A step too short for both ramps peaks where
/// they meet, below full speed.</summary>
internal readonly record struct SpeedRamp
{
    public static double RampTime => 0.3;

    public SpeedRamp(double duration, double startLevel = 0, double endLevel = 0)
    {
        Duration = duration;
        StartLevel = Level(startLevel);
        EndLevel = Level(endLevel);
    }

    public double Duration { get; }

    public double StartLevel { get; }

    public double EndLevel { get; }

    private static double Level(double value) =>
        double.IsFinite(value) ? SwiftMath.Min(SwiftMath.Max(value, 0), 1) : 0;

    private bool IsValid => double.IsFinite(Duration) && Duration > 0;

    /// <summary>Fraction of full speed <paramref name="t"/> seconds into the step (<paramref name="t"/> clamped to
    /// the step).</summary>
    public double Factor(double t)
    {
        if (!IsValid || !double.IsFinite(t))
        {
            return 0;
        }
        var clamped = SwiftMath.Min(SwiftMath.Max(t, 0), Duration);
        var rise = StartLevel + (1 - StartLevel) * clamped / RampTime;
        var fall = EndLevel + (1 - EndLevel) * (Duration - clamped) / RampTime;
        // Swift min(1, rise, fall) is min(min(1, rise), fall).
        return SwiftMath.Min(SwiftMath.Max(SwiftMath.Min(SwiftMath.Min(1, rise), fall), 0), 1);
    }

    /// <summary>Distance between <paramref name="start"/> and <paramref name="end"/> seconds into the step, in seconds
    /// of full speed. Exact, so travel does not depend on how the step is sliced into ticks.</summary>
    public double Distance(double start, double end)
    {
        if (!IsValid || !double.IsFinite(start) || !double.IsFinite(end))
        {
            return 0;
        }
        var a = SwiftMath.Min(SwiftMath.Max(start, 0), Duration);
        var b = SwiftMath.Min(SwiftMath.Max(end, 0), Duration);
        if (!(b > a))
        {
            return 0;
        }
        // The factor is linear between its corners, so the trapezoid rule is exact on each piece.
        var points = new List<double> { a, b };
        points.AddRange(Corners().Where(corner => corner > a && corner < b));
        points.Sort();
        var sum = 0.0;
        for (var i = 1; i < points.Count; i++)
        {
            sum += (points[i] - points[i - 1]) * (Factor(points[i - 1]) + Factor(points[i])) / 2;
        }
        return sum;
    }

    /// <summary>Distance covered in <paramref name="dt"/> seconds when the speed is capped so the pet can still stop
    /// within <paramref name="room"/> points, braking as hard as the ramp does (full speed lost over
    /// <see cref="RampTime"/>). The cap at distance d is sqrt(2 * a * d); braking at a constant a reaches the edge
    /// exactly, in finite time.</summary>
    public static double BrakingDistance(double room, double fullSpeed, double dt)
    {
        if (!(room > 0) || !(fullSpeed > 0) || !(dt > 0))
        {
            return 0;
        }
        var deceleration = fullSpeed / RampTime;
        var cap = Math.Sqrt(2 * deceleration * room);
        var stopTime = cap / deceleration;
        if (!(dt < stopTime))
        {
            return room;
        }
        return SwiftMath.Min(cap * dt - deceleration * dt * dt / 2, room);
    }

    /// <summary>Times where the factor changes slope: the ends of the ramps and where the two ramps meet.</summary>
    private List<double> Corners()
    {
        var ramp = RampTime;
        var riseSlope = (1 - StartLevel) / ramp;
        var fallSlope = (1 - EndLevel) / ramp;
        var result = new List<double> { ramp, Duration - ramp };
        if (riseSlope + fallSlope > 0)
        {
            result.Add((EndLevel - StartLevel + fallSlope * Duration) / (riseSlope + fallSlope));
        }
        return result;
    }
}
