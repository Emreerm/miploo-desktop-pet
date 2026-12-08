using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Miploo.App.Views.Import;

/// <summary>The transparency checkerboard drawn behind sprites (Swift <c>Checkerboard</c>): the lighter colour
/// everywhere, then the darker one in every cell whose column and row add up to an even number, from the top-left
/// corner. Follows the light or dark theme.</summary>
internal sealed class Checkerboard : Control
{
    public static readonly StyledProperty<double> CellProperty =
        AvaloniaProperty.Register<Checkerboard, double>(nameof(Cell), 8);

    static Checkerboard()
    {
        AffectsRender<Checkerboard>(CellProperty);
    }

    public Checkerboard()
    {
        IsHitTestVisible = false;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>The side of a cell in DIPs.</summary>
    public double Cell
    {
        get => GetValue(CellProperty);
        set => SetValue(CellProperty, value);
    }

    /// <summary>The darker cells for an area of <paramref name="size"/> (the last row and column may be cut by the
    /// edge, as on the Mac). Nothing for an empty area or a cell that is not positive.</summary>
    public static IReadOnlyList<Rect> DarkCells(Size size, double cell)
    {
        if (!(cell > 0) || !(size.Width > 0) || !(size.Height > 0) || !double.IsFinite(cell))
        {
            return [];
        }
        var columns = (int)Math.Ceiling(size.Width / cell);
        var rows = (int)Math.Ceiling(size.Height / cell);
        var cells = new List<Rect>();
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                if ((row + column) % 2 == 0)
                {
                    cells.Add(new Rect(column * cell, row * cell, cell, cell));
                }
            }
        }
        return cells;
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var bounds = new Rect(Bounds.Size);
        var palette = ImportStyle.For(ActualThemeVariant);
        context.FillRectangle(new ImmutableSolidColorBrush(palette.CheckerLight), bounds);
        var dark = new ImmutableSolidColorBrush(palette.CheckerDark);
        using (context.PushClip(bounds))
        {
            foreach (var cell in DarkCells(bounds.Size, Cell))
            {
                context.FillRectangle(dark, cell);
            }
        }
    }
}
