using System.Globalization;
using Miploo.App.Bubbles;
using Miploo.App.Shell;
using Miploo.Core;
using Miploo.Core.Tests;
using ScreenRect = Avalonia.PixelRect;
using SpriteRect = Miploo.Core.PixelRect;

namespace Miploo.App.Tests;

public sealed class PetSpeechTests : IDisposable
{
    private readonly BubbleResources _bubbles = SpeechBubbles.Bundled();

    public void Dispose() => _bubbles.Dispose();

    private SpeechDriver Driver(SpeechFloor? floor = null, string id = "pet-1", double scale = 1,
                                ScreenRect? area = null, IRandomSource? rules = null, LoadedPet? pet = null,
                                double? startX = null, ulong seed = 1, PetSize size = PetSize.Medium) =>
        new(_bubbles, floor, id, scale, area, rules, pet, startX, seed, size);

    // Interactive events

    [Fact]
    public void APettedPetSpeaksAtOnce()
    {
        var driver = Driver();
        driver.Stand();

        driver.Pet();

        var session = Assert.IsType<SpeechSession>(driver.Speech.Session);
        Assert.Equal(SpeechEvent.Petted, session.Event);
        Assert.Contains(session.Text, SpeechLines.Lines(SpeechEvent.Petted, "en"));
        var frame = Assert.IsType<BubbleFrame>(driver.Speech.Frame);
        Assert.True(frame.PopIn);
        Assert.True(driver.Floor.Arbiter.Holds("pet-1", driver.Now));
    }

    [Fact]
    public void PettingReplacesThePetsOwnBubble()
    {
        var driver = Driver();
        driver.Stand();
        var welcome = driver.Speech.Say(SpeechEvent.WelcomedBack, driver.Now, driver.Context);
        Assert.Equal(SpeechEvent.WelcomedBack, welcome?.Event);

        driver.Pet();

        Assert.Equal(SpeechEvent.Petted, driver.Speech.Session?.Event);
    }

    [Fact]
    public void PickingUpReplacesAnotherBubbleOnTheSameTick()
    {
        var driver = Driver();
        driver.Stand();
        driver.Speech.Say(SpeechEvent.WelcomedBack, driver.Now, driver.Context);

        var frame = driver.StartDrag();

        Assert.NotNull(frame);
        Assert.Equal(SpeechEvent.PickedUp, driver.Speech.Session?.Event);
    }

    [Fact]
    public void ThePickedUpLineSurvivesTheDrag()
    {
        var driver = Driver(rules: new HighestRandom());
        driver.Stand();
        // HighestRandom: the last fresh line; a roll just below 1 still passes pickedUp's probability of 1.
        driver.StartDrag();
        Assert.Equal(SpeechEvent.PickedUp, driver.Speech.Session?.Event);

        driver.Run(1);

        Assert.Equal(SpeechEvent.PickedUp, driver.Speech.Session?.Event);
        Assert.NotNull(driver.Speech.Frame);
    }

    [Fact]
    public void SayRefusesWhileThePetIsHeld()
    {
        var driver = Driver();
        driver.Stand();
        driver.StartDrag();
        driver.Speech.End();

        Assert.Null(driver.Speech.Say(SpeechEvent.WelcomedBack, driver.Now, driver.Context));
        Assert.Null(driver.Speech.Frame);
    }

    // Ambient lines and the floor

    [Fact]
    public void AnAmbientLineAppearsWhenDue()
    {
        var driver = Driver();
        driver.Stand();
        Assert.Null(driver.Speech.Session);

        // LowestRandom: due 90 s after the rules were made; the pet stands or sits often enough to say it.
        var started = driver.Run(400);

        Assert.Contains(started, session => session.Event == SpeechEvent.Ambient);
        Assert.DoesNotContain(started, session => session.Event == SpeechEvent.Ambient && session.Text.Length == 0);
    }

    [Fact]
    public void NoAmbientLineWhileAnotherPetHoldsTheFloor()
    {
        var floor = new SpeechFloor();
        var driver = Driver(floor);
        driver.Stand();
        Assert.True(floor.Arbiter.Claim("pet-2", driver.Now, driver.Now + 10_000));

        var started = driver.Run(400);

        Assert.Empty(started);
        floor.Arbiter.Release("pet-2");
        Assert.Contains(driver.Run(400), session => session.Event == SpeechEvent.Ambient);
    }

    [Fact]
    public void PettingTakesTheFloorFromAnotherPetWhoseBubbleClosesOnItsNextTick()
    {
        var floor = new SpeechFloor();
        var other = Driver(floor, id: "pet-2", startX: 300);
        var driver = Driver(floor, startX: 1500);
        other.Stand();
        driver.Stand();
        Assert.NotNull(other.Speech.Say(SpeechEvent.WelcomedBack, other.Now, other.Context));
        Assert.Null(driver.Speech.Say(SpeechEvent.WelcomedBack, driver.Now, driver.Context));

        driver.Pet();
        other.Tick();

        Assert.Equal(SpeechEvent.Petted, driver.Speech.Session?.Event);
        Assert.Null(other.Speech.Session);
        Assert.Null(other.Speech.Frame);
        Assert.True(floor.Arbiter.Holds("pet-1", driver.Now));
    }

    [Fact]
    public void AnEndedBubbleFreesTheFloorForTheNextPet()
    {
        var floor = new SpeechFloor();
        var driver = Driver(floor);
        driver.Stand();
        var session = driver.Speech.Say(SpeechEvent.WelcomedBack, driver.Now, driver.Context)!.Value;

        driver.Run(session.End - driver.Now + 0.1);

        Assert.Null(driver.Speech.Session);
        Assert.True(floor.Arbiter.Claim("pet-2", driver.Now, driver.Now + 1));
    }

    [Fact]
    public void APetInAnEncounterMakesNoAmbientRemark()
    {
        var driver = Driver();
        driver.Stand();
        // Rules whose ambient line is long overdue.
        var speech = new PetSpeech(driver.Controller, driver.Floor, new SpeechRules(driver.Now - 1000, new LowestRandom()),
            _bubbles);
        Assert.True(driver.Controller.Engine.CanEncounter);
        Assert.True(driver.Controller.Engine.BeginEncounter(Facing.Right, maxHold: 8.5));

        var spoke = false;
        for (var tick = 0; tick < 5 * 30; tick++)
        {
            driver.Driver.Tick();
            Assert.NotNull(driver.Controller.Snapshot.Encounter);
            speech.Tick(driver.Now, driver.Context);
            spoke |= speech.Session is not null;
        }

        Assert.False(spoke);
    }

    // The user away

    [Fact]
    public void WhileTheUserIsAwayNoAmbientLineIsSaid()
    {
        var driver = Driver();
        driver.Stand();
        driver.Context = driver.Context with { UserAway = true };

        var started = driver.Run(400);

        Assert.DoesNotContain(started, session => session.Event == SpeechEvent.Ambient);
    }

    [Fact]
    public void WhileTheUserIsAwayFallingAsleepSpeaks()
    {
        var driver = Driver();
        driver.Stand();
        driver.Context = driver.Context with { UserAway = true };
        driver.Controller.Engine.SetUserAway(true);

        var started = driver.Run(120);

        Assert.Contains(started, session => session.Event == SpeechEvent.FellAsleep);
        Assert.All(started, session => Assert.True(session.Event is SpeechEvent.FellAsleep
            || session.Event.IsInteractive));
    }

    [Fact]
    public void WhileTheUserIsAwayPettingStillSpeaks()
    {
        var driver = Driver();
        driver.Stand();
        driver.Context = driver.Context with { UserAway = true };

        driver.Pet();

        Assert.Equal(SpeechEvent.Petted, driver.Speech.Session?.Event);
    }

    // Bubbles off, hidden, unavailable

    [Fact]
    public void WithBubblesOffNothingIsShownAndTurningThemOnStartsNoBurst()
    {
        var loads = 0;
        using var bubbles = new BubbleResources(() =>
        {
            loads++;
            return BubbleRaster.LoadBundled();
        });
        var driver = new SpeechDriver(bubbles);
        driver.Context = driver.Context with { BubblesOn = false };
        driver.Stand();

        var started = driver.Run(1000, frame => Assert.Null(frame));
        driver.Pet();
        Assert.Null(driver.Speech.Frame);
        Assert.Empty(started);
        Assert.Null(driver.Speech.Session);
        Assert.Equal(0, loads);

        driver.Leave();
        driver.Context = driver.Context with { BubblesOn = true };
        var onAt = driver.Now;
        var afterOn = new List<(double Time, SpeechSession Session)>();
        var seen = driver.Speech.Session;
        for (var tick = 0; tick < 250 * 30; tick++)
        {
            driver.Tick();
            if (driver.Speech.Session is { } session && session != seen)
            {
                afterOn.Add((driver.Now, session));
            }
            seen = driver.Speech.Session;
        }

        // The ambient timer ran out long ago: one line soon after (once the petted pet is back to idle or sit), then
        // the timers are re-armed: no two lines within the per-pet gap, no two ambient lines within the ambient
        // range's lower bound; no burst.
        Assert.NotEmpty(afterOn);
        Assert.InRange(afterOn[0].Time - onAt, 0, 2);
        Assert.DoesNotContain(afterOn, entry => entry.Session.Event == SpeechEvent.Petted);
        for (var index = 1; index < afterOn.Count; index++)
        {
            Assert.True(afterOn[index].Time - afterOn[index - 1].Time >= SpeechRules.MinimumGap - 0.001,
                $"lines {index - 1} and {index} came {afterOn[index].Time - afterOn[index - 1].Time:0.00} s apart");
        }
        var ambient = afterOn.Where(entry => entry.Session.Event == SpeechEvent.Ambient).Select(entry => entry.Time).ToList();
        for (var index = 1; index < ambient.Count; index++)
        {
            Assert.True(ambient[index] - ambient[index - 1] >= SpeechRules.AmbientRange.Lower - 0.001);
        }
    }

    [Fact]
    public void TurningBubblesOffClosesTheBubbleAndFreesTheFloor()
    {
        var driver = Driver();
        driver.Stand();
        driver.Speech.Say(SpeechEvent.WelcomedBack, driver.Now, driver.Context);

        driver.Context = driver.Context with { BubblesOn = false };
        var frame = driver.Tick();

        Assert.Null(frame);
        Assert.Null(driver.Speech.Session);
        Assert.False(driver.Floor.Arbiter.Holds("pet-1", driver.Now));
    }

    [Fact]
    public void AHiddenPetLosesItsBubbleAndComingBackIsNoEvent()
    {
        var driver = Driver(rules: new LowestRandom());
        driver.Stand();
        driver.Speech.Say(SpeechEvent.WelcomedBack, driver.Now, driver.Context);
        driver.Context = driver.Context with { IsShown = false };

        Assert.Null(driver.Tick());
        Assert.False(driver.Floor.Arbiter.Holds("pet-1", driver.Now));
        Assert.Null(driver.Speech.Say(SpeechEvent.WelcomedBack, driver.Now, driver.Context));

        // Asleep while hidden; shown again: no fellAsleep or woke line for what happened unseen.
        driver.Controller.Engine.SetUserAway(true);
        driver.Run(60);
        driver.Context = driver.Context with { IsShown = true };
        var started = driver.Run(1);
        Assert.DoesNotContain(started, session => session.Event is SpeechEvent.FellAsleep or SpeechEvent.Woke);
    }

    [Fact]
    public void EndClosesTheBubbleAndFreesTheFloor()
    {
        var driver = Driver();
        driver.Stand();
        driver.Speech.Say(SpeechEvent.WelcomedBack, driver.Now, driver.Context);

        driver.Speech.End();
        driver.Speech.End();

        Assert.Null(driver.Speech.Frame);
        Assert.Null(driver.Speech.Session);
        Assert.True(driver.Floor.Arbiter.Claim("pet-2", driver.Now, driver.Now + 1));
    }

    [Fact]
    public void WithoutBubbleArtNothingShowsNothingThrowsTheFailureIsLoggedOnceAndTheFloorStaysFree()
    {
        var log = new List<string>();
        using var bubbles = new BubbleResources(() => throw new InvalidDataException("no sprite"), log.Add);
        var driver = new SpeechDriver(bubbles);
        driver.Stand();

        Assert.Null(driver.Speech.Say(SpeechEvent.WelcomedBack, driver.Now, driver.Context));
        driver.Pet();
        var started = driver.Run(600, frame => Assert.Null(frame));

        Assert.Empty(started);
        Assert.Null(driver.Speech.Session);
        Assert.Single(log);
        Assert.Contains("InvalidDataException 0x", log[0], StringComparison.Ordinal);
        Assert.DoesNotContain("no sprite", log[0], StringComparison.Ordinal);
        Assert.True(driver.Floor.Arbiter.Claim("pet-2", driver.Now, driver.Now + 1));
    }

    [Fact]
    public void ALoaderThatThrowsAnythingMeansNoBubbles()
    {
        using var bubbles = new BubbleResources(() => throw new InvalidOperationException("skia"));
        Assert.Null(bubbles.Raster);
        Assert.Null(bubbles.Raster);
    }

    // Lines from outside

    public static TheoryData<string> Unshowable => new()
    {
        "",
        "日本語",
        "Hi 🐱!",
        "Hey 👩‍💻",
        "abcdefghijklmnopqrstuvwxyz!",
    };

    [Theory]
    [MemberData(nameof(Unshowable))]
    public void ALineTheFontCannotDrawOrThatIsEmptyOrTooLongIsNotSpoken(string text)
    {
        var driver = Driver();
        driver.Stand();

        var session = driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: [text]);

        Assert.Null(session);
        Assert.Null(driver.Speech.Frame);
        Assert.True(driver.Floor.Arbiter.Claim("pet-2", driver.Now, driver.Now + 1));
    }

    public static TheoryData<string> Showable => new()
    {
        "abcdefghijklmnopqrstuvwxyz",
        "ÇĞİÖŞÜçğıöşü abcdefghijklm",
        "Selam Boncuk! Nereye?",
        "été Café",
    };

    [Theory]
    [MemberData(nameof(Showable))]
    public void ALineOfUpToTwentySixDrawableCharactersIsSpokenAndSizedAsItIsDrawn(string text)
    {
        Assert.True(new StringInfo(text).LengthInTextElements <= SpeechLines.MaxLength);
        var driver = Driver();
        driver.Stand();

        var session = driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: [text]);
        driver.Run(session!.Value.End - driver.Now - 0.5);

        var frame = Assert.IsType<BubbleFrame>(driver.Speech.Frame);
        var raster = _bubbles.Raster!;
        var perPixel = frame.Image.PixelsPerBubblePixel;
        Assert.Equal(raster.SizeFor(text, perPixel).Width, frame.Image.Width);
        Assert.Equal(new StringInfo(text).LengthInTextElements, frame.Image.Visible);
        var image = frame.Image.Render(raster);
        Assert.Equal(frame.WindowPixelSize.Width, image.Width);
        Assert.Equal(frame.WindowPixelSize.Height, image.Height);
    }

    [Fact]
    public void AGreetingNeedsAFreeFloorAndNoBubbleShowing()
    {
        var floor = new SpeechFloor();
        var driver = Driver(floor);
        driver.Stand();
        Assert.True(floor.Arbiter.Claim("pet-2", driver.Now, driver.Now + 100));

        Assert.Null(driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: ["Hello!"]));

        floor.Arbiter.Release("pet-2");
        Assert.NotNull(driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: ["Hello!"]));
        Assert.Null(driver.Speech.Say(SpeechEvent.GreetingReply, driver.Now, driver.Context, pool: ["Hi!"]));
        Assert.Equal("Hello!", driver.Speech.Session?.Text);
    }

    // Phases

    [Fact]
    public void ThePopInLastsEightHundredthsThenTheLineIsTypedOutAsTheSessionSays()
    {
        var driver = Driver();
        driver.Stand();
        var start = driver.Now;
        var session = driver.Speech.Say(SpeechEvent.Greeting, start, driver.Context, pool: ["Hello there!"])!.Value;

        var first = driver.Speech.Frame!.Value;
        Assert.True(first.PopIn);
        Assert.True(first.Image.PopIn);
        Assert.Equal(0, first.Image.Visible);

        var seen = new List<(double Time, BubbleFrame Frame)>();
        driver.Run(session.End - start + 0.2, frame =>
        {
            if (frame is { } shown)
            {
                seen.Add((driver.Now, shown));
            }
        });

        Assert.NotEmpty(seen);
        foreach (var (time, frame) in seen)
        {
            var phase = session.Phase(time);
            Assert.Equal(time - start < SpeechSession.PopInDuration, frame.PopIn);
            Assert.Equal(phase.Kind == SpeechPhaseKind.PopIn, frame.PopIn);
            var expected = phase.Kind switch
            {
                SpeechPhaseKind.PopIn => 0,
                SpeechPhaseKind.Typing => phase.Visible,
                _ => "Hello there!".Length,
            };
            Assert.Equal(expected, frame.Image.Visible);
            // The window does not change size between the pop-in and the text.
            Assert.Equal(first.WindowPixelSize, frame.WindowPixelSize);
        }
        Assert.Contains(seen, entry => entry.Frame.Image.Visible is > 0 and < 12);
        Assert.Null(driver.Speech.Frame);
    }

    // Placement

    [Fact]
    public void TheBubbleFollowsTheWalkingPetWithoutBobbing()
    {
        // Walk frames of different heights: a bubble over each frame's own opaque area would bob.
        var walk = new LoadedAction(
            [
                TestFrames.Canvas(20, 16, new SpriteRect(4, 4, 12, 10)),
                TestFrames.Canvas(20, 16, new SpriteRect(4, 2, 12, 12)),
                TestFrames.Canvas(20, 16, new SpriteRect(4, 5, 12, 9)),
                TestFrames.Canvas(20, 16, new SpriteRect(4, 3, 12, 11)),
            ],
            new ActionTiming(4, 8), loops: true, scale: 1);
        var pet = new LoadedPet("pet-1", new Dictionary<PetAction, LoadedAction> { [PetAction.Walk] = walk },
            walkContentHeight: 10);
        var driver = Driver(pet: pet, seed: 3);
        driver.Tick();
        var session = driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: ["On my way!"])!.Value;

        var tops = new HashSet<int>();
        var lefts = new HashSet<int>();
        var frames = new HashSet<int>();
        driver.Run(session.End - driver.Now - 0.1, frame =>
        {
            Assert.NotNull(frame);
            Assert.Equal(PetAction.Walk, driver.Controller.Snapshot.Action);
            tops.Add(frame.Value.WindowPosition.Y);
            lefts.Add(frame.Value.WindowPosition.X);
            frames.Add(driver.Driver.Frame.FrameIndex);
        });

        Assert.True(frames.Count > 1, "The walk did not animate.");
        Assert.Single(tops);
        Assert.True(lefts.Count > 1, "The bubble did not follow the pet.");
        // Above the tallest frame's top: union top is row 2 of 16, 2 points of gap.
        var pose = driver.Controller.PoseRect;
        var poseTopPx = (int)Math.Round(-pose.MaxY * driver.Driver.Space.Scale);
        Assert.InRange(tops.Single() + driver.Speech.Frame!.Value.WindowPixelSize.Height, poseTopPx - 3, poseTopPx - 1);
    }

    [Theory]
    [InlineData(1.0, PetSize.Medium)]
    [InlineData(1.25, PetSize.Medium)]
    [InlineData(1.5, PetSize.Medium)]
    [InlineData(1.75, PetSize.Medium)]
    [InlineData(2.0, PetSize.Medium)]
    [InlineData(1.0, PetSize.Small)]
    [InlineData(1.25, PetSize.Small)]
    [InlineData(2.0, PetSize.Small)]
    [InlineData(1.0, PetSize.Large)]
    [InlineData(1.5, PetSize.Large)]
    [InlineData(2.0, PetSize.Large)]
    public void AtEveryScaleTheBubbleIsWholePixelsOnTheWorkAreaAndPointsAtThePet(double scale, PetSize size)
    {
        var area = new ScreenRect(-1824, 48, 1824, 1032);
        var driver = Driver(scale: scale, area: area, size: size);
        driver.Stand();
        driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: ["Selam Boncuk! Nereye?"]);
        driver.Run(1);

        var frame = driver.Speech.Frame!.Value;
        var raster = _bubbles.Raster!;
        var perPixel = BubblePlacement.PixelsPerBubblePixel(scale, size);
        Assert.Equal(perPixel, frame.Image.PixelsPerBubblePixel);
        Assert.Equal(frame.Image.Width * perPixel, frame.WindowPixelSize.Width);
        Assert.Equal(raster.Art.Height * perPixel, frame.WindowPixelSize.Height);
        Assert.InRange(frame.WindowPosition.X, area.X, area.Right - frame.WindowPixelSize.Width);
        Assert.InRange(frame.WindowPosition.Y, area.Y, area.Bottom - frame.WindowPixelSize.Height);
        // The tail's tip over the head half of the pet (facing decides which half), within a bubble pixel.
        var space = driver.Driver.Space;
        var head = BubbleLayout.HeadArea(space.ToPixelSpace(driver.Controller.PoseRect), driver.Controller.Snapshot.Facing);
        var tip = frame.WindowPosition.X + (frame.Image.TailX + raster.Art.TailTip) * perPixel;
        Assert.InRange(tip, head.MidX - 1.5 * perPixel, head.MidX + 1.5 * perPixel);
    }

    [Fact]
    public void AScaleChangeLaysTheLineOutAgain()
    {
        var driver = Driver();
        driver.Stand();
        driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: ["a/b 1/2 //"]);
        var before = driver.Tick()!.Value;

        driver.Controller.SetSpace(new ScreenSpace(SpeechDriver.Usual, 1.5));
        var after = driver.Tick()!.Value;

        Assert.Equal(2, before.Image.PixelsPerBubblePixel);
        Assert.Equal(3, after.Image.PixelsPerBubblePixel);
        Assert.Equal(_bubbles.Raster!.SizeFor("a/b 1/2 //", 3).Width, after.Image.Width);
        Assert.Equal(after.Image.Width * 3, after.WindowPixelSize.Width);
    }

    /// <summary>Issue #61: a Pet Size change while a bubble shows lays the same line out again at the new size on the
    /// next frame, keeping its session (and so its remaining time) and its tail on the pet.</summary>
    [Theory]
    [InlineData(PetSize.Small, 1)]
    [InlineData(PetSize.Large, 3)]
    public void APetSizeChangeLaysTheLineOutAgainAtTheNewSize(PetSize size, int perPixel)
    {
        var driver = Driver();
        driver.Stand();
        var session = driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: ["a/b 1/2 //"])!.Value;
        var before = driver.Tick()!.Value;

        driver.Controller.SetSize(size);
        var after = driver.Speech.Tick(driver.Now, driver.Context)!.Value;

        Assert.Equal(2, before.Image.PixelsPerBubblePixel);
        Assert.Equal(perPixel, after.Image.PixelsPerBubblePixel);
        Assert.Equal(session, driver.Speech.Session);
        Assert.Equal("a/b 1/2 //", after.Image.Text);
        var raster = _bubbles.Raster!;
        Assert.Equal(raster.SizeFor("a/b 1/2 //", perPixel).Width, after.Image.Width);
        Assert.Equal(new Avalonia.PixelSize(after.Image.Width * perPixel, raster.Art.Height * perPixel),
            after.WindowPixelSize);
        Assert.Null(BubbleFixtures.Difference(after.Image.Render(raster), driver.Speech.Render(after.Image)!));
        var space = driver.Driver.Space;
        var head = BubbleLayout.HeadArea(space.ToPixelSpace(driver.Controller.PoseRect), driver.Controller.Snapshot.Facing);
        var tip = after.WindowPosition.X + (after.Image.TailX + raster.Art.TailTip) * perPixel;
        Assert.InRange(tip, head.MidX - 1.5 * perPixel, head.MidX + 1.5 * perPixel);
    }

    /// <summary>Issue #61: the pop-in is drawn at the pet size's pixels too.</summary>
    [Theory]
    [InlineData(PetSize.Small, 2.0, 3)]
    [InlineData(PetSize.Large, 1.0, 3)]
    [InlineData(PetSize.Small, 1.0, 1)]
    public void ThePopInFollowsThePetSize(PetSize size, double scale, int perPixel)
    {
        var driver = Driver(scale: scale, size: size);
        driver.Stand();
        driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: ["Hi!"]);

        var frame = driver.Speech.Frame!.Value;

        Assert.True(frame.PopIn);
        Assert.Equal(perPixel, frame.Image.PixelsPerBubblePixel);
        var image = driver.Speech.Render(frame.Image)!;
        Assert.Equal(frame.WindowPixelSize.Width, image.Width);
        Assert.Equal(_bubbles.Raster!.Art.Height * perPixel, image.Height);
    }

    /// <summary>Issue #61: the tour's sticky line on the guide pet follows the pet size like any other line.</summary>
    [Theory]
    [InlineData(PetSize.Small, 1)]
    [InlineData(PetSize.Medium, 2)]
    [InlineData(PetSize.Large, 3)]
    public void TheTourLineFollowsThePetSize(PetSize size, int perPixel)
    {
        var driver = Driver(size: size);
        driver.Stand();
        driver.Speech.BeginTour();
        driver.Speech.ShowTourLine("Drag me!");

        var frame = driver.Tick()!.Value;

        Assert.Equal(perPixel, frame.Image.PixelsPerBubblePixel);
        Assert.Equal(_bubbles.Raster!.Art.Height * perPixel, frame.WindowPixelSize.Height);
    }

    [Fact]
    public void FramesAreEqualWhileNothingChanges()
    {
        var driver = Driver();
        driver.Stand();
        var session = driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: ["Hi!"])!.Value;
        // Into the hold: the pet stands, the text is complete.
        driver.Run(1);
        Assert.Equal(SpeechPhaseKind.Holding, session.Phase(driver.Now).Kind);

        var first = driver.Tick();
        var second = driver.Tick();

        Assert.Equal(first, second);
    }
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.75)]
    public void RenderingWithTheSpeechsLayoutEqualsAFreshRenderAtEveryStage(double scale)
    {
        var driver = Driver(scale: scale);
        driver.Stand();
        var session = driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: ["a/b 1/2 //"])!.Value;
        var raster = _bubbles.Raster!;
        var keys = new HashSet<BubbleImageKey> { driver.Speech.Frame!.Value.Image };
        driver.Run(session.End - driver.Now - 0.1, frame => keys.Add(frame!.Value.Image));

        Assert.Contains(keys, key => key.PopIn);
        Assert.Contains(keys, key => !key.PopIn && key.Visible > 0);
        foreach (var key in keys)
        {
            var image = driver.Speech.Render(key)!;
            Assert.Null(BubbleFixtures.Difference(key.Render(raster), image));
            Assert.Equal(key.Width * key.PixelsPerBubblePixel, image.Width);
            // The pop-in and the text share width and tail.
            Assert.Equal(keys.First().TailX, key.TailX);
        }
    }
    // Review I-1: combining marks and names

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public void ALineWithACombiningMarkIsSpokenOrRefusedAsTheFontSays(double scale)
    {
        const string text = "Rene\u0301e";
        Assert.Equal(6, text.Length);
        var driver = Driver(scale: scale);
        driver.Stand();
        var raster = _bubbles.Raster!;

        var session = driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: [text]);

        if (!raster.CanDraw(text))
        {
            Assert.Null(session);
            Assert.Null(driver.Speech.Frame);
            Assert.True(driver.Floor.Arbiter.Claim("pet-2", driver.Now, driver.Now + 1));
            return;
        }
        Assert.NotNull(session);
        driver.Run(session.Value.End - driver.Now - 0.3);
        var frame = Assert.IsType<BubbleFrame>(driver.Speech.Frame);
        Assert.Equal(5, new StringInfo(text).LengthInTextElements);
        Assert.Equal(5, frame.Image.Visible);
        Assert.Equal(raster.SizeFor(text, frame.Image.PixelsPerBubblePixel).Width, frame.Image.Width);
        var image = driver.Speech.Render(frame.Image)!;
        Assert.Equal(frame.WindowPixelSize.Width, image.Width);
    }

    [Theory]
    [InlineData("Bo🐶")]
    [InlineData("Bo\u0301")]
    [InlineData("Bó")]
    public void ANameGoesThroughTheGreetingWithTheFontsPredicateAndTheLineIsSpoken(string name)
    {
        var driver = Driver();
        driver.Stand();
        var raster = _bubbles.Raster!;
        var exchange = GreetingExchange.All("en").First(candidate => candidate.Opener.Named is not null);

        var text = exchange.Opener.Text(name, raster.CanDraw);

        if (raster.CanDraw(name))
        {
            Assert.Equal(exchange.Opener.Named!.Replace(GreetingExchange.NamePlaceholder, name, StringComparison.Ordinal), text);
        }
        else
        {
            Assert.Equal(exchange.Opener.Unnamed, text);
        }
        var session = driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: [text]);
        Assert.Equal(text, session?.Text);
        Assert.NotNull(driver.Speech.Frame);
    }

    [Fact]
    public void TheEmojiNameIsNotDrawable()
    {
        Assert.False(_bubbles.Raster!.CanDraw("Bo🐶"));
    }
}
