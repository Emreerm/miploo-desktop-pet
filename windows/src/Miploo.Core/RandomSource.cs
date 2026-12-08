namespace Miploo.Core;

/// <summary>
/// Derives every <see cref="IRandomSource"/> draw from <see cref="NextUInt64"/> the way
/// the Swift standard library does, so a ported generator consumes the same number of
/// 64-bit values per call as on the Mac.
/// </summary>
public abstract class RandomSource : IRandomSource
{
    private const int SignificandBits = 53;
    private const ulong MaxSignificand = 1UL << SignificandBits;
    private const double HalfUlpOfOne = 1.0 / MaxSignificand; // Double.ulpOfOne / 2

    public abstract ulong NextUInt64();

    public double NextDouble(double min, double max)
    {
        if (!double.IsFinite(min) || !double.IsFinite(max) || min > max)
        {
            throw new ArgumentOutOfRangeException(nameof(max), $"Invalid closed range {min}...{max}.");
        }
        var delta = max - min;
        if (!double.IsFinite(delta))
        {
            throw new ArgumentOutOfRangeException(nameof(max), "Range width is not finite.");
        }
        // Swift ClosedRange<Double>.random: next(upperBound: 2^53 + 1).
        var rand = NextBelow(MaxSignificand + 1);
        if (rand == MaxSignificand)
        {
            return max;
        }
        return Math.Min(delta * (rand * HalfUlpOfOne) + min, max);
    }

    public double NextDoubleBelow(double total)
    {
        if (!double.IsFinite(total) || total <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(total), $"Invalid half-open range 0..<{total}.");
        }
        // Swift Range<Double>.random: low 53 bits, redraw if rounding hits the bound.
        while (true)
        {
            var rand = NextUInt64() & (MaxSignificand - 1);
            var value = total * (rand * HalfUlpOfOne);
            if (value < total)
            {
                return value;
            }
        }
    }

    // Swift Bool.random(using:).
    public bool NextBool() => ((NextUInt64() >> 17) & 1) == 0;

    public int NextIndex(int count)
    {
        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Count must be positive.");
        }
        return (int)NextBelow((ulong)count);
    }

    /// <summary>Swift <c>RandomNumberGenerator.next(upperBound:)</c> (Lemire, unbiased).</summary>
    private ulong NextBelow(ulong upperBound)
    {
        var high = Math.BigMul(NextUInt64(), upperBound, out var low);
        if (low < upperBound)
        {
            var threshold = (0UL - upperBound) % upperBound;
            while (low < threshold)
            {
                high = Math.BigMul(NextUInt64(), upperBound, out low);
            }
        }
        return high;
    }
}
