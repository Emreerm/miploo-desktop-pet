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
        Assert.Null(options.DemoSpeech);
        Assert.Null(options.DumpBubble);
        Assert.Null(options.Scale);
    }

    [Fact]
    public void ReadsTheBubbleDumpTextAndPath()
    {
        Assert.Equal(("Selam Boncuk!", "/tmp/b.png"),
            LaunchOptions.Parse(["--dump-bubble", "Selam Boncuk!", "/tmp/b.png"]).DumpBubble);
        Assert.Equal(("Hi", "/tmp/b.png"),
            LaunchOptions.Parse(["--scale", "1.25", "--dump-bubble", "Hi", "/tmp/b.png", "--root", "/r"]).DumpBubble);
        Assert.Null(LaunchOptions.Parse(["--dump-bubble", "Hi"]).DumpBubble);
        Assert.Null(LaunchOptions.Parse(["--dump-bubble", "Hi", "--root", "/r"]).DumpBubble);
        Assert.Null(LaunchOptions.Parse(["--dump-bubble"]).DumpBubble);
        Assert.True(LaunchOptions.Parse(["--dump-bubble"]).DumpBubbleRequested);
        Assert.True(LaunchOptions.Parse(["--dump-bubble", "Hi", "/tmp/b.png"]).DumpBubbleRequested);
        Assert.False(LaunchOptions.Parse(["--root", "/r"]).DumpBubbleRequested);
    }

    [Theory]
    [InlineData("1.25", 1.25)]
    [InlineData("2", 2.0)]
    public void ReadsTheScale(string value, double expected)
    {
        Assert.Equal(expected, LaunchOptions.Parse(["--scale", value]).Scale);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("big")]
    public void AScaleThatIsNotPositiveIsIgnored(string value)
    {
        Assert.Null(LaunchOptions.Parse(["--scale", value]).Scale);
    }

    [Fact]
    public void ReadsTheDemoTourFlag()
    {
        // Swift LaunchOptions: `demoTour = rest.contains("--demo-tour")`.
        Assert.True(LaunchOptions.Parse(["--demo-tour"]).DemoTour);
        Assert.True(LaunchOptions.Parse(["--root", "/r", "--demo-tour", "--size", "small"]).DemoTour);
        Assert.False(LaunchOptions.Parse([]).DemoTour);
        Assert.False(LaunchOptions.Parse(["--demo-meet"]).DemoTour);
    }

    [Fact]
    public void ReadsTheDemoMeetFlag()
    {
        Assert.True(LaunchOptions.Parse(["--demo-meet"]).DemoMeet);
        Assert.True(LaunchOptions.Parse(["--root", "/r", "--demo-meet", "--size", "small"]).DemoMeet);
        Assert.False(LaunchOptions.Parse([]).DemoMeet);
    }

    [Theory]
    [InlineData("2", 2)]
    [InlineData("3", 3)]
    [InlineData("4", 4)]
    public void ReadsTheDemoPetsCount(string value, int expected)
    {
        var options = LaunchOptions.Parse(["--root", "/r", "--demo-pets", value, "--demo-meet"]);
        Assert.Equal(expected, options.DemoPets);
        Assert.True(options.DemoMeet);
        Assert.Null(options.UsageError);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("5")]
    [InlineData("0")]
    [InlineData("-2")]
    [InlineData("02")]
    [InlineData("2.0")]
    [InlineData("two")]
    [InlineData("")]
    [InlineData(null)]
    public void ABadDemoPetsCountIsAUsageError(string? value)
    {
        string[] args = value is null ? ["--demo-pets"] : ["--demo-pets", value];
        var options = LaunchOptions.Parse(args);
        Assert.Null(options.DemoPets);
        Assert.True(options.DemoPetsRequested);
        Assert.StartsWith("usage: Miploo --demo-pets <n>", options.UsageError);
        Assert.Equal(3, LaunchOptions.UsageExitCode);
    }

    /// <summary>Mac options (AppDelegate.swift:127-129): read as numbers, then cleaned by <see cref="PresenceDemo"/>.</summary>
    [Fact]
    public void ReadsTheDemoPresenceOptions()
    {
        var options = LaunchOptions.Parse(["--demo-away", "5", "--demo-back", "12.5", "--demo-hour", "8"]);
        Assert.Equal((5.0, 12.5, 8.0), (options.DemoAway, options.DemoBack, options.DemoHour));
        Assert.Equal((5.0, 12.5, 8), (options.PresenceDemo.AwayAfter, options.PresenceDemo.BackAfter, options.PresenceDemo.Hour));

        var dropped = LaunchOptions.Parse(["--demo-back", "3", "--demo-hour", "7.5"]).PresenceDemo;
        Assert.Equal((null, null, null), (dropped.AwayAfter, dropped.BackAfter, dropped.Hour));
        Assert.Null(LaunchOptions.Parse(["--demo-away", "soon"]).PresenceDemo.AwayAfter);
        Assert.Equal(default, LaunchOptions.Parse([]).PresenceDemo);
    }

    /// <summary>Windows only (no Mac option): the pets act as if a full-screen app covered the primary monitor from
    /// that many seconds after launch, for <see cref="FullScreenDemo.Duration"/> seconds.</summary>
    [Fact]
    public void ReadsTheDemoFullScreenTime()
    {
        Assert.Equal(3.0, LaunchOptions.Parse(["--demo-fullscreen", "3"]).DemoFullScreen);
        Assert.Equal(0.5, LaunchOptions.Parse(["--demo-fullscreen", "0.5"]).DemoFullScreen);
        Assert.Equal(0.0, LaunchOptions.Parse(["--demo-fullscreen", "0"]).DemoFullScreen);
        Assert.Null(LaunchOptions.Parse(["--demo-fullscreen", "-1"]).DemoFullScreen);
        Assert.Null(LaunchOptions.Parse(["--demo-fullscreen", "soon"]).DemoFullScreen);
        Assert.Null(LaunchOptions.Parse(["--demo-fullscreen", "Infinity"]).DemoFullScreen);
        Assert.Null(LaunchOptions.Parse(["--demo-fullscreen"]).DemoFullScreen);
        Assert.Null(LaunchOptions.Parse([]).DemoFullScreen);
    }

    [Fact]
    public void WithoutDemoPetsThereIsNoUsageError()
    {
        var options = LaunchOptions.Parse(["--root", "/r", "--demo-meet"]);
        Assert.False(options.DemoPetsRequested);
        Assert.Null(options.UsageError);
    }

    [Fact]
    public void ReadsTheDemoSpeechLine()
    {
        Assert.Equal("Merhaba!", LaunchOptions.Parse(["--demo-speech", "Merhaba!"]).DemoSpeech);
        Assert.Null(LaunchOptions.Parse(["--demo-speech", "--root", "/r"]).DemoSpeech);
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
    public void ReadsTheDumpMenuFlag()
    {
        Assert.False(LaunchOptions.Parse([]).DumpMenu);
        Assert.True(LaunchOptions.Parse(["--dump-menu"]).DumpMenu);
        Assert.True(LaunchOptions.Parse(["--root", "/a", "--dump-menu", "--size", "large"]).DumpMenu);
        Assert.Equal(PetSize.Large, LaunchOptions.Parse(["--dump-menu", "--size", "large"]).Size);
        Assert.False(LaunchOptions.Parse(["--dump-menus"]).DumpMenu);
    }

    [Fact]
    public void ReadsTheOpenImportFlagAndItsPath()
    {
        Assert.False(LaunchOptions.Parse([]).OpenImport);
        Assert.Null(LaunchOptions.Parse([]).OpenImportPath);
        var bare = LaunchOptions.Parse(["--open-import"]);
        Assert.True(bare.OpenImport);
        Assert.Null(bare.OpenImportPath);
        var withPath = LaunchOptions.Parse(["--open-import", @"C:\sheets\cat.png", "--size", "large"]);
        Assert.True(withPath.OpenImport);
        Assert.Equal(@"C:\sheets\cat.png", withPath.OpenImportPath);
        Assert.Equal(PetSize.Large, withPath.Size);
        var followedByOption = LaunchOptions.Parse(["--open-import", "--root", "/a"]);
        Assert.True(followedByOption.OpenImport);
        Assert.Null(followedByOption.OpenImportPath);
        Assert.Equal("/a", followedByOption.Root);
        Assert.False(LaunchOptions.Parse(["--open-imports"]).OpenImport);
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
