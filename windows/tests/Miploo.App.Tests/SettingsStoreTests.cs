using System.Text.Json.Nodes;
using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly TempDirectory _root = new("miploo-settings-store");
    private readonly List<string> _warnings = [];
    private readonly List<SettingsStore> _stores = [];

    public SettingsStoreTests()
    {
        Directory.CreateDirectory(_root.Path);
    }

    public void Dispose() => _root.Dispose();

    private string FilePath => Path.Combine(_root.Path, AppSettings.FileName);

    /// <summary>A store on the test file. Earlier stores are flushed first, so a reopened store reads what the
    /// earlier ones wrote (their writes run on the store's writer thread).</summary>
    private SettingsStore Open(LaunchOptions? overrides = null, Action<string, string>? move = null)
    {
        FlushAll();
        var store = new SettingsStore(FilePath, overrides ?? new LaunchOptions(), Warn, move);
        _stores.Add(store);
        return store;
    }

    /// <summary>The warning callback may run on the writer thread.</summary>
    private void Warn(string line)
    {
        lock (_warnings)
        {
            _warnings.Add(line);
        }
    }

    private void FlushAll()
    {
        foreach (var store in _stores)
        {
            store.Flush();
        }
    }

    private JsonObject OnDisk()
    {
        FlushAll();
        return JsonNode.Parse(File.ReadAllText(FilePath))!.AsObject();
    }

    private string[] Entries()
    {
        FlushAll();
        return Directory.GetFileSystemEntries(_root.Path).Select(Path.GetFileName).Order().ToArray()!;
    }

    private List<string> Warnings()
    {
        FlushAll();
        return _warnings;
    }

    private static void AssertDefaults(SettingsStore store)
    {
        Assert.Equal(PetSize.Medium, store.PetSize);
        Assert.False(store.IsHidden);
        Assert.True(store.SpeechBubbles);
        Assert.Equal(AppLanguage.System, store.Language);
        Assert.False(store.TourSeen);
        Assert.False(store.SamplePetInstalled);
        Assert.Null(store.SelectedPetId);
    }

    // Reading

    [Fact]
    public void AMissingFileGivesTheMacDefaultsAndIsNotCreated()
    {
        AssertDefaults(Open());
        Assert.False(File.Exists(FilePath));
        Assert.Empty(_warnings);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("{ \"petSize\": \"large\", ")]
    [InlineData("[\"large\"]")]
    [InlineData("null")]
    [InlineData("\u0000\u0001garbage")]
    public void AnEmptyOrDamagedFileGivesTheDefaults(string content)
    {
        File.WriteAllText(FilePath, content);

        AssertDefaults(Open());
        Assert.Single(_warnings);
    }

    /// <summary>A hand-edited file: every key with a value of the wrong type or spelling reads as its default, alone
    /// (the other keys keep their values).</summary>
    [Fact]
    public void AValueOfTheWrongTypeReadsAsThatKeysDefault()
    {
        File.WriteAllText(FilePath, """
            {
              "petSize": "LARGE",
              "isHidden": "true",
              "speechBubbles": 0,
              "language": "de",
              "tourSeen": 1,
              "samplePetInstalled": null,
              "selectedPetID": 5
            }
            """);

        AssertDefaults(Open());
        Assert.Empty(_warnings);
    }

    /// <summary>Each key is read on its own: one wrong value does not spoil the others.</summary>
    [Fact]
    public void OneWrongKeyLeavesTheOthersAlone()
    {
        File.WriteAllText(FilePath, """
            { "petSize": [], "isHidden": true, "speechBubbles": "NO", "language": "tr",
              "tourSeen": "YES", "samplePetInstalled": true, "selectedPetID": "a" }
            """);

        var store = Open();

        Assert.Equal(PetSize.Medium, store.PetSize);
        Assert.True(store.IsHidden);
        Assert.True(store.SpeechBubbles);
        Assert.Equal(AppLanguage.Turkish, store.Language);
        Assert.False(store.TourSeen);
        Assert.True(store.SamplePetInstalled);
        Assert.Equal("a", store.SelectedPetId);
    }

    [Fact]
    public void StoredValuesAreRead()
    {
        File.WriteAllText(FilePath, """
            // written by hand, with a comment and a trailing comma
            {
              "petSize": "large",
              "isHidden": true,
              "speechBubbles": false,
              "language": "tr",
              "tourSeen": true,
              "samplePetInstalled": true,
              "selectedPetID": "a1b2",
            }
            """);

        var store = Open();

        Assert.Equal(PetSize.Large, store.PetSize);
        Assert.True(store.IsHidden);
        Assert.False(store.SpeechBubbles);
        Assert.Equal(AppLanguage.Turkish, store.Language);
        Assert.True(store.TourSeen);
        Assert.True(store.SamplePetInstalled);
        Assert.Equal("a1b2", store.SelectedPetId);
    }

    [Theory]
    [InlineData("small", PetSize.Small)]
    [InlineData("medium", PetSize.Medium)]
    [InlineData("large", PetSize.Large)]
    public void EveryPetSizeIsRead(string raw, PetSize expected)
    {
        File.WriteAllText(FilePath, $"{{ \"petSize\": \"{raw}\" }}");
        Assert.Equal(expected, Open().PetSize);
    }

    [Theory]
    [InlineData("system", AppLanguage.System)]
    [InlineData("tr", AppLanguage.Turkish)]
    [InlineData("en", AppLanguage.English)]
    public void EveryLanguageIsRead(string raw, AppLanguage expected)
    {
        File.WriteAllText(FilePath, $"{{ \"language\": \"{raw}\" }}");
        Assert.Equal(expected, Open().Language);
    }

    // Writing

    [Fact]
    public void ASetterWritesOnlyItsKeyAndKeepsUnknownKeys()
    {
        File.WriteAllText(FilePath, "{ \"futureKey\": { \"x\": 1 }, \"language\": \"en\" }");
        var store = Open();

        store.PetSize = PetSize.Small;

        var json = OnDisk();
        Assert.Equal(["futureKey", "language", "petSize"], json.Select(pair => pair.Key).Order());
        Assert.Equal("small", json["petSize"]!.GetValue<string>());
        Assert.Equal("en", json["language"]!.GetValue<string>());
        Assert.Equal(1, json["futureKey"]!["x"]!.GetValue<int>());
        Assert.Equal([AppSettings.FileName], Entries());
    }

    [Fact]
    public void EverySetterWritesTheMacKeyAndValue()
    {
        var store = Open();

        store.PetSize = PetSize.Large;
        store.IsHidden = true;
        store.SpeechBubbles = false;
        store.Language = AppLanguage.Turkish;
        store.TourSeen = true;
        store.SamplePetInstalled = true;
        store.SelectedPetId = "pet-7";

        var json = OnDisk();
        Assert.Equal("large", json["petSize"]!.GetValue<string>());
        Assert.True(json["isHidden"]!.GetValue<bool>());
        Assert.False(json["speechBubbles"]!.GetValue<bool>());
        Assert.Equal("tr", json["language"]!.GetValue<string>());
        Assert.True(json["tourSeen"]!.GetValue<bool>());
        Assert.True(json["samplePetInstalled"]!.GetValue<bool>());
        Assert.Equal("pet-7", json["selectedPetID"]!.GetValue<string>());

        var reopened = Open();
        Assert.Equal(PetSize.Large, reopened.PetSize);
        Assert.True(reopened.IsHidden);
        Assert.False(reopened.SpeechBubbles);
        Assert.Equal(AppLanguage.Turkish, reopened.Language);
        Assert.True(reopened.TourSeen);
        Assert.True(reopened.SamplePetInstalled);
        Assert.Equal("pet-7", reopened.SelectedPetId);
        Assert.Empty(_warnings);
    }

    [Fact]
    public void ClearingTheSelectedPetRemovesTheKey()
    {
        var store = Open();
        store.SelectedPetId = "pet-7";
        store.Flush();

        store.SelectedPetId = null;

        Assert.False(OnDisk().ContainsKey("selectedPetID"));
        Assert.Null(Open().SelectedPetId);
    }

    [Fact]
    public void ADamagedFileIsReplacedByTheNextSet()
    {
        File.WriteAllText(FilePath, "{ \"petSize\": ");
        var store = Open();

        store.IsHidden = true;

        Assert.True(OnDisk()["isHidden"]!.GetValue<bool>());
        Assert.True(Open().IsHidden);
    }

    [Fact]
    public void TwoRapidSetsEndWithTheLastValueOnDisk()
    {
        var store = Open();

        store.PetSize = PetSize.Large;
        store.PetSize = PetSize.Small;

        Assert.Equal("small", OnDisk()["petSize"]!.GetValue<string>());
        Assert.Equal(PetSize.Small, Open().PetSize);
    }

    [Fact]
    public void SetsFromTwoThreadsLeaveAWholeFileWithBothKeys()
    {
        var store = Open();

        Parallel.For(0, 40, index =>
        {
            if (index % 2 == 0)
            {
                store.IsHidden = index % 4 == 0;
            }
            else
            {
                store.PetSize = index % 4 == 1 ? PetSize.Small : PetSize.Large;
            }
        });

        var reopened = Open();
        Assert.Equal(store.IsHidden, reopened.IsHidden);
        Assert.Equal(store.PetSize, reopened.PetSize);
        Assert.Equal([AppSettings.FileName], Entries());
    }

    [Fact]
    public void ASameValueSetDoesNotWrite()
    {
        File.WriteAllText(FilePath, "{ \"petSize\": \"large\" }");
        var old = DateTime.UtcNow.AddDays(-1);
        File.SetLastWriteTimeUtc(FilePath, old);
        var store = Open();

        store.PetSize = PetSize.Large;
        store.SpeechBubbles = true;
        store.Language = AppLanguage.System;
        store.Flush();

        Assert.Equal(old, File.GetLastWriteTimeUtc(FilePath));
    }

    // Failed writes (a locked, read-only or blocked file)

    /// <summary>A real refusal on every OS: a folder stands where the file goes.</summary>
    [Fact]
    public void AFailedWriteKeepsTheNewValueForThisRunAndWarnsOnce()
    {
        Directory.CreateDirectory(FilePath);
        var store = Open();
        var changes = 0;
        store.Changed += () => changes++;

        store.PetSize = PetSize.Large;

        Assert.Equal(PetSize.Large, store.PetSize);
        Assert.Equal(1, changes);
        var warning = Assert.Single(Warnings());
        Assert.StartsWith("settings: petSize not saved (", warning, StringComparison.Ordinal);
        Assert.True(Directory.Exists(FilePath));
        Assert.Equal([AppSettings.FileName], Entries());
        // The next launch starts with sane values.
        AssertDefaults(Open());
    }

    [Fact]
    public void EachFailedWriteWarnsOnce()
    {
        Directory.CreateDirectory(FilePath);
        var store = Open();

        store.PetSize = PetSize.Large;
        store.Flush();
        store.IsHidden = true;

        Assert.Equal(2, Warnings().Count);
        Assert.Equal(PetSize.Large, store.PetSize);
        Assert.True(store.IsHidden);
    }

    /// <summary>Another program holds the file (sharing violation) while the user picks an item: the old file is
    /// left whole, no temp file stays, the choice applies for this run.</summary>
    [Fact]
    public void ALockedFileIsLeftWholeAndTheChoiceStillApplies()
    {
        const string old = "{ \"petSize\": \"small\", \"language\": \"tr\" }";
        File.WriteAllText(FilePath, old);
        var store = Open(move: (_, _) => throw new IOException("The process cannot access the file because it is being used by another process."));

        store.PetSize = PetSize.Large;

        Assert.Equal(PetSize.Large, store.PetSize);
        Assert.Equal(AppLanguage.Turkish, store.Language);
        Assert.Single(Warnings());
        Assert.Equal(old, File.ReadAllText(FilePath));
        Assert.Equal([AppSettings.FileName], Entries());
    }

    /// <summary>A value that could not be saved is saved with the next write that succeeds, so it is not lost
    /// when another setting is written later in the run.</summary>
    [Fact]
    public void AnUnsavedValueIsSavedWithTheNextWrite()
    {
        var refuse = true;
        var store = Open(move: (from, to) =>
        {
            if (refuse)
            {
                throw new UnauthorizedAccessException("denied");
            }
            File.Move(from, to, overwrite: true);
        });

        store.PetSize = PetSize.Large;
        store.Flush();
        refuse = false;
        store.IsHidden = true;

        var json = OnDisk();
        Assert.Equal("large", json["petSize"]!.GetValue<string>());
        Assert.True(json["isHidden"]!.GetValue<bool>());
    }

    /// <summary>A bug in the writer is not swallowed: it surfaces at the next <see cref="SettingsStore.Flush"/>.</summary>
    [Fact]
    public void AProgrammingErrorInTheWriterIsNotSwallowed()
    {
        var store = new SettingsStore(FilePath, new LaunchOptions(), Warn, (_, _) => throw new InvalidOperationException("bug"));
        store.IsHidden = true;
        Assert.True(store.IsHidden);
        Assert.Throws<InvalidOperationException>(store.Flush);
        Assert.Empty(_warnings);
    }

    // Changed

    [Fact]
    public void ChangedFiresOncePerRealChangeOnTheCallersThread()
    {
        var store = Open();
        var threads = new List<int>();
        store.Changed += () => threads.Add(Environment.CurrentManagedThreadId);

        store.PetSize = PetSize.Large;
        store.PetSize = PetSize.Large;
        store.IsHidden = true;
        store.IsHidden = true;
        store.SpeechBubbles = false;
        store.SpeechBubbles = false;
        store.Language = AppLanguage.English;
        store.Language = AppLanguage.English;

        Assert.Equal(4, threads.Count);
        Assert.All(threads, id => Assert.Equal(Environment.CurrentManagedThreadId, id));
    }

    [Fact]
    public void ChangedDoesNotFireForASameValueSet()
    {
        var store = Open();
        var changes = 0;
        store.Changed += () => changes++;

        store.PetSize = PetSize.Medium;
        store.IsHidden = false;
        store.SpeechBubbles = true;
        store.Language = AppLanguage.System;

        Assert.Equal(0, changes);
    }

    /// <summary>As on the Mac (Settings.swift:88-105), the tour flag, the sample-pet flag and the import window's
    /// selection change nothing on screen, so they do not raise <see cref="SettingsStore.Changed"/>; the sample flag
    /// is also written off the UI thread at launch.</summary>
    [Fact]
    public void BookkeepingKeysDoNotRaiseChanged()
    {
        var store = Open();
        var changes = 0;
        store.Changed += () => changes++;

        store.TourSeen = true;
        store.SamplePetInstalled = true;
        store.SelectedPetId = "x";

        Assert.Equal(0, changes);
        Assert.True(Open().TourSeen);
    }

    [Fact]
    public void ChangedSeesTheNewValue()
    {
        var store = Open();
        PetSize? seen = null;
        store.Changed += () => seen = store.PetSize;

        store.PetSize = PetSize.Small;

        Assert.Equal(PetSize.Small, seen);
    }

    // Launch-option overrides

    [Fact]
    public void OverridesWinForThisRunAndAreNeverWritten()
    {
        File.WriteAllText(FilePath, "{ \"petSize\": \"small\", \"language\": \"en\", \"speechBubbles\": true }");
        var store = Open(new LaunchOptions(Language: AppLanguage.Turkish, Size: PetSize.Large, SpeechBubbles: false));

        Assert.Equal(PetSize.Large, store.PetSize);
        Assert.Equal(AppLanguage.Turkish, store.Language);
        Assert.False(store.SpeechBubbles);
        Assert.True(store.IsOverridden(SettingsStore.PetSizeKey));

        store.IsHidden = true;

        var json = OnDisk();
        Assert.Equal("small", json["petSize"]!.GetValue<string>());
        Assert.Equal("en", json["language"]!.GetValue<string>());
        Assert.True(json["speechBubbles"]!.GetValue<bool>());
        var next = Open();
        Assert.Equal(PetSize.Small, next.PetSize);
        Assert.Equal(AppLanguage.English, next.Language);
        Assert.True(next.SpeechBubbles);
    }

    [Fact]
    public void OverridesDoNotCreateTheFile()
    {
        _ = Open(new LaunchOptions(Language: AppLanguage.Turkish, Size: PetSize.Large, SpeechBubbles: false));
        FlushAll();
        Assert.False(File.Exists(FilePath));
    }

    /// <summary>The user's menu choice works on an overridden key: it is written and applies, and the launch option
    /// no longer applies to that key.</summary>
    [Fact]
    public void AMenuChoiceOnAnOverriddenKeyIsSavedAndApplies()
    {
        var store = Open(new LaunchOptions(Size: PetSize.Large, SpeechBubbles: false, Language: AppLanguage.English));
        var changes = 0;
        store.Changed += () => changes++;

        store.PetSize = PetSize.Small;
        store.SpeechBubbles = true;
        store.Language = AppLanguage.Turkish;

        Assert.Equal(3, changes);
        Assert.Equal(PetSize.Small, store.PetSize);
        Assert.True(store.SpeechBubbles);
        Assert.Equal(AppLanguage.Turkish, store.Language);
        Assert.False(store.IsOverridden(SettingsStore.PetSizeKey));
        var json = OnDisk();
        Assert.Equal("small", json["petSize"]!.GetValue<string>());
        Assert.True(json["speechBubbles"]!.GetValue<bool>());
        Assert.Equal("tr", json["language"]!.GetValue<string>());
    }

    /// <summary>Choosing the stored value while an override shows another one is a real change for this run.</summary>
    [Fact]
    public void ChoosingTheStoredValueUnderAnOverrideAppliesIt()
    {
        File.WriteAllText(FilePath, "{ \"petSize\": \"small\" }");
        var store = Open(new LaunchOptions(Size: PetSize.Large));
        var changes = 0;
        store.Changed += () => changes++;

        store.PetSize = PetSize.Small;

        Assert.Equal(PetSize.Small, store.PetSize);
        Assert.Equal(1, changes);
        Assert.Equal("small", OnDisk()["petSize"]!.GetValue<string>());
    }

    [Fact]
    public void ChoosingTheOverriddenValueChangesNothing()
    {
        var store = Open(new LaunchOptions(Size: PetSize.Large));
        var changes = 0;
        store.Changed += () => changes++;

        store.PetSize = PetSize.Large;
        store.Flush();

        Assert.Equal(0, changes);
        Assert.False(File.Exists(FilePath));
        Assert.True(store.IsOverridden(SettingsStore.PetSizeKey));
    }

    // Writing off the caller's thread (Task 5: menu clicks on the UI thread)

    /// <summary>A write that hangs (a scanner holding the file) and then fails does not hold up the setter: the
    /// value and <see cref="SettingsStore.Changed"/> are there at once; the warning comes when the write gives up.</summary>
    [Fact]
    public void ASlowFailingWriteDoesNotDelayTheSetter()
    {
        using var release = new ManualResetEventSlim();
        var store = Open(move: (_, _) =>
        {
            release.Wait(TimeSpan.FromSeconds(30));
            throw new System.Security.SecurityException("refused");
        });
        var changes = 0;
        store.Changed += () => changes++;
        var clock = System.Diagnostics.Stopwatch.StartNew();

        store.PetSize = PetSize.Large;
        store.IsHidden = true;

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"setters took {clock.Elapsed}");
        Assert.Equal(PetSize.Large, store.PetSize);
        Assert.True(store.IsHidden);
        Assert.Equal(2, changes);
        release.Set();
        store.Flush();
        Assert.NotEmpty(_warnings);
        Assert.False(File.Exists(FilePath));
    }

    /// <summary>Writes run one at a time in the order of the sets; the file never goes back to an older value and
    /// ends with the last one.</summary>
    [Fact]
    public void WritesRunInOrderAndTheLastValueWins()
    {
        var written = new List<string>();
        var running = 0;
        var overlapped = false;
        var store = Open(move: (from, to) =>
        {
            if (Interlocked.Increment(ref running) > 1)
            {
                overlapped = true;
            }
            Thread.Sleep(5);
            lock (written)
            {
                written.Add(JsonNode.Parse(File.ReadAllText(from))!["petSize"]!.GetValue<string>());
            }
            File.Move(from, to, overwrite: true);
            Interlocked.Decrement(ref running);
        });
        PetSize[] sequence = [PetSize.Small, PetSize.Large, PetSize.Medium, PetSize.Small, PetSize.Large];

        foreach (var size in sequence)
        {
            store.PetSize = size;
        }
        store.Flush();

        Assert.False(overlapped);
        Assert.Equal("large", OnDisk()["petSize"]!.GetValue<string>());
        Assert.Equal("large", written[^1]);
        // Coalesced (a write takes the latest value) but never out of order: what was written is a subsequence of
        // what was set.
        var next = 0;
        foreach (var value in written)
        {
            while (next < sequence.Length && sequence[next].RawValue != value)
            {
                next++;
            }
            Assert.True(next < sequence.Length, $"written out of order: {string.Join(", ", written)}");
            next++;
        }
        Assert.Equal(PetSize.Large, Open().PetSize);
    }

    [Fact]
    public void FlushWritesWhatIsPendingAndReturnsAtOnceWhenNothingIs()
    {
        var store = Open();
        store.Flush();
        Assert.False(File.Exists(FilePath));

        store.Language = AppLanguage.English;
        store.Flush();

        Assert.Equal("en", JsonNode.Parse(File.ReadAllText(FilePath))!["language"]!.GetValue<string>());
    }

    [Fact]
    public void DisposeFlushes()
    {
        var store = new SettingsStore(FilePath, new LaunchOptions(), Warn);
        store.TourSeen = true;

        store.Dispose();

        Assert.True(JsonNode.Parse(File.ReadAllText(FilePath))!["tourSeen"]!.GetValue<bool>());
    }

    /// <summary>A refused write is not retried in a loop, nor by <see cref="SettingsStore.Flush"/> (each try would
    /// warn again); the value goes with the next set's write.</summary>
    [Fact]
    public void ARefusedValueWaitsForTheNextSet()
    {
        var attempts = 0;
        var store = Open(move: (from, to) =>
        {
            if (Interlocked.Increment(ref attempts) == 1)
            {
                throw new System.Security.SecurityException("refused");
            }
            File.Move(from, to, overwrite: true);
        });

        store.IsHidden = true;
        store.Flush();
        store.Flush();
        Assert.Equal(1, attempts);
        Assert.Single(Warnings());

        store.TourSeen = true;
        store.Flush();

        Assert.Equal(2, attempts);
        Assert.True(OnDisk()["isHidden"]!.GetValue<bool>());
        Assert.True(OnDisk()["tourSeen"]!.GetValue<bool>());
    }

    // Language

    [Theory]
    [InlineData(AppLanguage.System, new[] { "tr-TR", "en-US" }, AppLanguage.Turkish)]
    [InlineData(AppLanguage.System, new[] { "en-GB", "tr-TR" }, AppLanguage.English)]
    [InlineData(AppLanguage.System, new[] { "de-DE" }, AppLanguage.English)]
    [InlineData(AppLanguage.System, new string[0], AppLanguage.English)]
    [InlineData(AppLanguage.Turkish, new[] { "en-US" }, AppLanguage.Turkish)]
    [InlineData(AppLanguage.English, new[] { "tr-TR" }, AppLanguage.English)]
    public void EffectiveLanguageFollowsTheChoiceOrTheFirstSystemLanguage(AppLanguage choice, string[] system, AppLanguage expected)
    {
        File.WriteAllText(FilePath, $"{{ \"language\": \"{choice.RawValue}\" }}");
        Assert.Equal(expected, Open().EffectiveLanguage(system));
    }

    [Fact]
    public void EffectiveLanguageUsesTheOverride()
    {
        File.WriteAllText(FilePath, "{ \"language\": \"en\" }");
        Assert.Equal(AppLanguage.Turkish, Open(new LaunchOptions(Language: AppLanguage.Turkish)).EffectiveLanguage(["en-US"]));
    }

    [Fact]
    public void OpenUsesTheSettingsFileInTheDataRoot()
    {
        File.WriteAllText(FilePath, "{ \"isHidden\": true }");
        var store = SettingsStore.Open(_root.Path, new LaunchOptions(), _warnings.Add);
        Assert.Equal(FilePath, store.FilePath);
        Assert.True(store.IsHidden);
    }
}
