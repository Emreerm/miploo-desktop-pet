using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Views.Import;

/// <summary>Step 3 (Swift <c>SizeSection</c>): the animated preview standing on a floor line, and beside it the hint and
/// the scale slider. Walk is pinned to 1.0 (overall size comes from the menu's Pet Size), so walk shows a note
/// instead of the slider.</summary>
internal sealed class SizeSectionView : DockPanel
{
    /// <summary>The suggestion button shows when the scale is at least this far from it (Swift: two decimals shown).</summary>
    public const double SuggestionThreshold = 0.005;

    private readonly ImportModel _model;
    private readonly Slider _slider;
    private readonly TextBlock _value;
    private readonly StackPanel _column = new() { Spacing = 12 };
    private object? _shown;

    public SizeSectionView(ImportModel model, PreviewClock clock)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        LastChildFill = true;
        Stage = new PreviewStage(model, clock)
        {
            Width = ImportStyle.PreviewSize.Width,
            Height = ImportStyle.PreviewSize.Height,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 16, 0),
        };
        SetDock(Stage, Dock.Left);
        Children.Add(Stage);
        Children.Add(_column);
        _slider = new Slider
        {
            Minimum = ImportModel.ScaleMinimum,
            Maximum = ImportModel.ScaleMaximum,
            Value = model.Scale,
            SmallChange = 0.01,
            LargeChange = 0.1,
        };
        _slider.ValueChanged += (_, e) =>
        {
            if (Math.Abs(e.NewValue - _model.Scale) > 1e-9)
            {
                _model.Scale = e.NewValue;
            }
        };
        _value = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    }

    internal PreviewStage Stage { get; }

    internal Slider? Slider => ScaleControl is { } control && _column.Children.Contains(control) ? _slider : null;

    internal TextBlock? HintText { get; private set; }

    internal TextBlock? WalkNote { get; private set; }

    internal TextBlock ValueText => _value;

    /// <summary>"Suggested 0.85×" while the scale differs from the suggestion (tests).</summary>
    internal Button? SuggestionButton { get; private set; }

    private StackPanel? ScaleControl { get; set; }

    /// <summary>The hint above the slider: walk's own; another action's with or without a saved walk to match.</summary>
    internal static L10n.Key HintKey(ImportModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.SelectedAction == PetAction.Walk)
        {
            return L10n.Key.ImportSizeHintWalk;
        }
        return model.WalkReference is null ? L10n.Key.ImportSizeHintNoWalk : L10n.Key.ImportSizeHintMatch;
    }

    /// <summary>Two decimals and "×", as the Mac shows it.</summary>
    internal static string ScaleText(double scale) => string.Create(CultureInfo.InvariantCulture, $"{scale:0.00}×");

    internal static bool ShowsSuggestion(double scale, double suggested) => Math.Abs(scale - suggested) >= SuggestionThreshold;

    public void Update(string language, ImportPalette palette)
    {
        var model = _model;
        Stage.InvalidateVisual();
        var walk = model.SelectedAction == PetAction.Walk;
        var shown = (language, palette, walk, HintKey(model));
        if (!Equals(shown, _shown))
        {
            _shown = shown;
            Layout(language, palette, walk, HintKey(model));
        }
        if (!walk)
        {
            UpdateScale(language, palette);
        }
        AutomationProperties.SetName(Stage, L10n.String(L10n.Key.ImportPreviewLabel, language));
    }

    private void Layout(string language, ImportPalette palette, bool walk, L10n.Key hint)
    {
        _column.Children.Clear();
        WalkNote = null;
        HintText = Ui.Text(L10n.String(hint, language), 12, palette.Secondary, wrap: true);
        _column.Children.Add(HintText);
        if (walk)
        {
            WalkNote = Ui.Text(L10n.String(L10n.Key.ImportSizeWalkMenu, language), 11, palette.Secondary, wrap: true);
            var icon = Glyph.Of(Glyph.Resize, 11, palette.Secondary);
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(0, 2, 6, 0);
            var line = new DockPanel { Children = { icon, WalkNote } };
            DockPanel.SetDock(icon, Dock.Left);
            _column.Children.Add(line);
            return;
        }
        ImportBodyView.Detach(_slider);
        ImportBodyView.Detach(_value);
        var name = Ui.Text(L10n.String(L10n.Key.ImportScale, language), 12, weight: FontWeight.Medium);
        _value.Foreground = Ui.Brush(palette.Accent);
        var header = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(_value, Dock.Right);
        header.Children.Add(_value);
        header.Children.Add(name);
        var bounds = new DockPanel { LastChildFill = false };
        var minimum = Ui.Text(ScaleNumber(ImportModel.ScaleMinimum), 10, palette.Secondary);
        var maximum = Ui.Text(ScaleNumber(ImportModel.ScaleMaximum), 10, palette.Secondary);
        minimum.Opacity = 0.7;
        maximum.Opacity = 0.7;
        DockPanel.SetDock(maximum, Dock.Right);
        bounds.Children.Add(maximum);
        bounds.Children.Add(minimum);
        _slider.Foreground = Ui.Brush(palette.Accent);
        AutomationProperties.SetName(_slider, L10n.String(L10n.Key.ImportScale, language));
        ScaleControl = new StackPanel { Spacing = 6, Children = { header, _slider, bounds } };
        _column.Children.Add(ScaleControl);
        SuggestionButton = null;
    }

    private static string ScaleNumber(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>In place, so the slider being dragged is never rebuilt under the pointer.</summary>
    private void UpdateScale(string language, ImportPalette palette)
    {
        var model = _model;
        if (Math.Abs(_slider.Value - model.Scale) > 1e-9)
        {
            _slider.Value = model.Scale;
        }
        _value.Text = ScaleText(model.Scale);
        AutomationProperties.SetItemStatus(_slider, model.Scale.ToString("0.00", CultureInfo.InvariantCulture));
        var wanted = ShowsSuggestion(model.Scale, model.SuggestedScale);
        if (SuggestionButton is { } shownButton)
        {
            ScaleControl?.Children.Remove(shownButton);
            SuggestionButton = null;
        }
        if (wanted && ScaleControl is { } control)
        {
            var label = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Children =
                {
                    Glyph.Of(Glyph.Undo, 10, palette.Accent),
                    Ui.Text($"{L10n.String(L10n.Key.ImportResetScale, language)} {ScaleText(model.SuggestedScale)}", 11, palette.Accent),
                },
            };
            SuggestionButton = Ui.Plain(label, model.ResetScale);
            SuggestionButton.HorizontalAlignment = HorizontalAlignment.Left;
            control.Children.Add(SuggestionButton);
        }
    }
}

/// <summary>The kept frames playing at the action's fps over a checkerboard (Swift <c>PreviewStage</c>). Pixel sizes are
/// fixed to the walk frame (or the frames themselves without walk), so moving the slider visibly grows and shrinks the
/// pet; another action stands beside a ghost of walk at 30 %.</summary>
internal sealed class PreviewStage : Control
{
    /// <summary>The floor line sits this far above the bottom.</summary>
    public const double FloorInset = 26;

    /// <summary>Share of the stage height the reference stands at, leaving room to scale up.</summary>
    public const double ReferenceShare = 0.42;

    private readonly ImportModel _model;
    private readonly PreviewClock _clock;
    private int _shown = -1;

    public PreviewStage(ImportModel model, PreviewClock clock)
    {
        _model = model;
        _clock = clock;
        ClipToBounds = true;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    /// <summary>The kept frame shown now (tests); null with none.</summary>
    internal int? ShownFrameIndex
    {
        get
        {
            var kept = _model.KeptIndices;
            if (kept.Count == 0)
            {
                return null;
            }
            return kept[PreviewClock.FrameAt(_clock.Now, kept.Count, _model.SelectedAction.DefaultFps)];
        }
    }

    /// <summary>The ghost walk frame is drawn (tests).</summary>
    internal bool ShowsGhost => _model.SelectedAction != PetAction.Walk && _model.WalkReference is not null
        && _model.WalkMetrics is not null && _model.FrameMetrics is not null;

    /// <summary>Points per sprite pixel on a stage <paramref name="height"/> high: the reference stands at
    /// <see cref="ReferenceShare"/> of it.</summary>
    internal static double PointsPerPixel(double height, SpriteMetrics reference) =>
        height * ReferenceShare / Math.Max(reference.StandingHeight, 1);

    /// <summary>Where a sprite drawn at <paramref name="scale"/> points per pixel stands: centred, its bottom inset
    /// below the floor line so its feet touch it.</summary>
    internal static Rect SpriteRect(Size stage, SpriteMetrics metrics, double scale)
    {
        var width = metrics.Width * scale;
        var height = metrics.Height * scale;
        var bottom = stage.Height - FloorInset + metrics.BottomInset * scale;
        return new Rect((stage.Width - width) / 2, bottom - height, width, height);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _clock.Tick += OnTick;
        _clock.Watch();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _clock.Tick -= OnTick;
        _clock.Unwatch();
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        var palette = ImportStyle.For(ActualThemeVariant);
        var size = Bounds.Size;
        var bounds = new Rect(size);
        using (context.PushClip(new RoundedRect(bounds, ImportStyle.CornerRadius)))
        {
            context.FillRectangle(Ui.Brush(palette.CheckerLight), bounds);
            var dark = Ui.Brush(palette.CheckerDark);
            foreach (var cell in Checkerboard.DarkCells(size, 10))
            {
                context.FillRectangle(dark, cell);
            }
            context.FillRectangle(Ui.Brush(ImportStyle.WithOpacity(palette.Secondary, 0.45)),
                new Rect(14, size.Height - FloorInset - 1, Math.Max(size.Width - 28, 0), 1));
            DrawSprites(context, size);
        }
        context.DrawRectangle(null, new Pen(Ui.Brush(palette.Hairline), 1), bounds.Deflate(0.5), ImportStyle.CornerRadius,
            ImportStyle.CornerRadius);
    }

    private void DrawSprites(DrawingContext context, Size size)
    {
        var model = _model;
        if (model.FrameMetrics is not { } metrics)
        {
            return;
        }
        var ghost = ShowsGhost ? model.WalkReference : null;
        var reference = ghost is not null ? model.WalkMetrics! : metrics;
        var perPixel = PointsPerPixel(size.Height, reference);
        if (ghost is not null)
        {
            using (context.PushOpacity(ImportStyle.GhostOpacity))
            {
                Draw(context, ghost, SpriteRect(size, model.WalkMetrics!, perPixel));
            }
        }
        _shown = ShownFrameIndex ?? -1;
        if (_shown >= 0 && _shown < model.Frames.Count)
        {
            var actionScale = ScaleEstimator.EffectiveScale(model.SelectedAction, model.Scale);
            Draw(context, model.Frames[_shown], SpriteRect(size, metrics, perPixel * actionScale));
        }
    }

    private static void Draw(DrawingContext context, RgbaImage image, Rect target)
    {
        var bitmap = ImportBitmaps.For(image);
        context.DrawImage(bitmap, new Rect(bitmap.Size), target);
    }

    private void OnTick()
    {
        if ((ShownFrameIndex ?? -1) != _shown)
        {
            InvalidateVisual();
        }
    }
}
