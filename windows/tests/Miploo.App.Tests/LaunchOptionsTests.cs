using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Tests;

public sealed class LaunchOptionsTests
{
    [Fact]
    public void NoArgumentsSetNothing()
    {
        var options = LaunchOptions.Parse([]);

        Assert.Null(options.Root);
        Assert.Null(options.Language);
        Assert.Null(options.DemoDrop);
        Assert.Null(options.DemoHover);
        Assert.Null(options.Size);
        Assert.Null(options.WindowMode);
        Assert.Null(options.DumpFrame);
        Assert.Null(options.SpeechBubbles);
    }

    [Theory]
    [InlineData("on", true)]
    [InlineData("off", false)]
    public void ReadsSpeechBubblesOnOrOff(string value, bool expected)
    {
        Assert.Equal(expected, LaunchOptions.Parse(["--speech-bubbles", value]).SpeechBubbles);
    }

    [Theory]
    [InlineData("ON")]
    [InlineData("yes")]
    [InlineData("NO")]
    [InlineData("1")]
    [InlineData("")]
    public void AnUnknownSpeechBubblesValueIsIgnored(string value)
    {
        Assert.Null(LaunchOptions.Parse(["--speech-bubbles", value]).SpeechBubbles);
        Assert.Null(LaunchOptions.Parse(["--speech-bubbles"]).SpeechBubbles);
        Assert.Null(LaunchOptions.Parse(["--speech-bubbles", "--root", "/a"]).SpeechBubbles);
        Assert.False(LaunchOptions.Parse(["--speech-bubbles", "on", "--speech-bubbles", "off"]).SpeechBubbles);
    }

    [Fact]
    public void ReadsTheDumpFramePath()
    {
        Assert.Equal("/tmp/frame.png", LaunchOptions.Parse(["--dump-frame", "/tmp/frame.png"]).DumpFrame);
        Assert.Null(LaunchOptions.Parse(["--dump-frame", "--root", "/a"]).DumpFrame);
        Assert.Null(LaunchOptions.Parse(["--dump-frame"]).DumpFrame);
    }

    [Fact]
    public void ReadsTheRoot()
    {
        Assert.Equal("/tmp/miploo root", LaunchOptions.Parse(["--root", "/tmp/miploo root"]).Root);
    }

    [Theory]
    [InlineData("system", AppLanguage.System)]
    [InlineData("tr", AppLanguage.Turkish)]
    [InlineData("en", AppLanguage.English)]
    public void ReadsTheLanguageByItsStoredValue(string value, AppLanguage expected)
    {
        Assert.Equal(expected, LaunchOptions.Parse(["--language", value]).Language);
    }

    [Theory]
    [InlineData("TR")]
    [InlineData("turkish")]
    [InlineData("")]
    public void AnUnknownLanguageIsIgnored(string value)
    {
        Assert.Null(LaunchOptions.Parse(["--language", value]).Language);
    }

    [Fact]
    public void ReadsTheDemoNumbersWithTheInvariantCulture()
    {
        var original = Thread.CurrentThread.CurrentCulture;
        try
        {
            // A comma-decimal culture must not change how "2.5" reads.
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            var options = LaunchOptions.Parse(["--demo-drop", "120.5", "--demo-hover", "2.5"]);

            Assert.Equal(120.5, options.DemoDrop);
            Assert.Equal(2.5, options.DemoHover);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1e400")]
    [InlineData("")]
    public void ANumberThatIsNotFiniteIsIgnored(string value)
    {
        Assert.Null(LaunchOptions.Parse(["--demo-drop", value]).DemoDrop);
    }

    [Fact]
    public void ANegativeNumberIsAValueNotAnOption()
    {
        Assert.Equal(-3, LaunchOptions.Parse(["--demo-drop", "-3"]).DemoDrop);
    }

    [Theory]
    [InlineData("small", PetSize.Small)]
    [InlineData("medium", PetSize.Medium)]
    [InlineData("large", PetSize.Large)]
    public void ReadsTheSize(string value, PetSize expected)
    {
        Assert.Equal(expected, LaunchOptions.Parse(["--size", value]).Size);
    }

    [Fact]
    public void AnUnknownSizeIsIgnored()
    {
        Assert.Null(LaunchOptions.Parse(["--size", "huge"]).Size);
    }

    [Theory]
    [InlineData("auto", WindowMode.Auto)]
    [InlineData("layered", WindowMode.Layered)]
    [InlineData("region", WindowMode.Region)]
    [InlineData("plain", WindowMode.Plain)]
    public void ReadsTheWindowMode(string value, WindowMode expected)
    {
        Assert.Equal(expected, LaunchOptions.Parse(["--window-mode", value]).WindowMode);
    }

    [Theory]
    [InlineData("Region")]
    [InlineData("rgn")]
    public void AnUnknownWindowModeIsIgnored(string value)
    {
        Assert.Null(LaunchOptions.Parse(["--window-mode", value]).WindowMode);
    }

    [Theory]
    [InlineData("--window-mode")]
    [InlineData("--root")]
    [InlineData("--language")]
    [InlineData("--demo-drop")]
    [InlineData("--demo-hover")]
    [InlineData("--size")]
    public void AnOptionAtTheEndWithoutAValueIsNotSet(string option)
    {
        var options = LaunchOptions.Parse([option]);

        Assert.Equal(LaunchOptions.Parse([]), options);
    }

    [Fact]
    public void AnOptionFollowedByAnotherOptionHasNoValueAndDoesNotSwallowIt()
    {
        var options = LaunchOptions.Parse(["--root", "--language", "tr"]);

        Assert.Null(options.Root);
        Assert.Equal(AppLanguage.Turkish, options.Language);
    }

    [Fact]
    public void UnknownArgumentsAreIgnored()
    {
        var options = LaunchOptions.Parse(["--open-import", "stray", "-language", "en", "--size", "large", "--demo-tour"]);

        Assert.Equal(PetSize.Large, options.Size);
        Assert.Null(options.Language);
        Assert.Null(options.Root);
    }

    [Fact]
    public void ARepeatedOptionKeepsTheLast()
    {
        var options = LaunchOptions.Parse(
            ["--root", "/a", "--root", "/b", "--size", "small", "--size", "large", "--demo-hover", "1", "--demo-hover", "4"]);

        Assert.Equal("/b", options.Root);
        Assert.Equal(PetSize.Large, options.Size);
        Assert.Equal(4, options.DemoHover);
    }

    [Fact]
    public void ARepeatedOptionWhoseLastValueIsMissingIsNotSet()
    {
        Assert.Null(LaunchOptions.Parse(["--root", "/a", "--root"]).Root);
    }

    [Fact]
    public void OptionNamesAreCaseSensitive()
    {
        Assert.Null(LaunchOptions.Parse(["--ROOT", "/a"]).Root);
    }

    [Fact]
    public void NullArgumentsAreRejected()
    {
        Assert.Throws<ArgumentNullException>(() => LaunchOptions.Parse(null!));
    }
}
