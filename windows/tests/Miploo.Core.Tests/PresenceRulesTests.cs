namespace Miploo.Core.Tests;

public class PresenceRulesTests
{
    [Fact]
    public void Constants()
    {
        Assert.Equal(300, PresenceRules.AwayAfter);
        Assert.Equal(5, PresenceRules.BackBelow);
        Assert.False(new PresenceRules().IsAway);
    }

    [Fact]
    public void Hysteresis()
    {
        var rules = new PresenceRules();
        Assert.Equal(PresenceRules.Change.None, rules.Update(idleSeconds: 299));
        Assert.False(rules.IsAway);
        Assert.Equal(PresenceRules.Change.WentAway, rules.Update(idleSeconds: 300));
        Assert.True(rules.IsAway);
        Assert.Equal(PresenceRules.Change.None, rules.Update(idleSeconds: 400));
        Assert.Equal(PresenceRules.Change.None, rules.Update(idleSeconds: 6));
        Assert.True(rules.IsAway, "6 s while away: still away");
        Assert.True(rules.Update(idleSeconds: 5) == PresenceRules.Change.None, "back only below 5 s");
        Assert.Equal(PresenceRules.Change.CameBack, rules.Update(idleSeconds: 4));
        Assert.False(rules.IsAway);
        Assert.Equal(PresenceRules.Change.None, rules.Update(idleSeconds: 0));
        Assert.Equal(PresenceRules.Change.None, rules.Update(idleSeconds: 299.9));
        Assert.Equal(PresenceRules.Change.WentAway, rules.Update(idleSeconds: 301));
    }

    /// <summary>A user typing or watching with occasional input stays present however long they work.</summary>
    [Fact]
    public void SteadyInputNeverCountsAsAway()
    {
        var rules = new PresenceRules();
        for (var second = 0; second < 3_600; second++)
        {
            Assert.Equal(PresenceRules.Change.None, rules.Update(idleSeconds: second % 120));
        }
        Assert.False(rules.IsAway);
    }

    [Fact]
    public void InvalidInputChangesNothing()
    {
        foreach (var value in new[] { -1.0, -400, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            var present = new PresenceRules();
            Assert.True(present.Update(idleSeconds: value) == PresenceRules.Change.None, $"{value}");
            Assert.False(present.IsAway);

            var away = new PresenceRules();
            _ = away.Update(idleSeconds: 300);
            Assert.True(away.Update(idleSeconds: value) == PresenceRules.Change.None, $"{value}");
            Assert.True(away.IsAway);
        }
    }
}
