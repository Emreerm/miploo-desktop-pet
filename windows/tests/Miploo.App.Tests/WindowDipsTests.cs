using Miploo.App.Shell;

namespace Miploo.App.Tests;

public sealed class WindowDipsTests
{
    /// <summary>Every whole pixel length up to 4000 at the Windows display scales (and some odd custom ones) survives
    /// Avalonia's truncation and rounding. Plain division would lose a pixel for 129 of these lengths at 175 % and 158
    /// at 110 %.</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2.0)]
    [InlineData(2.25)]
    [InlineData(2.5)]
    [InlineData(3.0)]
    [InlineData(3.5)]
    [InlineData(1.1)]
    [InlineData(1.3333333333333333)]
    [InlineData(1.0416666666666667)]
    public void PixelsSurviveTheRoundTrip(double scaling)
    {
        for (var pixels = 1; pixels <= 4000; pixels++)
        {
            var dips = WindowDips.ForPixels(pixels, scaling);
            Assert.Equal(pixels, (int)(dips * scaling));
            Assert.Equal(pixels, (int)Math.Round(dips * scaling));
            Assert.True(dips - pixels / scaling < 1e-9, $"{pixels} px at {scaling}: {dips} is more than a hair above {pixels / scaling}");
        }
    }

    [Fact]
    public void UnusableInputGivesZero()
    {
        Assert.Equal(0, WindowDips.ForPixels(0, 1.5));
        Assert.Equal(0, WindowDips.ForPixels(-3, 1.5));
        Assert.Equal(0, WindowDips.ForPixels(10, 0));
        Assert.Equal(0, WindowDips.ForPixels(10, double.NaN));
    }
}
