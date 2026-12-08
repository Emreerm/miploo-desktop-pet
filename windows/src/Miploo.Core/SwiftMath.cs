namespace Miploo.Core;

/// <summary>Swift's generic <c>min</c>/<c>max</c>, which differ from <see cref="Math.Min(double, double)"/>
/// when a NaN is involved: Swift <c>min(x, y)</c> is <c>y &lt; x ? y : x</c> and <c>max(x, y)</c> is
/// <c>y &gt;= x ? y : x</c>, so a NaN in the second argument is dropped while <see cref="Math"/> propagates it.
/// Used wherever a ported expression can see a NaN, so the port returns what the Mac app returns.</summary>
internal static class SwiftMath
{
    public static double Min(double x, double y) => y < x ? y : x;

    public static double Max(double x, double y) => y >= x ? y : x;
}
