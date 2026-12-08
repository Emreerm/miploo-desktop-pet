namespace Miploo.Core;

/// <summary>A moment a pet may comment on with a speech bubble. Raw values (<c>RawValue</c>) are the Swift case
/// names; declaration order is the Swift <c>allCases</c> order.</summary>
public enum SpeechEvent
{
    Petted,
    PickedUp,
    Landed,
    FellAsleep,
    Woke,
    Ambient,

    /// <summary>The user came back after being away; one pet says it, once per return.</summary>
    WelcomedBack,

    /// <summary>One pet greets another it met; the other answers with <see cref="GreetingReply"/>.</summary>
    Greeting,
    GreetingReply,
}

public static class SpeechEventExtensions
{
    private static readonly SpeechEvent[] AllCasesArray =
    [
        SpeechEvent.Petted, SpeechEvent.PickedUp, SpeechEvent.Landed, SpeechEvent.FellAsleep, SpeechEvent.Woke,
        SpeechEvent.Ambient, SpeechEvent.WelcomedBack, SpeechEvent.Greeting, SpeechEvent.GreetingReply,
    ];

    extension(SpeechEvent)
    {
        /// <summary>Every event in declaration order (Swift <c>allCases</c>).</summary>
        public static IReadOnlyList<SpeechEvent> AllCases => AllCasesArray;

        /// <summary>Swift <c>SpeechEvent(rawValue:)</c>: exact, case-sensitive match of the raw value.</summary>
        public static bool TryParse(string? rawValue, out SpeechEvent speechEvent)
        {
            foreach (var candidate in AllCasesArray)
            {
                if (string.Equals(candidate.RawValue, rawValue, StringComparison.Ordinal))
                {
                    speechEvent = candidate;
                    return true;
                }
            }
            speechEvent = default;
            return false;
        }
    }

    extension(SpeechEvent speechEvent)
    {
        /// <summary>The Swift raw value (<c>petted</c>, <c>pickedUp</c>, … <c>greetingReply</c>).</summary>
        public string RawValue => speechEvent switch
        {
            SpeechEvent.Petted => "petted",
            SpeechEvent.PickedUp => "pickedUp",
            SpeechEvent.Landed => "landed",
            SpeechEvent.FellAsleep => "fellAsleep",
            SpeechEvent.Woke => "woke",
            SpeechEvent.Ambient => "ambient",
            SpeechEvent.WelcomedBack => "welcomedBack",
            SpeechEvent.Greeting => "greeting",
            SpeechEvent.GreetingReply => "greetingReply",
            _ => throw new ArgumentOutOfRangeException(nameof(speechEvent), speechEvent, "Unknown speech event."),
        };

        /// <summary>Petting, lifting and landing: the owner's own touch. These always speak, ignore the per-pet gap,
        /// replace the pet's own bubble and take the floor from another pet.</summary>
        public bool IsInteractive => speechEvent is SpeechEvent.Petted or SpeechEvent.PickedUp or SpeechEvent.Landed;

        /// <summary>Speaks even within the per-pet gap: the interactive events, the welcome and the greetings. Only
        /// interactive events also take the floor from another pet.</summary>
        public bool IgnoresGap => speechEvent is not (SpeechEvent.FellAsleep or SpeechEvent.Woke or SpeechEvent.Ambient);

        /// <summary>Chance that the event produces a line; <c>Ambient</c> is driven by its own timer instead.</summary>
        internal double Probability => speechEvent switch
        {
            SpeechEvent.Woke => 0.7,
            SpeechEvent.FellAsleep => 0.6,
            _ => 1.0,
        };
    }
}

/// <summary>What the controller observed this tick.</summary>
public readonly record struct SpeechObservation(BehaviorMode Mode, PetAction Action, bool IsDragging)
{
    /// <summary>Asleep in routine mode and not held.</summary>
    internal bool IsSleeping => Mode == BehaviorMode.Routine && Action == PetAction.Sleep && !IsDragging;
}

public static class SpeechTriggers
{
    /// <summary>Events implied by going from <paramref name="previous"/> to <paramref name="current"/> (null previous:
    /// none). petted: mode becomes petted. pickedUp: dragging starts. landed: mode leaves falling. fellAsleep: action
    /// becomes sleep in routine mode. woke: action leaves sleep in routine mode (not when the pet was picked up or
    /// petted out of it). A drag on either side suppresses landed, fellAsleep and woke: a caught pet did not land, and
    /// a pet set down after a drag did not wake on its own.</summary>
    public static IReadOnlyList<SpeechEvent> Events(SpeechObservation? previous, SpeechObservation current)
    {
        if (previous is not { } before)
        {
            return [];
        }
        var events = new List<SpeechEvent>();
        if (before.Mode != BehaviorMode.Petted && current.Mode == BehaviorMode.Petted)
        {
            events.Add(SpeechEvent.Petted);
        }
        if (!before.IsDragging && current.IsDragging)
        {
            events.Add(SpeechEvent.PickedUp);
        }
        var undragged = !before.IsDragging && !current.IsDragging;
        if (undragged && before.Mode == BehaviorMode.Falling && current.Mode != BehaviorMode.Falling)
        {
            events.Add(SpeechEvent.Landed);
        }
        if (undragged && !before.IsSleeping && current.IsSleeping)
        {
            events.Add(SpeechEvent.FellAsleep);
        }
        if (undragged && before.IsSleeping && current.Mode == BehaviorMode.Routine && current.Action != PetAction.Sleep)
        {
            events.Add(SpeechEvent.Woke);
        }
        return events;
    }
}

/// <summary>One bubble at a time across pets. A mutable Swift struct, so a class here; the app keeps one.
/// <para>Not thread-safe: mutable state and no locking (the Swift value type was never shared). Create, step and
/// read it on one thread, the UI thread in the app; every pet claims through it on that thread.</para></summary>
public sealed class SpeechArbiter
{
    private string? _holder;
    private double _until;

    /// <summary>Grants the bubble to <paramref name="pet"/> until <paramref name="until"/> when nobody else holds an
    /// unexpired claim. The holder may claim again to extend its own claim.</summary>
    public bool Claim(string pet, double now, double until)
    {
        if (_holder is not null && _holder != pet && now < _until)
        {
            return false;
        }
        _holder = pet;
        _until = until;
        return true;
    }

    /// <summary>Grants the bubble to <paramref name="pet"/> until <paramref name="until"/> whoever holds it: an
    /// interactive event takes the floor. The previous holder finds out through <see cref="Holds"/> and closes its
    /// bubble.</summary>
    public void Take(string pet, double until)
    {
        _holder = pet;
        _until = until;
    }

    /// <summary>True while <paramref name="pet"/> holds an unexpired claim.</summary>
    public bool Holds(string pet, double now) => _holder == pet && now < _until;

    /// <summary>Frees the bubble if <paramref name="pet"/> holds it; does nothing otherwise.</summary>
    public void Release(string pet)
    {
        if (_holder != pet)
        {
            return;
        }
        _holder = null;
        _until = 0;
    }
}
