using Miploo.App.Bubbles;

namespace Miploo.App.Shell;

/// <summary>The bubble sprite and pixel font, loaded once on first use and shared by every pet (Swift
/// <c>BubbleArt.bundled</c>, a lazy static). When they cannot be loaded there are no bubbles: the failure is logged
/// once, <see cref="Raster"/> stays null and nothing throws (the Mac logs and shows no bubble when
/// <c>bubble.png</c> is missing, PetController+Speech.swift:168-172; it has no fallback for the art, and Windows has
/// none for the font either).</summary>
/// <remarks>Not thread-safe (see <see cref="BubbleRaster"/>): UI thread only.</remarks>
public sealed class BubbleResources : IDisposable
{
    private readonly Func<BubbleRaster> _load;
    private readonly Action<string>? _log;
    private BubbleRaster? _raster;
    private bool _tried;

    /// <param name="load">Makes the raster; may throw anything, which counts as "no bubbles".</param>
    /// <param name="log">Hears the one line about a failed load.</param>
    public BubbleResources(Func<BubbleRaster> load, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(load);
        _load = load;
        _log = log;
    }

    /// <summary>The sprite and font embedded in the app (<see cref="BubbleRaster.LoadBundled"/>).</summary>
    public static BubbleResources Bundled(Action<string>? log = null) => new(BubbleRaster.LoadBundled, log);

    /// <summary>The raster, loaded on the first read; null for good when loading failed.</summary>
    public BubbleRaster? Raster
    {
        get
        {
            if (_tried)
            {
                return _raster;
            }
            _tried = true;
            try
            {
                _raster = _load();
            }
            catch (Exception error)
            {
                // Any failure (a missing resource, a font Skia cannot read) means no bubbles, never a crash.
                _raster = null;
                _log?.Invoke($"speech: bubble art or font unavailable ({error.GetType().Name}: {error.Message}); no speech bubbles");
            }
            return _raster;
        }
    }

    /// <summary>Disposes the raster; from then on <see cref="Raster"/> is null ("no bubbles"), so a late tick never
    /// draws with a disposed font. Dispose only after every pet's speech has ended.</summary>
    /// <summary>Whether the bubble font draws every scalar of <paramref name="text"/> (Swift
    /// <c>PetController.canDraw</c>): false while the resources are missing or failed.</summary>
    public bool CanDraw(string text) => Raster is { } raster && raster.CanDraw(text);

    public void Dispose()
    {
        var raster = _raster;
        _raster = null;
        _tried = true;
        raster?.Dispose();
    }
}
