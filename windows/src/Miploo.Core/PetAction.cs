namespace Miploo.Core;

/// <summary>Everything a pet can do. Raw values (<c>RawValue</c>, lowercase) name the on-disk folders and
/// manifest keys. Declaration order is the Swift <c>allCases</c> order.</summary>
/// <remarks>Swift <c>PetAction: Codable</c> encodes as the raw string. A C# enum serialises as a number by default,
/// so JSON code must convert through <c>RawValue</c> / <c>TryParse</c> and skip unknown keys.</remarks>
public enum PetAction
{
    Idle,
    Sit,
    Walk,
    Run,
    Stretch,
    Sleep,
    Fall,
    Petted,
}

public static class PetActionExtensions
{
    private static readonly PetAction[] AllCasesArray =
    [
        PetAction.Idle, PetAction.Sit, PetAction.Walk, PetAction.Run,
        PetAction.Stretch, PetAction.Sleep, PetAction.Fall, PetAction.Petted,
    ];

    private static readonly PetAction[] GridOrderArray =
    [
        PetAction.Walk, PetAction.Run, PetAction.Idle, PetAction.Sit,
        PetAction.Stretch, PetAction.Sleep, PetAction.Fall, PetAction.Petted,
    ];

    extension(PetAction)
    {
        /// <summary>Every action in declaration order (Swift <c>allCases</c>), NOT the grid order.</summary>
        public static IReadOnlyList<PetAction> AllCases => AllCasesArray;

        /// <summary>Row order of a grid sprite sheet, top to bottom.</summary>
        public static IReadOnlyList<PetAction> GridOrder => GridOrderArray;

        /// <summary>Frames per row in a grid sprite sheet.</summary>
        public static int GridFrameCount => 6;

        /// <summary>Swift <c>PetAction(rawValue:)</c>: exact, case-sensitive match of the lowercase raw value.</summary>
        public static bool TryParse(string? rawValue, out PetAction action)
        {
            foreach (var candidate in AllCasesArray)
            {
                if (string.Equals(candidate.RawValue, rawValue, StringComparison.Ordinal))
                {
                    action = candidate;
                    return true;
                }
            }
            action = default;
            return false;
        }
    }

    extension(PetAction action)
    {
        /// <summary>The on-disk folder name and manifest key (lowercase).</summary>
        public string RawValue => action switch
        {
            PetAction.Idle => "idle",
            PetAction.Sit => "sit",
            PetAction.Walk => "walk",
            PetAction.Run => "run",
            PetAction.Stretch => "stretch",
            PetAction.Sleep => "sleep",
            PetAction.Fall => "fall",
            PetAction.Petted => "petted",
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown pet action."),
        };

        /// <summary>Number of frames the sprite sheet prompt asks for.</summary>
        public int ExpectedFrameCount => action switch
        {
            PetAction.Idle or PetAction.Sit or PetAction.Sleep or PetAction.Fall or PetAction.Petted => 6,
            PetAction.Walk or PetAction.Run or PetAction.Stretch => 8,
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown pet action."),
        };

        public double DefaultFps => action switch
        {
            PetAction.Idle or PetAction.Sit => 5,
            PetAction.Walk => 9,
            PetAction.Run => 12,
            PetAction.Stretch => 8,
            PetAction.Sleep => 3,
            PetAction.Fall => 10,
            PetAction.Petted => 8,
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown pet action."),
        };

        public bool Loops => action != PetAction.Stretch;

        /// <summary>Played only in reaction to the user (dropping, petting), never chosen spontaneously.</summary>
        public bool IsReactive => action == PetAction.Fall || action == PetAction.Petted;
    }
}
