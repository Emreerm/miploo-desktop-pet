using System.Text.Json.Nodes;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Tests;

/// <summary>Background work run by hand: nothing runs until the test says so.</summary>
internal sealed class ManualWork : IBackgroundWork
{
    private readonly Queue<Action> _queued = new();

    public int Pending => _queued.Count;

    public void Run(Action work) => _queued.Enqueue(work);

    public void RunAll()
    {
        while (_queued.TryDequeue(out var work))
        {
            work();
        }
    }
}

/// <summary>A UI thread whose posts run by hand.</summary>
internal sealed class ManualUi : IUiThread
{
    private readonly Queue<Action> _posted = new();

    public int Pending => _posted.Count;

    public bool CheckAccess() => true;

    public void Post(Action action) => _posted.Enqueue(action);

    public void RunAll()
    {
        while (_posted.TryDequeue(out var action))
        {
            action();
        }
    }
}

internal sealed class FakeStart : IStartWithWindows
{
    public StartState State { get; set; } = StartState.Off;

    public List<bool> Sets { get; } = [];

    public void Set(bool on)
    {
        Sets.Add(on);
        if (State != StartState.Unavailable)
        {
            State = on ? StartState.On : StartState.Off;
        }
    }
}

internal sealed class FakeClipboard : IClipboardText
{
    public List<string> Texts { get; } = [];

    public void SetText(string text) => Texts.Add(text);
}

/// <summary>Every menu command with fakes: a real settings store and pet library in temp folders, a fake start
/// entry and clipboard, background work and UI posts run by hand.</summary>
public sealed class TrayCommandsTests : IDisposable
{
    private readonly TempDirectory _root = new("miploo-tray-commands");
    private readonly TestLibrary _pets = new("miploo-tray-commands-lib");
    private readonly SettingsStore _settings;
    private readonly FakeStart _start = new();
    private readonly FakeClipboard _clipboard = new();
    private readonly ManualWork _work = new();
    private readonly ManualUi _ui = new();
    private readonly List<string> _warnings = [];
    private readonly List<string> _hooks = [];
    private int _copied;
    private int _changed;

    public TrayCommandsTests()
    {
        Directory.CreateDirectory(_root.Path);
        _settings = TestSettings.Open(_root.Path, _warnings.Add);
    }

    public void Dispose()
    {
        _settings.Flush();
        _root.Dispose();
        _pets.Dispose();
    }

    private TrayCommands Make(TrayHooks? hooks = null, PetLibrary? library = null, IStartWithWindows? start = null)
    {
        var commands = new TrayCommands(_settings, library ?? _pets.Library, start ?? _start, _clipboard, () => _copied++, _work,
            _ui, hooks ?? new TrayHooks(() => _hooks.Add("quit")), _warnings.Add);
        commands.Changed += () => _changed++;
        return commands;
    }

    private static IReadOnlyList<RgbaImage> Frames() =>
        Enumerable.Range(0, 6).Select(_ => TestFrames.Canvas(16, 16, new PixelRect(4, 4, 8, 8))).ToList();

    private string AddPet(params PetAction[] actions) =>
        _pets.AddPet(store =>
        {
            foreach (var action in actions)
            {
                TestFrames.Save(store, action, Frames());
            }
        });

    private void RunBackgroundThenUi()
    {
        _work.RunAll();
        _ui.RunAll();
    }

    // Settings

    [Fact]
    public void SetSizeStoresTheSize()
    {
        Make().Run(new TrayCommand.SetSize(PetSize.Large));
        Assert.Equal(PetSize.Large, _settings.PetSize);
    }

    [Fact]
    public void SpeechBubblesToggle()
    {
        var commands = Make();
        commands.Run(TrayCommand.ToggleSpeechBubbles.Instance);
        Assert.False(_settings.SpeechBubbles);
        commands.Run(TrayCommand.ToggleSpeechBubbles.Instance);
        Assert.True(_settings.SpeechBubbles);
    }

    [Fact]
    public void SetLanguageStoresTheChoice()
    {
        Make().Run(new TrayCommand.SetLanguage(AppLanguage.Turkish));
        Assert.Equal(AppLanguage.Turkish, _settings.Language);
    }

    [Fact]
    public void HideAllPetsToggles()
    {
        var commands = Make();
        commands.Run(TrayCommand.ToggleHidden.Instance);
        Assert.True(_settings.IsHidden);
        commands.Run(TrayCommand.ToggleHidden.Instance);
        Assert.False(_settings.IsHidden);
    }

    [Fact]
    public void SettingsCommandsNeitherWaitForTheBackgroundNorRaiseTheMenusOwnChange()
    {
        var commands = Make();
        commands.Run(new TrayCommand.SetSize(PetSize.Small));
        commands.Run(TrayCommand.ToggleHidden.Instance);
        Assert.Equal(0, _work.Pending);
        Assert.Equal(0, _changed);
    }

    // Copy Prompt

    [Fact]
    public void TheGridItemCopiesTheGridPromptAtOnce()
    {
        Make().Run(new TrayCommand.CopyPrompt(null, Full: false));

        Assert.Equal([Prompts.Grid], _clipboard.Texts);
        Assert.Equal(1, _copied);
        Assert.Equal(0, _work.Pending);
    }

    /// <summary>Nothing imported yet: the full prompt (Prompts.MenuPrompt), read off the UI thread.</summary>
    [Fact]
    public void AnActionBeforeAnyImportCopiesTheFullPrompt()
    {
        Make().Run(new TrayCommand.CopyPrompt(PetAction.Sleep, Full: false));
        Assert.Empty(_clipboard.Texts);
        Assert.Equal(1, _work.Pending);

        RunBackgroundThenUi();

        Assert.Equal([Prompts.Full(PetAction.Sleep)], _clipboard.Texts);
        Assert.Equal(1, _copied);
    }

    [Fact]
    public void AnActionAfterAnImportCopiesTheFollowUp()
    {
        AddPet(PetAction.Walk);

        Make().Run(new TrayCommand.CopyPrompt(PetAction.Sleep, Full: false));
        RunBackgroundThenUi();

        Assert.Equal([Prompts.FollowUp(PetAction.Sleep)], _clipboard.Texts);
    }

    [Fact]
    public void TheFullPromptItemCopiesTheFullPromptAfterAnImportToo()
    {
        AddPet(PetAction.Walk);

        Make().Run(new TrayCommand.CopyPrompt(PetAction.Sleep, Full: true));
        RunBackgroundThenUi();

        Assert.Equal([Prompts.Full(PetAction.Sleep)], _clipboard.Texts);
    }

    /// <summary>The Mac reads the default pet when the item is clicked, not when the menu was built.</summary>
    [Fact]
    public void TheDefaultPetIsReadWhenTheItemIsChosen()
    {
        var commands = Make();
        commands.Run(new TrayCommand.CopyPrompt(PetAction.Run, Full: false));
        AddPet(PetAction.Walk);

        RunBackgroundThenUi();

        Assert.Equal([Prompts.FollowUp(PetAction.Run)], _clipboard.Texts);
    }

    /// <summary>An unreadable library counts as nothing imported (the Mac's <c>try?</c>): the full prompt.</summary>
    [Fact]
    public void AnUnreadableLibraryCopiesTheFullPromptAndLogs()
    {
        using var broken = new TempDirectory("miploo-tray-commands-broken");
        Directory.CreateDirectory(broken.Path);
        // An index written by a newer version: the library refuses to read it (UnsupportedVersion).
        var newerRoot = Path.Combine(broken.Path, "library");
        Directory.CreateDirectory(newerRoot);
        File.WriteAllText(Path.Combine(newerRoot, "pets.json"), "{ \"version\": 99, \"pets\": [] }");
        var library = new PetLibrary(newerRoot, new NoRecycle(), new NoSignal(), TimeSpan.FromSeconds(1));

        Make(library: library).Run(new TrayCommand.CopyPrompt(PetAction.Walk, Full: false));
        RunBackgroundThenUi();

        Assert.Equal([Prompts.Full(PetAction.Walk)], _clipboard.Texts);
        Assert.Single(_warnings, line => line.StartsWith("copy prompt:", StringComparison.Ordinal));
    }

    // Pets

    [Fact]
    public void TogglePetHidesThePetOffTheUiThreadThenAsksForANewMenu()
    {
        var id = AddPet(PetAction.Walk);
        AddPet(PetAction.Walk);

        Make().Run(new TrayCommand.TogglePet(id, Hide: true));
        Assert.False(_pets.Library.Pets()[0].Hidden);
        Assert.Equal(0, _changed);

        RunBackgroundThenUi();

        Assert.True(_pets.Library.Pets()[0].Hidden);
        Assert.Equal(1, _changed);
        Assert.Empty(_warnings);
    }

    [Fact]
    public void TogglePetShowsAHiddenPet()
    {
        var id = AddPet(PetAction.Walk);
        _pets.Library.SetHidden(true, id);

        Make().Run(new TrayCommand.TogglePet(id, Hide: false));
        RunBackgroundThenUi();

        Assert.False(_pets.Library.Pets()[0].Hidden);
    }

    /// <summary>A failed write is logged and the menu is built again from the list as it is.</summary>
    [Fact]
    public void AFailedPetToggleLogsAndAsksForANewMenu()
    {
        AddPet(PetAction.Walk);

        Make().Run(new TrayCommand.TogglePet("pet-00000000", Hide: true));
        RunBackgroundThenUi();

        Assert.Single(_warnings, line => line.StartsWith("pets: hiding pet-00000000 failed", StringComparison.Ordinal));
        Assert.Equal(1, _changed);
        Assert.False(_pets.Library.Pets()[0].Hidden);
    }

    // Start with Windows

    /// <summary>The command sets what the menu showed, whatever the live state is now (review p4-4 I-1).</summary>
    [Theory]
    [InlineData(StartState.Off, true)]
    [InlineData(StartState.Off, false)]
    [InlineData(StartState.On, true)]
    [InlineData(StartState.On, false)]
    [InlineData(StartState.Unavailable, true)]
    public void StartWithWindowsSetsWhatTheMenuShowed(StartState live, bool on)
    {
        _start.State = live;

        Make().Run(new TrayCommand.SetStartWithWindows(on));

        // Part 6 task 3: set off the UI thread (the Store copy's startup task answers asynchronously); the menu is
        // built again only when the call has returned, so the item never flips before the system did.
        Assert.Empty(_start.Sets);
        Assert.Equal(0, _changed);
        _work.RunAll();
        Assert.Equal([on], _start.Sets);
        Assert.Equal(0, _changed);
        _ui.RunAll();
        Assert.Equal(1, _changed);
    }

    /// <summary>The menu was built while the entry was on; then the user disabled Miploo in Task Manager (the menu
    /// does not hear it). Unchecking the stale check turns the entry off: the Run value is removed, and the user's
    /// StartupApproved value is neither deleted nor followed by a new Run value.</summary>
    [Fact]
    public void UncheckingAStaleCheckTurnsOffAndKeepsTheTaskManagerChoice()
    {
        const string exe = @"C:\Users\Ada\Apps\Miploo\Miploo.exe";
        var key = new StartWithWindowsTests.FakeRunKey();
        key.Values["Miploo"] = $"\"{exe}\"";
        var start = new StartWithWindows(key, exe, _warnings.Add);
        var menu = TrayMenu.Build(TrayMenuTests.State(start: start.State), AppLanguage.English);
        var item = Assert.Single(menu, entry => entry.Command is TrayCommand.SetStartWithWindows);
        Assert.Equal(true, item.Checked);
        byte[] disabled = [0x03, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        key.Approvals["Miploo"] = disabled;
        var writes = key.Writes;

        Make(start: start).Run(item.Command!);
        RunBackgroundThenUi();

        Assert.Equal(0, key.ApprovalDeletes);
        Assert.Equal(disabled, key.Approvals["Miploo"]);
        Assert.Equal(writes, key.Writes);
        Assert.False(key.Values.ContainsKey("Miploo"));
        Assert.Equal(StartState.Off, start.State);
    }

    // Quit and the part 5 hooks

    [Fact]
    public void QuitWritesTheSettingsThenQuits()
    {
        string? onDisk = null;
        var commands = Make(new TrayHooks(() => onDisk = File.ReadAllText(_settings.FilePath)));
        commands.Run(new TrayCommand.SetSize(PetSize.Small));

        commands.Run(TrayCommand.Quit.Instance);

        Assert.NotNull(onDisk);
        Assert.Equal("small", JsonNode.Parse(onDisk)!["petSize"]!.GetValue<string>());
    }

    [Fact]
    public void TheImportAndTourItemsCallTheirHooks()
    {
        var commands = Make(new TrayHooks(() => _hooks.Add("quit"), OpenImport: () => _hooks.Add("import"),
            ShowTour: () => _hooks.Add("show"), SkipTour: () => _hooks.Add("skip")));

        commands.Run(TrayCommand.OpenImport.Instance);
        commands.Run(TrayCommand.ShowTour.Instance);
        commands.Run(TrayCommand.SkipTour.Instance);

        Assert.Equal(["import", "show", "skip"], _hooks);
    }

    [Fact]
    public void WithoutHooksTheImportAndTourItemsDoNothing()
    {
        var commands = Make();

        commands.Run(TrayCommand.OpenImport.Instance);
        commands.Run(TrayCommand.ShowTour.Instance);
        commands.Run(TrayCommand.SkipTour.Instance);

        Assert.Empty(_hooks);
        Assert.Equal(0, _work.Pending + _ui.Pending);
    }

    /// <summary>The menu offers Import only when its hook is there, and the tour items only with both tour hooks
    /// (part 5 Task 3: the import window enables its item).</summary>
    [Fact]
    public void TheHooksSayWhichItemsAreOffered()
    {
        Assert.Equal(TrayMenuFeatures.None, new TrayHooks(() => { }).Features);
        Assert.Equal(new TrayMenuFeatures(ImportWindow: true, Tour: false), new TrayHooks(() => { }, OpenImport: () => { }).Features);
        Assert.Equal(new TrayMenuFeatures(ImportWindow: false, Tour: false), new TrayHooks(() => { }, ShowTour: () => { }).Features);
        Assert.Equal(new TrayMenuFeatures(ImportWindow: false, Tour: true),
            new TrayHooks(() => { }, ShowTour: () => { }, SkipTour: () => { }).Features);
    }

    private sealed class NoRecycle : IRecycleBin
    {
        public void MoveToRecycleBin(string folderPath) => throw new InvalidOperationException("not in this test");
    }

    private sealed class NoSignal : IChangeSignal
    {
        public void Post()
        {
        }
    }
}

/// <summary>A one-shot scheduler on a scripted clock.</summary>
internal sealed class ScriptedScheduler : ISettleScheduler
{
    private readonly List<(TimeSpan At, Action Action)> _due = [];

    public TimeSpan Now { get; private set; }

    public IDisposable Schedule(TimeSpan delay, Action action)
    {
        _due.Add((Now + delay, action));
        return new Nothing();
    }

    public void Advance(TimeSpan by)
    {
        var until = Now + by;
        while (_due.Where(entry => entry.At <= until).OrderBy(entry => entry.At).FirstOrDefault() is { Action: not null } next)
        {
            _due.Remove(next);
            Now = next.At;
            next.Action();
        }
        Now = until;
    }

    private sealed class Nothing : IDisposable
    {
        public void Dispose()
        {
        }
    }
}

/// <summary>The check mark after a copy: 1 s after the last copy, then the paw.</summary>
public sealed class CopyFeedbackTests
{
    private readonly ScriptedScheduler _clock = new();
    private readonly List<bool> _shown = [];

    private CopyFeedback Make() => new(_clock, _shown.Add);

    [Fact]
    public void TheCheckShowsForOneSecond()
    {
        var feedback = Make();

        feedback.Copied();
        Assert.True(feedback.Showing);
        Assert.Equal([true], _shown);

        _clock.Advance(TimeSpan.FromSeconds(0.999));
        Assert.True(feedback.Showing);
        _clock.Advance(TimeSpan.FromSeconds(0.001));
        Assert.False(feedback.Showing);
        Assert.Equal([true, false], _shown);
    }

    /// <summary>A second copy 0.6 s after the first keeps the check until 1 s after the second.</summary>
    [Fact]
    public void AnOverlappingCopyRestartsTheTime()
    {
        var feedback = Make();

        feedback.Copied();
        _clock.Advance(TimeSpan.FromSeconds(0.6));
        feedback.Copied();
        _clock.Advance(TimeSpan.FromSeconds(0.5));

        Assert.True(feedback.Showing);
        Assert.Equal([true, true], _shown);

        _clock.Advance(TimeSpan.FromSeconds(0.5));
        Assert.False(feedback.Showing);
        Assert.Equal([true, true, false], _shown);
    }

    [Fact]
    public void TheDurationIsTheMacs()
    {
        Assert.Equal(TimeSpan.FromSeconds(1), CopyFeedback.Duration);
    }
}
