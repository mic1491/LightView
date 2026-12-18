// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "LightView",
    platforms: [
        .macOS(.v13)
    ],
    products: [
        .executable(name: "LightView", targets: ["LightView"])
    ],
    targets: [
        .executableTarget(
            name: "LightView",
            path: "Sources/LightView",
            linkerSettings: [
                .linkedFramework("AppKit"),
                .linkedFramework("SwiftUI"),
                .linkedFramework("AVFoundation"),
                .linkedFramework("AVKit"),
                .linkedFramework("CoreImage"),
                .linkedFramework("ImageIO"),
                .linkedFramework("PDFKit"),
                .linkedFramework("QuickLookThumbnailing"),
                .linkedFramework("QuickLookUI"),
                .linkedFramework("UniformTypeIdentifiers")
            ]
        )
    ]
)
