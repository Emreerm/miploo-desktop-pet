using Miploo.App.Bubbles;
using Miploo.App.Shell.Tour;
using Miploo.Core;

namespace Miploo.App.Views.Tour;

/// <summary>Where the pixel layer's pieces sit, in card rows from the top of a card whose tail is at the top (the
/// Mac's only card; Swift TourCardContent: <c>pawRow</c>, <c>ruleRows</c>, <c>badgeRows</c>, and the card's height in
/// card pixels, tail included).</summary>
public sealed record TourCardRows(int Rows, IReadOnlyList<int> RuleRows, IReadOnlyList<int> BadgeRows)
{
    /// <summary>The paw's top row (Swift <c>pawRow = TourCardArt.tailHeight + 7</c>).</summary>
    public const int PawRow = TourCardArt.TailHeight + 7;

    public bool Equals(TourCardRows? other) =>
        other is not null && Rows == other.Rows && RuleRows.SequenceEqual(other.RuleRows)
        && BadgeRows.SequenceEqual(other.BadgeRows);

    public override int GetHashCode() => HashCode.Combine(Rows, RuleRows.Count, BadgeRows.Count);

    public override string ToString() =>
        $"TourCardRows({Rows}, rules [{string.Join(", ", RuleRows)}], badges [{string.Join(", ", BadgeRows)}])";
}

/// <summary>The card's pixel drawing, in the speech bubble's language (Swift <c>TourCardArt</c>, TourCardArt.swift:
/// 112-195, and <c>TourCardContent.paint</c>): one card pixel is <see cref="Unit"/> points, drawn with hard edges in the
/// bubble's three colours (ink outline, paper body, lilac shadow inside the right and bottom edges), corners stepped
/// like the bubble's. Windows adds tails on the other three sides, so the card can point at a taskbar that is not at
/// the top: the same shape turned, coloured by the same rule.</summary>
public static class TourCardArt
{
    /// <summary>Points per card pixel, as in the speech bubble.</summary>
    public const int Unit = BubbleRaster.PointsPerPixel;

    /// <summary>Rows of the tail outside the body; its tip is one pixel wide.</summary>
    public const int TailHeight = TourCardPlacement.TailDepth;

    public const int BadgeSize = 11;
    public const int PawWidth = 11;
    public const int PawHeight = 8;

    public static readonly (byte R, byte G, byte B, byte A) Ink = (0x2C, 0x18, 0x3C, 0xFF);
    public static readonly (byte R, byte G, byte B, byte A) Paper = (0xF8, 0xEC, 0xD4, 0xFF);
    public static readonly (byte R, byte G, byte B, byte A) Lilac = (0xC8, 0xB8, 0xE0, 0xFF);

    /// <summary>The card's columns from the body's edge to the content (Swift <c>TourCardContent.side</c>).</summary>
    public const int Side = 8;

    /// <summary>The title's first column (Swift <c>textX / unit</c>: 48 points).</summary>
    public const int TitleColumn = 24;

    /// <summary>How far each of the body's first and last rows is set in from the side, like the bubble's corners.
    /// </summary>
    private static readonly int[] CornerInsets = [5, 3, 2, 1, 1];

    private static readonly string[] Paw =
    [
        "...##.##...",
        "...##.##...",
        "##.......##",
        "##..###..##",
        "...#####...",
        "..#######..",
        "..#######..",
        "...##.##...",
    ];

    /// <summary>The Mac's card: a body <paramref name="width"/> × <paramref name="bodyHeight"/> under a tail whose tip
    /// is at column <paramref name="tailX"/> (Swift <c>card(width:bodyHeight:tailX:)</c>).</summary>
    public static PixelCanvas Card(int width, int bodyHeight, int tailX) =>
        Card(width, bodyHeight, new CardTail(TailSide.Top, tailX));

    /// <summary>A body <paramref name="bodyWidth"/> × <paramref name="bodyHeight"/> with its tail outside the side
    /// <paramref name="tail"/> names, the tip <see cref="CardTail.At"/> pixels along that side (columns for top and
    /// bottom, rows for left and right), kept off the corners as the Mac keeps it.</summary>
    public static PixelCanvas Card(int bodyWidth, int bodyHeight, CardTail tail)
    {
        var vertical = tail.Side is TailSide.Top or TailSide.Bottom;
        // The Mac's card in its own terms: `along` the tail's side, `across` away from it.
        var along = vertical ? bodyWidth : bodyHeight;
        var across = vertical ? bodyHeight : bodyWidth;
        var tip = Math.Min(Math.Max(tail.At, CornerInsets[0] + TailHeight), along - 1 - CornerInsets[0] - TailHeight);
        bool MacInside(int x, int y)
        {
            if (x < 0 || x >= along || y < 0 || y >= TailHeight + across)
            {
                return false;
            }
            if (y < TailHeight)
            {
                return Math.Abs(x - tip) <= y;
            }
            var row = y - TailHeight;
            var fromEdge = Math.Min(row, across - 1 - row);
            var inset = fromEdge < CornerInsets.Length ? CornerInsets[fromEdge] : 0;
            return x >= inset && x < along - inset;
        }
        var canvas = vertical
            ? new PixelCanvas(bodyWidth, TailHeight + bodyHeight)
            : new PixelCanvas(TailHeight + bodyWidth, bodyHeight);
        var width = canvas.Width;
        var height = canvas.Height;
        canvas.PaintShape(tail.Side switch
        {
            TailSide.Top => MacInside,
            TailSide.Bottom => (x, y) => MacInside(x, height - 1 - y),
            TailSide.Left => (x, y) => MacInside(y, x),
            _ => (x, y) => MacInside(y, width - 1 - x),
        });
        return canvas;
    }

    /// <summary>A small paw, 11 × 8 pixels, in ink.</summary>
    public static void DrawPaw(PixelCanvas canvas, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        for (var row = 0; row < Paw.Length; row++)
        {
            for (var column = 0; column < Paw[row].Length; column++)
            {
                if (Paw[row][column] == '#')
                {
                    canvas[x + column, y + row] = PixelColor.Ink;
                }
            }
        }
    }

    /// <summary>A step number's square: ink with its corners cut.</summary>
    public static void DrawBadge(PixelCanvas canvas, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        canvas.Fill(x, y, BadgeSize, BadgeSize, PixelColor.Ink);
        var far = BadgeSize - 1;
        canvas[x, y] = PixelColor.Paper;
        canvas[x + far, y] = PixelColor.Paper;
        canvas[x, y + far] = PixelColor.Paper;
        canvas[x + far, y + far] = PixelColor.Paper;
    }

    /// <summary>A lilac rule one pixel high.</summary>
    public static void DrawRule(PixelCanvas canvas, int x, int y, int width)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        canvas.Fill(x, y, width, 1, PixelColor.Lilac);
    }

    /// <summary><paramref name="text"/> in the pixel font, one font pixel per card pixel: first ink column at card
    /// column <paramref name="x"/>, baseline under card row <paramref name="baselineRow"/>, <paramref name="scale"/>
    /// device pixels per card pixel (Swift <c>draw(_:in:x:baselineRow:canvasHeight:scale:color:)</c>).</summary>
    public static void DrawText(RgbaImage image, BubbleText text, int x, int baselineRow, int scale,
                                (byte R, byte G, byte B, byte A) color)
    {
        ArgumentNullException.ThrowIfNull(text);
        text.Draw(image, text.Count, x * scale, baselineRow * scale, color);
    }

    /// <summary>The whole pixel layer (Swift <c>TourCardContent.paint(tailX:backing:)</c>): the frame with its tail,
    /// the paw, the rules, the number squares, the title in the pixel font and the step digits, at
    /// <paramref name="scale"/> device pixels per card pixel. The rows are the Mac's, counted on a card with its tail
    /// at the top; for another side the content moves with the body. Without the pixel font (it failed to load, as
    /// the bubbles allow) the art is drawn without the title and the digits; the window still shows the steps.
    /// </summary>
    public static RgbaImage Layer(TourCardRows rows, CardTail tail, string title, PixelFont? font, int scale)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(title);
        scale = Math.Max(scale, 1);
        var columns = TourCardLayout.Columns;
        var canvas = Card(columns, rows.Rows - TailHeight, tail);
        // From the Mac's rows (body from row TailHeight) to this canvas's.
        var (dx, dy) = tail.Side switch
        {
            TailSide.Top => (0, 0),
            TailSide.Left => (TailHeight, -TailHeight),
            _ => (0, -TailHeight),
        };
        DrawPaw(canvas, Side + dx, TourCardRows.PawRow + dy);
        foreach (var row in rows.RuleRows)
        {
            DrawRule(canvas, Side + dx, row + dy, columns - 2 * Side);
        }
        foreach (var row in rows.BadgeRows)
        {
            DrawBadge(canvas, Side + dx, row + dy);
        }
        if (font is null)
        {
            return canvas.Image(scale);
        }
        var capHeight = font.CapHeight;
        return canvas.Image(scale, image =>
        {
            DrawText(image, new BubbleText(title, scale, font), TitleColumn + dx, TourCardRows.PawRow + PawHeight + dy,
                scale, Ink);
            for (var index = 0; index < rows.BadgeRows.Count; index++)
            {
                var row = rows.BadgeRows[index];
                var digit = new BubbleText((index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), scale,
                    font);
                // As on the Mac: the digit's width is in device pixels, the square's in card pixels.
                DrawText(image, digit, Side + (BadgeSize - digit.Width) / 2 + dx,
                    row + (BadgeSize - capHeight) / 2 + capHeight + dy, scale, Paper);
            }
        });
    }

    /// <summary>A button's frame in the card's pixel language (Swift <c>PixelButton.draw</c>, TourCardArt.swift:
    /// 243-275): an ink outline with cut corners, a paper (or, for the main button, ink) face with a lilac shadow,
    /// an ink shadow row under it; pressed, the face drops one pixel and the shadow row hides; focused, a second ink
    /// outline goes round it. Nothing when it is 4 pixels or less either way.</summary>
    public static PixelCanvas ButtonFace(int columns, int rows, bool isMain, bool pressed, bool focused)
    {
        var canvas = new PixelCanvas(columns, rows);
        if (columns <= 4 || rows <= 4)
        {
            return canvas;
        }
        const int inset = 1;
        var top = inset + (pressed ? 1 : 0);
        var faceHeight = rows - 2 * inset - 1;
        canvas.PaintShape((x, y) =>
        {
            if (x < inset || x >= columns - inset || y < top || y >= top + faceHeight)
            {
                return false;
            }
            var corner = (x == inset || x == columns - inset - 1) && (y == top || y == top + faceHeight - 1);
            return !corner;
        });
        if (isMain)
        {
            for (var y = top; y < top + faceHeight; y++)
            {
                for (var x = inset; x < columns - inset; x++)
                {
                    if (canvas[x, y] is PixelColor.Paper or PixelColor.Lilac)
                    {
                        canvas[x, y] = PixelColor.Ink;
                    }
                }
            }
        }
        if (!pressed)
        {
            canvas.Fill(inset + 1, top + faceHeight, columns - 2 * inset - 2, 1, PixelColor.Ink);
        }
        if (focused)
        {
            for (var x = 1; x < columns - 1; x++)
            {
                canvas[x, 0] = PixelColor.Ink;
                canvas[x, rows - 1] = PixelColor.Ink;
            }
            for (var y = 1; y < rows - 1; y++)
            {
                canvas[0, y] = PixelColor.Ink;
                canvas[columns - 1, y] = PixelColor.Ink;
            }
        }
        return canvas;
    }
}
