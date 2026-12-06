# Screen Pet Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A macOS menu bar app, a CLI and a Claude Code skill that turn a user-supplied ChatGPT sprite sheet into an animated pet walking on the desktop.

**Architecture:** One Swift package with three targets. `ScreenPetCore` is a pure library (image pipeline, pet storage, prompts, behavior) with all unit tests. `screenpet-cli` and `ScreenPet` (AppKit app) are thin shells over it. No Xcode project and no resource bundles: a shell script assembles, signs and notarizes the `.app`.

**Tech Stack:** Swift (tools version 5.10, built with Swift 6.4 / Xcode 27.2), AppKit + SwiftUI, CoreGraphics/ImageIO, XCTest. No third-party dependencies.

**Spec:** `docs/superpowers/specs/2026-12-06-screen-pet-design.md` (Turkish). Prototype and fixture: `docs/prototype/`.

## Global Constraints

- macOS 14+, universal binary (arm64 + x86_64).
- No API keys, no accounts, no network calls in the app or CLI.
- Every task is one GitHub issue: open it first with `gh issue create --repo Emreerm/screen-pet-skill`, end the task with a commit whose body has `Closes #N`, then `git push`. Commit format `<type>: <description>`, ending with `Co-Authored-By: Claude Fable 5.2 <noreply@anthropic.com>`.
- Six actions with these exact raw values, frame counts, fps and looping:

  | rawValue | frames | fps | loops |
  |---|---|---|---|
  | `idle` | 6 | 5 | yes |
  | `sit` | 6 | 5 | yes |
  | `walk` | 8 | 9 | yes |
  | `run` | 8 | 12 | yes |
  | `stretch` | 8 | 8 | no |
  | `sleep` | 6 | 3 | yes |

- Only `walk` is required for the pet to appear; every other action is optional and used only when imported.
- Sprites are side view facing right; facing left is a horizontal flip at draw time.
- Frames are drawn with nearest-neighbor scaling, never smoothed.
- Background key rule (from `docs/prototype/slice_prototype.py`): a pixel is background when `min(r, b) - g >= 70` or its alpha is below 128.
- Bundle identifier `com.emreerim.ScreenPet`. App binary `ScreenPet`, CLI binary `screenpet-cli` (distinct names: the file system is case-insensitive).
- User-facing app strings exist in English and Turkish. Prompts are English only. README is English.
- Signing certificates, notary credentials and `.env` files never enter the repo.

## Review Focus

1. **Sheet without a magenta background** (white, transparent, or a photo): import reports a clear error and stores nothing. Transparent PNGs are accepted as already keyed. Tests in Task 3.
2. **Frames that touch or split** so the detected count differs from the expected count: the result says so and a frame-count hint re-splits into equal cells. Tests in Task 3, surfaced in Tasks 6 and 10.
3. **Damaged pet folder** (corrupt `pet.json`, missing frame file): load throws a typed error and the app starts with no pet instead of crashing. Tests in Task 4, handling in Task 8.
4. **Screen changes while running** (resolution change, Dock moved or resized, display unplugged): the pet is clamped back into the visible area on the next tick. Test in Task 7, wiring in Task 8.
5. **Only some actions imported**: behavior never selects an action that is not imported, including the sleep-then-stretch chain. Tests in Task 7.

---

## File Structure

```
Package.swift
Sources/ScreenPetCore/
  RGBAImage.swift            pixel buffer, PNG read/write, CGImage bridge, crop, flip
  ChromaKey.swift            background removal + edge despill
  FrameSlicer.swift          frame detection, equal-cell split, alignment
  SpriteSheetProcessor.swift pipeline entry point + errors
  PetAction.swift            the six actions and their timing table
  PetStore.swift             pet folder + manifest
  ScaleEstimator.swift       default per-action scale
  Prompts.swift              ChatGPT prompt text
  ContactSheet.swift         preview image of all frames
  BehaviorEngine.swift       movement and action state machine
  L10n.swift                 English and Turkish UI strings
Sources/screenpet-cli/main.swift
Sources/ScreenPet/
  main.swift, AppDelegate.swift
  PetWindow.swift, PetView.swift, PetController.swift
  StatusMenu.swift, Settings.swift
  ImportWindow.swift, ImportModel.swift
Tests/ScreenPetCoreTests/    one test file per Core source file, Fixtures/sample-walk.png
skill/screen-pet/SKILL.md
scripts/build-app.sh, scripts/release.sh
README.md
```

---

### Task 1: Package skeleton and RGBAImage

**Files:**
- Create: `Package.swift`, `Sources/ScreenPetCore/RGBAImage.swift`, `Sources/screenpet-cli/main.swift`, `Sources/ScreenPet/main.swift`
- Test: `Tests/ScreenPetCoreTests/RGBAImageTests.swift`, `Tests/ScreenPetCoreTests/Fixtures/sample-walk.png` (copy of `docs/prototype/sample-walk-chatgpt.png`)

**Interfaces:**
- Produces:
  ```swift
  public struct PixelRect: Equatable { public var x, y, width, height: Int }
  public struct RGBAImage: Equatable {
      public let width: Int, height: Int
      public var pixels: [UInt8]                       // RGBA8, straight (non-premultiplied) alpha, row-major
      public init(width: Int, height: Int, pixels: [UInt8])
      public init(width: Int, height: Int, fill: (UInt8, UInt8, UInt8, UInt8))
      public init(contentsOf url: URL) throws          // any ImageIO-readable file
      public func writePNG(to url: URL) throws
      public func pixel(_ x: Int, _ y: Int) -> (r: UInt8, g: UInt8, b: UInt8, a: UInt8)
      public mutating func setPixel(_ x: Int, _ y: Int, _ c: (UInt8, UInt8, UInt8, UInt8))
      public func cropped(to rect: PixelRect) -> RGBAImage
      public func opaqueBounds() -> PixelRect?         // bounds of pixels with alpha >= 128, nil if none
      public func flippedHorizontally() -> RGBAImage
      public func makeCGImage() -> CGImage?
  }
  public enum ImageError: Error, Equatable { case unreadable(String), unwritable(String) }
  ```

- [ ] **Step 1:** Open the issue "Package skeleton and RGBAImage".
- [ ] **Step 2:** Write `Package.swift`: tools version 5.10, platform `.macOS(.v14)`, library `ScreenPetCore`, executables `screenpet-cli` and `ScreenPet` depending on it, test target `ScreenPetCoreTests` with `resources: [.copy("Fixtures")]`. The two `main.swift` files only print the name for now.
- [ ] **Step 3:** Write failing tests:
  ```swift
  func testPNGRoundTripKeepsOpaqueAndTransparentPixels() throws {
      let img = RGBAImage(width: 2, height: 1, pixels: [255, 0, 255, 255,  0, 0, 0, 0])
      try img.writePNG(to: url); XCTAssertEqual(try RGBAImage(contentsOf: url), img)
  }
  func testCropAndOpaqueBounds()      // 4x4 clear image, opaque at (1,2) and (2,3) -> PixelRect(x:1,y:2,width:2,height:2)
  func testOpaqueBoundsNilWhenEmpty()
  func testFlipHorizontally()         // 2x1 [A,B] -> [B,A]
  func testUnreadableFileThrows()     // missing path -> ImageError.unreadable
  func testFixtureLoads()             // Fixtures/sample-walk.png is 2172 x 724
  ```
- [ ] **Step 4:** Run `swift test --filter RGBAImageTests`. Expected: compile failure.
- [ ] **Step 5:** Implement `RGBAImage`. Decode by drawing into an RGBA8 premultiplied `CGContext`, then un-premultiply; encode with `CGImageDestination`.
- [ ] **Step 6:** Run `swift test`. Expected: all pass. Run `swift build`. Expected: three products build.
- [ ] **Step 7:** Commit and push.

### Task 2: ChromaKey

**Files:**
- Create: `Sources/ScreenPetCore/ChromaKey.swift`
- Test: `Tests/ScreenPetCoreTests/ChromaKeyTests.swift`

**Interfaces:**
- Consumes: `RGBAImage`
- Produces:
  ```swift
  public struct KeyingOptions { public var magentaThreshold = 70; public var edgeBand = 3; public init() }
  public enum ChromaKey {
      public static func removeBackground(_ image: RGBAImage, options: KeyingOptions = .init()) -> RGBAImage
  }
  ```

- [ ] **Step 1:** Open the issue "Background removal with edge cleanup".
- [ ] **Step 2:** Write failing tests (fur = `(230,190,150,255)`, pink = `(240,170,200,255)`):
  ```swift
  func testPureMagentaBecomesTransparent()        // (255,0,255,255) -> (0,0,0,0)
  func testNearMagentaBecomesTransparent()        // (250,10,245,255) -> (0,0,0,0)
  func testFurIsUnchanged()                       // fur surrounded by fur stays (230,190,150,255)
  func testAlreadyTransparentStaysTransparent()   // (10,20,30,0) -> (0,0,0,0)
  func testEdgePinkIsPulledToFurTone() {          // row: magenta, magenta, pink, fur, fur
      XCTAssertTrue(out.pixel(2, 0) == (218, 170, 170, 255))
  }
  func testInteriorPinkIsUntouched()              // pink at the center of a 9x9 fur block inside magenta stays (240,170,200,255)
  ```
- [ ] **Step 3:** Run `swift test --filter ChromaKeyTests`. Expected: fail.
- [ ] **Step 4:** Implement in two passes, matching `docs/prototype/slice_prototype.py`:
  1. Mark background where `min(r,b) - g >= magentaThreshold` or `a < 128`; write `(0,0,0,0)`.
  2. For every kept pixel within `edgeBand` pixels (square neighborhood) of a background pixel, with `ex = max(0, min(r,b) - g)`: if `ex > 0`, set `r = min(r, g + max(0, r - b) + 8)` and `b = min(b, g)`.

  Compute the band with a distance pass or dilation, not a per-pixel 7x7 scan, so the 2172x724 fixture stays fast.
- [ ] **Step 5:** Run `swift test`. Expected: pass.
- [ ] **Step 6:** Commit and push.

### Task 3: FrameSlicer and SpriteSheetProcessor

**Files:**
- Create: `Sources/ScreenPetCore/FrameSlicer.swift`, `Sources/ScreenPetCore/SpriteSheetProcessor.swift`
- Test: `Tests/ScreenPetCoreTests/FrameSlicerTests.swift`, `Tests/ScreenPetCoreTests/SpriteSheetProcessorTests.swift`

**Interfaces:**
- Consumes: `RGBAImage`, `PixelRect`, `ChromaKey`
- Produces:
  ```swift
  public enum FrameSlicer {
      public static func detectFrames(in keyed: RGBAImage, minWidth: Int = 20) -> [PixelRect]   // full-height column runs
      public static func equalCells(in keyed: RGBAImage, count: Int) -> [PixelRect]
      public static func align(_ keyed: RGBAImage, rects: [PixelRect], padding: Int = 4) -> [RGBAImage]
  }
  public struct ProcessedSheet { public let frames: [RGBAImage]; public let detectedCount: Int; public let usedEqualSplit: Bool }
  public enum SpriteSheetError: Error, Equatable { case noBackground, noFrames }
  public enum SpriteSheetProcessor {
      public static func process(_ source: RGBAImage, frameCountHint: Int? = nil,
                                 keying: KeyingOptions = .init()) throws -> ProcessedSheet
  }
  ```

- [ ] **Step 1:** Open the issue "Frame slicing and sheet pipeline".
- [ ] **Step 2:** Write failing tests. Synthetic sheet: 100x20 magenta, fur blocks at x 5..<30 (rows 6..<20), 40..<65 (rows 10..<20), 70..<95 (rows 6..<20), and a 3-pixel-wide speck at x 34..<37.
  ```swift
  func testDetectsThreeFramesAndDropsSpeck()     // rect x/width == (5,25), (40,25), (70,25)
  func testAlignedFramesShareSizeAndBaseline()   // every frame 33 x 22; lowest opaque row is y == 17 in each; content centered horizontally
  func testEqualCellsSplitsMergedBlock()         // one 60px block, count 2 -> two frames
  func testAlignSkipsEmptyCells()                // an all-transparent rect yields no frame
  func testFixtureYieldsEightCleanFrames() {     // Fixtures/sample-walk.png
      XCTAssertEqual(sheet.frames.count, 8); XCTAssertFalse(sheet.usedEqualSplit)
      // all frames same size; width in 250...262; no opaque pixel with min(r,b)-g >= 70
  }
  func testHintMatchingDetectionKeepsDetectedFrames()   // hint 8 on fixture -> usedEqualSplit false
  func testHintDifferentFromDetectionUsesEqualSplit()   // hint 4 on fixture -> 4 frames, usedEqualSplit true, detectedCount 8
  func testOpaqueNonMagentaImageThrowsNoBackground()    // all-white 50x50
  func testAllMagentaImageThrowsNoFrames()
  func testTransparentPNGInputIsAccepted()              // synthetic sheet with clear background instead of magenta -> 3 frames
  func testFixtureProcessesQuickly()                    // under 3 seconds wall clock
  ```
- [ ] **Step 3:** Run `swift test --filter "FrameSlicerTests|SpriteSheetProcessorTests"`. Expected: fail.
- [ ] **Step 4:** Implement. `process`: key the image; throw `.noBackground` if no pixel became transparent; detect frames; if `frameCountHint` is set and differs from the detected count, use `equalCells(count: hint)`; align; throw `.noFrames` if the result is empty. `align`: crop each rect to its opaque bounds, place into a cell of `(maxWidth + 2*padding, maxHeight + 2*padding)`, horizontally centered, bottom of content at `cellHeight - padding`.
- [ ] **Step 5:** Run `swift test`. Expected: pass.
- [ ] **Step 6:** Commit and push.

### Task 4: PetAction and PetStore

**Files:**
- Create: `Sources/ScreenPetCore/PetAction.swift`, `Sources/ScreenPetCore/PetStore.swift`, `Sources/ScreenPetCore/ScaleEstimator.swift`
- Test: `Tests/ScreenPetCoreTests/PetStoreTests.swift`, `Tests/ScreenPetCoreTests/ScaleEstimatorTests.swift`

**Interfaces:**
- Consumes: `RGBAImage`
- Produces:
  ```swift
  public enum PetAction: String, CaseIterable, Codable {
      case idle, sit, walk, run, stretch, sleep
      public var expectedFrameCount: Int; public var defaultFPS: Double; public var loops: Bool   // table in Global Constraints
  }
  public struct ActionManifest: Codable, Equatable {
      public var frameCount: Int; public var excludedFrames: [Int]; public var scale: Double
      public var fps: Double; public var frameCountHint: Int?
  }
  public struct PetManifest: Codable, Equatable { public var version: Int; public var actions: [String: ActionManifest] }
  public enum PetStoreError: Error, Equatable { case corruptManifest, missingFrame(String) }
  public final class PetStore {
      public static var defaultRoot: URL            // ~/Library/Application Support/ScreenPet/pet
      public static let changedNotification = "com.emreerim.ScreenPet.petChanged"
      public init(root: URL)
      public func loadManifest() throws -> PetManifest          // empty manifest when pet.json is absent
      public func saveAction(_ action: PetAction, source: RGBAImage, frames: [RGBAImage],
                             excluded: Set<Int>, scale: Double, frameCountHint: Int?) throws
      public func loadFrames(_ action: PetAction) throws -> [RGBAImage]     // excluded frames removed
      public func loadAllFrames(_ action: PetAction) throws -> [RGBAImage]  // including excluded
      public func loadSource(_ action: PetAction) throws -> RGBAImage
      public func removeAction(_ action: PetAction) throws
      public func postChanged()                     // DistributedNotificationCenter
  }
  public enum ScaleEstimator {
      public static func suggestedScale(for action: PetAction, frames: [RGBAImage], walkFrames: [RGBAImage]?) -> Double
  }
  ```
- Layout on disk: `<root>/pet.json`, `<root>/<action>/source.png`, `<root>/<action>/frame-00.png` … `frame-NN.png`.

- [ ] **Step 1:** Open the issue "Pet storage".
- [ ] **Step 2:** Write failing tests (each uses a fresh temporary root):
  ```swift
  func testLoadManifestIsEmptyWhenNothingSaved()
  func testSaveThenLoadRoundTrip()                 // 3 frames, excluded [1] -> loadFrames returns frames 0 and 2; loadAllFrames returns 3
  func testManifestRecordsScaleFpsAndHint()        // fps == action.defaultFPS, scale 1.2, hint 8
  func testSavingAgainReplacesOldFrames()          // save 5 frames then 3 -> frame-03.png and frame-04.png no longer exist
  func testCorruptManifestThrows()                 // pet.json == "not json" -> .corruptManifest
  func testMissingFrameFileThrows()                // delete frame-01.png -> .missingFrame
  func testRemoveActionDeletesFolderAndManifestEntry()
  func testSuggestedScaleIsOneForWalk()
  func testSuggestedScaleMatchesWalkHeight()       // walk frames 100px tall, sit frames 200px tall -> 100/200 * 1.15 == 0.575
  func testSuggestedScaleIsOneWithoutWalk()
  ```
- [ ] **Step 3:** Run the two test classes. Expected: fail.
- [ ] **Step 4:** Implement. `saveAction` writes into a temporary sibling folder and swaps it in, so a failed save leaves the previous action intact. `ScaleEstimator`: `walkMedianContentHeight / actionMedianContentHeight * ratio`, with ratio `idle 1.0, walk 1.0, run 0.95, stretch 0.9, sit 1.15, sleep 0.55`; content height is `opaqueBounds().height`.
- [ ] **Step 5:** Run `swift test`. Expected: pass.
- [ ] **Step 6:** Commit and push.

### Task 5: Prompts

**Files:**
- Create: `Sources/ScreenPetCore/Prompts.swift`
- Test: `Tests/ScreenPetCoreTests/PromptsTests.swift`

**Interfaces:**
- Consumes: `PetAction`
- Produces:
  ```swift
  public enum Prompts {
      public static func full(for action: PetAction) -> String       // first message in a ChatGPT chat
      public static func followUp(for action: PetAction) -> String   // later messages in the same chat
  }
  ```

- [ ] **Step 1:** Open the issue "ChatGPT prompts for six actions".
- [ ] **Step 2:** Write failing tests:
  ```swift
  func testFullPromptStatesFrameCount()      // for every action: contains "exactly \(expectedFrameCount) frames"
  func testFullPromptHasBackgroundRules()    // contains "#FF00FF" and "No ground, no shadow"
  func testFullPromptHasFidelityRules()      // contains "Do NOT make it chibi"
  func testEachActionHasItsOwnSection()      // six full prompts are pairwise different
  func testFollowUpIsShortAndKeepsCharacter()// contains "Same character", frame count, and is under 900 characters
  func testStretchIsNotALoop()               // stretch prompt contains "played once"; walk prompt contains "seamless loop"
  ```
- [ ] **Step 3:** Run `swift test --filter PromptsTests`. Expected: fail.
- [ ] **Step 4:** Implement. The full prompt is `docs/prototype/prompt-walk-v2.txt` with its `ANIMATION` section replaced per action, `exactly 8 frames` replaced by the action's count, and these two lines added:
  - under LAYOUT: `- The row of frames spans the full width of the image; draw the character as large as possible while keeping clear gaps between frames.`
  - under CHARACTER: `- Every body part is fully drawn in every frame: no missing, faded, smeared, or merged limbs.`

  ANIMATION sections (exact copy; `N` is the frame count):
  ```text
  WALK CYCLE
  - Strict side view, the animal walks toward the RIGHT with a natural, realistic gait for its species.
  - N frames forming one seamless loop: the last frame flows back into the first.
  - Legs clearly alternate from frame to frame; the tail and head move slightly.

  RUN CYCLE
  - Strict side view, the animal runs toward the RIGHT at full speed with the natural gallop of its species.
  - N frames forming one seamless loop: the last frame flows back into the first.
  - Show both the fully stretched phase and the gathered phase, with the body rising and falling.

  IDLE
  - Strict side view facing RIGHT, standing still on all four legs.
  - N frames forming one seamless loop: gentle breathing, one blink, one small ear or tail movement.
  - The paws stay planted in exactly the same place in every frame.

  SIT
  - Strict side view facing RIGHT, sitting upright on its haunches with the front legs straight.
  - N frames forming one seamless loop: gentle breathing, one blink, one flick of the tail tip.
  - The body stays in exactly the same place in every frame.

  STRETCH
  - Strict side view facing RIGHT. This animation is played once, it is not a loop.
  - N frames: neutral standing pose, front body lowers into a deep stretch with the front legs extended forward and the rear raised, hold, a yawn, then back up to the neutral standing pose.
  - The first and last frames are the same neutral standing pose.

  SLEEP
  - Strict side view facing RIGHT, lying down asleep in the natural sleeping pose of its species, eyes closed.
  - N frames forming one seamless loop: slow breathing with the body gently rising and falling, one small ear twitch.
  - No "Zzz", no symbols, no effects.
  ```
  Follow-up prompt: `Same character, same art style, same character size, same magenta background and the same layout rules as before. Create a new sprite sheet: one single horizontal row of exactly N frames.` followed by the action's ANIMATION section.
- [ ] **Step 5:** Run `swift test`. Expected: pass.
- [ ] **Step 6:** Commit and push.

### Task 6: Command-line tool

**Files:**
- Modify: `Sources/screenpet-cli/main.swift`
- Create: `Sources/ScreenPetCore/ContactSheet.swift`
- Test: `Tests/ScreenPetCoreTests/ContactSheetTests.swift`, `Tests/ScreenPetCoreTests/CLITests.swift`

**Interfaces:**
- Consumes: `SpriteSheetProcessor`, `PetStore`, `ScaleEstimator`, `Prompts`, `PetAction`
- Produces:
  ```swift
  public enum ContactSheet {   // frames left to right on a dark (30,32,40) background, 8px gutters, for a human or Claude to inspect
      public static func render(_ frames: [RGBAImage], excluded: Set<Int> = []) -> RGBAImage   // excluded frames drawn at 25% opacity
  }
  ```
  Commands (exit code 0 on success, 1 on error with a one-line message on stderr; `--root <dir>` overrides the pet folder on every command):
  ```text
  screenpet-cli import <image> --action <name> [--frames N] [--exclude 2,7] [--scale S] [--preview out.png]
  screenpet-cli exclude --action <name> --frames 2,7 [--preview out.png]     # re-select without re-importing; frames are 1-based
  screenpet-cli prompt <name> [--follow-up]
  screenpet-cli status                                                         # JSON: {"actions": {"walk": {"frames": 8, "excluded": [7], "scale": 1.0}}}
  screenpet-cli remove --action <name>
  ```
  `import` prints one JSON line: `{"action":"walk","frames":8,"detected":8,"expected":8,"usedEqualSplit":false,"scale":1.0}`. Every mutating command calls `postChanged()`.

- [ ] **Step 1:** Open the issue "Command-line tool".
- [ ] **Step 2:** Write failing tests. `CLITests` run the built binary (`.build/debug/screenpet-cli`) with `Process` against a temporary `--root`:
  ```swift
  func testImportFixtureStoresEightFrames()        // exit 0; status shows walk with 8 frames
  func testImportWithExcludeDropsFrameSeven()      // --exclude 7 -> PetStore(root).loadFrames(.walk).count == 7
  func testImportWritesPreview()                   // --preview path exists and is a readable image
  func testImportReportsCountMismatch()            // --action idle on the 8-frame fixture -> JSON has detected 8, expected 6
  func testImportNonSheetFails()                   // all-white PNG -> exit 1, stderr mentions "magenta"; nothing stored
  func testUnknownActionFails()                    // --action dance -> exit 1
  func testExcludeUpdatesWithoutReimport()
  func testPromptPrintsFullAndFollowUp()
  func testContactSheetWidth()                     // 3 frames of 10x10 -> width 3*10 + 4*8, height 10 + 2*8
  ```
- [ ] **Step 3:** Run `swift build && swift test --filter "CLITests|ContactSheetTests"`. Expected: fail.
- [ ] **Step 4:** Implement. Hand-written argument parsing (no dependency). Default scale is `ScaleEstimator.suggestedScale` unless `--scale` is given. Keep `main.swift` under 250 lines; split a `CLI` enum into its own file if it grows.
- [ ] **Step 5:** Run `swift test`. Expected: pass.
- [ ] **Step 6:** Commit and push.

### Task 7: BehaviorEngine

**Files:**
- Create: `Sources/ScreenPetCore/BehaviorEngine.swift`
- Test: `Tests/ScreenPetCoreTests/BehaviorEngineTests.swift`

**Interfaces:**
- Consumes: `PetAction`
- Produces:
  ```swift
  public enum Facing { case left, right }
  public struct ActionTiming: Equatable { public var frameCount: Int; public var fps: Double; public init(frameCount: Int, fps: Double) }
  public struct BehaviorSnapshot: Equatable {
      public var action: PetAction; public var facing: Facing; public var x: Double; public var elapsedInAction: TimeInterval
  }
  public struct BehaviorEngine<R: RandomNumberGenerator> {
      public init(actions: [PetAction: ActionTiming], startX: Double, rng: R)   // precondition: actions contains .walk
      public private(set) var snapshot: BehaviorSnapshot
      public mutating func tick(dt: TimeInterval, minX: Double, maxX: Double)
      public mutating func place(x: Double)             // after a drag: keep x, restart with idle if available, else walk
  }
  public func frameIndex(elapsed: TimeInterval, timing: ActionTiming, loops: Bool) -> Int   // clamps to last frame when not looping
  ```
- Fixed values:
  - Speed: walk 40 pt/s, run 110 pt/s.
  - Duration, uniform random seconds: walk 4–10, run 2–4, idle 3–8, sit 6–15, sleep 20–60; stretch lasts `frameCount / fps`.
  - Next action after walk, run, idle or stretch, weighted among imported actions: walk 45, idle 25, sit 15, run 10, stretch 5. The action just finished is not picked again unless it is the only one.
  - After sit: sleep with probability 0.4 when imported, otherwise the weighted pick.
  - After sleep: stretch when imported, else idle when imported, else walk.
  - Walk and run reverse facing on reaching `minX` or `maxX`. A new walk or run picks a random facing.

- [ ] **Step 1:** Open the issue "Pet behavior engine".
- [ ] **Step 2:** Write failing tests with a seeded SplitMix64 generator defined in the test file:
  ```swift
  func testWalkOnlyNeverLeavesWalk()            // 2,000 ticks of 0.1s: action always .walk
  func testWalkMovesFortyPointsPerSecond()      // facing right, tick 0.5 -> x increases by 20
  func testReversesAtEdges()                    // x reaches maxX -> facing .left; x never outside minX...maxX over 5,000 ticks
  func testOnlyImportedActionsAreChosen()       // actions [walk, sit]: over 20,000 ticks the set of seen actions is a subset of [walk, sit]
  func testSleepOnlyFollowsSit()                // all six actions: every transition into .sleep comes from .sit
  func testStretchFollowsSleepWhenImported()    // every transition out of .sleep goes to .stretch
  func testSleepFallsBackWithoutStretch()       // actions [walk, sit, sleep]: after sleep comes walk
  func testStretchLastsOnePlaythrough()         // 8 frames at 8 fps -> leaves stretch after 1.0s, not before
  func testShrunkBoundsClampPosition()          // x 900, then tick with maxX 500 -> x <= 500
  func testPlaceRestartsAtGivenX()
  func testFrameIndexLoopsAndClamps()           // loops: elapsed 1.0 at 8fps/8 frames -> 0; not looping: elapsed 5.0 -> 7
  ```
- [ ] **Step 3:** Run `swift test --filter BehaviorEngineTests`. Expected: fail.
- [ ] **Step 4:** Implement as a value type with no timers and no AppKit.
- [ ] **Step 5:** Run `swift test`. Expected: pass.
- [ ] **Step 6:** Commit and push.

### Task 8: Pet window

**Files:**
- Create: `Sources/ScreenPet/AppDelegate.swift`, `PetWindow.swift`, `PetView.swift`, `PetController.swift`, `Settings.swift`
- Modify: `Sources/ScreenPet/main.swift`

**Interfaces:**
- Consumes: `PetStore`, `BehaviorEngine`, `frameIndex`, `PetAction`, `RGBAImage.makeCGImage`
- Produces:
  ```swift
  enum PetSize: String, CaseIterable { case small, medium, large; var walkHeightPoints: CGFloat }   // 64, 96, 128
  final class Settings { static let shared: Settings; var petSize: PetSize; var isHidden: Bool }    // UserDefaults-backed, posts a change notification
  final class PetController {
      init(store: PetStore)
      func reload()        // re-read the pet folder; hide the window when walk is missing or loading throws
      func start(); func stop()
  }
  ```

- [ ] **Step 1:** Open the issue "Pet window and walking".
- [ ] **Step 2:** Implement:
  - `main.swift` starts `NSApplication` with activation policy `.accessory` (no Dock icon).
  - `PetWindow`: borderless non-activating `NSPanel`, clear background, no shadow, `level = .floating`, `collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]` (no `.fullScreenAuxiliary`, so it stays out of full-screen spaces), never key or main.
  - `PetView`: layer-backed, `magnificationFilter = .nearest`, shows one `CGImage`, flipped for `Facing.left`. Mouse-down starts a drag that moves the window; mouse-up calls `engine.place(x:)` and drops the pet back to the floor.
  - `PetController`: 30 Hz timer on the main run loop. Each tick: read `NSScreen.main?.visibleFrame`, call `engine.tick(dt:minX:maxX:)` with `maxX = visibleFrame.maxX - windowWidth`, pick the frame with `frameIndex`, size the window to `framePixels * (walkHeightPoints / walkFrameContentHeight) * action.scale`, position its bottom edge at `visibleFrame.minY`. Pause ticking while dragging and while hidden.
  - Reload on `PetStore.changedNotification` (distributed) and on settings changes. Any `PetStoreError` on load hides the pet and logs via `os.Logger`; it must not crash.
- [ ] **Step 3:** Build and verify by hand:
  ```bash
  swift build
  .build/debug/screenpet-cli import docs/prototype/sample-walk-chatgpt.png --action walk --exclude 7
  .build/debug/ScreenPet &
  ```
  Expected: the cat walks along the bottom of the screen above the Dock, turns at both edges, crisp pixels, no magenta fringe. Clicking next to the pet reaches the window underneath. Dragging and releasing drops it back to the floor. Capture a screenshot with `screencapture -x` and inspect it.
- [ ] **Step 4:** Verify failure handling: write `not json` into the pet folder's `pet.json`, run `screenpet-cli status` (expected: exit 1), start the app (expected: runs with no pet, no crash). Restore by re-importing.
- [ ] **Step 5:** Verify screen change: move the Dock to the left side while the pet walks. Expected: the pet stays inside the visible area.
- [ ] **Step 6:** Commit and push.

### Task 9: Menu bar, settings and localization

**Files:**
- Create: `Sources/ScreenPet/StatusMenu.swift`, `Sources/ScreenPetCore/L10n.swift` (in Core so it is unit-testable)
- Modify: `Sources/ScreenPet/AppDelegate.swift`, `Sources/ScreenPet/Settings.swift`
- Test: `Tests/ScreenPetCoreTests/L10nTests.swift`

**Interfaces:**
- Consumes: `Prompts`, `Settings`, `PetController`, `PetStore`
- Produces:
  ```swift
  public enum L10n {
      public enum Key: String, CaseIterable { /* one case per user-facing string */ }
      public static func string(_ key: Key, language: String = Locale.preferredLanguages.first ?? "en") -> String   // "tr…" -> Turkish, anything else -> English
  }
  ```
- Menu items, in order: Import Sprite Sheet…; Copy Prompt ▸ (six actions; a check mark on imported ones; copies `Prompts.full` when no action is imported yet, otherwise `Prompts.followUp`; holding Option always copies the full prompt); Pet Size ▸ (Small, Medium, Large); Hide Pet / Show Pet; Launch at Login (check mark); Quit Screen Pet.

- [ ] **Step 1:** Open the issue "Menu bar, settings and localization".
- [ ] **Step 2:** Write failing tests:
  ```swift
  func testEveryKeyHasEnglishAndTurkish()     // for all keys: both strings non-empty
  func testTurkishLocaleSelectsTurkish()      // language "tr-TR" differs from "en-US" for .importSpriteSheet
  func testUnknownLanguageFallsBackToEnglish()// "de-DE" == "en-US"
  ```
- [ ] **Step 3:** Run `swift test --filter L10nTests`. Expected: fail.
- [ ] **Step 4:** Implement `L10n` as an in-code table (no resource bundle), the status item (SF Symbol `pawprint.fill`), the menu, and Launch at Login through `SMAppService.mainApp` (when registration throws because the app is not running from a bundle, show the item disabled).
- [ ] **Step 5:** Run `swift test`, then run the app. Expected: the menu appears in the system language; Copy Prompt puts text on the pasteboard (`pbpaste | head -3`); changing size resizes the pet; Hide removes it and Show brings it back.
- [ ] **Step 6:** Commit and push.

### Task 10: Import window

**Files:**
- Create: `Sources/ScreenPet/ImportModel.swift`, `Sources/ScreenPet/ImportWindow.swift`
- Modify: `Sources/ScreenPet/StatusMenu.swift`, `Sources/ScreenPetCore/L10n.swift`

**Interfaces:**
- Consumes: `SpriteSheetProcessor`, `PetStore`, `ScaleEstimator`, `PetAction`, `L10n`
- Produces:
  ```swift
  @MainActor final class ImportModel: ObservableObject {
      @Published var action: PetAction; @Published var frames: [RGBAImage]; @Published var excluded: Set<Int>
      @Published var scale: Double; @Published var frameCountHint: Int?; @Published var errorMessage: String?
      @Published var detectedCount: Int
      func load(url: URL)          // runs the pipeline off the main thread
      func reprocess()             // after the frame count hint changes
      func save() throws           // PetStore.saveAction + postChanged
  }
  ```

- [ ] **Step 1:** Open the issue "Import window".
- [ ] **Step 2:** Implement a SwiftUI window hosted in an `NSWindow`:
  - Drop zone for an image file, plus a Choose File button.
  - Action picker. Changing it resets `scale` to the suggested value.
  - Frame strip: every frame as a thumbnail (nearest-neighbor); clicking toggles exclusion; excluded frames are dimmed with a strike mark.
  - When `detectedCount != action.expectedFrameCount`: a notice with both numbers and a stepper for the frame count, which re-splits into equal cells.
  - Animated preview of the kept frames at the action's fps over a checkerboard.
  - Scale slider (0.3–2.0). For actions other than walk, when walk is imported, the first walk frame is drawn at 30% opacity behind the preview, both on the same baseline, so the user can match sizes.
  - Error states with localized messages: `.noBackground` ("This image has no magenta background…"), `.noFrames`, unreadable file. On error nothing is saved.
  - Save is disabled until at least 2 frames are kept. Saving a non-walk action when walk is missing is allowed; the window says the pet appears once walk is imported.
- [ ] **Step 3:** Verify by hand: drop `docs/prototype/sample-walk-chatgpt.png`, exclude frame 7, save. Expected: the pet updates within a second. Import the same file as `idle`. Expected: mismatch notice "8 found, 6 expected". Drop a plain photo. Expected: the magenta error and nothing saved.
- [ ] **Step 4:** Run `swift test`. Expected: pass.
- [ ] **Step 5:** Commit and push.

### Task 11: Packaging, signing and release

**Files:**
- Create: `scripts/build-app.sh`, `scripts/release.sh`, `scripts/Info.plist`, `README.md`

**Interfaces:**
- Produces: `dist/ScreenPet.app` containing `Contents/MacOS/ScreenPet` and `Contents/MacOS/screenpet-cli`; `dist/ScreenPet.zip`; a GitHub release whose asset is named exactly `ScreenPet.zip` (the skill downloads `https://github.com/Emreerm/screen-pet-skill/releases/latest/download/ScreenPet.zip`).

- [ ] **Step 1:** Open the issue "Packaging, signing and release".
- [ ] **Step 2:** `scripts/build-app.sh`: `swift build -c release --arch arm64 --arch x86_64`, assemble the bundle, write `Info.plist` (`CFBundleIdentifier com.emreerim.ScreenPet`, `LSUIElement true`, `LSMinimumSystemVersion 14.0`, version from the `VERSION` environment variable, default `0.1.0`). When `SIGN_IDENTITY` is set, sign both binaries and the bundle with the hardened runtime and a timestamp; otherwise ad-hoc sign.
- [ ] **Step 3:** `scripts/release.sh <version>`: requires `SIGN_IDENTITY` and `NOTARY_PROFILE`; builds, zips with `ditto -c -k --keepParent`, submits with `xcrun notarytool submit --keychain-profile "$NOTARY_PROFILE" --wait`, staples, re-zips, then `gh release create v<version> dist/ScreenPet.zip`. The script stops on any failure and never prints credentials.
- [ ] **Step 4:** Run `scripts/build-app.sh` unsigned, then `open dist/ScreenPet.app`. Expected: pet appears, menu bar icon present, Launch at Login can be toggled, `lipo -archs dist/ScreenPet.app/Contents/MacOS/ScreenPet` prints `x86_64 arm64`.
- [ ] **Step 5 (needs the project owner):** the owner runs `security find-identity -v -p codesigning` to pick the Developer ID Application identity and `xcrun notarytool store-credentials screenpet-notary` once. Then run `SIGN_IDENTITY=… NOTARY_PROFILE=screenpet-notary scripts/release.sh 0.1.0`. Expected: `spctl -a -vv dist/ScreenPet.app` reports `accepted, source=Notarized Developer ID`.
- [ ] **Step 6:** Write `README.md` (English): what it is, a GIF or screenshot, install (download or skill), the ChatGPT flow, the six actions, building from source.
- [ ] **Step 7:** Commit and push.

### Task 12: Claude Code skill

**Files:**
- Create: `skill/screen-pet/SKILL.md`
- Modify: `README.md` (skill install section)

**Interfaces:**
- Consumes: the release asset URL from Task 11 and every `screenpet-cli` command from Task 6.

- [ ] **Step 1:** Open the issue "Claude Code skill".
- [ ] **Step 2:** Write `SKILL.md` with frontmatter `name: screen-pet` and a description that triggers on requests to turn a pet photo into a desktop pet. The body instructs Claude to, in the user's language:
  1. Check `/Applications/ScreenPet.app`. If absent, tell the user what will be installed, then download `ScreenPet.zip` from the latest release, unzip to `/Applications`, and verify with `spctl -a` before launching. Stop if verification fails.
  2. Run `screenpet-cli status` to see which actions exist.
  3. For the next action (walk first), print `screenpet-cli prompt <action>` (add `--follow-up` once any action is imported) in a copyable block, and tell the user to paste it into ChatGPT with the pet photo, in the same ChatGPT chat as earlier actions, then give back the saved image path.
  4. Run `screenpet-cli import <path> --action <action> --preview <scratch>/preview.png`, read the preview image, and check each frame for missing limbs, smears or merged frames. Report what it sees; exclude bad frames with `screenpet-cli exclude` after the user agrees. On a count mismatch, retry with `--frames N`; if that still looks wrong, ask the user to regenerate.
  5. Launch the app with `open -a ScreenPet` and offer the next action. Mention the free ChatGPT daily image limit when the user wants all six at once.
  6. Never upload the user's photo anywhere and never ask for an API key.
- [ ] **Step 3:** Install the skill locally (`cp -R skill/screen-pet ~/.claude/skills/`) and run it end to end in a fresh Claude Code session with the sample sheet. Expected: app installed or found, walk imported, frame 7 flagged as damaged, pet running.
- [ ] **Step 4:** Document installation in `README.md`.
- [ ] **Step 5:** Commit and push.
