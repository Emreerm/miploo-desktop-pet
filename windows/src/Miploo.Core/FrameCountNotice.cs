namespace Miploo.Core;

/// <summary>When the import window shows "N found, M expected" for a single-action sheet.</summary>
public static class FrameCountNotice
{
    /// <summary>Where the sheet shown came from (Swift <c>enum Origin: Equatable</c>): <see cref="Fresh"/>, a file
    /// chosen or dropped in this window, or <see cref="Stored"/>, the stored sheet of an action with the frame-count
    /// hint its entry was saved with. Value equality.</summary>
    public sealed record Origin
    {
        private Origin(bool isStored, int? frameCountHint)
        {
            IsStored = isStored;
            FrameCountHint = frameCountHint;
        }

        public bool IsStored { get; }

        /// <summary>The saved hint of a stored sheet; always null for <see cref="Fresh"/>.</summary>
        public int? FrameCountHint { get; }

        public static Origin Fresh { get; } = new(false, null);

        public static Origin Stored(int? frameCountHint) => new(true, frameCountHint);

        public override string ToString() =>
            IsStored ? $"stored(frameCountHint: {FrameCountHint?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "nil"})" : "fresh";
    }

    /// <summary>True when something was detected, it differs from the action's single-sheet count, and the sheet is
    /// not a stored action that came from an eight-row sheet (saved with hint <c>PetAction.GridFrameCount</c>:
    /// 6 frames by design, whatever an unhinted re-detection of its row returns).</summary>
    public static bool Shows(PetAction action, int detected, Origin origin)
    {
        ArgumentNullException.ThrowIfNull(origin);
        if (detected <= 0 || detected == action.ExpectedFrameCount)
        {
            return false;
        }
        if (origin.IsStored && origin.FrameCountHint == PetAction.GridFrameCount)
        {
            return false;
        }
        return true;
    }
}
