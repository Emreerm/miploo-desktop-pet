using Miploo.App.Shell;
using Miploo.App.Shell.Tour;
using Miploo.App.Tests.Import;
using Miploo.Core;
using Miploo.Core.Tests;

namespace Miploo.App.Tests.Tour;

/// <summary>The tour controller with fakes for the pets, the card and the library (Swift TourController.swift; the Mac
/// has no tests of its own for it: <c>Tests/</c> holds only the core tests, among them <c>TourScript</c>'s, already
/// ported). Library calls run through <see cref="ScriptedWork"/>, menu actions through <see cref="FakeUiThread"/>, and
/// time is the stage's clock, moved by hand.</summary>
public sealed class TourControllerTests : IDisposable
{
    private readonly TempDirectory _root = new("miploo-tour");
    private readonly SettingsStore _settings;
    private readonly FakeStage _stage = new();
    private readonly FakeCard _card = new();
    private readonly FakeTourLibrary _library = new();
    private readonly ScriptedWork _work = new();
    private readonly FakeUiThread _ui = new();
    private readonly FakeClipboard _clipboard = new();
    private readonly List<string> _log = [];
    private int _imports;
    private int _stateChanges;

    public TourControllerTests()
    {
        _settings = new SettingsStore(Path.Combine(_root.Path, "settings.json"), new LaunchOptions(), warn: null);
    }

    public void Dispose()
    {
        _settings.Dispose();
        _root.Dispose();
    }

    private TourController NewTour(bool persists = true)
    {
        var tour = new TourController(_library, _stage, _card, _settings, _work, _ui, _clipboard, () => _imports++,
            new SplitMix64(1), persists, _log.Add);
        tour.StateChanged += () => _stateChanges++;
        return tour;
    }

    private static string Language => L10n.CurrentLanguage;

    private static string Line(TourStep step, string name = "Pamuk") => TourLines.Line(step, name, Language, _ => true);

    private static IReadOnlyList<string> Cheers(TourStep step) => TourLines.Cheers(step, Language);

    private PetRecord AddPet(string id, string name, bool hidden = false, bool running = true, bool onScreen = true)
    {
        var record = new PetRecord(id, name, hidden);
        _library.Records.Add(record);
        if (running)
        {
            _stage.Put(id, name, onScreen);
        }
        return record;
    }

    /// <summary>Show Tour with one pet on screen, the library read done: the tour runs and said hello.</summary>
    private TourController Guiding()
    {
        AddPet("pet-1", "Pamuk");
        var tour = NewTour();
        tour.Start(fromMenu: true);
        _work.RunAll();
        Assert.True(tour.IsRunning);
        return tour;
    }

    /// <summary>The coordinator's ticks: 30 a second, each moving the clock and pumping the tour.</summary>
    private void Tick(TourController tour, double seconds)
    {
        var ticks = Math.Max(1, (int)Math.Ceiling(seconds * 30 - 1e-9));
        for (var index = 0; index < ticks; index++)
        {
            _stage.Now += 1.0 / 30;
            tour.Pump();
        }
    }

    /// <summary>Runs the guided tour to its card by touching the guide at every step.</summary>
    private TourController AtTheCard()
    {
        var tour = Guiding();
        Tick(tour, 3.1);
        _stage.Touch("pet-1", SpeechEvent.Petted);
        Tick(tour, 1.6);
        _stage.Touch("pet-1", SpeechEvent.PickedUp);
        Tick(tour, 1.6);
        _stage.Touch("pet-1", SpeechEvent.Landed);
        Tick(tour, 1.6);
        Tick(tour, 2.1);
        Assert.True(_card.IsShowing);
        return tour;
    }

    private void AssertEndedAndSeen(TourController tour, bool seen = true)
    {
        Assert.False(tour.IsRunning);
        Assert.Null(tour.GuideId);
        Assert.False(_card.IsShowing);
        Assert.Empty(_stage.Ticking);
        Assert.Equal(seen, _settings.TourSeen);
    }

    // Show Tour: the guide (TourController.swift:96-132)

    [Fact]
    public void ShowTourGuidesWithThePetOnScreenAndSaysHello()
    {
        var tour = Guiding();

        Assert.Equal("pet-1", tour.GuideId);
        Assert.Equal(["pet-1"], _stage.Began);
        Assert.Equal([("pet-1", Line(TourStep.Hello))], _stage.Lines);
        Assert.Contains(tour, _stage.Ticking);
        Assert.Equal(1, _stateChanges);
        Assert.False(_settings.TourSeen);
    }

    [Fact]
    public void TheLibraryIsReadInTheBackgroundHalf()
    {
        AddPet("pet-1", "Pamuk");
        var tour = NewTour();
        tour.Start(fromMenu: true);

        // Starting already counts as running (the menu offers Skip Tour), but nothing is chosen yet.
        Assert.True(tour.IsRunning);
        Assert.Equal(1, _stateChanges);
        Assert.Equal(1, _work.Pending);
        Assert.Empty(_stage.Began);

        _work.RunBackground();
        Assert.Empty(_stage.Began);
        _work.RunUi();
        Assert.Equal(["pet-1"], _stage.Began);
    }

    [Fact]
    public void TheGuideIsTheFirstPetRunning()
    {
        // Ahead of the first not hidden (pet-2, not running yet).
        AddPet("pet-1", "Pamuk", hidden: true, running: false);
        AddPet("pet-2", "Zeytin", running: false);
        AddPet("pet-3", "Fındık", running: true, onScreen: false);
        AddPet("pet-4", "Mısır");
        var tour = NewTour();
        tour.Start(fromMenu: true);
        _work.RunAll();

        Assert.Equal("pet-3", tour.GuideId);
        // Running but not on screen yet: waited for.
        Assert.Empty(_stage.Began);
        _stage.OnScreen.Add("pet-3");
        tour.Pump();
        Assert.Equal(["pet-3"], _stage.Began);
        Assert.Empty(_library.Shown);
    }

    [Fact]
    public void WithNoPetRunningTheGuideIsTheFirstNotHiddenOnItsOwn()
    {
        AddPet("pet-1", "Pamuk", hidden: true, running: false);
        AddPet("pet-2", "Zeytin", running: false);
        var tour = NewTour();
        tour.Start(fromMenu: true);
        _work.RunAll();

        Assert.Equal("pet-2", tour.GuideId);
        Assert.Empty(_library.Shown);
        Assert.Empty(_stage.Began);
        _stage.Put("pet-2", "Zeytin");
        tour.Pump();
        Assert.Equal(["pet-2"], _stage.Began);
        Assert.Equal(Line(TourStep.Hello, "Zeytin"), _stage.LastLine);
    }

    [Fact]
    public void WithEveryPetHiddenOnItsOwnTheFirstIsShownInTheBackground()
    {
        AddPet("pet-1", "Pamuk", hidden: true, running: false);
        AddPet("pet-2", "Zeytin", hidden: true, running: false);
        var tour = NewTour();
        tour.Start(fromMenu: true);
        _work.RunOne();
        Assert.Equal("pet-1", tour.GuideId);
        Assert.Empty(_library.Shown);
        Assert.Equal(0, _stage.LibraryWrites);

        _work.RunAll();
        Assert.Equal(["pet-1"], _library.Shown);
        // The coordinator reads the library again, watcher or not (review p5 M-3).
        Assert.Equal(1, _stage.LibraryWrites);
        _stage.Put("pet-1", "Pamuk");
        tour.Pump();
        Assert.Equal(["pet-1"], _stage.Began);
    }

    [Fact]
    public void WithNoPetTheSampleIsInstalledAndGuides()
    {
        var tour = NewTour();
        tour.Start(fromMenu: true);
        _work.RunAll();

        Assert.Equal(1, _library.Installs);
        Assert.True(_settings.SamplePetInstalled);
        Assert.Equal("pet-boncuk", tour.GuideId);
        // The coordinator reads the library again, watcher or not (review p5 M-3).
        Assert.Equal(1, _stage.LibraryWrites);
        _stage.Put("pet-boncuk", "Boncuk");
        tour.Pump();
        Assert.Equal(Line(TourStep.Hello, "Boncuk"), _stage.LastLine);
    }

    [Fact]
    public void HideAllPetsIsTurnedOffForTheTour()
    {
        _settings.IsHidden = true;
        var tour = Guiding();

        Assert.False(_settings.IsHidden);
        Assert.Equal("pet-1", tour.GuideId);
    }

    [Fact]
    public void ASampleThatCannotBeInstalledLeavesTheTourIdle()
    {
        _library.Sample = null;
        var tour = NewTour();
        tour.Start(fromMenu: true);
        _work.RunAll();

        AssertEndedAndSeen(tour, seen: false);
        Assert.False(_settings.SamplePetInstalled);
        Assert.Equal(2, _stateChanges);
        Assert.Equal(0, _stage.LibraryWrites);
    }

    [Fact]
    public void AnUnreadableLibraryStartsNoTour()
    {
        _library.ReadFails = new IOException("disk");
        var tour = NewTour();
        tour.Start(fromMenu: true);
        _work.RunAll();

        AssertEndedAndSeen(tour, seen: false);
        // The failure's kind, never its message (review p5 I-1).
        Assert.Contains(_log, line => line.Contains("tour", StringComparison.Ordinal)
            && line.Contains("IOException 0x", StringComparison.Ordinal) && !line.Contains("disk", StringComparison.Ordinal));
        Assert.Equal(2, _stateChanges);
    }

    [Fact]
    public void ShowTourWhileRunningDoesNothing()
    {
        var tour = Guiding();
        tour.Start(fromMenu: true);
        tour.Start(fromMenu: false);
        tour.StartIfFirstLaunch();

        Assert.Equal(0, _work.Pending);
        Assert.Single(_stage.Began);
        Assert.Equal(1, _stateChanges);
    }

    // The first launch (TourController.swift:82-94)

    [Fact]
    public void TheFirstLaunchWithAnEmptyLibraryInstallsTheSampleAndGuides()
    {
        var tour = NewTour();
        tour.StartIfFirstLaunch();
        _work.RunAll();

        Assert.True(_settings.SamplePetInstalled);
        Assert.Equal("pet-boncuk", tour.GuideId);
        _stage.Put("pet-boncuk", "Boncuk");
        tour.Pump();
        Assert.Equal(["pet-boncuk"], _stage.Began);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void TheFirstLaunchTourNeedsAnEmptyLibraryAndNeitherFlag(bool tourSeen, bool sampleInstalled, bool hasPet)
    {
        _settings.TourSeen = tourSeen;
        _settings.SamplePetInstalled = sampleInstalled;
        if (hasPet)
        {
            AddPet("pet-1", "Pamuk");
        }
        var tour = NewTour();
        tour.StartIfFirstLaunch();
        _work.RunAll();

        Assert.False(tour.IsRunning);
        Assert.Equal(0, _library.Installs);
        Assert.Empty(_stage.Began);
        Assert.False(_card.IsShowing);
    }

    [Fact]
    public void TheFirstLaunchWithAnUnreadableLibraryStartsNothing()
    {
        _library.ReadFails = new IOException("disk");
        var tour = NewTour();
        tour.StartIfFirstLaunch();
        _work.RunAll();

        Assert.False(tour.IsRunning);
        Assert.Equal(0, _library.Installs);
        Assert.Contains(_log, line => line.Contains("IOException 0x", StringComparison.Ordinal)
            && !line.Contains("disk", StringComparison.Ordinal));
    }

    [Fact]
    public void TheFirstLaunchWithBubblesOffShowsOnlyTheCard()
    {
        _settings.SpeechBubbles = false;
        var tour = NewTour();
        tour.StartIfFirstLaunch();
        _work.RunAll();
        _stage.Put("pet-boncuk", "Boncuk");
        tour.Pump();

        Assert.Empty(_stage.Began);
        Assert.Empty(_stage.Lines);
        Assert.True(_card.IsShowing);
        Assert.Null(tour.GuideId);
    }

    // The steps (TourController.swift:190-251)

    [Fact]
    public void TheStepsAdvanceOnHoverLiftAndDropWithTheCheers()
    {
        var tour = Guiding();
        Tick(tour, 3.1);
        Assert.Equal(Line(TourStep.PetMe), _stage.LastLine);

        _stage.Touch("pet-1", SpeechEvent.Petted);
        Tick(tour, 1.0 / 30);
        Assert.Contains(_stage.LastLine, Cheers(TourStep.PetMe));
        Tick(tour, 1.6);
        Assert.Equal(Line(TourStep.LiftMe), _stage.LastLine);

        _stage.Touch("pet-1", SpeechEvent.PickedUp);
        Tick(tour, 1.0 / 30);
        Assert.Contains(_stage.LastLine, Cheers(TourStep.LiftMe));
        Tick(tour, 1.6);
        Assert.Equal(Line(TourStep.DropMe), _stage.LastLine);

        _stage.Touch("pet-1", SpeechEvent.Landed);
        Tick(tour, 1.0 / 30);
        Assert.Contains(_stage.LastLine, Cheers(TourStep.DropMe));
        Tick(tour, 1.6);
        Assert.Equal(Line(TourStep.LookUp), _stage.LastLine);
        Assert.False(_card.IsShowing);

        Tick(tour, 2.1);
        Assert.Equal(Line(TourStep.MakeYourOwn), _stage.LastLine);
        Assert.True(_card.IsShowing);
        Assert.Equal(1, _card.Shows);
        Assert.True(tour.IsRunning);
        Assert.All(_stage.Lines, line => Assert.Equal("pet-1", line.Id));
    }

    [Fact]
    public void AStepNobodyDoesEndsByItsLimit()
    {
        var tour = Guiding();
        Tick(tour, 3.1 + TourScript.Limits[TourStep.PetMe]);

        Assert.Equal(Line(TourStep.LiftMe), _stage.LastLine);
    }

    [Fact]
    public void AnUndrawableNameGivesTheUnnamedHello()
    {
        _stage.Draws = _ => false;
        Guiding();

        Assert.Equal(TourLines.Line(TourStep.Hello, "Pamuk", Language, _ => false), _stage.LastLine);
        Assert.NotEqual(Line(TourStep.Hello), _stage.LastLine);
    }

    // Ending (TourController.swift:179-188, 259-270)

    [Fact]
    public void TheCardsDoneEndsTheTourAndMarksItSeen()
    {
        var tour = AtTheCard();

        _card.Done!();

        AssertEndedAndSeen(tour);
        Assert.Equal(["pet-1"], _stage.Ended);
        Assert.Equal(2, _stateChanges);
    }

    [Fact]
    public void TheCardsImportEndsTheTourAndOpensTheImportWindow()
    {
        var tour = AtTheCard();

        _card.Import!();

        AssertEndedAndSeen(tour);
        Assert.Equal(1, _imports);
    }

    [Fact]
    public void TheCardsCopyPromptCopiesTheGridPromptAndTheTourGoesOn()
    {
        var tour = AtTheCard();

        _card.CopyPrompt!();

        Assert.Equal([Prompts.Grid], _clipboard.Copied);
        Assert.True(tour.IsRunning);
        Assert.True(_card.IsShowing);
    }

    [Fact]
    public void ACardClosedFromOutsideEndsTheTour()
    {
        var tour = AtTheCard();
        Tick(tour, 0.1);

        _card.IsShowing = false;
        tour.Pump();

        AssertEndedAndSeen(tour);
    }

    [Fact]
    public void TheCardWaitsOutItsLimit()
    {
        var tour = AtTheCard();
        Tick(tour, TourScript.Limits[TourStep.MakeYourOwn] - 1);
        Assert.True(tour.IsRunning);

        Tick(tour, 1.1);
        AssertEndedAndSeen(tour);
    }

    [Fact]
    public void SkipWhileRunningEndsTheTourAndMarksItSeen()
    {
        var tour = Guiding();
        Tick(tour, 4);

        tour.Skip();

        AssertEndedAndSeen(tour);
        Assert.Equal(["pet-1"], _stage.Ended);
    }

    [Fact]
    public void SkipWhileTheLibraryIsReadEndsTheTourAndTheLateReadChangesNothing()
    {
        AddPet("pet-1", "Pamuk");
        var tour = NewTour();
        tour.Start(fromMenu: true);

        tour.Skip();
        _work.RunAll();
        tour.Pump();

        AssertEndedAndSeen(tour);
        Assert.Empty(_stage.Began);
        Assert.Equal(2, _stateChanges);
    }

    [Fact]
    public void SkipWhileTheSampleInstallsLetsTheInstallFinishWithoutATour()
    {
        var tour = NewTour();
        tour.Start(fromMenu: true);
        _work.RunOne();
        Assert.True(tour.IsRunning);
        Assert.Equal(1, _work.Pending);

        tour.Skip();
        _work.RunAll();
        _stage.Put("pet-boncuk", "Boncuk");
        tour.Pump();

        AssertEndedAndSeen(tour);
        Assert.Equal(1, _library.Installs);
        Assert.True(_settings.SamplePetInstalled);
        Assert.Empty(_stage.Began);
    }

    [Fact]
    public void SkipWhileWaitingForTheGuideEndsTheTour()
    {
        AddPet("pet-1", "Pamuk", running: false);
        var tour = NewTour();
        tour.Start(fromMenu: true);
        _work.RunAll();
        Assert.Equal("pet-1", tour.GuideId);

        tour.Skip();

        AssertEndedAndSeen(tour);
        Assert.Empty(_stage.Ended);
    }

    [Fact]
    public void SkipWhenIdleDoesNothing()
    {
        var tour = NewTour();
        tour.Skip();
        tour.Pump();

        Assert.False(_settings.TourSeen);
        Assert.Equal(0, _stateChanges);
        Assert.Equal(0, _card.Hides);
    }

    [Fact]
    public void AGuideThatStopsEndsTheTour()
    {
        var tour = Guiding();
        Tick(tour, 1);

        _stage.Drop("pet-1");
        tour.Pump();

        AssertEndedAndSeen(tour);
        Assert.Equal(["pet-1"], _stage.Ended);
    }

    [Fact]
    public void HideAllPetsDuringTheTourEndsIt()
    {
        var tour = Guiding();

        _settings.IsHidden = true;
        tour.Pump();

        AssertEndedAndSeen(tour);
    }

    [Fact]
    public void AGuideStoppedBecauseTheLibraryCannotBeReadEndsTheTourWithoutMarkingItSeen()
    {
        var tour = Guiding();

        _stage.Drop("pet-1");
        _stage.LibraryUnreadable = true;
        tour.Pump();

        AssertEndedAndSeen(tour, seen: false);
        Assert.Contains(_log, line => line.Contains("could not be read", StringComparison.Ordinal));
    }

    [Fact]
    public void AGuideStoppedBecauseTheLibraryCannotBeReadClosesTheCard()
    {
        var tour = AtTheCard();

        _stage.Drop("pet-1");
        _stage.LibraryUnreadable = true;
        tour.Pump();

        AssertEndedAndSeen(tour, seen: false);
    }

    [Fact]
    public void BubblesTurnedOffDuringTheTourEndIt()
    {
        var tour = Guiding();

        _settings.SpeechBubbles = false;
        tour.Pump();

        AssertEndedAndSeen(tour);
    }

    [Fact]
    public void WithBubblesOffShowTourOpensOnlyTheCard()
    {
        AddPet("pet-1", "Pamuk");
        _settings.SpeechBubbles = false;
        var tour = NewTour();

        tour.Start(fromMenu: true);

        Assert.Equal(0, _work.Pending);
        Assert.True(_card.IsShowing);
        Assert.Empty(_stage.Began);
        Assert.Null(tour.GuideId);
        _card.Done!();
        AssertEndedAndSeen(tour);
    }

    // The guide wait (TourController.swift:26-27, 196-202)

    [Fact]
    public void AGuideThatNeverAppearsIsGivenUpAfterFifteenSeconds()
    {
        AddPet("pet-1", "Pamuk", running: false);
        var tour = NewTour();
        tour.Start(fromMenu: true);
        _work.RunAll();

        Tick(tour, TourController.GuideWait - 0.1);
        Assert.True(tour.IsRunning);

        Tick(tour, 0.2);
        AssertEndedAndSeen(tour, seen: false);
        Assert.Contains(_log, line => line.Contains("did not appear", StringComparison.Ordinal));
        Assert.Equal(2, _stateChanges);
    }

    [Fact]
    public void TheGuideWaitDoesNotPassWhileThePetsTimeStandsStill()
    {
        AddPet("pet-1", "Pamuk", running: false);
        var tour = NewTour();
        tour.Start(fromMenu: true);
        _work.RunAll();

        // A full-screen cover: the stage's time stands still however often the tour is pumped.
        for (var index = 0; index < 1000; index++)
        {
            tour.Pump();
        }
        Assert.True(tour.IsRunning);
        _stage.Put("pet-1", "Pamuk");
        tour.Pump();
        Assert.Equal(["pet-1"], _stage.Began);
    }

    // Away and the full-screen cover

    [Fact]
    public void AwayHidesTheStepAndAReturnShowsItAgain()
    {
        var tour = Guiding();
        Tick(tour, 3.1);
        var shown = _stage.Lines.Count;

        _stage.IsUserAway = true;
        Tick(tour, 60);
        Assert.Equal(shown, _stage.Lines.Count);
        Assert.True(tour.IsRunning);

        _stage.IsUserAway = false;
        Tick(tour, 1.0 / 30);
        Assert.Equal(shown + 1, _stage.Lines.Count);
        Assert.Equal(Line(TourStep.PetMe), _stage.LastLine);
    }

    [Fact]
    public void AFullScreenCoverPausesTheTourAndItsEndShowsTheStepAgain()
    {
        var tour = Guiding();
        Tick(tour, 3.1);
        var shown = _stage.Lines.Count;

        _stage.IsCovered = true;
        // The guide's window is hidden too, but it still runs: the tour does not end.
        _stage.OnScreen.Remove("pet-1");
        Tick(tour, 60);
        Assert.Equal(shown, _stage.Lines.Count);
        Assert.True(tour.IsRunning);
        Assert.Equal("pet-1", tour.GuideId);

        _stage.IsCovered = false;
        _stage.OnScreen.Add("pet-1");
        Tick(tour, 1.0 / 30);
        Assert.Equal(Line(TourStep.PetMe), _stage.LastLine);
        Assert.Equal(shown + 1, _stage.Lines.Count);
    }

    [Fact]
    public void TheTourCanBeEndedWhileCoveredOrAway()
    {
        var tour = Guiding();
        _stage.IsCovered = true;
        _stage.IsUserAway = true;

        tour.Skip();

        AssertEndedAndSeen(tour);
    }

    // The menu (part 4 review: nothing opens synchronously from a menu action; the menu follows StateChanged)

    [Fact]
    public void MenuActionsRunAfterTheMenuReturns()
    {
        AddPet("pet-1", "Pamuk");
        var tour = NewTour();

        tour.ShowFromMenu();
        Assert.False(tour.IsRunning);
        Assert.Equal(0, _work.Pending);
        _ui.RunPending();
        _work.RunAll();
        Assert.True(tour.IsRunning);

        tour.SkipFromMenu();
        Assert.True(tour.IsRunning);
        _ui.RunPending();
        AssertEndedAndSeen(tour);
    }

    [Fact]
    public void StateChangedIsRaisedOnlyWhenRunningChanges()
    {
        var tour = Guiding();
        Tick(tour, 10);
        Assert.Equal(1, _stateChanges);

        tour.Skip();
        Assert.Equal(2, _stateChanges);
        tour.Skip();
        Assert.Equal(2, _stateChanges);
    }

    // --demo-tour (persists false, TourController.swift:11-13)

    [Fact]
    public void TheDemoTourWritesNoSetting()
    {
        var tour = NewTour(persists: false);
        tour.Start(fromMenu: true);
        _work.RunAll();
        _stage.Put("pet-boncuk", "Boncuk");
        tour.Pump();
        Assert.True(tour.IsRunning);

        tour.Skip();

        Assert.False(tour.IsRunning);
        Assert.False(_settings.TourSeen);
        Assert.False(_settings.SamplePetInstalled);
    }

    [Fact]
    public void TheDemoTourDoesNotTurnOffHideAllPets()
    {
        AddPet("pet-1", "Pamuk");
        _settings.IsHidden = true;
        var tour = NewTour(persists: false);
        tour.Start(fromMenu: true);
        _work.RunAll();

        Assert.False(tour.IsRunning);
        Assert.True(_settings.IsHidden);
        Assert.Empty(_stage.Began);
    }

    [Fact]
    public void TheDemoTourDoesNotShowAHiddenPet()
    {
        AddPet("pet-1", "Pamuk", hidden: true, running: false);
        var tour = NewTour(persists: false);
        tour.Start(fromMenu: true);
        _work.RunAll();

        Assert.False(tour.IsRunning);
        Assert.Empty(_library.Shown);
    }

    [Fact]
    public void NullArgumentsAreRefused()
    {
        Assert.Throws<ArgumentNullException>(() => new TourController(null!, _stage, _card, _settings, _work, _ui,
            _clipboard, () => { }, new SplitMix64(1)));
        Assert.Throws<ArgumentNullException>(() => new TourController(_library, _stage, null!, _settings, _work, _ui,
            _clipboard, () => { }, new SplitMix64(1)));
    }
}
