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
    private SettingsStore Open(LaunchOptions? overrides = null, Action<string, string>? move = null,
                               Func<string, byte[]>? read = null)
    {
        FlushAll();
        var store = new SettingsStore(FilePath, overrides ?? new LaunchOptions(), Warn, move, read);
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
    [InlineData("{ \"petSize\": \"small\", \"petSize\": \"large\" }")]
    [InlineData("{ \"isHidden\": true, \"future\": { \"a\": 1, \"a\": 2 } }")]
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

    private string BackupPath => FilePath + AppSettings.DamagedSuffix;

    /// <summary>A damaged file is kept once, byte for byte, before a fresh file with this run's values replaces it.</summary>
    [Fact]
    public void ADamagedFileIsKeptOnceThenReplacedWithThisRunsValues()
    {
        const string damaged = "{ \"petSize\": \"large\", \"language\": \"tr\" ";
        File.WriteAllText(FilePath, damaged);
        var store = Open();

        store.IsHidden = true;
        store.SpeechBubbles = false;

        var json = OnDisk();
        Assert.True(json["isHidden"]!.GetValue<bool>());
        Assert.False(json["speechBubbles"]!.GetValue<bool>());
        Assert.Equal(damaged, File.ReadAllText(BackupPath));
        Assert.Equal([AppSettings.FileName, AppSettings.FileName + AppSettings.DamagedSuffix], Entries());
        Assert.Contains(Warnings(), line => line.Contains("kept as settings.json.damaged", StringComparison.Ordinal));
        Assert.True(Open().IsHidden);
    }

    /// <summary>A repeated key (a pasted line) is damage too: kept, then replaced.</summary>
    [Fact]
    public void AFileWithARepeatedKeyIsKeptThenReplaced()
    {
        const string repeated = "{ \"petSize\": \"small\", \"petSize\": \"large\" }";
        File.WriteAllText(FilePath, repeated);
        var store = Open();
        Assert.Equal(PetSize.Medium, store.PetSize);

        store.PetSize = PetSize.Small;

        Assert.Equal("small", OnDisk()["petSize"]!.GetValue<string>());
        Assert.Equal(repeated, File.ReadAllText(BackupPath));
    }

    [Fact]
    public void AnEarlierBackupIsNotOverwritten()
    {
        File.WriteAllText(BackupPath, "first damage");
        File.WriteAllText(FilePath, "second damage");
        var store = Open();

        store.IsHidden = true;

        Assert.True(OnDisk()["isHidden"]!.GetValue<bool>());
        Assert.Equal("first damage", File.ReadAllText(BackupPath));
    }

    /// <summary>The file was damaged while the app ran: the values read at launch are this run's values and are
    /// written into the fresh file, with the change.</summary>
    [Fact]
    public void AFileDamagedWhileRunningIsReplacedWithTheLaunchValuesAndTheChange()
    {
        File.WriteAllText(FilePath, "{ \"language\": \"tr\", \"tourSeen\": true }");
        var store = Open();
        File.WriteAllText(FilePath, "{ oops");

        store.PetSize = PetSize.Large;

        var json = OnDisk();
        Assert.Equal("tr", json["language"]!.GetValue<string>());
        Assert.True(json["tourSeen"]!.GetValue<bool>());
        Assert.Equal("large", json["petSize"]!.GetValue<string>());
        Assert.Equal("{ oops", File.ReadAllText(BackupPath));
    }

    /// <summary>A file the app could not read at launch (locked, denied) is never written over: a set waits until it
    /// can be read and then merges, so the user's other keys and unknown keys survive.</summary>
    [Fact]
    public void AFileUnreadableAtLaunchIsMergedIntoOnceItCanBeRead()
    {
        const string content = "{ \"language\": \"tr\", \"tourSeen\": true, \"future\": [1, 2] }";
        File.WriteAllText(FilePath, content);
        var locked = true;
        var store = Open(read: path => locked ? throw new IOException("sharing violation") : File.ReadAllBytes(path));
        Assert.Equal(AppLanguage.System, store.Language);

        store.PetSize = PetSize.Large;
        store.Flush();

        Assert.Equal(PetSize.Large, store.PetSize);
        Assert.Equal(content, File.ReadAllText(FilePath));
        Assert.Contains(Warnings(), line => line.StartsWith("settings: petSize not saved (settings.json could not be read", StringComparison.Ordinal));

        locked = false;
        store.IsHidden = true;

        var json = OnDisk();
        Assert.Equal("tr", json["language"]!.GetValue<string>());
        Assert.True(json["tourSeen"]!.GetValue<bool>());
        Assert.Equal(2, json["future"]!.AsArray().Count);
        Assert.Equal("large", json["petSize"]!.GetValue<string>());
        Assert.True(json["isHidden"]!.GetValue<bool>());
        Assert.False(File.Exists(BackupPath));
    }

    /// <summary>A hand edit made while the app runs is kept by the next write (the file is read again first).</summary>
    [Fact]
    public void AHandEditWhileRunningIsKeptByTheNextWrite()
    {
        var store = Open();
        store.IsHidden = true;
        store.Flush();
        var json = OnDisk();
        json["language"] = "en";
        json["note"] = "mine";
        File.WriteAllText(FilePath, json.ToJsonString());

        store.PetSize = PetSize.Small;

        var after = OnDisk();
        Assert.Equal("en", after["language"]!.GetValue<string>());
        Assert.Equal("mine", after["note"]!.GetValue<string>());
        Assert.Equal("small", after["petSize"]!.GetValue<string>());
        Assert.True(after["isHidden"]!.GetValue<bool>());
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
        var moveEnded = false;
        var store = Open(move: (_, _) =>
        {
            // Held until the test releases it (60 s only bounds a broken test); the setters return before that.
            release.Wait(TimeSpan.FromSeconds(60));
            Volatile.Write(ref moveEnded, true);
            throw new System.Security.SecurityException("refused");
        });
        var changes = 0;
        store.Changed += () => changes++;

        store.PetSize = PetSize.Large;
        store.IsHidden = true;

        // No clock: a setter that waited for the write could only return after the held move ended.
        Assert.False(Volatile.Read(ref moveEnded), "a setter waited for the write");
        Assert.Equal(PetSize.Large, store.PetSize);
        Assert.True(store.IsHidden);
        Assert.Equal(2, changes);
        release.Set();
        store.Flush();
        Assert.NotEmpty(_warnings);
        Assert.False(File.Exists(FilePath));
    }

    private static async Task<bool> Completes(Task task, TimeSpan within) =>
        await Task.WhenAny(task, Task.Delay(within, TestContext.Current.CancellationToken)) == task;

    /// <summary>No getter waits on disk work: while a write hangs, another thread reads every setting at once.</summary>
    [Fact]
    public async Task GettersDoNotWaitForAWriteInProgress()
    {
        using var gate = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        var moveEnded = false;
        var store = Open(move: (from, to) =>
        {
            started.Set();
            // Held until the test releases it; 60 s only bounds a broken test.
            gate.Wait(TimeSpan.FromSeconds(60));
            Volatile.Write(ref moveEnded, true);
            File.Move(from, to, overwrite: true);
        });
        store.PetSize = PetSize.Large;
        Assert.True(started.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));

        var read = Task.Run(() => (store.PetSize, store.IsHidden, store.SpeechBubbles, store.Language, store.TourSeen,
            store.SamplePetInstalled, store.SelectedPetId, store.IsOverridden(SettingsStore.PetSizeKey)));

        // 30 s is a failure bound only; what proves it is that the reads ended while the move was still held.
        Assert.True(await Completes(read, TimeSpan.FromSeconds(30)), "a getter waited for the disk");
        Assert.False(Volatile.Read(ref moveEnded), "a getter waited for the disk");
        Assert.Equal(PetSize.Large, (await read).PetSize);
        gate.Set();
    }

    /// <summary><see cref="SettingsStore.Changed"/> runs outside every lock: a handler that waits on another thread
    /// reading the store (a synchronous hop to the UI thread) does not deadlock, even while a write hangs.</summary>
    [Fact]
    public void AHandlerThatWaitsOnAnotherThreadReadingTheStoreDoesNotDeadlock()
    {
        using var gate = new ManualResetEventSlim();
        var store = Open(move: (from, to) =>
        {
            gate.Wait(TimeSpan.FromSeconds(60));
            File.Move(from, to, overwrite: true);
        });
        store.TourSeen = true;
        var completed = new List<bool>();
        store.Changed += () =>
        {
            var other = Task.Run(() => store.PetSize);
            // A deadlock never ends; the generous wait only covers a thread pool slow to start the reader under load.
            completed.Add(other.Wait(TimeSpan.FromSeconds(30)) && other.Result == PetSize.Small);
        };

        store.PetSize = PetSize.Small;

        Assert.Equal([true], completed);
        gate.Set();
    }

    /// <summary>At launch the sample flag is set on a background thread while the UI thread reads settings.</summary>
    [Fact]
    public async Task ABackgroundSetAndUiReadsOverlapSafely()
    {
        var store = Open();
        using var stop = new CancellationTokenSource();
        using var reading = new ManualResetEventSlim();
        var reader = Task.Run(() =>
        {
            var reads = 0;
            do
            {
                _ = store.SpeechBubbles;
                _ = store.PetSize;
                reads++;
                reading.Set();
            }
            while (!stop.IsCancellationRequested);
            return reads;
        });
        // The reader is running before the sets start, even on a busy thread pool.
        Assert.True(reading.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));

        Parallel.For(0, 20, index => store.SamplePetInstalled = index % 2 == 0);
        store.SamplePetInstalled = true;
        stop.Cancel();

        Assert.True(await Completes(reader, TimeSpan.FromSeconds(30)));
        Assert.True(await reader > 0);
        Assert.True(Open().SamplePetInstalled);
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

    /// <summary>A refused write is not retried in a loop by the writer; <see cref="SettingsStore.Flush"/> tries it
    /// once more (review p4-1 M-9), and that retry does not warn again.</summary>
    [Fact]
    public void ARefusedValueIsTriedOnceMoreByFlush()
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

        Assert.Equal(2, attempts);
        Assert.Single(Warnings());
        Assert.True(OnDisk()["isHidden"]!.GetValue<bool>());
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

    // The store hands the language to L10n itself (review p4-3 I1)

    /// <summary>A store whose language goes to <paramref name="applied"/> (L10n.SetLanguage in the app).</summary>
    private SettingsStore OpenApplying(List<AppLanguage> applied, LaunchOptions? overrides = null)
    {
        FlushAll();
        var store = new SettingsStore(FilePath, overrides ?? new LaunchOptions(), Warn, applyLanguage: applied.Add);
        _stores.Add(store);
        return store;
    }

    [Theory]
    [InlineData(null, AppLanguage.System)]
    [InlineData("{ \"language\": \"tr\" }", AppLanguage.Turkish)]
    [InlineData("{ \"language\": \"en\" }", AppLanguage.English)]
    [InlineData("{ \"language\": 7 }", AppLanguage.System)]
    public void TheLanguageIsAppliedOnceAtOpenWithNothingSubscribed(string? file, AppLanguage expected)
    {
        if (file is not null)
        {
            File.WriteAllText(FilePath, file);
        }
        var applied = new List<AppLanguage>();

        _ = OpenApplying(applied);

        Assert.Equal([expected], applied);
    }

    [Fact]
    public void TheLaunchOptionWinsAtOpen()
    {
        File.WriteAllText(FilePath, "{ \"language\": \"tr\" }");
        var applied = new List<AppLanguage>();

        _ = OpenApplying(applied, new LaunchOptions(Language: AppLanguage.English));

        Assert.Equal([AppLanguage.English], applied);
    }

    /// <summary>The tray refresh subscribes before the coordinator follows the store: inside its handler it already
    /// reads the new language, whatever the order of the subscribers.</summary>
    [Fact]
    public void ASubscriberAttachedFirstReadsTheNewLanguageInsideItsHandler()
    {
        var applied = new List<AppLanguage>();
        var store = OpenApplying(applied);
        var seenFirst = new List<AppLanguage>();
        var seenSecond = new List<AppLanguage>();
        store.Changed += () => seenFirst.Add(applied[^1]);
        store.Changed += () => seenSecond.Add(applied[^1]);

        store.Language = AppLanguage.Turkish;
        store.Language = AppLanguage.English;

        Assert.Equal([AppLanguage.Turkish, AppLanguage.English], seenFirst);
        Assert.Equal([AppLanguage.Turkish, AppLanguage.English], seenSecond);
    }

    /// <summary>Nothing follows the store yet (the library is still loading, or Follow failed): the choice still
    /// reaches L10n, once per real change.</summary>
    [Fact]
    public void ASetBeforeAnythingFollowsReachesL10nOncePerChange()
    {
        var applied = new List<AppLanguage>();
        var store = OpenApplying(applied);

        store.Language = AppLanguage.Turkish;
        store.Language = AppLanguage.Turkish;
        store.PetSize = PetSize.Large;
        store.Language = AppLanguage.System;

        Assert.Equal([AppLanguage.System, AppLanguage.Turkish, AppLanguage.System], applied);
    }

    /// <summary>A set over the launch option replaces it for this run (as for every setting), and L10n hears it.</summary>
    [Fact]
    public void ASetOverTheLaunchOptionIsApplied()
    {
        var applied = new List<AppLanguage>();
        var store = OpenApplying(applied, new LaunchOptions(Language: AppLanguage.Turkish));

        store.Language = AppLanguage.English;

        Assert.Equal([AppLanguage.Turkish, AppLanguage.English], applied);
    }

    /// <summary>A failing hand-over is logged and never stops the set or the notification.</summary>
    [Fact]
    public void AFailingHandOverIsLoggedAndTheSetStillNotifies()
    {
        var calls = 0;
        var store = new SettingsStore(FilePath, new LaunchOptions(), Warn,
            applyLanguage: _ => { calls++; throw new InvalidOperationException("boom"); });
        _stores.Add(store);
        var changes = 0;
        store.Changed += () => changes++;

        store.Language = AppLanguage.Turkish;

        Assert.Equal(2, calls);
        Assert.Equal(1, changes);
        Assert.Equal(AppLanguage.Turkish, store.Language);
        Assert.Equal(2, Warnings().Count(line => line.Contains("language could not be applied", StringComparison.Ordinal)));
    }

    /// <summary>Part 6 task 1: the warning names the error's kind, never its message.</summary>
    [Fact]
    public void AFailingHandOverLogsTheKindNotTheMessage()
    {
        var store = new SettingsStore(FilePath, new LaunchOptions(), Warn,
            applyLanguage: _ => throw LeakyErrors.Bug());
        _stores.Add(store);

        store.Language = AppLanguage.Turkish;

        var lines = Warnings().Where(line => line.Contains("language could not be applied", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(lines);
        Assert.All(lines, line => LeakyErrors.AssertKindOnly(line, nameof(InvalidOperationException)));
    }

    // The app's stop path (review p4-2 I-3, M-6)

    /// <summary>A menu choice made just before Quit is on disk when the stop path returns, even when the write is
    /// slow: the process may end right after (the writer is a background thread).</summary>
    [Fact]
    public async Task ASetFollowedAtOnceByTheStopPathReachesTheDisk()
    {
        using var inMove = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var store = Open(move: (from, to) =>
        {
            inMove.Set();
            // Held by the test (60 s only bounds a broken test): the write is still in progress at the stop path.
            release.Wait(TimeSpan.FromSeconds(60));
            File.Move(from, to, overwrite: true);
        });

        store.PetSize = PetSize.Large;
        Assert.True(inMove.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        // The write is in progress; it is let go from another thread while the stop path runs here. Whichever comes
        // first, the stop path returns only after the write ended (no timing in the pass condition).
        var releaser = Task.Run(release.Set, TestContext.Current.CancellationToken);
        store.FlushAtExit();
        await releaser;

        var written = JsonNode.Parse(File.ReadAllText(FilePath))!.AsObject();
        Assert.Equal("large", written["petSize"]!.GetValue<string>());
    }

    /// <summary>A value refused once (a scanner held the file) gets one more try at exit.</summary>
    [Fact]
    public void AValueRefusedDuringTheRunIsTriedAgainAtExit()
    {
        var refuse = true;
        var store = Open(move: (from, to) =>
        {
            if (Volatile.Read(ref refuse))
            {
                throw new IOException("The process cannot access the file because it is being used by another process.");
            }
            File.Move(from, to, overwrite: true);
        });
        store.SpeechBubbles = false;
        store.Flush();
        Assert.False(File.Exists(FilePath));

        Volatile.Write(ref refuse, false);
        store.FlushAtExit();

        var written = JsonNode.Parse(File.ReadAllText(FilePath))!.AsObject();
        Assert.False(written["speechBubbles"]!.GetValue<bool>());
    }

    /// <summary>A programming error on the writer thread is logged at exit, not thrown, and the value still pending
    /// is written.</summary>
    [Fact]
    public void TheStopPathNeverThrowsAndStillWrites()
    {
        var calls = 0;
        var store = Open(move: (from, to) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                throw new InvalidOperationException("writer bug");
            }
            File.Move(from, to, overwrite: true);
        });
        store.IsHidden = true;

        // The first write fails on the writer thread; the stop path waits for the writer, finds its fault, logs it
        // and writes again. No wait in the test: Flush itself waits for the writer.
        store.FlushAtExit();

        Assert.Equal(2, Volatile.Read(ref calls));

        var written = JsonNode.Parse(File.ReadAllText(FilePath))!.AsObject();
        Assert.True(written["isHidden"]!.GetValue<bool>());
        Assert.Contains(Warnings(), line => line.Contains("the writer failed (InvalidOperationException 0x", StringComparison.Ordinal));
    }

    [Fact]
    public void TheStopPathWithNothingSetWritesNothing()
    {
        var store = Open();

        store.FlushAtExit();

        Assert.False(File.Exists(FilePath));
    }

    // Review p4-1 M-9, M-11

    /// <summary>A value refused once (the file was locked at that moment) is tried once more by Flush.</summary>
    [Fact]
    public void FlushTriesARefusedValueOnceMore()
    {
        var moves = 0;
        var store = Open(move: (from, to) =>
        {
            if (Interlocked.Increment(ref moves) == 1)
            {
                throw new IOException("The process cannot access the file because it is being used by another process.");
            }
            File.Move(from, to, overwrite: true);
        });

        store.PetSize = PetSize.Large;
        store.Flush();

        Assert.Equal("large", JsonNode.Parse(File.ReadAllText(FilePath))!["petSize"]!.GetValue<string>());
        Assert.Equal(2, Volatile.Read(ref moves));
    }

    /// <summary>The retry is bounded: a file that stays locked costs one more try per Flush, not a loop.</summary>
    [Fact]
    public void FlushRetriesOnlyOnce()
    {
        var moves = 0;
        var store = Open(move: (_, _) =>
        {
            Interlocked.Increment(ref moves);
            throw new IOException("locked");
        });

        store.PetSize = PetSize.Large;
        store.Flush();
        var afterOneFlush = Volatile.Read(ref moves);
        store.Flush();

        // The writer's write plus one retry (each with the file layer's own replace retries); a later Flush retries
        // once more, never in a loop, and the retries do not warn again.
        Assert.Equal(0, afterOneFlush % 2);
        Assert.Equal(afterOneFlush * 3 / 2, Volatile.Read(ref moves));
        Assert.Equal(PetSize.Large, store.PetSize);
        Assert.Single(Warnings());
    }

    /// <summary>The read before a write is tried again a few milliseconds later (a scanner holds the file briefly).</summary>
    [Fact]
    public void TheReadBeforeAWriteIsRetried()
    {
        File.WriteAllText(FilePath, "{ \"isHidden\": true }");
        var reads = 0;
        var store = Open(read: path =>
        {
            // Read 1 is at launch; read 2 is the first try before the write.
            if (Interlocked.Increment(ref reads) == 2)
            {
                throw new IOException("The process cannot access the file because it is being used by another process.");
            }
            return File.ReadAllBytes(path);
        });

        store.PetSize = PetSize.Small;
        store.Flush();

        var written = JsonNode.Parse(File.ReadAllText(FilePath))!.AsObject();
        Assert.Equal("small", written["petSize"]!.GetValue<string>());
        Assert.True(written["isHidden"]!.GetValue<bool>());
        Assert.Empty(Warnings());
    }

    [Fact]
    public void AReadThatKeepsFailingIsNotWrittenOver()
    {
        File.WriteAllText(FilePath, "{ \"isHidden\": true }");
        var reads = 0;
        var store = Open(read: path =>
            Interlocked.Increment(ref reads) == 1 ? File.ReadAllBytes(path) : throw new IOException("locked"));

        store.PetSize = PetSize.Small;
        store.Flush();

        Assert.Equal("{ \"isHidden\": true }", File.ReadAllText(FilePath));
        Assert.Equal(1 + (2 * AppSettings.ReadAttempts), Volatile.Read(ref reads));
    }

    /// <summary>Review p4-1 M-11: when the backup copy of a damaged file fails, nothing throws and the damaged file is
    /// left exactly as it was (it is not replaced); the value stays in force for this run.</summary>
    [Fact]
    public void ADamagedFileWhoseBackupFailsIsLeftAsItIs()
    {
        const string damaged = "{ \"petSize\": \"large\", oops";
        File.WriteAllText(FilePath, damaged);
        // A folder where the backup would go: the copy fails.
        Directory.CreateDirectory(BackupPath);
        var store = Open();

        store.SpeechBubbles = false;
        store.Flush();

        Assert.Equal(damaged, File.ReadAllText(FilePath));
        Assert.False(store.SpeechBubbles);
        Assert.Contains(Warnings(), line => line.Contains("could not be kept", StringComparison.Ordinal)
                                            && line.Contains("left as it is", StringComparison.Ordinal));
        Assert.True(Directory.Exists(BackupPath));
    }
}
