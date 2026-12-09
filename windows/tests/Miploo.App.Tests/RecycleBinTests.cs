using Miploo.App.Platform;
using Miploo.App.Platform.Windows;
using Miploo.Core;

namespace Miploo.App.Tests;

/// <summary>Part 5 Task 2: where a deleted pet's folder goes (Swift <c>PetLibrary.remove</c> →
/// <c>FileManager.trashItem</c>; inventory 4.15). On Windows the Recycle Bin (<c>SHFileOperationW</c>, whose arguments
/// are built by a pure function tested here without the system); elsewhere <c>&lt;data root&gt;/.trash/</c>. Neither
/// ever deletes. The real Recycle Bin is never touched.</summary>
public sealed class RecycleBinTests : IDisposable
{
    private readonly TempDirectory _root = new("miploo-recycle-bin");

    public RecycleBinTests()
    {
        Directory.CreateDirectory(_root.Path);
    }

    public void Dispose() => _root.Dispose();

    // MARK: - Fallback: <data root>/.trash/<name>-<n>

    [Fact]
    public void TheFallbackMovesTheFolderIntoTrashWithANumber()
    {
        var folder = PetFolder("abc", "frame.png");
        new TrashFolderRecycleBin(_root.Path).MoveToRecycleBin(folder);

        Assert.False(Directory.Exists(folder));
        var moved = Path.Combine(_root.Path, TrashFolderRecycleBin.FolderName, "abc-1");
        Assert.Equal("frame.png", File.ReadAllText(Path.Combine(moved, "frame.png")));
        Assert.Equal(".trash", TrashFolderRecycleBin.FolderName);
    }

    [Fact]
    public void TheSameNameAgainTakesTheNextNumberAndKeepsTheFirst()
    {
        var bin = new TrashFolderRecycleBin(_root.Path);
        bin.MoveToRecycleBin(PetFolder("abc", "one"));
        bin.MoveToRecycleBin(PetFolder("abc", "two"));
        bin.MoveToRecycleBin(PetFolder("abc", "three"));

        var trash = Path.Combine(_root.Path, ".trash");
        Assert.Equal("one", File.ReadAllText(Path.Combine(trash, "abc-1", "one")));
        Assert.Equal("two", File.ReadAllText(Path.Combine(trash, "abc-2", "two")));
        Assert.Equal("three", File.ReadAllText(Path.Combine(trash, "abc-3", "three")));
    }

    [Fact]
    public void ANumberTakenByAFileIsSkipped()
    {
        var trash = Directory.CreateDirectory(Path.Combine(_root.Path, ".trash")).FullName;
        File.WriteAllText(Path.Combine(trash, "abc-1"), "a file");
        new TrashFolderRecycleBin(_root.Path).MoveToRecycleBin(PetFolder("abc", "frame"));

        Assert.True(Directory.Exists(Path.Combine(trash, "abc-2")));
        Assert.Equal("a file", File.ReadAllText(Path.Combine(trash, "abc-1")));
    }

    [Fact]
    public void AFailureThrowsAndLeavesTheFolderWhereItWas()
    {
        var folder = PetFolder("abc", "frame.png");
        File.WriteAllText(Path.Combine(_root.Path, ".trash"), "a file where the folder should be");

        Assert.ThrowsAny<IOException>(() => new TrashFolderRecycleBin(_root.Path).MoveToRecycleBin(folder));
        Assert.Equal("frame.png", File.ReadAllText(Path.Combine(folder, "frame.png")));
    }

    [Fact]
    public void AMissingFolderThrowsAndCreatesNothingInTrash()
    {
        var error = Assert.ThrowsAny<IOException>(() =>
            new TrashFolderRecycleBin(_root.Path).MoveToRecycleBin(Path.Combine(_root.Path, "pets", "gone")));
        // Review p5 I-1: the folder's name, never its full path.
        Assert.Contains("gone", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_root.Path, error.Message, StringComparison.Ordinal);
        var trash = Path.Combine(_root.Path, ".trash");
        Assert.False(Directory.Exists(trash));
    }

    [Fact]
    public void RemovingAPetThroughTheLibraryMovesItIntoTrash()
    {
        var library = NewLibrary(new TrashFolderRecycleBin(_root.Path));
        var keep = library.AddPet("Pamuk").Id;
        var gone = library.AddPet("Zeytin").Id;
        library.Writing(gone, store => TestFrames.Save(store, PetAction.Walk, Frames()));

        library.Remove(gone);

        Assert.Equal([keep], library.Pets().Select(pet => pet.Id));
        Assert.True(File.Exists(Path.Combine(_root.Path, ".trash", $"{gone}-1", "pet.json")));
        Assert.False(Directory.Exists(Path.Combine(_root.Path, "pets", gone)));
    }

    [Fact]
    public void AFailedMoveKeepsThePetInTheLibraryAndIsReported()
    {
        var library = NewLibrary(new TrashFolderRecycleBin(_root.Path));
        var pet = library.AddPet("Pamuk").Id;
        library.Writing(pet, store => TestFrames.Save(store, PetAction.Walk, Frames()));
        File.WriteAllText(Path.Combine(_root.Path, ".trash"), "blocked");

        var error = Assert.Throws<PetLibraryException>(() => library.Remove(pet));

        Assert.Equal(PetLibraryError.TrashFailed, error.Error);
        Assert.IsAssignableFrom<IOException>(error.InnerException);
        Assert.Equal([pet], library.Pets().Select(record => record.Id));
        Assert.True(File.Exists(Path.Combine(_root.Path, "pets", pet, "pet.json")));
    }

    [Fact]
    public void ThePlatformWithoutARecycleBinUsesTheTrashFolder()
    {
        IPlatform platform = new FallbackPlatform();
        var bin = Assert.IsType<TrashFolderRecycleBin>(platform.RecycleBin(_root.Path));
        bin.MoveToRecycleBin(PetFolder("abc", "frame"));
        Assert.True(Directory.Exists(Path.Combine(_root.Path, ".trash", "abc-1")));
    }

    [Fact]
    public void TheFallbackNeedsADataRoot()
    {
        Assert.Throws<ArgumentException>(() => new TrashFolderRecycleBin(""));
        Assert.Throws<ArgumentNullException>(() => new TrashFolderRecycleBin(null!));
    }

    // MARK: - Windows: SHFileOperationW arguments (pure)

    [Fact]
    public void TheWindowsRequestDeletesToTheRecycleBinQuietly()
    {
        var folder = Path.Combine(_root.Path, "pets", "abc");
        var request = RecycleBinRequest.For(folder);

        Assert.Equal(0x0003u, request.Function); // FO_DELETE
        Assert.Equal(Path.GetFullPath(folder) + "\0\0", request.From);
        // FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_SILENT, plus FOF_WANTNUKEWARNING: a folder the
        // Recycle Bin cannot take is asked about instead of being deleted for good.
        Assert.Equal((ushort)(0x0040 | 0x0010 | 0x0400 | 0x0004 | 0x4000), request.Flags);
        Assert.Equal(RecycleBinRequest.FOF_ALLOWUNDO | RecycleBinRequest.FOF_NOCONFIRMATION
                     | RecycleBinRequest.FOF_NOERRORUI | RecycleBinRequest.FOF_SILENT
                     | RecycleBinRequest.FOF_WANTNUKEWARNING, request.Flags);
    }

    [Fact]
    public void ATrailingSeparatorIsDroppedSoTheFolderItselfIsNamed()
    {
        var folder = Path.Combine(_root.Path, "pets", "abc");
        Assert.Equal(Path.GetFullPath(folder) + "\0\0",
                     RecycleBinRequest.For(folder + Path.DirectorySeparatorChar).From);
    }

    public static TheoryData<string> RefusedPaths => ["", "pets/abc", "pets\\abc", "a\0b"];

    [Theory]
    [MemberData(nameof(RefusedPaths))]
    public void ARelativeEmptyOrBrokenPathIsRefused(string path) =>
        Assert.Throws<ArgumentException>(() => RecycleBinRequest.For(path));

    [Fact]
    public void AWholeDriveIsRefused()
    {
        var root = Path.GetPathRoot(Path.GetTempPath())!;
        Assert.Throws<ArgumentException>(() => RecycleBinRequest.For(root));
    }

    [Fact]
    public void ANullPathIsRefused() => Assert.Throws<ArgumentNullException>(() => RecycleBinRequest.For(null!));

    [Fact]
    public void ARefusalNamesTheFolderAndTheCodeButNotThePath()
    {
        var error = RecycleBinRequest.Refused(@"C:\Users\ayse\AppData\Roaming\Miploo\pets\pet-abc", 0x7C,
            aborted: true);

        Assert.Equal("The Recycle Bin did not take pet-abc (SHFileOperation 0x7C, cancelled).", error.Message);
        Assert.Equal("The Recycle Bin did not take pet-abc (SHFileOperation 0x4C7).",
            RecycleBinRequest.Refused(@"C:\data\pets\pet-abc\", 1223, aborted: false).Message);
    }

    [Fact]
    public void ResultsOtherThanSuccessAreFailures()
    {
        Assert.True(RecycleBinRequest.Succeeded(result: 0, aborted: false));
        Assert.False(RecycleBinRequest.Succeeded(result: 0, aborted: true));
        Assert.False(RecycleBinRequest.Succeeded(result: 0x7C, aborted: false));
        Assert.False(RecycleBinRequest.Succeeded(result: 1223, aborted: false));
    }

    // MARK: - Helpers

    private string PetFolder(string name, string file)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root.Path, "pets", name)).FullName;
        File.WriteAllText(Path.Combine(folder, file), file);
        return folder;
    }

    private PetLibrary NewLibrary(IRecycleBin bin) =>
        new(_root.Path, bin, new NoSignal(), TimeSpan.FromSeconds(5));

    private static List<RgbaImage> Frames() =>
        [TestFrames.Canvas(8, 8, new PixelRect(1, 1, 4, 4)), TestFrames.Canvas(8, 8, new PixelRect(2, 1, 4, 4))];

    private sealed class NoSignal : IChangeSignal
    {
        public void Post()
        {
        }
    }
}
