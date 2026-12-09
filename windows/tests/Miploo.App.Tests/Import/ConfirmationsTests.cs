using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using Miploo.App.Shell.Import;
using Miploo.App.Views.Import;
using Miploo.Core;

namespace Miploo.App.Tests.Import;

/// <summary>Part 5 Task 5 (Swift <c>ImportConfirmations</c>, <c>whenConfirmed</c>, <c>windowShouldClose</c>,
/// <c>terminationReply</c>): every way of leaving unsaved work asks exactly once, and never when nothing is unsaved;
/// Cancel keeps everything; Quit from the tray waits for the answer; Windows ending the session never waits; a
/// language change keeps the work; changes made elsewhere reach the strip.</summary>
public sealed class ConfirmationsTests : IDisposable
{
    private readonly ImportHarness _harness = new();
    private readonly List<FakeImportView> _views = [];

    public void Dispose() => _harness.Dispose();

    public enum Path
    {
        OtherPet,
        NewPet,
        ChooseFile,
        DropFile,
        CloseWindow,
        Quit,
    }

    private (ImportWindowController Controller, FakeImportView View, string OtherPet) Opened()
    {
        _harness.Library.AddPet("Pamuk");
        var other = _harness.Library.AddPet("Zeytin").Id;
        var controller = _harness.Controller(actions =>
        {
            var view = new FakeImportView(actions);
            _views.Add(view);
            return view;
        });
        controller.Open();
        _harness.Work.RunAll();
        return (controller, _views[^1], other);
    }

    private void LoadUnsaved(ImportWindowController controller)
    {
        controller.FileChosen(ImportFiles.Walk);
        _harness.Work.RunAll();
        Assert.True(controller.Model!.UnsavedChanges.NeedsConfirmation);
    }

    /// <summary>Takes <paramref name="path"/>; returns what shows it went ahead.</summary>
    private Func<bool> Take(Path path, ImportWindowController controller, FakeImportView view, string other)
    {
        var quits = 0;
        var picks = view.Picks;
        switch (path)
        {
            case Path.OtherPet:
                controller.Select(other);
                return () => controller.Pets?.SelectedId == other;
            case Path.NewPet:
                controller.Add();
                return () => _harness.Work.Pending > 0;
            case Path.ChooseFile:
                controller.ChooseFile();
                return () => view.Picks > picks;
            case Path.DropFile:
                controller.DropFile(ImportFiles.Grid);
                return () => _harness.Work.Pending > 0;
            case Path.CloseWindow:
                var closes = controller.CloseRequested();
                return () => closes || view.Calls.Contains("close");
            case Path.Quit:
                ImportWindowController.Quit(controller, () => quits++);
                return () => quits == 1;
            default:
                throw new ArgumentOutOfRangeException(nameof(path));
        }
    }

    [Theory]
    [InlineData(Path.OtherPet)]
    [InlineData(Path.NewPet)]
    [InlineData(Path.ChooseFile)]
    [InlineData(Path.DropFile)]
    [InlineData(Path.CloseWindow)]
    [InlineData(Path.Quit)]
    public void WithNothingUnsavedEveryPathGoesOnWithoutAsking(Path path)
    {
        var (controller, view, other) = Opened();

        var wentOn = Take(path, controller, view, other);

        Assert.Empty(view.Questions);
        Assert.True(wentOn());
    }

    [Theory]
    [InlineData(Path.OtherPet)]
    [InlineData(Path.NewPet)]
    [InlineData(Path.ChooseFile)]
    [InlineData(Path.DropFile)]
    [InlineData(Path.CloseWindow)]
    [InlineData(Path.Quit)]
    public void WithUnsavedWorkEveryPathAsksOnceAndCancelKeepsEverything(Path path)
    {
        var (controller, view, other) = Opened();
        LoadUnsaved(controller);
        var model = controller.Model;
        var source = model!.SourceImage;

        var wentOn = Take(path, controller, view, other);

        var (question, _) = Assert.Single(view.Questions);
        Assert.Equal(new ImportQuestion.Discard(UnsavedChanges.LossKind.Image, "Pamuk"), question);
        Assert.False(wentOn());
        view.Answer(false);
        Assert.False(wentOn());
        Assert.Same(model, controller.Model);
        Assert.Same(source, controller.Model!.SourceImage);
        Assert.True(controller.IsOpen);
        Assert.Empty(view.Questions);
    }

    [Theory]
    [InlineData(Path.OtherPet)]
    [InlineData(Path.NewPet)]
    [InlineData(Path.ChooseFile)]
    [InlineData(Path.DropFile)]
    [InlineData(Path.CloseWindow)]
    [InlineData(Path.Quit)]
    public void WithUnsavedWorkEveryPathGoesOnAfterDiscard(Path path)
    {
        var (controller, view, other) = Opened();
        LoadUnsaved(controller);

        var wentOn = Take(path, controller, view, other);
        view.Answer(true);

        Assert.True(wentOn());
        Assert.Empty(view.Questions);
    }

    [Fact]
    public void AnotherActionOverAStoredSheetWithChangedMarksAsks()
    {
        var (controller, view, _) = Opened();
        LoadUnsaved(controller);
        controller.Save();
        _harness.Work.RunAll();
        controller.Model!.Toggle(0);
        Assert.Equal(UnsavedChanges.LossKind.FrameMarks, controller.Model.UnsavedChanges.Loss);

        controller.SelectAction(PetAction.Run);
        Assert.Equal(new ImportQuestion.Discard(UnsavedChanges.LossKind.FrameMarks, "Pamuk"), Assert.Single(view.Questions).Question);
        view.Answer(false);
        Assert.Equal(PetAction.Walk, controller.Model.SelectedAction);
        Assert.Equal([0], controller.Model.Excluded);

        controller.SelectAction(PetAction.Run);
        view.Answer(true);
        Assert.Equal(PetAction.Run, controller.Model.SelectedAction);
    }

    [Fact]
    public void AChangedScaleAsksWithTheScaleDetail()
    {
        var (controller, view, other) = Opened();
        controller.SelectAction(PetAction.Sit);
        LoadUnsaved(controller);
        controller.Save();
        _harness.Work.RunAll();
        controller.Model!.Scale += 0.25;

        controller.Select(other);

        Assert.Equal(new ImportQuestion.Discard(UnsavedChanges.LossKind.Scale, "Pamuk"), Assert.Single(view.Questions).Question);
    }

    [Fact]
    public void QuittingWithNoWindowQuitsAtOnce()
    {
        var quits = 0;

        ImportWindowController.Quit(null, () => quits++);

        Assert.Equal(1, quits);
    }

    /// <summary>The tray's Quit hook is wired before any import window exists: it looks up the window when Quit is
    /// chosen, so a window opened later still asks before its unsaved work is dropped.</summary>
    [Fact]
    public void TheTraysQuitHookFindsAWindowOpenedAfterItWasWired()
    {
        ImportWindowController? current = null;
        var quits = 0;
        var hook = ImportWindowController.QuitHook(() => current, () => quits++);
        var (controller, view, _) = Opened();
        LoadUnsaved(controller);
        current = controller;

        hook();

        Assert.Equal(0, quits);
        Assert.Single(view.Questions);
        view.Answer(true);
        Assert.Equal(1, quits);
    }

    [Fact]
    public void TheTraysQuitHookQuitsAtOnceWithNoWindow()
    {
        var quits = 0;

        ImportWindowController.QuitHook(() => null, () => quits++)();

        Assert.Equal(1, quits);
    }

    /// <summary>The library-change hook is subscribed at launch: with no window yet it does nothing; once a window is
    /// open, a change made elsewhere reaches its strip.</summary>
    [Fact]
    public void TheLibraryHookReachesAWindowOpenedAfterItWasWired()
    {
        ImportWindowController? current = null;
        var hook = ImportWindowController.LibraryHook(() => current);
        hook();
        var (controller, _, _) = Opened();
        current = controller;
        var id = controller.Pets!.SelectedId!;

        _harness.Library.SetHidden(true, id);
        hook();
        _harness.Work.RunAll();

        Assert.True(controller.Pets!.Pets.Single(pet => pet.Id == id).Hidden);
    }

    [Fact]
    public void QuittingWithAnInvalidNameOpenKeepsTheAppRunning()
    {
        var (controller, view, _) = Opened();
        controller.BeginRename();
        controller.UpdateDraft("");
        var quits = 0;

        ImportWindowController.Quit(controller, () => quits++);

        Assert.Equal(0, quits);
        Assert.Empty(view.Questions);
        Assert.Contains("forward", view.Calls);
    }

    [Theory]
    [InlineData(WindowCloseReason.WindowClosing, false, true)]
    [InlineData(WindowCloseReason.Undefined, false, true)]
    [InlineData(WindowCloseReason.WindowClosing, true, false)]
    [InlineData(WindowCloseReason.ApplicationShutdown, false, false)]
    [InlineData(WindowCloseReason.OSShutdown, false, false)]
    [InlineData(WindowCloseReason.OwnerWindowClosing, false, false)]
    public void OnlyTheUsersOwnCloseAsks(WindowCloseReason reason, bool isProgrammatic, bool asks) =>
        Assert.Equal(asks, ImportWindow.AsksOnClose(reason, isProgrammatic));

    // MARK: - In the window

    private (ImportWindowController Controller, ImportWindow Window) OpenWindow(Func<string> language)
    {
        ImportWindow? window = null;
        var controller = _harness.Controller(actions => window = new ImportWindow(actions, new NoPicker(), language, _ => { },
            clock: new PreviewClock(new ScriptedPreviewTimer(), () => 0)));
        controller.Open();
        _harness.Work.RunAll();
        Dispatcher.UIThread.RunJobs();
        return (controller, window!);
    }

    private sealed class NoPicker : IImageFilePicker
    {
        public Task<string?> Pick(TopLevel owner, string language) => Task.FromResult<string?>(null);
    }

    [Fact]
    public void ALanguageChangeRedrawsTheWindowAndKeepsTheWork()
    {
        HeadlessApp.Run(() =>
        {
            var language = "en";
            var (controller, window) = OpenWindow(() => language);
            controller.FileChosen(ImportFiles.Walk);
            _harness.Work.RunAll();
            controller.Model!.Toggle(1);
            var model = controller.Model;

            language = "tr";
            controller.SettingsChanged();

            Assert.Same(model, controller.Model);
            Assert.Equal([1], model.Excluded);
            Assert.Equal(L10n.Format(L10n.Key.ImportFoundFrames, "tr", model.DetectedCount), window.Body!.Sheet.LoadedFound?.Text);
            Assert.Equal(L10n.Format(L10n.Key.ImportKeptCount, "tr", model.Frames.Count - 1, model.Frames.Count),
                window.Body.Frames.Strip!.Kept.Text);
            Assert.Equal(L10n.String(L10n.Key.ImportSave, "tr"), window.Body.Footer.SaveButton.Content);
            window.Close();
        });
    }

    [Fact]
    public void APetHiddenElsewhereShowsInTheStripAfterTheLibraryChanges()
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = OpenWindow(() => "en");
            var id = controller.Pets!.SelectedId!;

            _harness.Library.SetHidden(true, id);
            controller.LibraryChanged();
            _harness.Work.RunAll();
            Dispatcher.UIThread.RunJobs();

            var chip = Assert.Single(window.Strip.Chips);
            Assert.Equal($"Pet 1, {L10n.String(L10n.Key.PetHidden, "en")}", AutomationProperties.GetName(chip));
            window.Close();
        });
    }

    [Fact]
    public void APetRemovedElsewhereLeavesTheNoticeInTheFooter()
    {
        HeadlessApp.Run(() =>
        {
            var pamuk = _harness.Library.AddPet("Pamuk").Id;
            _harness.Library.AddPet("Zeytin");
            var (controller, window) = OpenWindow(() => "en");
            controller.FileChosen(ImportFiles.Walk);
            _harness.Work.RunAll();

            _harness.Library.Remove(pamuk);
            controller.LibraryChanged();
            _harness.Work.RunAll();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal((L10n.Format(L10n.Key.PetRemovedChangesDropped, "en", "Pamuk"), ImportStatusSymbol.Info),
                window.Body!.Footer.Lines[0]);
            Assert.Equal(["Zeytin"], window.Strip.Chips.Select(chip => AutomationProperties.GetName(chip)));
            window.Close();
        });
    }
}
