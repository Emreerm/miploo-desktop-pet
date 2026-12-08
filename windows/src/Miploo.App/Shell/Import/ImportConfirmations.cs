using Miploo.Core;

namespace Miploo.App.Shell.Import;

/// <summary>A question the import window asks before it goes on (Swift <c>ImportConfirmations</c>). Cancel is the
/// default answer.</summary>
public abstract record ImportQuestion
{
    private ImportQuestion()
    {
    }

    /// <summary>Unsaved work would be dropped (another pet or action, New Pet, another file, closing, quitting).</summary>
    public sealed record Discard(UnsavedChanges.LossKind Loss, string PetName) : ImportQuestion;

    /// <summary>The pet would go to the Recycle Bin.</summary>
    public sealed record Delete(string PetName) : ImportQuestion;
}
