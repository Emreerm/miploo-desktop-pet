using System.Globalization;
using Miploo.App.Bubbles;
using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary><c>--dump-bubble &lt;text&gt; &lt;png&gt;</c> (development): the bubble for a line as a bubble window shows
/// it once the line is typed out, written to a PNG, with no window and no library. Drawn through
/// <see cref="BubbleImageKey.Render"/> at <see cref="BubblePlacement.PixelsPerBubblePixel"/> for the given display
/// scale and pet size (<c>--size</c>, medium without it), the tail centred.</summary>
public static class BubbleDump
{
    /// <summary>Exit code when the bubble cannot be drawn or written.</summary>
    public const int Failed = 3;

    /// <summary>The usage line for a malformed <c>--dump-bubble</c>.</summary>
    public const string Usage =
        "usage: Miploo --dump-bubble <text> <png> [--scale <n>] [--size small|medium|large] "
        + "(the text and the path must not start with --)";

    /// <summary><c>--dump-bubble</c> as <c>Main</c> runs it: null when it was not asked for (the app starts);
    /// otherwise the exit code, after writing the PNG, or <see cref="Failed"/> with <see cref="Usage"/> when the text
    /// or the path is missing. Never throws.</summary>
    public static int? Run(LaunchOptions options, TextWriter output, TextWriter error, Func<BubbleRaster>? load = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(error);
        if (!options.DumpBubbleRequested)
        {
            return null;
        }
        if (options.DumpBubble is not { } dump)
        {
            error.WriteLine(Usage);
            return Failed;
        }
        return Write(dump.Text, dump.Path, options.Scale ?? 1, options.Size ?? PetSize.Medium, output, error, load);
    }

    /// <summary>Writes the PNG; returns 0, or <see cref="Failed"/> with the reason on <paramref name="error"/>. The
    /// line must be one the app would show (not empty, at most <see cref="SpeechLines.MaxLength"/> characters, every
    /// scalar in the pixel font). Never throws.</summary>
    public static int Write(string text, string path, double scale, PetSize size, TextWriter output,
                            TextWriter error, Func<BubbleRaster>? load = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            using var raster = (load ?? BubbleRaster.LoadBundled)();
            var count = new StringInfo(text).LengthInTextElements;
            if (text.Length == 0 || count > SpeechLines.MaxLength || !raster.CanDraw(text))
            {
                error.WriteLine(FormattableString.Invariant(
                    $"dump-bubble: not shown by the app: the line is empty, longer than {SpeechLines.MaxLength} characters or not drawable"));
                return Failed;
            }
            var perPixel = BubblePlacement.PixelsPerBubblePixel(scale, size);
            var layout = raster.Layout(text, perPixel);
            var width = raster.WidthFor(layout);
            var tailX = (width - raster.Art.TailWidth) / 2;
            var key = new BubbleImageKey(text, width, tailX, PopIn: false, Visible: layout.Count, perPixel);
            var image = key.Render(raster, layout);
            image.WritePng(path);
            output.WriteLine(FormattableString.Invariant(
                $"dump-bubble: {count} characters, {width}x{raster.Art.Height} bubble pixels at {perPixel} px each (scale {scale}, {size.RawValue} pet): {image.Width}x{image.Height} px to {path}"));
            return 0;
        }
        catch (Exception failure)
        {
            error.WriteLine($"dump-bubble: failed ({failure.GetType().Name}: {failure.Message})");
            return Failed;
        }
    }
}
