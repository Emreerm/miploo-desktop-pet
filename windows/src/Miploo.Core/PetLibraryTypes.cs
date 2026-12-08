namespace Miploo.Core;

/// <summary>One pet in the library index. <see cref="Id"/> is the folder name under <c>pets/</c>;
/// <see cref="Name"/> lives only here.</summary>
public sealed record PetRecord(string Id, string Name, bool Hidden)
{
    /// <summary>Whether the pet walks on the desktop: not hidden itself, and "Hide All Pets"
    /// (<paramref name="allHidden"/>) is off.</summary>
    public bool IsShown(bool allHidden) => !allHidden && !Hidden;
}

public enum PetLibraryErrorKind
{
    InvalidName,

    /// <summary>Adding would go beyond <see cref="PetLibraryError.Limit"/> pets.</summary>
    LimitReached,

    UnknownPet,

    /// <summary>The pet's folder could not be moved to the Recycle Bin; nothing changed.</summary>
    TrashFailed,

    /// <summary>The index was written by a newer version of Miploo; it is neither repaired nor rewritten.</summary>
    UnsupportedVersion,

    /// <summary>A typed name matches several pets ignoring case and none exactly.</summary>
    AmbiguousName,
}

/// <summary>Swift <c>PetLibraryError</c>. The payload of each case is in its own property (the others are empty).
/// Value equality, like the Swift enum (<see cref="Names"/> compared in order).</summary>
public sealed class PetLibraryError : IEquatable<PetLibraryError>
{
    private PetLibraryError(PetLibraryErrorKind kind, PetNameProblem? problem = null, int number = 0,
                            string petId = "", IReadOnlyList<string>? names = null)
    {
        Kind = kind;
        Problem = problem;
        Number = number;
        PetId = petId;
        Names = names ?? [];
    }

    public PetLibraryErrorKind Kind { get; }

    /// <summary>The <c>invalidName</c> payload.</summary>
    public PetNameProblem? Problem { get; }

    /// <summary>The <c>limitReached</c> payload.</summary>
    public int Limit => Kind == PetLibraryErrorKind.LimitReached ? Number : 0;

    /// <summary>The <c>unsupportedVersion</c> payload.</summary>
    public int Version => Kind == PetLibraryErrorKind.UnsupportedVersion ? Number : 0;

    /// <summary>The <c>unknownPet</c> payload.</summary>
    public string PetId { get; }

    /// <summary>The <c>ambiguousName</c> payload: the matching pets' names, in index order.</summary>
    public IReadOnlyList<string> Names { get; }

    private int Number { get; }

    public static PetLibraryError TrashFailed { get; } = new(PetLibraryErrorKind.TrashFailed);

    public static PetLibraryError InvalidName(PetNameProblem problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        return new(PetLibraryErrorKind.InvalidName, problem: problem);
    }

    public static PetLibraryError LimitReached(int limit) => new(PetLibraryErrorKind.LimitReached, number: limit);

    public static PetLibraryError UnknownPet(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return new(PetLibraryErrorKind.UnknownPet, petId: id);
    }

    public static PetLibraryError UnsupportedVersion(int version) =>
        new(PetLibraryErrorKind.UnsupportedVersion, number: version);

    public static PetLibraryError AmbiguousName(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return new(PetLibraryErrorKind.AmbiguousName, names: names.ToArray());
    }

    public bool Equals(PetLibraryError? other) =>
        other is not null && Kind == other.Kind && Equals(Problem, other.Problem) && Number == other.Number
        && string.Equals(PetId, other.PetId, StringComparison.Ordinal) && Names.SequenceEqual(other.Names, StringComparer.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as PetLibraryError);

    public override int GetHashCode() => HashCode.Combine(Kind, Problem, Number, PetId, Names.Count);

    public override string ToString() => Kind switch
    {
        PetLibraryErrorKind.InvalidName => $"invalidName({Problem})",
        PetLibraryErrorKind.LimitReached => $"limitReached({Limit})",
        PetLibraryErrorKind.UnknownPet => $"unknownPet({PetId})",
        PetLibraryErrorKind.UnsupportedVersion => $"unsupportedVersion({Version})",
        PetLibraryErrorKind.AmbiguousName => $"ambiguousName([{string.Join(", ", Names)}])",
        _ => "trashFailed",
    };
}

public sealed class PetLibraryException : Exception
{
    public PetLibraryException(PetLibraryError error, Exception? innerException = null)
        : base($"Pet library error: {error}", innerException)
    {
        Error = error ?? throw new ArgumentNullException(nameof(error));
    }

    public PetLibraryError Error { get; }
}

/// <summary>Moves a removed pet's folder out of the library so the user can still put it back. The Windows app
/// supplies the Recycle Bin; tests supply a folder of their own. Any exception means the folder was not moved.</summary>
public interface IRecycleBin
{
    void MoveToRecycleBin(string folderPath);
}

/// <summary>The steps of a library operation where a test can inject a failure.</summary>
internal enum PetLibraryStep
{
    /// <summary>Before the bytes of <c>pets.json</c> are read (it exists).</summary>
    ReadIndex,

    /// <summary>Before a new index temp file replaces <c>pets.json</c>.</summary>
    ReplaceIndex,
}

/// <summary>Test hook: throws from <see cref="Before"/> to make a library operation fail at that step on any
/// platform (the port's stand-in for the POSIX permission flips of the Swift tests).</summary>
internal interface IPetLibraryFaults
{
    void Before(PetLibraryStep step);
}
