namespace Miploo.App.Tests;

public sealed class AppLogTests
{
    [Fact]
    public void LinesBeforeStartAreDroppedAndLinesAfterAreWritten()
    {
        using var temp = new TempDirectory("miploo-log");
        var log = new AppLog();

        log.Write("before");
        log.Start(temp.Path);
        log.Write("after");

        var text = File.ReadAllText(Path.Combine(temp.Path, AppLog.FileName));
        Assert.DoesNotContain("before", text, StringComparison.Ordinal);
        Assert.Contains(" after", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AFullLogMovesToThePreviousFileSoAtMostTwiceTheCapIsKept()
    {
        using var temp = new TempDirectory("miploo-log");
        var log = new AppLog(maxBytes: 200);
        log.Start(temp.Path);

        for (var i = 0; i < 50; i++)
        {
            log.Write($"line {i:D2} with some padding text");
        }

        var current = new FileInfo(Path.Combine(temp.Path, AppLog.FileName));
        var previous = new FileInfo(Path.Combine(temp.Path, AppLog.PreviousFileName));
        Assert.True(previous.Exists);
        Assert.True(!current.Exists || current.Length < 200);
        Assert.True(previous.Length < 200 + 100);
        Assert.Contains("line 49", (current.Exists ? File.ReadAllText(current.FullName) : "") + File.ReadAllText(previous.FullName), StringComparison.Ordinal);
    }

    [Fact]
    public void AnOversizedLogFromAnEarlierRunIsRotatedAtStart()
    {
        using var temp = new TempDirectory("miploo-log");
        Directory.CreateDirectory(temp.Path);
        File.WriteAllText(Path.Combine(temp.Path, AppLog.FileName), new string('x', 500));

        new AppLog(maxBytes: 200).Start(temp.Path);

        Assert.False(File.Exists(Path.Combine(temp.Path, AppLog.FileName)));
        Assert.Equal(500, new FileInfo(Path.Combine(temp.Path, AppLog.PreviousFileName)).Length);
    }

    [Fact]
    public void AnUnwritableRootDoesNotThrow()
    {
        using var temp = new TempDirectory("miploo-log");
        Directory.CreateDirectory(temp.Path);
        var notAFolder = Path.Combine(temp.Path, "file");
        File.WriteAllText(notAFolder, "x");
        var log = new AppLog();

        log.Start(notAFolder);
        log.Write("ignored");
    }
}
