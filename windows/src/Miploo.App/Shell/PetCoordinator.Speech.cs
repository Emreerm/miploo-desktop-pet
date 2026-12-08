using Avalonia.Input;
using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell;

// Speech: the shared floor, each pet's line and bubble, and the lines' language.
public sealed partial class PetCoordinator
{
    /// <summary>The lines' language code as last read (p3 final review I1: the source reads the Windows UI languages
    /// through Win32, so it is read at most once a second, and at once on a settings change); null before the first
    /// read.</summary>
    private string? _language;
    /// <summary>When (monotonic seconds) <see cref="_language"/> was read.</summary>
    private double? _languageReadAt;

    /// <summary>Least time between two reads of the language source, in seconds (the presence sample's interval).
    /// </summary>
    public const double LanguageInterval = 1;

    /// <summary>The one bubble across all pets.</summary>
    internal SpeechFloor Floor => _floor;

    /// <summary>The running pets' speech, in library order; empty without <see cref="SpeechWiring"/> (and for a pet
    /// whose speech was turned off after an error).</summary>
    internal IReadOnlyList<PetSpeech> Speeches =>
        _entries.Where(entry => entry.Speech is not null).Select(entry => entry.Speech!).ToArray();

    /// <summary>Says <paramref name="speechEvent"/> for pet <paramref name="petId"/> now, from outside its tick
    /// (welcome, greetings; Swift <c>PetController.say</c>), and shows the bubble at once (Swift shows it inside
    /// <c>say</c>, :121). Null when nothing was said.</summary>
    public SpeechSession? Say(string petId, SpeechEvent speechEvent, IReadOnlyList<string>? pool = null,
                              bool isFirstReturnToday = false)
    {
        if (_entries.FirstOrDefault(candidate => candidate.Id == petId) is not { Speech: { } speech } entry)
        {
            return null;
        }
        try
        {
            var session = speech.Say(speechEvent, PetNow(_platform.Clock.Seconds), Context(entry), pool, isFirstReturnToday);
            if (session is not null)
            {
                ShowBubble(entry, speech.Frame);
            }
            return session;
        }
        catch (Exception error)
        {
            SpeechFailed(entry, error);
            return null;
        }
    }

    /// <summary>The lines' language code: the source's value as read at most <see cref="LanguageInterval"/> ago (a
    /// system language change is picked up within that; a clock that went back reads again). A source that throws
    /// after a good read keeps the last value (logged, read again an interval later; Task 2 review M1: one bad Win32
    /// read must not silence the pets); one that never read well throws here, to the caller (that pet's speech is
    /// turned off, the encounter step is abandoned), and is read again at the next use.</summary>
    private string Language(double now)
    {
        if (_language is null || _languageReadAt is not { } at || now - at >= LanguageInterval || now < at)
        {
            ReadLanguage(now);
        }
        return _language!;
    }

    /// <summary>Reads the source now (see <see cref="Language"/> for a source that throws).</summary>
    private void ReadLanguage(double now)
    {
        try
        {
            _language = _speech is { } speech ? speech.Language() : L10n.CurrentLanguage;
            _languageReadAt = now;
        }
        catch (Exception error) when (_language is not null)
        {
            _languageReadAt = now;
            _errors.Report($"language|{error.GetType().Name}", FormattableString.Invariant(
                $"language: could not be read ({error.GetType().Name}: {error.Message}); the last one ({_language}) is kept"));
        }
    }

    /// <summary>Swift <c>updateSpeech</c>, run after the pet's own update: the pet's bubble for this tick. Never throws;
    /// a failure turns this pet's speech off.</summary>
    private void StepSpeech(Entry entry, double now)
    {
        if (entry.Failed || entry.Speech is not { } speech)
        {
            return;
        }
        try
        {
            ShowBubble(entry, speech.Tick(now, Context(entry)));
        }
        catch (Exception error)
        {
            SpeechFailed(entry, error);
        }
    }

    /// <summary>What the pet's speech needs to know this tick: presence and the hour as last pushed to the pet (Swift
    /// <c>isUserAway</c> and <c>hour</c> of the controller).</summary>
    private SpeechContext Context(Entry entry)
    {
        var wiring = _speech!;
        return new SpeechContext(IsShown: IsShown(entry), BubblesOn: wiring.BubblesOn(),
            UserAway: entry.Controller.IsUserAway, Hour: entry.Controller.Hour,
            Language: Language(_platform.Clock.Seconds));
    }

    /// <summary>Applies a bubble frame: the window is made on the first bubble and hidden, not closed, for none.</summary>
    private void ShowBubble(Entry entry, BubbleFrame? frame)
    {
        if (frame is null)
        {
            entry.Bubble?.Apply(null);
            return;
        }
        if (entry.Bubble is null)
        {
            var current = entry;
            entry.Bubble = _speech!.Windows.Create(entry.Speech!, error => SpeechFailed(current, error));
        }
        entry.Bubble.Apply(frame);
    }

    /// <summary>A failure in a pet's speech or bubble window: logged once, the line ended and the floor freed, the
    /// window closed, and speech turned off for this pet. The pet goes on walking.</summary>
    private void SpeechFailed(Entry entry, Exception error)
    {
        if (entry.Speech is null)
        {
            return;
        }
        var what = $"{error.GetType().Name}: {error.Message}";
        _errors.Report($"speech|{entry.Id}|{error.GetType().Name}",
            FormattableString.Invariant($"pet {entry.Id}: speech turned off after an error ({what})"));
        EndSpeech(entry);
        entry.Speech = null;
    }

    /// <summary>Ends the pet's line (freeing the floor) and closes its bubble window. Never throws.</summary>
    private void EndSpeech(Entry entry)
    {
        try
        {
            entry.Speech?.End();
        }
        catch (Exception error)
        {
            Write($"pet {entry.Id}: ending its speech failed ({error.GetType().Name})");
        }
        // A failure between the floor's Claim and the bubble showing leaves a claim End() does not know about: free
        // it now rather than when it runs out (Release does nothing when another pet holds the floor).
        _floor.Arbiter.Release(entry.Id);
        try
        {
            entry.Bubble?.CloseBubble();
        }
        catch (Exception error)
        {
            Write($"pet {entry.Id}: closing its bubble window failed ({error.GetType().Name})");
        }
        entry.Bubble = null;
    }
}
