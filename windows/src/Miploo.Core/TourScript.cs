namespace Miploo.Core;

/// <summary>The first-run tour's steps, in order (Swift raw values 0...5).</summary>
public enum TourStep
{
    Hello,
    PetMe,
    LiftMe,
    DropMe,
    LookUp,
    MakeYourOwn,
}

/// <summary>The first-run tour as a sequence of commands for the app to carry out, fed once per tick.
/// <para>Each step keeps a sticky bubble on the guide pet and ends when the user does what it asks or when its limit
/// passes, so the tour never waits on the user. Doing what an action step asks earns a cheer and a
/// <see cref="CheerPause"/> before the next step. Time while the user is away is not counted.</para>
/// <para>Decisions beyond the plain rules, each chosen so the tour can neither stick nor leave a stale bubble:</para>
/// <list type="bullet">
/// <item>Events are read in the order petted, picked up, landed. A pick-up drops a pet seen in the same tick.</item>
/// <item>Events seen during <see cref="TourStep.Hello"/> or a cheer pause are kept and applied, in order, as the next
/// step begins: a pet dropped during the lift cheer completes <see cref="TourStep.DropMe"/> (cheer, no "drop me"
/// bubble). Only the three action steps react to events; <see cref="TourStep.LookUp"/> and
/// <see cref="TourStep.MakeYourOwn"/> ignore them.</item>
/// <item><see cref="SpeechEvent.Landed"/> during <see cref="TourStep.LiftMe"/> goes to <see cref="TourStep.LookUp"/>
/// without a cheer (the lift itself was not seen).</item>
/// <item>A step that ends by its limit carries the overshoot into the next stage, so ticks never add up past the
/// limits; so does an action on the tick its step's limit passed. One tick counts at most <see cref="MaxTick"/>: after
/// the computer sleeps (not "away") the tour resumes, not ends.</item>
/// <item>Ending conditions (skip, guide gone, bubbles off, the card closed) apply even while the user is away.</item>
/// <item>Nothing is emitted while the user is away, the first call included: the tour starts on return.</item>
/// <item>Returning from away re-shows the current step; returning during a cheer pause ends the pause at once.</item>
/// <item><see cref="TourStep.MakeYourOwn"/> ends when the card was seen open and is now closed; a card that never
/// opened waits out the limit. Every ending after <see cref="Command.OpenCard"/> was sent sends
/// <see cref="Command.CloseCard"/> (harmless when already closed).</item>
/// <item>Started with bubbles off, the script only opens the card: guide presence and the bubbles setting are not
/// watched, and it ends on skip, on the card closing after it was seen open, or after the
/// <see cref="TourStep.MakeYourOwn"/> limit, each with <see cref="Command.CloseCard"/>.</item>
/// </list>
/// A mutable Swift struct, so a class here; <see cref="Clone"/> stands in for the struct copy a test makes. The
/// Swift <c>step</c> property is <see cref="CurrentStep"/>, since <see cref="Step"/> is the method.
/// <para>Not thread-safe: mutable state and no locking (the Swift value type was never shared). Create, step and
/// read it on one thread, the UI thread in the app.</para></summary>
public sealed class TourScript
{
    /// <summary>What the app carries out. Value equality, like the Swift enum.</summary>
    public abstract record Command
    {
        private Command()
        {
        }

        /// <summary>Put this step's sticky bubble on the guide pet (replaces any tour bubble).</summary>
        public sealed record Show(TourStep Step) : Command;

        /// <summary>The user did it: say this step's cheer line once.</summary>
        public sealed record Cheer(TourStep Step) : Command;

        /// <summary>Open the card by the paw.</summary>
        public sealed record OpenCard : Command;

        public sealed record CloseCard : Command;

        /// <summary>Close the tour bubble; mark the tour seen.</summary>
        public sealed record Finished : Command;
    }

    /// <summary>What the app observed this tick. Equality compares <see cref="Events"/> by reference (no test or
    /// caller compares inputs).</summary>
    /// <param name="Events">This tick's <see cref="SpeechEvent.Petted"/> / <see cref="SpeechEvent.PickedUp"/> /
    /// <see cref="SpeechEvent.Landed"/> of the guide pet; others are ignored.</param>
    /// <param name="GuideIsPresent">Guide pet shown and not deleted.</param>
    /// <param name="BubblesEnabled">The speech bubble setting.</param>
    /// <param name="IsUserAway">The user is away from the computer.</param>
    /// <param name="CardIsOpen">The card is showing.</param>
    /// <param name="SkipRequested">The user chose Skip Tour.</param>
    public readonly record struct Input(
        IReadOnlySet<SpeechEvent> Events,
        bool GuideIsPresent,
        bool BubblesEnabled,
        bool IsUserAway,
        bool CardIsOpen,
        bool SkipRequested);

    public static IReadOnlyDictionary<TourStep, double> Limits { get; } = new Dictionary<TourStep, double>
    {
        [TourStep.Hello] = 3,
        [TourStep.PetMe] = 20,
        [TourStep.LiftMe] = 20,
        [TourStep.DropMe] = 20,
        [TourStep.LookUp] = 2,
        [TourStep.MakeYourOwn] = 120,
    };

    public const double CheerPause = 1.5;

    /// <summary>Most time one tick may count: a computer asleep is not "away", and its long gap must not run the tour
    /// out.</summary>
    public const double MaxTick = 1;

    /// <summary>Slack for comparing summed tick times with a limit.</summary>
    private const double Epsilon = 1e-9;

    private enum StageKind
    {
        NotStarted,

        /// <summary>The step's bubble is up.</summary>
        Asking,

        /// <summary>The step was cheered; the next step waits for the pause.</summary>
        Cheering,

        /// <summary>Started with bubbles off: only the card.</summary>
        CardOnly,
        Finished,
    }

    private readonly record struct Stage(StageKind Kind, TourStep Step = TourStep.Hello);

    private readonly bool _bubblesAtStart;
    private Stage _stage = new(StageKind.NotStarted);

    /// <summary>Time counted in the current stage, away time excluded.</summary>
    private double _elapsed;

    /// <summary>The last tick's time; the clock starts at <c>start</c>.</summary>
    private double _lastNow;
    private bool _wasAway;

    /// <summary>The step whose bubble the app shows; null when it must be shown (again).</summary>
    private TourStep? _shown;

    /// <summary>Events seen during <see cref="TourStep.Hello"/> or a cheer pause, for the next step.</summary>
    private List<SpeechEvent> _pending = [];
    private bool _cardSeenOpen;

    /// <summary><see cref="Command.OpenCard"/> was sent: every ending sends <see cref="Command.CloseCard"/>, since the
    /// app's open flag may lag.</summary>
    private bool _cardOpened;

    public TourScript(double start, bool bubblesEnabled)
    {
        _lastNow = start;
        _bubblesAtStart = bubblesEnabled;
        CurrentStep = bubblesEnabled ? TourStep.Hello : TourStep.MakeYourOwn;
    }

    private TourScript(TourScript other)
    {
        _bubblesAtStart = other._bubblesAtStart;
        _stage = other._stage;
        _elapsed = other._elapsed;
        _lastNow = other._lastNow;
        _wasAway = other._wasAway;
        _shown = other._shown;
        _pending = [.. other._pending];
        _cardSeenOpen = other._cardSeenOpen;
        _cardOpened = other._cardOpened;
        CurrentStep = other.CurrentStep;
    }

    /// <summary>The step whose bubble or cheer is up (<see cref="TourStep.MakeYourOwn"/> when only the card shows);
    /// null once finished. Swift <c>step</c>.</summary>
    public TourStep? CurrentStep { get; private set; }

    public bool IsFinished => _stage.Kind == StageKind.Finished;

    /// <summary>An independent copy in the same state (Swift copies the struct).</summary>
    internal TourScript Clone() => new(this);

    /// <summary>Commands to carry out now, in order. Call once per tick until <see cref="IsFinished"/>.</summary>
    public IReadOnlyList<Command> Step(double now, Input input)
    {
        ArgumentNullException.ThrowIfNull(input.Events);
        if (_stage.Kind == StageKind.Finished)
        {
            return [];
        }
        if (input.CardIsOpen && CurrentStep == TourStep.MakeYourOwn && _stage.Kind != StageKind.NotStarted)
        {
            _cardSeenOpen = true;
        }
        if (ShouldEnd(input))
        {
            return Finish(input.CardIsOpen);
        }

        // Swift min/max: a NaN delta (a NaN tick, or +inf after +inf) counts 0, as on the Mac.
        var delta = SwiftMath.Min(SwiftMath.Max(0, now - _lastNow), MaxTick);
        _lastNow = now;
        if (input.IsUserAway)
        {
            _wasAway = true;
            _shown = null;
            return [];
        }
        var commands = new List<Command>();
        if (_stage.Kind == StageKind.NotStarted)
        {
            _stage = _bubblesAtStart ? new Stage(StageKind.Asking, TourStep.Hello) : new Stage(StageKind.CardOnly);
            if (!_bubblesAtStart)
            {
                OpenCard(commands);
            }
        }
        var returned = _wasAway;
        _wasAway = false;
        if (returned && _stage.Kind == StageKind.Cheering)
        {
            EnterAfter(_stage.Step, carry: 0, commands);
        }
        else if (!returned)
        {
            _elapsed += delta;
        }
        return Advance(Ordered(input.Events), input.CardIsOpen, commands);
    }

    // Moving through the stages

    private bool ShouldEnd(Input input)
    {
        if (input.SkipRequested)
        {
            return true;
        }
        if (_cardSeenOpen && !input.CardIsOpen)
        {
            return true;
        }
        if (!_bubblesAtStart)
        {
            return false;
        }
        return !input.GuideIsPresent || !input.BubblesEnabled;
    }

    /// <summary>Applies this tick's events, then every limit that has passed, then shows the step now asked.</summary>
    private List<Command> Advance(List<SpeechEvent> events, bool cardIsOpen, List<Command> commands)
    {
        Apply(events, commands);
        while (CurrentLimit is { } limit && _elapsed + Epsilon >= limit)
        {
            if (_stage == new Stage(StageKind.Asking, TourStep.MakeYourOwn) || _stage.Kind == StageKind.CardOnly)
            {
                commands.AddRange(Finish(cardIsOpen));
                return commands;
            }
            Expire(carry: _elapsed - limit, commands);
        }
        if (_stage.Kind == StageKind.Asking && _shown != _stage.Step)
        {
            _shown = _stage.Step;
            commands.Add(new Command.Show(_stage.Step));
        }
        return commands;
    }

    private double? CurrentLimit => _stage.Kind switch
    {
        StageKind.Asking => Limits[_stage.Step],
        StageKind.Cheering => CheerPause,
        StageKind.CardOnly => Limits[TourStep.MakeYourOwn],
        _ => null,
    };

    /// <summary>Time counted past the current stage's limit: an action on the very tick the limit passed still keeps
    /// the schedule.</summary>
    private double Overshoot => SwiftMath.Max(0, _elapsed - (CurrentLimit ?? _elapsed));

    /// <summary>The current stage's limit passed: moves on, keeping <paramref name="carry"/> of the time past the
    /// limit.</summary>
    private void Expire(double carry, List<Command> commands)
    {
        switch (_stage.Kind)
        {
            case StageKind.Asking when _stage.Step == TourStep.LiftMe:
                Begin(TourStep.LookUp, carry); // never lifted: nothing to drop
                break;
            case StageKind.Asking when _stage.Step == TourStep.LookUp:
                Begin(TourStep.MakeYourOwn, carry);
                OpenCard(commands);
                break;
            case StageKind.Asking:
            {
                var asked = _stage.Step;
                var next = StepAfter(asked);
                if (asked == TourStep.Hello)
                {
                    Enter(next, carry, commands);
                }
                else
                {
                    Begin(next, carry);
                }
                break;
            }
            case StageKind.Cheering:
                EnterAfter(_stage.Step, carry, commands);
                break;
            default:
                break;
        }
    }

    /// <summary>Swift <c>TourStep(rawValue: step.rawValue + 1) ?? .makeYourOwn</c>.</summary>
    private static TourStep StepAfter(TourStep step) =>
        step < TourStep.MakeYourOwn ? step + 1 : TourStep.MakeYourOwn;

    /// <summary>Ends a cheer pause: the step after <paramref name="done"/> begins with the events kept during the
    /// pause.</summary>
    private void EnterAfter(TourStep done, double carry, List<Command> commands) =>
        Enter(StepAfter(done), carry, commands);

    private void Enter(TourStep next, double carry, List<Command> commands)
    {
        Begin(next, carry);
        var kept = _pending;
        _pending = [];
        Apply(kept, commands);
    }

    private void Begin(TourStep next, double carry)
    {
        _stage = new Stage(StageKind.Asking, next);
        CurrentStep = next;
        _elapsed = carry;
    }

    /// <summary>Reacts to events in order; events after a cheer are kept for the next step.</summary>
    private void Apply(List<SpeechEvent> events, List<Command> commands)
    {
        foreach (var ev in events)
        {
            var asking = _stage.Kind == StageKind.Asking;
            var asked = _stage.Step;
            if ((asking && asked == TourStep.Hello) || _stage.Kind == StageKind.Cheering)
            {
                _pending.Add(ev);
            }
            else if (asking && asked == TourStep.PetMe && ev == SpeechEvent.PickedUp)
            {
                Begin(TourStep.DropMe, Overshoot); // in the air already: skip the lift
            }
            else if (asking && ((asked == TourStep.PetMe && ev == SpeechEvent.Petted)
                                || (asked == TourStep.LiftMe && ev == SpeechEvent.PickedUp)
                                || (asked == TourStep.DropMe && ev == SpeechEvent.Landed)))
            {
                CheerStep(commands);
            }
            else if (asking && asked == TourStep.LiftMe && ev == SpeechEvent.Landed)
            {
                Begin(TourStep.LookUp, Overshoot);
            }
        }
    }

    private void CheerStep(List<Command> commands)
    {
        if (_stage.Kind != StageKind.Asking)
        {
            return;
        }
        var done = _stage.Step;
        var carry = Overshoot;
        _stage = new Stage(StageKind.Cheering, done);
        _elapsed = carry;
        _shown = null;
        commands.Add(new Command.Cheer(done));
    }

    private void OpenCard(List<Command> commands)
    {
        _cardOpened = true;
        commands.Add(new Command.OpenCard());
    }

    /// <summary>Ends the tour; closes the card when it was opened or is seen open.</summary>
    private List<Command> Finish(bool cardIsOpen)
    {
        _stage = new Stage(StageKind.Finished);
        CurrentStep = null;
        return cardIsOpen || _cardOpened ? [new Command.CloseCard(), new Command.Finished()] : [new Command.Finished()];
    }

    /// <summary>One tick's tour events in the order they are read; others are dropped. A pick-up in the same tick
    /// drops the pet: the pet is in the air, so the petting no longer counts.</summary>
    private static List<SpeechEvent> Ordered(IReadOnlySet<SpeechEvent> events)
    {
        var tour = new[] { SpeechEvent.Petted, SpeechEvent.PickedUp, SpeechEvent.Landed }.Where(events.Contains).ToList();
        return events.Contains(SpeechEvent.PickedUp) ? tour.Where(ev => ev != SpeechEvent.Petted).ToList() : tour;
    }
}
