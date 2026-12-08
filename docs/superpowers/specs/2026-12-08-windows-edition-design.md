# Miploo for Windows: design

Date: 2026-12-08. Status: waiting for the owner's approval.

## Intent

Miploo is on its way to the Mac App Store. The owner wants the same app on Windows, published in the Microsoft
Store (free app, individual developer account, free registration). A Windows user should get what a Mac user gets:
their own pixel-art pet walking along the bottom of the screen, made from one ChatGPT image.

## Goals

- Feature parity with the Mac store edition 1.0: pets walk, sit, nap and sprint; hover petting; lift and drop;
  speech bubbles; two pets greeting each other; sleeping while the user is away; time-of-day behaviour; up to five
  pets; import window with frame checks; Copy Prompt; pet size; English and Turkish; start with Windows; first-run
  tour with the sample pet Boncuk.
- Same behaviour rules as the Mac app (same constants, same routines, same lines), proven by the ported tests.
- A package the Microsoft Store accepts (MSIX), built automatically, plus a plain zip for trying it on a PC.

## Non-goals

- No command line tool on Windows (`screenpet-cli` stays Mac only).
- No sharing of code between the Swift and C# cores; they are two copies kept equal by tests.
- No sync of pets between Mac and Windows. The pet folder format stays the same, so a folder copied by hand works.
- No migration of the Mac's pre-library layout and no tombstone file: Windows has no old versions.
- No changes to the Mac app.

## Anti-goals

- A Windows app that behaves visibly differently from the Mac one (different speeds, timings or lines).
- Stealing keyboard focus, showing in Alt-Tab or the taskbar, or blocking clicks on what is under the pet.
- Any network request, account or data collection.

## Constraints

- Development happens on a Mac with no Windows and no virtual machine. Everything Windows-only can be built and
  unit tested in CI (GitHub Actions `windows-latest`), but only the owner can try it on a real Windows PC.
- .NET SDK 11.0.100 is installed on the Mac (Homebrew). Visible name Miploo; internal identifiers may differ.
- Repo rules stay: an issue and a commit per change, no secrets or certificates in the repo.

## Approaches considered

1. **Swift on Windows, reusing `ScreenPetCore`.** No second core, but the whole interface would be raw Win32 from
   Swift, tooling is immature and nothing could be run on the Mac. Rejected: slower and riskier, not easier.
2. **C# with WPF.** Most native, simplest Store packaging. Nothing of the interface runs on the Mac, so every
   window would be written blind. Rejected for that reason.
3. **C# with Avalonia (chosen).** The import window, tour card and bubble drawing can be opened and checked on the
   Mac; Avalonia has transparent windows and a tray icon with a menu; it draws with Skia, which also gives image
   decoding and glyph outlines. The Windows-only parts (click-through, no-activate, idle time, Recycle Bin, start
   with Windows) sit behind small interfaces with Win32 implementations. Cost: the 5,300-line core and its tests are
   rewritten in C#.

The owner chose: Swift only if it is as good and easier, otherwise C#. It is not easier, so C#; Avalonia is the
controller's call for the reason above.

## Design

### Layout

```
windows/
  Miploo.sln
  src/Miploo.Core/          class library, no UI: the port of ScreenPetCore
  src/Miploo.App/           Avalonia app: tray, pet windows, bubbles, import window, tour
  tests/Miploo.Core.Tests/  xUnit port of Tests/ScreenPetCoreTests
  tests/Miploo.App.Tests/   xUnit tests for app logic that needs no window (bubble raster, layout, settings)
  packaging/                MSIX manifest and Store assets
```

Shared with the Mac app by path, not by copy, where possible: test fixtures (`Tests/ScreenPetCoreTests/Fixtures`),
`PixelifySans.ttf`, `bubble.png`, `sample-pet.webp`, the app icon source. The build links them from their current
locations so there is one copy in the repo.

### Core port (`Miploo.Core`)

Ported unit by unit in dependency order, each with its tests (counts from the inventory):

| Unit | Contents | Tests |
|---|---|---|
| U1 | actions, timing, day part, image type, presence, drag, spawn, window fit | 50 |
| U2 | languages, all UI strings, prompts | 56 |
| U3 | chroma key, slicing, sheet and grid processing, scale, contact sheet | 50 |
| U4 | file lock, fingerprint, pet folder store, grid save | 51 |
| U5 | names, pet library, selection, rename, unsaved changes | 104 |
| U6 | behaviour engine, presence, encounters, hover | 134 |
| U7 | speech events, lines, rules, session, greeting deck, bubble layout | 96 |
| U8 | encounter rules and session, tour script and lines | 81 |

Decisions:

- **Random numbers:** a small `IRandomSource` interface; production uses the system generator, tests a seeded
  SplitMix64. The order of draws is kept. Swift's exact number recipes are not reproduced, so tests that assert an
  outcome for one seed become property checks (ranges, distributions, "same seed gives same run").
- **Coordinates:** the core keeps the Mac's convention (x = pet centre, heights above the floor, y up in
  `BubbleLayout`); the app converts at one place to Windows screen coordinates (y down, device pixels).
- **Images:** SkiaSharp decodes PNG, JPEG and WebP and encodes PNG. No colour-profile conversion; a test on the two
  fixtures checks the keyed result matches the Mac's frame counts and sizes.
- **Files:** root `%LOCALAPPDATA%\Miploo`. Same `pets.json` and `pet.json` (version 1, same keys). Lock =
  exclusive `FileStream` with retry; index write = temp file, flush to disk, replace; folder swap = move old aside,
  move new in, delete old, with a recovery rule for a leftover on the next read; delete = Recycle Bin; change signal
  = file watcher. Platform calls sit behind interfaces so the tests run on macOS and Windows.
- **Text:** grapheme counts with `StringInfo`; names normalised to NFC; Turkish and invariant case folding; ICU stays
  enabled.
- **Strings changed for Windows:** "Trash" → "Recycle Bin" / "Geri Dönüşüm Kutusu"; the tour's "Look at the paw up
  top!" → wording that fits the tray; "Hold Option for the full prompt" removed (see the menu).

### App (`Miploo.App`)

- **Pet window:** borderless, transparent, topmost, not in the taskbar or Alt-Tab, never activated; nearest-neighbour
  drawing; clicks pass through outside the pet's opaque pixels (extended window styles toggled per tick from the
  cursor position). Floor = bottom of the primary monitor's work area, above the taskbar. One 30 Hz timer with time
  taken from a monotonic clock, step capped at 0.25 s.
- **Bubbles:** the Mac's bubble art and hand rasterised Pixelify Sans, ported pixel for pixel using Skia glyph paths;
  a separate always click-through window.
- **Tray:** a paw icon with the Mac menu's items in the same order. Full prompts become explicit items instead of
  Option-key alternates; the "Pets" header is a disabled item; "Launch at Login" is "Start with Windows"; "Quit
  Miploo" stays.
- **Import window, tour card:** Avalonia windows following the Mac layout and copy, light and dark.
- **Platform services (Windows implementations, fakes elsewhere):** idle time (`GetLastInputInfo`), cursor and mouse
  buttons, work area and DPI, window styles, Recycle Bin, start with Windows (Store startup task when packaged,
  registry Run key otherwise), single instance (named mutex).
- **Settings:** `settings.json` in the data root with the Mac's keys and defaults; command-line overrides and the
  Mac's `--demo-*` / `--open-import` launch options kept for checking.
- **On macOS** the app runs in a development mode for checking windows and drawing; it is not a product.

### Packaging and CI

- GitHub Actions on `windows-latest`: build, run all tests, publish self-contained x64 and arm64, produce an
  unsigned zip and an MSIX for the Store (the Store signs it). Tests also run on macOS locally.
- Store texts reuse `docs/app-store/listing.md` with Windows wording; screenshots are a later, separate job.

### Verification

- Core: the ported tests, on macOS locally and on Windows in CI.
- Windows-only behaviour: a manual checklist for the owner (`docs/windows/checklist.md`) covering click-through,
  focus, taskbar, multiple monitors and scaling, drag, bubbles, tray menu, import by picker and drag and drop,
  Recycle Bin, start with Windows, away/back, tour.

## Order of work

1. Solution skeleton and CI that builds and tests on Windows.
2. Core units U1 to U8.
3. Pet window, ticker, drawing, drag, hover: first build the owner can try on a PC.
4. Bubbles, encounters, presence.
5. Tray menu, settings, start with Windows, single instance.
6. Import window, sample pet, tour.
7. MSIX, Store texts, checklist.

## Left to the builder

Class and file names inside the projects, the Avalonia version (newest stable that supports the installed SDK),
the target framework (newest the SDK and Avalonia both support), MVVM style, how fixtures and resources are linked.

## Risks

- Nothing Windows-only can be seen before the owner runs a build; expect several rounds after step 3.
- Avalonia's tray menu may not rebuild on open on Windows; fallback is rebuilding on every state change.
- Decoded colours may differ slightly from the Mac's and move a pixel across the magenta threshold.
- Topmost tool windows do not follow the user across virtual desktops; accepted for 1.0 unless it looks wrong.
