using System.Security;
using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>Reads a pet for display (Swift <c>LoadedPet.load(from:)</c>).</summary>
public static class PetLoader
{
    /// <summary>Loads every action of the pet in <paramref name="store"/> into memory. Every frame is read whole and
    /// its file closed before this returns (<see cref="RgbaImage.Load"/> reads the bytes in one call), so nothing of
    /// the pet keeps a file open.</summary>
    /// <returns>Null when the pet cannot be shown: <c>pet.json</c> is corrupt, walk was never imported, walk has
    /// no frames, a walk frame is missing or unreadable, or no walk frame has an opaque pixel.</returns>
    /// <remarks>An optional action (anything but walk) that fails to read is skipped and listed in
    /// <see cref="LoadedPet.Skipped"/> with its error; the rest of the pet is shown. This deliberately differs from
    /// the Mac app, where any unreadable frame of any action fails the whole load and hides the pet. An action with no frames is skipped silently, as on the Mac. Only storage errors are caught
    /// (<see cref="PetStoreException"/>, <see cref="ImageError"/>, <see cref="IOException"/>,
    /// <see cref="UnauthorizedAccessException"/>, <see cref="SecurityException"/>); anything else is a bug and
    /// propagates.</remarks>
    /// <param name="store">The pet's read-only store (<see cref="PetLibrary.Store"/>).</param>
    /// <param name="onError">Told about each failure, for the log: the action that failed, or null for
    /// <c>pet.json</c> itself. Walk without an opaque pixel is reported as walk with an
    /// <see cref="InvalidDataException"/>.</param>
    public static LoadedPet? Load(PetStore store, Action<PetAction?, Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        PetManifest manifest;
        try
        {
            manifest = store.LoadManifest();
        }
        catch (Exception error) when (IsStorageError(error))
        {
            onError?.Invoke(null, error);
            return null;
        }
        if (!manifest.Actions.ContainsKey(PetAction.Walk.RawValue))
        {
            return null;
        }

        var actions = new Dictionary<PetAction, LoadedAction>();
        var skipped = new List<SkippedAction>();
        IReadOnlyList<RgbaImage> walkImages = [];
        foreach (var (key, entry) in manifest.Actions)
        {
            if (!PetAction.TryParse(key, out var action))
            {
                continue;
            }
            IReadOnlyList<RgbaImage> images;
            try
            {
                images = store.LoadFrames(action);
            }
            catch (Exception error) when (IsStorageError(error))
            {
                onError?.Invoke(action, error);
                if (action == PetAction.Walk)
                {
                    return null;
                }
                skipped.Add(new SkippedAction(action, error));
                continue;
            }
            if (images.Count == 0)
            {
                continue;
            }
            if (action == PetAction.Walk)
            {
                walkImages = images;
            }
            actions[action] = MakeAction(action, images, entry);
        }

        // Swift: heights of the walk frames' opaque bounds, > 0, sorted; element count / 2 (the upper median).
        var heights = walkImages.Select(image => image.OpaqueBounds()).OfType<PixelRect>()
            .Select(bounds => bounds.Height).Where(height => height > 0).Order().ToList();
        if (!actions.ContainsKey(PetAction.Walk) || heights.Count == 0)
        {
            onError?.Invoke(PetAction.Walk, new InvalidDataException("The walk action has no visible frame."));
            return null;
        }
        return new LoadedPet(IdOf(store), actions, heights[heights.Count / 2], skipped);
    }

    /// <summary>Swift <c>loadAction</c>: fps and scale fall back when not finite and positive, walk's scale is
    /// pinned to 1.0.</summary>
    internal static LoadedAction MakeAction(PetAction action, IReadOnlyList<RgbaImage> images, ActionManifest entry) =>
        new(images, new ActionTiming(images.Count, entry.PlaybackFps(action)), action.Loops,
            ScaleEstimator.EffectiveScale(action, entry.PlaybackScale));

    /// <summary>The store's folder name, which is the pet's library id.</summary>
    private static string IdOf(PetStore store) => Path.GetFileName(Path.TrimEndingDirectorySeparator(store.Root));

    private static bool IsStorageError(Exception error) =>
        error is PetStoreException or ImageError or IOException or UnauthorizedAccessException or SecurityException;
}
