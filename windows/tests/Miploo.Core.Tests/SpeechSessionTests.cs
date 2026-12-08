using System.Globalization;
using System.Text;

namespace Miploo.Core.Tests;

/// <summary>Port of SpeechSessionTests.swift: pop-in, typewriter, hold and the survival rule.</summary>
public class SpeechSessionTests
{
    private const double Start = 100;

    [Fact]
    public void PopsInFirst()
    {
        var session = new SpeechSession("Hop!", SpeechEvent.PickedUp, Start);
        Assert.Equal(SpeechPhase.PopIn, session.Phase(Start));
        Assert.Equal(SpeechPhase.PopIn, session.Phase(Start + 0.079));
        Assert.NotEqual(SpeechPhase.PopIn, session.Phase(Start + 0.08));
    }

    [Fact]
    public void TypingCountsCharactersAt30PerSecond()
    {
        const string text = "Çok güzel!";
        Assert.Equal(10, new StringInfo(text).LengthInTextElements);
        Assert.True(Encoding.UTF8.GetByteCount(text) > 10);
        var session = new SpeechSession(text, SpeechEvent.Petted, Start);
        var typingStart = Start + SpeechSession.PopInDuration;
        Assert.Equal(SpeechPhase.Typing(1), session.Phase(typingStart));
        Assert.Equal(SpeechPhase.Typing(1), session.Phase(typingStart + 0.5 / 30));
        Assert.Equal(SpeechPhase.Typing(2), session.Phase(typingStart + 1.5 / 30));
        Assert.Equal(SpeechPhase.Typing(5), session.Phase(typingStart + 4.5 / 30));
        Assert.Equal(SpeechPhase.Typing(10), session.Phase(typingStart + 9.5 / 30));
        Assert.Equal(SpeechPhase.Holding, session.Phase(typingStart + 10.5 / 30));
    }

    [Fact]
    public void HoldsForReadingTimeThenCloses()
    {
        const string text = "Çok güzel!";
        var session = new SpeechSession(text, SpeechEvent.Petted, Start);
        var holdStart = Start + SpeechSession.PopInDuration + 10.0 / 30;
        var hold = 1.8 + 0.05 * 10;
        Assert.Equal(holdStart + hold, session.End, 1e-9);
        Assert.Equal(SpeechPhase.Holding, session.Phase(holdStart + 0.01));
        Assert.Equal(SpeechPhase.Holding, session.Phase(session.End - 0.01));
        Assert.Equal(SpeechPhase.Closed, session.Phase(session.End));
        Assert.Equal(SpeechPhase.Closed, session.Phase(session.End + 10));
    }

    [Fact]
    public void LongestLineLivesAtMostFiveSeconds()
    {
        var text = string.Concat(Enumerable.Repeat("ş", SpeechLines.MaxLength));
        var session = new SpeechSession(text, SpeechEvent.Ambient, Start);
        Assert.True(session.End - Start <= SpeechSession.MaximumLife);
        Assert.True(session.End - Start > 1.8);
    }

    [Fact]
    public void OverlongTextIsCappedAtMaximumLife()
    {
        var session = new SpeechSession(new string('a', 200), SpeechEvent.Ambient, Start);
        Assert.Equal(SpeechSession.MaximumLife, session.End - Start, 1e-9);
    }

    [Fact]
    public void EveryShippedLineLivesAtMostFiveSeconds()
    {
        foreach (var language in new[] { "en", "tr" })
        {
            foreach (var ev in SpeechEvent.AllCases)
            {
                foreach (var line in SpeechLines.Lines(ev, language))
                {
                    var session = new SpeechSession(line, ev, 0);
                    Assert.True(session.End <= SpeechSession.MaximumLife, line);
                }
            }
        }
    }

    [Fact]
    public void SurvivesTable()
    {
        var cases = new (SpeechEvent Event, bool Enabled, bool Shown, bool Dragging, bool Expected, string Name)[]
        {
            (SpeechEvent.Ambient, true, true, false, true, "normal"),
            (SpeechEvent.Ambient, false, true, false, false, "bubbles switched off"),
            (SpeechEvent.Ambient, true, false, false, false, "pet hidden or unloaded"),
            (SpeechEvent.Ambient, true, true, true, false, "drag began"),
            (SpeechEvent.Landed, true, true, true, false, "drag began after landing"),
            (SpeechEvent.PickedUp, true, true, true, true, "pickedUp bubble rides the drag"),
            (SpeechEvent.PickedUp, false, true, true, false, "pickedUp, bubbles off"),
            (SpeechEvent.PickedUp, true, false, true, false, "pickedUp, pet hidden"),
            (SpeechEvent.Petted, true, true, false, true, "petting"),
        };
        foreach (var (ev, enabled, shown, dragging, expected, name) in cases)
        {
            var session = new SpeechSession("Hi", ev, 0);
            Assert.True(session.Survives(enabled, shown, dragging) == expected, name);
        }
    }

    // C#-only: Swift counts grapheme clusters; a combining mark or an emoji with a skin tone is one character.
    [Fact]
    public void CountsGraphemeClustersNotUtf16Units()
    {
        const string text = "é👍🏽"; // é as e + combining acute, thumbs up + skin tone: 2 characters
        var session = new SpeechSession(text, SpeechEvent.Petted, 0);
        var typingStart = SpeechSession.PopInDuration;
        Assert.Equal(SpeechPhase.Typing(2), session.Phase(typingStart + 1.5 / 30));
        Assert.Equal(SpeechPhase.Holding, session.Phase(typingStart + 2.5 / 30));
        Assert.Equal(typingStart + 2.0 / 30 + 1.8 + 0.05 * 2, session.End, 1e-9);
    }
}
