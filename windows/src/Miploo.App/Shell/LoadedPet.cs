using Miploo.Core;
using SpriteRect = Miploo.Core.PixelRect;

namespace Miploo.App.Shell;

/// <summary>Every frame of one action, facing right and mirrored for facing left, fully decoded in memory (Swift
/// <c>LoadedAction</c>). Holds no file handle and nothing decoded lazily: on Windows a folder cannot be renamed
/// while a file inside it is open, and saves and removals rename pet folders.</summary>
/// <remarks>Immutable by convention: the <see cref="RgbaImage"/> buffers are shared, never written.
/// <see cref="Clone"/> an image before changing it.</remarks>
public sealed class LoadedAction
{
    /// <summary>Measures <paramref name="frames"/> (at least one; frames share one canvas, the first one's size is
    /// the action's) and builds the mirrored frames.</summary>
    /// <exception cref="ArgumentException"><paramref name="frames"/> is empty.</exception>
    internal LoadedAction(IReadOnlyList<RgbaImage> frames, ActionTiming timing, bool loops, double scale)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (frames.Count == 0)
        {
            throw new ArgumentException("An action needs at least one frame.", nameof(frames));
        }
        Frames = frames.ToArray();
        Flipped = Frames.Select(frame => frame.FlippedHorizontally()).ToArray();
        OpaqueBounds = Frames.Select(frame => frame.OpaqueBounds()).ToArray();
        FlippedOpaqueBounds = Flipped.Select(frame => frame.OpaqueBounds()).ToArray();
        DrawnBounds = Frames.Select(MeasureDrawnBounds).ToArray();
        FlippedDrawnBounds = Flipped.Select(MeasureDrawnBounds).ToArray();
        Timing = timing;
        Loops = loops;
        Scale = scale;
        PixelWidth = Frames[0].Width;
        PixelHeight = Frames[0].Height;
        BottomInset = MeasureBottomInset(Frames, OpaqueBounds);
        UnionOpaque = Union(OpaqueBounds);
    }

    /// <summary>The frames in playback order (excluded frames already left out), facing right.</summary>
    public IReadOnlyList<RgbaImage> Frames { get; }

    /// <summary><see cref="Frames"/> mirrored, for facing left.</summary>
    public IReadOnlyList<RgbaImage> Flipped { get; }

    /// <summary>Opaque bounds (alpha &gt;= 128, top-left origin, pixels) of each frame; null for an empty frame.</summary>
    public IReadOnlyList<SpriteRect?> OpaqueBounds { get; }

    /// <summary>Opaque bounds of each mirrored frame.</summary>
    public IReadOnlyList<SpriteRect?> FlippedOpaqueBounds { get; }

    /// <summary>Bounds of every pixel with alpha &gt; 0 (anything drawn at all, top-left origin, pixels) of each frame;
    /// null for a fully transparent frame. Wider than <see cref="OpaqueBounds"/> when the sprite has soft edges: a
    /// window region that clips drawing must cover these, while hit testing keeps the opaque bounds.</summary>
    public IReadOnlyList<SpriteRect?> DrawnBounds { get; }

    /// <summary><see cref="DrawnBounds"/> of each mirrored frame.</summary>
    public IReadOnlyList<SpriteRect?> FlippedDrawnBounds { get; }

    public ActionTiming Timing { get; }

    public bool Loops { get; }

    /// <summary>Draw scale relative to walk (walk is always 1.0).</summary>
    public double Scale { get; }

    /// <summary>Canvas width of the action, from its first frame.</summary>
    public int PixelWidth { get; }

    /// <summary>Canvas height of the action, from its first frame.</summary>
    public int PixelHeight { get; }

    /// <summary>Transparent rows under the lowest opaque pixel across all frames, so the pet stands exactly on the
    /// floor; 0 when no frame has an opaque pixel.</summary>
    public int BottomInset { get; }

    /// <summary>The union of the facing-right <see cref="OpaqueBounds"/> (top-left origin); null when every frame is
    /// empty.</summary>
    public SpriteRect? UnionOpaque { get; }

    /// <summary>Swift: <c>bottomInset = min(image.height - bounds.y - bounds.height)</c> over frames with opaque
    /// pixels, <c>.max</c> (none) becoming 0. Each frame's own height is used, as in Swift.</summary>
    private static int MeasureBottomInset(IReadOnlyList<RgbaImage> frames, IReadOnlyList<SpriteRect?> bounds)
    {
        var inset = int.MaxValue;
        for (var index = 0; index < frames.Count; index++)
        {
            if (bounds[index] is { } opaque)
            {
                inset = Math.Min(inset, frames[index].Height - opaque.Y - opaque.Height);
            }
        }
        return inset == int.MaxValue ? 0 : inset;
    }

    /// <summary>Bounds of the pixels with alpha &gt; 0, or null when there are none.</summary>
    private static SpriteRect? MeasureDrawnBounds(RgbaImage image)
    {
        int minX = image.Width, minY = image.Height, maxX = -1, maxY = -1;
        var pixels = image.Pixels;
        for (var y = 0; y < image.Height; y++)
        {
            var row = y * image.Width * 4;
            for (var x = 0; x < image.Width; x++)
            {
                if (pixels[row + x * 4 + 3] == 0)
                {
                    continue;
                }
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        }
        return maxX < 0 ? null : new SpriteRect(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    private static SpriteRect? Union(IReadOnlyList<SpriteRect?> bounds)
    {
        SpriteRect? union = null;
        foreach (var rect in bounds)
        {
            if (rect is not { } next)
            {
                continue;
            }
            if (union is not { } current)
            {
                union = next;
                continue;
            }
            var minX = Math.Min(current.X, next.X);
            var minY = Math.Min(current.Y, next.Y);
            var maxX = Math.Max(current.X + current.Width, next.X + next.Width);
            var maxY = Math.Max(current.Y + current.Height, next.Y + next.Height);
            union = new SpriteRect(minX, minY, maxX - minX, maxY - minY);
        }
        return union;
    }
}

/// <summary>An optional action that is in <c>pet.json</c> but could not be read, so the pet is shown without it.
/// <paramref name="Reason"/> is the storage error (<see cref="PetStoreException"/> <c>MissingFrame</c>,
/// <see cref="ImageError"/>, <see cref="IOException"/>, ...), for the log and, later, the import window.</summary>
public sealed record SkippedAction(PetAction Action, Exception Reason);

/// <summary>The whole pet as the window needs it (Swift <c>LoadedPet</c>), plus its library id and the optional
/// actions that were skipped because they could not be read.</summary>
public sealed class LoadedPet
{
    internal LoadedPet(string id, IReadOnlyDictionary<PetAction, LoadedAction> actions, double walkContentHeight,
                       IReadOnlyList<SkippedAction>? skipped = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(actions);
        Id = id;
        Actions = new Dictionary<PetAction, LoadedAction>(actions);
        WalkContentHeight = walkContentHeight;
        Skipped = skipped?.ToArray() ?? [];
    }

    /// <summary>Optional actions listed in <c>pet.json</c> whose frames could not be read, in manifest order. The pet
    /// behaves as if they did not exist (the engine's usual fallbacks). Empty when everything loaded. This is a
    /// Windows improvement: the Mac app hides the whole pet when any action fails to read.</summary>
    public IReadOnlyList<SkippedAction> Skipped { get; }

    /// <summary>The pet's library id (its folder name).</summary>
    public string Id { get; }

    /// <summary>Every action that loaded; always contains <see cref="PetAction.Walk"/> for a pet from
    /// <see cref="PetLoader"/>.</summary>
    public IReadOnlyDictionary<PetAction, LoadedAction> Actions { get; }

    /// <summary>Median opaque height of the walk frames, in pixels (upper median for an even count); the size setting
    /// maps it to points.</summary>
    public double WalkContentHeight { get; }

    /// <summary>The timings the behaviour engine needs (Swift <c>timings</c>).</summary>
    public IReadOnlyDictionary<PetAction, ActionTiming> Timings =>
        Actions.ToDictionary(pair => pair.Key, pair => pair.Value.Timing);
}
