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
            BubbleRaster? loaded = null;
            try
            {
                loaded = _load();
                CheckForColourKey(loaded);
                _raster = loaded;
            }
            catch (Exception error)
            {
                // Any failure (a missing resource, a font Skia cannot read, art the colour key cannot show) means no
                // bubbles, never a crash.
                loaded?.Dispose();
                _raster = null;
                _log?.Invoke($"speech: bubble art or font unavailable ({error.GetType().Name}: {error.Message}); no speech bubbles");
            }
            return _raster;
        }
    }

    /// <summary>The bubble windows on Windows' redirection-surface path remove their background with a colour key
    /// (<see cref="Platform.OverlayStyles"/>): that is exact only when every bubble pixel is fully opaque or fully clear
    /// and none of the art's colours, nor the ink, is the key. Checked on the art as composed (both caps, the middle
    /// and the tail) at scale 1; larger scales and the pop-in repeat these pixels, and the text is drawn opaque in the
    /// ink colour.</summary>
    /// <exception cref="InvalidDataException">The art has a partly transparent pixel or uses the key colour.</exception>
    internal static void CheckForColourKey(BubbleRaster raster)
    {
        var art = raster.Art;
        var key = Platform.OverlayStyles.BubbleKey;
        var width = art.MinimumWidth + 4;
        var image = art.Compose(width, (width - art.TailWidth) / 2);
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var pixel = image.Pixel(x, y);
                if (pixel.A is not (0 or 255))
                {
                    throw new InvalidDataException($"The bubble art has a partly transparent pixel at ({x},{y}).");
                }
                if (pixel.A == 255 && pixel.R == key.R && pixel.G == key.G && pixel.B == key.B)
                {
                    throw new InvalidDataException($"The bubble art uses the colour key at ({x},{y}).");
                }
            }
        }
        if (art.Ink.R == key.R && art.Ink.G == key.G && art.Ink.B == key.B)
        {
            throw new InvalidDataException("The bubble ink is the colour key.");
        }
    }

    /// <summary>Whether the bubble font draws every scalar of <paramref name="text"/> (Swift
    /// <c>PetController.canDraw</c>): false while the resources are missing or failed.</summary>
    public bool CanDraw(string text) => Raster is { } raster && raster.CanDraw(text);

    /// <summary>Disposes the raster; from then on <see cref="Raster"/> is null ("no bubbles"), so a late tick never
    /// draws with a disposed font. Dispose only after every pet's speech has ended.</summary>
    public void Dispose()
    {
        var raster = _raster;
        _raster = null;
        _tried = true;
        raster?.Dispose();
    }
}
