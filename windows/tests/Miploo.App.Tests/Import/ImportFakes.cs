using Miploo.App.Platform;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Tests.Import;

/// <summary>An <see cref="IImportWork"/> whose two halves the test runs by hand, in any order, on the test's own
/// thread: nothing runs until asked, so "never on the UI thread" is seen as "not done until the background half
/// runs", and a stale result is made by finishing an older job after a newer one.</summary>
internal sealed class ScriptedWork : IImportWork
{
    private readonly List<Job> _jobs = [];

    public int Started { get; private set; }

    /// <summary>Jobs whose UI half has not run yet.</summary>
    public int Pending => _jobs.Count;

    public void Run(Action background, Action<Exception?> thenOnUi)
    {
        ArgumentNullException.ThrowIfNull(background);
        ArgumentNullException.ThrowIfNull(thenOnUi);
        Started++;
        _jobs.Add(new Job(background, thenOnUi));
    }

    /// <summary>Runs the background half of job <paramref name="index"/> (0 = oldest pending) and keeps the job.</summary>
    public void RunBackground(int index = 0)
    {
        var job = _jobs[index];
        Assert.False(job.BackgroundDone, "background half already ran");
        try
        {
            job.Background();
        }
#pragma warning disable CA1031 // Handed to the UI half, as the real work does.
        catch (Exception error)
#pragma warning restore CA1031
        {
            job.Error = error;
        }
        job.BackgroundDone = true;
    }

    /// <summary>Runs the UI half of job <paramref name="index"/> (its background half must have run) and drops it.</summary>
    public void RunUi(int index = 0)
    {
        var job = _jobs[index];
        Assert.True(job.BackgroundDone, "UI half before its background half");
        _jobs.RemoveAt(index);
        job.ThenOnUi(job.Error);
    }

    /// <summary>Both halves of job <paramref name="index"/>.</summary>
    public void RunOne(int index = 0)
    {
        RunBackground(index);
        RunUi(index);
    }

    /// <summary>Every job, oldest first, including the ones the UI halves start, until none is left.</summary>
    public void RunAll()
    {
        for (var guard = 0; _jobs.Count > 0; guard++)
        {
            Assert.True(guard < 1000, "work keeps starting more work");
            if (!_jobs[0].BackgroundDone)
            {
                RunBackground();
            }
            RunUi();
        }
    }

    private sealed class Job(Action background, Action<Exception?> thenOnUi)
    {
        public Action Background { get; } = background;
        public Action<Exception?> ThenOnUi { get; } = thenOnUi;
        public bool BackgroundDone { get; set; }
        public Exception? Error { get; set; }
    }
}

/// <summary>Reads with the real Skia reader, counting reads, or throws what the test says.</summary>
internal sealed class CountingImageFile : IImageFile
{
    private readonly SkiaImageFile _real = new();

    public int Reads { get; private set; }

    public Exception? Throws { get; set; }

    public RgbaImage Read(string path)
    {
        Reads++;
        if (Throws is { } error)
        {
            throw error;
        }
        return _real.Read(path);
    }
}

/// <summary>Sheets written to a temp folder: the Mac's fixtures and synthetic ones.</summary>
internal sealed class ImportFiles : IDisposable
{
    public static readonly (byte R, byte G, byte B, byte A) Magenta = (255, 0, 255, 255);
    public static readonly (byte R, byte G, byte B, byte A) Fur = (230, 190, 150, 255);

    private readonly TempDirectory _folder = new("miploo-import-files");

    public ImportFiles()
    {
        Directory.CreateDirectory(_folder.Path);
    }

    /// <summary>The Mac's eight-frame walk sheet (one row).</summary>
    public static string Walk => Path.Combine(AppContext.BaseDirectory, "Fixtures", "sample-walk.png");

    /// <summary>The Mac's eight-row grid sheet.</summary>
    public static string Grid => Path.Combine(AppContext.BaseDirectory, "Fixtures", "sample-grid8.png");

    public string Write(string name, RgbaImage image)
    {
        var path = Path.Combine(_folder.Path, name);
        image.WritePng(path);
        return path;
    }

    public string WriteBytes(string name, byte[] bytes)
    {
        var path = Path.Combine(_folder.Path, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    public string Missing(string name) => Path.Combine(_folder.Path, name);

    /// <summary>A magenta sheet with <paramref name="rowCount"/> rows of <paramref name="frames"/> blocks
    /// (GridImporterTests.SyntheticGrid in the core tests).</summary>
    public static RgbaImage Rows(int rowCount, int frames = 6)
    {
        var image = new RgbaImage(5 + frames * 35, 5 + rowCount * 35, fill: Magenta);
        for (var row = 0; row < rowCount; row++)
        {
            for (var frame = 0; frame < frames; frame++)
            {
                Fill(image, (5 + frame * 35, 30 + frame * 35), (5 + row * 35, 35 + row * 35));
            }
        }
        return image;
    }

    /// <summary>A photo: no magenta background at all.</summary>
    public static RgbaImage Photo() => new(120, 80, fill: (90, 120, 80, 255));

    public void Dispose() => _folder.Dispose();

    private static void Fill(RgbaImage image, (int Start, int End) xs, (int Start, int End) ys)
    {
        for (var y = ys.Start; y < ys.End; y++)
        {
            for (var x = xs.Start; x < xs.End; x++)
            {
                image.SetPixel(x, y, Fur);
            }
        }
    }
}
