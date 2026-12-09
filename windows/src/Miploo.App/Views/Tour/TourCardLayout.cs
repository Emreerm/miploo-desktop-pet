using Miploo.Core;

namespace Miploo.App.Views.Tour;

/// <summary>Measures the card's texts in the system font, in points (the Mac's <c>sizeThatFits</c> and
/// <c>NSString.size(withAttributes:)</c>).</summary>
public interface ICardText
{
    /// <summary>The height of <paramref name="text"/> wrapped to <paramref name="width"/>.</summary>
    double Height(string text, double fontSize, bool semibold, double width);

    /// <summary>The width of <paramref name="text"/> on one line.</summary>
    double Width(string text, double fontSize, bool semibold);
}

/// <summary>A rectangle in points from the card's top-left corner (tail at the top, as on the Mac).</summary>
public readonly record struct CardRect(double X, double Y, double Width, double Height)
{
    public double Bottom => Y + Height;
}

/// <summary>One text on the card: a step's heading or detail.</summary>
/// <param name="AccessibleName">What a screen reader says: the heading with its number ("1. Copy the prompt").</param>
/// <param name="Alpha">The ink's opacity (details are 0.8).</param>
public sealed record CardLabel(string Text, string AccessibleName, double FontSize, bool Semibold, double Alpha,
                               CardRect Frame);

/// <summary>The card's layout in points (Swift <c>TourCardContent.layOut</c>, TourCardContent.swift:43-118, and
/// <c>PixelButton.fittingWidth</c>): the paw and title row, a rule, three numbered steps (heading and detail in the
/// system font, Copy Prompt under step 1 and Import… under step 3), another rule and Done at the bottom right, all on
/// the card's 2-point grid. Only the texts' sizes come from the platform (<see cref="ICardText"/>).</summary>
public sealed record TourCardLayout(TourCardRows Rows, IReadOnlyList<CardLabel> Labels, CardRect Copy, CardRect Import,
                                    CardRect Done, double Width, double Height)
{
    /// <summary>Card width in card pixels (344 points): step 2's detail fits in two lines in both languages.</summary>
    public const int Columns = 172;

    /// <summary>The step texts' column, also the title's start (Swift <c>textX</c>).</summary>
    public const double TextX = 48;

    /// <summary>Swift <c>textWidth</c>: the card's width less the text column and 16 points.</summary>
    public const double TextWidth = Columns * Unit - TextX - 16;

    /// <summary>A button's height (Swift <c>PixelButton.height</c>: 14 card pixels).</summary>
    public const double ButtonHeight = 14 * Unit;

    public const double HeadingSize = 13;
    public const double DetailSize = 12;

    /// <summary>The buttons' label size (semibold).</summary>
    public const double ButtonSize = 12;

    private const double Unit = TourCardArt.Unit;

    /// <summary>Lays the card out with <paramref name="strings"/> (the current language's) measured by
    /// <paramref name="text"/>.</summary>
    public static TourCardLayout Lay(ICardText text, Func<L10n.TourKey, string> strings)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(strings);
        var labels = new List<CardLabel>();
        var ruleRows = new List<int> { TourCardRows.PawRow + TourCardArt.PawHeight + 6 };
        var badgeRows = new List<int>();
        var rowTop = ruleRows[0] + 7;
        var copyWidth = FittingWidth(text, strings(L10n.TourKey.CopyPrompt), strings(L10n.TourKey.Copied));
        var importWidth = FittingWidth(text, strings(L10n.TourKey.ImportImage));
        var steps = new (L10n.TourKey Heading, L10n.TourKey Detail, double? ButtonWidth)[]
        {
            (L10n.TourKey.StepCopy, L10n.TourKey.StepCopyDetail, copyWidth),
            (L10n.TourKey.StepMake, L10n.TourKey.StepMakeDetail, null),
            (L10n.TourKey.StepImport, L10n.TourKey.StepImportDetail, importWidth),
        };
        var buttons = new List<CardRect>();
        for (var index = 0; index < steps.Length; index++)
        {
            badgeRows.Add(rowTop);
            var top = rowTop * Unit;
            var heading = strings(steps[index].Heading);
            var y = Place(text, labels, heading, $"{index + 1}. {heading}", HeadingSize, semibold: true, alpha: 1,
                top + 3) + 2;
            var detail = strings(steps[index].Detail);
            y = Place(text, labels, detail, detail, DetailSize, semibold: false, alpha: 0.8, y);
            if (steps[index].ButtonWidth is { } width)
            {
                var button = new CardRect(TextX - Unit, Math.Ceiling((y + 8) / Unit) * Unit, width, ButtonHeight);
                buttons.Add(button);
                y = button.Bottom;
            }
            var bottom = Math.Max(y, top + TourCardArt.BadgeSize * Unit);
            rowTop = (int)Math.Ceiling((bottom + 14) / Unit);
        }
        ruleRows.Add(rowTop);
        var cardWidth = Columns * Unit;
        var doneWidth = FittingWidth(text, strings(L10n.TourKey.Done));
        var done = new CardRect(cardWidth - 16 + Unit - doneWidth, (rowTop + 1) * Unit + 10, doneWidth, ButtonHeight);
        var height = Math.Ceiling((done.Bottom + 12) / Unit) * Unit;
        var rows = new TourCardRows((int)Math.Round(height / Unit), ruleRows, badgeRows);
        return new TourCardLayout(rows, labels, buttons[0], buttons[1], done, cardWidth, height);
    }

    /// <summary>Adds a label at <paramref name="y"/> in the text column, its height rounded up to a point; returns its
    /// bottom (Swift <c>place</c>).</summary>
    private static double Place(ICardText text, List<CardLabel> labels, string value, string name, double size,
                                bool semibold, double alpha, double y)
    {
        var height = Math.Ceiling(text.Height(value, size, semibold, TextWidth));
        var frame = new CardRect(TextX, y, TextWidth, height);
        labels.Add(new CardLabel(value, name, size, semibold, alpha, frame));
        return frame.Bottom;
    }

    /// <summary>Fits the title and its alternates with room for the frame, on the card's grid (Swift
    /// <c>PixelButton.fittingWidth</c>).</summary>
    private static double FittingWidth(ICardText text, string title, params string[] alternates)
    {
        var widest = alternates.Prepend(title).Max(value => text.Width(value, ButtonSize, semibold: true));
        return Math.Ceiling((widest + 28) / Unit) * Unit;
    }
}
