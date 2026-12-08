using Command = Miploo.Core.TourScript.Command;
using Input = Miploo.Core.TourScript.Input;

namespace Miploo.Core.Tests;

/// <summary>Feeds a script as the app's ticker would: one tick per <see cref="TourScript.MaxTick"/> up to the asked
/// time, the asked input's events and skip only on the last tick.</summary>
internal sealed class TourDriver(double start, bool bubblesEnabled)
{
    private double _now = start;

    public TourScript Script { get; } = new(start, bubblesEnabled);

    public TourStep? CurrentStep => Script.CurrentStep;

    public bool IsFinished => Script.IsFinished;

    /// <summary>Every command from the ticks up to and including <paramref name="time"/>.</summary>
    public List<Command> Step(double time, Input input)
    {
        var quiet = input with { Events = new HashSet<SpeechEvent>(), SkipRequested = false };
        var commands = new List<Command>();
        while (time - _now > TourScript.MaxTick)
        {
            _now += TourScript.MaxTick;
            commands.AddRange(Script.Step(_now, quiet));
        }
        _now = time;
        commands.AddRange(Script.Step(time, input));
        return commands;
    }
}

/// <summary>Port of TourScriptTests.swift. The Swift <c>step</c> property is <see cref="TourScript.CurrentStep"/>
/// (C# cannot name a property and a method alike); the Swift struct copy <c>var probe = script</c> is
/// <see cref="TourScript.Clone"/>.</summary>
public class TourScriptTests
{
    private static Input MakeInput(IEnumerable<SpeechEvent>? events = null, bool guide = true, bool bubbles = true,
                                   bool away = false, bool card = false, bool skip = false) =>
        new(new HashSet<SpeechEvent>(events ?? []), guide, bubbles, away, card, skip);

    private static Input Did(params SpeechEvent[] events) => MakeInput(events);

    private static Command Show(TourStep step) => new Command.Show(step);

    private static Command Cheer(TourStep step) => new Command.Cheer(step);

    private static readonly Command OpenCard = new Command.OpenCard();
    private static readonly Command CloseCard = new Command.CloseCard();
    private static readonly Command Finished = new Command.Finished();

    /// <summary>A script started at 0 that has just shown <c>.petMe</c> (at 3 s).</summary>
    private static TourDriver AtPetMe()
    {
        var script = new TourDriver(start: 0, bubblesEnabled: true);
        Assert.Equal([Show(TourStep.Hello)], script.Step(0, MakeInput()));
        Assert.Equal([Show(TourStep.PetMe)], script.Step(3, MakeInput()));
        return script;
    }

    /// <summary>A script that has just shown <c>.liftMe</c> (at 6.5 s, after petting at 5 s).</summary>
    private static TourDriver AtLiftMe()
    {
        var script = AtPetMe();
        Assert.Equal([Cheer(TourStep.PetMe)], script.Step(5, Did(SpeechEvent.Petted)));
        Assert.Equal([Show(TourStep.LiftMe)], script.Step(6.5, MakeInput()));
        return script;
    }

    [Fact]
    public void Values()
    {
        Assert.Equal(new Dictionary<TourStep, double>
        {
            [TourStep.Hello] = 3, [TourStep.PetMe] = 20, [TourStep.LiftMe] = 20, [TourStep.DropMe] = 20,
            [TourStep.LookUp] = 2, [TourStep.MakeYourOwn] = 120,
        }, TourScript.Limits);
        Assert.Equal(1.5, TourScript.CheerPause);
    }

    [Fact]
    public void FirstCallShowsHelloAndHelloEndsAfterItsLimit()
    {
        var script = new TourDriver(start: 10, bubblesEnabled: true);
        Assert.Equal(TourStep.Hello, script.CurrentStep);
        Assert.Equal([Show(TourStep.Hello)], script.Step(10, MakeInput()));
        Assert.Empty(script.Step(12.9, MakeInput()));
        Assert.Equal([Show(TourStep.PetMe)], script.Step(13, MakeInput()));
        Assert.Equal(TourStep.PetMe, script.CurrentStep);
    }

    [Fact]
    public void TheWholeTourByTheUsersHand()
    {
        var script = AtLiftMe();
        Assert.Equal([Cheer(TourStep.LiftMe)], script.Step(8, Did(SpeechEvent.PickedUp)));
        Assert.Empty(script.Step(9.4, MakeInput()));
        Assert.Equal([Show(TourStep.DropMe)], script.Step(9.5, MakeInput()));
        Assert.Equal([Cheer(TourStep.DropMe)], script.Step(10, Did(SpeechEvent.Landed)));
        Assert.Equal([Show(TourStep.LookUp)], script.Step(11.5, MakeInput()));
        Assert.Empty(script.Step(13.4, MakeInput()));
        Assert.Equal([OpenCard, Show(TourStep.MakeYourOwn)], script.Step(13.5, MakeInput()));
        Assert.Empty(script.Step(14, MakeInput(card: true)));
        Assert.Empty(script.Step(30, MakeInput(card: true)));
        Assert.False(script.IsFinished);
        Assert.Equal([CloseCard, Finished], script.Step(31, MakeInput()));
        Assert.True(script.IsFinished);
        Assert.Null(script.CurrentStep);
        Assert.Empty(script.Step(32, MakeInput()));
    }

    [Fact]
    public void CheerPausesBeforeTheNextStep()
    {
        var script = AtPetMe();
        Assert.Equal([Cheer(TourStep.PetMe)], script.Step(5, Did(SpeechEvent.Petted)));
        Assert.Empty(script.Step(6.4, MakeInput()));
        Assert.Equal([Show(TourStep.LiftMe)], script.Step(6.5, MakeInput()));
    }

    [Fact]
    public void ATimedOutStepGivesNoCheer()
    {
        var script = AtPetMe();
        Assert.Empty(script.Step(22.9, MakeInput()));
        Assert.Equal([Show(TourStep.LiftMe)], script.Step(23, MakeInput()));
    }

    [Fact]
    public void LiftTimedOutSkipsDrop()
    {
        var script = AtLiftMe();
        Assert.Empty(script.Step(26.4, MakeInput()));
        Assert.Equal([Show(TourStep.LookUp)], script.Step(26.5, MakeInput()));
    }

    [Fact]
    public void DropTimesOut()
    {
        var script = AtLiftMe();
        Assert.Equal([Cheer(TourStep.LiftMe)], script.Step(8, Did(SpeechEvent.PickedUp)));
        Assert.Equal([Show(TourStep.DropMe)], script.Step(9.5, MakeInput()));
        Assert.Equal([Show(TourStep.LookUp)], script.Step(29.5, MakeInput()));
    }

    [Fact]
    public void PickedUpWhileAskedToPetGoesToDropWithoutCheer()
    {
        var script = AtPetMe();
        Assert.Equal([Show(TourStep.DropMe)], script.Step(4, Did(SpeechEvent.PickedUp)));
        Assert.Equal([Cheer(TourStep.DropMe)], script.Step(5, Did(SpeechEvent.Landed)));
        Assert.Equal([Show(TourStep.LookUp)], script.Step(6.5, MakeInput()));
    }

    [Fact]
    public void PickedUpWinsOverPettedInTheSameTick()
    {
        var script = AtPetMe();
        Assert.Equal([Show(TourStep.DropMe)], script.Step(4, Did(SpeechEvent.Petted, SpeechEvent.PickedUp)));
    }

    [Fact]
    public void LandedWhileAskedToLiftGoesToLookUp()
    {
        var script = AtLiftMe();
        Assert.Equal([Show(TourStep.LookUp)], script.Step(7, Did(SpeechEvent.Landed)));
    }

    [Fact]
    public void LandingDuringTheLiftCheerCompletesDrop()
    {
        var script = AtLiftMe();
        Assert.Equal([Cheer(TourStep.LiftMe)], script.Step(8, Did(SpeechEvent.PickedUp)));
        Assert.Empty(script.Step(8.5, Did(SpeechEvent.Landed)));
        Assert.Equal([Cheer(TourStep.DropMe)], script.Step(9.5, MakeInput()));
        Assert.Equal([Show(TourStep.LookUp)], script.Step(11, MakeInput()));
    }

    [Fact]
    public void PettingDuringHelloCompletesPetMe()
    {
        var script = new TourDriver(start: 0, bubblesEnabled: true);
        Assert.Equal([Show(TourStep.Hello)], script.Step(0, MakeInput()));
        Assert.Empty(script.Step(1, Did(SpeechEvent.Petted)));
        Assert.Equal([Cheer(TourStep.PetMe)], script.Step(3, MakeInput()));
        Assert.Equal([Show(TourStep.LiftMe)], script.Step(4.5, MakeInput()));
    }

    [Fact]
    public void EventsOutsideTheActionStepsAreIgnored()
    {
        var script = AtLiftMe();
        SpeechEvent[] all = [SpeechEvent.Petted, SpeechEvent.PickedUp, SpeechEvent.Landed];
        Assert.Empty(script.Step(7, Did(SpeechEvent.Petted)));
        Assert.Equal([Show(TourStep.LookUp)], script.Step(26.5, MakeInput()));
        Assert.Empty(script.Step(27, MakeInput(all)));
        Assert.Equal([OpenCard, Show(TourStep.MakeYourOwn)], script.Step(28.5, MakeInput()));
        Assert.Empty(script.Step(29, MakeInput(all, card: true)));
    }

    [Fact]
    public void MakeYourOwnTimesOutAndClosesTheCard()
    {
        var script = AtLiftMe();
        Assert.Equal([Show(TourStep.LookUp)], script.Step(26.5, MakeInput()));
        Assert.Equal([OpenCard, Show(TourStep.MakeYourOwn)], script.Step(28.5, MakeInput()));
        Assert.Empty(script.Step(148.4, MakeInput(card: true)));
        Assert.Equal([CloseCard, Finished], script.Step(148.5, MakeInput(card: true)));
    }

    [Fact]
    public void MakeYourOwnTimesOutWhenTheCardNeverOpened()
    {
        var script = AtLiftMe();
        Assert.Equal([Show(TourStep.LookUp)], script.Step(26.5, MakeInput()));
        Assert.Equal([OpenCard, Show(TourStep.MakeYourOwn)], script.Step(28.5, MakeInput()));
        Assert.Empty(script.Step(100, MakeInput())); // a card that never opened has not closed
        // the app's open flag may lag: the card that was sent open is closed
        Assert.Equal([CloseCard, Finished], script.Step(148.5, MakeInput()));
    }

    [Fact]
    public void AwayStopsTheClockAndReturnShowsTheStepAgain()
    {
        var script = AtPetMe();
        Assert.Empty(script.Step(10, MakeInput()));
        for (var now = 11.0; now <= 100; now += 1)
        {
            Assert.True(script.Step(now, MakeInput([SpeechEvent.Petted], away: true)).Count == 0, $"away at {now}");
        }
        Assert.Equal([Show(TourStep.PetMe)], script.Step(101, MakeInput()));
        Assert.Empty(script.Step(113, MakeInput()));
        Assert.Equal([Show(TourStep.LiftMe)], script.Step(114, MakeInput()));
    }

    [Fact]
    public void ReturningDuringACheerPauseGoesOn()
    {
        var script = AtPetMe();
        Assert.Equal([Cheer(TourStep.PetMe)], script.Step(5, Did(SpeechEvent.Petted)));
        Assert.Empty(script.Step(5.5, MakeInput(away: true)));
        Assert.Empty(script.Step(60, MakeInput(away: true)));
        Assert.Equal([Show(TourStep.LiftMe)], script.Step(61, MakeInput()));
    }

    [Fact]
    public void AwayDuringMakeYourOwnReshowsIt()
    {
        var script = AtLiftMe();
        Assert.Equal([Show(TourStep.LookUp)], script.Step(26.5, MakeInput()));
        Assert.Empty(script.Step(27, MakeInput(away: true)));
        Assert.Empty(script.Step(49, MakeInput(away: true)));
        Assert.Equal([Show(TourStep.LookUp)], script.Step(50, MakeInput()));
        Assert.Empty(script.Step(51.9, MakeInput())); // away time is not counted
        Assert.Equal([OpenCard, Show(TourStep.MakeYourOwn)], script.Step(52, MakeInput()));
        Assert.Empty(script.Step(53, MakeInput(away: true, card: true)));
        Assert.Empty(script.Step(499, MakeInput(away: true, card: true)));
        Assert.Equal([Show(TourStep.MakeYourOwn)], script.Step(500, MakeInput(card: true)));
        Assert.Equal([CloseCard, Finished], script.Step(501, MakeInput()));
    }

    [Fact]
    public void ALongGapCountsOneTickOnly()
    {
        var script = new TourScript(start: 0, bubblesEnabled: true);
        Assert.Equal([Show(TourStep.Hello)], script.Step(0, MakeInput()));
        Assert.Empty(script.Step(3, MakeInput())); // a 3 s gap counts as one tick
        Assert.Empty(script.Step(4, MakeInput()));
        Assert.Equal([Show(TourStep.PetMe)], script.Step(5, MakeInput()));
        Assert.Empty(script.Step(5 + 8 * 3600, MakeInput())); // the Mac slept for 8 hours
        Assert.Equal(TourStep.PetMe, script.CurrentStep);
        Assert.False(script.IsFinished);
    }

    [Fact]
    public void SkipFinishes()
    {
        var script = AtPetMe();
        Assert.Equal([Finished], script.Step(4, MakeInput(skip: true)));
        Assert.True(script.IsFinished);
        Assert.Null(script.CurrentStep);
        Assert.Empty(script.Step(5, MakeInput(skip: true)));
    }

    [Fact]
    public void SkipWithTheCardOpenClosesIt()
    {
        var script = AtLiftMe();
        Assert.Equal([Show(TourStep.LookUp)], script.Step(26.5, MakeInput()));
        Assert.Equal([OpenCard, Show(TourStep.MakeYourOwn)], script.Step(28.5, MakeInput()));
        Assert.Equal([CloseCard, Finished], script.Step(29, MakeInput(card: true, skip: true)));
    }

    [Fact]
    public void GuideGoneOrBubblesOffFinishes()
    {
        var gone = AtPetMe();
        Assert.Equal([Finished], gone.Step(4, MakeInput(guide: false)));
        var silent = AtPetMe();
        Assert.Equal([Finished], silent.Step(4, MakeInput(bubbles: false)));
        var awayAndGone = AtPetMe();
        Assert.Equal([Finished], awayAndGone.Step(4, MakeInput(guide: false, away: true)));
    }

    [Fact]
    public void EndingOnTheFirstCall()
    {
        var script = new TourDriver(start: 0, bubblesEnabled: true);
        Assert.Equal([Finished], script.Step(0, MakeInput(guide: false)));
        Assert.True(script.IsFinished);
    }

    [Fact]
    public void StartedWithBubblesOffOpensOnlyTheCard()
    {
        var script = new TourDriver(start: 0, bubblesEnabled: false);
        Assert.Equal([OpenCard], script.Step(0, MakeInput(guide: false, bubbles: false)));
        Assert.Empty(script.Step(1, MakeInput(guide: false, bubbles: false, card: true)));
        Assert.Empty(script.Step(50, MakeInput(guide: false, bubbles: false, card: true)));
        Assert.Equal([CloseCard, Finished], script.Step(51, MakeInput(guide: false, bubbles: false)));
        Assert.Empty(script.Step(52, MakeInput()));
    }

    [Fact]
    public void CardOnlyTimesOut()
    {
        var script = new TourDriver(start: 0, bubblesEnabled: false);
        Assert.Equal([OpenCard], script.Step(0, MakeInput(bubbles: false)));
        Assert.Empty(script.Step(119.9, MakeInput(bubbles: false, card: true)));
        Assert.Equal([CloseCard, Finished], script.Step(120, MakeInput(bubbles: false, card: true)));
    }

    [Fact]
    public void CardOnlySkip()
    {
        var script = new TourDriver(start: 0, bubblesEnabled: false);
        Assert.Equal([OpenCard], script.Step(0, MakeInput(bubbles: false)));
        Assert.Equal([CloseCard, Finished], script.Step(1, MakeInput(bubbles: false, card: true, skip: true)));
    }

    // Simulation

    /// <summary>The longest tour: every limit and three cheer pauses.</summary>
    private static readonly double LongestTour = TourScript.Limits.Values.Sum() + 3 * TourScript.CheerPause;

    [Fact]
    public void Bound()
    {
        Assert.Equal(189.5, LongestTour);
    }

    [Fact]
    public void AnIdleUserFinishesAfterEveryLimitButDrop()
    {
        foreach (var hertz in new[] { 30.0, 4.0 })
        {
            var dt = 1 / hertz;
            var (commands, end) = Run(dt, actLate: false);
            Assert.Equal([Show(TourStep.Hello), Show(TourStep.PetMe), Show(TourStep.LiftMe), Show(TourStep.LookUp),
                          OpenCard, Show(TourStep.MakeYourOwn), CloseCard, Finished], commands);
            Assert.True(end >= 165 - 1e-6, $"{hertz} Hz");
            Assert.True(end < 165 + dt + 1e-6, $"{hertz} Hz");
        }
    }

    [Fact]
    public void TheLatestUserFinishesAtTheBound()
    {
        foreach (var hertz in new[] { 30.0, 4.0 })
        {
            var dt = 1 / hertz;
            var (commands, end) = Run(dt, actLate: true);
            Assert.Equal([Show(TourStep.Hello), Show(TourStep.PetMe), Cheer(TourStep.PetMe), Show(TourStep.LiftMe),
                          Cheer(TourStep.LiftMe), Show(TourStep.DropMe), Cheer(TourStep.DropMe), Show(TourStep.LookUp),
                          OpenCard, Show(TourStep.MakeYourOwn), CloseCard, Finished], commands);
            Assert.True(end >= LongestTour - 1e-6, $"{hertz} Hz");
            Assert.True(end < LongestTour + dt + 1e-6, $"{hertz} Hz");
        }
    }

    /// <summary>One user, never away, with a truthful card (it opens on the tick after <c>openCard</c>, the user
    /// never closes it): idle, or acting on the very tick each action step would time out. Returns every command
    /// and when the tour finished.</summary>
    private static (List<Command> Commands, double End) Run(double dt, bool actLate)
    {
        var asks = new Dictionary<TourStep, SpeechEvent>
        {
            [TourStep.PetMe] = SpeechEvent.Petted, [TourStep.LiftMe] = SpeechEvent.PickedUp,
            [TourStep.DropMe] = SpeechEvent.Landed,
        };
        var script = new TourScript(start: 0, bubblesEnabled: true);
        var all = new List<Command>();
        var card = false;
        var opening = false;
        TourStep? asked = null;
        for (var tick = 0; tick < (int)(300 / dt); tick++)
        {
            var now = tick * dt;
            if (opening)
            {
                (card, opening) = (true, false);
            }
            var events = new List<SpeechEvent>();
            if (actLate && asked is { } step && asks.TryGetValue(step, out var ev))
            {
                var probe = script.Clone();
                _ = probe.Step(now, MakeInput(card: card));
                if (probe.CurrentStep != step)
                {
                    (events, asked) = ([ev], null);
                }
            }
            var commands = script.Step(now, MakeInput(events, card: card));
            all.AddRange(commands);
            foreach (var command in commands)
            {
                if (command is Command.Show show)
                {
                    asked = show.Step;
                }
            }
            if (commands.Contains(OpenCard))
            {
                opening = true;
            }
            if (commands.Contains(CloseCard))
            {
                card = false;
            }
            if (script.IsFinished)
            {
                return (all, now);
            }
        }
        return (all, double.PositiveInfinity);
    }

    /// <summary>Whatever the input, the tour is over once the time not spent away reaches the bound;
    /// <c>finished</c> comes exactly once, last, and nothing follows it.</summary>
    [Fact]
    public void RandomInputsAlwaysEndInTime()
    {
        foreach (var hertz in new[] { 30.0, 4.0 })
        {
            for (var seed = 0; seed < 200; seed++)
            {
                Simulate((ulong)seed, 1 / hertz);
            }
        }
    }

    /// <summary>A user with the seed's own rates per second, each possibly 0: tour events, closing the card, leaving
    /// and ending the tour (skip, guide gone, bubbles off). The card opens on the tick after <c>openCard</c>.</summary>
    private static void Simulate(ulong seed, double dt)
    {
        var rng = new SplitMix64(seed);
        double Pick(double[] rates) => rates[rng.NextIndex(rates.Length)];
        var eventRate = Pick([0, 0, 0.02, 0.2, 1]);
        var closeRate = Pick([0, 0.01, 0.1]);
        var awayRate = Pick([0, 0, 0.05]);
        var endRate = Pick([0, 0, 0.002]);
        var script = new TourScript(start: seed, bubblesEnabled: Pick([0, 1, 1, 1]) == 1);
        var (active, away, wasAway, card, opening, finishedCount) = (0.0, false, false, false, false, 0);
        for (var tick = 0; tick < (int)(LongestTour * 4 / dt); tick++)
        {
            if (tick > 0 && Chance(rng, awayRate, dt))
            {
                away = !away;
            }
            if (opening)
            {
                (card, opening) = (true, false);
            }
            else if (card && Chance(rng, closeRate, dt))
            {
                card = false;
            }
            if (tick > 0 && !away && !wasAway)
            {
                active += dt;
            }
            wasAway = away;
            var events = new HashSet<SpeechEvent>();
            foreach (var ev in new[] { SpeechEvent.Petted, SpeechEvent.PickedUp, SpeechEvent.Landed, SpeechEvent.Ambient })
            {
                if (Chance(rng, eventRate, dt))
                {
                    events.Add(ev);
                }
            }
            bool Ending() => Chance(rng, endRate, dt);
            var tickInput = MakeInput(events, guide: !Ending(), bubbles: !Ending(), away: away, card: card, skip: Ending());
            var commands = script.Step(seed + tick * dt, tickInput);
            if (commands.Contains(OpenCard))
            {
                opening = true;
            }
            if (commands.Contains(CloseCard))
            {
                card = false;
            }
            if (finishedCount > 0)
            {
                Assert.True(commands.Count == 0, $"seed {seed}: after finished");
            }
            finishedCount += commands.Count(command => command == Finished);
            if (commands.Contains(Finished))
            {
                Assert.True(commands[^1] == Finished, $"seed {seed}");
                Assert.Null(script.CurrentStep);
            }
            if (active >= LongestTour - 1e-9)
            {
                Assert.True(script.IsFinished, $"seed {seed} at {1 / dt} Hz: still running at {active} s");
                break;
            }
        }
        Assert.True(finishedCount == 1, $"seed {seed} at {1 / dt} Hz: finished {finishedCount} times");
    }

    /// <summary>True with the chance of something that happens <paramref name="perSecond"/> times a second on
    /// average, per tick.</summary>
    private static bool Chance(SplitMix64 rng, double perSecond, double dt) => rng.NextDoubleBelow(1) < perSecond * dt;

    // Fix round 1, I1: non-finite tick times count 0 s, as Swift's min/max drop a NaN. The expected commands were
    // printed by swiftc running the unmodified TourScript.swift on the same sequences.

    /// <summary>Steps a fresh script (started at 0, bubbles on, no events) through <paramref name="times"/> and
    /// returns each tick's commands.</summary>
    private static List<IReadOnlyList<Command>> Ticks(TourScript script, params double[] times) =>
        times.Select(now => script.Step(now, MakeInput())).ToList();

    [Fact]
    public void ANaNTickCountsNothingAndTheClockGoesOn()
    {
        var script = new TourScript(start: 0, bubblesEnabled: true);
        var ticks = Ticks(script, 0, 1, double.NaN, 2, 3, 4, 5);
        Assert.Equal([Show(TourStep.Hello)], ticks[0]);
        Assert.All(ticks.Skip(1).Take(4), Assert.Empty); // 1, NaN, 2 (2 - NaN is NaN: 0 s), 3
        Assert.Equal([Show(TourStep.PetMe)], ticks[5]); // hello's 3 s: 1 + 0 + 0 + 1 + 1
        Assert.Empty(ticks[6]);
        Assert.Equal(TourStep.PetMe, script.CurrentStep);
    }

    [Fact]
    public void TwoInfiniteTicksInARowCountOneTickAndTheClockGoesOn()
    {
        var script = new TourScript(start: 0, bubblesEnabled: true);
        var ticks = Ticks(script, 0, 1, double.PositiveInfinity, double.PositiveInfinity, 2, 3, 4);
        Assert.Equal([Show(TourStep.Hello)], ticks[0]);
        Assert.All(ticks.Skip(1).Take(4), Assert.Empty); // 1, inf (counts MaxTick), inf - inf (NaN: 0 s), 2 - inf (0 s)
        Assert.Equal([Show(TourStep.PetMe)], ticks[5]);
        Assert.Empty(ticks[6]);
    }

    [Fact]
    public void ANaNStartOrANegativeInfiniteTickCountsNothing()
    {
        var fromNaN = new TourScript(start: double.NaN, bubblesEnabled: true);
        var ticks = Ticks(fromNaN, 0, 1, 2, 3, 4);
        Assert.Equal([Show(TourStep.Hello)], ticks[0]);
        Assert.Equal([Show(TourStep.PetMe)], ticks[3]);

        var backwards = new TourScript(start: 0, bubblesEnabled: true);
        ticks = Ticks(backwards, 0, 1, double.NegativeInfinity, 2, 3);
        Assert.Equal([Show(TourStep.PetMe)], ticks[4]);
    }

    /// <summary>A cheer on a NaN tick carries no NaN overshoot: the pause still ends after 1.5 s.</summary>
    [Fact]
    public void ACheerOnANaNTickStillEndsItsPause()
    {
        var script = new TourScript(start: 0, bubblesEnabled: true);
        _ = Ticks(script, 0, 1, 2, 3);
        Assert.Equal([Cheer(TourStep.PetMe)], script.Step(double.NaN, Did(SpeechEvent.Petted)));
        Assert.Empty(script.Step(4, MakeInput()));
        Assert.Empty(script.Step(5, MakeInput()));
        Assert.Equal([Show(TourStep.LiftMe)], script.Step(6, MakeInput()));
    }
}
