using Miploo.App.Platform;
using Miploo.App.Shell.Tour;
using Miploo.Core;

namespace Miploo.App.Tests.Tour;

/// <summary>The running pets as the tour sees them, set by the test.</summary>
internal sealed class FakeStage : ITourStage
{
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<SpeechEvent>> _events = new(StringComparer.Ordinal);

    public double Now { get; set; } = 100;

    public HashSet<string> Loaded { get; } = new(StringComparer.Ordinal);

    public HashSet<string> OnScreen { get; } = new(StringComparer.Ordinal);

    public bool IsCovered { get; set; }

    public bool IsUserAway { get; set; }

    public bool LibraryUnreadable { get; set; }

    public Func<string, bool> Draws { get; set; } = _ => true;

    public List<string> Began { get; } = [];

    public List<string> Ended { get; } = [];

    public List<(string Id, string Line)> Lines { get; } = [];

    public HashSet<object> Ticking { get; } = [];

    public string? LastLine => Lines.Count == 0 ? null : Lines[^1].Line;

    /// <summary>A pet that runs; on screen unless told otherwise.</summary>
    public void Put(string id, string name, bool onScreen = true)
    {
        Loaded.Add(id);
        if (onScreen)
        {
            OnScreen.Add(id);
        }
        _names[id] = name;
    }

    /// <summary>The pet stopped (hidden on its own, removed or failed).</summary>
    public void Drop(string id)
    {
        Loaded.Remove(id);
        OnScreen.Remove(id);
    }

    public void Touch(string id, SpeechEvent speechEvent)
    {
        if (!_events.TryGetValue(id, out var set))
        {
            set = [];
            _events[id] = set;
        }
        set.Add(speechEvent);
    }

    public bool IsLoaded(string id) => Loaded.Contains(id);

    public bool IsOnScreen(string id) => OnScreen.Contains(id);

    public string NameOf(string id) => _names.GetValueOrDefault(id, "");

    public bool CanDraw(string text) => Draws(text);

    public void BeginGuide(string id) => Began.Add(id);

    public void ShowGuideLine(string id, string line) => Lines.Add((id, line));

    public void EndGuide(string id) => Ended.Add(id);

    public IReadOnlySet<SpeechEvent> TakeGuideEvents(string id)
    {
        var events = _events.GetValueOrDefault(id) ?? [];
        _events.Remove(id);
        return events;
    }

    /// <summary>Times the tour asked for the library to be read again.</summary>
    public int LibraryWrites { get; private set; }

    public void LibraryWritten() => LibraryWrites++;

    public void KeepTicking(object owner, bool keep)
    {
        if (keep)
        {
            Ticking.Add(owner);
        }
        else
        {
            Ticking.Remove(owner);
        }
    }
}

internal sealed class FakeCard : ITourCard
{
    public bool IsShowing { get; set; }

    public int Shows { get; private set; }

    public int Hides { get; private set; }

    public Action? CopyPrompt { get; private set; }

    public Action? Import { get; private set; }

    public Action? Done { get; private set; }

    public void Show(Action onCopyPrompt, Action onImport, Action onDone)
    {
        Shows++;
        IsShowing = true;
        CopyPrompt = onCopyPrompt;
        Import = onImport;
        Done = onDone;
    }

    public void Hide()
    {
        Hides++;
        IsShowing = false;
    }
}

internal sealed class FakeTourLibrary : ITourLibrary
{
    public List<PetRecord> Records { get; } = [];

    public Exception? ReadFails { get; set; }

    public List<string> Shown { get; } = [];

    public PetRecord? Sample { get; set; } = new("pet-boncuk", "Boncuk", false);

    public int Installs { get; private set; }

    public IReadOnlyList<PetRecord> Pets() => ReadFails is { } error ? throw error : Records.ToList();

    public void ShowPet(string id) => Shown.Add(id);

    public PetRecord? InstallSample()
    {
        Installs++;
        if (Records.Count > 0 || Sample is null)
        {
            return null;
        }
        Records.Add(Sample);
        return Sample;
    }
}

internal sealed class FakeClipboard : IClipboardText
{
    public List<string> Copied { get; } = [];

    public void SetText(string text) => Copied.Add(text);
}
