using Command = Miploo.Core.EncounterSession.Command;
using Side = Miploo.Core.EncounterSession.Side;

namespace Miploo.Core.Tests;

/// <summary>Port of EncounterSessionTests.swift. One greeting as commands: begin both, wait to face, greet, reply,
/// end; interruptions and the 8 s limit.</summary>
public class EncounterSessionTests
{
    private static Side MakeSide(EncounterPhase? phase = EncounterPhase.Facing, bool present = true,
                                 bool speaking = false, bool floor = true) =>
        new(present, phase, speaking, floor);

    private static readonly Side Gone = new(IsPresent: false, Phase: null, IsSpeaking: false, FloorIsFree: true);

    /// <summary>A session started at <paramref name="start"/> whose first step has run.</summary>
    private static EncounterSession Begun(double start = 0)
    {
        var session = new EncounterSession("a", "b", start);
        Assert.Equal([new Command.Begin("a", Facing.Right), new Command.Begin("b", Facing.Left)],
                     session.Step(start, Gone, Gone, bubblesEnabled: true));
        return session;
    }

    private static readonly Command[] Ended =
    [
        new Command.End("a", Facing.Left), new Command.End("b", Facing.Right), new Command.Finished(true),
    ];

    private static Command SayGreeting(string pet, string other) => new Command.Say(pet, SpeechEvent.Greeting, other);

    private static Command SayReply(string pet, string other) => new Command.Say(pet, SpeechEvent.GreetingReply, other);

    [Fact]
    public void Values()
    {
        Assert.Equal(8, EncounterSession.MaxHold);
        Assert.Equal(8.5, EncounterSession.EngineHold); // the engines hold longer, so the session always ends first
        Assert.Equal(1, EncounterSession.SettleLimit);
        Assert.Equal(2, EncounterSession.FloorWait);
    }

    [Fact]
    public void HappyPathInOrder()
    {
        var s = Begun();
        Assert.Equal("a", s.Left);
        Assert.Equal("b", s.Right);
        Assert.Empty(s.Step(0.1, MakeSide(EncounterPhase.Braking), MakeSide(EncounterPhase.Braking), true));
        Assert.Empty(s.Step(0.4, MakeSide(EncounterPhase.Facing), MakeSide(EncounterPhase.Braking), true));
        Assert.Equal([SayGreeting("a", "b")], s.Step(0.5, MakeSide(), MakeSide(), true));
        Assert.Empty(s.Step(0.6, MakeSide(speaking: true), MakeSide(floor: false), true));
        Assert.Empty(s.Step(2.4, MakeSide(speaking: true), MakeSide(floor: false), true));
        Assert.Equal([SayReply("b", "a")], s.Step(2.5, MakeSide(), MakeSide(), true));
        Assert.Empty(s.Step(2.6, MakeSide(floor: false), MakeSide(speaking: true), true));
        Assert.Equal(Ended, s.Step(3.5, MakeSide(), MakeSide(), true));
        Assert.Equal([new Command.Finished(true)], s.Step(3.6, MakeSide(), MakeSide(), true));
    }

    [Fact]
    public void SettleLimitStartsTheGreetingWhileStillBraking()
    {
        var s = Begun(start: 10);
        Assert.Empty(s.Step(10.99, MakeSide(EncounterPhase.Braking), MakeSide(EncounterPhase.Facing), true));
        Assert.Equal([SayGreeting("a", "b")],
                     s.Step(11, MakeSide(EncounterPhase.Braking), MakeSide(EncounterPhase.Facing), true));
    }

    [Fact]
    public void BubblesOffStandsAboutOnePointTwoSecondsThenLeaves()
    {
        var s = Begun();
        Assert.Empty(s.Step(0.3, MakeSide(), MakeSide(), bubblesEnabled: false));
        Assert.Empty(s.Step(1.49, MakeSide(), MakeSide(), bubblesEnabled: false));
        Assert.Equal(Ended, s.Step(1.5, MakeSide(), MakeSide(), bubblesEnabled: false));
    }

    [Fact]
    public void FloorNeverFreeSkipsBothBubblesAndEndsInTime()
    {
        var s = Begun();
        var now = 0.0;
        IReadOnlyList<Command> commands = [];
        for (var tick = 1; tick <= 200 && commands.Count == 0; tick++)
        {
            now = tick * 0.05;
            commands = s.Step(now, MakeSide(floor: false), MakeSide(floor: false), true);
        }
        Assert.Equal(Ended, commands); // recorded: the greeting was skipped
        // Settled on the first tick (0.05), then each bubble waited its 2 s.
        Assert.Equal(0.05 + 2 * EncounterSession.FloorWait, now, 0.05 + 1e-9);
        Assert.True(now <= EncounterSession.MaxHold);
    }

    [Fact]
    public void GreetingSkippedAfterTwoSecondsThenReplySpeaks()
    {
        var s = Begun();
        Assert.Empty(s.Step(0.2, MakeSide(floor: false), MakeSide(floor: false), true));
        Assert.Empty(s.Step(2.19, MakeSide(floor: false), MakeSide(floor: false), true));
        // nothing to reply to: the right pet greets
        Assert.Equal([SayGreeting("b", "a")], s.Step(2.2, MakeSide(floor: false), MakeSide(), true));
    }

    [Fact]
    public void SayThatNeverShowsMovesOn()
    {
        var s = Begun();
        Assert.Equal([SayGreeting("a", "b")], s.Step(0.2, MakeSide(), MakeSide(), true));
        Assert.Equal([SayReply("b", "a")], s.Step(0.25, MakeSide(), MakeSide(), true));
        Assert.Empty(s.Step(0.3, MakeSide(), MakeSide(), true));
        Assert.Equal(Ended, s.Step(1.4, MakeSide(), MakeSide(), true)); // still stood facing for 1.2 s
    }

    [Fact]
    public void BubblesTurnedOffDuringTheGreetingSkipTheReply()
    {
        var s = Begun();
        _ = s.Step(0.2, MakeSide(), MakeSide(), true);
        Assert.Empty(s.Step(0.5, MakeSide(speaking: true), MakeSide(floor: false), true));
        Assert.Empty(s.Step(0.6, MakeSide(), MakeSide(), bubblesEnabled: false));
        Assert.Equal(Ended, s.Step(1.4, MakeSide(), MakeSide(), bubblesEnabled: false));
    }

    // Interruptions

    [Fact]
    public void InterruptedBeforeAnythingIsNotRecorded()
    {
        var s = Begun();
        Assert.Equal([new Command.End("b", Facing.Right), new Command.Finished(false)],
                     s.Step(0.1, Gone, MakeSide(EncounterPhase.Braking), true));
        Assert.Equal([new Command.Finished(false)], s.Step(0.2, Gone, MakeSide(), true));
    }

    [Fact]
    public void InterruptedWhileWaitingForTheFloorIsNotRecorded()
    {
        var s = Begun();
        Assert.Empty(s.Step(0.5, MakeSide(floor: false), MakeSide(floor: false), true));
        Assert.Equal([new Command.End("a", Facing.Left), new Command.Finished(false)],
                     s.Step(1, MakeSide(floor: false), Gone, true));
    }

    [Fact]
    public void SpeakerGoneOnTheTickItCouldSpeakGetsNoSay()
    {
        var s = Begun();
        Assert.Equal([new Command.End("b", Facing.Right), new Command.Finished(false)],
                     s.Step(0.5, Gone, MakeSide(), true));
    }

    [Fact]
    public void InterruptedDuringTheGreetingIsRecorded()
    {
        var s = Begun();
        _ = s.Step(0.2, MakeSide(), MakeSide(), true);
        Assert.Equal([new Command.End("b", Facing.Right), new Command.Finished(true)],
                     s.Step(0.5, Gone, MakeSide(floor: false), true));
    }

    [Fact]
    public void InterruptedDuringTheReplyIsRecorded()
    {
        var s = Begun();
        _ = s.Step(0.2, MakeSide(), MakeSide(), true);
        _ = s.Step(2.2, MakeSide(), MakeSide(), true);
        Assert.Equal([new Command.End("a", Facing.Left), new Command.Finished(true)],
                     s.Step(2.5, MakeSide(floor: false), Gone, true));
    }

    [Fact]
    public void InterruptedAfterASkippedGreetingIsRecorded()
    {
        var s = Begun();
        _ = s.Step(0.1, MakeSide(floor: false), MakeSide(floor: false), true);
        _ = s.Step(2.1, MakeSide(floor: false), MakeSide(floor: false), true);
        Assert.Equal([new Command.End("b", Facing.Right), new Command.Finished(true)],
                     s.Step(2.2, Gone, MakeSide(floor: false), true));
    }

    [Fact]
    public void HiddenSideStillHoldingGetsItsEnd()
    {
        var s = Begun();
        var hidden = new Side(IsPresent: false, Phase: EncounterPhase.Facing, IsSpeaking: false, FloorIsFree: true);
        // a hidden pet's engine still holds; it gets its end too
        Assert.Equal([new Command.End("a", Facing.Left), new Command.End("b", Facing.Right), new Command.Finished(false)],
                     s.Step(0.5, hidden, MakeSide(), true));
        var t = Begun();
        _ = t.Step(0.2, MakeSide(), MakeSide(), true);
        var braking = new Side(IsPresent: false, Phase: EncounterPhase.Braking, IsSpeaking: false, FloorIsFree: true);
        Assert.Equal([new Command.End("a", Facing.Left), new Command.End("b", Facing.Right), new Command.Finished(true)],
                     t.Step(0.5, MakeSide(), braking, true));
    }

    [Fact]
    public void BothGoneEndsNobody()
    {
        var s = Begun();
        _ = s.Step(0.2, MakeSide(), MakeSide(), true);
        Assert.Equal([new Command.Finished(true)], s.Step(0.3, Gone, Gone, true));
    }

    // The 8 s limit

    [Fact]
    public void EndsAtMaxHoldWhateverItIsDoing()
    {
        var s = Begun(start: 5);
        _ = s.Step(5.2, MakeSide(), MakeSide(), true);
        Assert.Empty(s.Step(12.99, MakeSide(speaking: true), MakeSide(floor: false), true));
        Assert.Equal(Ended, s.Step(13, MakeSide(speaking: true), MakeSide(floor: false), true));
    }

    [Fact]
    public void EndsAtMaxHoldWhileStillBrakingUnrecorded()
    {
        var s = Begun();
        Assert.Empty(s.Step(0.5, MakeSide(EncounterPhase.Braking), MakeSide(EncounterPhase.Braking), true));
        var limited = new EncounterSession("a", "b", start: 0);
        _ = limited.Step(0, Gone, Gone, true);
        // nothing was said or skipped yet
        Assert.Equal([new Command.End("a", Facing.Left), new Command.End("b", Facing.Right), new Command.Finished(false)],
                     limited.Step(8, MakeSide(EncounterPhase.Braking), MakeSide(EncounterPhase.Braking), true));
    }

    [Fact]
    public void FourHertzTicksStillEndByMaxHold()
    {
        foreach (var (bubbles, floor, speaking) in new[] { (true, false, false), (true, true, true), (false, true, false) })
        {
            var s = Begun();
            double? finishedAt = null;
            for (var tick = 1; tick <= 60; tick++)
            {
                var now = tick * 0.25;
                var commands = s.Step(now, MakeSide(speaking: speaking, floor: floor),
                                      MakeSide(speaking: speaking, floor: floor), bubbles);
                if (commands.Contains(new Command.Finished(true)) || commands.Contains(new Command.Finished(false)))
                {
                    finishedAt = now;
                    break;
                }
            }
            Assert.True(finishedAt is not null, $"bubbles {bubbles} floor {floor}: never finished");
            Assert.True((finishedAt ?? double.PositiveInfinity) <= EncounterSession.MaxHold, $"bubbles {bubbles} floor {floor}");
        }
    }

    /// <summary>Settling 1 s and two 3 s bubbles fit inside the limit.</summary>
    [Fact]
    public void TwoRealBubblesFitTheHold()
    {
        var s = Begun();
        var said = new List<Command>();
        var ends = new Dictionary<int, double>();
        IReadOnlyList<Command> commands = [];
        for (var tick = 1; tick <= 300 && !commands.Contains(new Command.Finished(true)); tick++)
        {
            var now = tick / 30.0;
            bool Speaking(int index) => ends.TryGetValue(index, out var end) && now < end;
            commands = s.Step(now, MakeSide(EncounterPhase.Braking, speaking: Speaking(0)),
                              MakeSide(EncounterPhase.Braking, speaking: Speaking(1)), true);
            if (commands.Count > 0 && commands[0] is Command.Say say)
            {
                said.Add(commands[0]);
                ends[say.Pet == "a" ? 0 : 1] = now + 3;
            }
            Assert.True(now < EncounterSession.MaxHold, "ended by the reply, not by the limit");
        }
        Assert.Equal([SayGreeting("a", "b"), SayReply("b", "a")], said);
        Assert.Equal(Ended, commands);
    }

    [Fact]
    public void FinishedSessionOnlyRepeatsFinished()
    {
        var s = Begun();
        _ = s.Step(0.1, Gone, Gone, true);
        foreach (var now in new[] { 0.2, 1, 5, 100 })
        {
            Assert.Equal([new Command.Finished(false)], s.Step(now, MakeSide(), MakeSide(), true));
        }
    }

    [Fact]
    public void FirstStepAfterTheLimitBeginsNothing()
    {
        var s = new EncounterSession("a", "b", start: 0);
        Assert.Equal([new Command.Finished(false)], s.Step(8, Gone, Gone, true));
    }
}
