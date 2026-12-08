# Windows edition, part 5: import window and first-run tour: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** On Windows the owner can add their own pet from a sprite sheet, rename and delete pets, and a new user is walked through the app by the sample pet, as on the Mac.

**Architecture:** As parts 2–4. The Mac's three observable models (`ImportModel`, `GridImportModel`, `PetLibraryModel`) are ported as plain C# view-models in `Shell/Import/` that own all state and rules and are tested without a window; Avalonia views in `Views/Import/` only bind to them. The image pipeline (`ChromaKey`, `FrameSlicer`, `SpriteSheetProcessor`, `GridSheetProcessor`, `GridImporter`, `ScaleEstimator`, `FrameCountNotice`, `RenameSession`) is already in `Miploo.Core` and is used as it is. The tour is the core's `TourScript` driven by a ported `TourController`, with a hand-drawn card window.

**Tech Stack:** as parts 2–4.

**Spec:** `docs/superpowers/specs/2026-12-08-windows-edition-design.md` (section "App": Import window, tour card; order of work steps 6–7).

**Map of the Mac app:** `.superpowers/sdd/2026-12-08-windows-edition/inventory.md` sections 4.10 (import window), 4.11 (tour), 4.15 (delete to Trash), 5 (resources and strings), 6 (easy to get wrong: images, text). Swift reference files are named per task.

## Global Constraints

- Everything in the Global Constraints of parts 2–4 still holds (work only under `windows/`; no rule invented in the app; pet writes only through the core library calls the Mac uses; no P/Invoke outside `Platform/Windows`; no network; file-system failures through `FileErrors.IsFileSystem`; nullable and warnings as errors; tests headless, injected clocks and schedulers, temp roots; implementers do not commit).
- `AVALONIA_TELEMETRY_OPTOUT=1` for every dotnet command; run dotnet from inside `windows/`; verify in a private copy with a `--no-incremental` build; keep the shared tree compiling.
- No test may depend on a real timer, a sleep, or a thread having started: latches and scripted schedulers only; a real timeout is allowed only as a generous failure bound.
- All texts come from the core's `L10n` (the import and tour strings are already ported with the Windows wordings). No string is written in the app.
- Numbers are the Mac's: window 720 × 819 ideal, minimum content height 480; pet strip 54; chip thumbnail 26; drop zone minimum 420; frame tile 62; frame count stepper 1–24; preview 300 × 184; scale slider 0.30–2.00, "Suggested" shown when it differs by ≥ 0.005; ghost walk frame at 30 % opacity; at most 5 pets; tour card 172 card pixels wide at 2 px per card pixel, ink `#2C183C`, paper `#F8ECD4`, lilac `#C8B8E0`; "Copied" label for 1.5 s; guide wait 15 s.
- Images shown in the window are drawn with nearest-neighbour scaling, as the pets are.
- Image decoding, the pipeline and PNG encoding never run on the UI thread; a generation counter drops stale results; saves run under the library lock after encoding (as on the Mac).
- Nothing the user did not save is dropped without asking; the confirmation's default answer is Cancel.
- Deleting a pet sends its folder to the Recycle Bin, never deletes it permanently; tests never touch the real Recycle Bin.

## Review Focus

- A file that is not an image, a huge image (10 000 px wide), a photo with no magenta background, a sheet with 7 or 9 rows, a zero-byte file, a file locked or removed between choosing and reading: a localized reason on screen, no crash, the window still usable.
- The library changes while the window is open (pet deleted in Explorer, restored from the Recycle Bin, hidden from the tray menu, another pet saved): the strip follows, unsaved work on a removed pet is reported and not silently lost, Save says the pet is gone.
- Unsaved work and every way of leaving it (other pet, other action, New Pet, another file, drop of a file, closing the window, Quit from the tray, Windows shutting down): asked once, Cancel keeps everything.
- 125 %, 150 %, 175 % display scale and a small screen (1366 × 768): the window fits above the taskbar, nothing is clipped, tiles and previews stay sharp.
- The tour when the tray icon is hidden in the overflow area, the taskbar is on the left/top/right, bubbles are off, the user is away, or a full-screen app covers the screen: the card is visible and inside the work area, its tail points toward the taskbar edge, and the tour can always be ended.

---

### Task 1: Import view-models

**Files:** Create `windows/src/Miploo.App/Shell/Import/{PetLibraryModel.cs, ImportModel.cs, GridImportModel.cs, ImportWork.cs}`; tests `windows/tests/Miploo.App.Tests/Import/{PetLibraryModelTests.cs, ImportModelTests.cs, GridImportModelTests.cs}`. Reference: `Sources/ScreenPet/PetLibraryModel.swift`, `ImportModel.swift`, `GridImportModel.swift`, and the Swift tests for them under `Tests/`.

**Interfaces (produces):**
- `PetLibraryModel(PetLibrary library, SettingsStore settings, IImportWork work)`: pets, selected pet (persisted in `selectedPetID`), `NewPet()`, rename through the core's `RenameSession`, `Delete(id)` through `IRecycleBin`, reload on a library change, the 5-pet limit, "Pet 1" created when the library is empty on open.
- `ImportModel` / `GridImportModel`: the Mac's state machines (empty → processing → loaded/failed; frames excluded; frame-count hint re-split; scale and suggestion; save outcomes and status lines), each state change raised as `Changed`.
- `IImportWork { void Run(Action background, Action<Exception?> thenOnUi); }` so tests run both halves by hand.
- `ImageFile.Read(path) → RgbaImage` in `Platform/` through Skia (PNG, JPEG, WebP, BMP, GIF first frame), size-limited as the Mac's loader is, never on the UI thread.

- [ ] Tests first, porting every case of the Swift model tests by name, plus the Review Focus cases that need no window (bad files, library changes, stale results, save failures: failed / pet gone / library busy).
- [ ] Implement; no Avalonia types in `Shell/Import`.

### Task 2: Recycle Bin

**Files:** Create `windows/src/Miploo.App/Platform/Windows/WindowsRecycleBin.cs`; modify `Platform/{IPlatform.cs, FallbackPlatform.cs}`, `Views/PetRuntime.cs` (replace `NoRecycleBin`); tests `windows/tests/Miploo.App.Tests/RecycleBinTests.cs`. Reference: core `IRecycleBin`, `PetLibrary.Remove`, inventory 4.15.

- [ ] Tests first: the fallback moves the folder to `<data root>/.trash/<name>-<n>` (never deletes); a failure leaves the pet in the library and is reported; the Windows implementation's argument building is a pure function tested without the OS (double-null-terminated path, flags `FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_SILENT`).
- [ ] Implement with `SHFileOperationW` in `Platform/Windows` only; never fall back to a permanent delete.

### Task 3: Import window shell, pet strip, sheet section

**Files:** Create `windows/src/Miploo.App/Views/Import/{ImportWindow.cs, ImportStyle.cs, PetStripView.cs, ActionPickerView.cs, SheetSectionView.cs, OneImageBannerView.cs, Checkerboard.cs}`, `Shell/Import/{WindowFit.cs, ImportWindowController.cs}`; modify `Shell/TrayCommands.cs`/`TrayMenuSource.cs` (enable Import), `Views/PetRuntime.cs`; tests `windows/tests/Miploo.App.Tests/Import/{WindowFitTests.cs, ImportWindowTests.cs}`. Reference: `Sources/ScreenPet/ImportWindow.swift`, `Import/{ImportWindowContent, ImportStyle, PetStrip, ActionPicker, SheetSection, OneImageBanner}.swift`.

- [ ] Tests first: `WindowFit` (height for a given work area: ideal, stepped down, minimum 480 then scroll); headless view tests that the strip, picker and sheet section show what the model says in both languages and at the three sheet states; choosing a file and dropping a file both reach `ImportModel.Load(path)`; one window only (a second Open brings it forward); closing hides it and drops the models.
- [ ] Implement: `StorageProvider.OpenFilePickerAsync` with image filters; `DragDrop` on the whole window with the window-wide highlight; light and dark from the system; the window activates and shows in the taskbar (unlike pet windows).

### Task 4: Frames, size, grid sections, footer and save

**Files:** Create `windows/src/Miploo.App/Views/Import/{FramesSectionView.cs, SizeSectionView.cs, GridSectionsView.cs, FooterView.cs, AnimatedPreview.cs}`; tests `windows/tests/Miploo.App.Tests/Import/{SectionsTests.cs, AnimatedPreviewTests.cs}`. Reference: `Import/{FramesSection, SizeSection, GridSections}.swift`, footer in `ImportWindowContent.swift`.

- [ ] Tests first: tile click toggles exclusion and the "K of N" text; the stepper re-splits; the slider range, the suggestion button rule and the walk case ("use Pet Size in the menu"); grid review tiles show kept counts or "Won't be saved"; every footer status line and save error from the model appears with its text; `AnimatedPreview` frame choice is a pure function of time and the action's timing (the core's `ActionTiming`), tested with a scripted clock, and it stops when the window is hidden.
- [ ] Implement with one `DispatcherTimer` shared by all previews in the window.

### Task 5: Confirmations, live updates, quit

**Files:** Create `windows/src/Miploo.App/Views/Import/ConfirmDialog.cs`, `Shell/Import/ImportConfirmations.cs`; modify `Shell/Import/ImportWindowController.cs`, `Shell/TrayCommands.cs` (Quit asks through the controller), `Views/PetRuntime.cs`; tests `windows/tests/Miploo.App.Tests/Import/ConfirmationsTests.cs`. Reference: `Import/ImportConfirmations.swift`, the `confirm…` calls in `ImportWindow.swift` and `AppDelegate.swift` (termination).

- [ ] Tests first: every leaving path in Review Focus asks exactly once when there is unsaved work and not at all when there is none; Cancel (default, Enter and Escape) keeps everything; the destructive answer has no default key; delete asks "Delete “X”?"; a language change rebuilds the window keeping the model; library changes (through the coordinator's `LibraryChanged`) reload the strip; Windows session end does not block shutdown.
- [ ] Implement the dialog as a small modal window owned by the import window.

### Task 6: Tour controller

**Files:** Create `windows/src/Miploo.App/Shell/Tour/{TourController.cs, TourPorts.cs}`; modify `Shell/PetCoordinator*.cs` (guide hooks), `Shell/TrayCommands.cs`/`TrayMenuSource.cs` (Show Tour, Skip Tour), `Views/PetRuntime.cs`; tests `windows/tests/Miploo.App.Tests/Tour/TourControllerTests.cs`. Reference: `Sources/ScreenPet/TourController.swift`, core `TourScript`/`L10n.Tour`, inventory 4.11.

- [ ] Tests first, porting the Swift tour tests: automatic start only with an empty repaired library, `tourSeen` false and `samplePetInstalled` false; guide selection for Show Tour (first on screen, else first not hidden and shown, else the sample; Hide All Pets turned off); the script's steps advance on hover, lift and drop with the cheers; bubbles off shows only the card; while guiding the pet does not greet, welcome or speak its own lines and its bubble stays; away hides and a return re-shows; a full-screen cover pauses the tour; Skip Tour and the card's Done end it and set `tourSeen`; the 15 s guide wait.
- [ ] Implement; the Windows wording for the "look at the paw" line is the core's Windows string.

### Task 7: Tour card

**Files:** Create `windows/src/Miploo.App/Views/Tour/{TourCardWindow.cs, TourCardArt.cs, PixelCanvas.cs}`, `Shell/Tour/TourCardPlacement.cs`, `Platform/ITrayIconBounds.cs` (+ Windows implementation); tests `windows/tests/Miploo.App.Tests/Tour/{TourCardPlacementTests.cs, TourCardArtTests.cs}`. Reference: `Sources/ScreenPet/{TourCard, TourCardArt, TourCardContent}.swift`.

- [ ] Tests first: placement is a pure function of the work area, the taskbar edge, the tray icon rectangle (or unknown) and the card size: the card is inside the work area with the tail toward the taskbar edge, at the icon when known and at the tray corner otherwise, for all four edges and three scales; the art is compared pixel for pixel with fixtures exported from the Mac's `TourCardArt` (generator next to the fixtures, as for the bubbles); Copy Prompt copies the grid prompt and shows "Copied" for 1.5 s (scripted clock); Import ends the tour and opens the import window; Done and Escape end it.
- [ ] Implement: an overlay window (topmost, no taskbar entry, takes the first click without stealing focus from the user's app); `Shell_NotifyIconGetRect` only in `Platform/Windows`, with "unknown" as a normal answer.

### Task 8: Checklist update

- [ ] Extend `docs/windows/checklist.md` (in Turkish): import by picker and by drag and drop, a bad file, frames left out, size slider, the eight-row sheet, rename, delete and restore from the Recycle Bin, unsaved-work questions, the tour from a fresh folder and from the menu, the card's place with the taskbar at each edge.
