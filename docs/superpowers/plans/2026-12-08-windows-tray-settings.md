# Windows edition, part 4: tray menu, settings, live library: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The paw icon by the clock opens the Mac menu's items in the same order, every choice takes effect at once and is remembered, and pets appear, change and disappear without a restart.

**Architecture:** As parts 2 and 3. A pure menu model (`Shell/TrayMenu`) is built from the library, the settings and the platform state and tested without a window; a thin view turns it into an Avalonia `NativeMenu`. Settings live in the existing `settings.json` behind one writer that raises a change event. A library watcher turns file changes into one coalesced reload that the coordinator applies as a diff.

**Tech Stack:** as parts 2 and 3.

**Spec:** `docs/superpowers/specs/2026-12-08-windows-edition-design.md` (section "App": Tray, Settings, Platform services; order of work step 5).

**Map of the Mac app:** `.superpowers/sdd/2026-12-08-windows-edition/inventory.md` sections 3 "Settings", 4.9 (menu), 4.12 (language), 4.13 (launch at login), 4.14 (library sync), 4.15 (delete to Trash). Swift reference files are named per task.

## Global Constraints

- Everything in part 2's and part 3's Global Constraints still holds (work only under `windows/` and the workflow; no rule invented in the app; pet writes only through `PetLibrary.Writing`; no P/Invoke outside `Platform/Windows`; no network; file-system failures through `FileErrors.IsFileSystem`; nullable and warnings as errors; tests headless, injected clocks, temp roots; implementers do not commit).
- `AVALONIA_TELEMETRY_OPTOUT=1` for every dotnet command; run dotnet from inside `windows/`.
- Menu texts come only from the core's `L10n` (already ported with the Windows wordings); no string is written in the app. Item order is the Mac's (inventory 4.9).
- Settings keys and defaults are the Mac's: `petSize` (`small`/`medium`/`large`, default `medium`), `isHidden` (false), `speechBubbles` (true when absent), `language` (`system`/`tr`/`en`, default `system`), `tourSeen` (false), `samplePetInstalled` (false), `selectedPetID` (none). Unknown keys in the file are kept. A failed write never stops the app.
- Nothing in this part writes outside the data root except the one "start with Windows" registry value, and tests never touch the real registry, the real clipboard of the machine running the tests, or the real Recycle Bin.
- A menu action never blocks the UI thread on disk work longer than a frame: library writes run on a background thread and report failure through the log and a disabled notice, as on the Mac.

## Review Focus

- The settings file is edited by hand, damaged, or locked by another program while the user picks a menu item: the choice still applies for this run, the file is not destroyed, and the next launch starts with sane values.
- The library changes while the menu is open or a pet is being dragged, spoken to, or greeting (a pet folder restored from the Recycle Bin, removed in Explorer, renamed by hand): no crash, the other pets keep going, the dragged pet is released cleanly.
- Every pet hidden, or the library empty or unreadable: the menu still opens, offers the way back (Show Pet / Show All Pets, Import), and says so when the list cannot be read.
- A Turkish system, an English system, and the language switched in the menu while bubbles and the menu are showing: everything follows at once; the Turkish dotted and dotless i in the menu is right.
- "Start with Windows" when the registry value points at an old or moved copy of the app, when writing is refused, and when the app runs from a zip folder that is later deleted.

---

### Task 1: Settings store

**Files:** Modify `windows/src/Miploo.App/Shell/AppSettings.cs`; create `windows/src/Miploo.App/Shell/SettingsStore.cs`; tests `windows/tests/Miploo.App.Tests/SettingsStoreTests.cs`. Reference: `Sources/ScreenPet/Settings.swift`.

**Interfaces (produces):**
- `SettingsStore(string path, LaunchOptions overrides, Action<string> warn)` with typed members `PetSize PetSize`, `bool IsHidden`, `bool SpeechBubbles`, `LanguageChoice Language` (`System`/`Turkish`/`English`), `bool TourSeen`, `bool SamplePetInstalled`, `string? SelectedPetId`; setters write the file atomically (the existing writer) and raise `event Action Changed` once per real change, on the caller's thread.
- Launch-option overrides win over the file for this run and are never written back.
- `AppLanguage EffectiveLanguage(IReadOnlyList<string> preferredUiLanguages)`.

- [ ] Tests first: defaults when the file is absent, empty, not JSON, or holds wrong types per key; unknown keys kept; a setter writes only its key; a failed write keeps the new value for this run, warns once, and leaves the old file; overrides are not persisted; `Changed` fires once per change and not for a same-value set; two rapid sets end with the last value on disk.
- [ ] Implement; replace direct `AppSettings` reads in `PetRuntime`/`SamplePet` with the store; `dotnet test`.

### Task 2: Applying settings live

**Files:** Modify `windows/src/Miploo.App/Shell/PetCoordinator.cs`, `Views/PetRuntime.cs`; tests `windows/tests/Miploo.App.Tests/LiveSettingsTests.cs`. Reference: `Sources/ScreenPet/PetCoordinator.swift` (settings observer), `PetController.swift` (size change), inventory 4.12.

- [ ] Tests first (fakes, no window): pet size change re-lays every pet at once, feet on the floor, x kept; `IsHidden` hides and shows all pets through the same visibility path as the full-screen cover (speech ends, floor freed, encounters end; a pet hidden on its own stays hidden); `SpeechBubbles` off clears a showing bubble and frees the floor at once; language change reaches the next line chosen and `L10n` for the menu; each applies within one tick of `Changed`.
- [ ] Implement by subscribing the coordinator to `SettingsStore.Changed`.

### Task 3: Library watcher and live reload

**Files:** Create `windows/src/Miploo.App/Shell/LibraryWatcher.cs`, `windows/src/Miploo.App/Shell/LibraryDiff.cs`; modify `Shell/PetCoordinator.cs`; tests `windows/tests/Miploo.App.Tests/{LibraryDiffTests.cs, LibraryWatcherTests.cs, LiveLibraryTests.cs}`. Reference: `Sources/ScreenPet/LibraryWatcher.swift`, `PetCoordinator.swift` (`reload`), inventory 4.14.

**Interfaces (produces):**
- `LibraryWatcher(string root, TimeSpan settle, Action changed)`: `FileSystemWatcher` on the root with subdirectories, filtered to `pets.json`, `pets/*/pet.json` and folder create/delete/rename under `pets/`; settle delay 0.3 s; one callback per burst, marshalled to the UI thread by the caller; survives the root or `pets/` being missing and created later; `Error` (buffer overflow) triggers a reload.
- `LibraryDiff.Between(shown, records)` → added, removed, changed (fingerprint), reordered, hidden-flag changes.
- `PetCoordinator.Reload()` applies the diff: unchanged pets are untouched (position, action, speech); a changed pet is reloaded in place; a removed pet closes through the existing close path; `EncounterRules.Keep` is called as on the Mac.

- [ ] Tests first: the diff table; the watcher with real temp folders (create, delete, rename, restore of a pet folder; a burst of 50 writes gives one callback; root missing then created); live reload cases from Review Focus (pet removed while dragged, speaking, greeting; all pets removed; index unreadable keeps the shown pets and logs once).
- [ ] Implement; the app's own writes go through the same path (no separate notification).

### Task 4: Menu model

**Files:** Create `windows/src/Miploo.App/Shell/TrayMenu.cs` (model and builder); tests `windows/tests/Miploo.App.Tests/TrayMenuTests.cs`. Reference: `Sources/ScreenPet/StatusMenu.swift` (all of it), inventory 4.9.

**Interfaces (produces):**
- `TrayMenuItem { string Text; bool Enabled; bool? Checked; bool IsSeparator; IReadOnlyList<TrayMenuItem> Children; TrayCommand? Command }` (immutable, value equality).
- `TrayCommand` cases: `OpenImport`, `CopyPrompt(PetAction? action, bool full)`, `SetSize(PetSize)`, `ToggleSpeechBubbles`, `SetLanguage(LanguageChoice)`, `TogglePet(string id)`, `ToggleHidden`, `ToggleStartWithWindows`, `ShowTour`, `SkipTour`, `Quit`.
- `TrayMenu.Build(TrayMenuState state, AppLanguage language) → IReadOnlyList<TrayMenuItem>`; `TrayMenuState` carries pet records (or "unreadable"), the default pet's imported actions, settings values, start-with-Windows state (`On`/`Off`/`Unavailable`), tour running.

- [ ] Tests first, in both languages: the exact item sequence of inventory 4.9 for one pet, two pets, a pet hidden on its own, all hidden, library unreadable (disabled notice), tour running (Skip Tour first, Show Tour disabled); Copy Prompt submenu in `GridOrder` with checks for imported actions and an explicit "(Full Prompt)" item per action instead of the Option alternate (no "Hold Option" hint); Pets section only with two or more pets or a pet hidden on its own; Hide Pet/Show Pet versus Hide All Pets/Show All Pets; Start with Windows disabled when unavailable; Import and Show Tour present but disabled until part 5 provides them (a constructor flag).
- [ ] Implement as a pure function; no Avalonia types.

### Task 5: Tray view and commands

**Files:** Create `windows/src/Miploo.App/Views/TrayView.cs`, `windows/src/Miploo.App/Shell/TrayCommands.cs`, `windows/src/Miploo.App/Platform/{IClipboardText.cs, IStartWithWindows.cs}`, Windows implementations in `Platform/Windows`; modify `App.axaml.cs`, `Views/PetRuntime.cs`; tests `windows/tests/Miploo.App.Tests/{TrayCommandsTests.cs, StartWithWindowsTests.cs, TrayViewTests.cs}`. Reference: `StatusMenu.swift` (actions, copy feedback), `LaunchAtLogin.swift`, inventory 4.13.

**Interfaces (produces):**
- `TrayCommands.Run(TrayCommand)`: settings through `SettingsStore`; `TogglePet` through `PetLibrary.Writing` on a background thread; `CopyPrompt` → `Prompts.Full/FollowUp/Grid` text to `IClipboardText`, then the tray icon shows a check mark for 1 s (generation counter for overlapping copies).
- `IStartWithWindows { StartState State { get; }  void Set(bool on); }`: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value name `Miploo`, value = the quoted path of the running exe; `On` only when the value equals the current path (a stale path reads `Off` and is replaced when turned on); refused write → `Unavailable` for the session; the registry is reached through an injected small interface so tests use a fake.
- `TrayView`: builds a `NativeMenu` from the model; rebuilt before it opens if the platform raises an opening event, and in any case on every `SettingsStore.Changed`, library reload and start-state change; left click opens the same menu as right click.

- [ ] Tests first: every command's effect with fakes; the check-mark feedback timing with a scripted clock; start with Windows state table (absent, equal, stale, refused, removed while on); the view built from a model has the same texts, checks, enabled states and nesting (headless), and a rebuild replaces rather than appends.
- [ ] Implement; smoke run on the Mac with a fresh temp `--root` and a timeout (the tray icon may not exist on the Mac's development mode: log the built menu as text once with a `--dump-menu` development option and read it).

### Task 6: Checklist update

- [ ] Extend `docs/windows/checklist.md` (in Turkish): the menu opens on left and right click; each item's effect; size change; hide and show; language switch; copy prompt and the check mark; start with Windows on, sign out and in, off; a pet folder deleted and restored in Explorer while the app runs.
