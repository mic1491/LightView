import SwiftUI
import AppKit

// MARK: - Universal Image Converter

enum ResizePreset: String, CaseIterable, Identifiable {
    case original = "原尺寸"
    case p800 = "800"
    case p1080 = "1080"
    case p1280 = "1280"
    case p1920 = "1920"
    case p2560 = "2560"
    case p3840 = "3840"
    case custom = "自訂"

    var id: String { rawValue }

    var pixels: Int? {
        switch self {
        case .original, .custom: return nil
        case .p800: return 800
        case .p1080: return 1080
        case .p1280: return 1280
        case .p1920: return 1920
        case .p2560: return 2560
        case .p3840: return 3840
        }
    }

    var hint: String {
        switch self {
        case .original: return "保持原始解析度不縮放"
        case .p800: return "最長邊 800 px（Email / 輕量縮圖）"
        case .p1080: return "最長邊 1080 px（IG / 社群貼文常用）"
        case .p1280: return "最長邊 1280 px（HD 720p / 簡報網頁常用）"
        case .p1920: return "最長邊 1920 px（Full HD 1080p）"
        case .p2560: return "最長邊 2560 px（2K / QHD 高畫質）"
        case .p3840: return "最長邊 3840 px（4K UHD）"
        case .custom: return "手動輸入最長邊像素 (px)"
        }
    }
}

enum ConverterTab: String, CaseIterable, Identifiable {
    case image = "圖片轉檔"
    case video = "影片 / 音訊轉檔"

    var id: String { rawValue }
}

struct ConverterSheet: View {
    @EnvironmentObject var state: AppState
    @Environment(\.dismiss) var dismiss

    @State private var activeTab: ConverterTab = .image

    // Image state
    @State private var format: ExportFormat = .jpg
    @State private var quality: Double = 0.9
    @State private var resizePreset: ResizePreset = .original
    @State private var customDimension: String = "1280"
    @State private var stripMetadata: Bool = false

    // Video state
    @State private var videoFormat: VideoExportFormat = .mp4H264
    @State private var videoResolution: VideoResolutionPreset = .original
    @State private var hasFFmpeg: Bool = MediaTranscodeService.shared.isFFmpegAvailable
    @State private var isInstallingFFmpeg: Bool = false

    // Shared progress
    @State private var isRunning: Bool = false
    @State private var progress: Double = 0
    @State private var logText: String = ""

    private var targetImageURLs: [URL] { state.selectedImageURLs }
    private var targetMediaURLs: [URL] { state.selectedMediaURLs }

    private var resolvedMaxDimension: Int? {
        switch resizePreset {
        case .original: return nil
        case .custom: return Int(customDimension.trimmingCharacters(in: .whitespaces))
        default: return resizePreset.pixels
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                Label("萬用影音轉檔中心", systemImage: "arrow.triangle.2.circlepath.circle.fill")
                    .font(.title3.bold())
                    .foregroundColor(ApplePalette.accentBlue)
                Spacer()
                let countText = activeTab == .image ? "共 \(targetImageURLs.count) 張圖片" : "共 \(targetMediaURLs.count) 個影音檔"
                Text(countText)
                    .font(.caption)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 3)
                    .background(ApplePalette.accentBlue.opacity(0.12))
                    .cornerRadius(6)
            }

            Picker("模式", selection: $activeTab) {
                ForEach(ConverterTab.allCases) { tab in
                    Text(tab.rawValue).tag(tab)
                }
            }
            .pickerStyle(.segmented)

            if activeTab == .image {
                imageConverterSection
            } else {
                videoConverterSection
            }

            if isRunning || isInstallingFFmpeg {
                if isInstallingFFmpeg {
                    ProgressView()
                        .controlSize(.small)
                } else {
                    ProgressView(value: progress)
                }
            }
            if !logText.isEmpty {
                Text(logText)
                    .font(.caption)
                    .foregroundColor(.secondary)
                    .lineLimit(3)
            }

            HStack {
                Spacer()
                Button("關閉") { dismiss() }
                Button("選擇輸出位置並開始轉檔") {
                    if activeTab == .image {
                        runImageConvert()
                    } else {
                        runVideoConvert()
                    }
                }
                .buttonStyle(.borderedProminent)
                .disabled((activeTab == .image ? targetImageURLs.isEmpty : targetMediaURLs.isEmpty) || isRunning || isInstallingFFmpeg)
            }
        }
        .padding(20)
        .frame(width: 600)
        .onAppear {
            activeTab = state.prefersVideoConverterTab ? .video : .image
            hasFFmpeg = MediaTranscodeService.shared.isFFmpegAvailable
        }
    }

    private var imageConverterSection: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("支援讀取 WebP / AVIF / HEIC / RAW / PNG / TIFF 等格式，轉 JPG 自動補白底。")
                .font(.caption)
                .foregroundColor(.secondary)

            Form {
                Picker("輸出格式", selection: $format) {
                    ForEach(ExportFormat.allCases) { f in
                        Text(f.rawValue).tag(f)
                    }
                }
                .pickerStyle(.segmented)

                if format == .jpg || format == .heic {
                    HStack {
                        Text("壓縮品質：\(Int(quality * 100))%")
                        Slider(value: $quality, in: 0.4...1.0, step: 0.05)
                    }
                }

                if format != .pdfMerged {
                    VStack(alignment: .leading, spacing: 8) {
                        HStack {
                            Text("輸出尺寸（最長邊）")
                            Spacer()
                            Text(resizePreset.hint)
                                .font(.caption)
                                .foregroundColor(.secondary)
                        }

                        LazyVGrid(columns: [GridItem(.adaptive(minimum: 68), spacing: 6)], spacing: 6) {
                            ForEach(ResizePreset.allCases) { preset in
                                let selected = (resizePreset == preset)
                                Button {
                                    resizePreset = preset
                                } label: {
                                    Text(preset.rawValue)
                                        .font(.system(size: 12, weight: selected ? .semibold : .regular))
                                        .frame(maxWidth: .infinity)
                                        .padding(.vertical, 5)
                                        .foregroundColor(selected ? .white : .primary)
                                        .background(selected ? ApplePalette.accentBlue : Color.secondary.opacity(0.14))
                                        .cornerRadius(7)
                                }
                                .buttonStyle(.plain)
                            }
                        }

                        if resizePreset == .custom {
                            HStack {
                                Text("自訂像素：").font(.caption)
                                TextField("例如 1280", text: $customDimension)
                                    .frame(width: 110)
                                Text("px").font(.caption).foregroundColor(.secondary)
                            }
                            .padding(.top, 2)
                        }
                    }
                    Toggle("清除 EXIF / GPS 隱私資訊", isOn: $stripMetadata)
                }
            }
            .formStyle(.grouped)
        }
    }

    private var videoConverterSection: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 10) {
                if hasFFmpeg {
                    Label("FFmpeg 全格式引擎已就緒（支援 MKV / AVI / WebM / GIF / MP3）", systemImage: "checkmark.seal.fill")
                        .font(.caption.bold())
                        .foregroundColor(ApplePalette.accentGreen)
                } else {
                    Label("目前使用 macOS 原生引擎（MP4 / MOV / M4A 免下載即可轉）", systemImage: "cpu")
                        .font(.caption)
                        .foregroundColor(.secondary)
                }
                Spacer()
                if !hasFFmpeg {
                    Button {
                        installFFmpeg()
                    } label: {
                        Label(isInstallingFFmpeg ? "下載安裝中…" : "一鍵下載 FFmpeg 引擎", systemImage: "arrow.down.circle.fill")
                            .font(.caption.bold())
                    }
                    .buttonStyle(.borderedProminent)
                    .controlSize(.small)
                    .disabled(isInstallingFFmpeg || isRunning)
                }
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 8)
            .background(Color.secondary.opacity(0.08))
            .cornerRadius(8)

            Form {
                VStack(alignment: .leading, spacing: 8) {
                    Text("輸出格式")
                    LazyVGrid(columns: [GridItem(.adaptive(minimum: 112), spacing: 6)], spacing: 6) {
                        ForEach(VideoExportFormat.allCases) { vf in
                            let selected = (videoFormat == vf)
                            let locked = vf.requiresFFmpeg && !hasFFmpeg
                            Button {
                                videoFormat = vf
                            } label: {
                                HStack(spacing: 3) {
                                    Text(vf.rawValue)
                                    if locked {
                                        Image(systemName: "arrow.down.circle")
                                            .font(.caption2)
                                    }
                                }
                                .font(.system(size: 12, weight: selected ? .semibold : .regular))
                                .frame(maxWidth: .infinity)
                                .padding(.vertical, 6)
                                .foregroundColor(selected ? .white : (locked ? .secondary : .primary))
                                .background(selected ? ApplePalette.accentBlue : Color.secondary.opacity(0.14))
                                .cornerRadius(7)
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    if videoFormat.requiresFFmpeg && !hasFFmpeg {
                        Text("提示：\(videoFormat.rawValue) 需要 FFmpeg 引擎，請點上方「一鍵下載 FFmpeg 引擎」。")
                            .font(.caption)
                            .foregroundColor(ApplePalette.accentOrange)
                    }
                }

                if !videoFormat.isAudioOnly {
                    VStack(alignment: .leading, spacing: 8) {
                        HStack {
                            Text("影片解析度")
                            Spacer()
                            Text(videoResolution.hint)
                                .font(.caption)
                                .foregroundColor(.secondary)
                        }
                        LazyVGrid(columns: [GridItem(.adaptive(minimum: 84), spacing: 6)], spacing: 6) {
                            ForEach(VideoResolutionPreset.allCases) { res in
                                let selected = (videoResolution == res)
                                Button {
                                    videoResolution = res
                                } label: {
                                    Text(res.rawValue)
                                        .font(.system(size: 12, weight: selected ? .semibold : .regular))
                                        .frame(maxWidth: .infinity)
                                        .padding(.vertical, 5)
                                        .foregroundColor(selected ? .white : .primary)
                                        .background(selected ? ApplePalette.accentBlue : Color.secondary.opacity(0.14))
                                        .cornerRadius(7)
                                }
                                .buttonStyle(.plain)
                            }
                        }
                    }
                }
            }
            .formStyle(.grouped)
        }
    }

    private func installFFmpeg() {
        isInstallingFFmpeg = true
        logText = "準備下載 FFmpeg 靜態解碼／轉檔引擎…"
        Task {
            do {
                _ = try await MediaTranscodeService.shared.downloadAndInstallFFmpeg { status in
                    Task { @MainActor in
                        logText = status
                    }
                }
                await MainActor.run {
                    hasFFmpeg = MediaTranscodeService.shared.isFFmpegAvailable
                    isInstallingFFmpeg = false
                    logText = "✅ FFmpeg 引擎已安裝完成！現在支援所有影音格式轉檔。"
                    state.setStatus(logText)
                }
            } catch {
                await MainActor.run {
                    isInstallingFFmpeg = false
                    logText = "❌ FFmpeg 安裝失敗：\(error.localizedDescription)"
                }
            }
        }
    }

    private func runVideoConvert() {
        let urls = targetMediaURLs
        guard !urls.isEmpty else { return }

        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.prompt = "輸出到此資料夾"
        guard panel.runModal() == .OK, let outDir = panel.url else { return }

        let fmt = videoFormat
        let res = videoResolution
        isRunning = true
        progress = 0
        logText = "正在轉檔中，請稍候…"

        Task {
            var ok = 0
            var fail = 0
            var lastErr = ""
            for (idx, u) in urls.enumerated() {
                let base = u.deletingPathExtension().lastPathComponent
                let suffix = res == .original ? "" : "_\(res.rawValue)"
                let dest = outDir.appendingPathComponent("\(base)\(suffix).\(fmt.ext)")
                await MainActor.run {
                    logText = "正在轉檔 (\(idx + 1)/\(urls.count))：\(u.lastPathComponent)…"
                }
                do {
                    try await MediaTranscodeService.shared.transcode(
                        sourceURL: u,
                        destinationURL: dest,
                        format: fmt,
                        resolution: res
                    )
                    ok += 1
                } catch {
                    fail += 1
                    lastErr = error.localizedDescription
                }
                let p = Double(idx + 1) / Double(urls.count)
                await MainActor.run { progress = p }
            }
            let finalOK = ok
            let finalFail = fail
            let errMsg = lastErr
            await MainActor.run {
                isRunning = false
                if finalFail > 0 {
                    logText = "⚠️ 完成：成功 \(finalOK) 個，失敗 \(finalFail) 個（\(errMsg)）"
                } else {
                    logText = "✅ 影片轉檔完成！共輸出 \(finalOK) 個檔案"
                }
                state.setStatus(logText, isError: finalFail > 0 && finalOK == 0)
                state.reloadCurrentFolder()
            }
        }
    }

    private func runImageConvert() {
        let urls = targetImageURLs
        guard !urls.isEmpty else { return }

        if format == .pdfMerged {
            let panel = NSSavePanel()
            panel.nameFieldStringValue = "LightView_Merged.pdf"
            guard panel.runModal() == .OK, let outURL = panel.url else { return }
            isRunning = true
            Task.detached(priority: .userInitiated) {
                do {
                    try ThumbnailService.shared.mergeImagesToPDF(urls: urls, outputURL: outURL)
                    await MainActor.run {
                        isRunning = false
                        progress = 1
                        logText = "✅ 已合併 \(urls.count) 張圖片為 \(outURL.lastPathComponent)"
                        state.setStatus(logText)
                        state.revealInFinder([outURL])
                    }
                } catch {
                    await MainActor.run {
                        isRunning = false
                        logText = "❌ \(error.localizedDescription)"
                    }
                }
            }
            return
        }

        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.prompt = "輸出到此資料夾"
        guard panel.runModal() == .OK, let outDir = panel.url else { return }

        let fmt = format
        let q = quality
        let maxDim = resolvedMaxDimension
        let strip = stripMetadata
        isRunning = true
        progress = 0

        Task.detached(priority: .userInitiated) {
            var ok = 0
            var fail = 0
            for (idx, u) in urls.enumerated() {
                let base = u.deletingPathExtension().lastPathComponent
                let dest = outDir.appendingPathComponent("\(base).\(fmt.ext)")
                do {
                    try ThumbnailService.shared.convertImage(
                        sourceURL: u,
                        to: dest,
                        format: fmt,
                        quality: q,
                        maxDimension: maxDim,
                        stripMetadata: strip
                    )
                    ok += 1
                } catch {
                    fail += 1
                }
                let p = Double(idx + 1) / Double(urls.count)
                await MainActor.run { progress = p }
            }
            let finalOK = ok
            let finalFail = fail
            await MainActor.run {
                isRunning = false
                logText = "✅ 完成：成功 \(finalOK) 張，失敗 \(finalFail) 張"
                state.setStatus(logText)
                state.reloadCurrentFolder()
            }
        }
    }
}

// MARK: - Slideshow & Clock View

struct SlideshowView: View {
    @EnvironmentObject var state: AppState
    let initialShowClock: Bool

    @State private var images: [MediaItem] = []
    @State private var index: Int = 0
    @State private var isPlaying: Bool = true
    @State private var interval: Double = 3.5
    @State private var transition: SlideshowTransition = .fade
    @State private var showClock: Bool = false
    @State private var showControls: Bool = true
    @State private var currentImage: NSImage?
    @State private var now: Date = Date()

    private let clockTimer = Timer.publish(every: 1, on: .main, in: .common).autoconnect()

    var body: some View {
        ZStack {
            Color.black.ignoresSafeArea()

            if let img = currentImage {
                Image(nsImage: img)
                    .resizable()
                    .aspectRatio(contentMode: .fit)
                    .id(index)
                    .transition(transitionEffect)
                    .animation(.easeInOut(duration: 0.6), value: index)
            }

            if showClock {
                VStack(spacing: 4) {
                    Text(timeString(now))
                        .font(.system(size: 84, weight: .thin, design: .rounded))
                        .foregroundColor(.white)
                        .shadow(color: .black.opacity(0.6), radius: 12)
                    Text(dateString(now))
                        .font(.title3.weight(.medium))
                        .foregroundColor(.white.opacity(0.9))
                        .shadow(color: .black.opacity(0.6), radius: 8)
                    Spacer()
                }
                .padding(.top, 56)
            }

            if showControls {
                VStack {
                    HStack {
                        if images.indices.contains(index) {
                            Text("\(images[index].fileName)  (\(index + 1)/\(images.count))")
                                .font(.caption)
                                .foregroundColor(.white)
                                .padding(.horizontal, 10)
                                .padding(.vertical, 5)
                                .background(Color.black.opacity(0.55))
                                .cornerRadius(8)
                        }
                        Spacer()
                        Button {
                            state.isSlideshowPresented = false
                        } label: {
                            Label("結束 (Esc)", systemImage: "xmark.circle.fill")
                                .foregroundColor(.white)
                                .padding(.horizontal, 10)
                                .padding(.vertical, 5)
                                .background(Color.black.opacity(0.55))
                                .cornerRadius(8)
                        }
                        .buttonStyle(.plain)
                        .keyboardShortcut(.escape, modifiers: [])
                    }
                    .padding(16)

                    Spacer()

                    HStack(spacing: 14) {
                        Button { step(-1) } label: { Image(systemName: "backward.fill") }
                        Button { isPlaying.toggle() } label: { Image(systemName: isPlaying ? "pause.fill" : "play.fill") }
                            .keyboardShortcut(.space, modifiers: [])
                        Button { step(1) } label: { Image(systemName: "forward.fill") }
                        Divider().frame(height: 16)
                        Toggle("時鐘", isOn: $showClock).toggleStyle(.switch).controlSize(.small)
                        Picker("轉場", selection: $transition) {
                            ForEach(SlideshowTransition.allCases) { t in
                                Text(t.rawValue).tag(t)
                            }
                        }
                        .frame(width: 110)
                        HStack(spacing: 4) {
                            Text("\(String(format: "%.1fs", interval))").font(.caption.monospacedDigit())
                            Slider(value: $interval, in: 1.5...10.0, step: 0.5).frame(width: 80)
                        }
                    }
                    .buttonStyle(.plain)
                    .foregroundColor(.white)
                    .padding(.horizontal, 16)
                    .padding(.vertical, 8)
                    .background(Color.black.opacity(0.65))
                    .cornerRadius(24)
                    .padding(.bottom, 22)
                }
            }
        }
        .onHover { showControls = $0 }
        .onTapGesture { showControls.toggle() }
        .onAppear {
            showClock = initialShowClock
            images = state.filteredItems.filter(\.isImage)
            if let cur = state.activeItem, let i = images.firstIndex(where: { $0.url == cur.url }) {
                index = i
            }
            loadCurrent()
        }
        .onReceive(clockTimer) { date in
            now = date
        }
        .task(id: "\(index)-\(isPlaying)-\(interval)") {
            guard isPlaying, images.count > 1 else { return }
            try? await Task.sleep(nanoseconds: UInt64(interval * 1_000_000_000))
            if !Task.isCancelled && isPlaying {
                step(1)
            }
        }
    }

    private var transitionEffect: AnyTransition {
        switch transition {
        case .fade: return .opacity
        case .slide: return .asymmetric(insertion: .move(edge: .trailing).combined(with: .opacity), removal: .move(edge: .leading).combined(with: .opacity))
        case .zoom: return .scale(scale: 1.05).combined(with: .opacity)
        }
    }

    private func step(_ delta: Int) {
        guard !images.isEmpty else { return }
        index = (index + delta + images.count) % images.count
        loadCurrent()
    }

    private func loadCurrent() {
        guard images.indices.contains(index) else { return }
        let url = images[index].url
        Task.detached(priority: .userInitiated) {
            let loaded = ThumbnailService.shared.loadFullCGImage(url: url)
            await MainActor.run {
                if let cg = loaded {
                    currentImage = NSImage(cgImage: cg, size: NSSize(width: cg.width, height: cg.height))
                }
            }
        }
    }

    private func timeString(_ d: Date) -> String {
        let f = DateFormatter()
        f.dateFormat = "HH:mm"
        return f.string(from: d)
    }

    private func dateString(_ d: Date) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "zh_Hant_TW")
        f.dateFormat = "M月d日 EEEE"
        return f.string(from: d)
    }
}
