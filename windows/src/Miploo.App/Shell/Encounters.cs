using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>What the coordinator needs for encounters between pets.</summary>
/// <param name="DeckRandom">The greeting deck's random source (Swift <c>SystemRandomNumberGenerator</c>).</param>
/// <param name="UserAway">The user is away (Swift <c>presence.current.isAway</c>); read every tick. Task 5 feeds the
/// presence monitor in here.</param>
/// <param name="DemoMeet"><c>--demo-meet</c> (Mac option): the first two shown pets start 300 points apart around
/// the middle of the primary work area, facing each other.</param>
public sealed record EncounterWiring(IRandomSource DeckRandom, Func<bool> UserAway, bool DemoMeet = false);

/// <summary>One running pet as the encounters see it.</summary>
/// <param name="Id">The pet's id; also its speech label on the floor.</param>
/// <param name="Controller">Its controller (engine, hit rect, press and drag).</param>
/// <param name="Speech">Its speech; null without speech or after speech was turned off for it.</param>
/// <param name="IsShown">Its window is open and it has not failed (Swift <c>window.isVisible</c>).</param>
public readonly record struct EncounterPet(string Id, PetController Controller, PetSpeech? Speech, bool IsShown);

/// <summary>What the coordinator knows this tick, for <see cref="Encounters.Step"/>.</summary>
/// <param name="Pets">The running pets, in library order (Swift: <c>controllers</c>, a dictionary).</param>
/// <param name="Floor">The primary screen's work area, or null without one.</param>
/// <param name="IsUserAway">The user is away (Swift <c>presence.current.isAway</c>).</param>
/// <param name="BubblesOn">The speech-bubbles setting (Swift <c>settings.speechBubbles</c>); false without speech.</param>
/// <param name="Language">For the deck (Swift <c>L10n.currentLanguage</c>).</param>
/// <param name="Hour">For the deck (Swift <c>presence.current.hour</c>).</param>
/// <param name="CanDraw">Whether the bubble font draws a name (Swift <c>PetController.canDraw</c>).</param>
/// <param name="Names">Every pet's name by id (Swift <c>PetCoordinator.names</c>).</param>
/// <param name="SpeechFloor">The one bubble across all pets.</param>
/// <param name="Say">Says a line for a pet and shows it at once (Swift <c>PetController.say(_:pool:)</c>); the
/// session, or null when nothing was said.</param>
public sealed record EncounterView(
    IReadOnlyList<EncounterPet> Pets,
    ScreenSpace? Floor,
    bool IsUserAway,
    bool BubblesOn,
    string Language,
    long Hour,
    Func<string, bool> CanDraw,
    IReadOnlyDictionary<string, string> Names,
    SpeechFloor SpeechFloor,
    Func<string, SpeechEvent, IReadOnlyList<string>, SpeechSession?> Say);

/// <summary>Encounters between pets (Swift <c>PetCoordinator+Encounters.swift</c> and its <c>EncounterBook</c>): after
/// every tick, two free pets whose visible areas came close greet each other. The rules (<see cref="EncounterRules"/>)
/// and the order of the greeting (<see cref="EncounterSession"/>) live in the core; this class only feeds them what the
/// controllers show and carries out the session's commands on the controllers' engines. One session runs at a time.
/// It is created and first stepped on the tick its pair was found, from the same engine state, so both
/// <c>BeginEncounter</c> calls see what the candidates saw.</summary>
/// <remarks>Not in this port yet: the first-run tour's guide (never a candidate, leaves a greeting it is in), which
/// comes with the tour. Not thread-safe: the UI thread only.</remarks>
public sealed class Encounters
{
    /// <summary>One deck for every pet, in memory only, so each meeting says something new (Swift :9-10).</summary>
    private readonly GreetingDeck _deck;

    /// <summary>The exchange the session in progress says, drawn at its first line, so a meeting that says nothing
    /// uses up no card (Swift :11-13).</summary>
    private GreetingExchange? _exchange;

    /// <summary>The bubble each pet said for the session in progress, so "speaking" means that bubble and no other
    /// (Swift :14-15).</summary>
    private readonly Dictionary<string, SpeechSession> _bubbles = new(StringComparer.Ordinal);

    private readonly Action<string>? _log;

    /// <param name="deckRandom">The deck's random source (Swift <c>SystemRandomNumberGenerator</c>).</param>
    /// <param name="log">Hears one line when a greeting starts and one when it ends (a Windows diagnostic).</param>
    public Encounters(IRandomSource deckRandom, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(deckRandom);
        _deck = new GreetingDeck(deckRandom);
        _log = log;
    }

    /// <summary>The cooldowns (Swift :7).</summary>
    public EncounterRules Rules { get; } = new();

    /// <summary>The one greeting in progress (Swift :8).</summary>
    public EncounterSession? Session { get; private set; }

    /// <summary>The exchange the session in progress says, once its first line was asked for.</summary>
    public GreetingExchange? Exchange => _exchange;

    /// <summary>Swift <c>stepEncounters(now:)</c> (:25-43), once per tick after every pet stepped.</summary>
    public void Step(double now, EncounterView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (Session is null)
        {
            // :27
            if (view.Pets.Count < 2 || view.IsUserAway)
            {
                return;
            }
            // :28-31
            var candidates = Candidates(view);
            if (candidates.Count < 2 || Rules.Pair(candidates, now, view.IsUserAway) is not { } pair)
            {
                return;
            }
            // :32-33
            Session = new EncounterSession(pair.Left, pair.Right, now);
            _bubbles.Clear();
            _log?.Invoke($"encounter: {pair.Left} meets {pair.Right}");
        }
        // :35-42
        var session = Session;
        var commands = session.Step(now, Side(session.Left, now, view), Side(session.Right, now, view), view.BubblesOn);
        foreach (var command in commands)
        {
            CarryOut(command, session, now, view);
        }
    }

    /// <summary>Forgets the session without touching the engines (Swift <c>stop()</c>, PetCoordinator.swift:87-88:
    /// every controller is stopped then).</summary>
    public void Reset()
    {
        Session = null;
        _exchange = null;
        _bubbles.Clear();
    }

    /// <summary>After an exception inside <see cref="Step"/> (a Windows addition; the Swift cannot throw there): ends
    /// both pets' holds, each leaving away from the other as <see cref="EncounterSession"/> would, and forgets the
    /// session, so no pet is left standing. The pair's cooldown is recorded at <paramref name="now"/> as if they had
    /// greeted: the Mac records only a greeting (:112-113) because its session cannot fail, and without the record an
    /// error that repeats mid-session would pair the same two pets again a second or two later, every time. Never
    /// throws.</summary>
    public void Abandon(IReadOnlyList<EncounterPet> pets, double now)
    {
        ArgumentNullException.ThrowIfNull(pets);
        if (Session is { } session)
        {
            Rules.Record(session.Left, session.Right, now);
            foreach (var (id, leave) in new[] { (session.Left, Facing.Left), (session.Right, Facing.Right) })
            {
                try
                {
                    Find(pets, id)?.Controller.Engine.EndEncounter(leave);
                }
                catch (Exception)
                {
                    // The pet is beyond help here; its own tick reports what is wrong with it.
                }
            }
        }
        Reset();
    }

    // MARK: - Observing

    /// <summary>Swift <c>encounterCandidates()</c> (:49-62): every shown pet with a visible area on the encounter floor;
    /// free to greet when its engine allows it and the user is not holding it.</summary>
    private static List<EncounterCandidate> Candidates(EncounterView view)
    {
        var candidates = new List<EncounterCandidate>(view.Pets.Count);
        if (view.Floor is not { } floor)
        {
            return candidates;
        }
        foreach (var pet in view.Pets)
        {
            if (Span(pet, floor.VisibleFrame) is not { } span)
            {
                continue;
            }
            var controller = pet.Controller;
            var isFree = controller.Engine.CanEncounter && !controller.IsDragging && !controller.IsPressed;
            candidates.Add(new EncounterCandidate(pet.Id, span.MinX, span.MaxX, isFree));
        }
        return candidates;
    }

    /// <summary>Swift <c>encounterSpan(of:floor:)</c> (:67-72): the drawn frame's visible pixels (they follow the
    /// sprite's flip), when the pet is shown and on the encounter floor. The floor is the primary work area: the
    /// Windows <see cref="ScreenSpace"/> knows no other part of the screen (the Mac uses the whole screen frame; pets
    /// walk on the work area's floor either way).</summary>
    private static RectD? Span(EncounterPet pet, RectD floor)
    {
        var hit = pet.Controller.HitRect;
        if (!pet.IsShown || IsEmpty(hit) || !Intersects(floor, hit))
        {
            return null;
        }
        return hit;
    }

    /// <summary>Swift <c>side(of:now:)</c> (:76-90): what the session needs to know about one pet this tick. A pet
    /// that is gone, hidden or held, or whose engine left the encounter, or any pet while the user is away, is not
    /// present.</summary>
    private EncounterSession.Side Side(string id, double now, EncounterView view)
    {
        // :77-79
        if (Find(view.Pets, id) is not { } pet)
        {
            return new EncounterSession.Side(IsPresent: false, Phase: null, IsSpeaking: false, FloorIsFree: false);
        }
        var controller = pet.Controller;
        // :80-84 (the tour's guide joins here later)
        var phase = controller.Snapshot.Encounter;
        var isPresent = pet.IsShown && phase is not null && !controller.IsDragging && !view.IsUserAway;
        // :85
        var isSpeaking = _bubbles.TryGetValue(id, out var bubble) && pet.Speech?.Session == bubble;
        // :86-88 The pet's own bubble blocks it too: a greeting is never said over it, so it would be lost.
        var othersHold = view.Pets.Any(other => !string.Equals(other.Id, id, StringComparison.Ordinal)
            && view.SpeechFloor.Arbiter.Holds(other.Id, now));
        var floorIsFree = pet.Speech?.Session is null && !othersHold;
        return new EncounterSession.Side(isPresent, phase, isSpeaking, floorIsFree);
    }

    // MARK: - Carrying out

    /// <summary>Swift <c>carryOut(_:in:now:)</c> (:94-119).</summary>
    private void CarryOut(EncounterSession.Command command, EncounterSession session, double now, EncounterView view)
    {
        switch (command)
        {
            case EncounterSession.Command.Begin begin:
                // :96-97
                Find(view.Pets, begin.Pet)?.Controller.Engine.BeginEncounter(begin.Facing, EncounterSession.EngineHold);
                break;
            case EncounterSession.Command.Say say:
            {
                // :99-102 The reply answers the opener; after a skipped opener the right pet says the opener itself.
                var exchange = _exchange ?? _deck.Draw(view.Language, view.Hour);
                _exchange = exchange;
                // :103-104
                var line = say.Event == SpeechEvent.GreetingReply ? exchange.Reply : exchange.Opener;
                var text = line.Text(view.Names.GetValueOrDefault(say.OtherPet), view.CanDraw);
                // :105-107
                if (view.Say(say.Pet, say.Event, [text]) is { } bubble)
                {
                    _bubbles[say.Pet] = bubble;
                }
                break;
            }
            case EncounterSession.Command.End end:
                // :108-109
                Find(view.Pets, end.Pet)?.Controller.Engine.EndEncounter(end.Leave);
                break;
            case EncounterSession.Command.Finished finished:
                // :110-117 The reply bubble is left to close on its own while its pet walks off.
                if (finished.Recorded)
                {
                    Rules.Record(session.Left, session.Right, now);
                }
                _log?.Invoke($"encounter: {session.Left} and {session.Right} part ({(finished.Recorded ? "greeted" : "no greeting")}, {_bubbles.Count} line(s) said)");
                Reset();
                break;
            default:
                throw new InvalidOperationException($"Unknown encounter command {command}.");
        }
    }

    private static EncounterPet? Find(IReadOnlyList<EncounterPet> pets, string id)
    {
        foreach (var pet in pets)
        {
            if (string.Equals(pet.Id, id, StringComparison.Ordinal))
            {
                return pet;
            }
        }
        return null;
    }

    /// <summary><c>NSRect.isEmpty</c>: no width or no height (NaN counts as empty).</summary>
    private static bool IsEmpty(RectD rect) => !(rect.Width > 0) || !(rect.Height > 0);

    /// <summary><c>NSRect.intersects</c>: the rectangles share an area; empty rectangles intersect nothing.</summary>
    private static bool Intersects(RectD a, RectD b) =>
        !IsEmpty(a) && !IsEmpty(b) && a.MinX < b.MaxX && b.MinX < a.MaxX && a.MinY < b.MaxY && b.MinY < a.MaxY;
}
