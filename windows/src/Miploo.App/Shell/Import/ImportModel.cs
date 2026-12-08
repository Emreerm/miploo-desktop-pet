using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell.Import;

/// <summary>State of the import window for one pet: the sheet being imported, which frames are kept, and its scale
/// (Swift <c>ImportModel</c>, ImportModel.swift). A sheet with several rows switches to grid mode: <see cref="Grid"/>
/// holds every row and <see cref="SelectedAction"/> picks the row shown.
/// <para>Port differences, all from moving slow work off the UI thread through <see cref="IImportWork"/>: reading what
/// the store holds (the Mac reads it synchronously on the main thread, :261-299) and saving (synchronous on the Mac,
/// :156-188) are background jobs here, so <see cref="IsProcessing"/> also covers reading a stored action (it is not
/// unsaved work) and <see cref="IsSaving"/> covers a save; a save's outcome is <see cref="LastSave"/>,
/// <see cref="LastGridSave"/> or <see cref="LastSaveFailure"/> (the Mac's view keeps the failure, ImportWindow.swift:
/// 495-519). A newer load, re-split or stored read makes every older result stale (the Mac's generation counter,
/// :60-61); a save that finishes after a newer sheet replaced the one it saved updates only what the store holds.</para>
/// <para>Call every member on the UI thread. <see cref="Changed"/> is raised after every change, on the UI thread.</para>
/// </summary>
public sealed class ImportModel
{
    public const double ScaleMinimum = 0.3;
    public const double ScaleMaximum = 2.0;
    public const int FrameCountMinimum = 1;
    public const int FrameCountMaximum = 24;

    /// <summary>ImportModel.swift:12-14.</summary>
    public enum SaveResult
    {
        Saved,
        SavedNeedsWalk,
    }

    /// <summary>ImportWindow.swift:302-309.</summary>
    public enum SaveFailure
    {
        Failed,

        /// <summary>The library no longer lists the pet; nothing was written.</summary>
        PetGone,

        /// <summary>Another process held the library lock past the wait; nothing was written.</summary>
        Busy,
    }

    /// <summary>Runs <c>write</c> on the pet's writable store once the library confirms the pet still exists; throws
    /// when it does not (Swift <c>GuardedWrite</c>, ImportModel.swift:49-50). The window passes
    /// <see cref="PetLibraryModel.GuardedWrite"/>.</summary>
    public delegate void GuardedWrite(Action<PetStore> write);

    private static readonly IReadOnlySet<int> NoFrames = new HashSet<int>();
    private static readonly IReadOnlyDictionary<PetAction, IReadOnlySet<int>> NoMarks =
        new Dictionary<PetAction, IReadOnlySet<int>>();

    private readonly PetStore _store;
    private readonly GuardedWrite _guardedWrite;
    private readonly IImageFile _images;
    private readonly IImportWork _work;

    private PetAction _action = PetAction.Walk;
    private IReadOnlyList<RgbaImage> _frames = [];
    private IReadOnlySet<int> _excluded = NoFrames;
    private double _scale = 1;
    private RgbaImage? _source;
    private IReadOnlyList<RgbaImage>? _walkFrames;
    /// <summary>True when the frames came from a file loaded in this window rather than from the store.</summary>
    private bool _hasPendingFile;
    /// <summary>Where the sheet shown came from, for the count notice. A re-split of a stored sheet counts as fresh.</summary>
    private FrameCountNotice.Origin _origin = FrameCountNotice.Origin.Fresh;
    /// <summary>Bumped on every load, re-split and stored read, so a slow job cannot overwrite a newer one.</summary>
    private int _generation;
    /// <summary>Bumped on every read of what the store holds (imported actions, walk frames).</summary>
    private int _storeGeneration;
    /// <summary>The running job is a file or a re-split (unsaved work), not a stored read.</summary>
    private bool _processingFresh;
    /// <summary>The sheet on screen came from a file or a re-split and has not been saved since.</summary>
    private bool _sheetIsUnsaved;
    /// <summary>Frames left out as last stored or saved, per action, for <see cref="UnsavedChanges"/>.</summary>
    private IReadOnlyDictionary<PetAction, IReadOnlySet<int>> _savedMarks = NoMarks;
    /// <summary>The effective scale as last stored or saved for the action shown; null when nothing stored is shown.</summary>
    private double? _savedScale;

    /// <param name="store">The pet's store, for reading (<see cref="PetLibrary.Store"/>).</param>
    /// <param name="guardedWrite">Wraps every save (ImportModel.swift:69-75).</param>
    /// <param name="images">Reads the files the user chooses.</param>
    /// <param name="work">Runs the slow halves.</param>
    public ImportModel(PetStore store, GuardedWrite guardedWrite, IImageFile images, IImportWork work)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _guardedWrite = guardedWrite ?? throw new ArgumentNullException(nameof(guardedWrite));
        _images = images ?? throw new ArgumentNullException(nameof(images));
        _work = work ?? throw new ArgumentNullException(nameof(work));
        ShowStoredAction(withStoreState: true);
    }

    /// <summary>Something shown changed.</summary>
    public event Action? Changed;

    /// <summary>Called after a save was refused because the library no longer lists the pet (the Mac's
    /// <c>onPetGone</c>, ImportWindow.swift:500-502): the window reloads the strip.</summary>
    public Action? PetGone { get; set; }

    /// <summary>The action tab. Changing it shows what is stored for the new action, unless a file loaded in this
    /// window or a grid sheet is on screen (ImportModel.swift:20-22, 250-259); ask first when
    /// <see cref="ShowingAnotherActionNeedsConfirmation"/>.</summary>
    public PetAction SelectedAction
    {
        get => _action;
        set
        {
            if (value == _action)
            {
                return;
            }
            _action = value;
            ActionChanged();
            Raise();
        }
    }

    public IReadOnlyList<RgbaImage> Frames => _frames;

    public IReadOnlySet<int> Excluded => _excluded;

    /// <summary>The scale slider's value.</summary>
    public double Scale
    {
        get => _scale;
        set
        {
            if (value.Equals(_scale))
            {
                return;
            }
            _scale = value;
            Raise();
        }
    }

    public int? FrameCountHint { get; private set; }

    public LocalizedText? ErrorMessage { get; private set; }

    public int DetectedCount { get; private set; }

    /// <summary>A file, a re-split or a stored action is being read; the drop zone shows the spinner.</summary>
    public bool IsProcessing { get; private set; }

    public bool IsSaving { get; private set; }

    /// <summary>The file name, or "Saved sheet" in the language current when shown.</summary>
    public LocalizedText? SourceName { get; private set; }

    /// <summary>The whole sheet on screen (the Mac's <c>source</c> and <c>sourceImage</c>).</summary>
    public RgbaImage? SourceImage => _source;

    public IReadOnlySet<PetAction> ImportedActions { get; private set; } = new HashSet<PetAction>();

    public SpriteMetrics? FrameMetrics { get; private set; }

    /// <summary>First stored walk frame, drawn behind other actions so their size can be matched.</summary>
    public RgbaImage? WalkReference => _walkFrames?[0];

    public SpriteMetrics? WalkMetrics { get; private set; }

    public SaveResult? LastSave { get; private set; }

    public GridImportState? Grid { get; private set; }

    public GridSaveOutcome? LastGridSave { get; private set; }

    public SaveFailure? LastSaveFailure { get; private set; }

    // MARK: - Derived state (ImportModel.swift:79-120)

    public IReadOnlyList<int> KeptIndices => Enumerable.Range(0, _frames.Count).Where(index => !_excluded.Contains(index)).ToList();

    public bool CanSave
    {
        get
        {
            if (IsProcessing || IsSaving)
            {
                return false;
            }
            if (Grid is { } grid)
            {
                return grid.CanSaveAny;
            }
            return _source is not null && PetStore.KeepsEnoughFrames(_frames.Count, _excluded);
        }
    }

    public bool HasMismatch => _frames.Count > 0 && FrameCountNotice.Shows(_action, DetectedCount, _origin);

    public bool WalkIsImported => ImportedActions.Contains(PetAction.Walk);

    /// <summary>What dropping the window's current work would lose; the rule lives in <see cref="Core.UnsavedChanges"/>.</summary>
    public UnsavedChanges UnsavedChanges
    {
        get
        {
            var fresh = _sheetIsUnsaved || (IsProcessing && _processingFresh);
            if (Grid is { } grid)
            {
                return new UnsavedChanges(fresh, grid.AllExcluded, _savedMarks);
            }
            return new UnsavedChanges(fresh,
                _source is null ? NoMarks : new Dictionary<PetAction, IReadOnlySet<int>> { [_action] = _excluded },
                _savedMarks,
                _source is null ? null : ScaleEstimator.EffectiveScale(_action, _scale),
                _savedScale);
        }
    }

    /// <summary>Whether picking another action tab would replace what is on screen and lose unsaved work. A file loaded
    /// in this window and a grid sheet stay on screen across tabs.</summary>
    public bool ShowingAnotherActionNeedsConfirmation =>
        UnsavedChanges.NeedsConfirmationToShowAnotherAction(keepsSheet: Grid is not null || _hasPendingFile);

    /// <summary>Step 1 shows the large drop zone (empty, working or failed) instead of the loaded sheet row.</summary>
    public bool ShowsDropZone => _source is null || IsProcessing;

    public double SuggestedScale => ClampScale(ScaleEstimator.SuggestedScale(_action, _frames, _walkFrames));

    /// <summary>The count the frame stepper shows: the hint when set, otherwise what was detected. Setting it clamps to
    /// 1–24 and re-splits the sheet.</summary>
    public int StepperCount
    {
        get => FrameCountHint ?? DetectedCount;
        set
        {
            var clamped = Math.Clamp(value, FrameCountMinimum, FrameCountMaximum);
            if (clamped == StepperCount)
            {
                return;
            }
            FrameCountHint = clamped;
            if (!TryReprocess())
            {
                Raise();
            }
        }
    }

    // MARK: - Actions (ImportModel.swift:124-188)

    /// <summary>Leaves frame <paramref name="index"/> of the action shown out, or puts it back.</summary>
    public void Toggle(int index)
    {
        if (Grid is { } grid)
        {
            Grid = grid.Toggled(_action, index);
            LastGridSave = null;
            Raise();
            return;
        }
        if (index < 0 || index >= _frames.Count)
        {
            return;
        }
        var excluded = new HashSet<int>(_excluded);
        if (!excluded.Remove(index))
        {
            excluded.Add(index);
        }
        _excluded = excluded;
        LastSave = null;
        Raise();
    }

    public void ResetScale() => Scale = SuggestedScale;

    /// <summary>Reads the file and runs the pipeline off the UI thread.</summary>
    public void Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        SourceName = LocalizedText.Verbatim(Path.GetFileName(path));
        FrameCountHint = null;
        _hasPendingFile = true;
        _origin = FrameCountNotice.Origin.Fresh;
        var images = _images;
        Run(() => LoadedSheet.Load(path, images));
    }

    /// <summary>Re-splits the current source after the frame count hint changes.</summary>
    public void Reprocess() => TryReprocess();

    /// <summary>Encodes and writes the sheet off the UI thread, under the library's check that the pet still exists.
    /// Does nothing when <see cref="CanSave"/> is false.</summary>
    public void Save()
    {
        if (!CanSave)
        {
            return;
        }
        if (Grid is { } grid)
        {
            SaveGrid(grid);
            return;
        }
        SaveSingle();
    }

    // MARK: - Footer (ImportWindow.swift:423-480)

    /// <summary>The footer's status lines in <paramref name="language"/> (null: the current one), in the Mac's order.
    /// <paramref name="hiddenPetName"/> is the selected pet's name while it is not on the desktop.</summary>
    public IReadOnlyList<ImportStatusLine> StatusLines(string? hiddenPetName, string? language = null)
    {
        ImportStatusLine Line(L10n.Key key, ImportStatusSymbol symbol) => new(L10n.String(key, language), symbol);

        var hasFrames = _frames.Count > 0 && !IsProcessing;
        if (LastSaveFailure is { } failure)
        {
            return [Line(MessageKey(failure), ImportStatusSymbol.Warning)];
        }
        if (LastGridSave is { } outcome)
        {
            return GridLines(outcome, hiddenPetName, language);
        }
        if (Grid is { } grid && !IsProcessing)
        {
            return grid.CanSaveAny ? [] : [Line(L10n.Key.ImportNeedTwoFrames, ImportStatusSymbol.Attention)];
        }
        if (LastSave is { } saved)
        {
            return hiddenPetName is not null
                ? [new ImportStatusLine(L10n.Format(L10n.Key.ImportSavedHidden, language, hiddenPetName), ImportStatusSymbol.Success)]
                : [Line(saved == SaveResult.Saved ? L10n.Key.ImportSaved : L10n.Key.ImportSavedNeedsWalk, ImportStatusSymbol.Success)];
        }
        if (hasFrames && KeptIndices.Count < PetStore.MinimumKeptFrames)
        {
            return [Line(L10n.Key.ImportNeedTwoFrames, ImportStatusSymbol.Attention)];
        }
        if (hasFrames && _action != PetAction.Walk && !WalkIsImported)
        {
            return [Line(L10n.Key.ImportNeedsWalk, ImportStatusSymbol.Info)];
        }
        return [];
    }

    /// <summary>ImportWindow.swift:513-519.</summary>
    public static L10n.Key MessageKey(SaveFailure failure) => failure switch
    {
        SaveFailure.PetGone => L10n.Key.ImportPetGone,
        SaveFailure.Busy => L10n.Key.ImportLibraryBusy,
        _ => L10n.Key.ImportErrorSaveFailed,
    };

    /// <summary>Lines after a grid save: the actions saved, the ones skipped with why, then the ones kept from before
    /// (ImportWindow.swift:456-480).</summary>
    private List<ImportStatusLine> GridLines(GridSaveOutcome outcome, string? hiddenPetName, string? language)
    {
        string Names(IEnumerable<PetAction> actions) =>
            string.Join(", ", actions.Select(action => L10n.String(ImportText.TitleKey(action), language)));

        var lines = new List<ImportStatusLine>();
        if (outcome.Saved.Count > 0)
        {
            lines.Add(new(L10n.Format(L10n.Key.ImportGridSaved, language, Names(outcome.Saved)), ImportStatusSymbol.Success));
        }
        if (outcome.Skipped.Count > 0)
        {
            var names = string.Join(", ", outcome.Skipped.Select(skip =>
                $"{L10n.String(ImportText.TitleKey(skip.Action), language)} ({L10n.String(GridImportState.MessageKey(skip.Reason), language)})"));
            lines.Add(new(L10n.Format(L10n.Key.ImportGridSkipped, language, names), ImportStatusSymbol.Warning));
        }
        if (outcome.Kept.Count > 0)
        {
            lines.Add(new(L10n.Format(L10n.Key.ImportGridKeptFromBefore, language, Names(outcome.Kept)), ImportStatusSymbol.Info));
        }
        if (!WalkIsImported)
        {
            lines.Add(new(L10n.String(L10n.Key.ImportNeedsWalk, language), ImportStatusSymbol.Info));
        }
        if (outcome.Saved.Count > 0 && hiddenPetName is not null)
        {
            lines.Add(new(L10n.Format(L10n.Key.ImportPetHidden, language, hiddenPetName), ImportStatusSymbol.Hidden));
        }
        return lines;
    }

    // MARK: - Pipeline (ImportModel.swift:192-246)

    private bool TryReprocess()
    {
        if (_source is not { } source || Grid is not null)
        {
            return false;
        }
        var hint = FrameCountHint;
        _origin = FrameCountNotice.Origin.Fresh;
        Run(() => new LoadedSheet.Single(source, SpriteSheetProcessor.Process(source, hint)));
        return true;
    }

    private void Run(Func<LoadedSheet> job)
    {
        var current = ++_generation;
        IsProcessing = true;
        _processingFresh = true;
        ErrorMessage = null;
        LastSave = null;
        LastGridSave = null;
        LoadedSheet? result = null;
        _work.Run(() => result = job(), failure =>
        {
            if (current != _generation)
            {
                return;
            }
            IsProcessing = false;
            Apply(failure is null ? result : null, failure);
            Raise();
        });
        Raise();
    }

    private void Apply(LoadedSheet? result, Exception? failure)
    {
        LastSaveFailure = null;
        switch (result)
        {
            case LoadedSheet.Single single:
                _sheetIsUnsaved = true;
                Grid = null;
                _source = single.Image;
                DetectedCount = single.Sheet.DetectedCount;
                SetFrames(single.Sheet.Frames);
                _excluded = NoFrames;
                _scale = SuggestedScale;
                break;
            case LoadedSheet.Grid grid:
                // The single-action fields stay empty; GridImporter.Save picks each row's scale.
                SetFrames([]);
                _excluded = NoFrames;
                DetectedCount = 0;
                FrameCountHint = null;
                _scale = 1;
                _source = grid.Image;
                Grid = new GridImportState(grid.Rows);
                _sheetIsUnsaved = true;
                _savedMarks = NoMarks;
                _savedScale = null;
                break;
            default:
                _hasPendingFile = false;
                ClearSheet();
                ErrorMessage = Message(failure);
                break;
        }
    }

    private static LocalizedText Message(Exception? error) => error switch
    {
        SpriteSheetException { Error.Kind: SpriteSheetErrorKind.NoBackground } => LocalizedText.Key(L10n.Key.ImportErrorNoBackground),
        SpriteSheetException { Error.Kind: SpriteSheetErrorKind.NoFrames } => LocalizedText.Key(L10n.Key.ImportErrorNoFrames),
        SpriteSheetException { Error: { Kind: SpriteSheetErrorKind.RowCountMismatch } mismatch } =>
            LocalizedText.Key(L10n.Key.ImportErrorRowCount, new LocalizedText.Argument.Int(mismatch.Found),
                new LocalizedText.Argument.Int(mismatch.Expected)),
        _ => LocalizedText.Key(L10n.Key.ImportErrorUnreadable),
    };

    // MARK: - Saving (ImportModel.swift:156-188)

    private void SaveSingle()
    {
        var current = _generation;
        var (source, action, frames, excluded, hint) = (_source!, _action, _frames, _excluded, FrameCountHint);
        var scale = ScaleEstimator.EffectiveScale(action, _scale);
        var store = _store;
        var write = _guardedWrite;
        StoreState? state = null;
        var storeCurrent = ++_storeGeneration;
        IsSaving = true;
        _work.Run(() =>
        {
            // Encoding is the slow part; it runs before the library lock is taken.
            var encoded = PetStore.Encode(source, frames);
            write(writable => writable.SaveAction(action, encoded, excluded, scale, hint));
            state = ReadStoreState(store);
        }, failure =>
        {
            IsSaving = false;
            if (failure is not null || state is null)
            {
                Fail(failure);
                return;
            }
            _store.PostChanged();
            ApplyStoreState(state, storeCurrent);
            if (current == _generation)
            {
                _hasPendingFile = false;
                _sheetIsUnsaved = false;
                _savedMarks = new Dictionary<PetAction, IReadOnlySet<int>> { [action] = excluded };
                _savedScale = scale;
                LastSave = WalkIsImported ? SaveResult.Saved : SaveResult.SavedNeedsWalk;
                LastSaveFailure = null;
            }
            Raise();
        });
        Raise();
    }

    private void SaveGrid(GridImportState grid)
    {
        var current = _generation;
        var store = _store;
        var write = _guardedWrite;
        GridSaveOutcome? outcome = null;
        StoreState? state = null;
        var storeCurrent = ++_storeGeneration;
        IsSaving = true;
        _work.Run(() =>
        {
            // Encoding is the slow part; it runs before the library lock is taken.
            var prepared = grid.Prepare(store);
            write(writable => outcome = grid.Save(writable, prepared));
            state = ReadStoreState(store);
        }, failure =>
        {
            IsSaving = false;
            if (failure is not null || outcome is null || state is null)
            {
                Fail(failure);
                return;
            }
            if (outcome.Saved.Count > 0)
            {
                _store.PostChanged();
            }
            ApplyStoreState(state, storeCurrent);
            if (current == _generation)
            {
                if (outcome.Saved.Count > 0)
                {
                    _sheetIsUnsaved = false;
                    _savedMarks = grid.AllExcluded;
                }
                LastGridSave = outcome;
                LastSaveFailure = null;
            }
            Raise();
        });
        Raise();
    }

    /// <summary>ImportWindow.swift:495-509: the pet is gone, the library is busy, or anything else failed.</summary>
    private void Fail(Exception? error)
    {
        LastSaveFailure = error switch
        {
            PetLibraryException { Error.Kind: PetLibraryErrorKind.UnknownPet } => SaveFailure.PetGone,
            FileLockException { Kind: FileLockError.TimedOut } => SaveFailure.Busy,
            _ => SaveFailure.Failed,
        };
        Raise();
        if (LastSaveFailure == SaveFailure.PetGone)
        {
            PetGone?.Invoke();
        }
    }

    // MARK: - Store (ImportModel.swift:250-326)

    private void ActionChanged()
    {
        // In grid mode the action only picks which row is shown.
        if (Grid is not null)
        {
            return;
        }
        LastSave = null;
        if (_hasPendingFile)
        {
            _scale = SuggestedScale;
        }
        else
        {
            ShowStoredAction(withStoreState: false);
        }
    }

    /// <summary>Shows what is already saved for the action, so the selection can be changed without re-importing.
    /// The sheet on screen is cleared at once, so the old action's frames are never shown under the new tab.</summary>
    private void ShowStoredAction(bool withStoreState)
    {
        var current = ++_generation;
        var storeCurrent = withStoreState ? ++_storeGeneration : 0;
        ClearSheet();
        IsProcessing = true;
        _processingFresh = false;
        ErrorMessage = null;
        var store = _store;
        var action = _action;
        StoreState? state = null;
        StoredAction? stored = null;
        _work.Run(() =>
        {
            if (withStoreState)
            {
                state = ReadStoreState(store);
            }
            stored = ReadStored(store, action);
        }, _ =>
        {
            var changed = state is not null && ApplyStoreState(state, storeCurrent);
            if (current == _generation)
            {
                IsProcessing = false;
                ApplyStored(stored);
                changed = true;
            }
            if (changed)
            {
                Raise();
            }
        });
    }

    private void ApplyStored(StoredAction? stored)
    {
        if (stored is null)
        {
            ClearSheet();
            return;
        }
        var entry = stored.Entry;
        _source = stored.Source;
        _sheetIsUnsaved = false;
        SourceName = LocalizedText.Key(L10n.Key.ImportStoredSheet);
        FrameCountHint = entry.FrameCountHint;
        // Without a hint the frames are exactly what detection found; with one, detect again off the UI thread.
        DetectedCount = stored.Frames.Count;
        _origin = FrameCountNotice.Origin.Stored(entry.FrameCountHint);
        if (entry.FrameCountHint is not null)
        {
            RefreshDetectedCount(stored.Source);
        }
        SetFrames(stored.Frames);
        _excluded = entry.ExcludedFrames.Where(index => index >= 0 && index < stored.Frames.Count).ToHashSet();
        _savedMarks = new Dictionary<PetAction, IReadOnlySet<int>> { [_action] = _excluded };
        var storedScale = double.IsFinite(entry.Scale) ? ClampScale(entry.Scale) : SuggestedScale;
        _scale = ScaleEstimator.EffectiveScale(_action, storedScale);
        _savedScale = _scale;
    }

    private void RefreshDetectedCount(RgbaImage image)
    {
        var current = _generation;
        ProcessedSheet? sheet = null;
        _work.Run(() => sheet = SpriteSheetProcessor.Process(image), failure =>
        {
            if (failure is not null || sheet is null || current != _generation)
            {
                return;
            }
            DetectedCount = sheet.DetectedCount;
            Raise();
        });
    }

    /// <summary>Applies a read of what the store holds unless a newer read started since; true when applied.</summary>
    private bool ApplyStoreState(StoreState state, int storeCurrent)
    {
        if (storeCurrent != _storeGeneration)
        {
            return false;
        }
        ImportedActions = state.ImportedActions;
        _walkFrames = state.Walk.Count == 0 ? null : state.Walk;
        WalkMetrics = state.Walk.Count == 0 ? null : SpriteMetrics.Of([state.Walk[0]]);
        return true;
    }

    private void ClearSheet()
    {
        Grid = null;
        _sheetIsUnsaved = false;
        _savedMarks = NoMarks;
        _savedScale = null;
        _origin = FrameCountNotice.Origin.Fresh;
        _source = null;
        SourceName = null;
        SetFrames([]);
        _excluded = NoFrames;
        DetectedCount = 0;
        FrameCountHint = null;
        _scale = 1;
    }

    private void SetFrames(IReadOnlyList<RgbaImage> frames)
    {
        _frames = frames;
        FrameMetrics = SpriteMetrics.Of(frames);
    }

    private void Raise() => Changed?.Invoke();

    private static double ClampScale(double value) => Math.Clamp(value, ScaleMinimum, ScaleMaximum);

    /// <summary>What the store holds, read off the UI thread (ImportModel.swift:261-268); a part that cannot be read
    /// reads as absent, as the Mac's <c>try?</c> does.</summary>
    private static StoreState ReadStoreState(PetStore store)
    {
        var imported = new HashSet<PetAction>();
        try
        {
            foreach (var key in store.LoadManifest().Actions.Keys)
            {
                if (PetAction.TryParse(key, out var action))
                {
                    imported.Add(action);
                }
            }
        }
#pragma warning disable CA1031 // Swift `try?`: an unreadable manifest shows nothing imported.
        catch (Exception)
#pragma warning restore CA1031
        {
            imported.Clear();
        }
        IReadOnlyList<RgbaImage> walk;
        try
        {
            walk = store.LoadFrames(PetAction.Walk);
        }
#pragma warning disable CA1031 // Swift `try?`: unreadable walk frames read as none.
        catch (Exception)
#pragma warning restore CA1031
        {
            walk = [];
        }
        return new StoreState(imported, walk);
    }

    /// <summary>The stored action, or null when any part of it cannot be read (ImportModel.swift:275-281).</summary>
    private static StoredAction? ReadStored(PetStore store, PetAction action)
    {
        try
        {
            if (!store.LoadManifest().Actions.TryGetValue(action.RawValue, out var entry))
            {
                return null;
            }
            var frames = store.LoadAllFrames(action);
            return frames.Count == 0 ? null : new StoredAction(entry, frames, store.LoadSource(action));
        }
#pragma warning disable CA1031 // Swift `try?`: whatever cannot be read shows the empty drop zone.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    private sealed record StoreState(IReadOnlySet<PetAction> ImportedActions, IReadOnlyList<RgbaImage> Walk);

    private sealed record StoredAction(ActionManifest Entry, IReadOnlyList<RgbaImage> Frames, RgbaImage Source);
}
