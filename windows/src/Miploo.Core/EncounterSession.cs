namespace Miploo.Core;

/// <summary>One greeting between two pets, as a sequence of commands for the app to carry out.
/// <para>Begin both, wait until both stand facing (or <see cref="SettleLimit"/>), the left pet greets, the right pet
/// replies, then both leave, each away from the other. A bubble waits at most <see cref="FloorWait"/> for a free floor
/// and is skipped after that or when bubbles are off; the pets still stand facing for <see cref="QuietHold"/> at least.
/// A side that stops being present ends it at once; nothing outlives <c>start + MaxHold</c>.</para>
/// A mutable Swift struct, so a class here; the app keeps one per meeting and steps it in place.
/// <para>Not thread-safe: mutable state and no locking (the Swift value type was never shared). Create, step and
/// read it on one thread, the UI thread in the app.</para></summary>
public sealed class EncounterSession
{
    /// <summary>The whole session, from <c>start</c>: settling, the greeting and the reply.</summary>
    public const double MaxHold = 8;

    /// <summary>The hold <see cref="Command.Begin"/> is carried out with
    /// (<c>engine.BeginEncounter(facing, EngineHold)</c>): longer than <see cref="MaxHold"/>, so the session always
    /// ends first and the pets leave away from each other.</summary>
    public const double EngineHold = MaxHold + 0.5;

    /// <summary>Wait for both pets to stand facing.</summary>
    public const double SettleLimit = 1;

    /// <summary>Wait for a free floor before skipping a bubble.</summary>
    public const double FloorWait = 2;

    /// <summary>Least time the pets stand facing before they leave, measured from when the greeting stage began.</summary>
    internal const double QuietHold = 1.2;

    /// <summary>What the app carries out. Value equality, like the Swift enum.</summary>
    public abstract record Command
    {
        private Command()
        {
        }

        /// <summary><c>engine.BeginEncounter(Facing, EngineHold)</c>.</summary>
        public sealed record Begin(string Pet, Facing Facing) : Command;

        /// <summary><see cref="SpeechEvent.Greeting"/> or <see cref="SpeechEvent.GreetingReply"/>.</summary>
        public sealed record Say(string Pet, SpeechEvent Event, string OtherPet) : Command;

        /// <summary><c>engine.EndEncounter(Leave)</c>.</summary>
        public sealed record End(string Pet, Facing Leave) : Command;

        /// <summary>The session is over; record the pair when <paramref name="Recorded"/>.</summary>
        public sealed record Finished(bool Recorded) : Command;
    }

    /// <summary>What the app observed about one side this tick.</summary>
    /// <param name="IsPresent">Controller still shown and its engine reports an encounter.</param>
    /// <param name="Phase">The engine snapshot's encounter phase.</param>
    /// <param name="IsSpeaking">This pet's bubble for this session is showing.</param>
    /// <param name="FloorIsFree">No other pet holds the speech floor.</param>
    public readonly record struct Side(bool IsPresent, EncounterPhase? Phase, bool IsSpeaking, bool FloorIsFree);

    /// <summary>The left pet greets; the right pet replies.</summary>
    private enum Speaker
    {
        Left,
        Right,
    }

    private enum StageKind
    {
        Starting,
        Settling,

        /// <summary>Waiting for a free floor since <see cref="Stage.Since"/>.</summary>
        Asking,

        /// <summary>Said; waiting for the bubble to close.</summary>
        Speaking,

        /// <summary>Both bubbles done; waiting out <see cref="QuietHold"/>.</summary>
        Closing,
        Finished,
    }

    private readonly record struct Stage(StageKind Kind, Speaker Speaker = Speaker.Left, double Since = 0, bool Recorded = false);

    private readonly double _start;
    private Stage _stage = new(StageKind.Starting);

    /// <summary>When the pets were taken as standing and the greeting stage began.</summary>
    private double? _settledAt;

    /// <summary>The greeting bubble was started or skipped: the pair counts as having greeted.</summary>
    private bool _greeted;

    /// <summary>The left pet's greeting was said (not skipped): the right pet replies to it; otherwise it greets.</summary>
    private bool _greetingSaid;

    public EncounterSession(string left, string right, double start)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        Left = left;
        Right = right;
        _start = start;
    }

    public string Left { get; }

    public string Right { get; }

    /// <summary>Commands to carry out now, in order. Call once per tick until it returns
    /// <see cref="Command.Finished"/>.</summary>
    public IReadOnlyList<Command> Step(double now, Side left, Side right, bool bubblesEnabled)
    {
        if (_stage.Kind == StageKind.Finished)
        {
            return [new Command.Finished(_stage.Recorded)];
        }
        var timedOut = now >= _start + MaxHold;
        if (_stage.Kind == StageKind.Starting)
        {
            if (timedOut)
            {
                return Finish(endLeft: false, endRight: false);
            }
            _stage = new Stage(StageKind.Settling);
            return [new Command.Begin(Left, Facing.Right), new Command.Begin(Right, Facing.Left)];
        }
        if (timedOut || !left.IsPresent || !right.IsPresent)
        {
            // A hidden pet is not present but its engine may still hold: end every side still in an encounter.
            return Finish(endLeft: left.IsPresent || left.Phase is not null,
                          endRight: right.IsPresent || right.Phase is not null);
        }
        return Advance(now, left, right, bubblesEnabled);
    }

    /// <summary>Moves through as many stages as this tick allows; stops at the first that has to wait or acts.</summary>
    private IReadOnlyList<Command> Advance(double now, Side left, Side right, bool bubblesEnabled)
    {
        while (true)
        {
            switch (_stage.Kind)
            {
                case StageKind.Starting:
                case StageKind.Finished:
                    return [];
                case StageKind.Settling:
                {
                    var standing = left.Phase == EncounterPhase.Facing && right.Phase == EncounterPhase.Facing;
                    if (!(standing || now - _start >= SettleLimit))
                    {
                        return [];
                    }
                    _settledAt = now;
                    _stage = new Stage(StageKind.Asking, Speaker.Left, now);
                    break;
                }
                case StageKind.Asking:
                {
                    var speaker = _stage.Speaker;
                    var side = speaker == Speaker.Left ? left : right;
                    if (bubblesEnabled && side.FloorIsFree)
                    {
                        if (speaker == Speaker.Left)
                        {
                            _greeted = true;
                            _greetingSaid = true;
                        }
                        _stage = new Stage(StageKind.Speaking, speaker);
                        return [Say(speaker)];
                    }
                    if (bubblesEnabled && !(now - _stage.Since >= FloorWait))
                    {
                        return [];
                    }
                    if (speaker == Speaker.Left)
                    {
                        _greeted = true;
                    }
                    _stage = Next(speaker, now);
                    break;
                }
                case StageKind.Speaking:
                {
                    var speaker = _stage.Speaker;
                    var side = speaker == Speaker.Left ? left : right;
                    if (side.IsSpeaking)
                    {
                        return [];
                    }
                    _stage = Next(speaker, now);
                    break;
                }
                case StageKind.Closing:
                    if (!(now - (_settledAt ?? _start) >= QuietHold))
                    {
                        return [];
                    }
                    return Finish(endLeft: true, endRight: true);
                default:
                    throw new InvalidOperationException($"Unknown encounter stage {_stage.Kind}.");
            }
        }
    }

    private static Stage Next(Speaker speaker, double now) =>
        speaker == Speaker.Left ? new Stage(StageKind.Asking, Speaker.Right, now) : new Stage(StageKind.Closing);

    /// <summary>The right pet replies to a greeting it heard; after a skipped greeting it greets instead.</summary>
    private Command Say(Speaker speaker)
    {
        if (speaker != Speaker.Right)
        {
            return new Command.Say(Left, SpeechEvent.Greeting, Right);
        }
        return new Command.Say(Right, _greetingSaid ? SpeechEvent.GreetingReply : SpeechEvent.Greeting, Left);
    }

    /// <summary>Ends the given sides, each leaving away from the other, and closes the session.</summary>
    private IReadOnlyList<Command> Finish(bool endLeft, bool endRight)
    {
        _stage = new Stage(StageKind.Finished, Recorded: _greeted);
        var commands = new List<Command>(3);
        if (endLeft)
        {
            commands.Add(new Command.End(Left, Facing.Left));
        }
        if (endRight)
        {
            commands.Add(new Command.End(Right, Facing.Right));
        }
        commands.Add(new Command.Finished(_greeted));
        return commands;
    }
}
