using Miploo.App.Shell;

namespace Miploo.App.Tests;

public sealed class SpeechFloorTests : IDisposable
{
    private readonly BubbleResources _bubbles = SpeechBubbles.Bundled();

    public void Dispose() => _bubbles.Dispose();

    [Fact]
    public void OneBubbleAtATimeAcrossPets()
    {
        var floor = new SpeechFloor();
        var first = new SpeechDriver(_bubbles, floor, "pet-1", startX: 300);
        var second = new SpeechDriver(_bubbles, floor, "pet-2", startX: 1500);
        first.Stand();
        second.Stand();
        var shownAtOnce = 0;

        // Both pets' ambient lines come due; ticks interleave as on the shared ticker.
        for (var tick = 0; tick < 600 * 30; tick++)
        {
            first.Tick();
            second.Tick();
            if (first.Speech.Frame is not null && second.Speech.Frame is not null)
            {
                shownAtOnce++;
            }
        }

        Assert.Equal(0, shownAtOnce);
    }

    [Fact]
    public void BothPetsGetToSpeak()
    {
        var floor = new SpeechFloor();
        var first = new SpeechDriver(_bubbles, floor, "pet-1", startX: 300);
        var second = new SpeechDriver(_bubbles, floor, "pet-2", startX: 1500);
        first.Stand();
        second.Stand();
        var spoke = new HashSet<string>();

        for (var tick = 0; tick < 600 * 30; tick++)
        {
            first.Tick();
            second.Tick();
            if (first.Speech.Session is not null)
            {
                spoke.Add("pet-1");
            }
            if (second.Speech.Session is not null)
            {
                spoke.Add("pet-2");
            }
        }

        Assert.Equal(["pet-1", "pet-2"], spoke.Order());
    }

    [Fact]
    public void ARemovedPetFreesTheFloor()
    {
        var floor = new SpeechFloor();
        var driver = new SpeechDriver(_bubbles, floor);
        driver.Stand();
        Assert.NotNull(driver.Speech.Say(Miploo.Core.SpeechEvent.WelcomedBack, driver.Now, driver.Context));
        Assert.False(floor.Arbiter.Claim("pet-2", driver.Now, driver.Now + 1));

        driver.Speech.End();

        Assert.True(floor.Arbiter.Claim("pet-2", driver.Now, driver.Now + 1));
    }
}
