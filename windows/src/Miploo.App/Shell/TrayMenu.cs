using System.Text;
using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>What the tray menu does when an item is chosen. Value equality, so whole menus compare in tests.</summary>
public abstract record TrayCommand
{
    private TrayCommand()
    {
    }

    /// <summary>Import Sprite Sheet…: skips a running tour, opens the import window.</summary>
    public sealed record OpenImport : TrayCommand
    {
        public static OpenImport Instance { get; } = new();
    }

    /// <summary>Copy Prompt: <paramref name="Action"/> null is All Actions (One Image) (<c>Prompts.Grid</c>);
    /// otherwise the action's menu prompt, the full one when <paramref name="Full"/> (the Mac's Option alternate).</summary>
    public sealed record CopyPrompt(PetAction? Action, bool Full) : TrayCommand;

    public sealed record SetSize(PetSize Size) : TrayCommand;

    public sealed record ToggleSpeechBubbles : TrayCommand
    {
        public static ToggleSpeechBubbles Instance { get; } = new();
    }

    public sealed record SetLanguage(AppLanguage Language) : TrayCommand;

    /// <summary>Sets pet <paramref name="Id"/>'s own <c>hidden</c> flag to <paramref name="Hide"/>, decided when the
    /// menu was built (Swift <c>PetToggle</c>, StatusMenu.swift:30-33), so an item chosen from a menu built before
    /// another change sets what it showed rather than flipping twice.</summary>
    public sealed record TogglePet(string Id, bool Hide) : TrayCommand;

    /// <summary>Hide Pet / Show Pet / Hide All Pets / Show All Pets: flips the <c>isHidden</c> setting.</summary>
    public sealed record ToggleHidden : TrayCommand
    {
        public static ToggleHidden Instance { get; } = new();
    }

    /// <summary>Start with Windows: turns the entry <paramref name="On"/> or off as the menu showed it (unchecked:
    /// on; checked: off), decided when the menu was built like <see cref="TogglePet"/>. The live state may have
    /// changed meanwhile without the menu knowing (Task Manager, the registry), and unchecking a stale check must turn
    /// the entry off, never write it again and clear the user's Task Manager choice (review p4-4 I-1).</summary>
    public sealed record SetStartWithWindows(bool On) : TrayCommand;

    public sealed record ShowTour : TrayCommand
    {
        public static ShowTour Instance { get; } = new();
    }

    public sealed record SkipTour : TrayCommand
    {
        public static SkipTour Instance { get; } = new();
    }

    public sealed record Quit : TrayCommand
    {
        public static Quit Instance { get; } = new();
    }
}

/// <summary>One tray menu entry: an item, a submenu (<see cref="Children"/> not empty), a disabled notice or header
/// (no <see cref="Command"/>), or a separator. <see cref="Checked"/> null means the item has no check; false means
/// a check item that is off. Immutable; equal when every field and every child is equal.</summary>
public sealed record TrayMenuItem(
    string Text,
    bool Enabled,
    bool? Checked,
    bool IsSeparator,
    IReadOnlyList<TrayMenuItem> Children,
    TrayCommand? Command)
{
    public static TrayMenuItem Separator { get; } = new("", Enabled: false, Checked: null, IsSeparator: true, [], null);

    public static TrayMenuItem Item(string text, TrayCommand command, bool enabled = true, bool? isChecked = null) =>
        new(text, enabled, isChecked, IsSeparator: false, [], command);

    public static TrayMenuItem Submenu(string text, IReadOnlyList<TrayMenuItem> children) =>
        new(text, Enabled: true, Checked: null, IsSeparator: false, children, null);

    /// <summary>A disabled line: the Pets section header, the unreadable-library notice.</summary>
    public static TrayMenuItem Notice(string text) =>
        new(text, Enabled: false, Checked: null, IsSeparator: false, [], null);

    public bool Equals(TrayMenuItem? other) =>
        other is not null
        && string.Equals(Text, other.Text, StringComparison.Ordinal)
        && Enabled == other.Enabled
        && Checked == other.Checked
        && IsSeparator == other.IsSeparator
        && Equals(Command, other.Command)
        && Children.SequenceEqual(other.Children);

    public override int GetHashCode() =>
        HashCode.Combine(StringComparer.Ordinal.GetHashCode(Text), Enabled, Checked, IsSeparator, Command,
            Children.Aggregate(Children.Count, (hash, child) => HashCode.Combine(hash, child.GetHashCode())));

    public override string ToString() => TrayMenu.Render([this]);
}

/// <summary>Whether the start-with-Windows entry is on, off, or cannot be offered (writing refused).</summary>
public enum StartState
{
    On,
    Off,
    Unavailable,

    /// <summary>On, and the app cannot turn it off (the Store copy's startup task enabled by policy): shown checked and
    /// disabled. The Run-key entry and the fallback never give it.</summary>
    Locked,
}

/// <summary>Which windows the menu can open yet. Until they exist their items are listed in the Mac's places but
/// disabled.</summary>
public sealed record TrayMenuFeatures(bool ImportWindow, bool Tour)
{
    public static TrayMenuFeatures None { get; } = new(ImportWindow: false, Tour: false);
}

/// <summary>The pet list as the menu sees it: the records in index order, or unreadable.</summary>
public abstract record TrayMenuPets
{
    private TrayMenuPets()
    {
    }

    public sealed record Readable(IReadOnlyList<PetRecord> Records) : TrayMenuPets;

    /// <summary>The library threw: the menu shows no pets and a disabled notice.</summary>
    public sealed record Unreadable : TrayMenuPets
    {
        public static Unreadable Instance { get; } = new();
    }
}

/// <summary>Everything the menu shows, gathered when it is built.</summary>
/// <param name="DefaultPetActions">The actions the default pet has imported (<see cref="ReadDefaultPetActions"/>).</param>
/// <param name="Language">The stored language choice (the check in Language / Dil), not the resolved one.</param>
/// <param name="IsHidden">The global <c>isHidden</c> setting.</param>
public sealed record TrayMenuState(
    TrayMenuPets Pets,
    IReadOnlySet<PetAction> DefaultPetActions,
    PetSize PetSize,
    bool SpeechBubbles,
    AppLanguage Language,
    bool IsHidden,
    StartState StartWithWindows,
    bool TourRunning,
    TrayMenuFeatures Features)
{
    /// <summary>The state with the settings' values in force (launch options included).</summary>
    public static TrayMenuState From(SettingsStore settings, TrayMenuPets pets, IReadOnlySet<PetAction> defaultPetActions,
                                     StartState startWithWindows, bool tourRunning, TrayMenuFeatures features)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new TrayMenuState(pets, defaultPetActions, settings.PetSize, settings.SpeechBubbles, settings.Language,
            settings.IsHidden, startWithWindows, tourRunning, features);
    }

    /// <summary>The actions the default pet, the first in the index whether hidden or not (StatusMenu.swift:74,
    /// PetLibrary.swift:105-107), has imported; empty with no pet, an unreadable list, or a store that cannot be read
    /// (StatusMenu.swift:309-313). Reads <c>pet.json</c>: call it off the UI thread when the disk may be slow. Never
    /// throws for the store's content or the file system.</summary>
    public static IReadOnlySet<PetAction> ReadDefaultPetActions(PetLibrary library, TrayMenuPets pets)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(pets);
        if (pets is not TrayMenuPets.Readable { Records: [var first, ..] })
        {
            return new HashSet<PetAction>();
        }
        try
        {
            var actions = new HashSet<PetAction>();
            foreach (var key in library.Store(first.Id).LoadManifest().Actions.Keys)
            {
                if (PetAction.TryParse(key, out var action))
                {
                    actions.Add(action);
                }
            }
            return actions;
        }
        catch (Exception error) when (error is PetStoreException || FileErrors.IsFileSystem(error))
        {
            return new HashSet<PetAction>();
        }
    }
}

/// <summary>The tray menu (Swift <c>StatusMenu.rebuild</c>, StatusMenu.swift:63-109) as data: a pure function of
/// the state and the language. Every text comes from <see cref="L10n"/>; pet names are shown as typed.</summary>
/// <remarks>Windows differences, by decision: the Option-key alternate "&lt;Action&gt; (Full Prompt)" is an explicit
/// item right after its action and the "Hold Option" hint line is left out; the Pets section header is a disabled
/// item; icons are not part of the model; Import Sprite Sheet… and Show Tour are listed in the Mac's places but
/// disabled until <see cref="TrayMenuFeatures"/> says their windows exist (Show Tour is always listed, as when the
/// Mac's tour hooks are set).</remarks>
public static class TrayMenu
{
    /// <param name="language">The language strings are built in: <see cref="AppLanguage.Turkish"/> or
    /// <see cref="AppLanguage.English"/> (<see cref="SettingsStore.EffectiveLanguage"/>).</param>
    /// <exception cref="ArgumentException"><paramref name="language"/> is <see cref="AppLanguage.System"/>.</exception>
    public static IReadOnlyList<TrayMenuItem> Build(TrayMenuState state, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (language is not (AppLanguage.Turkish or AppLanguage.English))
        {
            throw new ArgumentException("Pass the resolved language (Turkish or English).", nameof(language));
        }
        var code = language.RawValue;
        string Text(L10n.Key key) => L10n.String(key, code);

        var pets = state.Pets is TrayMenuPets.Readable readable ? readable.Records : [];
        var items = new List<TrayMenuItem>();
        // StatusMenu.swift:76-79: Skip Tour first, only while a tour runs.
        if (state.TourRunning)
        {
            items.Add(TrayMenuItem.Item(L10n.String(L10n.TourKey.SkipTour, code), TrayCommand.SkipTour.Instance,
                enabled: state.Features.Tour));
            items.Add(TrayMenuItem.Separator);
        }
        // StatusMenu.swift:80-85.
        items.Add(TrayMenuItem.Item(Text(L10n.Key.ImportSpriteSheet), TrayCommand.OpenImport.Instance,
            enabled: state.Features.ImportWindow));
        items.Add(TrayMenuItem.Separator);
        items.Add(TrayMenuItem.Submenu(Text(L10n.Key.CopyPrompt), PromptMenu(state.DefaultPetActions, Text)));
        items.Add(TrayMenuItem.Submenu(Text(L10n.Key.PetSize), SizeMenu(state.PetSize, Text)));
        items.Add(TrayMenuItem.Item(Text(L10n.Key.SpeechBubbles), TrayCommand.ToggleSpeechBubbles.Instance,
            isChecked: state.SpeechBubbles));
        items.Add(TrayMenuItem.Submenu(Text(L10n.Key.Language), LanguageMenu(state.Language, code)));
        // StatusMenu.swift:86-90: a lone pet hidden on its own still needs its item, or it could never be shown again.
        if (pets.Count >= 2 || pets.Any(pet => pet.Hidden))
        {
            items.Add(TrayMenuItem.Separator);
            items.Add(TrayMenuItem.Notice(Text(L10n.Key.MenuPets)));
            // StatusMenu.swift:174-185: plain title, checked while not hidden on its own.
            items.AddRange(pets.Select(pet => TrayMenuItem.Item(pet.Name, new TrayCommand.TogglePet(pet.Id, Hide: !pet.Hidden),
                isChecked: !pet.Hidden)));
        }
        // StatusMenu.swift:91, 187-194.
        items.Add(TrayMenuItem.Item(Text(VisibilityKey(state.IsHidden, severalPets: pets.Count >= 2)),
            TrayCommand.ToggleHidden.Instance));
        // StatusMenu.swift:92-96.
        if (state.Pets is TrayMenuPets.Unreadable)
        {
            items.Add(TrayMenuItem.Notice(Text(L10n.Key.PetLibraryUnreadable)));
        }
        // StatusMenu.swift:97-98, 202-208.
        items.Add(TrayMenuItem.Separator);
        items.Add(TrayMenuItem.Item(Text(L10n.Key.LaunchAtLogin), new TrayCommand.SetStartWithWindows(state.StartWithWindows is not (StartState.On or StartState.Locked)),
            enabled: state.StartWithWindows is StartState.On or StartState.Off,
            isChecked: state.StartWithWindows is StartState.On or StartState.Locked));
        // StatusMenu.swift:99-104: always listed; while a tour runs, Skip Tour at the top ends it instead.
        items.Add(TrayMenuItem.Item(L10n.String(L10n.TourKey.ShowTour, code), TrayCommand.ShowTour.Instance,
            enabled: state.Features.Tour && !state.TourRunning));
        // StatusMenu.swift:105-108.
        items.Add(TrayMenuItem.Separator);
        items.Add(TrayMenuItem.Item(Text(L10n.Key.Quit), TrayCommand.Quit.Instance));
        return items;
    }

    /// <summary>StatusMenu.swift:112-145: All Actions (One Image), a separator, then each action in grid order,
    /// checked when the default pet has it, followed by its full-prompt item; a separator after the Walk pair.</summary>
    private static List<TrayMenuItem> PromptMenu(IReadOnlySet<PetAction> imported, Func<L10n.Key, string> text)
    {
        var items = new List<TrayMenuItem>
        {
            TrayMenuItem.Item(text(L10n.Key.CopyPromptGrid), new TrayCommand.CopyPrompt(null, Full: false)),
            TrayMenuItem.Separator,
        };
        var suffix = text(L10n.Key.FullPromptSuffix);
        foreach (var action in PetAction.GridOrder)
        {
            var title = text(TitleKey(action));
            var isChecked = imported.Contains(action);
            items.Add(TrayMenuItem.Item(title, new TrayCommand.CopyPrompt(action, Full: false), isChecked: isChecked));
            // StatusMenu.swift:126: "\(title) \(suffix)".
            items.Add(TrayMenuItem.Item($"{title} {suffix}", new TrayCommand.CopyPrompt(action, Full: true),
                isChecked: isChecked));
            if (action == PetAction.Walk)
            {
                items.Add(TrayMenuItem.Separator);
            }
        }
        return items;
    }

    /// <summary>StatusMenu.swift:147-157.</summary>
    private static List<TrayMenuItem> SizeMenu(PetSize current, Func<L10n.Key, string> text) =>
    [
        .. new[] { (PetSize.Small, L10n.Key.SizeSmall), (PetSize.Medium, L10n.Key.SizeMedium), (PetSize.Large, L10n.Key.SizeLarge) }
            .Select(pair => TrayMenuItem.Item(text(pair.Item2), new TrayCommand.SetSize(pair.Item1),
                isChecked: pair.Item1 == current)),
    ];

    /// <summary>StatusMenu.swift:159-172: each language named in itself; the check is on the stored choice.</summary>
    private static List<TrayMenuItem> LanguageMenu(AppLanguage choice, string code) =>
    [
        .. AppLanguage.AllCases.Select(language => TrayMenuItem.Item(language.DisplayName(code),
            new TrayCommand.SetLanguage(language), isChecked: language == choice)),
    ];

    private static L10n.Key VisibilityKey(bool hidden, bool severalPets) => (hidden, severalPets) switch
    {
        (true, false) => L10n.Key.ShowPet,
        (false, false) => L10n.Key.HidePet,
        (true, true) => L10n.Key.ShowAllPets,
        (false, true) => L10n.Key.HideAllPets,
    };

    /// <summary>StatusMenu.swift:352-365.</summary>
    private static L10n.Key TitleKey(PetAction action) => action switch
    {
        PetAction.Idle => L10n.Key.ActionIdle,
        PetAction.Sit => L10n.Key.ActionSit,
        PetAction.Walk => L10n.Key.ActionWalk,
        PetAction.Run => L10n.Key.ActionRun,
        PetAction.Stretch => L10n.Key.ActionStretch,
        PetAction.Sleep => L10n.Key.ActionSleep,
        PetAction.Fall => L10n.Key.ActionFall,
        PetAction.Petted => L10n.Key.ActionPetted,
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown pet action."),
    };

    /// <summary>The menu as text, one item per line (for logs and a development dump): <c>---</c> for a separator,
    /// <c>[x] </c> / <c>[ ] </c> for a check item, <c>(disabled) </c> before a disabled item, <c> &gt;</c> after a
    /// submenu title, children indented by four spaces. Lines end with <c>\n</c>.</summary>
    public static string Render(IReadOnlyList<TrayMenuItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var text = new StringBuilder();
        Render(items, depth: 0, text);
        return text.ToString();
    }

    private static void Render(IReadOnlyList<TrayMenuItem> items, int depth, StringBuilder text)
    {
        foreach (var item in items)
        {
            text.Append(' ', depth * 4);
            if (item.IsSeparator)
            {
                text.Append("---\n");
                continue;
            }
            if (!item.Enabled)
            {
                text.Append("(disabled) ");
            }
            if (item.Checked is { } isChecked)
            {
                text.Append(isChecked ? "[x] " : "[ ] ");
            }
            text.Append(item.Text);
            if (item.Children.Count > 0)
            {
                text.Append(" >\n");
                Render(item.Children, depth + 1, text);
            }
            else
            {
                text.Append('\n');
            }
        }
    }
}
