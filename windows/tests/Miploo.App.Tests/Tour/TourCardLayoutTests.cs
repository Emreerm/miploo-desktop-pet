using Miploo.App.Views.Tour;
using Miploo.Core;

namespace Miploo.App.Tests.Tour;

/// <summary>The card's layout in points (Swift TourCardContent.layOut, layOutStep, place and PixelButton.fittingWidth):
/// texts are measured by the platform, everything else is the Mac's arithmetic on the card's 2-point grid. Here the
/// measuring is a fake with known answers, so each number below is the Mac's rule worked by hand.</summary>
public sealed class TourCardLayoutTests
{
    /// <summary>Headings 15.5 points high, details 14.3 a line (two lines past 40 characters), 6.5 points a
    /// character wide.</summary>
    private sealed class FakeText : ICardText
    {
        public List<(string Text, double Size, bool Semibold, double Width)> Measured { get; } = [];

        public double Height(string text, double fontSize, bool semibold, double width)
        {
            Measured.Add((text, fontSize, semibold, width));
            return semibold ? 15.5 : 14.3 * (text.Length > 40 ? 2 : 1);
        }

        public double Width(string text, double fontSize, bool semibold) => text.Length * 6.5;
    }

    private static string English(L10n.TourKey key) => L10n.String(key, "en");

    [Fact]
    public void TheRowsAndSizeFollowTheMacsArithmetic()
    {
        var layout = TourCardLayout.Lay(new FakeText(), English);

        // Step 1 from row 34 (68 pt): heading at 71 (16 high), detail at 89 (29 high) to 118, Copy Prompt at
        // ceil(126 / 2) × 2 = 126, 28 high, to 154; the next step at ceil((154 + 14) / 2) = 84.
        // Step 2 from 168: heading 171–187, detail 189–218; next at ceil(232 / 2) = 116.
        // Step 3 from 232: heading 235–251, detail 253–268, Import… at 276 to 304; the last rule at ceil(318 / 2) = 159.
        Assert.Equal(new TourCardRows(185, [27, 159], [34, 84, 116]), layout.Rows);
        Assert.Equal(new CardRect(46, 126, 100, 28), layout.Copy);
        Assert.Equal(new CardRect(46, 276, 74, 28), layout.Import);
        // Done: (160 × 2) + 10 = 330 down, 344 − 16 + 2 − 54 = 276 across; the card ends at ceil((358 + 12) / 2) × 2.
        Assert.Equal(new CardRect(276, 330, 54, 28), layout.Done);
        Assert.Equal((344.0, 370.0), (layout.Width, layout.Height));
    }

    [Fact]
    public void TheLabelsAreInTheTextColumnInTheMacsFontsAndShades()
    {
        var text = new FakeText();
        var layout = TourCardLayout.Lay(text, English);

        Assert.Equal(6, layout.Labels.Count);
        var heading = layout.Labels[0];
        Assert.Equal(English(L10n.TourKey.StepCopy), heading.Text);
        Assert.Equal((13.0, true, 1.0), (heading.FontSize, heading.Semibold, heading.Alpha));
        Assert.Equal(new CardRect(48, 71, 280, 16), heading.Frame);
        Assert.Equal("1. " + English(L10n.TourKey.StepCopy), heading.AccessibleName);
        var detail = layout.Labels[1];
        Assert.Equal((12.0, false, 0.8), (detail.FontSize, detail.Semibold, detail.Alpha));
        Assert.Equal(new CardRect(48, 89, 280, 29), detail.Frame);
        Assert.Equal(new CardRect(48, 253, 280, 15), layout.Labels[5].Frame);
        // Every text is measured at the text column's width, 344 − 48 − 16 points.
        Assert.All(text.Measured, measured => Assert.Equal(280, measured.Width));
    }

    [Fact]
    public void CopyPromptIsWideEnoughForCopied()
    {
        // In Turkish "Kopyalandı" (10) is shorter than "Prompt Kopyala" (14); a longer alternate would widen it.
        var layout = TourCardLayout.Lay(new FakeText(), key => key switch
        {
            L10n.TourKey.CopyPrompt => "Copy",
            L10n.TourKey.Copied => "Copied to the clipboard",
            _ => English(key),
        });

        // ceil((23 × 6.5 + 28) / 2) × 2 = 178.
        Assert.Equal(178, layout.Copy.Width);
    }

    [Fact]
    public void AShortStepIsAsTallAsItsNumberSquare()
    {
        // Nothing measured. Step 1 ends with Copy Prompt at ceil((73 + 8) / 2) × 2 = 82 to 110, so step 2 starts at
        // ceil(124 / 2) = 62; step 2 has no button and is its number square, 22 points, so step 3 starts at
        // ceil((124 + 22 + 14) / 2) = 80.
        var layout = TourCardLayout.Lay(new ZeroText(), English);

        Assert.Equal([34, 62, 80], layout.Rows.BadgeRows);
    }

    private sealed class ZeroText : ICardText
    {
        public double Height(string text, double fontSize, bool semibold, double width) => 0;

        public double Width(string text, double fontSize, bool semibold) => 0;
    }

    [Fact]
    public void ButtonsSitOnTheTwoPointGridWhateverTheTextsMeasure()
    {
        // Every text 15 points high: step 1's detail ends at 68 + 3 + 15 + 2 + 15 = 103, so Copy Prompt starts at
        // ceil((103 + 8) / 2) × 2 = 112, not 111. "Done" is 4 × 7 + 0.5 = 28.5 wide: ceil((28.5 + 28) / 2) × 2 = 58.
        var layout = TourCardLayout.Lay(new OddText(), English);

        Assert.Equal(112, layout.Copy.Y);
        Assert.Equal(58, layout.Done.Width);
        Assert.All(new[] { layout.Copy, layout.Import, layout.Done }, button =>
        {
            Assert.Equal(0, button.Y % 2);
            Assert.Equal(0, button.Width % 2);
        });
    }

    private sealed class OddText : ICardText
    {
        public double Height(string text, double fontSize, bool semibold, double width) => 15;

        public double Width(string text, double fontSize, bool semibold) => text.Length * 7 + 0.5;
    }
}
