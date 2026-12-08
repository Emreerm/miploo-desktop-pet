namespace Miploo.Core;

/// <summary>A closed range of seconds, Swift <c>ClosedRange&lt;Double&gt;</c> (<c>Lower...Upper</c>).</summary>
public readonly record struct ClosedRange(double Lower, double Upper);

/// <summary>How a <see cref="StepLength"/> is measured.</summary>
public enum StepLengthKind
{
    /// <summary>A random duration in seconds drawn from <see cref="StepLength.Range"/>.</summary>
    Seconds,

    /// <summary>One playthrough of the action's frames at its fps.</summary>
    Playthrough,
}

/// <summary>How long one routine step lasts (Swift <c>enum StepLength { seconds(ClosedRange), playthrough }</c>).</summary>
public readonly record struct StepLength
{
    private StepLength(StepLengthKind kind, ClosedRange range)
    {
        Kind = kind;
        Range = range;
    }

    public StepLengthKind Kind { get; }

    /// <summary>The range to draw from; only meaningful for <see cref="StepLengthKind.Seconds"/>.</summary>
    public ClosedRange Range { get; }

    /// <summary>A random duration in seconds drawn from <paramref name="range"/>.</summary>
    public static StepLength Seconds(ClosedRange range) => new(StepLengthKind.Seconds, range);

    /// <summary>A random duration in seconds drawn from <c>lower...upper</c>.</summary>
    public static StepLength Seconds(double lower, double upper) => Seconds(new ClosedRange(lower, upper));

    /// <summary>One playthrough of the action's frames at its fps.</summary>
    public static StepLength Playthrough { get; } = new(StepLengthKind.Playthrough, default);
}

/// <summary>One action inside a routine.</summary>
public readonly record struct RoutineStep(PetAction Action, StepLength Length);

/// <summary>A meaningful sequence of actions the pet plays from start to end. Every routine ends standing (idle),
/// so the next one never starts moving from another pose. Declaration order is the Swift <c>allCases</c> order,
/// which the weighted pick walks.</summary>
public enum Routine
{
    Stroll,
    LookAround,
    Rest,
    Nap,
    Sprint,
}

public static class RoutineExtensions
{
    private static readonly Routine[] AllCasesArray =
        [Routine.Stroll, Routine.LookAround, Routine.Rest, Routine.Nap, Routine.Sprint];

    private static readonly RoutineStep[] StrollSteps =
    [
        new(PetAction.Walk, StepLength.Seconds(4, 10)),
        new(PetAction.Idle, StepLength.Seconds(2, 5)),
    ];

    private static readonly RoutineStep[] LookAroundSteps =
    [
        new(PetAction.Idle, StepLength.Seconds(3, 8)),
    ];

    private static readonly RoutineStep[] RestSteps =
    [
        new(PetAction.Idle, StepLength.Seconds(1, 2)),
        new(PetAction.Sit, StepLength.Seconds(6, 15)),
        new(PetAction.Idle, StepLength.Seconds(0.8, 1.5)),
    ];

    private static readonly RoutineStep[] NapSteps =
    [
        new(PetAction.Stretch, StepLength.Playthrough),
        new(PetAction.Sleep, StepLength.Seconds(20, 60)),
        new(PetAction.Stretch, StepLength.Playthrough),
        new(PetAction.Idle, StepLength.Seconds(2, 4)),
    ];

    // The walk slows the run down in the same direction before the pet stands.
    private static readonly RoutineStep[] SprintSteps =
    [
        new(PetAction.Run, StepLength.Seconds(2, 4)),
        new(PetAction.Walk, StepLength.Playthrough),
        new(PetAction.Idle, StepLength.Seconds(2, 4)),
    ];

    extension(Routine)
    {
        /// <summary>Every routine in declaration order (Swift <c>allCases</c>).</summary>
        public static IReadOnlyList<Routine> AllCases => AllCasesArray;

        /// <summary>Seconds after a nap ends before another nap can begin, during <paramref name="part"/>.</summary>
        public static double NapCooldown(DayPart part) => part == DayPart.Night ? 60 : 120;

        /// <summary>Length of a nap's sleep step that starts during <paramref name="part"/>.</summary>
        public static ClosedRange NapSleepLength(DayPart part) =>
            part == DayPart.Night ? new ClosedRange(60, 180) : new ClosedRange(20, 60);
    }

    extension(Routine routine)
    {
        public IReadOnlyList<RoutineStep> Steps => routine switch
        {
            Routine.Stroll => StrollSteps,
            Routine.LookAround => LookAroundSteps,
            Routine.Rest => RestSteps,
            Routine.Nap => NapSteps,
            Routine.Sprint => SprintSteps,
            _ => throw new ArgumentOutOfRangeException(nameof(routine), routine, "Unknown routine."),
        };

        /// <summary>Relative chance of being picked among eligible routines.</summary>
        public double Weight => routine switch
        {
            Routine.Stroll => 35,
            Routine.LookAround => 20,
            Routine.Rest => 20,
            Routine.Nap => 15,
            Routine.Sprint => 10,
            _ => throw new ArgumentOutOfRangeException(nameof(routine), routine, "Unknown routine."),
        };

        /// <summary>The action that makes the routine worth playing; the routine needs it imported.</summary>
        public PetAction KeyAction => routine switch
        {
            Routine.Stroll => PetAction.Walk,
            Routine.LookAround => PetAction.Idle,
            Routine.Rest => PetAction.Sit,
            Routine.Nap => PetAction.Sleep,
            Routine.Sprint => PetAction.Run,
            _ => throw new ArgumentOutOfRangeException(nameof(routine), routine, "Unknown routine."),
        };

        /// <summary>Relative chance of being picked during <paramref name="part"/>: night makes naps likelier
        /// (Swift <c>weight(for:)</c>).</summary>
        public double WeightFor(DayPart part) => routine == Routine.Nap && part == DayPart.Night ? 45 : routine.Weight;
    }
}
