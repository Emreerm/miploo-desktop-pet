using System.Globalization;
using Miploo.App.Bubbles;
using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>What the caller knows about the pet and the user this tick, beyond the controller.</summary>
/// <param name="IsShown">The pet's window is shown and not hidden by the user (Swift <c>pet != nil &amp;&amp;
/// window.isVisible &amp;&amp; !settings.isHidden</c>).</param>
/// <param name="BubblesOn">The <c>speechBubbles</c> setting (launch option first).</param>
/// <param name="UserAway">The user is away (presence; Task 5 supplies it, false until then).</param>
/// <param name="Hour">The local hour 0-23, for the time-of-day lines (Task 5 supplies it).</param>
/// <param name="Language">The language code for the lines (<see cref="L10n.CurrentLanguage"/> in the app).</param>
public readonly record struct SpeechContext(bool IsShown, bool BubblesOn, bool UserAway, long Hour, string Language);

/// <summary>One pet's speech bubbles without a window (Swift <c>PetController+Speech</c>): each tick turns what the
/// pet is doing into events, asks the rules for a line, takes the shared floor and yields a <see cref="BubbleFrame"/>
/// above the pet until the line's session ends. Nothing is kept while no bubble shows.</summary>
/// <remarks>
/// <para>Every rule comes from the core (<see cref="SpeechTriggers"/>, <see cref="SpeechRules"/>,
/// <see cref="SpeechArbiter"/>, <see cref="SpeechSession"/>, <see cref="BubbleLayout"/>); the order of the calls is the
/// Swift order, so the random draws are too. Swift line numbers refer to PetController+Speech.swift.</para>
/// <para>Windows additions, not on the Mac: a line that is empty, longer than <see cref="SpeechLines.MaxLength"/>
/// characters or not drawable by the pixel font is not shown (the floor is released; the rules already counted it as
/// spoken, as for the Mac's missing art). The line pools never contain such a line; this guards text from outside
/// (encounter pools).</para>
/// <para>Not in this class yet: the first-run tour (a later plan; it branches off where <see cref="Tick"/> says).</para>
/// <para>Not thread-safe: UI thread only.</para>
/// </remarks>
public sealed class PetSpeech
{
    private readonly PetController _controller;
    private readonly SpeechFloor _floor;
    private readonly SpeechRules _rules;
    private readonly BubbleResources _bubbles;
    private readonly Action<string>? _log;
    private SpeechObservation? _lastObservation;
    private Shown? _speech;
    private string? _demoText;
    private double? _demoAt;

    /// <summary>Seconds after the pet starts before <c>--demo-speech</c> speaks (Swift <c>demoSpeechDelay</c>,
    /// :39).</summary>
    public const double DemoSpeechDelay = 1;

    /// <param name="controller">The pet.</param>
    /// <param name="floor">The floor shared by every pet.</param>
    /// <param name="rules">This pet's rules (Swift makes them with the controller: <c>SpeechRules(now:)</c>).</param>
    /// <param name="bubbles">The shared sprite and font.</param>
    /// <param name="log">Hears a refused <c>--demo-speech</c> line.</param>
    public PetSpeech(PetController controller, SpeechFloor floor, SpeechRules rules, BubbleResources bubbles,
                     Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(floor);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(bubbles);
        _controller = controller;
        _floor = floor;
        _rules = rules;
        _bubbles = bubbles;
        _log = log;
    }

    /// <summary>This pet's rules, kept by a pet reloaded in place (Swift keeps <c>speechRules</c> on the controller
    /// across <c>reload</c>, PetController.swift:100-128).</summary>
    internal SpeechRules Rules => _rules;

    /// <summary>The primary screen's scale the bubble is laid out for (physical pixels per DIP).</summary>
    public double Scale => _controller.Space.Scale;

    /// <summary><c>--demo-speech</c> (Swift <c>demoSpeechAt</c> / <c>demo.speechText</c>): <paramref name="text"/> is
    /// tried once at <paramref name="at"/> or the first tick after, while no bubble shows. It skips the probability and
    /// the gap and keeps the length limit, the floor and the settings; with bubbles off or the pet hidden then it is
    /// dropped.</summary>
    public void ScheduleDemo(string text, double at)
    {
        ArgumentNullException.ThrowIfNull(text);
        _demoText = text;
        _demoAt = at;
    }

    /// <summary>The floor label: the pet's library id (Swift <c>label</c>).</summary>
    public string Label => _controller.Pet.Id;

    /// <summary>The line showing, or null.</summary>
    public SpeechSession? Session => _speech?.Session;

    /// <summary>The bubble as of the last <see cref="Tick"/> or <see cref="Say"/>; null when none shows.</summary>
    public BubbleFrame? Frame { get; private set; }

    /// <summary>Runs after every controller tick (Swift <c>updateSpeech</c>, :45-78): ends, advances or starts this
    /// pet's bubble. Returns the bubble to show, or null for none.</summary>
    /// <param name="now">The same monotonic seconds the controller ticked with.</param>
    public BubbleFrame? Tick(double now, SpeechContext context)
    {
        // :47-53 Bubbles off and none showing: only this check runs. Nothing observed, so turning them on fires no
        // stale event.
        if (_speech is null && !context.BubblesOn)
        {
            _lastObservation = null;
            if (_demoAt is { } due && now >= due)
            {
                _demoAt = null;
            }
            Frame = null;
            return null;
        }
        var isShown = context.IsShown;
        var isDragging = _controller.IsDragging;
        var snapshot = _controller.Snapshot;
        // :55-57
        var observation = new SpeechObservation(snapshot.Mode, snapshot.Action, isDragging);
        // :58
        var events = SpeechTriggers.Events(_lastObservation, observation);
        // :59-60 A hidden pet observes nothing, so coming back does not count as falling asleep or waking.
        _lastObservation = isShown ? observation : null;
        // :61-64 The tour's sticky bubble branches off here (later plan).

        // :66-70 Ended first, so this tick's trigger (a drag's pickedUp line) can take its place.
        if (_speech is { } speech
            && (!speech.Session.Survives(context.BubblesOn, isShown, isDragging)
                || speech.Session.Phase(now).Kind == SpeechPhaseKind.Closed
                || !_floor.Arbiter.Holds(Label, now)))
        {
            End();
        }
        // :71-73 The demo line is due once, while no bubble shows; with bubbles off or the pet hidden it is dropped.
        var demoDue = _speech is null && _demoAt is { } at && now >= at;
        if (demoDue)
        {
            _demoAt = null;
        }
        // :74-76
        if (isShown && context.BubblesOn)
        {
            Start(events, observation, snapshot, now, context, demoDue);
        }
        // :77
        Frame = _speech is null ? null : Show(now);
        return Frame;
    }

    /// <summary>Says <paramref name="speechEvent"/> now, from outside the pet's own tick (Swift <c>say</c>,
    /// :113-123): the welcome or an encounter's greeting. Needs the pet shown, bubbles on and the pet not held; a
    /// non-interactive event also needs no bubble showing and a free floor. <paramref name="pool"/> replaces the
    /// event's own lines. Returns the bubble's session, or null when nothing was said.</summary>
    public SpeechSession? Say(SpeechEvent speechEvent, double now, SpeechContext context,
                              IReadOnlyList<string>? pool = null, bool isFirstReturnToday = false)
    {
        // :114 (the tour check joins here later)
        if (!context.BubblesOn || !context.IsShown || _controller.IsDragging)
        {
            return null;
        }
        // :118-122
        if (!Speak(speechEvent, now, context, pool, isFirstReturnToday) || _speech is null)
        {
            return null;
        }
        Frame = Show(now);
        return _speech.Session;
    }

    /// <summary>Closes the bubble at once and frees the floor; safe with nothing showing (Swift <c>endSpeech</c>,
    /// :81-87). Call it when the pet is removed, hidden for good or fails, so the floor never stays taken.</summary>
    public void End()
    {
        if (_speech is null)
        {
            return;
        }
        _floor.Arbiter.Release(Label);
        _speech = null;
        Frame = null;
    }

    /// <summary>The bitmap for <paramref name="key"/> (normally <see cref="Frame"/>'s), drawn with this speech's one
    /// text layout (review rule: one <see cref="BubbleText"/> per speech, <c>Render(layout, tailX, visible)</c> per
    /// reveal step). Null when the bubble resources are unavailable.</summary>
    public RgbaImage? Render(BubbleImageKey key) =>
        _bubbles.Raster is { } raster ? key.Render(raster, _speech?.Text) : null;

    // Starting

    /// <summary>Swift <c>startSpeech</c> (:95-108): this tick's events, then an ambient line; stops at the first that
    /// speaks. While the user is away only the falling-asleep line and the owner's own touch speak; a pet in an
    /// encounter makes no ambient remark.</summary>
    private void Start(IReadOnlyList<SpeechEvent> events, SpeechObservation observation, BehaviorSnapshot snapshot,
                       double now, SpeechContext context, bool demoDue)
    {
        // :97
        if (demoDue && _demoText is { } demo && StartDemo(demo, now))
        {
            return;
        }
        if (context.UserAway)
        {
            foreach (var speechEvent in events)
            {
                if ((speechEvent.IsInteractive || speechEvent == SpeechEvent.FellAsleep)
                    && Speak(speechEvent, now, context, pool: null, isFirstReturnToday: false))
                {
                    return;
                }
            }
            return;
        }
        var candidates = events.ToList();
        if (snapshot.Encounter is null && _rules.AmbientDue(now, observation))
        {
            candidates.Add(SpeechEvent.Ambient);
        }
        foreach (var speechEvent in candidates)
        {
            if (Speak(speechEvent, now, context, pool: null, isFirstReturnToday: false))
            {
                return;
            }
        }
    }

    /// <summary>Swift <c>speak</c> (:128-147): an interactive event replaces this pet's bubble and takes the floor from
    /// any other pet; any other event needs no bubble showing and a free floor, and takes the floor before asking the
    /// rules, so a pet that cannot speak now loses nothing. A returned line counts as spoken.</summary>
    private bool Speak(SpeechEvent speechEvent, double now, SpeechContext context, IReadOnlyList<string>? pool,
                       bool isFirstReturnToday)
    {
        string? Line() => _rules.Line(speechEvent, now, context.Language, context.Hour, isFirstReturnToday, pool);

        if (speechEvent.IsInteractive)
        {
            if (Line() is not { } interactive)
            {
                return false;
            }
            // Windows guard first (review M-2): an unshowable line must not close this bubble or take the floor.
            if (_bubbles.Raster is not { } raster || !IsShowable(raster, interactive))
            {
                return false;
            }
            End();
            _floor.Arbiter.Take(Label, now + SpeechSession.MaximumLife);
            return Begin(new SpeechSession(interactive, speechEvent, now), now);
        }
        if (_speech is not null || !_floor.Arbiter.Claim(Label, now, now + SpeechSession.MaximumLife))
        {
            return false;
        }
        if (Line() is not { } line)
        {
            _floor.Arbiter.Release(Label);
            return false;
        }
        return Begin(new SpeechSession(line, speechEvent, now), now);
    }

    /// <summary>Swift <c>startDemoSpeech</c> (:158-165): skips probability and gap, keeps the length limit and the
    /// floor.</summary>
    private bool StartDemo(string text, double now)
    {
        if (text.Length == 0 || new StringInfo(text).LengthInTextElements > SpeechLines.MaxLength)
        {
            _log?.Invoke(FormattableString.Invariant(
                $"speech: --demo-speech text is empty or longer than {SpeechLines.MaxLength} characters"));
            return false;
        }
        if (!_floor.Arbiter.Claim(Label, now, now + SpeechSession.MaximumLife))
        {
            return false;
        }
        return Begin(new SpeechSession(text, SpeechEvent.Ambient, now), now);
    }

    /// <summary>Swift <c>begin</c> (:167-178): without the art (logged once by <see cref="BubbleResources"/>) the
    /// floor is released and nothing shows; otherwise the claim is extended to the session's end and the line is laid
    /// out at the current scale. Shown at the end of this tick.</summary>
    private bool Begin(SpeechSession session, double now)
    {
        if (_bubbles.Raster is not { } raster || !IsShowable(raster, session.Text))
        {
            _floor.Arbiter.Release(Label);
            return false;
        }
        _ = _floor.Arbiter.Claim(Label, now, session.End);
        _speech = new Shown(session, raster.Layout(session.Text, PixelsPerBubblePixel));
        return true;
    }

    /// <summary>Windows guard (see the class remarks): not empty, at most <see cref="SpeechLines.MaxLength"/>
    /// characters, every scalar in the font.</summary>
    private static bool IsShowable(BubbleRaster raster, string text) =>
        text.Length > 0
        && new StringInfo(text).LengthInTextElements <= SpeechLines.MaxLength
        && raster.CanDraw(text);

    // Showing

    private int PixelsPerBubblePixel => BubblePlacement.PixelsPerBubblePixel(_controller.Space.Scale);

    /// <summary>Swift <c>showSpeech</c> (:233-268): places the bubble over the head half of the pose rect and picks
    /// the drawing for the session's phase. The line is laid out again when the scale changed (:236-239).</summary>
    private BubbleFrame? Show(double now)
    {
        if (_speech is not { } speech || _bubbles.Raster is not { } raster)
        {
            return null;
        }
        var perPixel = PixelsPerBubblePixel;
        if (speech.Text.Scale != perPixel)
        {
            speech = speech with { Text = raster.Layout(speech.Session.Text, perPixel) };
            _speech = speech;
        }
        var art = raster.Art;
        var width = raster.WidthFor(speech.Text);
        var placement = BubblePlacement.Place(_controller.Space, _controller.PoseRect, _controller.Snapshot.Facing,
            width, art.Height, art.TailWidth, art.CapInset);
        // :248-253
        var phase = speech.Session.Phase(now);
        var popIn = phase.Kind == SpeechPhaseKind.PopIn;
        var visible = phase.Kind switch
        {
            SpeechPhaseKind.PopIn => 0,
            SpeechPhaseKind.Typing => phase.Visible,
            _ => speech.Text.Count,
        };
        var key = new BubbleImageKey(speech.Session.Text, width, placement.TailX, popIn, visible, perPixel);
        return new BubbleFrame(key, placement.Position, placement.PixelSize, popIn);
    }

    /// <summary>A line on screen: its session and its text laid out at the scale it is drawn at (Swift
    /// <c>ShownSpeech</c> without the window).</summary>
    private sealed record Shown(SpeechSession Session, BubbleText Text);
}
