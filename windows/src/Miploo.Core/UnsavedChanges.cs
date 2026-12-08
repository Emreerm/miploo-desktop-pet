namespace Miploo.Core;

/// <summary>What the import window would lose if it dropped what is on screen: a sheet loaded from a file (or
/// re-split) and not saved since, frame marks that differ from what is stored, or a changed scale. Switching pets,
/// loading another file and closing the window ask first when <see cref="NeedsConfirmation"/>.</summary>
/// <remarks>Swift's <c>Loss</c> enum is <see cref="LossKind"/> here, because C# cannot name a nested type and a
/// property alike. The mark dictionaries are copied, so the caller's collections never change this value.</remarks>
public sealed class UnsavedChanges : IEquatable<UnsavedChanges>
{
    public enum LossKind
    {
        /// <summary>A loaded sheet that has not been saved, with whatever marks it has.</summary>
        Image,

        /// <summary>Which frames are left out differs from what is saved.</summary>
        FrameMarks,

        /// <summary>Only the scale differs from what is saved.</summary>
        Scale,
    }

    /// <summary>Scales closer than this count as the same; the window shows two decimals.</summary>
    public const double ScaleTolerance = 0.005;

    private static readonly IReadOnlyDictionary<PetAction, IReadOnlySet<int>> NoMarks =
        new Dictionary<PetAction, IReadOnlySet<int>>();

    public UnsavedChanges(bool hasFreshImage = false, IReadOnlyDictionary<PetAction, IReadOnlySet<int>>? marks = null,
                          IReadOnlyDictionary<PetAction, IReadOnlySet<int>>? savedMarks = null, double? scale = null,
                          double? savedScale = null)
    {
        HasFreshImage = hasFreshImage;
        Marks = Copy(marks);
        SavedMarks = Copy(savedMarks);
        Scale = scale;
        SavedScale = savedScale;
    }

    /// <summary>A sheet on screen that came from a file or a re-split and has not been saved since.</summary>
    public bool HasFreshImage { get; }

    /// <summary>Frames left out now, per action (one action for a single sheet, every row for a grid).</summary>
    public IReadOnlyDictionary<PetAction, IReadOnlySet<int>> Marks { get; }

    /// <summary>Frames left out as last stored or saved, per action.</summary>
    public IReadOnlyDictionary<PetAction, IReadOnlySet<int>> SavedMarks { get; }

    /// <summary>The effective scale on screen and as stored, for a stored single action; null otherwise.</summary>
    public double? Scale { get; }

    public double? SavedScale { get; }

    /// <summary>An action without marks counts the same as an action not listed.</summary>
    public LossKind? Loss
    {
        get
        {
            if (HasFreshImage)
            {
                return LossKind.Image;
            }
            if (!SameMarks(WithoutEmpty(Marks), WithoutEmpty(SavedMarks)))
            {
                return LossKind.FrameMarks;
            }
            if (Scale is { } scale && SavedScale is { } saved && Math.Abs(scale - saved) >= ScaleTolerance)
            {
                return LossKind.Scale;
            }
            return null;
        }
    }

    public bool NeedsConfirmation => Loss is not null;

    /// <summary>Showing another action tab replaces what is on screen with that action's stored sheet, unless the
    /// window keeps the sheet across tabs (<paramref name="keepsSheet"/>: a file loaded in this window, or a grid
    /// sheet).</summary>
    public bool NeedsConfirmationToShowAnotherAction(bool keepsSheet) => !keepsSheet && NeedsConfirmation;

    /// <summary>Every field equal, sets compared by content; scales compare as Swift's <c>Double ==</c> (NaN is
    /// never equal).</summary>
    public bool Equals(UnsavedChanges? other) =>
        other is not null && HasFreshImage == other.HasFreshImage && SameMarks(Marks, other.Marks)
        && SameMarks(SavedMarks, other.SavedMarks) && SameScale(Scale, other.Scale) && SameScale(SavedScale, other.SavedScale);

    public override bool Equals(object? obj) => Equals(obj as UnsavedChanges);

    public override int GetHashCode() => HashCode.Combine(HasFreshImage, Marks.Count, SavedMarks.Count, Scale, SavedScale);

    private static bool SameScale(double? first, double? second) =>
        first is null ? second is null : second is not null && first.Value == second.Value;

    private static IReadOnlyDictionary<PetAction, IReadOnlySet<int>> Copy(IReadOnlyDictionary<PetAction, IReadOnlySet<int>>? marks) =>
        marks is null
            ? NoMarks
            : marks.ToDictionary(pair => pair.Key, pair => (IReadOnlySet<int>)pair.Value.ToHashSet());

    private static Dictionary<PetAction, IReadOnlySet<int>> WithoutEmpty(IReadOnlyDictionary<PetAction, IReadOnlySet<int>> marks) =>
        marks.Where(pair => pair.Value.Count > 0).ToDictionary(pair => pair.Key, pair => pair.Value);

    private static bool SameMarks(IReadOnlyDictionary<PetAction, IReadOnlySet<int>> first,
                                  IReadOnlyDictionary<PetAction, IReadOnlySet<int>> second) =>
        first.Count == second.Count
        && first.All(pair => second.TryGetValue(pair.Key, out var other) && pair.Value.SetEquals(other));
}
