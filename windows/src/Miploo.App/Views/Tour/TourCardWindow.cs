using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Miploo.App.Bubbles;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.App.Shell.Tour;
using Miploo.Core;
using PixelRect = Avalonia.PixelRect;

namespace Miploo.App.Views.Tour;

/// <summary>A button drawn in the card's pixel language (Swift <c>PixelButton</c>, TourCardArt.swift:197-280): the
/// face from <see cref="TourCardArt.ButtonFace"/>, the label in the system font, paper on the main button and ink on
/// the others. No theme or template: it draws itself.</summary>
public sealed class PixelButton : Button
{
    private string _title = "";
    private double _cardPixel = 1;
    private double _point = 0.5;
    private FontFamily _font = FontFamily.Default;

    /// <param name="isMain">Done: an ink face.</param>
    public PixelButton(bool isMain)
    {
        IsMain = isMain;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Arrow);
    }

    /// <summary>No theme: <see cref="Render"/> draws the button.</summary>
    protected override Type StyleKeyOverride => typeof(PixelButton);

    public bool IsMain { get; }

    /// <summary>The label; a change redraws it.</summary>
    public string Title
    {
        get => _title;
        set
        {
            _title = value ?? "";
            AutomationProperties.SetName(this, _title);
            InvalidateVisual();
        }
    }

    /// <summary>Sizes the button: <paramref name="frame"/> in points, <paramref name="point"/> DIPs a point.</summary>
    internal void Lay(CardRect frame, double point, FontFamily font)
    {
        _point = point;
        _cardPixel = TourCardArt.Unit * point;
        _font = font;
        Width = frame.Width * point;
        Height = frame.Height * point;
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPressedProperty || change.Property == IsFocusedProperty)
        {
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        var columns = (int)Math.Floor(Bounds.Width / _cardPixel + 1e-6);
        var rows = (int)Math.Floor(Bounds.Height / _cardPixel + 1e-6);
        var pressed = IsPressed;
        var focused = IsFocused && TopLevel.GetTopLevel(this) is WindowBase { IsActive: true };
        var face = TourCardArt.ButtonFace(columns, rows, IsMain, pressed, focused);
        if (columns <= 4 || rows <= 4)
        {
            return;
        }
        TourCardDrawing.Fill(context, face, _cardPixel);
        // The label centred on the face, one point up (Swift drawLabel: the line box holds descender room).
        const int inset = 1;
        var faceTop = (inset + (pressed ? 1 : 0)) * TourCardArt.Unit;
        var faceHeight = (rows - 2 * inset - 1) * TourCardArt.Unit;
        var color = IsMain ? TourCardArt.Paper : TourCardArt.Ink;
        var text = new FormattedText(_title, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(_font, FontStyle.Normal, FontWeight.SemiBold), TourCardLayout.ButtonSize * _point,
            new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B)));
        var widthPoints = Bounds.Width / _point;
        var x = Math.Round((widthPoints - text.Width / _point) / 2, MidpointRounding.AwayFromZero);
        var y = Math.Round(faceTop + (faceHeight - text.Height / _point) / 2, MidpointRounding.AwayFromZero) - 1;
        context.DrawText(text, new Point(x * _point, y * _point));
    }
}

/// <summary>Draws pixel canvases with Avalonia rectangles, one run of equal cells at a time.</summary>
internal static class TourCardDrawing
{
    public static void Fill(DrawingContext context, PixelCanvas canvas, double cell)
    {
        for (var y = 0; y < canvas.Height; y++)
        {
            var x = 0;
            while (x < canvas.Width)
            {
                var color = canvas[x, y];
                var end = x + 1;
                while (end < canvas.Width && canvas[end, y] == color)
                {
                    end++;
                }
                if (PixelCanvas.ColorOf(color) is { } rgba)
                {
                    context.FillRectangle(new SolidColorBrush(Color.FromRgb(rgba.R, rgba.G, rgba.B)),
                        new Rect(x * cell, y * cell, (end - x) * cell, cell));
                }
                x = end;
            }
        }
    }
}

/// <summary>Measures the card's texts with the same text blocks the card shows (<see cref="ICardText"/>), at
/// <paramref name="point"/> DIPs a point.</summary>
internal sealed class AvaloniaCardText(double point, FontFamily font) : ICardText
{
    public double Height(string text, double fontSize, bool semibold, double width)
    {
        var block = TourCardWindow.Label(text, fontSize, semibold, point, font);
        block.Measure(new Size(width * point, double.PositiveInfinity));
        return block.DesiredSize.Height / point;
    }

    public double Width(string text, double fontSize, bool semibold)
    {
        var block = TourCardWindow.Label(text, fontSize, semibold, point, font);
        block.TextWrapping = TextWrapping.NoWrap;
        block.Measure(Size.Infinity);
        return block.DesiredSize.Width / point;
    }
}

/// <summary>The tour's last card by the tray icon (Swift <c>TourCard</c> and <c>TourCardPanel</c>, TourCard.swift):
/// how to make your own pet in three steps, with Copy Prompt, Import… and Done. It opens without taking the keyboard
/// from the user's app; a click on it makes it the active window, and then Escape and Return close it (Done). Clicking
/// elsewhere leaves it open. Topmost (also over full-screen apps), not in the taskbar or Alt-Tab; drawn on whole card
/// pixels so it stays crisp at every scale; its own paper colours in light and dark mode.</summary>
/// <remarks>
/// <para>Windows differences: the card points at the taskbar's edge, not up at a menu bar
/// (<see cref="TourCardPlacement"/>); the tray icon's place is unknown (<see cref="ITrayIconBounds"/>), so the card opens
/// at the tray corner and, unlike the Mac's, never moves under the icon after opening (the Mac moves it within 2 s once
/// the paw is laid out). The window is hidden, not closed, between tours, and reused.</para>
/// <para>The texts are laid out by the Mac's arithmetic in points (<see cref="TourCardLayout"/>), a point being half a
/// card pixel, so the system-font texts keep their place on the pixel grid at every scale.</para>
/// <para>The tour decides when the card closes: every button and key only calls the tour back, which then calls
/// <see cref="Hide"/>.</para>
/// </remarks>
internal sealed class TourCardWindow : OverlayWindow, ITourCard
{
    /// <summary>How long Copy Prompt reads "Copied" (Swift <c>copiedFeedback</c>).</summary>
    public static readonly TimeSpan CopiedFeedback = TimeSpan.FromMilliseconds(1500);

    /// <summary>Without a screen: the Mac's default visible frame (Swift <c>rebuild</c>).</summary>
    private static readonly CardScreen DefaultScreen =
        new(new PixelRect(0, 0, 1440, 900), new PixelRect(0, 0, 1440, 900), 1.0);

    private readonly ITrayIconBounds _trayIcon;
    private readonly Func<CardScreen?>? _screen;
    private readonly Func<string> _language;
    private readonly Func<PixelFont?> _font;
    private readonly ISettleScheduler _scheduler;
    private readonly Action<string>? _log;
    private readonly Canvas _root = new();
    private readonly Image _layer = new() { Stretch = Stretch.Fill };
    private Bitmap? _bitmap;
    private Action? _onCopyPrompt;
    private Action? _onImport;
    private Action? _onDone;
    private bool _showing;
    private bool _closed;
    private string _appliedLanguage = "";
    private long _copiedGeneration;
    private TourCardLayout? _layout;

    /// <param name="trayIcon">Where the tray icon is, when known.</param>
    /// <param name="screen">The screen the tray is on (the primary; null when there is none); without it, the primary
    /// of this window's own <see cref="TopLevel.Screens"/>.</param>
    /// <param name="language">The language to show (<c>L10n.CurrentLanguage</c>).</param>
    /// <param name="font">The pixel font, for the title and the step numbers; read at each layout, null when it could
    /// not be loaded (the card is drawn without them).</param>
    /// <param name="scheduler">Turns "Copied" back after <see cref="CopiedFeedback"/>.</param>
    /// <param name="log">Hears where the card opened.</param>
    internal TourCardWindow(IPlatform platform, ITrayIconBounds trayIcon, Func<CardScreen?>? screen,
                            Func<string> language, Func<PixelFont?> font, ISettleScheduler scheduler,
                            Action<string>? log = null)
        : base(platform)
    {
        ArgumentNullException.ThrowIfNull(trayIcon);
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(scheduler);
        _trayIcon = trayIcon;
        _screen = screen;
        _language = language;
        _font = font;
        _scheduler = scheduler;
        _log = log;
        // The card takes the keyboard once clicked (Escape, Return); it is not focusable as a whole.
        Focusable = true;
        RenderOptions.SetBitmapInterpolationMode(_layer, BitmapInterpolationMode.None);
        _root.Children.Add(_layer);
        CopyButton = new PixelButton(isMain: false);
        ImportButton = new PixelButton(isMain: false);
        DoneButton = new PixelButton(isMain: true);
        CopyButton.Click += (_, _) => CopyPrompt();
        ImportButton.Click += (_, _) => _onImport?.Invoke();
        DoneButton.Click += (_, _) => _onDone?.Invoke();
        Content = _root;
        Opened += (_, _) => MakeOverlay();
        // Return is Done wherever the focus is (Swift keyEquivalent "\r"), Escape too (cancelOperation): tunnelling,
        // so a focused button does not take Return first.
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        // A click makes the card the active window, so the keys reach it then and never before (Swift: becomes key
        // only when clicked).
        AddHandler(PointerPressedEvent, (_, _) => Activate(), RoutingStrategies.Tunnel, handledEventsToo: true);
        // Alt+F4 or any close the user asks of the system is Done; the window stays for the next tour (review p5
        // M-2). The app's own Close (quitting) and a system shutdown close it.
        Closing += (_, e) =>
        {
            if (KeepsOpenOnClose(e.CloseReason, e.IsProgrammatic))
            {
                e.Cancel = true;
                UserAskedToClose();
            }
        };
        Closed += (_, _) =>
        {
            _closed = true;
            _showing = false;
            _bitmap?.Dispose();
        };
    }

    protected override OverlayKind Kind => OverlayKind.Card;

    public bool IsShowing => _showing;

    internal PixelButton CopyButton { get; }

    internal PixelButton ImportButton { get; }

    internal PixelButton DoneButton { get; }

    internal TourCardLayout Layout => _layout ?? throw new InvalidOperationException("The card was never shown.");

    internal CardPlacement Placement { get; private set; }

    /// <summary>Device pixels per card pixel.</summary>
    internal int Unit { get; private set; }

    internal RgbaImage LayerImage { get; private set; } = new(1, 1, (0, 0, 0, 0));

    internal PixelSize WantedPixelSize => new(LayerImage.Width, LayerImage.Height);

    /// <summary>Shows the card by the tray icon without activating it.</summary>
    public void Show(Action onCopyPrompt, Action onImport, Action onDone)
    {
        ArgumentNullException.ThrowIfNull(onCopyPrompt);
        ArgumentNullException.ThrowIfNull(onImport);
        ArgumentNullException.ThrowIfNull(onDone);
        _onCopyPrompt = onCopyPrompt;
        _onImport = onImport;
        _onDone = onDone;
        if (_closed)
        {
            // A closed window cannot be shown again; the tour then sees no card and ends by its limit.
            _log?.Invoke("tour card: closed, not shown again this session");
            return;
        }
        _showing = true;
        Rebuild();
        MakeOverlay();
        Show();
    }

    /// <summary>Hides the card; a pending "Copied" is forgotten at the next <see cref="Show"/>, which lays the card
    /// out again.</summary>
    public new void Hide()
    {
        _showing = false;
        base.Hide();
    }

    /// <summary>Whether a close is the user's (Alt+F4, the system menu): kept open and turned into Done. The app's
    /// own <see cref="Window.Close()"/> and a shutdown are not.</summary>
    internal static bool KeepsOpenOnClose(WindowCloseReason reason, bool isProgrammatic) =>
        reason == WindowCloseReason.WindowClosing && !isProgrammatic;

    /// <summary>The user asked the system to close the card: Done, as Escape is; the tour hides it.</summary>
    internal void UserAskedToClose()
    {
        if (_showing)
        {
            _onDone?.Invoke();
        }
    }

    /// <summary>A settings change: lays the card out again when the language differs from the one shown.</summary>
    public void LanguageMayHaveChanged()
    {
        if (_showing && _language() != _appliedLanguage)
        {
            Rebuild();
        }
    }

    /// <summary>The screens changed: lays the card out and places it again.</summary>
    public void ScreensChanged()
    {
        if (_showing)
        {
            Rebuild();
        }
    }

    /// <summary>The card's view of <paramref name="screen"/>; null for none or an unusable one (empty work area, bad
    /// scale), as <see cref="AvaloniaScreens.Space"/> rules.</summary>
    internal static CardScreen? CardScreenOf(Screen? screen) =>
        screen is null ? null : CardScreenOf(screen.Bounds, screen.WorkingArea, screen.Scaling);

    internal static CardScreen? CardScreenOf(PixelRect bounds, PixelRect workArea, double scaling) =>
        workArea.Width <= 0 || workArea.Height <= 0 || !double.IsFinite(scaling) || scaling <= 0
            ? null
            : new CardScreen(bounds, workArea, scaling);

    /// <summary>A text block as the card shows it (and measures it).</summary>
    internal static TextBlock Label(string text, double fontSize, bool semibold, double point, FontFamily font) => new()
    {
        Text = text,
        FontFamily = font,
        FontSize = fontSize * point,
        FontWeight = semibold ? FontWeight.SemiBold : FontWeight.Normal,
        TextWrapping = TextWrapping.Wrap,
    };

    private void Rebuild()
    {
        var language = _language();
        _appliedLanguage = language;
        _copiedGeneration++;
        string Text(L10n.TourKey key) => L10n.String(key, language);
        var screen = (_screen is { } source ? source() : CardScreenOf(Screens?.Primary)) ?? DefaultScreen;
        var unit = TourCardPlacement.UnitFor(screen.Scaling);
        // DIPs per point: a card pixel is `unit` device pixels and two points.
        var point = unit / (TourCardArt.Unit * screen.Scaling);
        var font = FontFamily;
        var layout = TourCardLayout.Lay(new AvaloniaCardText(point, font), Text);
        var edge = TourCardPlacement.EdgeOf(screen.Bounds, screen.WorkArea);
        var icon = _trayIcon.Bounds;
        var placement = TourCardPlacement.Place(screen.WorkArea, edge, icon, TourCardLayout.Columns,
            layout.Rows.Rows - TourCardArt.TailHeight, unit);
        var title = Text(L10n.TourKey.CardTitle);
        var image = TourCardArt.Layer(layout.Rows, placement.Tail, title, _font(), unit);
        _layout = layout;
        Placement = placement;
        Unit = unit;
        LayerImage = image;
        Title = title;
        AutomationProperties.SetName(this, title);

        var old = _bitmap;
        _bitmap = FrameBitmaps.ToBitmap(image);
        _layer.Source = _bitmap;
        _layer.Width = image.Width / screen.Scaling;
        _layer.Height = image.Height / screen.Scaling;
        old?.Dispose();

        // The Mac lays the content out on a card whose tail is at the top; another side moves it with the body.
        var (dx, dy) = placement.Tail.Side switch
        {
            TailSide.Top => (0, 0),
            TailSide.Left => (TourCardArt.TailHeight, -TourCardArt.TailHeight),
            _ => (0, -TourCardArt.TailHeight),
        };
        var shift = new Point(dx * TourCardArt.Unit, dy * TourCardArt.Unit);
        while (_root.Children.Count > 1)
        {
            _root.Children.RemoveAt(_root.Children.Count - 1);
        }
        var ink = TourCardArt.Ink;
        foreach (var label in layout.Labels)
        {
            var block = Label(label.Text, label.FontSize, label.Semibold, point, font);
            block.Foreground = new SolidColorBrush(Color.FromArgb((byte)Math.Round(label.Alpha * 255), ink.R, ink.G, ink.B));
            block.Width = label.Frame.Width * point;
            AutomationProperties.SetName(block, label.AccessibleName);
            Add(block, label.Frame, shift, point);
        }
        Lay(CopyButton, layout.Copy, Text(L10n.TourKey.CopyPrompt), Text(L10n.TourKey.CopyPromptHelp));
        Lay(ImportButton, layout.Import, Text(L10n.TourKey.ImportImage), Text(L10n.TourKey.ImportHelp));
        Lay(DoneButton, layout.Done, Text(L10n.TourKey.Done), Text(L10n.TourKey.DoneHelp));

        SizeToPixels(WantedPixelSize, screen.Scaling);
        Position = placement.Position;
        _log?.Invoke(FormattableString.Invariant(
            $"tour card: at {placement.Position.X},{placement.Position.Y} px, {image.Width}x{image.Height} px, tail {placement.Tail.Side} at {placement.Tail.At}; taskbar {edge}; ") +
            (icon is { } known
                ? FormattableString.Invariant($"tray icon at {known.X},{known.Y} {known.Width}x{known.Height}")
                : "tray icon unknown, at the tray corner"));

        void Lay(PixelButton button, CardRect frame, string title, string help)
        {
            button.Title = title;
            button.Lay(frame, point, font);
            ToolTip.SetTip(button, help);
            AutomationProperties.SetHelpText(button, help);
            Add(button, frame, shift, point);
        }
    }

    private void Add(Control control, CardRect frame, Point shift, double point)
    {
        Canvas.SetLeft(control, (frame.X + shift.X) * point);
        Canvas.SetTop(control, (frame.Y + shift.Y) * point);
        control.HorizontalAlignment = HorizontalAlignment.Left;
        _root.Children.Add(control);
    }

    private void CopyPrompt()
    {
        _onCopyPrompt?.Invoke();
        var generation = ++_copiedGeneration;
        var language = _appliedLanguage;
        CopyButton.Title = L10n.String(L10n.TourKey.Copied, language);
        _scheduler.Schedule(CopiedFeedback, () =>
        {
            if (generation == _copiedGeneration)
            {
                CopyButton.Title = L10n.String(L10n.TourKey.CopyPrompt, language);
            }
        });
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_showing || e.Key is not (Key.Escape or Key.Enter or Key.Return))
        {
            return;
        }
        e.Handled = true;
        _onDone?.Invoke();
    }
}
