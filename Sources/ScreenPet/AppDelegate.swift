import AppKit
import ScreenPetCore

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private var petController: PetController?

    func applicationDidFinishLaunching(_ notification: Notification) {
        let controller = PetController(store: PetStore(root: PetStore.defaultRoot))
        petController = controller
        controller.start()
    }

    func applicationWillTerminate(_ notification: Notification) {
        petController?.stop()
    }
}
