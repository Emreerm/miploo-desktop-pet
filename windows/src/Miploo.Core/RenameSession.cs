namespace Miploo.Core;

/// <summary>A pet name open for editing in the import window. It remembers the pet it was opened for and its own
/// draft, so a commit always lands on that pet, whatever is selected by then. Value equality, like the Swift struct.</summary>
public sealed record RenameSession(string PetId, string OriginalName)
{
    /// <summary>What is about to happen while the name is open.</summary>
    public enum Request
    {
        Submit,
        FocusLoss,
        SelectOtherPet,
        AddPet,
        DeletePet,
        CloseWindow,

        /// <summary>Escape or the field's cancel button.</summary>
        Cancel,
    }

    public enum ResolutionKind
    {
        /// <summary>Save the name on the pet, end the session, then let the request run.</summary>
        Commit,

        /// <summary>End the session without writing, then let the request run.</summary>
        End,

        /// <summary>Keep the field open with a reason; the request does not run.</summary>
        KeepOpen,
    }

    /// <summary>Swift <c>RenameSession.Resolution</c>: <see cref="PetId"/> and <see cref="Name"/> are the
    /// <c>commit</c> payload, <see cref="Problem"/> the <c>keepOpen</c> one.</summary>
    public sealed record Resolution
    {
        private Resolution(ResolutionKind kind, string? petId = null, string? name = null, PetNameProblem? problem = null)
        {
            Kind = kind;
            PetId = petId;
            Name = name;
            Problem = problem;
        }

        public static Resolution End { get; } = new(ResolutionKind.End);

        public ResolutionKind Kind { get; }

        public string? PetId { get; }

        public string? Name { get; }

        public PetNameProblem? Problem { get; }

        public bool LetsRequestProceed => Kind != ResolutionKind.KeepOpen;

        public static Resolution Commit(string petId, string name) => new(ResolutionKind.Commit, petId, name);

        public static Resolution KeepOpen(PetNameProblem problem) => new(ResolutionKind.KeepOpen, problem: problem);
    }

    public string Draft { get; set; } = OriginalName;

    /// <summary>The same rule for every request but cancel: a valid changed name is committed to <see cref="PetId"/>,
    /// an unchanged one just ends, an invalid one keeps the field open and stops the request.
    /// <paramref name="otherNames"/> are the other pets' names (not this one's). An unchanged name is compared after
    /// normalizing both sides, so a name stored before the current rules is never rewritten or refused just by
    /// closing the field.</summary>
    public Resolution Resolve(Request request, IReadOnlyList<string> otherNames)
    {
        ArgumentNullException.ThrowIfNull(otherNames);
        if (request == Request.Cancel)
        {
            return Resolution.End;
        }
        var name = PetName.Normalized(Draft);
        if (string.Equals(name, PetName.Normalized(OriginalName), StringComparison.Ordinal))
        {
            return Resolution.End;
        }
        if (PetName.Problem(Draft, otherNames) is { } problem)
        {
            return Resolution.KeepOpen(problem);
        }
        return Resolution.Commit(PetId, name);
    }
}
