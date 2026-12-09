using System.Text.Json.Nodes;
using Miploo.App.Shell;

namespace Miploo.App.Tests;

public sealed class AppSettingsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("miploo-settings-").FullName;
    private readonly List<string> _warnings = [];

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    private string FilePath => Path.Combine(_root, AppSettings.FileName);

    private AppSettings Load() => AppSettings.Load(_root, _warnings.Add);

    [Fact]
    public void AMissingFileReadsAsDefaultsAndIsNotCreated()
    {
        var settings = Load();
        Assert.False(settings.SamplePetInstalled);
        Assert.False(File.Exists(FilePath));
        Assert.Empty(_warnings);
    }

    [Fact]
    public void TheFlagIsWrittenAndReadBack()
    {
        Assert.True(Load().SetSamplePetInstalled(true));

        Assert.True(Load().SamplePetInstalled);
        var json = JsonNode.Parse(File.ReadAllText(FilePath))!.AsObject();
        Assert.True(json["samplePetInstalled"]!.GetValue<bool>());
        Assert.Equal([AppSettings.FileName], Directory.GetFileSystemEntries(_root).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("[true]")]
    [InlineData("\"samplePetInstalled\"")]
    public void ACorruptFileReadsAsDefaultsAndIsKeptOnceBeforeItIsReplaced(string content)
    {
        File.WriteAllText(FilePath, content);
        var settings = Load();
        Assert.False(settings.SamplePetInstalled);
        Assert.Single(_warnings);

        settings.SetSamplePetInstalled(true);

        Assert.True(Load().SamplePetInstalled);
        Assert.Equal(content, File.ReadAllText(FilePath + AppSettings.DamagedSuffix));
    }

    [Theory]
    [InlineData("{ \"samplePetInstalled\": \"yes\" }")]
    [InlineData("{ \"samplePetInstalled\": 1 }")]
    [InlineData("{ \"samplePetInstalled\": null }")]
    public void AValueOfTheWrongTypeReadsAsFalse(string content)
    {
        File.WriteAllText(FilePath, content);
        Assert.False(Load().SamplePetInstalled);
    }

    [Fact]
    public void UnknownKeysSurviveAWrite()
    {
        File.WriteAllText(FilePath, "{ \"language\": \"tr\", \"petSize\": \"large\" }");

        Load().SetSamplePetInstalled(true);

        var json = JsonNode.Parse(File.ReadAllText(FilePath))!.AsObject();
        Assert.Equal("tr", json["language"]!.GetValue<string>());
        Assert.Equal("large", json["petSize"]!.GetValue<string>());
        Assert.True(json["samplePetInstalled"]!.GetValue<bool>());
    }

    [Fact]
    public void AnUnchangedValueIsNotWritten()
    {
        File.WriteAllText(FilePath, "{ \"samplePetInstalled\": true }");
        var before = File.GetLastWriteTimeUtc(FilePath);
        File.SetLastWriteTimeUtc(FilePath, before.AddDays(-1));

        Load().SetSamplePetInstalled(true);

        Assert.Equal(before.AddDays(-1), File.GetLastWriteTimeUtc(FilePath));
    }

    private string[] Entries() => Directory.GetFileSystemEntries(_root).Select(Path.GetFileName).Order().ToArray()!;

    /// <summary>A real refusal from the file system, on every OS: a folder stands where the file goes. Windows
    /// reports it as UnauthorizedAccessException, macOS as IOException; the contract is the same.</summary>
    [Fact]
    public void AWriteTheFileSystemRefusesReturnsFalseAndChangesNothing()
    {
        Directory.CreateDirectory(FilePath);
        var settings = Load();

        Assert.False(settings.SetSamplePetInstalled(true));

        Assert.False(settings.SamplePetInstalled);
        var warning = Assert.Single(_warnings);
        Assert.StartsWith("settings: samplePetInstalled not saved (", warning, StringComparison.Ordinal);
        Assert.True(Directory.Exists(FilePath));
        Assert.Equal([AppSettings.FileName], Entries());
    }

    public static TheoryData<string> Refusals => ["io", "access", "security", "notsupported"];

    private static Exception Refusal(string kind) => kind switch
    {
        "io" => new IOException("sharing violation"),
        "access" => new UnauthorizedAccessException("access denied"),
        "security" => new System.Security.SecurityException("no"),
        _ => new NotSupportedException("path"),
    };

    /// <summary>Whatever type the OS picks for a failed replace, the old file and value stay, one warning is
    /// reported, nothing throws, and no temp file is left.</summary>
    [Theory]
    [MemberData(nameof(Refusals))]
    public void AFailedReplaceKeepsTheOldFileAndValue(string kind)
    {
        const string old = "{ \"samplePetInstalled\": false, \"language\": \"tr\" }";
        File.WriteAllText(FilePath, old);
        var attempts = 0;
        var settings = AppSettings.Load(_root, _warnings.Add, (_, _) =>
        {
            attempts++;
            throw Refusal(kind);
        });

        Assert.False(settings.SetSamplePetInstalled(true));

        Assert.False(settings.SamplePetInstalled);
        Assert.Equal(old, File.ReadAllText(FilePath));
        Assert.Single(_warnings);
        Assert.Equal([AppSettings.FileName], Entries());
        // IOException and access denied are retried (a scanner holding the file); the others fail at once.
        Assert.Equal(kind is "io" or "access" ? 6 : 1, attempts);
    }

    /// <summary>Part 6 task 1: the warnings name the error's kind, never its message (which quotes the full path).</summary>
    [Fact]
    public void AnUnreadableFileLogsTheKindNotThePath()
    {
        File.WriteAllText(FilePath, "{}");

        AppSettings.LoadFile(FilePath, _warnings.Add, move: null, read: _ => throw LeakyErrors.Io());

        var warning = Assert.Single(_warnings);
        Assert.StartsWith("settings: settings.json could not be read (", warning, StringComparison.Ordinal);
        LeakyErrors.AssertKindOnly(warning, nameof(IOException));
    }

    [Fact]
    public void ARefusedWriteLogsTheKindNotThePath()
    {
        var settings = AppSettings.Load(_root, _warnings.Add, (_, _) =>
            throw new NotSupportedException($"The given path's format is not supported: '{LeakyErrors.FilePath}'."));

        Assert.False(settings.SetSamplePetInstalled(true));

        LeakyErrors.AssertKindOnly(Assert.Single(_warnings), nameof(NotSupportedException));
    }

    [Fact]
    public void AProgrammingErrorIsNotSwallowed()
    {
        var settings = AppSettings.Load(_root, _warnings.Add, (_, _) => throw new InvalidOperationException("bug"));
        Assert.Throws<InvalidOperationException>(() => settings.SetSamplePetInstalled(true));
        Assert.Empty(_warnings);
    }
    [Fact]
    public void SpeechBubblesAreOnWhenTheKeyIsAbsent()
    {
        Assert.True(Load().SpeechBubbles);
        File.WriteAllText(FilePath, "{ \"samplePetInstalled\": true }");
        Assert.True(Load().SpeechBubbles);
    }

    [Theory]
    [InlineData("{ \"speechBubbles\": false }", false)]
    [InlineData("{ \"speechBubbles\": true }", true)]
    [InlineData("{ \"speechBubbles\": \"NO\" }", true)]
    [InlineData("{ \"speechBubbles\": 0 }", true)]
    [InlineData("{ \"speechBubbles\": null }", true)]
    [InlineData("{ not json", true)]
    [InlineData("[false]", true)]
    public void SpeechBubblesReadTolerantlyOnlyAStoredFalseTurnsThemOff(string content, bool expected)
    {
        File.WriteAllText(FilePath, content);

        Assert.Equal(expected, Load().SpeechBubbles);
    }

    [Fact]
    public void WritingAnotherKeyKeepsSpeechBubbles()
    {
        File.WriteAllText(FilePath, "{ \"speechBubbles\": false }");

        Assert.True(Load().SetSamplePetInstalled(true));

        Assert.False(Load().SpeechBubbles);
    }
}
