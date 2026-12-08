using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Miploo.App.Shell.Import;
using Miploo.App.Views.Import;
using Miploo.Core;

namespace Miploo.App.Tests.Import;

/// <summary>Part 5 Task 3, first slice, on the headless platform: the import window's texts in both languages, its
/// size, Choose File through the picker, and a file dropped anywhere on the window, with the drop zone or the
/// whole window lit while a file is over it.</summary>
public sealed class ImportWindowTests
{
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

    private static string FilePath(string name) =>
        OperatingSystem.IsWindows() ? $@"C:\sheets\{name}" : $"/sheets/{name}";

    private static IStorageItem Item(TopLevel top, string path) =>
        top.StorageProvider.TryGetFileFromPathAsync(path).GetAwaiter().GetResult()
            ?? throw new InvalidOperationException($"no storage item for {path}");

    private static ImportWindow Make(FakePicker picker, Func<string>? language = null, List<string>? warnings = null) =>
        new(picker, language ?? (() => "en"), line => warnings?.Add(line));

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

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void TheTextsAreTheCoresInTheLanguage(string language)
    {
        HeadlessApp.Run(() =>
        {
            var window = Make(new FakePicker(), () => language);

            Assert.Equal(L10n.String(L10n.Key.ImportWindowTitle, language), window.Title);
            Assert.Equal(L10n.String(L10n.Key.ImportDropTitle, language), window.DropZone.Title.Text);
            Assert.Equal(L10n.String(L10n.Key.ImportDropSubtitle, language), window.DropZone.Subtitle.Text);
            Assert.Equal(L10n.String(L10n.Key.ImportChooseFile, language), window.DropZone.ChooseButton.Content);
            Assert.Equal(L10n.String(L10n.Key.ImportDropTitle, language), window.HighlightText);
            Assert.Equal(L10n.String(L10n.Key.ImportDropAccessibility, language),
                Avalonia.Automation.AutomationProperties.GetName(window.DropZone));
            window.Close();
        });
    }

    [Fact]
    public void ALanguageChangeRedrawsEveryText()
    {
        HeadlessApp.Run(() =>
        {
            var language = "en";
            var window = Make(new FakePicker(), () => language);
            window.Show();

            language = "tr";
            ((IImportWindowView)window).ShowTexts();

            Assert.Equal(L10n.String(L10n.Key.ImportWindowTitle, "tr"), window.Title);
            Assert.Equal(L10n.String(L10n.Key.ImportDropTitle, "tr"), window.DropZone.Title.Text);
            Assert.Equal(L10n.String(L10n.Key.ImportChooseFile, "tr"), window.DropZone.ChooseButton.Content);
            Assert.Equal(L10n.String(L10n.Key.ImportDropTitle, "tr"), window.HighlightText);
            window.Close();
        });
    }

    [Fact]
    public void ItIsANormalWindowOfTheFittedSize()
    {
        HeadlessApp.Run(() =>
        {
            var window = Make(new FakePicker());
            ((IImportWindowView)window).Open();

            Assert.True(window.ShowInTaskbar);
            Assert.True(window.ShowActivated);
            Assert.False(window.CanResize);
            Assert.False(window.Topmost);
            Assert.Equal(ImportWindowFit.IdealWidth, window.Width);
            Assert.InRange(window.Height, ImportWindowFit.MinimumHeight, ImportWindowFit.IdealHeight);
            Assert.True(window.IsVisible);
            window.Close();
        });
    }

    [Fact]
    public void ChooseFileHandsThePickedFileOn()
    {
        HeadlessApp.Run(() =>
        {
            var picker = new FakePicker { Answer = () => Task.FromResult<string?>(FilePath("cat.png")) };
            var window = Make(picker, () => "tr");
            var chosen = new List<string>();
            window.FileChosen += chosen.Add;
            window.Show();

            window.DropZone.ChooseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.Equal([FilePath("cat.png")], chosen);
            var call = Assert.Single(picker.Calls);
            Assert.Same(window, call.Owner);
            Assert.Equal("tr", call.Language);
            window.Close();
        });
    }

    [Fact]
    public void ACancelledPickerChoosesNothing()
    {
        HeadlessApp.Run(() =>
        {
            var picker = new FakePicker();
            var window = Make(picker);
            var chosen = new List<string>();
            window.FileChosen += chosen.Add;
            window.Show();

            window.DropZone.ChooseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.Single(picker.Calls);
            Assert.Empty(chosen);
            window.Close();
        });
    }

    [Fact]
    public void APickerThatFailsIsLoggedAndTheWindowStaysUsable()
    {
        HeadlessApp.Run(() =>
        {
            var warnings = new List<string>();
            var picker = new FakePicker { Answer = () => throw new InvalidOperationException("no dialog") };
            var window = Make(picker, warnings: warnings);
            var chosen = new List<string>();
            window.FileChosen += chosen.Add;
            window.Show();

            window.DropZone.ChooseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            picker.Answer = () => Task.FromResult<string?>(FilePath("dog.png"));
            window.DropZone.ChooseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            var warning = Assert.Single(warnings);
            Assert.Contains("no dialog", warning, StringComparison.Ordinal);
            Assert.Equal([FilePath("dog.png")], chosen);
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
            var window = Make(picker);
            var chosen = new List<string>();
            window.FileChosen += chosen.Add;
            window.Show();

            window.DropZone.ChooseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.DropZone.ChooseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Single(picker.Calls);
            answer.SetResult(FilePath("cat.png"));
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            Assert.Equal([FilePath("cat.png")], chosen);
            window.DropZone.ChooseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(2, picker.Calls.Count);
            window.Close();
        });
    }

    [Fact]
    public void AFileDroppedAnywhereIsChosen()
    {
        HeadlessApp.Run(() =>
        {
            using var files = new TempFiles();
            var window = Make(new FakePicker());
            var chosen = new List<string>();
            window.FileChosen += chosen.Add;
            window.Show();
            var data = Files(Item(window, files.Path("cat.png")), Item(window, files.Path("dog.png")));

            // On the drop zone's text, deep inside the window: the event bubbles up to the window.
            var over = Drag(DragDrop.DragOverEvent, data, window.DropZone.Title);
            window.DropZone.Title.RaiseEvent(over);
            Assert.Equal(DragDropEffects.Copy, over.DragEffects);
            Assert.True(window.IsDropTargeted);
            var drop = Drag(DragDrop.DropEvent, data, window.DropZone.Title);
            window.DropZone.Title.RaiseEvent(drop);

            Assert.Equal([files.Path("cat.png")], chosen);
            Assert.Equal(DragDropEffects.Copy, drop.DragEffects);
            Assert.False(window.IsDropTargeted);
            Assert.False(window.DropZone.IsTargeted);
            window.Close();
        });
    }

    [Fact]
    public void ADragWithoutAFileIsRefused()
    {
        HeadlessApp.Run(() =>
        {
            var window = Make(new FakePicker());
            var chosen = new List<string>();
            window.FileChosen += chosen.Add;
            window.Show();

            var over = Drag(DragDrop.DragOverEvent, Text("hello"), window);
            window.RaiseEvent(over);
            Assert.Equal(DragDropEffects.None, over.DragEffects);
            Assert.False(window.IsDropTargeted);
            var drop = Drag(DragDrop.DropEvent, Text("hello"), window);
            window.RaiseEvent(drop);

            Assert.Empty(chosen);
            Assert.Equal(DragDropEffects.None, drop.DragEffects);
            window.Close();
        });
    }

    [Fact]
    public void TheDropZoneLightsUpWhileAFileIsOverTheWindow()
    {
        HeadlessApp.Run(() =>
        {
            using var files = new TempFiles();
            var window = Make(new FakePicker());
            window.RequestedThemeVariant = ThemeVariant.Light;
            window.Show();
            var data = Files(Item(window, files.Path("cat.png")));
            var idle = ((ISolidColorBrush)window.DropZone.Outline.Stroke!).Color;

            window.RaiseEvent(Drag(DragDrop.DragEnterEvent, data, window));

            Assert.True(window.DropZone.IsTargeted);
            Assert.False(window.ShowsWindowHighlight);
            Assert.Equal(ImportStyle.Light.Accent, ((ISolidColorBrush)window.DropZone.Outline.Stroke!).Color);
            Assert.Equal(ImportStyle.DropTargetLineWidth, window.DropZone.Outline.StrokeThickness);
            Assert.Equal(ImportStyle.WithOpacity(ImportStyle.Light.Accent, ImportStyle.DropTargetWash),
                ((ISolidColorBrush)window.DropZone.Outline.Fill!).Color);

            window.RaiseEvent(Drag(DragDrop.DragLeaveEvent, data, window));

            Assert.False(window.DropZone.IsTargeted);
            Assert.Equal(idle, ((ISolidColorBrush)window.DropZone.Outline.Stroke!).Color);
            Assert.Equal(ImportStyle.DropZoneLineWidth, window.DropZone.Outline.StrokeThickness);
            window.Close();
        });
    }

    [Fact]
    public void WithoutTheDropZoneTheWholeWindowLightsUp()
    {
        HeadlessApp.Run(() =>
        {
            using var files = new TempFiles();
            var window = Make(new FakePicker());
            window.Show();
            window.DropZone.IsVisible = false;
            var data = Files(Item(window, files.Path("cat.png")));

            window.RaiseEvent(Drag(DragDrop.DragOverEvent, data, window));
            Assert.True(window.ShowsWindowHighlight);
            Assert.False(window.DropZone.IsTargeted);

            window.RaiseEvent(Drag(DragDrop.DropEvent, data, window));
            Assert.False(window.ShowsWindowHighlight);
            window.Close();
        });
    }

    [Fact]
    public void TheDarkThemeUsesTheDarkAccent()
    {
        HeadlessApp.Run(() =>
        {
            using var files = new TempFiles();
            var window = Make(new FakePicker());
            window.RequestedThemeVariant = ThemeVariant.Dark;
            window.Show();

            window.RaiseEvent(Drag(DragDrop.DragOverEvent, Files(Item(window, files.Path("cat.png"))), window));

            Assert.Equal(ImportStyle.Dark.Accent, ((ISolidColorBrush)window.DropZone.Outline.Stroke!).Color);
            window.RequestedThemeVariant = ThemeVariant.Light;
            Assert.Equal(ImportStyle.Light.Accent, ((ISolidColorBrush)window.DropZone.Outline.Stroke!).Color);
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
}
