# Windows edition, part 1: skeleton and core port: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A `windows/` .NET solution whose `Miploo.Core` library is a tested C# port of `Sources/ScreenPetCore`, built and tested on Windows in CI.

**Architecture:** One class library with no UI dependency, ported unit by unit in dependency order; each unit's XCTest file becomes an xUnit file with the same test names and assertions. Platform calls (recycle bin, change signal, clock, random) sit behind interfaces.

**Tech Stack:** .NET SDK 11.0.100, C#, xUnit, SkiaSharp (image codec only), GitHub Actions `windows-latest`.

**Spec:** `docs/superpowers/specs/2026-12-08-windows-edition-design.md`

**Porting inventory (read the sections your task names):** `.superpowers/sdd/2026-12-08-windows-edition/inventory.md`. It lists every core file's public surface, dependencies, on-disk formats and the traps (section 6). The Swift source and the Swift test file are the requirements; the inventory is the map.

## Global Constraints

- Work only under `windows/` and `.github/workflows/windows.yml`. Do not touch `Sources/`, `Tests/`, `scripts/`, `docs/app-store/`, `dist/`.
- Namespace `Miploo.Core`; test project `Miploo.Core.Tests` with `InternalsVisibleTo`.
- Same constants, same strings, same on-disk JSON keys as the Swift code. Copy text verbatim (prompts, lines, UI strings); placeholders `%d` / `%@` become `{0}`, `{1}`.
- Every Swift test is ported with the same name (PascalCase) and the same assertions. A test that cannot be ported is listed in the task report with the reason; it is never silently dropped.
- Random numbers go through `IRandomSource` (`NextDouble(min, max)` closed range, `NextDoubleBelow(total)`, `NextBool()`, `NextIndex(count)`); tests use `SplitMix64`. Seed-specific outcome asserts become property checks; the order of draws stays the Swift order.
- The core keeps the Mac coordinate convention (x = pet centre, heights above the floor, y up in `BubbleLayout`).
- Mutable Swift structs with `mutating` methods become classes unless value equality is asserted by tests (then records/structs).
- Tests must pass on macOS (`dotnet test windows/Miploo.sln`) and on Windows (CI). No test may write outside its own temporary directory; never touch `~/Library/Application Support/ScreenPet` or `%LOCALAPPDATA%\Miploo`.
- Fixtures and resources are linked from their existing paths (`Tests/ScreenPetCoreTests/Fixtures`, `Sources/ScreenPet/Resources`), not copied.
- ICU stays enabled (no `InvariantGlobalization`). Nullable enabled, warnings as errors.
- Implementers do not commit, push or create issues; the controller does.

## Review Focus

- Turkish casing: names and `isTurkish` checks must behave the same under a `tr-TR` and an `en-US` process culture (run the name tests under both).
- Grapheme counting: a name or line with combining marks or emoji counts as the Swift `count` does (`StringInfo`).
- Windows file semantics: a locked or open file blocks delete/rename; store and library tests must close every handle before moving folders.
- JSON: files written by the Mac app (`"key" : value`, whole doubles without a fraction, literal UTF-8) must load; unknown action keys are skipped.
- Non-finite and zero inputs (`dt` of 0, infinite durations, empty frame lists) follow the Swift guards.

---

### Task 1: Solution skeleton and CI

**Files:** Create `windows/Miploo.sln`, `windows/Directory.Build.props`, `windows/src/Miploo.Core/Miploo.Core.csproj`, `windows/tests/Miploo.Core.Tests/Miploo.Core.Tests.csproj`, `windows/.gitignore`, `windows/README.md`, `.github/workflows/windows.yml`.

**Interfaces:** Produces `Miploo.Core.IRandomSource`, `Miploo.Core.SystemRandomSource`, and in the test project `SplitMix64 : IRandomSource` (port of the Swift one in `BehaviorEngineTests.swift`, same state update and output mix).

- [ ] Create the solution with the two projects; target framework = newest supported by the installed SDK; nullable, warnings as errors, `InternalsVisibleTo("Miploo.Core.Tests")`.
- [ ] Add `IRandomSource`, `SystemRandomSource`, `SplitMix64` and tests: `SplitMix64` with seed 1 gives the same first three 64-bit values as the Swift implementation (compute them by reading the Swift code); ranges respected over 10,000 draws.
- [ ] Workflow: on push and pull request touching `windows/**`; job on `windows-latest` and `macos-latest`: setup-dotnet with the SDK version, `dotnet test windows/Miploo.sln -c Release`.
- [ ] Run `dotnet test windows/Miploo.sln`; expected: all pass.

### Task 2: U1 primitives and the image type

Inventory: section 1 "Primitives", `PresenceRules`, `DragRules`, `SpawnLayout`, `SingleInstanceRule`, `WindowFit`; section 6.

**Files:** `windows/src/Miploo.Core/` one file per Swift file; tests mirrored in `windows/tests/Miploo.Core.Tests/`.

**Interfaces:** Produces `PetAction` (+ extension members `GridOrder`, `ExpectedFrameCount`, `DefaultFps`, `Loops`, `IsReactive`, `RawValue`/`TryParse`), `ActionTiming`, `DayPart`, `PixelRect`, `RgbaImage` (straight alpha, top-left origin; `Load(path)`, `WritePng(path)`, `PngData()`, `Pixel`, `SetPixel`, `Cropped`, `OpaqueBounds`, `FlippedHorizontally`), `ImageError`, `PresenceRules`, `DragRules`, `SpawnLayout`, `SingleInstanceRule`, `WindowFit`.

- [ ] Port the 8 test files (50 tests), run them, see them fail to compile.
- [ ] Port the sources; image codec with SkiaSharp (decode to unpremultiplied RGBA8888; PNG encode).
- [ ] `dotnet test`; expected: 50 new tests pass.

### Task 3: U2 localization and prompts

Inventory: section 1 "Localization and text" (AppLanguage, L10n, L10n+Tour, LocalizedText, Prompts).

**Interfaces:** Produces `AppLanguage`, `L10n.Key`, `L10n.TourKey`, `L10n.String(key, language)`, `L10n.Format(key, language, args)`, `L10n.IsTurkish(code)`, `LocalizedText`, `Prompts.Grid`, `Prompts.Full(action)`, `Prompts.FollowUp(action)`, `Prompts.MenuPrompt(...)`.

- [ ] Port AppLanguageTests, L10nTests, PromptsTests; TourTextTests and ProductNameTests are ported as far as they do not need the font set or Swift sources (the font-set tests move to Task 8; say which).
- [ ] Port the sources with the three Windows wordings from the spec (Recycle Bin, no Option hint, tray wording) and note each changed string in the report.
- [ ] `dotnet test`.

### Task 4: U3 sprite-sheet pipeline

Inventory: section 1 "Image pipeline". Fixtures: `sample-walk.png`, `sample-grid8.png`.

**Interfaces:** Produces `KeyingOptions`, `ChromaKey.RemoveBackground`, `FrameSlicer`, `ProcessedSheet`, `SpriteSheetError`, `SpriteSheetProcessor`, `GridRow`, `GridSheetProcessor`, `ScaleEstimator`, `FrameCountNotice`, `ContactSheet`.

- [ ] Port the 7 test files (50 tests); then the sources; `dotnet test`.

### Task 5: U4 pet folder store and grid save

Inventory: section 1 "Library and storage" (FileLock, PetFingerprint, PetStore), GridImporter; section 3.

**Interfaces:** Produces `FileLock.WithExclusiveLock`, `PetFingerprint`, `ActionManifest`, `PetManifest`, `PetStore`, `PetStoreError`, `IChangeSignal`, `GridImporter`, `ImportedSheet`, `GridSavePreparation`.

- [ ] Port the 4 test files (51 tests); then the sources (atomic file write = temp + flush + replace; folder swap with the recovery rule from the spec); `dotnet test`.

### Task 6: U5 pet library and import-window rules

Inventory: PetName, PetLibrary, PetLibrary+AddIfEmpty, PetSelection, RenameSession, UnsavedChanges. No legacy migration, no tombstone, no `PetTarget` (tests for those are listed as not ported).

**Interfaces:** Produces `PetRecord`, `PetLibrary` (constructor takes root, `IRecycleBin`, `IChangeSignal`, lock timeout), `PetLibraryError`, `PetName`, `PetNameProblem`, `PetSelection`, `RenameSession`, `UnsavedChanges`.

- [ ] Port the test files; the POSIX-permission tests force failures through an injected file-system fault instead; then the sources; `dotnet test` under `tr-TR` and `en-US` cultures.

### Task 7: U6 behaviour engine

Inventory: section 1 "Behavior", HoverRules; section 6 on random numbers and x = centre.

**Interfaces:** Produces `Facing`, `BehaviorMode`, `EncounterPhase`, `BehaviorSnapshot` (value equality), `Routine`, `RoutineStep`, `StepLength`, `SpeedRamp`, `BehaviorEngine` (`Tick`, `SetHovered`, `Place`, `Drop`, `SetDayPart`, `SetUserAway`, `CanEncounter`, `BeginEncounter`, `EndEncounter`), `HoverRules`.

- [ ] Port the 7 test files (134 tests); then the sources; `dotnet test`.

### Task 8: U7 speech

**Interfaces:** Produces `SpeechEvent`, `SpeechObservation`, `SpeechTriggers`, `SpeechArbiter`, `SpeechLines`, `GreetingExchange`, `SpeechRules`, `SpeechSession`, `GreetingDeck`, `BubbleLayout`, and in the tests `FontCharacters.Load()` reading the cmap of `Sources/ScreenPet/Resources/PixelifySans.ttf` with SkiaSharp.

- [ ] Port the 8 test files (96 tests) plus the font-set tests deferred from Task 3; then the sources; `dotnet test`.

### Task 9: U8 encounters and the tour script

**Interfaces:** Produces `EncounterCandidate`, `EncounterRules`, `EncounterSession`, `TourStep`, `TourScript`, `TourLines`.

- [ ] Port the 5 test files (81 tests); then the sources; `dotnet test`.
