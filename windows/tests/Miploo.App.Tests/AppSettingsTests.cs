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
        Load().SetSamplePetInstalled(true);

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
    public void ACorruptFileReadsAsDefaultsAndIsReplacedOnWrite(string content)
    {
        File.WriteAllText(FilePath, content);
        var settings = Load();
        Assert.False(settings.SamplePetInstalled);
        Assert.Single(_warnings);

        settings.SetSamplePetInstalled(true);

        Assert.True(Load().SamplePetInstalled);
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

    [Fact]
    public void AFailedWriteKeepsTheOldFileAndValue()
    {
        File.WriteAllText(FilePath, "{ \"samplePetInstalled\": false }");
        var settings = Load();
        // A folder where the file should go makes the final move fail.
        File.Delete(FilePath);
        Directory.CreateDirectory(FilePath);

        Assert.ThrowsAny<IOException>(() => settings.SetSamplePetInstalled(true));

        Assert.False(settings.SamplePetInstalled);
        Assert.Equal([AppSettings.FileName], Directory.GetFileSystemEntries(_root).Select(Path.GetFileName));
    }
}
