using Miploo.App.Platform;

namespace Miploo.App.Shell;

/// <summary>A repeating timer the ticker runs on. The app backs it with Avalonia's <c>DispatcherTimer</c> on the UI
/// thread; tests fire it by hand.</summary>
public interface ITickSource
{
    /// <summary>Calls <paramref name="fire"/> about every <paramref name="interval"/> on the UI thread until
    /// <see cref="Stop"/>. Called only while stopped.</summary>
    void Start(TimeSpan interval, Action fire);

    /// <summary>No more calls after this returns. Called only while running.</summary>
    void Stop();
}

/// <summary>One tick as every subscriber sees it.</summary>
/// <param name="Now">Monotonic seconds (<see cref="IMonotonicClock"/>), the same for every subscriber.</param>
/// <param name="Dt">Seconds since the previous tick, clamped to [0, <see cref="PetTicker.MaxStep"/>]; 0 on the
/// first tick after the timer started or <see cref="PetTicker.Reset"/>.</param>
/// <param name="IsFirst">The first tick after the timer started or <see cref="PetTicker.Reset"/>: it only lays out
/// (a pet controller is told with <see cref="PetController.ResetClock"/> before its tick).</param>
public readonly record struct PetTick(double Now, double Dt, bool IsFirst);

/// <summary>One 30 Hz timer shared by every shown pet (Swift <c>PetTicker</c>): each tick steps all subscribers, then
/// <see cref="AfterSteps"/>. The timer runs only while at least one subscriber exists.</summary>
/// <remarks>Not thread-safe: use it on the UI thread only, like the Swift <c>@MainActor</c> class.</remarks>
public sealed class PetTicker
{
    /// <summary>Swift <c>PetTicker.interval</c>: 1/30 s.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1.0 / 30.0);

    /// <summary>Longest step handed out (Swift <c>PetController.maxStep</c>), so a stalled UI thread (sleep, debugger)
    /// does not teleport a pet.</summary>
    public const double MaxStep = 0.25;

    private readonly IMonotonicClock _clock;
    private readonly ITickSource _source;
    /// <summary>Each subscriber's step, in the order they were added (Swift keys by <c>ObjectIdentifier</c>).</summary>
    private readonly Dictionary<object, Action<PetTick>> _steps = new(ReferenceEqualityComparer.Instance);
    private bool _isRunning;
    private double? _lastTime;

    public PetTicker(IMonotonicClock clock, ITickSource source)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(source);
        _clock = clock;
        _source = source;
    }

    /// <summary>Runs once per tick after every subscriber stepped (encounters, presence, tour); never on its own
    /// without a subscriber.</summary>
    public Action<PetTick>? AfterSteps { get; set; }

    /// <summary>Told about an exception thrown by a step or <see cref="AfterSteps"/> (for the log). The tick goes on
    /// with the other steps and the timer keeps running; an exception thrown by this handler is swallowed.</summary>
    public Action<Exception>? OnError { get; set; }

    /// <summary>True while the timer runs.</summary>
    public bool IsRunning => _isRunning;

    /// <summary>Adds (or replaces) <paramref name="owner"/>'s step; the timer starts with the first one.</summary>
    public void Add(object owner, Action<PetTick> step)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(step);
        _steps[owner] = step;
        if (_isRunning)
        {
            return;
        }
        _isRunning = true;
        _lastTime = null;
        _source.Start(Interval, Fire);
    }

    /// <summary>Removes <paramref name="owner"/>'s step; the timer stops with the last one.</summary>
    public void Remove(object owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _steps.Remove(owner);
        if (_steps.Count == 0)
        {
            StopTimer();
        }
    }

    /// <summary>Removes every step and stops the timer.</summary>
    public void Stop()
    {
        _steps.Clear();
        StopTimer();
    }

    /// <summary>After a pause (system sleep, session locked, settings changed): the next tick has <c>Dt = 0</c> and
    /// <c>IsFirst</c>, so it only lays out.</summary>
    public void Reset() => _lastTime = null;

    /// <summary>One timer tick. Internal so tests can drive it without a source.</summary>
    internal void Fire()
    {
        if (!_isRunning)
        {
            return;
        }
        var now = _clock.Seconds;
        var isFirst = _lastTime is null;
        var dt = _lastTime is { } last ? Math.Clamp(now - last, 0, MaxStep) : 0;
        if (!double.IsFinite(dt))
        {
            dt = 0;
        }
        _lastTime = now;
        var tick = new PetTick(now, dt, isFirst);
        // A step may add or remove subscribers; iterate over a copy (Swift Array(steps.values)).
        foreach (var step in _steps.Values.ToArray())
        {
            Run(step, tick);
        }
        // Swift fire(): afterSteps runs after the steps of this tick even if one of them removed the last pet.
        if (AfterSteps is { } afterSteps)
        {
            Run(afterSteps, tick);
        }
    }

    /// <summary>Runs one callback so that its exception neither skips the rest of the tick nor reaches the timer
    /// (an unhandled dispatcher exception would end the app). Swift has no exceptions, so no Mac rule applies.</summary>
    private void Run(Action<PetTick> callback, PetTick tick)
    {
        try
        {
            callback(tick);
        }
        catch (Exception error)
        {
            try
            {
                OnError?.Invoke(error);
            }
            catch (Exception)
            {
                // The error handler failed too; nothing left to tell. The tick carries on.
            }
        }
    }

    private void StopTimer()
    {
        _lastTime = null;
        if (!_isRunning)
        {
            return;
        }
        _isRunning = false;
        _source.Stop();
    }
}
