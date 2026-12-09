using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Miploo.App.Shell.Import;
using Miploo.App.Views.Import;
using Miploo.Core;

namespace Miploo.App.Tests.Import;

/// <summary>Part 5 Task 3 on the headless platform, with the real controller and models: the window's texts in both
/// languages and its size; the pet strip, the action picker and step 1 show what the models say (empty, working,
/// failed, loaded); Choose File and a file dropped anywhere reach the import; the drop zone, or the whole window,
/// lights up while a file is over it; questions are asked in the window with Cancel as the default.</summary>
public sealed class ImportWindowTests : IDisposable
{
    private readonly ImportHarness _harness = new();
    private readonly List<string> _warnings = [];
    private string _language = "en";
    private readonly ScriptedPreviewTimer _timer = new();

    public void Dispose() => _harness.Dispose();

    private sealed class FakePicker : IImageFilePicker
    {
        public List<(TopLevel Owner, string Language)> Calls { get; } = [];

        public Func<Task<string?>> Answer { get; set; } = () => Task.FromResult<string?>(null);

        public Task<string?> Pick(TopLevel owner, string language)
        {
            Calls.Add((owner, language));
            return Answer();
        }
    }

    /// <summary>Real files in a temp folder: a dropped item is the platform's own storage item for a path.</summary>
    private sealed class TempFiles : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("miploo-import-window-").FullName;

        public string Path(string name)
        {
            var path = System.IO.Path.Combine(_root, name);
            if (!File.Exists(path))
            {
                File.WriteAllBytes(path, [1]);
            }
            return path;
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }

    private static IStorageItem Item(TopLevel top, string path) =>
        top.StorageProvider.TryGetFileFromPathAsync(path).GetAwaiter().GetResult()
            ?? throw new InvalidOperationException($"no storage item for {path}");

    private static IDataTransfer Files(params IStorageItem[] items)
    {
        var data = new DataTransfer();
        foreach (var item in items)
        {
            data.Add(DataTransferItem.CreateFile(item));
        }
        return data;
    }

    private static IDataTransfer Text(string text)
    {
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText(text));
        return data;
    }

    private static DragEventArgs Drag(RoutedEvent<DragEventArgs> routedEvent, IDataTransfer data, Interactive target) =>
        new(routedEvent, data, target, new Point(10, 10), KeyModifiers.None);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Opens the window through the controller and reads the library; with <paramref name="read"/> false the
    /// library read is left pending.</summary>
    private (ImportWindowController Controller, ImportWindow Window) Open(FakePicker? picker = null, bool read = true)
    {
        ImportWindow? window = null;
        var controller = _harness.Controller(actions =>
            window = new ImportWindow(actions, picker ?? new FakePicker(), () => _language, _warnings.Add,
                clock: new PreviewClock(_timer, () => 0)));
        controller.Open();
        if (read)
        {
            _harness.Work.RunAll();
        }
        Dispatcher.UIThread.RunJobs();
        return (controller, window!);
    }

    private void Run()
    {
        _harness.Work.RunAll();
        Dispatcher.UIThread.RunJobs();
    }

    private static string Name(Control control) => AutomationProperties.GetName(control) ?? "";

    private static IEnumerable<string> Texts(Control root) =>
        root.GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text ?? "");

    // MARK: - Texts and size

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void TheTextsAreTheCoresInTheLanguage(string language)
    {
        HeadlessApp.Run(() =>
        {
            _language = language;
            var (_, window) = Open();
            var zone = window.DropZone!;

            Assert.Equal(L10n.String(L10n.Key.ImportWindowTitle, language), window.Title);
            Assert.Equal(L10n.String(L10n.Key.ImportDropTitle, language), zone.Title.Text);
            Assert.Equal(L10n.String(L10n.Key.ImportDropSubtitle, language), zone.Subtitle.Text);
            Assert.Equal(L10n.String(L10n.Key.ImportChooseFile, language), zone.ChooseButton.Content);
            Assert.Equal(L10n.String(L10n.Key.ImportDropTitle, language), window.HighlightText);
            Assert.Equal(L10n.String(L10n.Key.ImportDropAccessibility, language), Name(zone));
            Assert.Equal(PetAction.GridOrder.Select(action => L10n.String(ImportText.TitleKey(action), language)),
                window.Body!.Picker.Chips.Select(Name));
            Assert.Equal([L10n.String(L10n.Key.ImportStepSheet, language), L10n.String(L10n.Key.ImportStepFrames, language),
                L10n.String(L10n.Key.ImportStepSize, language)], window.Body.Steps.Select(step => step.Title));
            Assert.Equal(L10n.String(L10n.Key.PetNew, language), Name(window.Strip.AddButton!));
            Assert.Equal([L10n.String(L10n.Key.PetRename, language), L10n.String(L10n.Key.PetDelete, language)],
                window.Strip.TrailingButtons.Select(Name));
            window.Close();
        });
    }

    [Fact]
    public void ALanguageChangeRedrawsEveryText()
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = Open();
            window.Show();

            _language = "tr";
            controller.SettingsChanged();

            Assert.Equal(L10n.String(L10n.Key.ImportWindowTitle, "tr"), window.Title);
            Assert.Equal(L10n.String(L10n.Key.ImportDropTitle, "tr"), window.DropZone!.Title.Text);
            Assert.Equal(L10n.String(L10n.Key.ImportChooseFile, "tr"), window.DropZone.ChooseButton.Content);
            Assert.Equal(L10n.String(L10n.Key.ImportDropTitle, "tr"), window.HighlightText);
            Assert.Equal(L10n.String(L10n.Key.ActionWalk, "tr"), Name(window.Body!.Picker.Chips.First()));
            Assert.Equal(L10n.String(L10n.Key.PetNew, "tr"), Name(window.Strip.AddButton!));
            window.Close();
        });
    }

    [Fact]
    public void ItIsANormalWindowOfTheFittedSize()
    {
        HeadlessApp.Run(() =>
        {
            var (_, window) = Open();

            Assert.True(window.ShowInTaskbar);
            Assert.True(window.ShowActivated);
            Assert.False(window.CanResize);
            Assert.False(window.Topmost);
            Assert.Equal(ImportWindowFit.IdealWidth, window.Width);
            Assert.InRange(window.Height, ImportWindowFit.MinimumHeight, ImportWindowFit.IdealHeight);
            Assert.True(window.IsVisible);
            Assert.Equal(ImportStyle.PetStripHeight, window.Strip.Height);
            window.Close();
        });
    }

    /// <summary>The open dialog's filter is named from the core's text in the window's language; the patterns are the
    /// image types the import reads.</summary>
    [Fact]
    public void TheFileFilterIsNamedInTheWindowsLanguage()
    {
        foreach (var (language, name) in new[] { ("en-US", "Images"), ("tr-TR", "Görseller") })
        {
            var options = StorageImageFilePicker.Options(language);

            Assert.Equal(L10n.String(L10n.Key.ImportPanelMessage, language), options.Title);
            Assert.False(options.AllowMultiple);
            var filter = Assert.Single(options.FileTypeFilter!);
            Assert.Equal(name, filter.Name);
            Assert.Equal(["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"], filter.Patterns);
        }
    }

    /// <summary>A work area narrower than 720 DIPs (1366 px at 200 %): the window takes the 683 it has, the strip and
    /// steps keep the Mac's 720 and scroll sideways.</summary>
    [Fact]
    public void ANarrowWindowScrollsTheContentSideways()
    {
        HeadlessApp.Run(() =>
        {
            var (_, window) = Open();

            Assert.Equal(ImportWindowFit.LayoutWidth, window.Sideways.Extent.Width);
            Assert.Equal(ScrollBarVisibility.Disabled, window.Sideways.VerticalScrollBarVisibility);

            window.Width = 683;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(683, window.Sideways.Viewport.Width);
            Assert.Equal(ImportWindowFit.LayoutWidth, window.Sideways.Extent.Width);
            Assert.Equal(ImportWindowFit.LayoutWidth, window.Strip.Bounds.Width);
            Assert.Equal(ScrollBarVisibility.Auto, window.Sideways.HorizontalScrollBarVisibility);
            window.Close();
        });
    }

    [Fact]
    public void ClosingTheWindowDropsItsModels()
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = Open();

            window.Close();

            Assert.False(controller.IsOpen);
            Assert.Null(controller.Model);
        });
    }

    // MARK: - Step 1's states

    [Fact]
    public void BeforeTheLibraryIsReadNoPetIsSelected()
    {
        HeadlessApp.Run(() =>
        {
            var (_, window) = Open(read: false);

            Assert.Null(window.Body);
            Assert.Equal(L10n.String(L10n.Key.PetsEmpty, "en"), window.UnavailableText?.Text);
            window.Close();
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void WhileASheetIsReadTheDropZoneSaysSo(string language)
    {
        HeadlessApp.Run(() =>
        {
            _language = language;
            var (controller, window) = Open();

            controller.FileChosen(ImportFiles.Walk);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(DropZoneView.State.Processing, window.DropZone!.Shown);
            Assert.True(window.DropZone.Spinner.IsVisible);
            Assert.False(window.DropZone.ChooseButton.IsVisible);
            Assert.Equal(L10n.String(L10n.Key.ImportProcessing, language), window.DropZone.Subtitle.Text);
            Assert.True(window.ShowsDropZone);
            window.Close();
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void ASheetThatCannotBeUsedSaysWhyInTheDropZone(string language)
    {
        HeadlessApp.Run(() =>
        {
            _language = language;
            var (controller, window) = Open();
            var photo = _harness.Files.Write("photo.png", ImportFiles.Photo());

            controller.FileChosen(photo);
            Run();

            var error = controller.Model!.ErrorMessage;
            Assert.NotNull(error);
            Assert.Equal(DropZoneView.State.Failed, window.DropZone!.Shown);
            Assert.Equal(L10n.String(L10n.Key.ImportFailedTitle, language), window.DropZone.Title.Text);
            Assert.Equal(error.String(language), window.DropZone.Subtitle.Text);
            Assert.True(window.DropZone.ChooseButton.IsVisible);
            Assert.False(window.DropZone.Spinner.IsVisible);
            window.Close();
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void ALoadedSheetCollapsesToARow(string language)
    {
        HeadlessApp.Run(() =>
        {
            _language = language;
            var (controller, window) = Open();

            controller.FileChosen(ImportFiles.Walk);
            Run();

            var sheet = window.Body!.Sheet;
            Assert.False(window.ShowsDropZone);
            Assert.NotNull(sheet.LoadedRow);
            Assert.Equal("sample-walk.png", sheet.LoadedName?.Text);
            Assert.Equal(L10n.Format(L10n.Key.ImportFoundFrames, language, controller.Model!.DetectedCount), sheet.LoadedFound?.Text);
            Assert.Equal(L10n.String(L10n.Key.ImportChooseAnother, language), sheet.ChooseAnother?.Content);
            Assert.Contains(sheet.LoadedRow.GetLogicalDescendants().OfType<PixelImage>(),
                image => ReferenceEquals(image.Sprite, controller.Model.SourceImage));
            Assert.All(window.Body.Steps, step => Assert.True(step.IsActive));
            window.Close();
        });
    }

    [Fact]
    public void AGridSheetSaysHowManyRowsAndReviewsThem()
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = Open();

            controller.FileChosen(ImportFiles.Grid);
            Run();

            var grid = controller.Model!.Grid!;
            Assert.Equal(L10n.Format(L10n.Key.ImportGridFoundRows, "en", grid.Rows.Count), window.Body!.Sheet.LoadedFound?.Text);
            Assert.Null(window.Body.Banner);
            Assert.Equal(L10n.String(L10n.Key.ImportStepReview, "en"), window.Body.Steps.Last().Title);
            window.Close();
        });
    }

    [Fact]
    public void ASingleRowSheetOffersTheOneImagePath()
    {
        HeadlessApp.Run(() =>
        {
            var picker = new FakePicker();
            var (controller, window) = Open(picker);
            Assert.Null(window.Body!.Banner);

            controller.FileChosen(ImportFiles.Walk);
            Run();
            var banner = window.Body.Banner;
            Assert.NotNull(banner);
            Assert.Contains(L10n.String(L10n.Key.ImportOneImageTitle, "en"), Texts(banner));
            Assert.Equal(L10n.String(L10n.Key.ImportOneImageButton, "en"), banner.Button.Content);

            // Unsaved work: the button asks first, like Choose File.
            Click(banner.Button);
            Assert.NotNull(window.Question);
            Click(window.Question.ProceedButton);
            Assert.Single(picker.Calls);
            window.Close();
        });
    }

    // MARK: - The action picker

    [Fact]
    public void TheSelectedActionIsTheAccentChipAndPickingAnotherAsksTheController()
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = Open();
            var chips = window.Body!.Picker.Chips.ToList();

            Assert.Equal(PetAction.GridOrder, chips.Select(chip => (PetAction)chip.Tag!));
            Click(chips[2]);

            Assert.Equal(PetAction.GridOrder[2], controller.Model!.SelectedAction);
            var selected = window.Body.Picker.Chips.Single(chip => (PetAction)chip.Tag! == PetAction.GridOrder[2]);
            Assert.Equal(ImportStyle.For(window.ActualThemeVariant).Accent,
                ((ISolidColorBrush)((Border)selected.Content!).Background!).Color);
            window.Close();
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void ASavedActionIsMarkedImported(string language)
    {
        HeadlessApp.Run(() =>
        {
            _language = language;
            var (controller, window) = Open();
            controller.FileChosen(ImportFiles.Walk);
            Run();

            controller.Save();
            Run();

            Assert.Contains(PetAction.Walk, controller.Model!.ImportedActions);
            var walk = window.Body!.Picker.Chips.Single(chip => (PetAction)chip.Tag! == PetAction.Walk);
            Assert.Equal($"{L10n.String(L10n.Key.ActionWalk, language)}, {L10n.String(L10n.Key.ImportActionImported, language)}",
                Name(walk));
            Assert.Equal(ActionPickerView.Marker.Imported, ActionPickerView.MarkerFor(controller.Model, PetAction.Walk));
            Assert.Equal(ActionPickerView.Marker.None, ActionPickerView.MarkerFor(controller.Model, PetAction.Run));
            window.Close();
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void AGridRowSaveWillSkipIsMarkedOrange(string language)
    {
        HeadlessApp.Run(() =>
        {
            _language = language;
            var (controller, window) = Open();
            // Eight rows, the fourth with a single frame: too few to animate, so Save skips it.
            var sheet = ImportFiles.Rows(8);
            for (var y = 5 + 3 * 35; y < 35 + 3 * 35; y++)
            {
                for (var x = 5 + 35; x < sheet.Width; x++)
                {
                    sheet.SetPixel(x, y, ImportFiles.Magenta);
                }
            }
            controller.FileChosen(_harness.Files.Write("gap.png", sheet));
            Run();

            var grid = controller.Model!.Grid!;
            var skipped = PetAction.GridOrder[3];
            Assert.NotNull(grid.SkipReason(skipped));
            Assert.Equal(ActionPickerView.Marker.Skipped, ActionPickerView.MarkerFor(controller.Model, skipped));
            Assert.Equal(ActionPickerView.Marker.None, ActionPickerView.MarkerFor(controller.Model, PetAction.GridOrder[0]));
            var chip = window.Body!.Picker.Chips.Single(button => (PetAction)button.Tag! == skipped);
            Assert.Equal($"{L10n.String(ImportText.TitleKey(skipped), language)}, {L10n.String(L10n.Key.ImportGridWontSave, language)}",
                Name(chip));
            Assert.Equal(ImportStyle.WithOpacity(ImportStyle.For(window.ActualThemeVariant).Orange, 0.6),
                ((ISolidColorBrush)((Border)chip.Content!).BorderBrush!).Color);
            window.Close();
        });
    }

    // MARK: - The pet strip

    [Fact]
    public void TheStripShowsEveryPetWithTheSelectedOneOutlined()
    {
        HeadlessApp.Run(() =>
        {
            _harness.Library.AddPet("Pamuk");
            var zeytin = _harness.Library.AddPet("Zeytin").Id;
            var (controller, window) = Open();

            Assert.Equal(["Pamuk", "Zeytin"], window.Strip.Chips.Select(Name));
            Click(window.Strip.Chips.Last());
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(zeytin, controller.Pets!.SelectedId);
            var accent = ImportStyle.For(window.ActualThemeVariant).Accent;
            var outlines = window.Strip.Chips.Select(chip => ((ISolidColorBrush)((Border)chip.Content!).BorderBrush!).Color).ToList();
            Assert.Equal([Colors.Transparent, accent], outlines);
            window.Close();
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void AHiddenPetSaysSo(string language)
    {
        HeadlessApp.Run(() =>
        {
            _language = language;
            var id = _harness.Library.AddPet("Pamuk").Id;
            _harness.Library.SetHidden(true, id);
            var (_, window) = Open();

            var chip = Assert.Single(window.Strip.Chips);
            Assert.Equal($"Pamuk, {L10n.String(L10n.Key.PetHidden, language)}", Name(chip));
            Assert.Equal(L10n.String(L10n.Key.PetHiddenHelp, language), ToolTip.GetTip(chip));
            window.Close();
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void NewPetIsOffMoreThanTheLimit(string language)
    {
        HeadlessApp.Run(() =>
        {
            _language = language;
            for (var index = 0; index < PetLibrary.MaximumPets; index++)
            {
                _harness.Library.AddPet(null);
            }
            var (_, window) = Open();

            var add = window.Strip.AddButton!;
            Assert.False(add.IsEnabled);
            Assert.Equal(L10n.Format(L10n.Key.PetNewLimit, language, PetLibrary.MaximumPets), ToolTip.GetTip(add));
            window.Close();
        });
    }

    [Fact]
    public void NewPetAddsAndOpensItsName()
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = Open();

            Click(window.Strip.AddButton!);
            Run();

            // The new pet's chip is its name field; Pet 1 stays a chip.
            Assert.Equal(["Pet 1"], window.Strip.Chips.Select(Name));
            Assert.Equal("Pet 2", controller.Pets!.SelectedPet?.Name);
            Assert.Equal("Pet 2", window.Strip.NameField?.Text);
            window.Close();
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void AnUnreadableLibraryTurnsTheStripOffAndSaysWhy(string language)
    {
        HeadlessApp.Run(() =>
        {
            _language = language;
            _harness.Library.AddPet("Pamuk");
            var index = Path.Combine(_harness.Library.Root, "pets.json");
            var json = JsonNode.Parse(File.ReadAllText(index))!.AsObject();
            json["version"] = 99;
            File.WriteAllText(index, json.ToJsonString());

            var (_, window) = Open();

            Assert.False(window.Strip.IsEnabled);
            Assert.Equal(0.55, window.Strip.Opacity);
            Assert.Null(window.Body);
            Assert.Equal($"{L10n.String(L10n.Key.PetLibraryNewer, language)}. {L10n.String(L10n.Key.PetLibraryPaused, language)}",
                window.UnavailableText?.Text);
            window.Close();
        });
    }

    [Fact]
    public void RenamingTypesIntoTheChipAndReturnSavesTheName()
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = Open();

            Click(window.Strip.TrailingButtons.First());
            Dispatcher.UIThread.RunJobs();
            var field = window.Strip.NameField!;
            Assert.Equal("Pet 1", field.Text);
            Assert.True(field.IsFocused);
            field.Text = "Mia";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Mia", controller.Pets!.Rename?.Draft);
            // Typing keeps the same field, focused: no focus loss ends the name early.
            Assert.Same(field, window.Strip.NameField);
            Assert.True(field.IsFocused);
            Assert.Equal(0, _harness.Work.Pending);

            field.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Run();

            Assert.Null(window.Strip.NameField);
            Assert.Equal("Mia", Assert.Single(_harness.Library.Pets()).Name);
            Assert.Equal(["Mia"], window.Strip.Chips.Select(Name));
            window.Close();
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void AnInvalidNameStaysOpenWithItsReason(string language)
    {
        HeadlessApp.Run(() =>
        {
            _language = language;
            var (controller, window) = Open();
            Click(window.Strip.TrailingButtons.First());
            Dispatcher.UIThread.RunJobs();

            window.Strip.NameField!.Text = "  ";
            window.Strip.NameField!.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Dispatcher.UIThread.RunJobs();

            Assert.NotNull(window.Strip.NameField);
            Assert.Equal(controller.Pets!.RenameProblem!.Message(language), window.Strip.ProblemText?.Text);
            Assert.Equal(L10n.String(L10n.Key.PetRenameCancel, language), Name(window.Strip.TrailingButtons.Single()));

            window.Strip.NameField.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Dispatcher.UIThread.RunJobs();
            Assert.Null(window.Strip.NameField);
            Assert.Equal("Pet 1", Assert.Single(_harness.Library.Pets()).Name);
            window.Close();
        });
    }

    // MARK: - Choosing and dropping files

    [Fact]
    public void ChooseFileLoadsThePickedFile()
    {
        HeadlessApp.Run(() =>
        {
            _language = "tr";
            var picker = new FakePicker { Answer = () => Task.FromResult<string?>(ImportFiles.Walk) };
            var (controller, window) = Open(picker);

            Click(window.DropZone!.ChooseButton);
            Run();

            var call = Assert.Single(picker.Calls);
            Assert.Same(window, call.Owner);
            Assert.Equal("tr", call.Language);
            Assert.Equal(1, _harness.Images.Reads);
            Assert.NotNull(controller.Model!.SourceImage);
            window.Close();
        });
    }

    [Fact]
    public void ACancelledPickerLoadsNothing()
    {
        HeadlessApp.Run(() =>
        {
            var picker = new FakePicker();
            var (_, window) = Open(picker);

            Click(window.DropZone!.ChooseButton);
            Run();

            Assert.Single(picker.Calls);
            Assert.Equal(0, _harness.Images.Reads);
            window.Close();
        });
    }

    [Fact]
    public void APickerThatFailsIsLoggedAndTheWindowStaysUsable()
    {
        HeadlessApp.Run(() =>
        {
            // The error's message can carry a path; the log names only the kind of failure.
            var picker = new FakePicker
            {
                Answer = () => throw new InvalidOperationException(@"no dialog for C:\Users\Ayşe\Desktop\sheet.png"),
            };
            var (controller, window) = Open(picker);

            Click(window.DropZone!.ChooseButton);
            picker.Answer = () => Task.FromResult<string?>(ImportFiles.Walk);
            Click(window.DropZone.ChooseButton);
            Run();

            var warning = Assert.Single(_warnings);
            Assert.Equal($"import: the file dialog did not open ({LogText.Failure(new InvalidOperationException())})", warning);
            Assert.DoesNotContain("Ayşe", warning, StringComparison.Ordinal);
            Assert.DoesNotContain("sheet.png", warning, StringComparison.Ordinal);
            Assert.NotNull(controller.Model!.SourceImage);
            window.Close();
        });
    }

    [Fact]
    public void OnlyOnePickerAtATime()
    {
        HeadlessApp.Run(() =>
        {
            var answer = new TaskCompletionSource<string?>();
            var picker = new FakePicker { Answer = () => answer.Task };
            var (_, window) = Open(picker);

            Click(window.DropZone!.ChooseButton);
            Click(window.DropZone.ChooseButton);
            Assert.Single(picker.Calls);
            answer.SetResult(null);
            Dispatcher.UIThread.RunJobs();

            Click(window.DropZone.ChooseButton);
            Assert.Equal(2, picker.Calls.Count);
            window.Close();
        });
    }

    [Fact]
    public void AFileDroppedAnywhereIsLoaded()
    {
        HeadlessApp.Run(() =>
        {
            using var files = new TempFiles();
            var (_, window) = Open();
            var data = Files(Item(window, ImportFiles.Walk), Item(window, files.Path("dog.png")));

            // On the drop zone's text, deep inside the window: the event bubbles up to the window.
            var over = Drag(DragDrop.DragOverEvent, data, window.DropZone!.Title);
            window.DropZone.Title.RaiseEvent(over);
            Assert.Equal(DragDropEffects.Copy, over.DragEffects);
            Assert.True(window.IsDropTargeted);
            var drop = Drag(DragDrop.DropEvent, data, window.DropZone.Title);
            window.DropZone.Title.RaiseEvent(drop);
            Run();

            Assert.Equal(DragDropEffects.Copy, drop.DragEffects);
            Assert.False(window.IsDropTargeted);
            Assert.Equal(1, _harness.Images.Reads);
            Assert.Equal("sample-walk.png", window.Body!.Sheet.LoadedName?.Text);
            window.Close();
        });
    }

    [Fact]
    public void AFileDroppedOnTheStripIsLoadedToo()
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = Open();
            var data = Files(Item(window, ImportFiles.Walk));

            window.Strip.RaiseEvent(Drag(DragDrop.DropEvent, data, window.Strip));
            Run();

            Assert.NotNull(controller.Model!.SourceImage);
            window.Close();
        });
    }

    [Fact]
    public void WithNoPetSelectedADropIsRefused()
    {
        HeadlessApp.Run(() =>
        {
            var (_, window) = Open(read: false);
            var data = Files(Item(window, ImportFiles.Walk));

            var over = Drag(DragDrop.DragOverEvent, data, window);
            window.RaiseEvent(over);
            var drop = Drag(DragDrop.DropEvent, data, window);
            window.RaiseEvent(drop);

            Assert.Equal(DragDropEffects.None, over.DragEffects);
            Assert.Equal(DragDropEffects.None, drop.DragEffects);
            Assert.False(window.ShowsWindowHighlight);
            window.Close();
        });
    }

    [Fact]
    public void ADragWithoutAFileIsRefused()
    {
        HeadlessApp.Run(() =>
        {
            var (_, window) = Open();

            var over = Drag(DragDrop.DragOverEvent, Text("hello"), window);
            window.RaiseEvent(over);
            Assert.Equal(DragDropEffects.None, over.DragEffects);
            Assert.False(window.IsDropTargeted);
            var drop = Drag(DragDrop.DropEvent, Text("hello"), window);
            window.RaiseEvent(drop);

            Assert.Equal(DragDropEffects.None, drop.DragEffects);
            Assert.Equal(0, _harness.Work.Pending);
            window.Close();
        });
    }

    [Fact]
    public void TheDropZoneLightsUpWhileAFileIsOverTheWindow()
    {
        HeadlessApp.Run(() =>
        {
            using var files = new TempFiles();
            var (_, window) = Open();
            window.RequestedThemeVariant = ThemeVariant.Light;
            var zone = window.DropZone!;
            var data = Files(Item(window, files.Path("cat.png")));
            var idle = ((ISolidColorBrush)zone.Outline.Stroke!).Color;

            window.RaiseEvent(Drag(DragDrop.DragEnterEvent, data, window));

            Assert.True(zone.IsTargeted);
            Assert.False(window.ShowsWindowHighlight);
            Assert.Equal(ImportStyle.Light.Accent, ((ISolidColorBrush)zone.Outline.Stroke!).Color);
            Assert.Equal(ImportStyle.DropTargetLineWidth, zone.Outline.StrokeThickness);
            Assert.Equal(ImportStyle.WithOpacity(ImportStyle.Light.Accent, ImportStyle.DropTargetWash),
                ((ISolidColorBrush)zone.Outline.Fill!).Color);

            window.RaiseEvent(Drag(DragDrop.DragLeaveEvent, data, window));

            Assert.False(zone.IsTargeted);
            Assert.Equal(idle, ((ISolidColorBrush)zone.Outline.Stroke!).Color);
            Assert.Equal(ImportStyle.DropZoneLineWidth, zone.Outline.StrokeThickness);
            window.Close();
        });
    }

    [Fact]
    public void WithALoadedSheetTheWholeWindowLightsUp()
    {
        HeadlessApp.Run(() =>
        {
            using var files = new TempFiles();
            var (controller, window) = Open();
            controller.FileChosen(ImportFiles.Walk);
            Run();
            var data = Files(Item(window, files.Path("cat.png")));

            window.RaiseEvent(Drag(DragDrop.DragOverEvent, data, window));
            Assert.True(window.ShowsWindowHighlight);
            Assert.False(window.DropZone!.IsTargeted);

            window.RaiseEvent(Drag(DragDrop.DragLeaveEvent, data, window));
            Assert.False(window.ShowsWindowHighlight);
            window.Close();
        });
    }

    [Fact]
    public void ASheetLoadedDuringADragMovesTheHighlightToTheWindow()
    {
        HeadlessApp.Run(() =>
        {
            using var files = new TempFiles();
            var (controller, window) = Open();
            var data = Files(Item(window, files.Path("cat.png")));
            window.RaiseEvent(Drag(DragDrop.DragOverEvent, data, window));
            Assert.True(window.DropZone!.IsTargeted);

            controller.FileChosen(ImportFiles.Walk);
            Run();

            Assert.True(window.ShowsWindowHighlight);
            Assert.False(window.DropZone!.IsTargeted);
            window.Close();
        });
    }

    [Fact]
    public void ReprocessingALoadedSheetShowsTheWorkingDropZone()
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = Open();
            controller.FileChosen(ImportFiles.Walk);
            Run();

            controller.Model!.Reprocess();
            Dispatcher.UIThread.RunJobs();

            Assert.True(controller.Model.IsProcessing);
            Assert.True(window.ShowsDropZone);
            Assert.Equal(DropZoneView.State.Processing, window.DropZone!.Shown);
            Assert.Null(window.Body!.Sheet.LoadedRow);
            window.Close();
        });
    }

    [Fact]
    public void ClosingFromTheAppDoesNotAsk()
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = Open();
            controller.FileChosen(ImportFiles.Walk);
            Run();

            // The controller's own Close and the app shutting down close the window programmatically.
            window.Close();

            Assert.False(window.IsVisible);
            Assert.Null(window.Question);
            Assert.False(controller.IsOpen);
        });
    }

    [Fact]
    public void TheDarkThemeUsesTheDarkAccent()
    {
        HeadlessApp.Run(() =>
        {
            using var files = new TempFiles();
            var (_, window) = Open();
            window.RequestedThemeVariant = ThemeVariant.Dark;

            window.RaiseEvent(Drag(DragDrop.DragOverEvent, Files(Item(window, files.Path("cat.png"))), window));

            Assert.Equal(ImportStyle.Dark.Accent, ((ISolidColorBrush)window.DropZone!.Outline.Stroke!).Color);
            window.RequestedThemeVariant = ThemeVariant.Light;
            Assert.Equal(ImportStyle.Light.Accent, ((ISolidColorBrush)window.DropZone!.Outline.Stroke!).Color);
            window.Close();
        });
    }

    [Fact]
    public void TheDroppedPathIsTheFirstLocalItem()
    {
        HeadlessApp.Run(() =>
        {
            using var files = new TempFiles();
            var window = new Window();
            var folder = Path.GetDirectoryName(files.Path("a.png"))!;
            var folderItem = window.StorageProvider.TryGetFolderFromPathAsync(folder).GetAwaiter().GetResult()!;

            Assert.Null(ImportWindow.DroppedPath(null));
            Assert.Null(ImportWindow.DroppedPath(Text("hello")));
            Assert.Null(ImportWindow.DroppedPath(new DataTransfer()));
            Assert.Equal(files.Path("a.png"), ImportWindow.DroppedPath(Files(Item(window, files.Path("a.png")))));
            Assert.Equal(files.Path("b.png"),
                ImportWindow.DroppedPath(Files(Item(window, files.Path("b.png")), Item(window, files.Path("a.png")))));
            // A folder is handed on as it is; reading it fails in the import with its own message (as on the Mac).
            Assert.Equal(folder, ImportWindow.DroppedPath(Files(folderItem))?.TrimEnd(Path.DirectorySeparatorChar));
        });
    }

    // MARK: - Steps 2 and 3, the footer (Task 4)

    /// <summary>M-6: on a short work area (1366 × 768 at 175 %: 358 DIPs of content) the strip, picker and footer stay
    /// whole, Save fully inside the window, and the steps scroll between them.</summary>
    [Theory]
    [InlineData(518)]
    [InlineData(432)]
    [InlineData(358)]
    // Shorter than any work area should give: the picker gives way before Save does.
    [InlineData(180)]
    public void OnAShortWindowSaveStaysVisibleAndTheStepsScroll(double height)
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = Open();
            controller.FileChosen(ImportFiles.Walk);
            Run();
            window.UpdateLayout();
            var footerHeight = window.Body!.Footer.Bounds.Height;
            var saveHeight = window.Body.Footer.SaveButton.Bounds.Height;

            window.Height = height;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            var body = window.Body!;
            var save = body.Footer.SaveButton;
            var corner = save.TranslatePoint(new Point(0, save.Bounds.Height), window);
            Assert.NotNull(corner);
            Assert.True(save.Bounds.Height > 0);
            Assert.True(corner.Value.Y <= window.ClientSize.Height + 0.5, $"Save ends at {corner.Value.Y} of {window.ClientSize.Height}");
            Assert.Equal(footerHeight, body.Footer.Bounds.Height);
            Assert.Equal(saveHeight, save.Bounds.Height);
            Assert.True(body.Scroller.Extent.Height > body.Scroller.Viewport.Height, "the steps do not scroll");
            window.Close();
        });
    }

    [Fact]
    public void ALoadedSheetFillsStepsTwoAndThreeAndSaveSavesIt()
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = Open();
            var body = window.Body!;
            Assert.False(body.Footer.SaveButton.IsEnabled);
            Assert.False(window.Clock.IsRunning);

            controller.FileChosen(ImportFiles.Walk);
            Run();

            var steps = body.Steps.ToList();
            Assert.Same(body.Frames, steps[1].GetLogicalDescendants().OfType<FramesSectionView>().Single());
            Assert.Same(body.Size, steps[2].GetLogicalDescendants().OfType<SizeSectionView>().Single());
            Assert.Equal(controller.Model!.Frames.Count, body.Frames.Strip!.Tiles.Children.Count);
            Assert.True(window.Clock.IsRunning);
            Assert.True(body.Footer.SaveButton.IsEnabled);

            Click(body.Footer.SaveButton);
            Run();

            Assert.Equal([(L10n.String(L10n.Key.ImportSaved, "en"), ImportStatusSymbol.Success)], body.Footer.Lines);
            Assert.Contains(PetAction.Walk, controller.Model.ImportedActions);
            window.Close();
        });
    }

    [Fact]
    public void ATileClickInTheWindowLeavesTheFrameOutAndAnotherPetThenAsks()
    {
        HeadlessApp.Run(() =>
        {
            _harness.Library.AddPet("Pamuk");
            _harness.Library.AddPet("Zeytin");
            var (controller, window) = Open();
            controller.FileChosen(ImportFiles.Walk);
            Run();
            Click(window.Body!.Footer.SaveButton);
            Run();

            Click((Button)window.Body.Frames.Strip!.Tiles.Children[0]);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal([0], controller.Model!.Excluded);
            Assert.Equal(L10n.Format(L10n.Key.ImportKeptCount, "en", controller.Model.Frames.Count - 1, controller.Model.Frames.Count),
                window.Body.Frames.Strip!.Kept.Text);

            Click(window.Strip.Chips.Last());
            Assert.Equal(L10n.Format(L10n.Key.DiscardMarksDetail, "en", "Pamuk"), window.Question!.DetailText.Text);
            Click(window.Question.CancelButton);
            window.Close();
        });
    }

    [Fact]
    public void AGridShowsTheSelectedRowAndAReviewTileSelectsAnother()
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = Open();
            controller.FileChosen(ImportFiles.Grid);
            Run();
            var grid = controller.Model!.Grid!;

            var body = window.Body!;
            Assert.Equal(L10n.String(L10n.Key.ImportStepReview, "en"), body.Steps.Last().Title);
            Assert.Equal(grid.Frames(controller.Model.SelectedAction).Count, body.GridFrames!.Strip!.Tiles.Children.Count);
            var tiles = body.GridReview!.Tiles.Children.OfType<ReviewTile>().ToList();
            Assert.Equal(grid.Rows.Count, tiles.Count);

            Click(tiles[2]);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(grid.Rows[2].Action, controller.Model.SelectedAction);
            Assert.Null(window.Question);
            Assert.Contains(L10n.Format(L10n.Key.ImportGridRowPosition, "en", 3, grid.Rows.Count),
                body.Steps.ElementAt(1).GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text));
            Assert.True(body.GridReview!.Tiles.Children.OfType<ReviewTile>().ElementAt(2).IsSelectedRow);
            window.Close();
        });
    }

    [Fact]
    public void MinimisingOrClosingTheWindowStopsThePreviews()
    {
        HeadlessApp.Run(() =>
        {
            var (controller, window) = Open();
            controller.FileChosen(ImportFiles.Walk);
            Run();
            Assert.True(window.Clock.IsRunning);

            window.WindowState = WindowState.Minimized;
            Assert.False(window.Clock.IsRunning);
            window.WindowState = WindowState.Normal;
            Assert.True(window.Clock.IsRunning);

            window.Close();
            Assert.False(window.Clock.IsRunning);
        });
    }

    // MARK: - Questions in the window (Task 5)

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void TheDiscardQuestionDefaultsToCancel(string language)
    {
        HeadlessApp.Run(() =>
        {
            _language = language;
            var picker = new FakePicker();
            var (controller, window) = Open(picker);
            controller.FileChosen(ImportFiles.Walk);
            Run();

            controller.ChooseFile();

            var question = window.Question!;
            Assert.Equal(L10n.String(L10n.Key.DiscardTitle, language), question.MessageText.Text);
            Assert.Equal(L10n.Format(L10n.Key.DiscardImageDetail, language, "Pet 1"), question.DetailText.Text);
            Assert.Equal(L10n.String(L10n.Key.DiscardCancel, language), question.CancelButton.Content);
            Assert.Equal(L10n.String(L10n.Key.DiscardConfirm, language), question.ProceedButton.Content);
            Assert.True(question.CancelButton.IsDefault);
            Assert.True(question.CancelButton.IsCancel);
            Assert.False(question.ProceedButton.IsDefault);

            question.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Dispatcher.UIThread.RunJobs();
            Assert.Null(window.Question);
            Assert.False(controller.IsConfirming);
            Assert.Empty(picker.Calls);
            Assert.NotNull(controller.Model!.SourceImage);
            window.Close();
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void TheDeleteQuestionNamesThePet(string language)
    {
        HeadlessApp.Run(() =>
        {
            _language = language;
            _harness.Library.AddPet("Pamuk");
            _harness.Library.AddPet("Zeytin");
            var (_, window) = Open();

            Click(window.Strip.TrailingButtons.Last());
            var question = window.Question!;
            Assert.Equal(L10n.Format(L10n.Key.PetDeleteTitle, language, "Pamuk"), question.MessageText.Text);
            Assert.Equal(L10n.String(L10n.Key.PetDeleteDetail, language), question.DetailText.Text);
            Assert.Equal(L10n.String(L10n.Key.PetDeleteConfirm, language), question.ProceedButton.Content);
            Assert.True(question.CancelButton.IsDefault);

            Click(question.ProceedButton);
            Run();
            Assert.Equal(["Zeytin"], _harness.Library.Pets().Select(pet => pet.Name));
            Assert.Equal(["Zeytin"], window.Strip.Chips.Select(Name));
            window.Close();
        });
    }

    [Fact]
    public void ClosingTheQuestionIsCancel()
    {
        HeadlessApp.Run(() =>
        {
            _harness.Library.AddPet("Pamuk");
            var (controller, window) = Open();

            controller.Delete(controller.Pets!.SelectedId!);
            window.Question!.Close();
            Dispatcher.UIThread.RunJobs();

            Assert.False(controller.IsConfirming);
            Assert.Equal(0, _harness.Work.Pending);
            Assert.Single(_harness.Library.Pets());
            window.Close();
        });
    }
}
