namespace Miploo.Core;

/// <summary>One pet's talk state. <c>now</c> is a monotonic time in seconds. A mutable Swift struct, so a class here.
/// Draws from the random source in the Swift order: the first ambient time in the constructor; per line the
/// probability roll, then the line, then the next ambient time.
/// <para>Not thread-safe: mutable state and no locking (the Swift value type was never shared). Create, step and
/// read it on one thread, the UI thread in the app.</para></summary>
public sealed class SpeechRules
{
    /// <summary>Least time between two of this pet's lines.</summary>
    public const double MinimumGap = 20;

    /// <summary>Quiet time after the pet's last line (or after construction) before an ambient line is due.</summary>
    public static ClosedRange AmbientRange => new(90, 240);

    private readonly IRandomSource _rng;
    private double? _lastSpoken;
    private string? _lastLine;
    private double _ambientAt;

    public SpeechRules(double now, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        _rng = rng;
        _ambientAt = now + rng.NextDouble(AmbientRange.Lower, AmbientRange.Upper);
    }

    /// <summary>The line to say for <paramref name="speechEvent"/> whatever the time of day, from the general pools
    /// (greetings unnamed), or null (probability, gap, same line twice in a row). Events that
    /// <see cref="SpeechEventExtensions"/>' <c>IgnoresGap</c> skip the gap; the no-repeat rule holds for every event. A
    /// returned line counts as spoken: it starts the gap and re-arms the ambient timer. A refused roll changes nothing.
    /// </summary>
    public string? Line(SpeechEvent speechEvent, double now, string language) =>
        Line(speechEvent, now, SpeechLines.Lines(speechEvent, language));

    /// <summary>As <see cref="Line(SpeechEvent, double, string)"/> with the time of day. A non-null
    /// <paramref name="pool"/> replaces the event's own lines (an encounter passes the one line of its exchange for
    /// <c>Greeting</c> and <c>GreetingReply</c>); null picks the lines for the event at <paramref name="hour"/>.</summary>
    public string? Line(SpeechEvent speechEvent, double now, string language, long hour, bool isFirstReturnToday,
        IReadOnlyList<string>? pool) =>
        Line(speechEvent, now, pool ?? SpeechLines.Lines(speechEvent, language, hour, isFirstReturnToday));

    private string? Line(SpeechEvent speechEvent, double now, IReadOnlyList<string> pool)
    {
        if (!speechEvent.IgnoresGap && _lastSpoken is { } last && now - last < MinimumGap)
        {
            return null;
        }
        if (!(_rng.NextDoubleBelow(1) < speechEvent.Probability))
        {
            return null;
        }
        var fresh = pool.Where(line => line != _lastLine).ToList();
        if (fresh.Count == 0)
        {
            return null; // Swift randomElement on an empty array draws nothing
        }
        var chosen = fresh[_rng.NextIndex(fresh.Count)];
        _lastSpoken = now;
        _lastLine = chosen;
        _ambientAt = now + _rng.NextDouble(AmbientRange.Lower, AmbientRange.Upper);
        return chosen;
    }

    /// <summary>True when the ambient timer has run out and <paramref name="observation"/> is idle or sit in routine
    /// mode, not dragging.</summary>
    public bool AmbientDue(double now, SpeechObservation observation)
    {
        if (!(now >= _ambientAt) || observation.Mode != BehaviorMode.Routine || observation.IsDragging)
        {
            return false;
        }
        return observation.Action is PetAction.Idle or PetAction.Sit;
    }
}
