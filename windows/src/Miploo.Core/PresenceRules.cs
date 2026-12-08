namespace Miploo.Core;

/// <summary>Away/back with hysteresis. <c>idleSeconds</c>: time since the last input from any device.
/// A class because the Swift struct is mutated in place and no test compares two values.</summary>
public sealed class PresenceRules
{
    /// <summary>Seconds without input after which the user counts as away.</summary>
    public const double AwayAfter = 300;

    /// <summary>While away, the user is back once the time since the last input drops below this.</summary>
    public const double BackBelow = 5;

    public enum Change
    {
        None,
        WentAway,
        CameBack,
    }

    public bool IsAway { get; private set; }

    /// <summary>Feeds one sample; a non-finite or negative sample changes nothing.</summary>
    public Change Update(double idleSeconds)
    {
        if (!double.IsFinite(idleSeconds) || !(idleSeconds >= 0))
        {
            return Change.None;
        }
        if (!IsAway && idleSeconds >= AwayAfter)
        {
            IsAway = true;
            return Change.WentAway;
        }
        if (IsAway && idleSeconds < BackBelow)
        {
            IsAway = false;
            return Change.CameBack;
        }
        return Change.None;
    }
}
