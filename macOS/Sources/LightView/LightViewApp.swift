import SwiftUI
import AppKit

final class AppDelegate: NSObject, NSApplicationDelegate {
    weak var state: AppState?
    var pendingURLs: [URL] = []

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.regular)
        NSApp.activate(ignoringOtherApps: true)
        if let first = pendingURLs.first {
            Task { @MainActor in
                state?.openExternalURL(first)
            }
            pendingURLs.removeAll()
        }
    }

    func application(_ application: NSApplication, open urls: [URL]) {
        guard let first = urls.first else { return }
        if let s = state {
            Task { @MainActor in
                s.openExternalURL(first)
            }
        } else {
            pendingURLs.append(contentsOf: urls)
        }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        true
    }
}

@main
enum LightViewEntry {
    static func main() {
        let args = CommandLine.arguments
        if args.contains("--self-test") {
            exit(SelfTestRunner.run())
        }
        if args.contains("--version") {
            print("\(AppInfo.name) \(AppInfo.version) (macOS)")
            exit(0)
        }
        LightViewApp.main()
    }
}

struct LightViewApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) var appDelegate
    @StateObject private var state = AppState()

    var body: some Scene {
        WindowGroup("\(AppInfo.displayName) v\(AppInfo.version)") {
            MainContentView()
                .environmentObject(state)
                .environment(\.palette, state.palette)
                .preferredColorScheme(state.isDarkMode ? .dark : .light)
                .frame(minWidth: 960, minHeight: 620)
                .onAppear {
                    appDelegate.state = state
                    if let first = appDelegate.pendingURLs.first {
                        state.openExternalURL(first)
                        appDelegate.pendingURLs.removeAll()
                    }
                    // Also handle CLI file path argument if passed
                    for arg in CommandLine.arguments.dropFirst() where !arg.hasPrefix("-") {
                        let u = URL(fileURLWithPath: arg)
                        if FileManager.default.fileExists(atPath: u.path) {
                            state.openExternalURL(u)
                            break
                        }
                    }
                }
        }
        .commands {
            CommandGroup(replacing: .newItem) {
                Button("開啟資料夾 / 檔案…") { state.chooseFolderPanel() }
                    .keyboardShortcut("o", modifiers: .command)
                Divider()
                Button("萬用圖片轉檔中心…") { state.activeSheet = .converter }
                    .keyboardShortcut("h", modifiers: [.command, .shift])
                Button("螢幕截圖與錄影…") { state.activeSheet = .capture }
                    .keyboardShortcut("s", modifiers: [.command, .shift])
                Button("列印…") { state.activeSheet = .printStudio }
                    .keyboardShortcut("p", modifiers: .command)
            }
            CommandGroup(after: .pasteboard) {
                Button("全選") { state.selectAll() }
                    .keyboardShortcut("a", modifiers: .command)
                Button("複製檔案") { state.copySelectedFiles() }
                    .keyboardShortcut("c", modifiers: .command)
                Button("移至垃圾桶") { state.trashSelectedFiles() }
                    .keyboardShortcut(.delete, modifiers: .command)
            }
            CommandMenu("檢視與工具") {
                Button("切換白晝 / 暗夜主題") { state.isDarkMode.toggle() }
                    .keyboardShortcut("d", modifiers: [.command, .shift])
                Button("重新整理") { state.reloadCurrentFolder() }
                    .keyboardShortcut("r", modifiers: .command)
                Divider()
                Button("開始投影片輪播") { state.startSlideshow(showClock: false) }
                Button("時鐘螢幕保護輪播") { state.startSlideshow(showClock: true) }
                Divider()
                Button("智慧桌布工作室…") { state.activeSheet = .wallpaper }
                Button("標註與馬賽克…") { state.activeSheet = .annotate }
                Button("批次工具箱…") { state.activeSheet = .batchTools }
            }
        }
    }
}

enum SelfTestRunner {
    static func run() -> Int32 {
        print("Running \(AppInfo.name) macOS v\(AppInfo.version) self-test...")
        var passed = 0
        var failed = 0

        func check(_ name: String, _ cond: Bool) {
            if cond {
                print("  [PASS] \(name)")
                passed += 1
            } else {
                print("  [FAIL] \(name)")
                failed += 1
            }
        }

        // 1. Extension detection
        check("Image extensions", MediaTypeRegistry.kind(for: URL(fileURLWithPath: "a.HEIC")) == .image
              && MediaTypeRegistry.kind(for: URL(fileURLWithPath: "b.webp")) == .image
              && MediaTypeRegistry.kind(for: URL(fileURLWithPath: "c.cr3")) == .image)
        check("Video/Audio/Doc extensions", MediaTypeRegistry.kind(for: URL(fileURLWithPath: "v.mov")) == .video
              && MediaTypeRegistry.kind(for: URL(fileURLWithPath: "m.flac")) == .audio
              && MediaTypeRegistry.kind(for: URL(fileURLWithPath: "d.pdf")) == .document
              && MediaTypeRegistry.kind(for: URL(fileURLWithPath: "w.docx")) == .document)

        // 2. Theme palette
        check("Theme light/dark", ApplePalette(isDark: false).isDark == false && ApplePalette(isDark: true).isDark == true)

        // 3. Synthetic PNG -> JPG & PDF conversion
        let tmp = URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("lv_selftest_\(UUID().uuidString)")
        try? FileManager.default.createDirectory(at: tmp, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: tmp) }

        let srcPNG = tmp.appendingPathComponent("test.png")
        let outJPG = tmp.appendingPathComponent("out.jpg")
        let outPDF = tmp.appendingPathComponent("out.pdf")

        let cs = CGColorSpaceCreateDeviceRGB()
        var convertOK = false
        var pdfOK = false
        if let ctx = CGContext(data: nil, width: 64, height: 64, bitsPerComponent: 8, bytesPerRow: 0, space: cs, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue),
           let cg = ctx.makeImage(),
           let data = NSBitmapImageRep(cgImage: cg).representation(using: .png, properties: [:]) {
            try? data.write(to: srcPNG)
            do {
                var adj = PhotoAdjustment()
                adj.brightness = 15
                adj.rotation = 90
                try ThumbnailService.shared.convertImage(sourceURL: srcPNG, to: outJPG, format: .jpg, quality: 0.85, stripMetadata: true, adjustment: adj)
                convertOK = FileManager.default.fileExists(atPath: outJPG.path)
            } catch {
                print("    convert error: \(error)")
            }
            do {
                try ThumbnailService.shared.mergeImagesToPDF(urls: [srcPNG], outputURL: outPDF)
                pdfOK = FileManager.default.fileExists(atPath: outPDF.path)
            } catch {
                print("    pdf error: \(error)")
            }
        }
        check("Image convert & adjustment", convertOK)
        check("Merge images to PDF", pdfOK)

        // 4. Architecture check
        #if arch(arm64)
        let archName = "arm64"
        #elseif arch(x86_64)
        let archName = "x86_64"
        #else
        let archName = "unknown"
        #endif
        check("Valid macOS arch (\(archName))", archName == "arm64" || archName == "x86_64")

        print("Self-test summary: \(passed) passed, \(failed) failed.")
        return failed == 0 ? 0 : 1
    }
}
