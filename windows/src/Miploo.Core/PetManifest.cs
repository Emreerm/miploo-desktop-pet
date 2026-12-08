using System.Collections.ObjectModel;

namespace Miploo.Core;

/// <summary>One action's entry in <c>pet.json</c>. Immutable; equality compares every field (Swift
/// <c>Equatable</c>), including the excluded frames element by element.</summary>
public sealed record ActionManifest
{
    private readonly int[] _excludedFrames = [];

    public ActionManifest(int frameCount, IReadOnlyList<int> excludedFrames, double scale, double fps,
                          int? frameCountHint)
    {
        FrameCount = frameCount;
        ExcludedFrames = excludedFrames;
        Scale = scale;
        Fps = fps;
        FrameCountHint = frameCountHint;
    }

    public int FrameCount { get; init; }

    /// <summary>0-based frame indices hidden from playback, sorted ascending. Always a private copy.</summary>
    public IReadOnlyList<int> ExcludedFrames
    {
        get => _excludedFrames;
        init => _excludedFrames = (value ?? throw new ArgumentNullException(nameof(value))).ToArray();
    }

    public double Scale { get; init; }

    public double Fps { get; init; }

    /// <summary>Omitted from the file when null; <c>PetAction.GridFrameCount</c> marks an action cut from a grid sheet.</summary>
    public int? FrameCountHint { get; init; }

    /// <summary>The scale to draw with: the stored one when finite and positive, else 1 (the Mac app's
    /// <c>LoadedPet</c> fallback).</summary>
    public double PlaybackScale => double.IsFinite(Scale) && Scale > 0 ? Scale : 1;

    /// <summary>The frame rate to play at: the stored one when finite and positive, else the action's default
    /// (the Mac app's <c>LoadedPet</c> fallback).</summary>
    public double PlaybackFps(PetAction action) => double.IsFinite(Fps) && Fps > 0 ? Fps : action.DefaultFps;

    public bool Equals(ActionManifest? other) =>
        other is not null
        && FrameCount == other.FrameCount
        && ExcludedFrames.SequenceEqual(other.ExcludedFrames)
        && Scale.Equals(other.Scale)
        && Fps.Equals(other.Fps)
        && FrameCountHint == other.FrameCountHint;

    public override int GetHashCode() => HashCode.Combine(FrameCount, ExcludedFrames.Count, Scale, Fps, FrameCountHint);
}

/// <summary>The whole <c>pet.json</c>. Immutable: <see cref="SettingAction"/> and <see cref="RemovingAction"/> return
/// new manifests.</summary>
public sealed class PetManifest : IEquatable<PetManifest>
{
    public const int CurrentVersion = 1;

    public PetManifest(int version = CurrentVersion, IReadOnlyDictionary<string, ActionManifest>? actions = null)
    {
        Version = version;
        var copy = new Dictionary<string, ActionManifest>(StringComparer.Ordinal);
        foreach (var (key, entry) in actions ?? new Dictionary<string, ActionManifest>())
        {
            ArgumentNullException.ThrowIfNull(entry);
            copy[key] = entry;
        }
        Actions = new ReadOnlyDictionary<string, ActionManifest>(copy);
    }

    public int Version { get; }

    /// <summary>Keyed by <c>PetAction.RawValue</c>. As in Swift, a key that names no known action is kept (and
    /// written back on the next save); callers look actions up by their raw value and so skip it.</summary>
    public IReadOnlyDictionary<string, ActionManifest> Actions { get; }

    public PetManifest SettingAction(string key, ActionManifest entry)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(entry);
        var actions = new Dictionary<string, ActionManifest>(Actions, StringComparer.Ordinal) { [key] = entry };
        return new PetManifest(Version, actions);
    }

    public PetManifest RemovingAction(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var actions = new Dictionary<string, ActionManifest>(Actions, StringComparer.Ordinal);
        actions.Remove(key);
        return new PetManifest(Version, actions);
    }

    public bool Equals(PetManifest? other) =>
        other is not null
        && Version == other.Version
        && Actions.Count == other.Actions.Count
        && Actions.All(pair => other.Actions.TryGetValue(pair.Key, out var entry) && pair.Value.Equals(entry));

    public override bool Equals(object? obj) => Equals(obj as PetManifest);

    public override int GetHashCode() => HashCode.Combine(Version, Actions.Count);
}
