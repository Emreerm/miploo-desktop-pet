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
