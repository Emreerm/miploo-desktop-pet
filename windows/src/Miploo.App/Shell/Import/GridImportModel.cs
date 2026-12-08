using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell.Import;

/// <summary>What a file turned into: one action's frames, or every row of a grid sheet (Swift <c>LoadedSheet</c>,
/// GridImportModel.swift:6-28).</summary>
public abstract class LoadedSheet
{
    private LoadedSheet(RgbaImage image)
    {
        Image = image;
    }

    /// <summary>The whole file as read.</summary>
    public RgbaImage Image { get; }

    /// <summary>Reads <paramref name="path"/> and lets the core route it (<see cref="ImportedSheet"/>): one row is a single
    /// action, eight rows a grid. Slow: run it off the UI thread.</summary>
    /// <exception cref="LoadedSheetUnreadableException">The file could not be read, whatever the reason
    /// (GridImportModel.swift:18-22).</exception>
    /// <exception cref="SpriteSheetException">The image is not a sheet the pipeline takes.</exception>
    public static LoadedSheet Load(string path, IImageFile images)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(images);
        RgbaImage image;
        try
        {
            image = images.Read(path);
        }
#pragma warning disable CA1031 // Swift: any failure of the reader is `.unreadable`.
        catch (Exception error)
#pragma warning restore CA1031
        {
            throw new LoadedSheetUnreadableException(error);
        }
        return ImportedSheet.Process(image) switch
        {
            ImportedSheet.Single single => new Single(image, single.Sheet),
            ImportedSheet.Grid grid => new Grid(image, grid.Rows),
            _ => throw new InvalidOperationException("Unknown imported sheet."),
        };
    }

    public sealed class Single : LoadedSheet
    {
        internal Single(RgbaImage image, ProcessedSheet sheet)
            : base(image)
        {
            Sheet = sheet;
        }

        public ProcessedSheet Sheet { get; }
    }

    public sealed class Grid : LoadedSheet
    {
        internal Grid(RgbaImage image, IReadOnlyList<GridRow> rows)
            : base(image)
        {
            Rows = rows;
        }

        public IReadOnlyList<GridRow> Rows { get; }
    }
}

/// <summary>Swift <c>LoadedSheet.Failure.unreadable</c>: the file could not be read; the reader's error is the inner
/// exception.</summary>
public sealed class LoadedSheetUnreadableException : Exception
{
    public LoadedSheetUnreadableException(Exception innerException)
        : base("The image file could not be read.", innerException)
    {
    }
}

/// <summary>A grid sheet in the import window: every row's frames and which of them the user left out (Swift
/// <c>GridImportState</c>, GridImportModel.swift:31-115). Immutable: <see cref="Toggled"/> returns a new state. The
/// Mac keeps a <c>CGImage</c> per frame for the tiles; here the views make their own bitmaps from
/// <see cref="Frames"/>.</summary>
public sealed class GridImportState
{
    private static readonly IReadOnlySet<int> NoneExcluded = new HashSet<int>();

    private readonly IReadOnlyDictionary<PetAction, IReadOnlySet<int>> _excluded;

    public GridImportState(IReadOnlyList<GridRow> rows)
        : this(rows, new Dictionary<PetAction, IReadOnlySet<int>>())
    {
    }

    private GridImportState(IReadOnlyList<GridRow> rows, IReadOnlyDictionary<PetAction, IReadOnlySet<int>> excluded)
    {
        ArgumentNullException.ThrowIfNull(rows);
        Rows = rows;
        _excluded = excluded;
    }

    public IReadOnlyList<GridRow> Rows { get; }

    /// <summary>Every row's left-out frames, for <see cref="UnsavedChanges"/>.</summary>
    public IReadOnlyDictionary<PetAction, IReadOnlySet<int>> AllExcluded => _excluded;

    public bool CanSaveAny => Rows.Any(row => GridImporter.SkipReason(row, Excluded(row.Action)) is null);

    public GridRow? Row(PetAction action) => Rows.FirstOrDefault(row => row.Action == action);

    /// <summary>1-based position of <paramref name="action"/> in the sheet, top to bottom.</summary>
    public int? Position(PetAction action)
    {
        for (var index = 0; index < Rows.Count; index++)
        {
            if (Rows[index].Action == action)
            {
                return index + 1;
            }
        }
        return null;
    }

    public ProcessedSheet? Sheet(PetAction action) => Row(action)?.Result.Sheet;

    /// <summary>The row's frames (the Mac's <c>thumbnails</c>); none for a row that failed or is not in the sheet.</summary>
    public IReadOnlyList<RgbaImage> Frames(PetAction action) => Sheet(action)?.Frames ?? [];

    public IReadOnlySet<int> Excluded(PetAction action) => _excluded.GetValueOrDefault(action, NoneExcluded);

    public int KeptCount(PetAction action) => Frames(action).Count - Excluded(action).Count;

    /// <summary>Frames still in the animation, for the review tiles.</summary>
    public IReadOnlyList<RgbaImage> KeptFrames(PetAction action)
    {
        var excluded = Excluded(action);
        return Frames(action).Where((_, index) => !excluded.Contains(index)).ToList();
    }

    /// <summary>The original crop of a row that could not be cut into frames, shown beside the reason.</summary>
    public RgbaImage? FailedRowImage(PetAction action) => Row(action) is { Result.IsSuccess: false } row ? row.Source : null;

    /// <summary>Why Save would skip <paramref name="action"/>; null when it would be saved.</summary>
    public GridSkipReason? SkipReason(PetAction action) =>
        Row(action) is { } row ? GridImporter.SkipReason(row, Excluded(action)) : null;

    /// <summary>A state with frame <paramref name="index"/> of <paramref name="action"/> left out, or back in; this
    /// same state when the row has no such frame.</summary>
    public GridImportState Toggled(PetAction action, int index)
    {
        if (index < 0 || index >= Frames(action).Count)
        {
            return this;
        }
        var set = new HashSet<int>(Excluded(action));
        if (!set.Remove(index))
        {
            set.Add(index);
        }
        var excluded = new Dictionary<PetAction, IReadOnlySet<int>>(_excluded) { [action] = set };
        return new GridImportState(Rows, excluded);
    }

    /// <summary>The slow part of Save (encoding, scale estimates); done before the library lock is taken.</summary>
    public GridSavePreparation Prepare(PetStore store) => GridImporter.Prepare(Rows, Excludes(), store);

    public GridSaveOutcome Save(PetStore store, GridSavePreparation prepared) =>
        GridImporter.Save(Rows, Excludes(), store, prepared);

    /// <summary>GridImportModel.swift:117-126.</summary>
    public static L10n.Key MessageKey(GridSkipReason reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return reason.Kind switch
        {
            GridSkipReasonKind.UnreadableRow => reason.Error?.Kind switch
            {
                SpriteSheetErrorKind.NoBackground => L10n.Key.ImportGridReasonNoBackground,
                SpriteSheetErrorKind.NoFrames => L10n.Key.ImportGridReasonNoFrames,
                _ => L10n.Key.ImportGridReasonUnreadable,
            },
            GridSkipReasonKind.TooFewFrames => L10n.Key.ImportGridReasonTooFew,
            _ => L10n.Key.ImportGridReasonSaveFailed,
        };
    }

    private IReadOnlyDictionary<PetAction, IReadOnlyCollection<int>> Excludes() =>
        _excluded.ToDictionary(pair => pair.Key, pair => (IReadOnlyCollection<int>)pair.Value);
}
