using System.Text;
using System.Text.Json;

namespace Miploo.Core.Tests;

/// <summary>Port-only tests of what the Swift code got from Apple for free: reading manifests the Mac app wrote,
/// the JSON this port writes, the folder-swap recovery rule and failed writes (injected, so they behave the same
/// on Windows and macOS).</summary>
public sealed class PetStoreDiskTests : IDisposable
{
    private readonly TempDirectory _root = new("PetStoreDiskTests");
    private readonly PetStore _store;

    public PetStoreDiskTests()
    {
        _store = new PetStore(_root.Path);
    }

    public void Dispose() => _root.Dispose();

    private string RootPath => _root.Path;

    private string ManifestPath => Path.Combine(RootPath, "pet.json");

    private static RgbaImage Frame(byte marker)
    {
        var img = new RgbaImage(4, 4, fill: (0, 0, 0, 0));
        img.SetPixel(0, 0, (marker, 10, 20, 255));
        return img;
    }

    private static List<RgbaImage> Frames(int count, byte first = 100) =>
        Enumerable.Range(0, count).Select(i => Frame((byte)(first + i))).ToList();

    private void WriteManifestText(string text)
    {
        Directory.CreateDirectory(RootPath);
        File.WriteAllBytes(ManifestPath, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text));
    }

    private List<string> RootEntries() =>
        Directory.EnumerateFileSystemEntries(RootPath).Select(path => Path.GetFileName(path)!)
            .Order(StringComparer.Ordinal).ToList();

    private string Hidden(string name) => Path.Combine(RootPath, name);

    private static void MakeOld(string path) =>
        Directory.SetLastWriteTimeUtc(path, DateTime.UtcNow - TimeSpan.FromHours(1));

    // Reading what the Mac app wrote

    [Fact]
    public void LoadsTheManifestShownInTheInventory()
    {
        // Verbatim from the porting inventory, section 3 (`pet.json`).
        WriteManifestText("""
            {
              "actions" : {
                "walk" : { "excludedFrames" : [ 2 ], "fps" : 9, "frameCount" : 8, "frameCountHint" : 6, "scale" : 1 },
                "sit"  : { "excludedFrames" : [ ], "fps" : 5, "frameCount" : 6, "scale" : 1.08 }
              },
              "version" : 1
            }
            """);

        var manifest = _store.LoadManifest();

        Assert.Equal(1, manifest.Version);
        Assert.Equal(new ActionManifest(8, [2], 1, 9, 6), manifest.Actions["walk"]);
        Assert.Equal(new ActionManifest(6, [], 1.08, 5, null), manifest.Actions["sit"]);
    }

    [Fact]
    public void LoadsAManifestExactlyAsSwiftPrettyPrintsIt()
    {
        // JSONEncoder [.prettyPrinted, .sortedKeys]: one key per line, " : ", empty arrays as "[" blank line "]",
        // whole doubles without a fraction, literal UTF-8.
        WriteManifestText(
            "{\n  \"actions\" : {\n    \"sit\" : {\n      \"excludedFrames\" : [\n\n      ],\n      \"fps\" : 5,\n"
            + "      \"frameCount\" : 6,\n      \"scale\" : 1.08\n    },\n    \"walk\" : {\n      \"excludedFrames\" : [\n"
            + "        2\n      ],\n      \"fps\" : 9,\n      \"frameCount\" : 8,\n      \"frameCountHint\" : 6,\n"
            + "      \"scale\" : 1\n    }\n  },\n  \"version\" : 1\n}");

        var manifest = _store.LoadManifest();

        Assert.Equal(new ActionManifest(8, [2], 1, 9, 6), manifest.Actions["walk"]);
        Assert.Equal(new ActionManifest(6, [], 1.08, 5, null), manifest.Actions["sit"]);
        Assert.Empty(_store.LoadFrames(PetAction.Run));
    }

    [Fact]
    public void ReadsFractionalWholeNumbersNullHintsAndABom()
    {
        WriteManifestText("﻿{ \"version\": 1.0, \"actions\": { \"run\": { \"excludedFrames\": [1.0], \"fps\": 12.0,"
                          + " \"frameCount\": 6.0, \"frameCountHint\": null, \"scale\": 0.5 } } }");

        Assert.Equal(new ActionManifest(6, [1], 0.5, 12, null), _store.LoadManifest().Actions["run"]);
    }

    [Fact]
    public void UnknownKeysAreIgnoredAndUnknownActionsKeptAsSwiftDoes()
    {
        // Swift decodes `actions` as [String: ActionManifest]: an unknown action key stays in the dictionary and
        // is written back; callers skip it (PetAction(rawValue:) fails). Unknown properties are dropped.
        WriteManifestText("""
            {
              "actions" : {
                "çiçek" : { "excludedFrames" : [ ], "fps" : 4, "frameCount" : 3, "scale" : 1, "colour" : "pink" },
                "walk" : { "excludedFrames" : [ ], "fps" : 9, "frameCount" : 8, "scale" : 1 }
              },
              "createdBy" : "a newer Miploo",
              "version" : 1
            }
            """);

        Assert.Equal(new ActionManifest(3, [], 1, 4, null), _store.LoadManifest().Actions["çiçek"]);

        _store.SaveAction(PetAction.Sit, Frame(1), Frames(2), excluded: [], scale: 1, frameCountHint: null);

        var text = File.ReadAllText(ManifestPath, Encoding.UTF8);
        Assert.Contains("\"çiçek\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("createdBy", text, StringComparison.Ordinal);
        Assert.DoesNotContain("colour", text, StringComparison.Ordinal);
        Assert.Equal(["sit", "walk", "çiçek"], _store.LoadManifest().Actions.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{ \"actions\": {} }")]
    [InlineData("{ \"version\": 1 }")]
    [InlineData("{ \"version\": 1, \"actions\": { \"walk\": { \"fps\": 9, \"frameCount\": 8, \"scale\": 1 } } }")]
    [InlineData("{ \"version\": 1, \"actions\": { \"walk\": { \"excludedFrames\": [], \"fps\": \"9\", \"frameCount\": 8, \"scale\": 1 } } }")]
    [InlineData("{ \"version\": 1, \"actions\": { \"walk\": { \"excludedFrames\": [], \"fps\": 9, \"frameCount\": 8.5, \"scale\": 1 } } }")]
    [InlineData("{ \"version\": 1, \"actions\": [] }")]
    public void MalformedManifestsAreCorrupt(string text)
    {
        WriteManifestText(text);
        var error = Assert.Throws<PetStoreException>(() => _store.LoadManifest());
        Assert.Equal(PetStoreError.CorruptManifest, error.Error);
    }

    // Writing

    [Fact]
    public void WritesIndentedSortedUtf8WithoutABom()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(4), excluded: [2, 0], scale: 1, frameCountHint: 6);
        _store.SaveAction(PetAction.Sit, Frame(1), Frames(3), excluded: [], scale: 1.08, frameCountHint: null);

        var bytes = File.ReadAllBytes(ManifestPath);
        Assert.Equal((byte)'{', bytes[0]);
        var text = Encoding.UTF8.GetString(bytes);
        Assert.Contains('\n', text);

        using var document = JsonDocument.Parse(bytes);
        Assert.Equal(["actions", "version"], document.RootElement.EnumerateObject().Select(p => p.Name));
        var actions = document.RootElement.GetProperty("actions");
        Assert.Equal(["sit", "walk"], actions.EnumerateObject().Select(p => p.Name));
        Assert.Equal(["excludedFrames", "fps", "frameCount", "frameCountHint", "scale"],
                     actions.GetProperty("walk").EnumerateObject().Select(p => p.Name));
        Assert.Equal(["excludedFrames", "fps", "frameCount", "scale"],
                     actions.GetProperty("sit").EnumerateObject().Select(p => p.Name));
        // Whole doubles are written as Swift writes them (no fraction), so the Mac app reads them back the same.
        Assert.Equal("1", actions.GetProperty("walk").GetProperty("scale").GetRawText());
        Assert.Equal("9", actions.GetProperty("walk").GetProperty("fps").GetRawText());
        Assert.Equal("1.08", actions.GetProperty("sit").GetProperty("scale").GetRawText());
        Assert.Equal("[\n        0,\n        2\n      ]".ReplaceLineEndings(),
                     actions.GetProperty("walk").GetProperty("excludedFrames").GetRawText().ReplaceLineEndings());
    }

    [Fact]
    public void ManifestWritesLeaveNoTemporaryFiles()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(3), excluded: [], scale: 1, frameCountHint: null);
        _store.SetScale(0.5, PetAction.Walk);
        _store.SetExcludedFrames([1], PetAction.Walk);
        Assert.Equal(["pet.json", "walk"], RootEntries());
    }

    [Fact]
    public void RemovingAnActionLeavesNoHiddenFolders()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(3), excluded: [], scale: 1, frameCountHint: null);
        _store.SaveAction(PetAction.Sit, Frame(1), Frames(3), excluded: [], scale: 1, frameCountHint: null);
        _store.RemoveAction(PetAction.Sit);
        Assert.Equal(["pet.json", "walk"], RootEntries());
    }

    // Recovery of an interrupted folder swap

    [Fact]
    public void LeftoverStagingAndOldFoldersAreRemovedOnLoad()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(3), excluded: [], scale: 1, frameCountHint: null);
        var staging = Hidden($".walk-{Guid.NewGuid():D}");
        var swiftStaging = Hidden($".sit-{Guid.NewGuid().ToString("D").ToUpperInvariant()}");
        var old = Hidden($".walk-old-{Guid.NewGuid():D}");
        var tempManifest = Hidden($".pet.json-{Guid.NewGuid():D}.tmp");
        foreach (var folder in new[] { staging, swiftStaging, old })
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "frame-00.png"), [1, 2, 3]);
            MakeOld(folder);
        }
        File.WriteAllText(tempManifest, "{");
        File.SetLastWriteTimeUtc(tempManifest, DateTime.UtcNow - TimeSpan.FromHours(1));

        _ = _store.LoadManifest();

        Assert.Equal(["pet.json", "walk"], RootEntries());
        Assert.Equal(Frames(3), _store.LoadAllFrames(PetAction.Walk));
    }

    [Fact]
    public void OldFolderIsMovedBackWhenACrashLeftTheActionMissing()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(3), excluded: [1], scale: 1, frameCountHint: null);
        // Crash between the two moves: the walk was moved aside, the new staging never moved in.
        var old = Hidden($".walk-old-{Guid.NewGuid():D}");
        Directory.Move(Path.Combine(RootPath, "walk"), old);
        MakeOld(old);
        var staging = Hidden($".walk-{Guid.NewGuid():D}");
        Directory.CreateDirectory(staging);
        Frame(7).WritePng(Path.Combine(staging, "frame-00.png"));
        MakeOld(staging);

        Assert.Equal([Frame(100), Frame(102)], _store.LoadFrames(PetAction.Walk));
        Assert.Equal(["pet.json", "walk"], RootEntries());
    }

    [Fact]
    public void ASaveAlsoRecoversBeforeItWrites()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(3), excluded: [], scale: 1, frameCountHint: null);
        var old = Hidden($".walk-old-{Guid.NewGuid():D}");
        Directory.Move(Path.Combine(RootPath, "walk"), old);
        MakeOld(old);

        _store.SaveAction(PetAction.Sit, Frame(1), Frames(2), excluded: [], scale: 1, frameCountHint: null);

        Assert.Equal(["pet.json", "sit", "walk"], RootEntries());
        Assert.Equal(Frames(3), _store.LoadAllFrames(PetAction.Walk));
    }

    [Fact]
    public void TwoOldFoldersForAMissingActionAreLeftAlone()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(3), excluded: [], scale: 1, frameCountHint: null);
        var first = Hidden($".walk-old-{Guid.NewGuid():D}");
        var second = Hidden($".walk-old-{Guid.NewGuid():D}");
        Directory.Move(Path.Combine(RootPath, "walk"), first);
        Directory.CreateDirectory(second);
        MakeOld(first);
        MakeOld(second);

        Assert.Throws<PetStoreException>(() => _store.LoadFrames(PetAction.Walk));

        Assert.True(Directory.Exists(first));
        Assert.True(Directory.Exists(second));
        Assert.False(Directory.Exists(Path.Combine(RootPath, "walk")));
    }

    [Fact]
    public void LeftoversNewerThanTheOperationAreLeftAlone()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(3), excluded: [], scale: 1, frameCountHint: null);
        // Another process's save in progress: touched after this load began.
        var staging = Hidden($".sit-{Guid.NewGuid():D}");
        Directory.CreateDirectory(staging);
        Directory.SetLastWriteTimeUtc(staging, DateTime.UtcNow + TimeSpan.FromHours(1));

        _ = _store.LoadManifest();

        Assert.True(Directory.Exists(staging));
    }

    [Fact]
    public void FoldersThatAreNotOursAreLeftAlone()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(3), excluded: [], scale: 1, frameCountHint: null);
        var names = new[] { ".git", ".dance-" + Guid.NewGuid().ToString("D"), ".walk-backup", "notes" };
        foreach (var name in names)
        {
            Directory.CreateDirectory(Hidden(name));
            MakeOld(Hidden(name));
        }

        _ = _store.LoadManifest();

        Assert.All(names, name => Assert.True(Directory.Exists(Hidden(name)), name));
    }

    // Failed writes (injected)

    [Fact]
    public void AFailedMoveInKeepsThePreviousVersion()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(3), excluded: [1], scale: 1, frameCountHint: null);
        var manifestBefore = File.ReadAllBytes(ManifestPath);
        var failing = new PetStore(RootPath, changeSignal: null, faults: new FailAt(PetStoreStep.MoveIn));

        Assert.Throws<IOException>(() =>
            failing.SaveAction(PetAction.Walk, Frame(9), Frames(4, first: 50), excluded: [], scale: 1,
                               frameCountHint: null));

        Assert.Equal(Frames(3), _store.LoadAllFrames(PetAction.Walk));
        Assert.Equal(manifestBefore, File.ReadAllBytes(ManifestPath));
        Assert.Equal(["pet.json", "walk"], RootEntries());
    }

    [Fact]
    public void AFailedMoveAsideKeepsThePreviousVersion()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(3), excluded: [], scale: 1, frameCountHint: null);
        var failing = new PetStore(RootPath, changeSignal: null, faults: new FailAt(PetStoreStep.MoveAside));

        Assert.Throws<IOException>(() =>
            failing.SaveAction(PetAction.Walk, Frame(9), Frames(4, first: 50), excluded: [], scale: 1,
                               frameCountHint: null));

        Assert.Equal(Frames(3), _store.LoadAllFrames(PetAction.Walk));
        Assert.Equal(["pet.json", "walk"], RootEntries());
    }

    [Fact]
    public void AFailedFileWriteLeavesNoStagingFolder()
    {
        var failing = new PetStore(RootPath, changeSignal: null, faults: new FailAt(PetStoreStep.WriteFiles));

        Assert.Throws<IOException>(() =>
            failing.SaveAction(PetAction.Walk, Frame(1), Frames(3), excluded: [], scale: 1, frameCountHint: null));

        Assert.Empty(RootEntries());
        Assert.Empty(_store.LoadManifest().Actions);
    }

    [Fact]
    public void AFailedManifestReplaceLeavesTheOldManifestAndNoTemporaryFile()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(3), excluded: [], scale: 1, frameCountHint: null);
        var manifestBefore = File.ReadAllBytes(ManifestPath);
        var failing = new PetStore(RootPath, changeSignal: null, faults: new FailAt(PetStoreStep.ReplaceManifest));

        Assert.Throws<IOException>(() => failing.SetScale(0.5, PetAction.Walk));
        Assert.Throws<IOException>(() =>
            failing.SaveAction(PetAction.Sit, Frame(1), Frames(2), excluded: [], scale: 1, frameCountHint: null));

        Assert.Equal(manifestBefore, File.ReadAllBytes(ManifestPath));
        // As in Swift, the sit folder is already in place; only the manifest kept its old content.
        Assert.Equal(["pet.json", "sit", "walk"], RootEntries());
    }

    [Fact]
    public void AFailedRemoveDeletesNothing()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(3), excluded: [], scale: 1, frameCountHint: null);
        var failing = new PetStore(RootPath, changeSignal: null, faults: new FailAt(PetStoreStep.MoveAside));

        Assert.Throws<IOException>(() => failing.RemoveAction(PetAction.Walk));

        Assert.Equal(Frames(3), _store.LoadAllFrames(PetAction.Walk));
        Assert.True(_store.LoadManifest().Actions.ContainsKey("walk"));
    }

    private sealed class FailAt(PetStoreStep failing) : IPetStoreFaults
    {
        public void Before(PetStoreStep step)
        {
            if (step == failing)
            {
                throw new IOException($"injected failure before {step}");
            }
        }
    }
}
