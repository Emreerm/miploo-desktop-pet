using Miploo.App.Shell;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Tests.Import;

/// <summary>What the import window controller needs, all real except the work (run by hand): a library and a settings
/// file in temp folders, the Skia reader (counting reads).</summary>
internal sealed class ImportHarness : IDisposable
{
    private readonly TempDirectory _settingsRoot = new("miploo-import-harness-settings");

    public ImportHarness()
    {
        Directory.CreateDirectory(_settingsRoot.Path);
        Settings = new SettingsStore(Path.Combine(_settingsRoot.Path, "settings.json"), new LaunchOptions(), warn: null);
    }

    public TestLibrary Pets { get; } = new("miploo-import-harness");

    public PetLibrary Library => Pets.Library;

    public SettingsStore Settings { get; }

    public ScriptedWork Work { get; } = new();

    public CountingImageFile Images { get; } = new();

    public ImportFiles Files { get; } = new();

    public List<string> Log { get; } = [];

    public ImportWindowController Controller(Func<IImportWindowActions, IImportWindowView> create) =>
        new(Library, Settings, Images, Work, create, Log.Add);

    public void Dispose()
    {
        Files.Dispose();
        Settings.Dispose();
        _settingsRoot.Dispose();
        Pets.Dispose();
    }
}

/// <summary>The window as the controller sees it, recording what it is told; questions wait for the test's answer.</summary>
internal sealed class FakeImportView : IImportWindowView
{
    public FakeImportView(IImportWindowActions actions)
    {
        Actions = actions;
    }

    public event Action? Closed;

    public IImportWindowActions Actions { get; }

    public List<string> Calls { get; } = [];

    public List<(PetLibraryModel Pets, ImportModel? Model)> Shown { get; } = [];

    public List<(ImportQuestion Question, Action<bool> Answer)> Questions { get; } = [];

    public int Picks { get; private set; }

    public ImportModel? Model => Shown.Count > 0 ? Shown[^1].Model : null;

    public void Open() => Calls.Add("open");

    public void BringForward() => Calls.Add("forward");

    public void Show(PetLibraryModel pets, ImportModel? model) => Shown.Add((pets, model));

    public void Refresh() => Calls.Add("refresh");

    public void PickFile() => Picks++;

    public void Ask(ImportQuestion question, Action<bool> answer) => Questions.Add((question, answer));

    /// <summary>Answers the one open question.</summary>
    public void Answer(bool proceed)
    {
        var (_, answer) = Assert.Single(Questions);
        Questions.Clear();
        answer(proceed);
    }

    public void Close()
    {
        Calls.Add("close");
        Closed?.Invoke();
    }
}
