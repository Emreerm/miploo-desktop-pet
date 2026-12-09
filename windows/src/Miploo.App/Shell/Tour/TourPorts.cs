using Miploo.Core;

namespace Miploo.App.Shell.Tour;

/// <summary>The tour's last card, by the tray icon (Swift <c>TourCard</c>; the window is part 5 Task 7). Called on the
/// UI thread. The card calls back on the UI thread too.</summary>
public interface ITourCard
{
    /// <summary>Opens the card, or keeps it open. <paramref name="onCopyPrompt"/> is its Copy Prompt button (the card
    /// shows "Copied" itself), <paramref name="onImport"/> its Import… button and <paramref name="onDone"/> its Done
    /// button and Escape. The card does not close itself for any of them: the tour closes it.</summary>
    void Show(Action onCopyPrompt, Action onImport, Action onDone);

    /// <summary>Closes the card; nothing when it is closed.</summary>
    void Hide();

    bool IsShowing { get; }
}

/// <summary>What the tour sees of the running pets and asks of them: the coordinator implements it (Swift
/// <c>TourController</c> reads <c>PetCoordinator</c> and its controllers). UI thread only.</summary>
public interface ITourStage
{
    /// <summary>The pets' time in seconds (Swift <c>CACurrentMediaTime</c>): it stands still while a full-screen app
    /// covers them, so neither the script nor the guide wait counts that time.</summary>
    double Now { get; }

    /// <summary>The pet runs (Swift <c>controllers[id]?.pet != nil</c>): started and not failed, shown on screen or
    /// not.</summary>
    bool IsLoaded(string id);

    /// <summary>The pet's window shows (Swift <c>pet != nil &amp;&amp; window.isVisible</c>): running, and neither a
    /// full-screen app nor Hide Pets hides it.</summary>
    bool IsOnScreen(string id);

    /// <summary>A full-screen app covers the pets (Windows; the Mac's panels never show over one).</summary>
    bool IsCovered { get; }

    /// <summary>The user is away (presence).</summary>
    bool IsUserAway { get; }

    /// <summary>The last read of the library index failed.</summary>
    bool LibraryUnreadable { get; }

    /// <summary>The pet's name as last read; empty when unknown.</summary>
    string NameOf(string id);

    /// <summary>The bubble font can draw every character of <paramref name="text"/>.</summary>
    bool CanDraw(string text);

    /// <summary>The pet speaks only for the tour from now on (Swift <c>beginTour</c>).</summary>
    void BeginGuide(string id);

    /// <summary>The guide's sticky line (Swift <c>showTourLine</c>).</summary>
    void ShowGuideLine(string id, string line);

    /// <summary>The pet gets its own speech back (Swift <c>endTour</c>); safe for a pet that is gone.</summary>
    void EndGuide(string id);

    /// <summary>The guide's petted, picked-up and landed events since the last call.</summary>
    IReadOnlySet<SpeechEvent> TakeGuideEvents(string id);

    /// <summary>The tour wrote to the library (the sample pet, a hidden guide shown): read it again now, not only
    /// when the watcher sees the write, so the guide starts even without a working watcher (review p5 M-3).</summary>
    void LibraryWritten();

    /// <summary>Keeps the pets' ticker running for <paramref name="owner"/> while <paramref name="keep"/> (Swift
    /// <c>keepTicking</c>/<c>stopTicking</c>), so the tour is stepped even with no pet ticking.</summary>
    void KeepTicking(object owner, bool keep);
}

/// <summary>The coordinator's view of the tour: it steps it after every tick and every reload and keeps its guide out
/// of the welcome and the encounters.</summary>
public interface ITourHost
{
    /// <summary>The pet the tour holds (waiting for it or guiding with it), or null.</summary>
    string? GuideId { get; }

    /// <summary>Steps the tour now.</summary>
    void Pump();
}

/// <summary>The library calls of the tour. Blocking (file locks): called off the UI thread only.</summary>
public interface ITourLibrary
{
    IReadOnlyList<PetRecord> Pets();

    /// <summary>Shows a pet hidden on its own (the watcher's reload then starts it).</summary>
    void ShowPet(string id);

    /// <summary>Adds Boncuk to an empty library (<see cref="SamplePet"/>); null, writing nothing, when the library has
    /// a pet.</summary>
    PetRecord? InstallSample();
}

/// <summary><see cref="ITourLibrary"/> over the app's <see cref="PetLibrary"/>.</summary>
public sealed class PetLibraryTourLibrary : ITourLibrary
{
    private readonly PetLibrary _library;

    public PetLibraryTourLibrary(PetLibrary library) =>
        _library = library ?? throw new ArgumentNullException(nameof(library));

    public IReadOnlyList<PetRecord> Pets() => _library.Pets();

    public void ShowPet(string id) => _library.SetHidden(false, id);

    public PetRecord? InstallSample() =>
        SamplePet.InstallIfLibraryEmpty(_library) ? _library.Pets().FirstOrDefault() : null;
}
