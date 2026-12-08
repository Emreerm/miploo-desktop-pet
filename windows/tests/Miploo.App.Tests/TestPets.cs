using Miploo.Core;

namespace Miploo.App.Tests;

/// <summary>A pet library in its own temp folder, with helpers that write pets through <see cref="PetLibrary"/> only.
/// Removed pets go to a folder of the test's own (<see cref="FolderRecycleBin"/>).</summary>
internal sealed class TestLibrary : IDisposable
{
    private readonly TempDirectory _base;

    public TestLibrary(string prefix)
    {
        _base = new TempDirectory(prefix);
        Directory.CreateDirectory(_base.Path);
        Library = new PetLibrary(Path.Combine(_base.Path, "library"), new FolderRecycleBin(Path.Combine(_base.Path, "bin")),
            NoSignal.Instance, TimeSpan.FromSeconds(5));
    }

    public PetLibrary Library { get; }

    /// <summary>The pet's folder, for corrupting a file the way a damaged disk or a hand edit would.</summary>
    public string FolderOf(string id) => Path.Combine(Library.Root, "pets", id);

    public string AddPet(Action<PetStore> filling)
    {
        var record = Library.AddPet(name: null);
        Library.Writing(record.Id, filling);
        return record.Id;
    }

    public void Dispose() => _base.Dispose();

    private sealed class NoSignal : IChangeSignal
    {
        public static readonly NoSignal Instance = new();

        public void Post()
        {
        }
    }

    /// <summary>Moves the folder aside with a rename, which on Windows fails while any file inside is open.</summary>
    private sealed class FolderRecycleBin(string folder) : IRecycleBin
    {
        public void MoveToRecycleBin(string folderPath)
        {
            Directory.CreateDirectory(folder);
            Directory.Move(folderPath, Path.Combine(folder, Guid.NewGuid().ToString("N")));
        }
    }
}

/// <summary>Synthetic frames with known opaque areas, and the fixture grid sheet.</summary>
internal static class TestFrames
{
    private static readonly Lazy<IReadOnlyList<GridRow>> Grid = new(() =>
        GridSheetProcessor.Process(RgbaImage.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sample-grid8.png"))));

    /// <summary>The eight rows of <c>sample-grid8.png</c>, processed once per test run. Never mutated.</summary>
    public static IReadOnlyList<GridRow> SampleGrid => Grid.Value;

    /// <summary>A transparent <paramref name="width"/> x <paramref name="height"/> canvas with one opaque block (alpha
    /// <paramref name="alpha"/>) at <paramref name="block"/> (top-left origin); none when it is null.</summary>
    public static RgbaImage Canvas(int width, int height, PixelRect? block, byte alpha = 255)
    {
        var image = new RgbaImage(width, height, fill: (0, 0, 0, 0));
        if (block is { } rect)
        {
            for (var y = rect.Y; y < rect.Y + rect.Height; y++)
            {
                for (var x = rect.X; x < rect.X + rect.Width; x++)
                {
                    image.SetPixel(x, y, (200, 100, 50, alpha));
                }
            }
        }
        return image;
    }

    /// <summary>Saves <paramref name="frames"/> as <paramref name="action"/> with the first frame as the source.</summary>
    public static void Save(PetStore store, PetAction action, IReadOnlyList<RgbaImage> frames,
                            IReadOnlyCollection<int>? excluded = null, double scale = 1.0) =>
        store.SaveAction(action, frames[0], frames, excluded ?? [], scale, frameCountHint: null);
}
