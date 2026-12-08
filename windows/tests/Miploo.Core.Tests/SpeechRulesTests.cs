namespace Miploo.Core.Tests;

/// <summary>Port of SpeechRulesTests.swift: triggers, probabilities, gap, no-repeat, ambient timer, arbiter.</summary>
public class SpeechRulesTests
{
    private static readonly SpeechEvent[] Quiet = [SpeechEvent.WelcomedBack, SpeechEvent.Greeting, SpeechEvent.GreetingReply];

    private static SpeechObservation Obs(
        BehaviorMode mode = BehaviorMode.Routine, PetAction action = PetAction.Idle, bool dragging = false) =>
        new(mode, action, dragging);

    private static SpeechRules Rules(double now, ulong seed) => new(now, new SplitMix64(seed));

    // MARK: - Triggers

    [Fact]
    public void NoPreviousObservationGivesNoEvents()
    {
        Assert.Empty(SpeechTriggers.Events(null, Obs(BehaviorMode.Petted, PetAction.Petted)));
    }

    [Fact]
    public void TriggerTable()
    {
        const BehaviorMode routine = BehaviorMode.Routine;
        const BehaviorMode falling = BehaviorMode.Falling;
        const BehaviorMode petted = BehaviorMode.Petted;
        var cases = new (SpeechObservation Previous, SpeechObservation Current, SpeechEvent[] Expected, string Name)[]
        {
            (Obs(routine, PetAction.Idle), Obs(routine, PetAction.Idle), [], "nothing changed"),
            (Obs(routine, PetAction.Idle), Obs(routine, PetAction.Walk), [], "routine action change"),
            (Obs(routine, PetAction.Idle), Obs(petted, PetAction.Petted), [SpeechEvent.Petted], "petting starts"),
            (Obs(petted, PetAction.Petted), Obs(petted, PetAction.Petted), [], "petting continues"),
            (Obs(petted, PetAction.Petted), Obs(routine, PetAction.Idle), [], "petting ends"),
            (Obs(routine, PetAction.Walk), Obs(routine, PetAction.Walk, dragging: true), [SpeechEvent.PickedUp], "drag starts"),
            (Obs(routine, PetAction.Walk, dragging: true), Obs(routine, PetAction.Walk, dragging: true), [], "drag continues"),
            (Obs(routine, PetAction.Walk, dragging: true), Obs(falling, PetAction.Fall), [], "drag ends in a fall"),
            (Obs(falling, PetAction.Fall), Obs(falling, PetAction.Fall), [], "still falling"),
            (Obs(falling, PetAction.Fall), Obs(routine, PetAction.Idle), [SpeechEvent.Landed], "fall ends"),
            (Obs(falling, PetAction.Fall), Obs(falling, PetAction.Fall, dragging: true), [SpeechEvent.PickedUp], "caught mid-fall"),
            (Obs(falling, PetAction.Fall, dragging: true), Obs(routine, PetAction.Idle), [], "placed after a catch"),
            (Obs(routine, PetAction.Idle), Obs(routine, PetAction.Sleep), [SpeechEvent.FellAsleep], "falls asleep"),
            (Obs(routine, PetAction.Sleep), Obs(routine, PetAction.Sleep), [], "keeps sleeping"),
            (Obs(routine, PetAction.Sleep), Obs(routine, PetAction.Stretch), [SpeechEvent.Woke], "wakes up"),
            (Obs(routine, PetAction.Sleep), Obs(routine, PetAction.Sleep, dragging: true), [SpeechEvent.PickedUp], "picked up asleep"),
            (Obs(routine, PetAction.Sleep, dragging: true), Obs(routine, PetAction.Idle), [], "placed after a sleeping pickup"),
            (Obs(routine, PetAction.Sleep), Obs(petted, PetAction.Petted), [SpeechEvent.Petted], "petted out of sleep"),
        };
        foreach (var (previous, current, expected, name) in cases)
        {
            Assert.True(expected.SequenceEqual(SpeechTriggers.Events(previous, current)), name);
        }
    }

    // MARK: - Probabilities

    [Fact]
    public void InteractiveEventsArePettedPickedUpAndLanded()
    {
        Assert.Equal(
            [SpeechEvent.Petted, SpeechEvent.PickedUp, SpeechEvent.Landed],
            SpeechEvent.AllCases.Where(e => e.IsInteractive));
    }

    [Fact]
    public void CertainEventsAlwaysSpeakOutsideTheGap()
    {
        for (ulong seed = 0; seed < 200; seed++)
        {
            foreach (var ev in new[] { SpeechEvent.Petted, SpeechEvent.PickedUp, SpeechEvent.Landed, SpeechEvent.Ambient })
            {
                var rules = Rules(0, seed);
                Assert.True(rules.Line(ev, 50, "en") is not null, $"{ev} seed {seed}");
            }
        }
    }

    [Fact]
    public void UncertainEventsSpeakAtTheirRate()
    {
        foreach (var (ev, rate) in new[] { (SpeechEvent.FellAsleep, 0.6), (SpeechEvent.Woke, 0.7) })
        {
            var spoken = 0;
            for (ulong seed = 0; seed < 2000; seed++)
            {
                var rules = Rules(0, seed);
                if (rules.Line(ev, 50, "en") is not null)
                {
                    spoken++;
                }
            }
            Assert.Equal(rate, spoken / 2000.0, 0.1);
        }
    }

    [Fact]
    public void RefusedRollStartsNoGapAndKeepsAmbientDue()
    {
        ulong? found = null;
        for (ulong candidate = 0; candidate < 500 && found is null; candidate++)
        {
            if (Rules(0, candidate).Line(SpeechEvent.Woke, 300, "en") is null)
            {
                found = candidate;
            }
        }
        Assert.NotNull(found);
        var rules = Rules(0, found.Value);
        Assert.Null(rules.Line(SpeechEvent.Woke, 300, "en"));
        Assert.True(rules.AmbientDue(300, Obs()));
        Assert.NotNull(rules.Line(SpeechEvent.Landed, 301, "en"));
    }

    // MARK: - Gap and repeats

    [Fact]
    public void GapBetweenLines()
    {
        var rules = Rules(0, 1);
        Assert.NotNull(rules.Line(SpeechEvent.Ambient, 100, "en"));
        Assert.Null(rules.Line(SpeechEvent.Ambient, 119.9, "en"));
        Assert.Null(rules.Line(SpeechEvent.FellAsleep, 110, "en"));
        Assert.NotNull(rules.Line(SpeechEvent.Ambient, 120, "en"));
    }

    // MARK: - Interactive events

    [Fact]
    public void LiftThenLandTwoSecondsApartBothSpeak()
    {
        for (ulong seed = 0; seed < 200; seed++)
        {
            var rules = Rules(0, seed);
            Assert.True(rules.Line(SpeechEvent.PickedUp, 100, "en") is not null, $"lift, seed {seed}");
            Assert.True(rules.Line(SpeechEvent.Landed, 102, "en") is not null, $"land, seed {seed}");
        }
    }

    [Fact]
    public void ThreePettingsThreeSecondsApartAllSpeakWithoutRepeating()
    {
        foreach (var language in new[] { "en", "tr" })
        {
            for (ulong seed = 0; seed < 200; seed++)
            {
                var rules = Rules(0, seed);
                string? previous = null;
                foreach (var now in new[] { 100.0, 103, 106 })
                {
                    var line = rules.Line(SpeechEvent.Petted, now, language);
                    Assert.True(line is not null, $"{language} seed {seed} at {now}");
                    Assert.True(line != previous, $"{language} seed {seed} at {now}");
                    previous = line;
                }
            }
        }
    }

    [Fact]
    public void InteractiveLineStartsTheGapAndRearmsAmbient()
    {
        var wokeAfterGap = 0;
        for (ulong seed = 0; seed < 200; seed++)
        {
            var rules = Rules(0, seed);
            Assert.NotNull(rules.Line(SpeechEvent.Petted, 500, "en"));
            Assert.True(rules.Line(SpeechEvent.Woke, 519.9, "en") is null, $"seed {seed}");
            Assert.False(rules.AmbientDue(589.9, Obs()), $"seed {seed}");
            Assert.True(rules.AmbientDue(740, Obs()), $"seed {seed}");
            if (rules.Line(SpeechEvent.Woke, 520, "en") is not null)
            {
                wokeAfterGap++;
            }
        }
        Assert.True(wokeAfterGap > 0, "woke speaks again once the gap is over");
    }

    [Fact]
    public void NoLineTwiceInARow()
    {
        foreach (var language in new[] { "en", "tr" })
        {
            var rules = Rules(0, 7);
            string? previous = null;
            for (var step = 0; step < 500; step++)
            {
                var ev = step % 3 == 0 ? SpeechEvent.Ambient : SpeechEvent.Landed;
                var line = rules.Line(ev, step * 20.0, language);
                Assert.NotNull(line);
                Assert.True(line != previous, $"step {step}");
                previous = line;
            }
        }
    }

    [Fact]
    public void LinesComeFromTheEventsPoolInTheLanguage()
    {
        var rules = Rules(0, 3);
        var turkish = rules.Line(SpeechEvent.Petted, 0, "tr-TR");
        Assert.NotNull(turkish);
        Assert.Contains(turkish, SpeechLines.Lines(SpeechEvent.Petted, "tr-TR"));
        var english = rules.Line(SpeechEvent.Landed, 30, "en-US");
        Assert.Contains(english ?? "missing", SpeechLines.Lines(SpeechEvent.Landed, "en-US"));
    }

    // MARK: - Welcome and greetings

    [Fact]
    public void IgnoresGapForInteractiveEventsWelcomeAndGreetings()
    {
        Assert.Equal(
            [
                SpeechEvent.Petted, SpeechEvent.PickedUp, SpeechEvent.Landed, SpeechEvent.WelcomedBack,
                SpeechEvent.Greeting, SpeechEvent.GreetingReply,
            ],
            SpeechEvent.AllCases.Where(e => e.IgnoresGap));
        Assert.True(Quiet.All(e => !e.IsInteractive), "they never take the floor");
    }

    [Fact]
    public void TriggersNeverProduceWelcomeOrGreetings()
    {
        var all = new List<SpeechObservation>();
        foreach (var mode in new[] { BehaviorMode.Routine, BehaviorMode.Falling, BehaviorMode.Petted })
        {
            foreach (var action in PetAction.AllCases)
            {
                foreach (var dragging in new[] { false, true })
                {
                    all.Add(Obs(mode, action, dragging));
                }
            }
        }
        foreach (var previous in all)
        {
            foreach (var current in all)
            {
                var events = SpeechTriggers.Events(previous, current);
                Assert.True(events.All(e => !Quiet.Contains(e)), $"{previous} -> {current}");
            }
        }
    }

    [Fact]
    public void WelcomeAndGreetingsAlwaysSpeakInsideTheGap()
    {
        for (ulong seed = 0; seed < 200; seed++)
        {
            foreach (var ev in Quiet)
            {
                var rules = Rules(0, seed);
                Assert.NotNull(rules.Line(SpeechEvent.Ambient, 100, "en"));
                Assert.True(rules.Line(ev, 101, "en", hour: 9, isFirstReturnToday: true, pool: null) is not null,
                    $"{ev} seed {seed}");
                Assert.True(rules.Line(ev, 102, "tr", hour: 23, isFirstReturnToday: false, pool: null) is not null,
                    $"{ev} seed {seed} again");
            }
        }
    }

    [Fact]
    public void WelcomeAndGreetingsStartTheGapForOthers()
    {
        foreach (var ev in Quiet)
        {
            var rules = Rules(0, 4);
            Assert.NotNull(rules.Line(ev, 100, "en", hour: 15, isFirstReturnToday: false, pool: null));
            Assert.True(
                rules.Line(SpeechEvent.Ambient, 119.9, "en", hour: 15, isFirstReturnToday: false, pool: null) is null,
                $"{ev}");
            Assert.False(rules.AmbientDue(189.9, Obs()), $"{ev} rearms ambient");
            Assert.True(
                rules.Line(SpeechEvent.Ambient, 120, "en", hour: 15, isFirstReturnToday: false, pool: null) is not null,
                $"{ev}");
        }
    }

    [Fact]
    public void WelcomeAndGreetingsNeverRepeatALineInARow()
    {
        foreach (var language in new[] { "en", "tr" })
        {
            foreach (var ev in Quiet)
            {
                var rules = Rules(0, 11);
                string? previous = null;
                for (var step = 0; step < 300; step++)
                {
                    var line = rules.Line(ev, step, language, hour: step % 24, isFirstReturnToday: step % 2 == 0,
                        pool: null);
                    Assert.NotNull(line);
                    Assert.True(line != previous, $"{ev} {language} step {step}");
                    previous = line;
                }
            }
        }
    }

    [Fact]
    public void GivenPoolIsUsedAndNotRepeated()
    {
        var pool = GreetingExchange.All("tr").Select(e => e.Opener.Text("Tarçın", _ => true)).ToList();
        var rules = Rules(0, 8);
        string? previous = null;
        for (var step = 0; step < 100; step++)
        {
            var line = rules.Line(SpeechEvent.Greeting, step, "tr", hour: 12, isFirstReturnToday: false, pool: pool);
            Assert.True(pool.Contains(line ?? "missing"), $"step {step}");
            Assert.True(line != previous, $"step {step}");
            previous = line;
        }
    }

    [Fact]
    public void OneLinePoolSpeaksOnceThenWaitsForAnotherLine()
    {
        var rules = Rules(0, 8);
        Assert.Equal("Hi, Bo!",
            rules.Line(SpeechEvent.Greeting, 0, "en", hour: 12, isFirstReturnToday: false, pool: ["Hi, Bo!"]));
        Assert.Null(rules.Line(SpeechEvent.Greeting, 1, "en", hour: 12, isFirstReturnToday: false, pool: ["Hi, Bo!"]));
        Assert.Null(rules.Line(SpeechEvent.Greeting, 2, "en", hour: 12, isFirstReturnToday: false, pool: []));
    }

    [Fact]
    public void HourPicksThePool()
    {
        for (ulong seed = 0; seed < 100; seed++)
        {
            var rules = Rules(0, seed);
            var night = rules.Line(SpeechEvent.Ambient, 100, "en", hour: 2, isFirstReturnToday: false, pool: null);
            Assert.True(
                SpeechLines.Lines(SpeechEvent.Ambient, "en", hour: 2, isFirstReturnToday: false).Contains(night ?? "missing"),
                $"seed {seed}");
            var welcome = rules.Line(SpeechEvent.WelcomedBack, 101, "en", hour: 8, isFirstReturnToday: true, pool: null);
            Assert.True(SpeechLines.MorningWelcome("en").Contains(welcome ?? "missing"), $"seed {seed}");
        }
    }

    [Fact]
    public void OldEntryUsesTheGeneralPools()
    {
        for (ulong seed = 0; seed < 200; seed++)
        {
            var rules = Rules(0, seed);
            var index = 0;
            foreach (var ev in SpeechEvent.AllCases)
            {
                var line = rules.Line(ev, 100 + 30 * (double)index, "en");
                index++;
                if (line is null)
                {
                    continue;
                }
                Assert.True(SpeechLines.Lines(ev, "en").Contains(line), $"{ev} seed {seed}");
            }
            Assert.True(rules.Line(SpeechEvent.Greeting, 1000.5, "en") is not null, $"gap ignored, seed {seed}");
        }
    }

    // MARK: - Ambient

    [Fact]
    public void FirstAmbientIsDueBetween90And240Seconds()
    {
        for (ulong seed = 0; seed < 300; seed++)
        {
            var rules = Rules(1000, seed);
            Assert.False(rules.AmbientDue(1089.9, Obs()), $"seed {seed}");
            Assert.True(rules.AmbientDue(1240, Obs()), $"seed {seed}");
        }
    }

    [Fact]
    public void AmbientDueOnlyWhenIdleOrSittingInRoutine()
    {
        var rules = Rules(0, 5);
        Assert.True(rules.AmbientDue(300, Obs(BehaviorMode.Routine, PetAction.Idle)));
        Assert.True(rules.AmbientDue(300, Obs(BehaviorMode.Routine, PetAction.Sit)));
        foreach (var action in new[] { PetAction.Walk, PetAction.Run, PetAction.Stretch, PetAction.Sleep })
        {
            Assert.False(rules.AmbientDue(300, Obs(BehaviorMode.Routine, action)), $"{action}");
        }
        Assert.False(rules.AmbientDue(300, Obs(BehaviorMode.Routine, PetAction.Idle, dragging: true)));
        Assert.False(rules.AmbientDue(300, Obs(BehaviorMode.Petted, PetAction.Idle)));
        Assert.False(rules.AmbientDue(300, Obs(BehaviorMode.Falling, PetAction.Idle)));
    }

    [Fact]
    public void SpokenLineRearmsTheAmbientTimer()
    {
        for (ulong seed = 0; seed < 100; seed++)
        {
            var rules = Rules(0, seed);
            Assert.NotNull(rules.Line(SpeechEvent.Landed, 500, "en"));
            Assert.False(rules.AmbientDue(589.9, Obs()), $"seed {seed}");
            Assert.True(rules.AmbientDue(740, Obs()), $"seed {seed}");
        }
    }

    [Fact]
    public void AmbientLineStillRespectsTheGap()
    {
        var rules = Rules(0, 2);
        Assert.NotNull(rules.Line(SpeechEvent.Landed, 10, "en"));
        Assert.Null(rules.Line(SpeechEvent.Ambient, 20, "en"));
        Assert.NotNull(rules.Line(SpeechEvent.Ambient, 30, "en"));
    }

    // MARK: - One hour of chatter

    [Fact]
    public void OneHourOfAnIdlePetStaysQuietEnough()
    {
        var rules = Rules(0, 42);
        var driver = new SplitMix64(99);
        var idle = Obs(BehaviorMode.Routine, PetAction.Idle);
        SpeechEvent[] touches =
            [SpeechEvent.Petted, SpeechEvent.PickedUp, SpeechEvent.Landed, SpeechEvent.FellAsleep, SpeechEvent.Woke];
        var spoken = new List<(double Time, string Line, SpeechEvent Event)>();
        const double dt = 0.1;
        for (var tick = 0; tick < 36_000; tick++)
        {
            var now = tick * dt;
            SpeechEvent? ev = null;
            if (driver.NextDoubleBelow(1) < 1.0 / 1800)
            {
                ev = touches[driver.NextIndex(touches.Length)];
            }
            else if (rules.AmbientDue(now, idle))
            {
                ev = SpeechEvent.Ambient;
            }
            if (ev is { } said && rules.Line(said, now, "tr") is { } line)
            {
                spoken.Add((now, line, said));
            }
        }
        Assert.True(spoken.Count(b => b.Event == SpeechEvent.Ambient) > 5);
        Assert.True(spoken.Count(b => b.Event != SpeechEvent.Ambient) > 5);
        var previousTime = 0.0;
        string? previousLine = null;
        for (var index = 0; index < spoken.Count; index++)
        {
            var bubble = spoken[index];
            // Interactive events ignore the gap; every other line waits 20 s after the last one.
            if (index > 0 && !bubble.Event.IsInteractive)
            {
                Assert.True(bubble.Time - previousTime >= 20, $"bubble {index}");
            }
            if (bubble.Event == SpeechEvent.Ambient)
            {
                Assert.True(bubble.Time - previousTime >= 90, $"ambient {index}");
            }
            Assert.True(bubble.Line != previousLine, $"bubble {index}");
            previousTime = bubble.Time;
            previousLine = bubble.Line;
        }
    }

    // MARK: - Arbiter

    [Fact]
    public void ArbiterGrantsOneClaimAtATime()
    {
        var arbiter = new SpeechArbiter();
        Assert.True(arbiter.Claim("a", now: 0, until: 5));
        Assert.False(arbiter.Claim("b", now: 0, until: 5), "same tick, second pet");
        Assert.False(arbiter.Claim("b", now: 4.9, until: 9));
        arbiter.Release("a");
        Assert.True(arbiter.Claim("b", now: 4.9, until: 9));
        Assert.False(arbiter.Claim("a", now: 5, until: 10));
    }

    [Fact]
    public void HolderCanExtendItsClaim()
    {
        var arbiter = new SpeechArbiter();
        Assert.True(arbiter.Claim("a", now: 0, until: 5));
        Assert.True(arbiter.Claim("a", now: 1, until: 8));
        Assert.False(arbiter.Claim("b", now: 6, until: 10));
        Assert.True(arbiter.Claim("b", now: 8, until: 12));
    }

    [Fact]
    public void ExpiredClaimIsFree()
    {
        var arbiter = new SpeechArbiter();
        Assert.True(arbiter.Claim("a", now: 0, until: 5));
        Assert.True(arbiter.Claim("b", now: 5.1, until: 9));
    }

    [Fact]
    public void TakeOverTheFloorFromAnotherPet()
    {
        var arbiter = new SpeechArbiter();
        Assert.True(arbiter.Claim("a", now: 0, until: 5));
        Assert.True(arbiter.Holds("a", now: 1));
        arbiter.Take("b", until: 6);
        Assert.False(arbiter.Holds("a", now: 1), "the old holder lost the floor");
        Assert.True(arbiter.Holds("b", now: 1));
        Assert.False(arbiter.Claim("a", now: 2, until: 7), "the old holder cannot claim it back");
        arbiter.Release("a");
        Assert.True(arbiter.Holds("b", now: 2), "the old holder's release frees nothing");
        Assert.False(arbiter.Holds("b", now: 6), "an expired claim is held by nobody");
    }

    [Fact]
    public void NonInteractiveClaimRefusedWhileAnotherHolds()
    {
        var arbiter = new SpeechArbiter();
        arbiter.Take("a", until: 5);
        Assert.False(arbiter.Claim("b", now: 1, until: 6));
        Assert.True(arbiter.Holds("a", now: 1));
        Assert.False(arbiter.Holds("b", now: 1));
    }

    [Fact]
    public void ReleaseByAnotherPetKeepsTheClaim()
    {
        var arbiter = new SpeechArbiter();
        Assert.True(arbiter.Claim("a", now: 0, until: 5));
        arbiter.Release("b");
        Assert.False(arbiter.Claim("b", now: 1, until: 5));
    }
}
