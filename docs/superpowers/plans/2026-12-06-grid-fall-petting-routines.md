# Grid Sheet, Fall, Petting and Routines Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Import all of a pet's animations from one multi-row sprite sheet, add two reactive animations (fall when dropped, petted on hover), and replace single random actions with behavior routines.

**Architecture:** Everything rule-like lives in `ScreenPetCore` and is unit-tested: two new `PetAction` cases, row detection plus a grid processor layered on the existing per-row pipeline, and a `BehaviorEngine` that plays routines and owns fall/petting state. The CLI and the app only wire inputs (files, mouse position, drag release) to Core.

**Tech Stack:** Swift package (tools 5.10), macOS 14+, AppKit + SwiftUI, XCTest. No new dependencies.

**Spec:** `docs/superpowers/specs/2026-12-06-grid-sheet-and-fall-design.md` (Turkish; binding). Base design: `docs/superpowers/specs/2026-12-06-screen-pet-design.md`.

## Global Constraints

- Every constraint in `docs/superpowers/plans/2026-12-06-screen-pet.md` § Global Constraints still binds (no third-party dependencies, no resource bundles in app targets, EN/TR strings through `L10n`, no secrets, 1-based frame numbers at the CLI boundary, 0-based in Core and on disk).
- Only `walk` is required. Every other action, including `fall` and `petted`, is optional and the pet must behave sensibly without it.
- Grid row order is fixed: `walk, run, idle, sit, stretch, sleep, fall, petted`. Grid sheets have 6 frames per row.
- Grid imports store every action at scale `1.0` and never run `ScaleEstimator.suggestedScale`.
- Single-action import keeps its current behavior and frame counts (walk, run, stretch expect 8).
- Minimum kept frames (`PetStore.minimumKeptFrames` = 2) applies per action.
- Exact values: gravity `2000` pt/s²; hover dwell `0.4` s; hover linger `0.6` s; nap cooldown `120` s; fall `10` fps; petted `8` fps; routine weights stroll 35, lookAround 20, rest 20, nap 15, sprint 10.
- Do not inject mouse events, change system settings, toggle Launch at Login, write to the real pet folder (`~/Library/Application Support/ScreenPet`), `/Applications` or `~/.claude`. Do not commit full-desktop screenshots.
- Commit locally only; the controller pushes. Commit messages: `<type>: <description>`, body `Closes #<issue>`, trailer `Co-Authored-By: Claude Fable 5.2 <noreply@anthropic.com>`.

## Review Focus

1. A sheet whose rows touch or overlap vertically (no empty band): must fail with a row-count message, never save rows under the wrong action names.
2. A pet with only `walk`: routines must not freeze it, drop must still fall, hover must still stop it.
3. The mouse merely passing over the pet: no petting, no stolen clicks, click-through unchanged.
4. A manifest from before this change (six actions, non-1.0 scales, 8-frame walk): loads and behaves as before.
5. One damaged row in a grid sheet: the other actions are saved, the user is told which were skipped and why.

---

### Task 1: Fall and petted actions

**Files:**
- Modify: `Sources/ScreenPetCore/PetAction.swift`, `L10n.swift`, `Prompts.swift`, `ScaleEstimator.swift`, `BehaviorEngine.swift` (exhaustive switches only)
- Modify: `Sources/ScreenPet/StatusMenu.swift`, import window files that list actions; `Sources/screenpet-cli/*` if any switch is exhaustive
- Create: `Tests/ScreenPetCoreTests/PetActionTests.swift`; extend `L10nTests`, `PromptsTests`

**Interfaces:**
- Produces:
  - `PetAction` gains `case fall, petted`. `expectedFrameCount` 6 for both; `defaultFPS` fall 10, petted 8; `loops` true for both.
  - `PetAction.gridOrder: [PetAction]` = `[.walk, .run, .idle, .sit, .stretch, .sleep, .fall, .petted]`
  - `PetAction.gridFrameCount: Int` = 6
  - `PetAction.isReactive: Bool` — true for `fall` and `petted` (never chosen spontaneously)
  - `L10n.Key.actionFall` ("Fall" / "Düşme"), `.actionPetted` ("Petted" / "Sevilme")
  - `Prompts.full(for:)` / `followUp(for:)` cover both, using the pose text of rows 7 and 8 in `docs/prototype/prompt-grid-v2.txt`
  - `Prompts.grid: String` — the contents of `docs/prototype/prompt-grid-v2.txt`, verbatim
  - `ScaleEstimator.suggestedScale`: `fall` returns 1.0; `petted` uses the same rule as `sit`

- [ ] **Step 1: Failing tests** — `PetActionTests`: `gridOrder` equals the list above and contains every case exactly once; `gridFrameCount == 6`; `isReactive` true only for fall and petted; fps and frame counts as above. `PromptsTests`: `Prompts.grid` contains `"exactly 8 rows and 6 columns"`, `"7. FALL"`, `"8. PETTED"`, `"#FF00FF"`, and equals the file `docs/prototype/prompt-grid-v2.txt` trimmed of its trailing newline (read via `#filePath`-relative path); `full(for: .fall)` contains `"NOT running"`; `full(for: .petted)` contains `"No hand"`. `L10nTests`: both keys non-empty in `en` and `tr`.
- [ ] **Step 2: Run** `swift test --filter "PetActionTests|PromptsTests|L10nTests"` — expect compile failure / FAIL.
- [ ] **Step 3: Implement.** Fix every exhaustive switch the compiler reports. In `BehaviorEngine`, the new cases never enter the weighted pick and have no speed. The status menu's per-action prompt list and the import window's action tabs include both new actions after `sleep`.
- [ ] **Step 4: Run** `swift build` (0 warnings) and `swift test` — all pass.
- [ ] **Step 5: Commit** `feat: add fall and petted actions`.

### Task 2: Behavior routines

**Files:**
- Modify: `Sources/ScreenPetCore/BehaviorEngine.swift` (split into `BehaviorEngine.swift` + `Routine.swift` if it would pass ~250 lines)
- Modify: `Sources/ScreenPet/PetController.swift` (honor `holdsFirstFrame`)
- Modify: `Tests/ScreenPetCoreTests/BehaviorEngineTests.swift`

**Interfaces:**
- Consumes: `PetAction.isReactive` (Task 1).
- Produces:
  - `public enum Routine: CaseIterable, Sendable { case stroll, lookAround, rest, nap, sprint }`
    - `steps`: stroll = walk 4...10, idle 2...5; lookAround = idle 3...8; rest = idle 1...2, sit 6...15; nap = stretch (one playthrough), sleep 20...60, stretch (one playthrough), idle 2...4; sprint = run 2...4, idle 2...4
    - `weight`: 35, 20, 20, 15, 10 (same order as the cases)
    - `keyAction`: walk, idle, sit, sleep, run
  - `BehaviorSnapshot` gains `holdsFirstFrame: Bool` and `routine: Routine`
  - `BehaviorEngine.napCooldown: TimeInterval` = 120 (public static)
- Rules:
  - A routine is eligible when its `keyAction` has a timing; `lookAround` and `stroll` are always eligible (walk is required).
  - A step whose action has no timing is skipped, except `idle`: without an idle sprite the step still runs for its duration showing `walk` with `holdsFirstFrame == true` and no movement.
  - The same routine is not picked twice in a row when another is eligible. After a nap ends, nap is not eligible for `napCooldown` seconds of ticked time.
  - The engine starts with `stroll`. Speeds (walk 40, run 110), edge turning and `place(x:)` are unchanged. The sit→sleep 0.4 rule is removed.
- The controller shows frame index 0 when `snapshot.holdsFirstFrame`.

- [ ] **Step 1: Failing tests** (seeded RNG, as the existing tests do):
  - `testNapPlaysStretchSleepStretchIdleInOrder` — with all actions, force a nap (expose an internal `begin(_ routine:)` for tests) and assert the action sequence `stretch, sleep, stretch, idle`.
  - `testWalkOnlyPetAlternatesWalkAndHeldPause` — only walk: over 120 s of 1/30 s ticks the snapshot is always `.walk`, `holdsFirstFrame` is true for some ticks and false for others, and `x` never changes while it is true.
  - `testMissingStepIsSkipped` — no stretch: nap goes `sleep, idle`.
  - `testIneligibleRoutineNeverPicked` — no sleep sprite: over 2,000 routine changes `nap` never appears; no run sprite: `sprint` never appears.
  - `testSameRoutineNotRepeated` — all actions: over 2,000 changes no two consecutive routines are equal.
  - `testNapCooldown` — after a nap ends, no nap begins within the next 120 s of ticked time.
  - `testRoutineWeightsRoughlyHold` — over 20,000 picks with all actions, stroll is the most frequent and sprint the least.
  - `testReactiveActionsNeverChosen` — fall and petted timings present: never the snapshot action during 600 s of ticks.
  - Update or delete tests of the removed weighted single-action pick and sit→sleep rule.
- [ ] **Step 2: Run** `swift test --filter BehaviorEngineTests` — FAIL.
- [ ] **Step 3: Implement** the routine state (current routine, step index, remaining duration, time since last nap).
- [ ] **Step 4: Run** `swift build` (0 warnings), `swift test` — all pass.
- [ ] **Step 5: Commit** `feat: play behavior routines instead of single random actions`.

### Task 3: Fall and petting in the engine

**Files:**
- Modify: `Sources/ScreenPetCore/BehaviorEngine.swift` (or a new `BehaviorEngine+Reactions.swift`)
- Create: `Tests/ScreenPetCoreTests/BehaviorReactionTests.swift`

**Interfaces:**
- Consumes: Task 2's engine.
- Produces:
  - `public enum BehaviorMode: Equatable, Sendable { case routine, falling, petted }`
  - `BehaviorSnapshot` gains `mode: BehaviorMode` and `height: Double` (points above the floor, `>= 0`)
  - `public mutating func drop(x: Double, height: Double)` — `height <= 0` behaves as `place(x:)`; otherwise mode `falling`, vertical speed 0
  - `public mutating func setHovered(_ hovered: Bool)` — called before each `tick`
  - `public static var gravity: Double` 2000, `hoverDwell: TimeInterval` 0.4, `hoverLinger: TimeInterval` 0.6
  - `public static func reactionAction(_ mode: BehaviorMode, available: Set<PetAction>) -> (action: PetAction, holdsFirstFrame: Bool)` — falling: `fall`, else `idle`, else walk held; petted: `petted`, else `sit`, else `idle`, else walk held. Also used by the app while the pet is dragged.
- Rules:
  - Falling: `height` decreases under gravity each tick, no horizontal movement, `x` clamped to `minX...maxX`. On reaching 0: `height == 0`, mode `routine`, an idle pause of 1...2 s (held walk frame when there is no idle sprite), then a new routine.
  - Petting starts after `hoverDwell` seconds of continuous hover, unless the current action is `sleep` or the mode is `falling`. It ends `hoverLinger` seconds after hover turns false, followed by the same idle pause and a new routine. While petted there is no movement. `drop` during petting starts a fall.
  - `elapsedInAction` restarts at 0 when a reaction begins.

- [ ] **Step 1: Failing tests:**
  - `testDropFromThousandPointsLandsAfterOneSecond` — `drop(x: 300, height: 1000)`, tick 1/120 s: `mode == .falling` and `height > 0` at t = 0.95; `height == 0` and `mode == .routine` at t = 1.05; `x == 300` throughout.
  - `testDropWithZeroHeightDoesNotFall`.
  - `testFallUsesFallSpriteThenFallbacks` — `reactionAction(.falling, …)` for `{walk, idle, fall}` → `(.fall, false)`; `{walk, idle}` → `(.idle, false)`; `{walk}` → `(.walk, true)`.
  - `testPettedFallbackChain` — `{walk, sit, idle, petted}` → petted; without petted → sit; without sit → idle; `{walk}` → `(.walk, true)`.
  - `testPassingMouseDoesNotPet` — hovered for 0.3 s then not: mode never `.petted`.
  - `testDwellStartsPettingAndLingerEndsIt` — hovered 0.5 s → `.petted`; then not hovered: still `.petted` at +0.5 s, `.routine` at +0.7 s.
  - `testSleepingPetIsNotWoken` — while the action is sleep, 2 s of hover leaves it asleep.
  - `testNoMovementWhilePetted` — `x` constant during petting even if the routine step was walk.
  - `testDropDuringPettingFalls`.
  - `testLandingPausesBeforeNextRoutine` — after landing the action is idle (or held walk) for at least 1 s.
- [ ] **Step 2: Run** `swift test --filter BehaviorReactionTests` — FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `swift build` (0 warnings), `swift test` — all pass.
- [ ] **Step 5: Commit** `feat: add fall and petting reactions to the behavior engine`.

### Task 4: Wire fall and petting into the app

**Files:**
- Modify: `Sources/ScreenPet/PetController.swift`, `Sources/ScreenPet/AppDelegate.swift` or `main.swift` (launch arguments), `README.md` only if launch arguments are documented there
- No unit tests (AppKit wiring); verification by build, existing tests and the demo arguments below.

**Interfaces:**
- Consumes: `drop(x:height:)`, `setHovered(_:)`, `snapshot.height`, `snapshot.mode`, `reactionAction(_:available:)` (Task 3).
- Behavior:
  - Each tick, before `engine.tick`: `engine.setHovered(hitRect.contains(NSEvent.mouseLocation) && NSEvent.pressedMouseButtons == 0 && !isDragging)`.
  - Window origin y = floor y + `snapshot.height` (floor y as computed today, including `bottomInset`).
  - Drag release: `engine.drop(x: window.frame.midX, height: max(0, window bottom of content − floor y))` instead of `place(x:)`.
  - While dragging, the view keeps animating: it shows `reactionAction(.falling, available:)` frames (index 0 when held), facing unchanged, anchored so the pet does not jump under the cursor when the frame size differs.
  - Click-through, hide/show, display changes and the no-screen case keep working as today.
  - Launch arguments for verification without a mouse: `--demo-drop <points>` drops the pet from that height once after launch; `--demo-hover <seconds>` treats the pet as hovered for that long after launch. Both are ignored when no pet is loaded.

- [ ] **Step 1: Implement** the wiring above. Keep `PetController.swift` under ~300 lines; move drag/reaction code into `PetController+Reactions.swift` if needed.
- [ ] **Step 2: Verify build** — `swift build` with 0 warnings, `swift test` green.
- [ ] **Step 3: Verify live without the mouse.** Read `.superpowers/sdd/2026-12-06-screen-pet/task-8-report.md` for how the desktop pet was launched and captured against a temporary pet folder in the original plan, and do the same: import `Tests/ScreenPetCoreTests/Fixtures/sample-walk.png` as walk into a temporary root, launch with `--demo-drop 400`, capture two window-region screenshots about 0.2 s and 1.5 s after launch showing the pet in the air and then on the floor; launch with `--demo-hover 3` and capture the pet stopped. Keep screenshots in the scratch directory, not the repo. Record exactly what was and was not observed.
- [ ] **Step 4: Commit** `feat: drop the pet with gravity and pet it on hover`.

### Task 5: Grid sheet processing in Core

**Files:**
- Modify: `Sources/ScreenPetCore/FrameSlicer.swift`, `SpriteSheetProcessor.swift`
- Create: `Sources/ScreenPetCore/GridSheetProcessor.swift`, `Tests/ScreenPetCoreTests/GridSheetProcessorTests.swift`
- Create: `Tests/ScreenPetCoreTests/Fixtures/sample-grid8.png` (copy of `docs/prototype/sample-grid8-chatgpt.png`, 1536x1024, 8 rows x 6 frames)

**Interfaces:**
- Consumes: `PetAction.gridOrder`, `gridFrameCount` (Task 1); `SpriteSheetProcessor.process`, `ChromaKey.removeBackground`.
- Produces:
  - `FrameSlicer.detectRows(in keyed: RGBAImage, minHeight: Int = 20) -> [PixelRect]` — full-width bands of consecutive pixel rows that contain at least one opaque pixel, top to bottom, bands shorter than `minHeight` dropped.
  - `SpriteSheetError.rowCountMismatch(found: Int, expected: Int)`
  - `public struct GridRow: Sendable { public let action: PetAction; public let source: RGBAImage; public let result: Result<ProcessedSheet, SpriteSheetError> }`
  - `public enum GridSheetProcessor`
    - `static func rowCount(of source: RGBAImage, keying: KeyingOptions = .init()) -> Int`
    - `static func process(_ source: RGBAImage, rows: [PetAction] = PetAction.gridOrder, keying: KeyingOptions = .init()) throws -> [GridRow]`
- Rules:
  - The whole image must pass the existing background-share check (`.noBackground` otherwise).
  - `detectRows(...).count != rows.count` → throw `rowCountMismatch`; nothing is returned.
  - Each row's `source` is the original image cropped to the band, extended by up to 2 px above and below but never into a neighboring band. Each row is processed with `SpriteSheetProcessor.process(rowSource, frameCountHint: PetAction.gridFrameCount)`; a row that throws is reported in its `result`, the others still succeed.
  - `rows` must not contain duplicates (precondition).

- [ ] **Step 1: Failing tests:**
  - `testDetectRowsFindsBandsSeparatedByFivePixels` — synthetic keyed image with three opaque bands separated by 5 transparent rows → 3 rects with exact y/height, x 0, full width.
  - `testDetectRowsDropsSpecks` — a 6 px tall band is ignored.
  - `testRealGridFixtureYieldsEightRowsOfSixFrames` — `sample-grid8.png`: 8 rows in `gridOrder`, every `result` succeeds with 6 frames, `detectedCount == 6`, `usedEqualSplit == false`.
  - `testRowSourcesDoNotLeakNeighbors` — for the fixture, each row source's height is at most its band height + 4, and processing it alone gives the same frames.
  - `testWrongRowCountThrows` — a synthetic 7-row sheet with default rows → `rowCountMismatch(found: 7, expected: 8)`; the same sheet with 7 explicit rows succeeds.
  - `testOneBadRowDoesNotFailOthers` — synthetic 8-row sheet where one row contains only blobs narrower than the frame minimum width (but tall enough to count as a row) → that row's `result` is a failure, the other seven succeed.
  - `testRowCountOfSingleRowSheetIsOne` — `sample-walk.png` → 1.
  - `testPhotoIsRejected` — mostly opaque image → `.noBackground`.
- [ ] **Step 2: Run** `swift test --filter GridSheetProcessorTests` — FAIL.
- [ ] **Step 3: Implement.** Register the fixture the same way `sample-walk.png` is registered in `Package.swift`.
- [ ] **Step 4: Run** `swift build` (0 warnings), `swift test` — all pass.
- [ ] **Step 5: Commit** `feat: split multi-row sprite sheets into actions`.

### Task 6: CLI `import-sheet`

**Files:**
- Modify: `Sources/screenpet-cli/Arguments.swift`, `Commands.swift`, `main.swift`
- Modify: `Tests/ScreenPetCoreTests/CLITests.swift`

**Interfaces:**
- Consumes: `GridSheetProcessor.process`, `PetStore.saveAction`, `PetStore.keepsEnoughFrames`, `ContactSheet.render`, `Prompts.grid`.
- Produces:
  - `screenpet-cli import-sheet <image> [--rows walk,run,…] [--exclude <action>:<n,n,…>]… [--preview-dir <dir>] [--root <dir>]`
  - `screenpet-cli prompt --sheet` prints `Prompts.grid`
- Rules:
  - Output: one JSON line per row, in row order: `{"action":"walk","saved":true,"frames":6,"detected":6,"usedEqualSplit":false}` or `{"action":"fall","saved":false,"reason":"<text>"}`. `frames` counts kept frames after exclusions.
  - Every saved action is stored with scale 1.0, `frameCountHint` 6, the row's cropped image as its source, and replaces a previously stored action of the same name.
  - `--exclude` is 1-based, may repeat, one action each; an unknown action, an action not in the sheet, or an index out of range exits 1 before anything is saved.
  - A row that failed processing or would keep fewer than 2 frames is not saved (`saved:false` with the reason); other rows are still saved.
  - `--preview-dir`: writes `<action>.png` contact sheets (excluded frames marked as in `import --preview`) for every processed row, creating the directory.
  - Exit 0 when at least one action was saved; exit 1 with a message when none was, on `rowCountMismatch` (message: `found <n> rows, expected <m>; pass --rows to name them`), or on bad arguments. The change notification is posted once when anything was saved.
  - `--rows`: comma-separated action names, no duplicates, count must equal the rows found.
  - `status` output lists the new actions like any other.

- [ ] **Step 1: Failing tests** in `CLITests` (temporary `--root`, the existing process-spawning helper):
  - `testImportSheetStoresEightActions` — fixture → exit 0, 8 JSON lines all `saved:true` with `frames` 6; `status` lists 8 actions; the manifest has scale 1.0 and `frameCountHint` 6 for each.
  - `testImportSheetExcludePerAction` — `--exclude walk:5,6 --exclude fall:2` → walk `frames` 4, fall 5, manifest `excludedFrames` `[4,5]` and `[1]`.
  - `testImportSheetSkipsActionBelowTwoFrames` — `--exclude sleep:1,2,3,4,5` → sleep `saved:false`, others saved, exit 0.
  - `testImportSheetWritesPreviews` — `--preview-dir` contains 8 PNGs named by action.
  - `testImportSheetRowMismatchExitsOne` — `sample-walk.png` → exit 1, stderr contains `found 1 rows, expected 8`, nothing stored.
  - `testImportSheetRowsOverride` — a 2-row temporary sheet built in the test with `--rows walk,idle` → both saved.
  - `testImportSheetBadExcludeExitsOneBeforeSaving` — `--exclude nope:1` and `--exclude walk:9`.
  - `testPromptSheetPrintsGridPrompt`.
- [ ] **Step 2: Run** `swift test --filter CLITests` — FAIL.
- [ ] **Step 3: Implement.** Keep `Commands.swift` under ~250 lines; put the new command in `GridCommands.swift` if needed. Update the usage text.
- [ ] **Step 4: Run** `swift build` (0 warnings), `swift test` — all pass.
- [ ] **Step 5: Commit** `feat: add import-sheet command for multi-row sprite sheets`.

### Task 7: Grid import in the app window and menu

**Files:**
- Modify: `Sources/ScreenPet/ImportModel.swift`, `ImportWindow.swift`, `Sources/ScreenPet/Import/*.swift`, `StatusMenu.swift`, `Sources/ScreenPetCore/L10n.swift`, `Tests/ScreenPetCoreTests/L10nTests.swift`
- Create (if needed for size): `Sources/ScreenPet/GridImportModel.swift`

**Interfaces:**
- Consumes: `GridSheetProcessor.rowCount(of:)`, `.process`, `PetStore.saveAction`, `Prompts.grid`, Task 1 L10n keys.
- Behavior:
  - Design work uses the `frontend-design` skill first; match the existing import window's visual language (`Import/ImportStyle.swift`).
  - When a chosen or dropped image has more than one row (`rowCount > 1`), the window enters grid mode: every action tab found in the sheet shows its frames; the user toggles frames per tab exactly as today; tabs for rows that failed show the reason. The size step is hidden (grid actions are saved at 1.0).
  - One Save stores every action that keeps at least 2 frames, in a single pass, and posts one change notification. The status line names the actions saved and, separately, the ones skipped with the reason.
  - A row-count mismatch shows an error naming the rows found and expected, and saves nothing.
  - A single-row image behaves exactly as today (including the size step and walk pinned to 1.0).
  - Eight action tabs fit the window at its minimum width without truncation in English and Turkish.
  - Status menu: the first prompt item copies `Prompts.grid` (label "All Actions (One Image)" / "Tüm Hareketler (Tek Görsel)"); the per-action items follow as today and include Fall and Petted.
  - New strings exist in `en` and `tr`.

- [ ] **Step 1: Failing test** — `L10nTests` covers the new keys in both languages (extend the existing all-keys test if it already iterates `Key.allCases`).
- [ ] **Step 2: Implement** the model changes (grid state: per-action frames and exclusions, save-all) and the views.
- [ ] **Step 3: Verify** — `swift build` (0 warnings), `swift test` green. Launch with `--open-import Tests/ScreenPetCoreTests/Fixtures/sample-grid8.png` (and `--appearance dark|light`), against a temporary pet folder as earlier tasks did, and capture window-only screenshots: grid mode on the walk tab and on the fall tab, light and dark, English and Turkish. Also open `sample-walk.png` and confirm the single-row flow is unchanged. Do not click with the mouse; record what was not exercised (toggling frames, Save).
- [ ] **Step 4: Commit** `feat: import all actions from one sheet in the import window`.

### Task 8: Skill and README

**Files:**
- Modify: `skill/screen-pet/SKILL.md`, `README.md`, `assets/` only if a new window-only screenshot from Task 7 replaces the old one

**Interfaces:**
- Consumes: `import-sheet`, `prompt --sheet`, `exclude`, `status` (Task 6) — confirm exact syntax and output against the built CLI before writing.
- Behavior:
  - The skill's main path becomes: print the sheet prompt (`prompt --sheet`) → the user generates one image in ChatGPT → `import-sheet … --preview-dir <work>/previews` → Read all eight previews and check each frame → propose per-action exclusions → apply with `exclude` after the user agrees → `status`.
  - Fallback for a damaged action: the single-action prompt (`prompt <action>`, same ChatGPT chat) and `import`, as the skill does today. Row-count mismatch: explain, ask to regenerate; mention `--rows` only when the user has a sheet with a known different set of rows.
  - No shell variable is used across commands; install blocks stay fail-closed; the skill stays under ~150 lines.
  - README: the feature list and usage describe one-image import, the eight actions, falling when dropped, petting on hover and routines; CLI section documents `import-sheet` and `prompt --sheet`.

- [ ] **Step 1: Rewrite** the affected skill sections and README sections.
- [ ] **Step 2: Dry-run** the skill's CLI steps exactly as a fresh Claude would (one shell call per code block, literal paths, temporary `--root`, `.build/debug/screenpet-cli`, fixture `sample-grid8.png`): prompt, import-sheet with previews, Read the previews, one `exclude`, `status`. Record commands and output in the report.
- [ ] **Step 3: Commit** `docs: make one-image import the skill's main path`.
