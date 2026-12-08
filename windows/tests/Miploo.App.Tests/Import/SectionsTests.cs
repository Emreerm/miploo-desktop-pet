using System.Text.Json.Nodes;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Miploo.App.Shell.Import;
using Miploo.App.Views.Import;
using Miploo.Core;

namespace Miploo.App.Tests.Import;

/// <summary>Part 5 Task 4 on the headless platform, each section built on the real models: step 2's frames (toggles,
/// kept count, the mismatch notice and its stepper), step 3's size (slider range, the suggestion rule, walk's note),
/// the grid's frames, caption and review tiles, and the footer's lines and Save.</summary>
public sealed class SectionsTests : IDisposable
{
    private readonly ImportHarness _harness = new();
    private readonly ScriptedPreviewTimer _timer = new();
    private double _now;

    public void Dispose() => _harness.Dispose();

    private PreviewClock Clock() => new(_timer, () => _now);

    /// <summary>The window's controller (with a fake window) once the library is read.</summary>
    private ImportWindowController Opened()
    {
        var controller = _harness.Controller(actions => new FakeImportView(actions));
        controller.Open();
        _harness.Work.RunAll();
        return controller;
    }

    private ImportModel Loaded(ImportWindowController controller, string path)
    {
        controller.FileChosen(path);
        _harness.Work.RunAll();
        return controller.Model!;
    }

    private static Window Host(Control content)
    {
        var window = new Window { Width = 672, Height = 600, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static string Name(Control control) => AutomationProperties.GetName(control) ?? "";

    private static IEnumerable<string> Texts(Control root) =>
        root.GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text ?? "");

    private static FrameTile[] Tiles(FrameStripView strip) => [.. strip.Tiles.Children.OfType<FrameTile>()];

    /// <summary>A magenta sheet of <paramref name="frames"/> blocks in one row.</summary>
    private string Sheet(string name, int frames) => _harness.Files.Write(name, ImportFiles.Rows(1, frames));

    // MARK: - Step 2: frames

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void ATileClickLeavesTheFrameOutAndTheCountFollows(string language)
    {
        HeadlessApp.Run(() =>
        {
            var model = Loaded(Opened(), ImportFiles.Walk);
            var section = new FramesSectionView(model);
            section.Update(language, ImportStyle.Light);
            var window = Host(section);
            var count = model.Frames.Count;
            Assert.Equal(L10n.Format(L10n.Key.ImportKeptCount, language, count, count), section.Strip!.Kept.Text);
            Assert.Equal(L10n.String(L10n.Key.ImportFramesHint, language), section.Strip.Hint.Text);

            Click(Tiles(section.Strip)[1]);
            section.Update(language, ImportStyle.Light);

            Assert.Equal([1], model.Excluded);
            var tiles = Tiles(section.Strip!);
            Assert.Equal(count, tiles.Length);
            Assert.True(tiles[1].IsExcluded);
            Assert.False(tiles[0].IsExcluded);
            Assert.Equal(L10n.Format(L10n.Key.ImportFrameLabel, language, 2), Name(tiles[1]));
            Assert.Equal(L10n.String(L10n.Key.ImportFrameExcluded, language), AutomationProperties.GetItemStatus(tiles[1]));
            Assert.Equal(L10n.String(L10n.Key.ImportFrameKept, language), AutomationProperties.GetItemStatus(tiles[0]));
            Assert.Single(tiles[1].GetLogicalDescendants().OfType<Line>());
            Assert.Empty(tiles[0].GetLogicalDescendants().OfType<Line>());
            Assert.Equal(L10n.Format(L10n.Key.ImportKeptCount, language, count - 1, count), section.Strip.Kept.Text);
            Assert.Equal(ImportStyle.FrameTile, tiles[0].GetLogicalDescendants().OfType<Panel>().First(panel => panel.Width > 0).Width);
            window.Close();
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void AnUnexpectedCountShowsTheNoticeAndTheStepperResplits(string language)
    {
        HeadlessApp.Run(() =>
        {
            var model = Loaded(Opened(), Sheet("five.png", 5));
            Assert.True(model.HasMismatch);
            var section = new FramesSectionView(model);
            section.Update(language, ImportStyle.Light);
            var window = Host(section);

            Assert.Equal(L10n.Format(L10n.Key.ImportMismatch, language, 5, PetAction.Walk.ExpectedFrameCount), section.Notice!.Title.Text);
            Assert.Equal(L10n.String(L10n.Key.ImportMismatchHint, language), section.Notice.Hint.Text);
            var stepper = section.Stepper!;
            Assert.Equal(ImportModel.FrameCountMinimum, stepper.Minimum);
            Assert.Equal(ImportModel.FrameCountMaximum, stepper.Maximum);
            Assert.Equal(5, stepper.Value);
            Assert.Equal(L10n.String(L10n.Key.ImportFrameCount, language), Name(stepper));

            stepper.Value = 6;
            Assert.Equal(6, model.StepperCount);
            Assert.True(model.IsProcessing);
            section.Update(language, ImportStyle.Light);
            Assert.False(stepper.IsEnabled);
            _harness.Work.RunAll();
            section.Update(language, ImportStyle.Light);

            Assert.Equal(6, model.Frames.Count);
            Assert.Same(stepper, section.Stepper);
            Assert.True(stepper.IsEnabled);
            Assert.Equal(6, Tiles(section.Strip!).Length);
            window.Close();
        });
    }

    [Fact]
    public void TheExpectedCountShowsNoNotice()
    {
        HeadlessApp.Run(() =>
        {
            var model = Loaded(Opened(), ImportFiles.Walk);
            var section = new FramesSectionView(model);

            section.Update("en", ImportStyle.Light);

            Assert.False(model.HasMismatch);
            Assert.Null(section.Notice);
            Assert.IsType<FrameStripView>(Assert.Single(section.Children));
        });
    }

    // MARK: - Step 3: size

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void WalkShowsTheMenuNoteInsteadOfTheSlider(string language)
    {
        HeadlessApp.Run(() =>
        {
            var model = Loaded(Opened(), ImportFiles.Walk);
            var section = new SizeSectionView(model, Clock());

            section.Update(language, ImportStyle.Light);

            Assert.Equal(L10n.String(L10n.Key.ImportSizeHintWalk, language), section.HintText?.Text);
            Assert.Equal(L10n.String(L10n.Key.ImportSizeWalkMenu, language), section.WalkNote?.Text);
            Assert.Null(section.Slider);
            Assert.Equal(ImportStyle.PreviewSize.Width, section.Stage.Width);
            Assert.Equal(ImportStyle.PreviewSize.Height, section.Stage.Height);
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void AnotherActionHasTheSliderAndItsHint(string language)
    {
        HeadlessApp.Run(() =>
        {
            var controller = Opened();
            controller.SelectAction(PetAction.Sit);
            var model = Loaded(controller, ImportFiles.Walk);
            var section = new SizeSectionView(model, Clock());

            section.Update(language, ImportStyle.Light);

            Assert.Equal(L10n.String(L10n.Key.ImportSizeHintNoWalk, language), section.HintText?.Text);
            Assert.Null(section.WalkNote);
            var slider = section.Slider!;
            Assert.Equal(0.3, slider.Minimum);
            Assert.Equal(2.0, slider.Maximum);
            Assert.Equal(model.Scale, slider.Value);
            Assert.Equal(SizeSectionView.ScaleText(model.Scale), section.ValueText.Text);
            Assert.Contains("0.3", Texts(section));
            Assert.Contains("2.0", Texts(section));
            Assert.Equal(L10n.String(L10n.Key.ImportScale, language), Name(slider));
        });
    }

    [Fact]
    public void TheSliderSetsTheScaleAndTheSuggestionBringsItBack()
    {
        HeadlessApp.Run(() =>
        {
            var controller = Opened();
            controller.SelectAction(PetAction.Sit);
            var model = Loaded(controller, ImportFiles.Walk);
            var section = new SizeSectionView(model, Clock());
            section.Update("tr", ImportStyle.Light);
            var suggested = model.SuggestedScale;
            Assert.Null(section.SuggestionButton);

            section.Slider!.Value = suggested + 0.25;
            section.Update("tr", ImportStyle.Light);

            Assert.Equal(suggested + 0.25, model.Scale, 9);
            Assert.Equal(SizeSectionView.ScaleText(model.Scale), section.ValueText.Text);
            var button = section.SuggestionButton!;
            Assert.Contains($"{L10n.String(L10n.Key.ImportResetScale, "tr")} {SizeSectionView.ScaleText(suggested)}", Texts(button));
            Click(button);
            section.Update("tr", ImportStyle.Light);
            Assert.Equal(suggested, model.Scale, 9);
            Assert.Equal(suggested, section.Slider!.Value, 9);
            Assert.Null(section.SuggestionButton);
        });
    }

    [Theory]
    [InlineData(1.0, 1.0, false)]
    [InlineData(1.0, 1.0049, false)]
    [InlineData(1.0, 1.0051, true)]
    [InlineData(0.8, 0.79, true)]
    public void TheSuggestionShowsFromHalfAHundredthAway(double scale, double suggested, bool shows) =>
        Assert.Equal(shows, SizeSectionView.ShowsSuggestion(scale, suggested));

    [Fact]
    public void TheScaleIsShownWithTwoDecimals()
    {
        Assert.Equal("0.30×", SizeSectionView.ScaleText(0.3));
        Assert.Equal("1.25×", SizeSectionView.ScaleText(1.249999));
    }

    [Fact]
    public void ThePreviewPlaysTheKeptFramesAtTheActionsFps()
    {
        HeadlessApp.Run(() =>
        {
            var model = Loaded(Opened(), ImportFiles.Walk);
            model.Toggle(0);
            var clock = Clock();
            var section = new SizeSectionView(model, clock);
            section.Update("en", ImportStyle.Light);
            var window = Host(section);
            var fps = PetAction.Walk.DefaultFps;

            Assert.True(clock.IsRunning);
            Assert.Equal(1, section.Stage.ShownFrameIndex);
            _now = 1.5 / fps;
            _timer.Fire();
            Assert.Equal(2, section.Stage.ShownFrameIndex);
            _now = (model.KeptIndices.Count + 0.5) / fps;
            Assert.Equal(1, section.Stage.ShownFrameIndex);
            Assert.False(section.Stage.ShowsGhost);

            window.Close();
            Assert.False(clock.IsRunning);
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void AnotherActionStandsBesideAGhostOfTheSavedWalk(string language)
    {
        HeadlessApp.Run(() =>
        {
            var controller = Opened();
            var walk = Loaded(controller, ImportFiles.Walk);
            walk.Save();
            _harness.Work.RunAll();
            var walkSection = new SizeSectionView(walk, Clock());
            Assert.NotNull(walk.WalkReference);
            Assert.False(walkSection.Stage.ShowsGhost);

            controller.SelectAction(PetAction.Sit);
            var sit = Loaded(controller, ImportFiles.Walk);
            var section = new SizeSectionView(sit, Clock());
            section.Update(language, ImportStyle.Light);

            Assert.True(section.Stage.ShowsGhost);
            Assert.Equal(L10n.String(L10n.Key.ImportSizeHintMatch, language), section.HintText?.Text);
        });
    }

    // MARK: - Grid

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void TheGridReviewShowsEveryRowWithItsKeptCountOrThatItWontBeSaved(string language)
    {
        HeadlessApp.Run(() =>
        {
            var sheet = ImportFiles.Rows(8);
            // The fourth row keeps one frame: too few, so Save skips it.
            for (var y = 5 + 3 * 35; y < 35 + 3 * 35; y++)
            {
                for (var x = 5 + 35; x < sheet.Width; x++)
                {
                    sheet.SetPixel(x, y, ImportFiles.Magenta);
                }
            }
            var controller = Opened();
            var model = Loaded(controller, _harness.Files.Write("gap.png", sheet));
            var grid = model.Grid!;
            var selected = new List<PetAction>();
            var review = new GridReviewSectionView(model, grid, Clock(), selected.Add, language, ImportStyle.Light);

            var tiles = review.Tiles.Children.OfType<ReviewTile>().ToList();
            Assert.Equal(4, review.Tiles.Columns);
            Assert.Equal(grid.Rows.Select(row => row.Action), tiles.Select(tile => tile.Action));
            foreach (var tile in tiles)
            {
                var expected = grid.SkipReason(tile.Action) is null
                    ? L10n.Format(L10n.Key.ImportGridKept, language, grid.KeptCount(tile.Action))
                    : L10n.String(L10n.Key.ImportGridWontSave, language);
                Assert.Equal(expected, tile.Status.Text);
            }
            var skipped = tiles[3];
            Assert.Equal(L10n.String(L10n.Key.ImportGridWontSave, language), skipped.Status.Text);
            Assert.Equal(L10n.String(GridImportState.MessageKey(grid.SkipReason(skipped.Action)!), language), ToolTip.GetTip(skipped));
            Assert.True(tiles[0].IsSelectedRow);
            Assert.Equal(ReviewTile.SpriteSide, tiles[0].GetLogicalDescendants().OfType<Panel>().First(panel => panel.Width > 0).Width);
            Assert.Equal(L10n.String(L10n.Key.ImportGridReviewHint, language), ((TextBlock)review.Children[1]).Text);

            Click(tiles[2]);
            Assert.Equal([tiles[2].Action], selected);
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void TheGridFramesStepShowsTheSelectedRowAndItsPosition(string language)
    {
        HeadlessApp.Run(() =>
        {
            var model = Loaded(Opened(), ImportFiles.Grid);
            var grid = model.Grid!;
            var action = grid.Rows[1].Action;
            model.SelectedAction = action;

            var section = new GridFramesSectionView(model, grid, language, ImportStyle.Light);
            var caption = GridFramesSectionView.Caption(action, grid, language, ImportStyle.Light)!;

            Assert.Equal(grid.Frames(action).Count, Tiles(section.Strip!).Length);
            Assert.Equal([L10n.String(ImportText.TitleKey(action), language),
                L10n.Format(L10n.Key.ImportGridRowPosition, language, 2, grid.Rows.Count)], Texts(caption));
            Assert.Equal(grid.Sheet(action)!.UsedEqualSplit, section.Notice is not null);
            Click(Tiles(section.Strip!)[0]);
            Assert.Equal([0], model.Grid!.Excluded(action));
        });
    }

    [Fact]
    public void AnActionWithNoRowHasNoCaption()
    {
        HeadlessApp.Run(() =>
        {
            var rows = TestFrames.SampleGrid.Take(7).ToList();
            var grid = new GridImportState(rows);
            var missing = TestFrames.SampleGrid[7].Action;

            Assert.Null(GridFramesSectionView.Caption(missing, grid, "en", ImportStyle.Light));
            Assert.NotNull(GridFramesSectionView.Caption(rows[6].Action, grid, "en", ImportStyle.Light));
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void ARowThatFailedSaysWhyAndShowsItsCrop(string language)
    {
        HeadlessApp.Run(() =>
        {
            var reason = GridSkipReason.UnreadableRow(SpriteSheetError.NoFrames);
            var crop = new RgbaImage(30, 10, fill: ImportFiles.Fur);

            var panel = new RowFailedPanel(L10n.String(GridImportState.MessageKey(reason), language), crop, language, ImportStyle.Light);

            Assert.Equal(L10n.Format(L10n.Key.ImportGridRowFailed, language, L10n.String(L10n.Key.ImportGridReasonNoFrames, language)),
                panel.Title.Text);
            Assert.Contains(L10n.String(L10n.Key.ImportGridRowSkippedHint, language), Texts(panel));
            Assert.Same(crop, panel.Crop?.Sprite);
        });
    }

    // MARK: - Footer

    private FooterView Footer(ImportWindowController controller, string language)
    {
        var footer = new FooterView(controller);
        footer.Update(controller.Pets!, controller.Model!, language, ImportStyle.Light);
        return footer;
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void NothingLoadedMeansNoLinesAndSaveOff(string language)
    {
        HeadlessApp.Run(() =>
        {
            var footer = Footer(Opened(), language);

            Assert.Empty(footer.Lines);
            Assert.False(footer.SaveButton.IsEnabled);
            Assert.True(footer.SaveButton.IsDefault);
            Assert.Equal(L10n.String(L10n.Key.ImportSave, language), footer.SaveButton.Content);
            Assert.Null(footer.TargetName);
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void TheModelsStatusLinesAppearWithTheirSymbols(string language)
    {
        HeadlessApp.Run(() =>
        {
            var controller = Opened();
            controller.SelectAction(PetAction.Sit);
            Loaded(controller, ImportFiles.Walk);

            var footer = Footer(controller, language);

            var expected = controller.Model!.StatusLines(null, language).Select(line => (line.Text, line.Symbol)).ToList();
            Assert.Equal((L10n.String(L10n.Key.ImportNeedsWalk, language), ImportStatusSymbol.Info), Assert.Single(expected));
            Assert.Equal(expected, footer.Lines);
            Assert.True(footer.SaveButton.IsEnabled);
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void SavingSaysSoAndClearsTheNotice(string language)
    {
        HeadlessApp.Run(() =>
        {
            var controller = Opened();
            Loaded(controller, ImportFiles.Walk);
            controller.Pets!.Notice = LocalizedText.Key(L10n.Key.PetRemovedElsewhere, new LocalizedText.Argument.Text("Pamuk"));
            var footer = Footer(controller, language);
            Assert.Equal((L10n.Format(L10n.Key.PetRemovedElsewhere, language, "Pamuk"), ImportStatusSymbol.Info), footer.Lines[0]);

            Click(footer.SaveButton);
            _harness.Work.RunAll();
            footer.Update(controller.Pets, controller.Model!, language, ImportStyle.Light);

            Assert.Null(controller.Pets.Notice);
            Assert.Equal([(L10n.String(L10n.Key.ImportSaved, language), ImportStatusSymbol.Success)], footer.Lines);
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void ASaveForAHiddenPetSaysWhereToShowIt(string language)
    {
        HeadlessApp.Run(() =>
        {
            var controller = Opened();
            Loaded(controller, ImportFiles.Walk);
            _harness.Settings.IsHidden = true;

            controller.Save();
            _harness.Work.RunAll();
            var footer = Footer(controller, language);

            Assert.Equal([(L10n.Format(L10n.Key.ImportSavedHidden, language, "Pet 1"), ImportStatusSymbol.Success)], footer.Lines);
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void SeveralPetsNameTheOneSaveWritesTo(string language)
    {
        HeadlessApp.Run(() =>
        {
            _harness.Library.AddPet("Pamuk");
            _harness.Library.AddPet("Zeytin");
            var footer = Footer(Opened(), language);

            Assert.Equal("Pamuk", footer.TargetName);
            Assert.Contains(L10n.String(L10n.Key.ImportSaveTarget, language), Texts(footer));
            Assert.Contains("Pamuk", Texts(footer));
            Assert.Equal($"{L10n.String(L10n.Key.ImportSaveTarget, language)} Pamuk", AutomationProperties.GetHelpText(footer.SaveButton));
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void AnUnreadableLibraryTurnsSaveOffAndSaysWhy(string language)
    {
        HeadlessApp.Run(() =>
        {
            var controller = Opened();
            Loaded(controller, ImportFiles.Walk);
            var index = System.IO.Path.Combine(_harness.Library.Root, "pets.json");
            var json = JsonNode.Parse(File.ReadAllText(index))!.AsObject();
            json["version"] = 99;
            File.WriteAllText(index, json.ToJsonString());
            controller.LibraryChanged();
            _harness.Work.RunAll();

            var footer = Footer(controller, language);

            Assert.True(controller.Model!.CanSave);
            Assert.False(footer.SaveButton.IsEnabled);
            Assert.Equal((ImportWindow.LibraryNotice(controller.Pets!, language)!, ImportStatusSymbol.Warning), footer.Lines[0]);
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void ASaveForAPetRemovedMeanwhileSaysItIsGone(string language)
    {
        HeadlessApp.Run(() =>
        {
            _harness.Library.AddPet("Pamuk");
            var zeytin = _harness.Library.AddPet("Zeytin").Id;
            var controller = Opened();
            controller.Select(zeytin);
            var model = Loaded(controller, ImportFiles.Walk);
            _harness.Library.Remove(zeytin);

            model.Save();
            _harness.Work.RunOne();
            Assert.Equal(ImportModel.SaveFailure.PetGone, model.LastSaveFailure);
            var footer = new FooterView(controller);
            footer.Update(controller.Pets!, model, language, ImportStyle.Light);

            Assert.Contains((L10n.String(L10n.Key.ImportPetGone, language), ImportStatusSymbol.Warning), footer.Lines);
            // The strip reads the library again and moves to the pet that is left.
            _harness.Work.RunAll();
            Assert.Equal("Pamuk", controller.Pets!.SelectedPet?.Name);
        });
    }
}
