# Windows edition, part 3: bubbles, encounters, presence: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Pets on Windows talk in pixel speech bubbles, greet each other, fall asleep while the user is away and welcome them back, follow the time of day, and stay out of the way of full-screen apps.

**Architecture:** Same split as part 2. Decisions come from `Miploo.Core` (`SpeechRules`, `SpeechTriggers`, `SpeechArbiter`, `SpeechSession`, `BubbleLayout`, `GreetingDeck`, `EncounterRules`, `EncounterSession`, `PresenceRules`, `DayPart`). The app adds pure shell logic (bubble raster, speech and encounter wiring, presence sampling) tested without a window, a bubble window that reuses the pet window's overlay machinery, and two small platform services (idle time, full-screen detection).

**Tech Stack:** as part 2 (.NET SDK 11.0.100, Avalonia 12.2.1, SkiaSharp, xUnit v3, Avalonia.Headless for read-back tests).

**Spec:** `docs/superpowers/specs/2026-12-08-windows-edition-design.md` (sections "App", order of work step 4).

**Map of the Mac app:** `.superpowers/sdd/2026-12-08-windows-edition/inventory.md` sections 4.6 (speech bubbles), 4.7 (encounters), 4.8 (idle/away and day part), section 3 "Settings" (`speechBubbles`), section 5 (font and bubble sprite), section 6. Swift reference files are named per task.

## Global Constraints

- Everything in part 2's Global Constraints still holds (work only under `windows/` and the workflow; no rule invented in the app; one conversion type for coordinates; pet writes through the library; no P/Invoke outside `Platform/Windows`; no network; nullable and warnings as errors; implementers do not commit).
- `AVALONIA_TELEMETRY_OPTOUT=1` for every dotnet command; run dotnet from inside `windows/`.
- Bubble pixels must equal the Mac's: same sprite slicing, same glyph grid (90.75 font units per font pixel, grid origin (65, −7.5) units), same fill rule (a pixel is filled when its centre is inside the outline, winding), same advances, same centring. Proven against images rendered by the Swift code.
- Resources are linked from their existing paths (`Sources/ScreenPet/Resources/bubble.png`, `PixelifySans.ttf`, `OFL.txt`), not copied; the font licence ships next to the font in the build output.
- Bubble windows are always click-through, never take focus, never appear in the taskbar or Alt-Tab, and are drawn one to one from a CPU-made bitmap (no renderer stretch), like pet windows.
- File-system failures are tested with `FileErrors.IsFileSystem`, never by exception type; tests never assert which exception type the OS picks.
- Tests never open a real window (headless only), never touch real user folders, never sleep on wall-clock time: clocks, idle time and the hour are injected.

## Review Focus

- Text that the font cannot draw, an empty line, a name with emoji or combining marks, a line at exactly 26 graphemes: the bubble either draws correctly or the line is not spoken, as on the Mac; nothing throws.
- A bubble near the left or right edge of the work area, a pet lifted to the top of the screen, a work area not at the origin, scales 1.25/1.5/1.75: the bubble stays on the work area, its tail points at the pet, and every pixel is whole.
- The user comes back after hours (idle counter wrap at 49.7 days, system sleep, clock change, midnight passing): one welcome, the right one, no burst of lines.
- A pet removed, hidden or failing in the middle of an encounter or while speaking: the other pet is released, the floor is freed, nothing is left on screen.
- A full-screen app on the primary monitor (video, game, presentation), and exclusive full screen where the query fails: pets and bubbles hide, and come back in the same place and state.

---

### Task 1: Bubble art and pixel text

**Files:** Create `windows/src/Miploo.App/Bubbles/{BubbleArt.cs, BubbleText.cs, BubbleRaster.cs, PixelFont.cs}`; tests `windows/tests/Miploo.App.Tests/{BubbleArtTests.cs, BubbleTextTests.cs, BubbleParityTests.cs}` and fixtures under `windows/tests/Miploo.App.Tests/Fixtures/bubbles/`. Reference: `Sources/ScreenPet/BubbleArt.swift`, `BubbleText.swift`, `BubbleView.swift` (drawing parts).

**Interfaces (produces):**
- `PixelFont.Load(Stream ttf) → PixelFont` with `bool CanDraw(string text)`, `int Advance(string text)` (font pixels), glyph coverage on the font's own pixel grid.
- `BubbleArt.Load(RgbaImage sprite) → BubbleArt`; `RgbaImage Compose(int bodyWidthPx, int tailX)`; metrics the layout needs (cap widths, body height, tail height, ink colour).
- `BubbleRaster.Render(string text, int tailX?, …) → RgbaImage` (bubble pixels at 1 bubble pixel = 1 image pixel) and `BubbleRaster.Scaled(image, pixelsPerBubblePixel)` with the same integer model `FrameBitmaps` uses; `BubbleRaster.SizeFor(text)` in bubble pixels (what `BubbleLayout` is given).

- [ ] Fixtures first: a small Swift program in the scratch directory compiles the unmodified `BubbleArt.swift`/`BubbleText.swift` (plus what they need) and writes PNGs for a fixed list of lines (short and 26-grapheme lines in English and Turkish with every Turkish letter, digits and punctuation used by the line pools, a name substitution, several tail positions, the pop-in half-size image) plus a text file of expected sizes and advances. Commit the PNGs and the list as test fixtures with a note on how they were produced.
- [ ] Tests: every fixture equals the C# render pixel for pixel; `CanDraw` equals the core tests' `FontCharacters` set for every character; every line in `SpeechLines`, both greeting tables and `TourLines` can be drawn and fits; an undrawable character makes `CanDraw` false and `Render` is never asked to draw it.
- [ ] Implement with SkiaSharp glyph outlines (`SKFont.GetGlyphPath` at size = units per em, the variable font's Regular instance) and a centre-in-outline test; no anti-aliasing anywhere.
- [ ] `dotnet test Miploo.sln -c Release`.

### Task 2: Speech wiring (no window)

**Files:** Create `windows/src/Miploo.App/Shell/{SpeechFloor.cs, PetSpeech.cs, BubbleFrame.cs}`; modify `Shell/PetController.cs` only to expose what speech needs (snapshot, head area, events seam); tests `windows/tests/Miploo.App.Tests/{SpeechFloorTests.cs, PetSpeechTests.cs}`. Reference: `Sources/ScreenPet/PetController+Speech.swift`, `PetCoordinator.swift` (`SpeechFloor`), `BubbleWindow.swift` (placement inputs), `Settings.swift` (`speechBubbles`).

**Interfaces (produces):**
- `SpeechFloor`: one bubble at a time across pets (wraps `SpeechArbiter`), interactive events take the floor, the tour's sticky bubble is a later plan.
- `PetSpeech(PetController, SpeechRules, …)`: per tick `BubbleFrame? Tick(now, snapshot, bool userAway, bool bubblesOn)`; `Say(text, now)` for encounters.
- `BubbleFrame { RgbaImage? Image key; PixelPoint WindowPosition; PixelSize WindowPixelSize; bool PopIn; }` with value equality; position from `BubbleLayout` over the head half of the union of the shown action's opaque areas, 2-point gap, kept inside the work area, converted by `ScreenSpace`.
- `AppSettings.SpeechBubbles` (default true when absent, the Mac's key `speechBubbles`).

- [ ] Tests first (seeded `SplitMix64`, scripted time): a petted pet speaks at once and replaces its own bubble; an ambient line appears when due and not while another pet holds the floor; while the user is away only interactive events and falling asleep speak; bubbles off → nothing is ever shown and timers do not pile up; the bubble follows the pet without bobbing; edge and scale cases from Review Focus; pop-in lasts 0.08 s, then the typed-out phases follow `SpeechSession`.
- [ ] Implement; `dotnet test`.

### Task 3: Bubble window

**Files:** Create `windows/src/Miploo.App/Views/BubbleWindow.cs`; modify `Shell/PetCoordinator.cs`, `Views/PetRuntime.cs`; tests `windows/tests/Miploo.App.Tests/{BubbleWindowTests.cs, CoordinatorSpeechTests.cs}`. Reference: `Sources/ScreenPet/BubbleWindow.swift`, `BubbleView.swift`.

- [ ] Tests first: headless read-back through the real `BubbleWindow` at scales 1, 1.25, 1.5, 1.75 (pixel size and pixels exact); the styler is asked for an always-click-through overlay; a bubble window is created lazily, reused, and hidden (not destroyed) between lines; when a pet is hidden, removed or fails, its bubble goes with it and the floor is freed.
- [ ] Implement: same overlay contract as `PetWindow` (properties before `Show`, `MakeOverlay` before `Show` and on `Opened`), `SetClickThrough(true)` once, bubble above its pet in z-order; position applied in the same pass as size where possible.
- [ ] One `--dump-frame`-style development option that writes a bubble image for a given text (`--dump-bubble "<text>" <png>`); run it and look at the PNG.

### Task 4: Encounters

**Files:** Create `windows/src/Miploo.App/Shell/Encounters.cs`; modify `Shell/PetCoordinator.cs`; tests `windows/tests/Miploo.App.Tests/EncountersTests.cs`. Reference: `Sources/ScreenPet/PetCoordinator+Encounters.swift`.

- [ ] Tests first (two and three scripted pets, seeded): two pets that come close stop, face each other, exchange one greeting from a single `GreetingDeck` with the other's name when it fits and can be drawn, then walk on; a third pet is not pulled in; a drag, a press, hiding, removal or a failure of either pet cancels the encounter and frees both; pair cooldowns hold; candidates exclude hidden, dragged, pressed and off-screen pets.
- [ ] Implement by porting the Swift coordinator extension; all rules from `EncounterRules`/`EncounterSession`.

### Task 5: Presence and time of day

**Files:** Create `windows/src/Miploo.App/Shell/PresenceMonitor.cs`, `windows/src/Miploo.App/Platform/{IIdleTime.cs}`, Windows implementation in `Platform/Windows`; modify `Shell/PetCoordinator.cs`; tests `windows/tests/Miploo.App.Tests/PresenceMonitorTests.cs`. Reference: `Sources/ScreenPet/PresenceMonitor.swift`, `PetCoordinator.swift` (welcome), inventory 4.8.

**Interfaces (produces):** `IIdleTime { double SecondsSinceLastInput { get; } }` (`GetLastInputInfo` with the 32-bit tick wrap handled; fallback returns 0); `IWallClock { DateTime Now { get; } }` injected.

- [ ] Tests first: sampled at most once a second; away after 300 s and back below 5 s (from `PresenceRules`); on away every engine goes to sleep after its current step; on back each wakes and exactly one pet says welcome back: the shown pet nearest the pointer, library order on a tie, waiting up to 2 s for a free floor; the first return in the morning uses the morning welcome once per local day; day part changes reach every engine; tick-counter wrap, a jump of hours (sleep), a clock change and midnight.
- [ ] Implement; wire `--demo-away`, `--demo-back`, `--demo-hour` launch options for checking.

### Task 6: Out of the way of full-screen apps

**Files:** Create `windows/src/Miploo.App/Platform/IFullScreenWatch.cs`, Windows implementation in `Platform/Windows`, `windows/src/Miploo.App/Shell/Visibility.cs`; modify `Shell/PetCoordinator.cs`; tests `windows/tests/Miploo.App.Tests/VisibilityTests.cs`. Reference: the Mac's panels do not show over full-screen apps (inventory 4.2).

**Interfaces (produces):** `IFullScreenWatch { bool PrimaryMonitorIsCovered { get; } }` (foreground window's rectangle covers its monitor and it is not the desktop or the shell; `SHQueryUserNotificationState` as a second signal; any failure reads as "not covered").

- [ ] Tests first (fake watch): checked at most once a second; when covered, pet and bubble windows hide and engines pause; when it ends they return in the same place and state with the clock reset (no jump, no burst of lines); an encounter in progress is cancelled cleanly.
- [ ] Implement; log one line on each change.

### Task 7: Checklist update

- [ ] Extend `docs/windows/checklist.md` (in Turkish) with the new behaviours: bubbles readable and sharp at each scale, Turkish letters, bubble stays on screen, two pets greeting (needs a second pet: say how to add one by copying a pet folder until the import window exists), away and back, full-screen video.
