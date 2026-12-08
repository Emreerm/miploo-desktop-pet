# Windows edition, part 2: the pet on screen: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A Windows build the owner can unzip and run: the sample pet Boncuk walks along the bottom of the screen, can be petted, lifted and dropped, and the app can be quit from a tray icon.

**Architecture:** `Miploo.App` is an Avalonia desktop app with no main window. All decisions stay in `Miploo.Core`; the app adds a pure "shell logic" layer (geometry conversion, frame loading, per-pet controller) that is unit tested without a window, and thin views on top. Everything that needs Win32 sits behind `IPlatform` interfaces with a Windows implementation and a fallback used on macOS for development.

**Tech Stack:** .NET SDK 11.0.100, Avalonia 12.2.1 (`Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Fluent`), SkiaSharp (already used by the core), xUnit v3, GitHub Actions.

**Spec:** `docs/superpowers/specs/2026-12-08-windows-edition-design.md` (sections "App", "Packaging and CI", order of work step 3).

**Map of the Mac app (read the sections your task names):** `.superpowers/sdd/2026-12-08-windows-edition/inventory.md` section 4 (4.1–4.5 for this plan), section 3 "Settings", section 5, section 6 "Coordinates and units" and "Timing". The Swift app files in `Sources/ScreenPet` are the reference behaviour.

## Global Constraints

- Work only under `windows/` and `.github/workflows/windows.yml`. Do not touch `Sources/`, `Tests/`, `scripts/`, `docs/`, `dist/`.
- Projects: `windows/src/Miploo.App` (namespace `Miploo.App`, `WinExe`, assembly name `Miploo`), `windows/tests/Miploo.App.Tests`. Both join `windows/Miploo.sln`; add projects to the solution one at a time.
- No behaviour rule is written in the app: speeds, timings, thresholds and pose choices come from `Miploo.Core` (`BehaviorEngine`, `HoverRules`, `DragRules`, `SpawnLayout`, `WindowFit`, `PresenceRules`). If the app needs a rule the core lacks, port it from the Swift app into the shell-logic layer with a test.
- The core speaks Mac coordinates (x = pet centre, y up, points). The app converts in exactly one type (`ScreenSpace`), never inline.
- Units: the core's "points" are Avalonia DIPs; window positions are set in physical pixels through the monitor's scale. Snap to whole physical pixels.
- Pet windows never take focus, never appear in the taskbar or Alt-Tab, and pass clicks through outside the pet's opaque pixels.
- Data root: `%LOCALAPPDATA%\Miploo` on Windows; on macOS (development only) a folder under the system temp directory unless `--root <dir>` is given. Tests and manual runs on the Mac must always pass `--root` to a temporary directory. Never touch `~/Library/Application Support/ScreenPet`.
- Every pet write goes through `PetLibrary.Writing(...)` / `AddPetIfEmpty(...)`. `PetStore.WithCallerLocking` is not used by the app.
- One process per library: before the library is opened, the app takes a named mutex derived from the data root (`Local\Miploo-<hash of the full root path>`); a second copy exits at once. This is a storage safety rule (crash recovery runs on reads without the lock), not a convenience, and it has no environment-variable bypass. The fallback platform uses an exclusively opened lock file in the root.
- No network access, no telemetry. No P/Invoke outside `Miploo.App/Platform/Windows`.
- Nullable enabled, warnings as errors. Implementers do not commit, push or create issues.
- Tests must pass on macOS and on Windows CI. Tests never open a real window unless they use Avalonia's headless platform.

## Review Focus

- Mixed-DPI and scaled displays (125 %, 150 %): the pet must stand exactly on the taskbar edge and not blur; test `ScreenSpace` with scales 1, 1.25, 1.5, 2 and a work area that does not start at 0,0.
- Taskbar on the left, top or right, and auto-hidden taskbar: the floor is the bottom of the primary work area in every case.
- A lost mouse-up during a drag (released over another window): polling the button state ends the press, as on the Mac.
- A pet wider than the work area, an action with zero frames, a missing optional action (no `fall`, no `petted`): same fallbacks as the Mac app.
- Timer jitter and long pauses (sleep, debugger): `dt` from a monotonic clock, clamped to 0.25 s; the first tick after a pause only lays out.

---

### Task 1: App skeleton, platform seams, CI artifact

**Files:** Create `windows/src/Miploo.App/{Miploo.App.csproj, Program.cs, App.axaml, App.axaml.cs, app.manifest}`, `windows/src/Miploo.App/Platform/{IPlatform.cs, FallbackPlatform.cs}`, `windows/src/Miploo.App/Platform/Windows/WindowsPlatform.cs`, `windows/src/Miploo.App/LaunchOptions.cs`, `windows/src/Miploo.App/AppPaths.cs`, `windows/tests/Miploo.App.Tests/{Miploo.App.Tests.csproj, LaunchOptionsTests.cs, AppPathsTests.cs}`; modify `windows/Miploo.sln`, `.github/workflows/windows.yml`.

**Interfaces (produces):**
- `IPlatform { IWindowStyler Windows; IPointer Pointer; IMonotonicClock Clock; ISingleInstance SingleInstance; }`
- `ISingleInstance { IDisposable? TryAcquire(string dataRoot); }` (null when another copy holds the root)
- `IWindowStyler { void MakeOverlay(Window w); void SetClickThrough(Window w, bool passThrough); }` (overlay = tool window, no activate, layered, topmost)
- `IPointer { PixelPoint Position { get; } bool AnyButtonDown { get; } }` (global cursor in physical pixels)
- `IMonotonicClock { double Seconds { get; } }`
- `LaunchOptions.Parse(string[] args)` with `Root`, `Language`, `DemoDrop`, `DemoHover`, `Size` (others come in later plans); unknown arguments are ignored.
- `AppPaths.DataRoot(LaunchOptions, isWindows)`.

- [ ] Build hygiene from the final core review: `windows/global.json` pinning SDK 11.0.100 (roll forward latest feature), `IsAotCompatible` analysis on in `Miploo.Core` (fix or justify any warning; JSON already must not rely on reflection under trimming), a `win-arm64` publish in CI next to `win-x64`, and `L10n.SetSystemLanguages` called once at startup from the OS UI languages.
- [ ] Tests first: single instance (two acquires on the same root → second is null; different roots → both succeed; released on dispose; root spelled with different case or a trailing separator is the same root); `LaunchOptions` parsing (each option, missing value, unknown option, repeated option keeps the last); `AppPaths` (Windows → `%LOCALAPPDATA%\Miploo` from an injected environment lookup, `--root` wins, macOS without `--root` → a path under the temp directory, never under Application Support).
- [ ] App: `ShutdownMode.OnExplicitShutdown`, no main window; app manifest with per-monitor-v2 DPI awareness; `WindowsPlatform` implements the three interfaces with `SetWindowLongPtr` (`WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED`, plus `WS_EX_TRANSPARENT` toggled for click-through), `GetCursorPos`, `GetAsyncKeyState` for left/right/middle, `Stopwatch`; `FallbackPlatform` uses Avalonia where it can and does nothing for styles.
- [ ] A tray icon (`TrayIcon` + `NativeMenu`) with one item, "Quit Miploo" (text from `L10n`), that shuts the app down. The paw icon is drawn at runtime from a small embedded PNG; an `.ico` comes in the packaging plan.
- [ ] CI: keep the test job; add a job on `windows-latest` that runs `dotnet publish windows/src/Miploo.App -c Release -r win-x64 --self-contained` and uploads the folder as artifact `Miploo-windows-x64` (zip). No trimming, no AOT in this plan.
- [ ] `dotnet test windows/Miploo.sln -c Release`; `dotnet build` of the app on macOS succeeds.

### Task 2: Loading a pet for display, and screen geometry

**Files:** Create `windows/src/Miploo.App/Shell/{LoadedPet.cs, PetLoader.cs, ScreenSpace.cs, PetMetrics.cs, PetSize.cs}`; tests `windows/tests/Miploo.App.Tests/{PetLoaderTests.cs, ScreenSpaceTests.cs, PetMetricsTests.cs}`. Reference: `Sources/ScreenPet/LoadedPet.swift`, `PetView.swift`, `PetController.swift` (layout parts), inventory 4.2.

**Interfaces (produces):**
- `LoadedAction { IReadOnlyList<RgbaImage> Frames; ActionTiming Timing; double Scale; int BottomInset; PixelRect UnionOpaque; IReadOnlyList<PixelRect> OpaqueBounds; }`, `LoadedPet { string Id; IReadOnlyDictionary<PetAction, LoadedAction> Actions; double WalkContentHeight; }`
- `PetLoader.Load(PetStore readOnlyStore) → LoadedPet?` (null when `walk` is missing or unreadable; a broken optional action is skipped, as on the Mac).
- `PetSize { Small = 64, Medium = 96, Large = 128 }`; `PetMetrics.PointsPerPixel(PetSize, LoadedPet)`, `PetMetrics.FrameSize(LoadedAction, pointsPerPixel)`, `PetMetrics.HitRect(...)` (opaque bounds, alpha ≥ 128, of the current frame and facing, in core coordinates).
- `ScreenSpace(PixelRect workAreaPx, double scale)`: `FloorY`, `MinX`, `MaxX` in core points; `ToWindow(centreX, feetHeightAboveFloor, sizePoints, bottomInsetPoints) → (PixelPoint position, Size sizeDips)` snapped to physical pixels; `FromPixels(PixelPoint) → point in core coordinates`.

- [ ] Tests first, using pets written into a temp folder through `PetLibrary` and the fixture `sample-grid8.png`: loaded frame counts and timings equal the manifest; walk content height = median opaque height of walk frames; bottom inset; a pet with no `walk` → null; a corrupt optional action is skipped. `ScreenSpace`: round trips at scales 1, 1.25, 1.5, 2; work area not at the origin; the window's bottom edge minus the inset lands exactly on the work area's bottom pixel; sizes never below one physical pixel.
- [ ] Implement; `dotnet test`.

### Task 3: The pet controller (no window)

**Files:** Create `windows/src/Miploo.App/Shell/{PetController.cs, PetFrame.cs, PetTicker.cs}`; tests `windows/tests/Miploo.App.Tests/{PetControllerTests.cs, PetTickerTests.cs}`. Reference: `Sources/ScreenPet/PetController.swift`, `PetController+Reactions.swift`, `PetTicker.swift`, inventory 4.3–4.5.

**Interfaces (produces):**
- `PetFrame { PetAction Action; int FrameIndex; bool FacingLeft; PixelPoint WindowPosition; Size WindowSize; bool ClickThrough; }` (value equality): everything a view needs for one tick.
- `PetController(LoadedPet pet, PetSize size, ScreenSpace space, double startX, IRandomSource rng)`: `PetFrame Tick(double now, PixelPoint cursorPx, bool anyButtonDown)`, `PointerPressed(PixelPoint)`, `PointerMoved(PixelPoint)`, `PointerReleased(PixelPoint)`, `SetSpace(ScreenSpace)`, `SetSize(PetSize)`, `BehaviorSnapshot Snapshot`.
- `PetTicker(IMonotonicClock clock)`: 30 Hz, `dt` clamped to [0, 0.25], `Reset()` after a pause so the next tick only lays out; the timer source is injected so tests drive it by hand.

- [ ] Tests first (seeded `SplitMix64`, scripted time and cursor): a pet walks and stays inside the work area for 10 simulated minutes; frame index advances by each action's fps and loops or holds as `PetAction.Loops` says; hover for 0.4 s starts petting and it ends 0.6 s after leaving; press without movement resumes; a drag starts after 3 points of travel, the window follows the cursor keeping the grab offset, release above the floor calls drop with the right height (y flipped), release on the floor places; a lost mouse-up ends the press when `anyButtonDown` goes false; click-through is false only while the cursor is on opaque pixels or a drag is in progress; a pet wider than the work area does not tick the engine; a `dt` of 5 s moves the pet no further than 0.25 s would; missing `fall`/`petted` use the Mac's fallbacks.
- [ ] Implement by porting the Swift controller's logic; no Avalonia types except `PixelPoint`/`Size`.
- [ ] `dotnet test`.

### Task 4: Pet window and the running app

**Files:** Create `windows/src/Miploo.App/Views/{PetWindow.cs, PetView.cs}`, `windows/src/Miploo.App/Shell/{PetCoordinator.cs, SamplePet.cs, FrameBitmaps.cs}`; tests `windows/tests/Miploo.App.Tests/{PetCoordinatorTests.cs, SamplePetTests.cs, FrameBitmapsTests.cs}`; link `Sources/ScreenPet/Resources/sample-pet.webp` as an embedded resource. Reference: `Sources/ScreenPet/PetWindow.swift`, `PetCoordinator.swift`, `SamplePet.swift`.

**Interfaces (produces):**
- `FrameBitmaps.For(LoadedAction) → (IReadOnlyList<Bitmap> right, IReadOnlyList<Bitmap> left)` (both facings pre-built, premultiplied correctly; test by reading pixels back).
- `SamplePet.InstallIfLibraryEmpty(PetLibrary) → bool`: processes the embedded sheet with `GridSheetProcessor`/`GridImporter` and adds the pet named "Boncuk" through `AddPetIfEmpty`; idempotent.
- `PetCoordinator(PetLibrary, IPlatform, PetSize)`: loads every shown pet (max 5, library order), spreads start positions with `SpawnLayout`, owns one `PetTicker`, creates one `PetWindow` per pet, re-lays out on `Screens.Changed`.

- [ ] Tests first: the sample pet installs into an empty temp library with all eight actions and is not installed twice; coordinator with a fake window factory shows one controller per shown pet, skips hidden pets and pets that fail to load, and spreads start positions; bitmaps keep exact pixel colours for both facings.
- [ ] `PetWindow`: borderless, transparent background, topmost, not in taskbar, not activated on show, `IWindowStyler.MakeOverlay` on open; `PetView` draws the current bitmap with nearest-neighbour interpolation; pointer pressed/moved/released forwarded to the controller with pointer capture; each tick applies `PetFrame` (position, size, bitmap, click-through).
- [ ] `Program`: parse options, acquire the single-instance guard for the data root (exit quietly if taken), build the library at the data root, install the sample pet when the library is empty, start the coordinator, show the tray icon.
- [ ] Run on the Mac with `--root <temp dir>` and capture one screenshot of the pet window region only, to check drawing and the walk (the fallback platform cannot pass clicks through; that is checked on Windows by the owner).
- [ ] `dotnet test`; CI artifact contains `Miploo.exe` and the SkiaSharp native library for win-x64.

### Task 5: First try-out notes for the owner

**Files:** Create `docs/windows/checklist.md` (the one exception to "only under windows/": this file is the deliverable of this task), update `windows/README.md`.

- [ ] Write, in Turkish, how to download the CI artifact, unblock and run it (SmartScreen note for an unsigned exe), where the data folder is, how to quit; then a numbered checklist for this build only: pet visible above the taskbar, square pixels at 100/125/150 % scaling, clicks pass through beside the pet, the pet never takes focus and is absent from Alt-Tab and the taskbar, petting, lift and drop, quitting from the tray, second monitor, taskbar on another edge. Each item says what "wrong" looks like so a report is useful.
