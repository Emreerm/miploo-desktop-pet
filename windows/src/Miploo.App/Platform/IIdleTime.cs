namespace Miploo.App.Platform;

/// <summary>Seconds since the user's last input from any device in this session (Swift
/// <c>CGEventSource.secondsSinceLastEventType(.combinedSessionState, ~0)</c>, PresenceMonitor.swift:57-60). Read at
/// most once a second, on the UI thread.</summary>
public interface IIdleTime
{
    /// <summary>Seconds, 0 or more; may throw, which the presence monitor counts as no sample.</summary>
    double SecondsSinceLastInput { get; }
}

/// <summary>No idle-time source: the user is never away (the plan's fallback, used off Windows).</summary>
public sealed class NoIdleTime : IIdleTime
{
    public static readonly NoIdleTime Instance = new();

    private NoIdleTime()
    {
    }

    public double SecondsSinceLastInput => 0;
}

/// <summary>The Win32 idle arithmetic, pure so it is tested off Windows. <c>GetLastInputInfo</c> gives the tick count
/// (milliseconds since boot, 32 bits) of the last input; <c>GetTickCount</c> the current one. Both wrap to 0 after
/// 2^32 ms (49.7 days); the difference taken as unsigned 32-bit is right across one wrap, as long as the last input is
/// less than 49.7 days ago.</summary>
public static class IdleTicks
{
    /// <summary>Seconds between <paramref name="lastInputTick"/> and <paramref name="nowTick"/>, wrap handled.</summary>
    public static double Seconds(uint nowTick, uint lastInputTick) => unchecked(nowTick - lastInputTick) / 1000.0;
}
