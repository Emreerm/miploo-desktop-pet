using Miploo.App.Shell.Tour;
using Miploo.Core;

namespace Miploo.App.Shell;

// The first-run tour's hooks (Swift PetCoordinator.swift:17-22, 57-60, 94, 145-164, 187 and
// PetCoordinator+Encounters.swift:51-84): the tour is stepped after every tick and every reload, the ticker keeps
// running for it, its guide neither welcomes nor meets another pet, and the guide's speech is the tour's.
public sealed partial class PetCoordinator : ITourStage
{
    /// <summary>The pet whose speech the tour took (<see cref="ITourStage.BeginGuide"/>) and its sticky line: a pet made
    /// again by a reload (a new <see cref="PetSpeech"/>) guides on with the same line (on the Mac the controller, and
    /// its tour state, survive the reload).</summary>
    private string? _guiding;
    private string? _guideLine;

    /// <summary>The first-run tour, stepped after every tick and every reload (Swift <c>tour</c>); null for none.</summary>
    public ITourHost? Tour { get; set; }

    /// <summary>The pet the tour holds (Swift <c>tourGuide</c>): it never welcomes the user and never meets another
    /// pet.</summary>
    private string? TourGuide => Tour?.GuideId;

    /// <summary>Steps the tour (Swift <c>tour?.pump()</c>). Never throws: a failure is logged (throttled) and the pets
    /// go on.</summary>
    private void StepTour()
    {
        if (_stopped || Tour is not { } tour)
        {
            return;
        }
        try
        {
            tour.Pump();
        }
        catch (Exception error)
        {
            _errors.Report($"tour|{error.GetType().Name}",
                FormattableString.Invariant($"tour: a step failed ({LogText.Failure(error)})"));
        }
    }

    /// <summary>A pet just started (<see cref="StartPet"/>): the guide made again by a reload guides on.</summary>
    private void ResumeGuide(Entry entry)
    {
        if (entry.Id != _guiding || entry.Speech is not { } speech)
        {
            return;
        }
        speech.BeginTour();
        if (_guideLine is { } line)
        {
            speech.ShowTourLine(line);
        }
    }

    /// <summary>The running pet <paramref name="id"/>, or null.</summary>
    private Entry? Running(string id) => _entries.FirstOrDefault(entry => entry.Id == id && !entry.Failed);

    /// <summary>Changes the guide's speech and shows the result at once (the Mac closes the bubble inside the call).
    /// A failure turns that pet's speech off, as any speech failure does.</summary>
    private void GuideSpeech(string id, Action<PetSpeech> change)
    {
        if (Running(id) is not { Speech: { } speech } entry)
        {
            return;
        }
        try
        {
            change(speech);
            ShowBubble(entry, speech.Frame);
        }
        catch (Exception error)
        {
            SpeechFailed(entry, error);
        }
    }

    void ITourStage.LibraryWritten() => RequestReload();

    double ITourStage.Now => PetNow(_platform.Clock.Seconds);

    bool ITourStage.IsLoaded(string id) => Running(id) is not null;

    bool ITourStage.IsOnScreen(string id) => Running(id) is { } entry && IsShown(entry);

    bool ITourStage.IsCovered => _visibility.Covered;

    bool ITourStage.IsUserAway => _presence?.Current.IsAway ?? false;

    bool ITourStage.LibraryUnreadable => _libraryUnreadable;

    string ITourStage.NameOf(string id) => Names.GetValueOrDefault(id, "");

    bool ITourStage.CanDraw(string text) => _speech?.Resources.CanDraw(text) ?? false;

    void ITourStage.BeginGuide(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        _guiding = id;
        _guideLine = null;
        GuideSpeech(id, speech => speech.BeginTour());
    }

    void ITourStage.ShowGuideLine(string id, string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (id != _guiding)
        {
            return;
        }
        _guideLine = line;
        GuideSpeech(id, speech => speech.ShowTourLine(line));
    }

    void ITourStage.EndGuide(string id)
    {
        if (id == _guiding)
        {
            _guiding = null;
            _guideLine = null;
        }
        GuideSpeech(id, speech => speech.EndTour());
    }

    IReadOnlySet<SpeechEvent> ITourStage.TakeGuideEvents(string id) =>
        Running(id)?.Speech?.TakeTourEvents() ?? new HashSet<SpeechEvent>();

    void ITourStage.KeepTicking(object owner, bool keep)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (keep && !_stopped)
        {
            // Nothing of its own to step: the after-tick step pumps the tour.
            _ticker.Add(owner, static _ => { });
        }
        else
        {
            _ticker.Remove(owner);
        }
    }
}
