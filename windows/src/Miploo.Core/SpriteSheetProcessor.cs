namespace Miploo.Core;

/// <summary>The aligned frames cut from one sprite sheet.</summary>
public sealed class ProcessedSheet
{
    public ProcessedSheet(IReadOnlyList<RgbaImage> frames, int detectedCount, bool usedEqualSplit)
    {
        ArgumentNullException.ThrowIfNull(frames);
        Frames = frames;
        DetectedCount = detectedCount;
        UsedEqualSplit = usedEqualSplit;
    }

    public IReadOnlyList<RgbaImage> Frames { get; }

    /// <summary>Number of frames found by column-run detection, before any hint override.</summary>
    public int DetectedCount { get; }

    /// <summary>True when the frame count hint disagreed with detection and the sheet was split into equal cells.</summary>
    public bool UsedEqualSplit { get; }
}

public enum SpriteSheetErrorKind
{
    /// <summary>Too little of the image is magenta or transparent background for it to be a sprite sheet.</summary>
    NoBackground,

    /// <summary>No frame with opaque content was found.</summary>
    NoFrames,

    /// <summary>A grid sheet had a different number of row bands than actions to assign.</summary>
    RowCountMismatch,
}

/// <summary>Swift <c>SpriteSheetError</c> (<c>Equatable</c>): value equality over the kind and, for
/// <see cref="SpriteSheetErrorKind.RowCountMismatch"/>, <see cref="Found"/> and <see cref="Expected"/>
/// (both 0 for the other kinds).</summary>
public sealed record SpriteSheetError
{
    private SpriteSheetError(SpriteSheetErrorKind kind, int found, int expected)
    {
        Kind = kind;
        Found = found;
        Expected = expected;
    }

    public SpriteSheetErrorKind Kind { get; }

    public int Found { get; }

    public int Expected { get; }

    public static SpriteSheetError NoBackground { get; } = new(SpriteSheetErrorKind.NoBackground, 0, 0);

    public static SpriteSheetError NoFrames { get; } = new(SpriteSheetErrorKind.NoFrames, 0, 0);

    public static SpriteSheetError RowCountMismatch(int found, int expected) =>
        new(SpriteSheetErrorKind.RowCountMismatch, found, expected);

    public override string ToString() => Kind switch
    {
        SpriteSheetErrorKind.NoBackground => "noBackground",
        SpriteSheetErrorKind.NoFrames => "noFrames",
        _ => $"rowCountMismatch(found: {Found}, expected: {Expected})",
    };
}

/// <summary>Swift <c>throws(SpriteSheetError)</c>: the error value travels in <see cref="Error"/>.</summary>
public sealed class SpriteSheetException : Exception
{
    public SpriteSheetException(SpriteSheetError error)
        : base($"Sprite sheet error: {error}")
    {
        ArgumentNullException.ThrowIfNull(error);
        Error = error;
    }

    public SpriteSheetError Error { get; }
}

/// <summary>The whole sheet pipeline: key out the background, find frames, align them.
/// No method modifies its input image.</summary>
public static class SpriteSheetProcessor
{
    /// <summary>The smallest share of keyed-out pixels for an image to count as a sprite sheet.
    /// A real sheet is mostly background (the ChatGPT fixture is about 92%, the synthetic test
    /// sheets about 52%); a photo with a few magenta-ish pixels is far below this.</summary>
    internal const double MinimumBackgroundShare = 0.25;

    /// <exception cref="SpriteSheetException">The image is not a sprite sheet or has no frames.</exception>
    public static ProcessedSheet Process(RgbaImage source, int? frameCountHint = null, KeyingOptions? keying = null) =>
        ProcessKeyed(ChromaKey.RemoveBackground(source, keying), frameCountHint);

    /// <summary>Swift <c>process(keyed:frameCountHint:)</c>: the pipeline after keying, for callers that already
    /// keyed the image.</summary>
    /// <exception cref="SpriteSheetException">The image is not a sprite sheet or has no frames.</exception>
    public static ProcessedSheet ProcessKeyed(RgbaImage keyed, int? frameCountHint)
    {
        ArgumentNullException.ThrowIfNull(keyed);
        RequireBackground(keyed);

        var detected = FrameSlicer.DetectFrames(keyed);
        var useEqualSplit = frameCountHint is { } hint && hint != detected.Count;
        var rects = useEqualSplit ? FrameSlicer.EqualCells(keyed, frameCountHint ?? 0) : detected;
        var frames = FrameSlicer.Align(keyed, rects);
        if (frames.Count == 0)
        {
            throw new SpriteSheetException(SpriteSheetError.NoFrames);
        }
        return new ProcessedSheet(frames, detected.Count, useEqualSplit);
    }

    /// <summary>Throws <c>NoBackground</c> unless enough of the keyed image is background for it to be a sprite
    /// sheet.</summary>
    internal static void RequireBackground(RgbaImage keyed)
    {
        if (!(BackgroundShare(keyed) >= MinimumBackgroundShare))
        {
            throw new SpriteSheetException(SpriteSheetError.NoBackground);
        }
    }

    /// <summary>Fraction of pixels that keying made fully transparent; 0 for an empty image.</summary>
    internal static double BackgroundShare(RgbaImage keyed)
    {
        var px = keyed.Pixels;
        var total = px.Length / 4;
        if (total <= 0)
        {
            return 0;
        }
        var transparent = 0;
        for (var i = 3; i < px.Length; i += 4)
        {
            if (px[i] == 0)
            {
                transparent++;
            }
        }
        return (double)transparent / total;
    }
}
