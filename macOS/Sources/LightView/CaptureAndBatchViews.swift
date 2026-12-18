import SwiftUI
import AppKit

// MARK: - Screenshot & Screen Recording Sheet

struct CaptureSheet: View {
    @EnvironmentObject var state: AppState
    @Environment(\.dismiss) var dismiss

    @State private var delaySeconds: Int = 0
    @State private var hideWindow: Bool = true
    @State private var statusText: String = "使用 macOS 原生 screencapture 擷取並自動匯入 LightView。"

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Label("螢幕截圖與錄影", systemImage: "camera.viewfinder")
                .font(.title3.bold())
                .foregroundColor(ApplePalette.accentBlue)

            Picker("延遲倒數", selection: $delaySeconds) {
                Text("立即").tag(0)
                Text("3 秒").tag(3)
                Text("5 秒").tag(5)
            }
            .pickerStyle(.segmented)

            Toggle("截圖時暫時隱藏 LightView 視窗", isOn: $hideWindow)

            HStack(spacing: 10) {
                captureButton("區域截圖", symbol: "crop") { runCapture(args: ["-i"]) }
                captureButton("視窗截圖", symbol: "macwindow") { runCapture(args: ["-iW"]) }
                captureButton("全螢幕截圖", symbol: "rectangle.dashed") { runCapture(args: []) }
            }

            Divider()

            HStack(spacing: 10) {
                captureButton("開始螢幕錄影 (MOV)", symbol: "record.circle") { runScreenRecord() }
                captureButton("開啟系統截圖工具列", symbol: "slider.horizontal.3") {
                    NSWorkspace.shared.open(URL(fileURLWithPath: "/System/Applications/Utilities/Screenshot.app"))
                    dismiss()
                }
            }

            Text(statusText)
                .font(.caption)
                .foregroundColor(.secondary)

            HStack {
                Spacer()
                Button("關閉") { dismiss() }
            }
        }
        .padding(20)
        .frame(width: 480)
    }

    private func captureButton(_ title: String, symbol: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            VStack(spacing: 6) {
                Image(systemName: symbol).font(.title2)
                Text(title).font(.caption.bold())
            }
            .frame(maxWidth: .infinity)
            .padding(.vertical, 12)
        }
        .buttonStyle(.bordered)
    }

    private func targetDirectory() -> URL {
        state.currentFolder ?? FileManager.default.urls(for: .picturesDirectory, in: .userDomainMask).first ?? FileManager.default.temporaryDirectory
    }

    private func runCapture(args: [String]) {
        let dir = targetDirectory()
        let out = dir.appendingPathComponent("LightView_Shot_\(Int(Date().timeIntervalSince1970)).png")
        var fullArgs = args
        if delaySeconds > 0 { fullArgs.append(contentsOf: ["-T", "\(delaySeconds)"]) }
        fullArgs.append(out.path)

        let shouldHide = hideWindow
        dismiss()
        if shouldHide { NSApp.hide(nil) }

        DispatchQueue.global(qos: .userInitiated).asyncAfter(deadline: .now() + (shouldHide ? 0.35 : 0.05)) {
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
            p.arguments = fullArgs
            try? p.run()
            p.waitUntilExit()
            DispatchQueue.main.async {
                NSApp.activate(ignoringOtherApps: true)
                if FileManager.default.fileExists(atPath: out.path) {
                    state.openExternalURL(out)
                    state.setStatus("✅ 截圖完成：\(out.lastPathComponent)")
                }
            }
        }
    }

    private func runScreenRecord() {
        let dir = targetDirectory()
        let out = dir.appendingPathComponent("LightView_Rec_\(Int(Date().timeIntervalSince1970)).mov")
        dismiss()
        NSApp.hide(nil)
        DispatchQueue.global(qos: .userInitiated).asyncAfter(deadline: .now() + 0.3) {
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
            p.arguments = ["-v", "-i", out.path]
            try? p.run()
            p.waitUntilExit()
            DispatchQueue.main.async {
                NSApp.activate(ignoringOtherApps: true)
                if FileManager.default.fileExists(atPath: out.path) {
                    state.openExternalURL(out)
                    state.setStatus("✅ 錄影完成：\(out.lastPathComponent)")
                }
            }
        }
    }
}

// MARK: - Batch Tools Sheet (Rename / Watermark / Strip EXIF)

struct BatchToolsSheet: View {
    @EnvironmentObject var state: AppState
    @Environment(\.dismiss) var dismiss

    @State private var prefix: String = "Photo_"
    @State private var startNumber: Int = 1
    @State private var watermarkText: String = "© LightView"
    @State private var logText: String = ""

    private var targets: [MediaItem] {
        state.selectedItems.isEmpty ? state.filteredItems : state.selectedItems
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Label("批次工具箱（\(targets.count) 個項目）", systemImage: "wrench.and.screwdriver.fill")
                .font(.title3.bold())
                .foregroundColor(ApplePalette.accentBlue)

            GroupBox("批次重新命名") {
                HStack {
                    TextField("前綴", text: $prefix)
                    Stepper("起始：\(startNumber)", value: $startNumber, in: 0...9999)
                    Button("執行改名") { runRename() }
                }
                .padding(6)
            }

            GroupBox("批次浮水印（僅圖片，另存至新資料夾）") {
                HStack {
                    TextField("浮水印文字", text: $watermarkText)
                    Button("套用浮水印") { runWatermark(stripOnly: false) }
                }
                .padding(6)
            }

            GroupBox("批次清除 EXIF / GPS 隱私（僅圖片，另存至新資料夾）") {
                HStack {
                    Text("保留畫質，移除相機與定位資訊").font(.caption).foregroundColor(.secondary)
                    Spacer()
                    Button("開始清除") { runWatermark(stripOnly: true) }
                }
                .padding(6)
            }

            if !logText.isEmpty {
                Text(logText).font(.caption).foregroundColor(.secondary)
            }

            HStack {
                Spacer()
                Button("關閉") { dismiss() }
            }
        }
        .padding(20)
        .frame(width: 500)
    }

    private func runRename() {
        var n = startNumber
        var ok = 0
        for item in targets {
            let ext = item.url.pathExtension
            let newName = ext.isEmpty ? String(format: "%@%03d", prefix, n) : String(format: "%@%03d.%@", prefix, n, ext)
            let dest = item.url.deletingLastPathComponent().appendingPathComponent(newName)
            if (try? FileManager.default.moveItem(at: item.url, to: dest)) != nil {
                ok += 1
            }
            n += 1
        }
        logText = "✅ 已重新命名 \(ok) 個檔案"
        state.reloadCurrentFolder()
    }

    private func runWatermark(stripOnly: Bool) {
        let images = targets.filter(\.isImage)
        guard !images.isEmpty else {
            logText = "沒有可處理的圖片"
            return
        }
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.prompt = "選擇輸出資料夾"
        guard panel.runModal() == .OK, let outDir = panel.url else { return }

        var ok = 0
        for item in images {
            let dest = outDir.appendingPathComponent(item.url.deletingPathExtension().lastPathComponent + ".jpg")
            do {
                try ThumbnailService.shared.convertImage(
                    sourceURL: item.url,
                    to: dest,
                    format: .jpg,
                    quality: 0.92,
                    stripMetadata: stripOnly,
                    watermarkText: stripOnly ? nil : watermarkText
                )
                ok += 1
            } catch {}
        }
        logText = stripOnly ? "✅ 已清除 \(ok) 張圖片 EXIF/GPS" : "✅ 已為 \(ok) 張圖片加上浮水印"
        state.reloadCurrentFolder()
    }
}
