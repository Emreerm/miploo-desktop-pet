namespace Miploo.Core;

/// <summary>Pure decisions behind dragging and dropping the pet, in points.</summary>
public static class DragRules
{
    /// <summary>Cursor travel from the mouse-down point that turns a click into a drag.</summary>
    public const double DragThreshold = 3;

    /// <summary>A release with the feet less than this above the floor counts as on the floor.</summary>
    public const double DropDeadZone = 1;

    /// <summary>True once the cursor moved at least <see cref="DragThreshold"/> from the mouse-down point.</summary>
    public static bool PassesThreshold(double dx, double dy)
    {
        var distance = Math.Sqrt(dx * dx + dy * dy);
        return double.IsFinite(distance) && distance >= DragThreshold;
    }

    /// <summary>Height to drop from when released with the feet at <paramref name="feetY"/> over a floor at
    /// <paramref name="floorY"/>, both y-up (Mac convention: height = feetY − floorY; the Windows window layer
    /// converts from y-down screen coordinates before calling). Not finite, below the floor or inside the dead
    /// zone gives 0.</summary>
    public static double DropHeight(double feetY, double floorY)
    {
        var height = feetY - floorY;
        if (!double.IsFinite(height) || !(height >= DropDeadZone))
        {
            return 0;
        }
        return height;
    }

    /// <summary><c>--demo-drop</c> height, at most the screen's height.</summary>
    public static double DemoDropHeight(double requested, double screenHeight) =>
        SwiftMath.Min(requested, screenHeight);
}
