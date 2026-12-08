namespace Miploo.App.Shell;

/// <summary>After a Copy Prompt the tray icon shows a check mark for <see cref="Duration"/>, then the paw again
/// (Swift <c>showCopiedFeedback</c>, StatusMenu.swift:298-307). Each copy restarts the time: an older copy's timer
/// finds a newer generation and leaves the icon alone. Call on the UI thread; the scheduler runs its actions there.
/// </summary>
public sealed class CopyFeedback
{
    /// <summary>Swift <c>copiedFeedbackDuration</c> (StatusMenu.swift:14).</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(1);

    private readonly ISettleScheduler _scheduler;
    private readonly Action<bool> _showCheck;
    private long _generation;

    /// <param name="scheduler">Runs an action once after a delay, on the UI thread.</param>
    /// <param name="showCheck">True: show the check mark; false: show the paw.</param>
    internal CopyFeedback(ISettleScheduler scheduler, Action<bool> showCheck)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentNullException.ThrowIfNull(showCheck);
        _scheduler = scheduler;
        _showCheck = showCheck;
    }

    /// <summary>Whether the check mark is showing.</summary>
    public bool Showing { get; private set; }

    /// <summary>A copy happened: the check mark shows now and the paw comes back <see cref="Duration"/> after the
    /// LAST copy.</summary>
    public void Copied()
    {
        var generation = ++_generation;
        Showing = true;
        _showCheck(true);
        _scheduler.Schedule(Duration, () => Ended(generation));
    }

    private void Ended(long generation)
    {
        if (generation != _generation)
        {
            return;
        }
        Showing = false;
        _showCheck(false);
    }
}
