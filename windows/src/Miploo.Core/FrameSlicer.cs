namespace Miploo.Core;

/// <summary>Splits a keyed (transparent-background) sprite sheet into frames and aligns them on a shared canvas.
/// No method modifies its input image or the caller's lists.</summary>
public static class FrameSlicer
{
    private const byte OpaqueThreshold = 128;

    /// <summary>Full-height rectangles for each run of columns that contain an opaque pixel.
    /// Runs narrower than <paramref name="minWidth"/> (specks, stray marks) are dropped.</summary>
    public static IReadOnlyList<PixelRect> DetectFrames(RgbaImage keyed, int minWidth = 20)
    {
        ArgumentNullException.ThrowIfNull(keyed);
        return Runs(OccupiedColumns(keyed), minWidth)
            .Select(run => new PixelRect(run.Start, 0, run.Length, keyed.Height))
            .ToArray();
    }

    /// <summary>Full-width rectangles for each run of pixel rows that contain an opaque pixel, top to bottom.
    /// Runs shorter than <paramref name="minHeight"/> (specks, stray marks) are dropped.</summary>
    public static IReadOnlyList<PixelRect> DetectRows(RgbaImage keyed, int minHeight = 20)
    {
        ArgumentNullException.ThrowIfNull(keyed);
        return Runs(OccupiedRows(keyed), minHeight)
            .Select(run => new PixelRect(0, run.Start, keyed.Width, run.Length))
            .ToArray();
    }

    /// <summary><paramref name="count"/> full-height cells of (near) equal width covering the whole sheet.
    /// <c>i * width / count</c> is computed in 64 bits, as the Swift <c>Int</c>, and truncates like Swift.</summary>
    public static IReadOnlyList<PixelRect> EqualCells(RgbaImage keyed, int count)
    {
        ArgumentNullException.ThrowIfNull(keyed);
        if (count <= 0 || keyed.Width <= 0)
        {
            return [];
        }
        var cells = new List<PixelRect>();
        for (var i = 0L; i < count; i++)
        {
            var x0 = (int)(i * keyed.Width / count);
            var x1 = (int)((i + 1) * keyed.Width / count);
            if (x1 > x0)
            {
                cells.Add(new PixelRect(x0, 0, x1 - x0, keyed.Height));
            }
        }
        return cells;
    }

    /// <summary>Crops each rect to its opaque content and places every frame on a same-size canvas,
    /// centred horizontally with the content's bottom at <c>cellHeight - padding</c>.
    /// Rects without opaque content yield no frame. Every returned frame owns a new buffer.</summary>
    public static IReadOnlyList<RgbaImage> Align(RgbaImage keyed, IReadOnlyList<PixelRect> rects, int padding = 4)
    {
        ArgumentNullException.ThrowIfNull(keyed);
        ArgumentNullException.ThrowIfNull(rects);
        var pad = Math.Max(0, padding);
        var contents = new List<RgbaImage>(rects.Count);
        foreach (var rect in rects)
        {
            var cell = keyed.Cropped(rect);
            if (cell.OpaqueBounds() is { } bounds)
            {
                contents.Add(cell.Cropped(bounds));
            }
        }
        if (contents.Count == 0)
        {
            return [];
        }
        var cellWidth = checked(contents.Max(c => c.Width) + 2 * pad);
        var cellHeight = checked(contents.Max(c => c.Height) + 2 * pad);
        return contents
            .Select(content => Place(content, (cellWidth - content.Width) / 2, cellHeight - pad - content.Height,
                                     cellWidth, cellHeight))
            .ToArray();
    }

    private static bool[] OccupiedColumns(RgbaImage image)
    {
        var px = image.Pixels;
        var occupied = new bool[image.Width];
        for (var y = 0; y < image.Height; y++)
        {
            var row = y * image.Width * 4;
            for (var x = 0; x < image.Width; x++)
            {
                if (!occupied[x] && px[row + x * 4 + 3] >= OpaqueThreshold)
                {
                    occupied[x] = true;
                }
            }
        }
        return occupied;
    }

    /// <summary>For each pixel row, whether it contains an opaque pixel.</summary>
    internal static bool[] OccupiedRows(RgbaImage image)
    {
        var px = image.Pixels;
        var occupied = new bool[image.Height];
        for (var y = 0; y < image.Height; y++)
        {
            var row = y * image.Width * 4;
            for (var x = 0; x < image.Width; x++)
            {
                if (px[row + x * 4 + 3] >= OpaqueThreshold)
                {
                    occupied[y] = true;
                    break;
                }
            }
        }
        return occupied;
    }

    /// <summary>Index ranges (start, length) of consecutive <c>true</c> values at least
    /// <paramref name="minLength"/> long.</summary>
    private static List<(int Start, int Length)> Runs(bool[] occupied, int minLength)
    {
        var result = new List<(int Start, int Length)>();
        int? runStart = null;
        for (var i = 0; i <= occupied.Length; i++)
        {
            var filled = i < occupied.Length && occupied[i];
            if (filled && runStart is null)
            {
                runStart = i;
            }
            else if (!filled && runStart is { } start)
            {
                if (i - start >= minLength)
                {
                    result.Add((start, i - start));
                }
                runStart = null;
            }
        }
        return result;
    }

    private static RgbaImage Place(RgbaImage content, int x, int y, int cellWidth, int cellHeight)
    {
        var buffer = new byte[checked(cellWidth * cellHeight * 4)];
        var rowBytes = content.Width * 4;
        for (var row = 0; row < content.Height; row++)
        {
            var source = row * rowBytes;
            var target = ((y + row) * cellWidth + x) * 4;
            Array.Copy(content.Pixels, source, buffer, target, rowBytes);
        }
        return new RgbaImage(cellWidth, cellHeight, buffer);
    }
}
