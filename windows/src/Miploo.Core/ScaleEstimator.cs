namespace Miploo.Core;

/// <summary>Suggests a per-action draw scale so every action appears at a size consistent with <c>walk</c>.</summary>
public static class ScaleEstimator
{
    /// <summary><c>walkMedianContentHeight / actionMedianContentHeight * ratio(action)</c>. Fall is matched by area
    /// instead, <c>sqrt(walkMedianContentArea / fallMedianContentArea)</c>, because its spread pose has no height
    /// comparable to walking. Returns 1.0 for <c>walk</c> itself and whenever either set of frames has no opaque
    /// content.</summary>
    public static double SuggestedScale(PetAction action, IReadOnlyList<RgbaImage> frames,
                                        IReadOnlyList<RgbaImage>? walkFrames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (action == PetAction.Walk || walkFrames is null)
        {
            return 1.0;
        }
        if (action == PetAction.Fall)
        {
            if (Median(walkFrames, Area) is not { } walkArea || Median(frames, Area) is not { } fallArea)
            {
                return 1.0;
            }
            return Math.Sqrt(walkArea / fallArea);
        }
        if (Median(walkFrames, Height) is not { } walkHeight || Median(frames, Height) is not { } actionHeight)
        {
            return 1.0;
        }
        return walkHeight / actionHeight * Ratio(action);
    }

    /// <summary>The scale actually stored for an action. Walk is pinned to 1.0: it defines the pet's size,
    /// and overall size belongs to the Pet Size setting.</summary>
    public static double EffectiveScale(PetAction action, double requested) =>
        action == PetAction.Walk ? 1.0 : requested;

    private static double Ratio(PetAction action) => action switch
    {
        PetAction.Idle or PetAction.Walk or PetAction.Fall => 1.0,
        PetAction.Run => 0.95,
        PetAction.Stretch => 0.9,
        PetAction.Sit or PetAction.Petted => 1.15,
        PetAction.Sleep => 0.55,
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown pet action."),
    };

    private static long Height(PixelRect rect) => rect.Height;

    private static long Area(PixelRect rect) => (long)rect.Width * rect.Height;

    /// <summary>Median of <paramref name="measure"/> over the frames' opaque bounds, ignoring fully transparent
    /// frames; null when none have content. An even count gives the mean of the two middle values.</summary>
    private static double? Median(IReadOnlyList<RgbaImage> frames, Func<PixelRect, long> measure)
    {
        var values = frames
            .Select(frame => frame.OpaqueBounds())
            .Where(bounds => bounds is not null)
            .Select(bounds => measure(bounds!.Value))
            .Where(value => value > 0)
            .Order()
            .ToArray();
        if (values.Length == 0)
        {
            return null;
        }
        var mid = values.Length / 2;
        if (values.Length % 2 == 0)
        {
            return ((double)values[mid - 1] + values[mid]) / 2;
        }
        return values[mid];
    }
}
