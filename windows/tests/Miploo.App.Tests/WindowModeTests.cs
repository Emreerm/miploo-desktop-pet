using Miploo.App.Platform;

namespace Miploo.App.Tests;

public sealed class WindowModeTests
{
    [Fact]
    public void AutoIsLayeredOnACompositionWindowAndRegionOtherwise()
    {
        Assert.Equal(WindowMode.Layered, WindowModes.Resolve(WindowMode.Auto, composedWithoutRedirectionBitmap: true));
        Assert.Equal(WindowMode.Region, WindowModes.Resolve(WindowMode.Auto, composedWithoutRedirectionBitmap: false));
    }

    [Theory]
    [InlineData(WindowMode.Layered)]
    [InlineData(WindowMode.Region)]
    [InlineData(WindowMode.Plain)]
    public void AnExplicitModeStays(WindowMode mode)
    {
        Assert.Equal(mode, WindowModes.Resolve(mode, composedWithoutRedirectionBitmap: true));
        Assert.Equal(mode, WindowModes.Resolve(mode, composedWithoutRedirectionBitmap: false));
    }
}
