namespace Miploo.Core;

/// <summary>
/// Source of random numbers for the core. Mirrors the Swift
/// <c>RandomNumberGenerator</c> use in ScreenPetCore so that a seeded source
/// draws in the same order as the Mac app.
/// </summary>
public interface IRandomSource
{
    /// <summary>A uniformly distributed 64-bit value (Swift <c>next()</c>).</summary>
    ulong NextUInt64();

    /// <summary>A value in the closed range [<paramref name="min"/>, <paramref name="max"/>]
    /// (Swift <c>Double.random(in: min...max)</c>).</summary>
    double NextDouble(double min, double max);

    /// <summary>A value with 0 &lt;= x &lt; <paramref name="total"/>
    /// (Swift <c>Double.random(in: 0..&lt;total)</c>).</summary>
    double NextDoubleBelow(double total);

    /// <summary>Swift <c>Bool.random()</c>.</summary>
    bool NextBool();

    /// <summary>An index with 0 &lt;= i &lt; <paramref name="count"/>
    /// (Swift <c>Int.random(in: 0..&lt;count)</c> / <c>randomElement()</c>).</summary>
    int NextIndex(int count);
}
