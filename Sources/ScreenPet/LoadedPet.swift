import CoreGraphics
import ScreenPetCore

/// One frame ready to draw: converted to `CGImage` once at load time.
struct Sprite {
    let image: CGImage
    /// Opaque bounds in pixels, measured from the image's bottom-left corner. Nil for an empty frame.
    let opaque: CGRect?

    init(image: CGImage, bounds: PixelRect?, imageHeight: Int) {
        self.image = image
        opaque = bounds.map {
            CGRect(x: $0.x, y: imageHeight - $0.y - $0.height, width: $0.width, height: $0.height)
        }
    }

    /// The opaque area in screen coordinates when drawn into `frame` at `scale` points per pixel.
    func hitRect(in frame: CGRect, scale: CGFloat) -> CGRect {
        guard let opaque else { return .zero }
        return CGRect(x: frame.minX + opaque.minX * scale, y: frame.minY + opaque.minY * scale,
                      width: opaque.width * scale, height: opaque.height * scale)
    }
}

/// Every frame of one action, facing right and mirrored for facing left.
struct LoadedAction {
    let frames: [Sprite]
    let flipped: [Sprite]
    let timing: ActionTiming
    let loops: Bool
    let scale: Double
    /// Size of every frame of the action (frames share one canvas).
    let pixelSize: CGSize
    /// Transparent rows under the lowest opaque pixel, so the pet stands exactly on the floor.
    let bottomInset: Int
}

enum PetLoadError: Error {
    case unreadableFrame(PetAction)
    case emptyWalk
}

/// The whole pet as the window needs it.
struct LoadedPet {
    let actions: [PetAction: LoadedAction]
    /// Median opaque height of the walk frames, in pixels; the size setting maps this to points.
    let walkContentHeight: CGFloat

    var timings: [PetAction: ActionTiming] {
        actions.mapValues(\.timing)
    }

    func size(of action: PetAction, pointsPerPixel: CGFloat) -> CGSize {
        guard let loaded = actions[action] else { return .zero }
        let scale = pointsPerPixel * loaded.scale
        return CGSize(width: loaded.pixelSize.width * scale, height: loaded.pixelSize.height * scale)
    }

    /// Nil when the walk action has not been imported.
    static func load(from store: PetStore) throws -> LoadedPet? {
        let manifest = try store.loadManifest()
        guard manifest.actions[PetAction.walk.rawValue] != nil else { return nil }

        var actions: [PetAction: LoadedAction] = [:]
        var walkImages: [RGBAImage] = []
        for (key, entry) in manifest.actions {
            guard let action = PetAction(rawValue: key) else { continue }
            let images = try store.loadFrames(action)
            guard !images.isEmpty else { continue }
            if action == .walk { walkImages = images }
            actions[action] = try loadAction(action, images: images, entry: entry)
        }

        let heights = walkImages.compactMap { $0.opaqueBounds()?.height }.filter { $0 > 0 }.sorted()
        guard actions[.walk] != nil, !heights.isEmpty else { throw PetLoadError.emptyWalk }
        return LoadedPet(actions: actions, walkContentHeight: CGFloat(heights[heights.count / 2]))
    }

    private static func loadAction(_ action: PetAction, images: [RGBAImage],
                                   entry: ActionManifest) throws -> LoadedAction {
        var frames: [Sprite] = []
        var flipped: [Sprite] = []
        var bottomInset = Int.max
        for image in images {
            let mirrored = image.flippedHorizontally()
            guard let cgImage = image.makeCGImage(), let cgMirrored = mirrored.makeCGImage() else {
                throw PetLoadError.unreadableFrame(action)
            }
            let bounds = image.opaqueBounds()
            frames.append(Sprite(image: cgImage, bounds: bounds, imageHeight: image.height))
            flipped.append(Sprite(image: cgMirrored, bounds: mirrored.opaqueBounds(), imageHeight: image.height))
            if let bounds {
                bottomInset = min(bottomInset, image.height - bounds.y - bounds.height)
            }
        }
        let first = images[0]
        let fps = entry.fps.isFinite && entry.fps > 0 ? entry.fps : action.defaultFPS
        let stored = entry.scale.isFinite && entry.scale > 0 ? entry.scale : 1
        // A manifest from an older CLI or edited by hand may hold another walk scale; walk is always 1.0.
        let scale = ScaleEstimator.effectiveScale(for: action, requested: stored)
        return LoadedAction(
            frames: frames,
            flipped: flipped,
            timing: ActionTiming(frameCount: images.count, fps: fps),
            loops: action.loops,
            scale: scale,
            pixelSize: CGSize(width: first.width, height: first.height),
            bottomInset: bottomInset == .max ? 0 : bottomInset
        )
    }
}
