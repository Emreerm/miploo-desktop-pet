namespace Miploo.Core.Tests;

/// <summary>Helpers shared by the ported Behavior*Tests (each Swift file repeats them as private methods).</summary>
internal static class BehaviorTestSupport
{
    /// <summary>Every action at its prompt frame count and default fps (Swift <c>timings(_:)</c>).</summary>
    public static Dictionary<PetAction, ActionTiming> Timings(IEnumerable<PetAction> actions) =>
        actions.ToDictionary(action => action, action => new ActionTiming(action.ExpectedFrameCount, action.DefaultFps));

    public static IReadOnlyList<PetAction> AllActions => PetAction.AllCases;

    public static IReadOnlyList<PetAction> AllExcept(PetAction excluded) =>
        PetAction.AllCases.Where(action => action != excluded).ToList();

    public static BehaviorEngine Engine(IEnumerable<PetAction> actions, double startX, ulong seed) =>
        new(Timings(actions), startX, new SplitMix64(seed));

    /// <summary>The Swift tests copy the engine struct (<c>var twin = e</c>) to compare two runs from the same
    /// state; the class port clones it, random source state included.</summary>
    public static BehaviorEngine Twin(BehaviorEngine engine) =>
        engine.Clone(((SplitMix64)engine.Random).Clone());
}

/// <summary>Stand-in for <c>SpeechTriggers.events(from:to:)</c> (unit U7, Task 8), limited to the events the
/// behaviour tests check, with <c>isDragging</c> false as in every behaviour test. Copied rule for rule from
/// Sources/ScreenPetCore/SpeechEvent.swift; replace with the real <c>SpeechTriggers</c> once U7 is ported.</summary>
internal static class SpeechTriggerProbe
{
    public enum Event
    {
        Petted,
        Landed,
        FellAsleep,
        Woke,
    }

    public readonly record struct Observation(BehaviorMode Mode, PetAction Action)
    {
        public static Observation Of(BehaviorSnapshot s) => new(s.Mode, s.Action);

        public bool IsSleeping => Mode == BehaviorMode.Routine && Action == PetAction.Sleep;
    }

    public static List<Event> Events(Observation? previous, Observation current)
    {
        var events = new List<Event>();
        if (previous is not { } before)
        {
            return events;
        }
        if (before.Mode != BehaviorMode.Petted && current.Mode == BehaviorMode.Petted)
        {
            events.Add(Event.Petted);
        }
        if (before.Mode == BehaviorMode.Falling && current.Mode != BehaviorMode.Falling)
        {
            events.Add(Event.Landed);
        }
        if (!before.IsSleeping && current.IsSleeping)
        {
            events.Add(Event.FellAsleep);
        }
        if (before.IsSleeping && current.Mode == BehaviorMode.Routine && current.Action != PetAction.Sleep)
        {
            events.Add(Event.Woke);
        }
        return events;
    }
}
