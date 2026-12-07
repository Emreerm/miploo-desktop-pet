// swift-tools-version:5.10
import PackageDescription

let package = Package(
    name: "ScreenPet",
    platforms: [.macOS(.v14)],
    products: [
        .library(name: "ScreenPetCore", targets: ["ScreenPetCore"]),
        .executable(name: "screenpet-cli", targets: ["screenpet-cli"]),
        .executable(name: "ScreenPet", targets: ["ScreenPet"]),
    ],
    targets: [
        .target(name: "ScreenPetCore"),
        .executableTarget(name: "screenpet-cli", dependencies: ["ScreenPetCore"]),
        .executableTarget(name: "ScreenPet", dependencies: ["ScreenPetCore"], resources: [.copy("Resources")]),
        .testTarget(
            name: "ScreenPetCoreTests",
            dependencies: ["ScreenPetCore"],
            resources: [.copy("Fixtures")]
        ),
    ]
)
