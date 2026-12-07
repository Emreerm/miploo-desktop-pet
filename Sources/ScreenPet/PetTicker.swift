import Foundation

/// One 30 Hz timer shared by every shown pet: each tick steps all pets that are ticking, so five pets cost one
/// wake-up per frame instead of five. The timer exists only while at least one pet is ticking; with every pet
/// hidden or without walk there is no timer at all, except while the first-run tour keeps it (see
/// `PetCoordinator.keepTicking`).
@MainActor
final class PetTicker {
    static let interval: TimeInterval = 1.0 / 30.0

    private var timer: Timer?
    /// Each ticking pet's step, keyed by its controller.
    private var steps: [ObjectIdentifier: () -> Void] = [:]
    /// Runs once per tick after every pet stepped (encounters, presence); never on its own without a ticking pet.
    var afterSteps: (() -> Void)?

    /// Adds a pet's step; the timer starts with the first one. `step` must not hold the controller strongly.
    func add(_ owner: AnyObject, step: @escaping () -> Void) {
        steps[ObjectIdentifier(owner)] = step
        guard timer == nil else { return }
        let timer = Timer(timeInterval: Self.interval, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.fire() }
        }
        // A little slack lets the system batch wake-ups; a few milliseconds are invisible at 30 Hz.
        timer.tolerance = Self.interval / 10
        RunLoop.main.add(timer, forMode: .common)
        self.timer = timer
    }

    /// Removes a pet's step; the timer stops with the last one.
    func remove(_ owner: AnyObject) {
        steps[ObjectIdentifier(owner)] = nil
        guard steps.isEmpty else { return }
        timer?.invalidate()
        timer = nil
    }

    func stop() {
        steps.removeAll()
        timer?.invalidate()
        timer = nil
    }

    private func fire() {
        // A step may add or remove pets; iterate over a copy.
        for step in Array(steps.values) {
            step()
        }
        afterSteps?()
    }
}
