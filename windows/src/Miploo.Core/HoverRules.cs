namespace Miploo.Core;

/// <summary>Whether the cursor counts as hovering the pet this tick, as fed to <see cref="BehaviorEngine.SetHovered"/>
/// (which owns the 0.4 s dwell and the 0.6 s linger).
/// Petting has to be started by the user: the cursor counts only when its own last movement ended on the pet and it
/// has stayed within <see cref="RestTolerance"/> of that point since. A pet walking under a cursor that has not moved
/// never counts, and a cursor travelling across the pet restarts the dwell on every movement. Once the pet is petted,
/// being on it is enough, so stroking it keeps the petting going.
/// A class because the Swift struct is mutated in place and no test compares two values.
/// <para>Not thread-safe: mutable state and no locking (the Swift value type was never shared). Create, step and
/// read it on one thread, the UI thread in the app.</para></summary>
public sealed class HoverRules
{
    /// <summary>Points (DIPs on Windows) the cursor may drift from where it came to rest and still count as
    /// resting.</summary>
    public const double RestTolerance = 3;

    /// <summary>Where the cursor's last movement ended; null before the first sample.</summary>
    private double? _restX;
    private double? _restY;

    /// <summary>The last movement ended on the pet and the pet has stayed under the cursor since.</summary>
    private bool _cameToRestOnPet;

    /// <summary>One tick. <paramref name="onPet"/> is whether the cursor is over the pet's hover area with no button
    /// held; <paramref name="isPetted"/> is whether the engine is petting the pet now.</summary>
    public bool Update(double cursorX, double cursorY, bool onPet, bool isPetted)
    {
        if (!double.IsFinite(cursorX) || !double.IsFinite(cursorY))
        {
            _restX = null;
            _restY = null;
            _cameToRestOnPet = false;
            return false;
        }
        if (_restX is not { } restX || _restY is not { } restY)
        {
            // Nothing is known about how the cursor got here, so it counts as parked.
            _restX = cursorX;
            _restY = cursorY;
            _cameToRestOnPet = false;
            return isPetted && onPet;
        }
        var dx = cursorX - restX;
        var dy = cursorY - restY;
        if (Math.Sqrt(dx * dx + dy * dy) > RestTolerance)
        {
            _restX = cursorX;
            _restY = cursorY;
            _cameToRestOnPet = onPet;
            return isPetted && onPet;
        }
        if (!onPet)
        {
            _cameToRestOnPet = false;
        }
        return onPet && (_cameToRestOnPet || isPetted);
    }
}
