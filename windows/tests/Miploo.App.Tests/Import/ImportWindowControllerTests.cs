using Miploo.App.Shell.Import;

namespace Miploo.App.Tests.Import;

/// <summary>Part 5 Task 3: one import window only; opening again brings it forward; a closed window is gone and the
/// next opening builds a new one; chosen and dropped files, and the file given at launch, reach the import.</summary>
public sealed class ImportWindowControllerTests
{
    private sealed class FakeView : IImportWindowView
    {
        public List<string> Calls { get; } = [];

        public event Action<string>? FileChosen;

        public event Action? Closed;

        public void Open() => Calls.Add("open");

        public void BringForward() => Calls.Add("forward");

        public void ShowTexts() => Calls.Add("texts");

        public void Choose(string path) => FileChosen?.Invoke(path);

        public void Close() => Closed?.Invoke();
    }

    private readonly List<FakeView> _views = [];
    private readonly List<string> _chosen = [];

    private ImportWindowController Make() => new(() =>
    {
        var view = new FakeView();
        _views.Add(view);
        return view;
    }, _chosen.Add);

    [Fact]
    public void OpeningShowsOneWindowAndAgainBringsItForward()
    {
        var controller = Make();
        Assert.False(controller.IsOpen);

        controller.Open();
        controller.Open();

        var view = Assert.Single(_views);
        Assert.Equal(["open", "forward"], view.Calls);
        Assert.True(controller.IsOpen);
    }

    [Fact]
    public void AClosedWindowIsGoneAndTheNextOpeningBuildsANewOne()
    {
        var controller = Make();
        controller.Open();
        var first = _views[0];

        first.Close();
        Assert.False(controller.IsOpen);
        controller.LanguageChanged();
        controller.Open();

        Assert.Equal(2, _views.Count);
        Assert.Equal(["open"], first.Calls);
        Assert.Equal(["open"], _views[1].Calls);
        // The closed window's files no longer count.
        first.Choose("old.png");
        Assert.Empty(_chosen);
    }

    [Fact]
    public void ChosenAndDroppedFilesReachTheImport()
    {
        var controller = Make();
        controller.Open();

        _views[0].Choose(@"C:\sheets\cat.png");
        _views[0].Choose("");

        Assert.Equal([@"C:\sheets\cat.png"], _chosen);
    }

    [Fact]
    public void AFileGivenOnOpeningIsHandledAfterTheWindowIsUp()
    {
        var controller = Make();

        controller.Open("first.png");
        controller.Open("second.png");
        controller.Open();

        Assert.Equal(["first.png", "second.png"], _chosen);
        Assert.Equal(["open", "forward", "forward"], _views[0].Calls);
    }

    [Fact]
    public void ALanguageChangeRedrawsTheOpenWindowOnly()
    {
        var controller = Make();
        controller.LanguageChanged();
        controller.Open();

        controller.LanguageChanged();

        Assert.Equal(["open", "texts"], _views[0].Calls);
    }
}
