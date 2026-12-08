namespace Miploo.Core;

public enum GridSkipReasonKind
{
    /// <summary>The row could not be cut into frames.</summary>
    UnreadableRow,

    /// <summary>Fewer than <see cref="PetStore.MinimumKeptFrames"/> frames would stay visible.</summary>
    TooFewFrames,

    /// <summary>Writing the action to the store failed.</summary>
    SaveFailed,
}

/// <summary>Why one row of a grid sheet was not saved (Swift <c>GridSkipReason</c>). <see cref="Error"/> is the
/// <c>unreadableRow</c> payload, null otherwise. Value equality.</summary>
public sealed record GridSkipReason
{
    private GridSkipReason(GridSkipReasonKind kind, SpriteSheetError? error)
    {
        Kind = kind;
        Error = error;
    }

    public GridSkipReasonKind Kind { get; }

    public SpriteSheetError? Error { get; }

    public static GridSkipReason TooFewFrames { get; } = new(GridSkipReasonKind.TooFewFrames, null);

    public static GridSkipReason SaveFailed { get; } = new(GridSkipReasonKind.SaveFailed, null);

    public static GridSkipReason UnreadableRow(SpriteSheetError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new GridSkipReason(GridSkipReasonKind.UnreadableRow, error);
    }

    public override string ToString() =>
        Kind == GridSkipReasonKind.UnreadableRow ? $"unreadableRow({Error})" : Kind.ToString();
}

public sealed record GridSkip(PetAction Action, GridSkipReason Reason);

/// <summary>What one grid save did: <see cref="Saved"/> and <see cref="Skipped"/> in row order, <see cref="Kept"/>
/// in action order (<c>PetAction.AllCases</c>).</summary>
public sealed class GridSaveOutcome
{
    public GridSaveOutcome(IReadOnlyList<PetAction> saved, IReadOnlyList<GridSkip> skipped,
                           IReadOnlyList<PetAction>? kept = null)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(skipped);
        Saved = saved.ToArray();
        Skipped = skipped.ToArray();
        Kept = kept?.ToArray() ?? [];
    }

    public IReadOnlyList<PetAction> Saved { get; }

    public IReadOnlyList<GridSkip> Skipped { get; }

    /// <summary>Actions stored before this save that it did not replace; they stay in use.</summary>
    public IReadOnlyList<PetAction> Kept { get; }
}

/// <summary>What <see cref="GridImporter.Prepare"/> worked out ahead of a save.</summary>
public sealed class GridSavePreparation
{
    internal GridSavePreparation(IReadOnlyDictionary<PetAction, PetStore.EncodedFrames> encoded,
                                 IReadOnlyList<RgbaImage>? storedWalk,
                                 IReadOnlyDictionary<PetAction, double> keptScales)
    {
        Encoded = encoded;
        StoredWalk = storedWalk;
        KeptScales = keptScales;
    }

    public IReadOnlyDictionary<PetAction, PetStore.EncodedFrames> Encoded { get; }

    internal IReadOnlyList<RgbaImage>? StoredWalk { get; }

    internal IReadOnlyDictionary<PetAction, double> KeptScales { get; }
}

/// <summary>Saves the rows of a grid sheet, for the import window (and a CLI, if any): each action with frame-count
/// hint <c>PetAction.GridFrameCount</c> and its row crop as the source, at the size it was drawn (scale 1.0) when
/// the walk drawn with it is saved too. Never modifies the rows or images it is given.</summary>
/// <remarks>Stateless and thread-safe; what blocks is the store (see the <see cref="PetStore"/> remarks): run
/// <see cref="Prepare"/> off the lock and off the UI thread, then <see cref="Save"/> inside
/// <see cref="PetLibrary.Writing{T}"/>. The write methods refuse a read-only store (<see cref="PetStore.IsReadOnly"/>)
/// up front with <see cref="InvalidOperationException"/>, so a store from <see cref="PetLibrary.Store"/> passed by
/// mistake is reported as the misuse it is, not as rows that failed to save.</remarks>
public static class GridImporter
{
    private static readonly IReadOnlyCollection<int> NoFrames = [];

    /// <summary>Why <paramref name="row"/> would not be saved with <paramref name="excluded"/> left out; null when
    /// it can be.</summary>
    public static GridSkipReason? SkipReason(GridRow row, IReadOnlyCollection<int> excluded)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(excluded);
        if (row.Result.Sheet is not { } sheet)
        {
            return GridSkipReason.UnreadableRow(row.Result.Error!);
        }
        return PetStore.KeepsEnoughFrames(sheet.Frames.Count, excluded) ? null : GridSkipReason.TooFewFrames;
    }

    /// <summary>Saves one row at <paramref name="scale"/> with hint <c>PetAction.GridFrameCount</c> and the row crop
    /// as source. With <paramref name="encoded"/>, the row's PNG bytes were made beforehand
    /// (<see cref="PetStore.Encode"/>) and are only written here.</summary>
    /// <exception cref="SpriteSheetException">The row failed (its own error).</exception>
    /// <exception cref="PetStoreException"><c>TooFewFrames</c> when fewer than
    /// <see cref="PetStore.MinimumKeptFrames"/> stay visible.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="store"/> is read-only (checked first).</exception>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ImageError"><c>Unwritable</c>: an image cannot be encoded as PNG.</exception>
    /// <exception cref="IOException">The save failed on disk (see the <see cref="PetStore"/> save
    /// methods).</exception>
    /// <exception cref="UnauthorizedAccessException">The save was denied access.</exception>
    public static void SaveRow(GridRow row, IReadOnlyCollection<int> excluded, PetStore store, double scale = 1.0,
                               PetStore.EncodedFrames? encoded = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(store);
        RequireWritable(store);
        var sheet = row.Result.Get();
        if (encoded is not null)
        {
            store.SaveAction(row.Action, encoded, excluded, scale, PetAction.GridFrameCount);
        }
        else
        {
            store.SaveAction(row.Action, row.Source, sheet.Frames, excluded, scale, PetAction.GridFrameCount);
        }
    }

    /// <summary>The slow parts of <see cref="Save"/>, done ahead so they run before a lock is taken: every row's
    /// PNG bytes, the stored walk, and the re-estimated scale of each stored action against the new walk. A row
    /// that fails to encode is left out (<see cref="Save"/> encodes it itself); an action stored after this ran is
    /// estimated by <see cref="Save"/>. Only reads: <paramref name="store"/> may be read-only (from
    /// <see cref="PetLibrary.Store"/>). Every read or encode error is absorbed (the row or action is left to
    /// <see cref="Save"/>).</summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static GridSavePreparation Prepare(IReadOnlyList<GridRow> rows,
                                              IReadOnlyDictionary<PetAction, IReadOnlyCollection<int>> excluded,
                                              PetStore store)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(excluded);
        ArgumentNullException.ThrowIfNull(store);
        var saveable = rows.Where(row => SkipReason(row, Excluded(excluded, row.Action)) is null).ToList();
        var encoded = new Dictionary<PetAction, PetStore.EncodedFrames>();
        foreach (var row in saveable)
        {
            if (row.Result.Sheet is { } sheet && TryEncode(row.Source, sheet.Frames) is { } frames)
            {
                encoded[row.Action] = frames;
            }
        }
        var keptScales = new Dictionary<PetAction, double>();
        if (saveable.FirstOrDefault(row => row.Action == PetAction.Walk) is { } walkRow)
        {
            var newWalk = VisibleFrames(walkRow, Excluded(excluded, PetAction.Walk));
            var saving = saveable.Select(row => row.Action).ToHashSet();
            foreach (var action in StoredActions(store))
            {
                if (action == PetAction.Walk || saving.Contains(action) || NonEmpty(TryLoadFrames(store, action)) is not { } frames)
                {
                    continue;
                }
                keptScales[action] = ScaleEstimator.SuggestedScale(action, frames, newWalk);
            }
        }
        return new GridSavePreparation(encoded, NonEmpty(TryLoadFrames(store, PetAction.Walk)), keptScales);
    }

    /// <summary>Saves every row that can be saved, walk first. Actions stored before and not saved now are kept,
    /// never deleted, and reported in <see cref="GridSaveOutcome.Kept"/>. Sizes stay consistent with the walk in
    /// use afterwards:
    /// <list type="bullet">
    /// <item>walk saved now: the other saved rows are stored at 1.0, and every kept action is re-estimated
    /// (<see cref="ScaleEstimator.SuggestedScale"/>) against the new walk's visible frames;</item>
    /// <item>walk not saved now but stored before: the saved rows are estimated against the stored walk;</item>
    /// <item>no walk at all: 1.0.</item>
    /// </list>
    /// <paramref name="onSaveError"/> gets each write error (the row is also reported as <c>SaveFailed</c>).
    /// Does not post the change signal: the caller posts it once when anything was saved.
    /// <paramref name="prepared"/> (from <see cref="Prepare"/>) supplies the encoded rows, the stored walk and the
    /// kept actions' new scales, so only cheap reads and the writes happen here. A row whose write throws is
    /// reported, never rethrown; only <see cref="OutOfMemoryException"/> escapes a row.</summary>
    /// <exception cref="InvalidOperationException"><paramref name="store"/> is read-only (checked before anything is
    /// read or written).</exception>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static GridSaveOutcome Save(IReadOnlyList<GridRow> rows,
                                       IReadOnlyDictionary<PetAction, IReadOnlyCollection<int>> excluded,
                                       PetStore store, GridSavePreparation? prepared = null,
                                       Action<PetAction, Exception>? onSaveError = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(excluded);
        ArgumentNullException.ThrowIfNull(store);
        RequireWritable(store);
        var storedBefore = StoredActions(store);
        var storedWalk = prepared is not null ? prepared.StoredWalk : NonEmpty(TryLoadFrames(store, PetAction.Walk));
        var encoded = prepared?.Encoded ?? new Dictionary<PetAction, PetStore.EncodedFrames>();
        var saved = new HashSet<PetAction>();
        var skipReasons = new Dictionary<PetAction, GridSkipReason>();
        IReadOnlyList<RgbaImage>? newWalk = null;

        // Walk first, so every other row knows which walk sets the pet's size.
        var ordered = rows.Where(row => row.Action == PetAction.Walk).Concat(rows.Where(row => row.Action != PetAction.Walk));
        foreach (var row in ordered)
        {
            var rowExcluded = Excluded(excluded, row.Action);
            if (SkipReason(row, rowExcluded) is { } reason)
            {
                skipReasons[row.Action] = reason;
                continue;
            }
            var visible = VisibleFrames(row, rowExcluded);
            var walkInUse = row.Action == PetAction.Walk ? null : (newWalk is null ? storedWalk : null);
            var scale = walkInUse is not null ? ScaleEstimator.SuggestedScale(row.Action, visible, walkInUse) : 1.0;
            try
            {
                SaveRow(row, rowExcluded, store, scale, encoded.GetValueOrDefault(row.Action));
                saved.Add(row.Action);
                if (row.Action == PetAction.Walk)
                {
                    newWalk = visible;
                }
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                skipReasons[row.Action] = GridSkipReason.SaveFailed;
                onSaveError?.Invoke(row.Action, error);
            }
        }

        var kept = PetAction.AllCases.Where(action => storedBefore.Contains(action) && !saved.Contains(action)).ToList();
        if (newWalk is not null)
        {
            Rescale(kept, newWalk, store, prepared?.KeptScales ?? new Dictionary<PetAction, double>());
        }
        return new GridSaveOutcome(
            saved: rows.Select(row => row.Action).Where(saved.Contains).ToList(),
            skipped: rows.Where(row => skipReasons.ContainsKey(row.Action))
                .Select(row => new GridSkip(row.Action, skipReasons[row.Action])).ToList(),
            kept: kept);
    }

    /// <summary>Refuses a store that cannot write, which every row would otherwise report as a failed save.</summary>
    /// <exception cref="InvalidOperationException"><paramref name="store"/> is read-only.</exception>
    private static void RequireWritable(PetStore store)
    {
        if (store.IsReadOnly)
        {
            throw new InvalidOperationException(
                $"The pet store for {store.Root} is read-only; save the grid inside PetLibrary.Writing with the store it hands out.");
        }
    }

    private static IReadOnlyCollection<int> Excluded(IReadOnlyDictionary<PetAction, IReadOnlyCollection<int>> excluded,
                                                     PetAction action) =>
        excluded.TryGetValue(action, out var frames) && frames is not null ? frames : NoFrames;

    /// <summary>Actions in the manifest; none when it is missing or corrupt (saving then starts a fresh manifest).</summary>
    private static HashSet<PetAction> StoredActions(PetStore store)
    {
        try
        {
            return store.LoadManifest().Actions.Keys
                .Select(key => PetAction.TryParse(key, out var action) ? action : (PetAction?)null)
                .OfType<PetAction>()
                .ToHashSet();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return [];
        }
    }

    private static List<RgbaImage> VisibleFrames(GridRow row, IReadOnlyCollection<int> excluded)
    {
        if (row.Result.Sheet is not { } sheet)
        {
            return [];
        }
        var hidden = excluded.ToHashSet();
        return sheet.Frames.Where((_, index) => !hidden.Contains(index)).ToList();
    }

    /// <summary>Re-estimates each kept action against <paramref name="walk"/>, using <paramref name="known"/> scales
    /// worked out beforehand. An action whose frames cannot be read keeps its scale. Errors are ignored (Swift
    /// <c>try?</c>).</summary>
    private static void Rescale(IReadOnlyList<PetAction> actions, IReadOnlyList<RgbaImage> walk, PetStore store,
                                IReadOnlyDictionary<PetAction, double> known)
    {
        foreach (var action in actions.Where(action => action != PetAction.Walk))
        {
            if (known.TryGetValue(action, out var knownScale))
            {
                TrySetScale(store, knownScale, action);
                continue;
            }
            if (NonEmpty(TryLoadFrames(store, action)) is not { } frames)
            {
                continue;
            }
            TrySetScale(store, ScaleEstimator.SuggestedScale(action, frames, walk), action);
        }
    }

    private static void TrySetScale(PetStore store, double scale, PetAction action)
    {
        try
        {
            store.SetScale(scale, action);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Swift `try?`: the action keeps its stored scale.
        }
    }

    private static IReadOnlyList<RgbaImage>? TryLoadFrames(PetStore store, PetAction action)
    {
        try
        {
            return store.LoadFrames(action);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return null;
        }
    }

    private static PetStore.EncodedFrames? TryEncode(RgbaImage source, IReadOnlyList<RgbaImage> frames)
    {
        try
        {
            return PetStore.Encode(source, frames);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return null;
        }
    }

    private static IReadOnlyList<RgbaImage>? NonEmpty(IReadOnlyList<RgbaImage>? frames) =>
        frames is { Count: > 0 } ? frames : null;
}

/// <summary>A dropped sprite sheet, routed by its number of row bands: one band is a single action
/// (<see cref="Single"/>), <c>rows.Count</c> bands are a grid sheet (<see cref="Grid"/>), anything else is a
/// <c>RowCountMismatch</c>.</summary>
public abstract class ImportedSheet
{
    private ImportedSheet()
    {
    }

    /// <summary>Keys the background once and runs the matching pipeline. Throws <c>NoBackground</c> first for an
    /// image that is not a sprite sheet, so a photo is never reported as a row-count mismatch.
    /// <paramref name="frameCountHint"/> applies to a single-action sheet only; grid rows always use
    /// <c>PetAction.GridFrameCount</c>. Does not modify <paramref name="source"/>.</summary>
    /// <exception cref="SpriteSheetException"><c>NoBackground</c>, <c>RowCountMismatch</c> or a single-sheet error.</exception>
    public static ImportedSheet Process(RgbaImage source, IReadOnlyList<PetAction>? rows = null,
                                       int? frameCountHint = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var actions = rows ?? PetAction.GridOrder;
        var keyed = ChromaKey.RemoveBackground(source);
        SpriteSheetProcessor.RequireBackground(keyed);
        var found = FrameSlicer.DetectRows(keyed).Count;
        if (found <= 1)
        {
            return new Single(SpriteSheetProcessor.ProcessKeyed(keyed, frameCountHint));
        }
        if (found != actions.Count)
        {
            throw new SpriteSheetException(SpriteSheetError.RowCountMismatch(found: found, expected: actions.Count));
        }
        return new Grid(GridSheetProcessor.ProcessKeyed(source, keyed, actions));
    }

    public sealed class Single : ImportedSheet
    {
        internal Single(ProcessedSheet sheet)
        {
            Sheet = sheet;
        }

        public ProcessedSheet Sheet { get; }
    }

    public sealed class Grid : ImportedSheet
    {
        internal Grid(IReadOnlyList<GridRow> rows)
        {
            Rows = rows;
        }

        public IReadOnlyList<GridRow> Rows { get; }
    }
}
