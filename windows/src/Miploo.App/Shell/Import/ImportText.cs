using Miploo.Core;

namespace Miploo.App.Shell.Import;

/// <summary>The import window's names for things the core does not name.</summary>
public static class ImportText
{
    /// <summary>An action's title in the action picker and the grid status lines (ActionPicker.swift:130-141).</summary>
    public static L10n.Key TitleKey(PetAction action) => action switch
    {
        PetAction.Idle => L10n.Key.ActionIdle,
        PetAction.Sit => L10n.Key.ActionSit,
        PetAction.Walk => L10n.Key.ActionWalk,
        PetAction.Run => L10n.Key.ActionRun,
        PetAction.Stretch => L10n.Key.ActionStretch,
        PetAction.Sleep => L10n.Key.ActionSleep,
        PetAction.Fall => L10n.Key.ActionFall,
        PetAction.Petted => L10n.Key.ActionPetted,
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown pet action."),
    };
}
