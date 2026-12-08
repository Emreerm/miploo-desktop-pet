namespace Miploo.Core;

public enum Facing
{
    Left,
    Right,
}

/// <summary>What drives the pet: its routines, or a reaction to the user.</summary>
public enum BehaviorMode
{
    Routine,
    Falling,
    Petted,
}

/// <summary>Where a pet asked to greet another stands: still braking, or standing and facing its partner.</summary>
public enum EncounterPhase
{
    Braking,
    Facing,
}

public static class BehaviorModeExtensions
{
    private static readonly PetAction[] FallingPreferred = [PetAction.Fall, PetAction.Idle];
    private static readonly PetAction[] PettedPreferred = [PetAction.Petted, PetAction.Sit, PetAction.Idle];
    private static readonly PetAction[] RoutinePreferred = [PetAction.Idle];

    extension(BehaviorMode mode)
    {
        /// <summary>The action to show in this mode, falling back to imported actions; <c>HoldsFirstFrame</c> means
        /// draw frame 0 of walk. <see cref="BehaviorMode.Routine"/> gives the pause pose (idle, else the held walk
        /// frame).</summary>
        public (PetAction Action, bool HoldsFirstFrame) ReactionAction(IReadOnlySet<PetAction> available)
        {
            var preferred = mode switch
            {
                BehaviorMode.Falling => FallingPreferred,
                BehaviorMode.Petted => PettedPreferred,
                BehaviorMode.Routine => RoutinePreferred,
                _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown behavior mode."),
            };
            foreach (var action in preferred)
            {
                if (available.Contains(action))
                {
                    return (action, false);
                }
            }
            return (PetAction.Walk, true);
        }
    }
}

/// <summary>What the pet is doing right now. Value equality compares every field (doubles with
/// <see cref="double.Equals(double)"/>, so two NaN heights compare equal where Swift <c>==</c> would not; the engine
/// never produces NaN).</summary>
/// <param name="Action">The action to draw.</param>
/// <param name="Facing">The way the pet faces.</param>
/// <param name="X">The pet's horizontal CENTRE (the Swift doc comment's "left edge" is wrong: the Mac controller
/// passes <c>minX = visible.minX + width / 2</c> and draws at <c>x - width / 2</c>).</param>
/// <param name="ElapsedInAction">Seconds since the action started.</param>
/// <param name="HoldsFirstFrame">True while the pet pauses without an idle sprite: draw frame 0 of
/// <paramref name="Action"/> and stay put.</param>
/// <param name="Routine">The routine playing, or the last one that played during a pause or a reaction.</param>
/// <param name="Mode">Routine, falling or petted.</param>
/// <param name="Height">Points ABOVE the floor (y up); only above 0 while falling.</param>
/// <param name="IsAwaySleeping">Asleep (or holding its fallback pose) because the user is away.</param>
/// <param name="Encounter">The encounter phase, or null outside an encounter.</param>
public readonly record struct BehaviorSnapshot(
    PetAction Action,
    Facing Facing,
    double X,
    double ElapsedInAction,
    bool HoldsFirstFrame = false,
    Routine Routine = Routine.Stroll,
    BehaviorMode Mode = BehaviorMode.Routine,
    double Height = 0,
    bool IsAwaySleeping = false,
    EncounterPhase? Encounter = null);
