namespace Miploo.Core;

/// <summary>Swift <c>Result&lt;ProcessedSheet, SpriteSheetError&gt;</c>: exactly one of <see cref="Sheet"/> and
/// <see cref="Error"/> is non-null.</summary>
public sealed class SheetResult
{
    private SheetResult(ProcessedSheet? sheet, SpriteSheetError? error)
    {
        Sheet = sheet;
        Error = error;
    }

    public ProcessedSheet? Sheet { get; }

    public SpriteSheetError? Error { get; }

    public bool IsSuccess => Sheet is not null;

    public static SheetResult Success(ProcessedSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return new SheetResult(sheet, null);
    }

    public static SheetResult Failure(SpriteSheetError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new SheetResult(null, error);
    }

    /// <summary>Swift <c>Result.get()</c>: the sheet, or throws the error.</summary>
    /// <exception cref="SpriteSheetException">This is a failure.</exception>
    public ProcessedSheet Get() => Sheet ?? throw new SpriteSheetException(Error!);

    /// <summary>Swift <c>Result { try ... }</c>: runs <paramref name="body"/> and captures a
    /// <see cref="SpriteSheetException"/> as a failure; any other exception propagates.</summary>
    public static SheetResult Catching(Func<ProcessedSheet> body)
    {
        ArgumentNullException.ThrowIfNull(body);
        try
        {
            return Success(body());
        }
        catch (SpriteSheetException exception)
        {
            return Failure(exception.Error);
        }
    }

    public override string ToString() => IsSuccess ? $"success({Sheet!.Frames.Count} frames)" : $"failure({Error})";
}

/// <summary>One row of a grid sprite sheet: the action it holds, its slice of the original image and its frames.</summary>
public sealed class GridRow
{
    public GridRow(PetAction action, RgbaImage source, SheetResult result)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(result);
        Action = action;
        Source = source;
        Result = result;
    }

    public PetAction Action { get; }

    /// <summary>The original (unkeyed) image cropped to this row (a new buffer).</summary>
    public RgbaImage Source { get; }

    /// <summary>The row's frames, or why this row could not be processed.</summary>
    public SheetResult Result { get; }
}

/// <summary>Splits a sprite sheet with one action per row into rows and runs each row through the sheet pipeline.
/// No method modifies its input image or the caller's row list.</summary>
public static class GridSheetProcessor
{
    /// <summary>How far a row's crop reaches past its opaque band, above and below.</summary>
    internal const int RowMargin = 2;

    /// <summary>Number of row bands in the image, after keying out the background.</summary>
    public static int RowCount(RgbaImage source, KeyingOptions? keying = null) =>
        FrameSlicer.DetectRows(ChromaKey.RemoveBackground(source, keying)).Count;

    /// <summary>Assigns each row band, top to bottom, to the action at the same index of <paramref name="rows"/>
    /// (default <c>PetAction.GridOrder</c>).
    /// Throws when the whole image is not a sprite sheet or the band count differs from <c>rows.Count</c>;
    /// a row that fails on its own is reported in its <see cref="GridRow.Result"/> and the others still succeed.</summary>
    /// <exception cref="SpriteSheetException"><c>NoBackground</c> or <c>RowCountMismatch</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="rows"/> is empty or repeats an action
    /// (a Swift precondition).</exception>
    public static IReadOnlyList<GridRow> Process(RgbaImage source, IReadOnlyList<PetAction>? rows = null,
                                                 KeyingOptions? keying = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        return ProcessKeyed(source, ChromaKey.RemoveBackground(source, keying), rows ?? PetAction.GridOrder);
    }

    /// <summary>Swift <c>process(_:keyed:rows:)</c>, for callers that already keyed <paramref name="source"/>.</summary>
    internal static IReadOnlyList<GridRow> ProcessKeyed(RgbaImage source, RgbaImage keyed, IReadOnlyList<PetAction> rows)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(keyed);
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
        {
            throw new ArgumentException("grid rows must name at least one action", nameof(rows));
        }
        if (rows.Distinct().Count() != rows.Count)
        {
            throw new ArgumentException("grid rows must not repeat an action", nameof(rows));
        }
        SpriteSheetProcessor.RequireBackground(keyed);

        var occupied = FrameSlicer.OccupiedRows(keyed);
        var bands = FrameSlicer.DetectRows(keyed);
        if (bands.Count != rows.Count)
        {
            throw new SpriteSheetException(SpriteSheetError.RowCountMismatch(found: bands.Count, expected: rows.Count));
        }
        var result = new GridRow[rows.Count];
        for (var index = 0; index < rows.Count; index++)
        {
            var rect = CropRect(bands[index], occupied);
            // Keying is local (a 3 px despill band), and the crop's margin rows are all background,
            // so cropping the keyed sheet equals keying the cropped source: the sheet is keyed once.
            var sheet = SheetResult.Catching(
                () => SpriteSheetProcessor.ProcessKeyed(keyed.Cropped(rect), PetAction.GridFrameCount));
            result[index] = new GridRow(rows[index], source.Cropped(rect), sheet);
        }
        return result;
    }

    /// <summary>The band extended by up to <see cref="RowMargin"/> px above and below, only over pixel rows without
    /// any opaque pixel: the margin stops at the image edge, a neighbouring band or a dropped speck.</summary>
    private static PixelRect CropRect(PixelRect band, bool[] occupied)
    {
        var top = band.Y;
        while (top > Math.Max(0, band.Y - RowMargin) && !occupied[top - 1])
        {
            top--;
        }
        var bottom = band.Y + band.Height;
        while (bottom < Math.Min(occupied.Length, band.Y + band.Height + RowMargin) && !occupied[bottom])
        {
            bottom++;
        }
        return new PixelRect(band.X, top, band.Width, bottom - top);
    }
}
