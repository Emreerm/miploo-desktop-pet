using Miploo.App.Bubbles;
using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Tests.Tour;

/// <summary>A pet guiding the tour (Swift PetController+Speech.swift:21-36, 180-231): it says nothing of its own, keeps
/// its touches for the tour, and shows only the tour's sticky line, outside the shared floor.</summary>
public sealed class GuideSpeechTests : IDisposable
{
    private const string HelloLine = "Hi there!";

    private readonly BubbleResources _bubbles = SpeechBubbles.Bundled();

    public void Dispose() => _bubbles.Dispose();

    private SpeechDriver Guide(string? line = HelloLine)
    {
        var driver = new SpeechDriver(_bubbles);
        driver.Stand();
        driver.Speech.BeginTour();
        if (line is not null)
        {
            driver.Speech.ShowTourLine(line);
        }
        return driver;
    }

    [Fact]
    public void BeginningTheTourClosesTheLineShowingAndFreesTheFloor()
    {
        var driver = new SpeechDriver(_bubbles);
        driver.Stand();
        driver.Pet();
        Assert.NotNull(driver.Speech.Session);

        driver.Speech.BeginTour();

        Assert.True(driver.Speech.IsGuiding);
        Assert.Null(driver.Speech.Session);
        Assert.Null(driver.Speech.Frame);
        Assert.False(driver.Floor.Arbiter.Holds("pet-1", driver.Now));
    }

    [Fact]
    public void TheTourLinePopsInOnTheNextTickAndStays()
    {
        var driver = Guide();

        var frame = Assert.IsType<BubbleFrame>(driver.Tick());
        Assert.True(frame.PopIn);
        Assert.Equal(HelloLine, driver.Speech.Session?.Text);

        // Far past any ordinary line's life: the sticky line is still up and fully typed.
        driver.Run(SpeechSession.MaximumLife + 5);
        Assert.Equal(HelloLine, driver.Speech.Session?.Text);
        var last = Assert.IsType<BubbleFrame>(driver.Speech.Frame);
        Assert.False(last.PopIn);
        Assert.Equal(HelloLine.Length, last.Image.Visible);
    }

    [Fact]
    public void TheTourLineSitsOutsideTheFloor()
    {
        var floor = new SpeechFloor();
        var driver = new SpeechDriver(_bubbles, floor);
        driver.Stand();
        driver.Speech.BeginTour();
        driver.Speech.ShowTourLine(HelloLine);
        driver.Tick();

        Assert.NotNull(driver.Speech.Frame);
        Assert.False(floor.Arbiter.Holds("pet-1", driver.Now));
        // Another pet can take the floor meanwhile; the guide's line stays.
        Assert.True(floor.Arbiter.Claim("pet-2", driver.Now, driver.Now + 5));
        driver.Tick();
        Assert.Equal(HelloLine, driver.Speech.Session?.Text);
    }

    [Fact]
    public void TheGuideSaysNothingOfItsOwnAndKeepsItsTouchesForTheTour()
    {
        var driver = Guide(line: null);

        driver.Pet();
        var said = driver.Run(30);

        Assert.Empty(said);
        Assert.Null(driver.Speech.Session);
        Assert.Contains(SpeechEvent.Petted, driver.Speech.TakeTourEvents());
        Assert.Empty(driver.Speech.TakeTourEvents());
    }

    [Fact]
    public void OnlyTouchesAreKept()
    {
        var driver = Guide(line: null);
        driver.StartDrag();
        driver.Tick();

        var events = driver.Speech.TakeTourEvents();
        Assert.Contains(SpeechEvent.PickedUp, events);
        Assert.All(events, speechEvent => Assert.True(speechEvent.IsInteractive));
    }

    [Fact]
    public void FallingAsleepIsNotKept()
    {
        var driver = Guide(line: null);
        driver.Controller.Engine.SetUserAway(true);

        driver.Run(120);

        Assert.Empty(driver.Speech.TakeTourEvents());
    }

    [Fact]
    public void TheGuideNeitherWelcomesNorGreets()
    {
        var driver = Guide(line: null);

        Assert.Null(driver.Speech.Say(SpeechEvent.WelcomedBack, driver.Now, driver.Context));
        Assert.Null(driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: ["Hi!"]));
        Assert.Null(driver.Speech.Session);
    }

    [Fact]
    public void TheTourLineFollowsTheDrag()
    {
        var driver = Guide();
        driver.Tick();

        var frame = driver.StartDrag();

        Assert.NotNull(frame);
        Assert.Equal(HelloLine, driver.Speech.Session?.Text);
    }

    [Fact]
    public void ANewTourLineReplacesTheOneShowing()
    {
        var driver = Guide();
        driver.Run(2);

        driver.Speech.ShowTourLine("Now grab me and lift!");
        Assert.Null(driver.Speech.Frame);
        var frame = driver.Tick();

        Assert.True(frame?.PopIn);
        Assert.Equal("Now grab me and lift!", driver.Speech.Session?.Text);
    }

    [Fact]
    public void AwayClosesTheTourLineForGood()
    {
        var driver = Guide();
        driver.Tick();

        driver.Context = driver.Context with { UserAway = true };
        Assert.Null(driver.Tick());
        driver.Context = driver.Context with { UserAway = false };

        // The tour shows its step again on return; until then nothing.
        Assert.Null(driver.Tick());
        Assert.Null(driver.Speech.TourLine);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ANotShownPetOrBubblesOffHideTheTourLineButKeepIt(bool shown, bool bubbles)
    {
        var driver = Guide();
        driver.Tick();

        driver.Context = driver.Context with { IsShown = shown, BubblesOn = bubbles };
        Assert.Null(driver.Tick());
        Assert.Equal(HelloLine, driver.Speech.TourLine);

        driver.Context = driver.Context with { IsShown = true, BubblesOn = true };
        Assert.True(driver.Tick()?.PopIn);
    }

    [Fact]
    public void ALineTheBubbleCannotShowShowsNothing()
    {
        var driver = Guide(new string('a', SpeechLines.MaxLength + 1));

        Assert.Null(driver.Tick());
        Assert.Null(driver.Speech.Session);
    }

    [Fact]
    public void EndingTheTourClosesTheLineAndGivesTheGuideItsSpeechBack()
    {
        var driver = Guide();
        driver.Tick();

        driver.Speech.EndTour();

        Assert.False(driver.Speech.IsGuiding);
        Assert.Null(driver.Speech.Frame);
        Assert.Null(driver.Speech.Session);
        Assert.Equal(SpeechEvent.WelcomedBack, driver.Speech.Say(SpeechEvent.WelcomedBack, driver.Now, driver.Context)?.Event);
    }

    [Fact]
    public void WithoutATourTheTourCallsDoNothing()
    {
        var driver = new SpeechDriver(_bubbles);
        driver.Stand();
        driver.Pet();
        var session = driver.Speech.Session;

        driver.Speech.ShowTourLine(HelloLine);
        driver.Speech.EndTour();

        Assert.False(driver.Speech.IsGuiding);
        Assert.Equal(session, driver.Speech.Session);
        Assert.Empty(driver.Speech.TakeTourEvents());
        Assert.Null(driver.Speech.TourLine);
    }
}
