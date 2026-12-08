using System.Diagnostics;

namespace Miploo.App.Platform;

/// <summary><see cref="Stopwatch"/> ticks (QueryPerformanceCounter on Windows), as seconds.</summary>
public sealed class StopwatchClock : IMonotonicClock
{
    private readonly long _start = Stopwatch.GetTimestamp();

    public double Seconds => Stopwatch.GetElapsedTime(_start).TotalSeconds;
}
