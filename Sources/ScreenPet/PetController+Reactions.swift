import AppKit
import QuartzCore
import ScreenPetCore

/// `--demo-drop <points>`, `--demo-hover <seconds>` and `--demo-speech <text>`: reactions triggered once at
/// launch, so falling, petting and speech bubbles can be checked without a mouse. Ignored when no pet is loaded.
/// The demo line is said `PetController.demoSpeechDelay` after the first load, skipping probability and gap but
/// not the length limit, the one-bubble floor or the Speech Bubbles setting.
struct PetDemo {
    var dropHeight: Double?
    var hoverSeconds: TimeInterval?
    var speechText: String?

    init(dropHeight: Double? = nil, hoverSeconds: TimeInterval? = nil, speechText: String? = nil) {
        self.dropHeight = dropHeight.flatMap(Self.positive)
        self.hoverSeconds = hoverSeconds.flatMap(Self.positive)
        self.speechText = speechText
    }

    private static func positive(_ value: Double) -> Double? {
        value.isFinite && value > 0 ? value : nil
    }
}

/// Dragging, dropping and petting.
extension PetController {
    // MARK: - Pressing and dragging

    /// Mouse-down on the pet: freeze it where it is until the press ends or becomes a drag.
    func pressBegan() {
        isPressed = true
    }

    /// Mouse-up without a drag: carry on as if no time had passed.
    func endPress() {
        guard isPressed else { return }
        isPressed = false
        lastTickTime = nil
    }

    /// Switches to the held pose at once, so the view measures its grab point on the frame the user drags.
    func dragBegan() {
        isPressed = false
        isDragging = true
        dragStartTime = CACurrentMediaTime()
        update(dt: 0)
    }

    /// Drops the pet from where it was released; the engine makes it fall to the floor.
    func dragEnded() {
        isDragging = false
        let centerX = window.frame.midX
        let feetY = window.frame.minY + shownFeetInset
        if let floorY = Self.primaryScreen?.visibleFrame.minY, centerX.isFinite {
            engine?.drop(x: centerX, height: DragRules.dropHeight(feetY: feetY, floorY: floorY))
        } else if centerX.isFinite {
            engine?.place(x: centerX)
        }
        lastTickTime = nil
        update(dt: 0)
    }

    /// Animates the falling pose where the cursor holds the pet. The pet's feet and horizontal center stay
    /// put when the pose has another frame size, so it does not jump under the cursor.
    func layoutDragged(pet: LoadedPet, screen: NSScreen) {
        guard let engine else { return }
        let pose = BehaviorMode.falling.reactionAction(available: Set(pet.actions.keys))
        guard let loaded = pet.actions[pose.action] else { return }
        let scale = pointsPerPixel(for: pet) * loaded.scale
        let size = pet.size(of: pose.action, pointsPerPixel: pointsPerPixel(for: pet))
        let current = window.frame
        let feet = NSPoint(x: current.midX, y: current.minY + shownFeetInset)
        let origin = NSPoint(x: feet.x - size.width / 2, y: feet.y - CGFloat(loaded.bottomInset) * scale)
        let frame = Self.alignedFrame(origin: origin, size: size, backing: screen.backingScaleFactor)
        let elapsed = CACurrentMediaTime() - dragStartTime
        let index = pose.holdsFirstFrame
            ? 0
            : frameIndex(elapsed: elapsed, timing: loaded.timing, loops: loaded.loops)
        present(loaded, index: index, facing: engine.snapshot.facing, in: frame, scale: scale)
    }

    // MARK: - Petting

    /// The user brought the mouse to rest on the pet with no button held (`HoverRules`), or `--demo-hover`
    /// is running, which stands for exactly that. Petting starts only over visible pixels; once petted the
    /// whole window counts, so a sprite with gaps under the cursor cannot make petting flicker.
    /// Click-through stays pixel-based.
    func isHovered(mode: BehaviorMode) -> Bool {
        if demoHoverUntil != nil { return true }
        let cursor = NSEvent.mouseLocation
        let area = mode == .petted ? window.frame : hitRect
        let onPet = !isDragging && NSEvent.pressedMouseButtons == 0 && area.contains(cursor)
        return hoverRules.update(cursorX: Double(cursor.x), cursorY: Double(cursor.y), onPet: onPet,
                                 isPetted: mode == .petted)
    }

    /// Ends `--demo-hover` once its time is up.
    func expireDemoHover() {
        if let until = demoHoverUntil, CACurrentMediaTime() >= until {
            demoHoverUntil = nil
        }
    }

    // MARK: - Demo

    /// Applies the launch-argument reactions once, after the first load.
    func startDemo() {
        guard pet != nil, engine != nil else { return }
        if let height = demo.dropHeight, let x = engine?.snapshot.x,
           let screenHeight = Self.primaryScreen?.frame.height {
            engine?.drop(x: x, height: DragRules.demoDropHeight(height, screenHeight: Double(screenHeight)))
            lastTickTime = nil
            update(dt: 0)
        }
        if let seconds = demo.hoverSeconds {
            demoHoverUntil = CACurrentMediaTime() + seconds
        }
        if demo.speechText != nil {
            demoSpeechAt = CACurrentMediaTime() + Self.demoSpeechDelay
        }
    }

    /// `--demo-meet`: the pet stands facing `facing`, pauses 1–2 s, and its first move heads that way. An
    /// encounter hold begun and ended at once is the engine's own way to set where a pet goes next.
    func startDemoMeet(facing: Facing) {
        guard var engine, engine.beginEncounter(facing: facing, maxHold: 0) else { return }
        engine.endEncounter(leave: facing)
        self.engine = engine
        lastTickTime = nil
        update(dt: 0)
    }
}
