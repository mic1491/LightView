import SwiftUI
import AppKit
import AVKit
import PDFKit
import QuickLookUI

struct DetailViewerContainer: View {
    @EnvironmentObject var state: AppState
    @Environment(\.palette) var palette
    let item: MediaItem

    var body: some View {
        ZStack {
            palette.bgCanvas.ignoresSafeArea()

            HStack(spacing: 0) {
                ZStack {
                    switch item.kind {
                    case .image:
                        ImageViewerView(item: item)
                    case .video, .audio:
                        MediaPlayerView(item: item)
                    case .document:
                        DocumentViewerView(item: item)
                    }

                    // Floating prev / next arrows
                    HStack {
                        navButton(systemName: "chevron.left") { state.navigate(delta: -1) }
                        Spacer()
                        navButton(systemName: "chevron.right") { state.navigate(delta: 1) }
                    }
                    .padding(.horizontal, 14)
                }

                if state.showInspector && item.isImage {
                    Divider().background(palette.borderSubtle)
                    ImageInspectorView(item: item)
                        .frame(width: 260)
                        .background(palette.bgSidebar)
                }
            }
        }
    }

    private func navButton(systemName: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: systemName)
                .font(.system(size: 18, weight: .semibold))
                .foregroundColor(.white)
                .frame(width: 38, height: 38)
                .background(Color.black.opacity(0.4))
                .clipShape(Circle())
        }
        .buttonStyle(.plain)
    }
}

// MARK: - Image Viewer

struct ImageViewerView: View {
    @EnvironmentObject var state: AppState
    @Environment(\.palette) var palette
    let item: MediaItem

    @State private var rawCG: CGImage?
    @State private var renderedImage: NSImage?
    @State private var zoom: CGFloat = 1.0
    @State private var lastZoom: CGFloat = 1.0
    @State private var offset: CGSize = .zero
    @State private var lastOffset: CGSize = .zero
    @State private var showOriginal: Bool = false

    private var adjustment: PhotoAdjustment {
        state.adjustments[item.url] ?? PhotoAdjustment()
    }

    var body: some View {
        GeometryReader { geo in
            ZStack {
                if let img = renderedImage {
                    Image(nsImage: img)
                        .resizable()
                        .aspectRatio(contentMode: .fit)
                        .frame(width: geo.size.width, height: geo.size.height)
                        .scaleEffect(zoom)
                        .offset(offset)
                        .gesture(
                            MagnificationGesture()
                                .onChanged { val in
                                    zoom = max(0.25, min(8.0, lastZoom * val))
                                }
                                .onEnded { _ in
                                    lastZoom = zoom
                                }
                        )
                        .simultaneousGesture(
                            DragGesture()
                                .onChanged { val in
                                    if zoom > 1.01 {
                                        offset = CGSize(
                                            width: lastOffset.width + val.translation.width,
                                            height: lastOffset.height + val.translation.height
                                        )
                                    }
                                }
                                .onEnded { _ in
                                    lastOffset = offset
                                }
                        )
                        .gesture(
                            SpatialTapGesture()
                                .onEnded { value in
                                    // Zoomed in: click resets zoom. Otherwise click navigates.
                                    if zoom > 1.1 {
                                        withAnimation(.easeInOut(duration: 0.2)) {
                                            zoom = 1.0; lastZoom = 1.0
                                            offset = .zero; lastOffset = .zero
                                        }
                                    } else if value.location.x < geo.size.width * 0.3 {
                                        state.navigate(delta: -1)
                                    } else {
                                        state.navigate(delta: 1)
                                    }
                                }
                        )
                } else {
                    ProgressView("載入原圖中…")
                }

                // Bottom-center zoom bar
                VStack {
                    Spacer()
                    HStack(spacing: 10) {
                        Button { adjustZoom(0.8) } label: { Image(systemName: "minus.magnifyingglass") }
                        Text("\(Int(zoom * 100))%")
                            .font(.system(size: 11, weight: .medium, design: .monospaced))
                            .frame(width: 44)
                        Button { adjustZoom(1.25) } label: { Image(systemName: "plus.magnifyingglass") }
                        Button("重設") {
                            zoom = 1.0; lastZoom = 1.0
                            offset = .zero; lastOffset = .zero
                        }
                        .font(.caption)
                        Divider().frame(height: 14)
                        Button(showOriginal ? "顯示調整後" : "對照原圖") {
                            showOriginal.toggle()
                            rerender()
                        }
                        .font(.caption)
                    }
                    .buttonStyle(.plain)
                    .foregroundColor(.white)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 6)
                    .background(Color.black.opacity(0.55))
                    .cornerRadius(20)
                    .padding(.bottom, 14)
                }
            }
        }
        .task(id: item.url) {
            zoom = 1.0; lastZoom = 1.0
            offset = .zero; lastOffset = .zero
            showOriginal = false
            rawCG = nil
            renderedImage = nil
            let url = item.url
            let loaded = await Task.detached(priority: .userInitiated) {
                ThumbnailService.shared.loadFullCGImage(url: url)
            }.value
            rawCG = loaded
            rerender()
        }
        .onChange(of: adjustment) { _ in
            rerender()
        }
    }

    private func adjustZoom(_ factor: CGFloat) {
        withAnimation(.easeInOut(duration: 0.15)) {
            zoom = max(0.25, min(8.0, zoom * factor))
            lastZoom = zoom
            if zoom <= 1.0 {
                offset = .zero; lastOffset = .zero
            }
        }
    }

    private func rerender() {
        guard let cg = rawCG else { return }
        let out = showOriginal ? cg : ThumbnailService.shared.applyAdjustments(to: cg, adjustment: adjustment)
        renderedImage = NSImage(cgImage: out, size: NSSize(width: out.width, height: out.height))
    }
}

struct ImageInspectorView: View {
    @EnvironmentObject var state: AppState
    @Environment(\.palette) var palette
    let item: MediaItem

    private var adj: PhotoAdjustment {
        state.adjustments[item.url] ?? PhotoAdjustment()
    }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                HStack {
                    Text("影像調色與資訊")
                        .font(.headline)
                        .foregroundColor(palette.textPrimary)
                    Spacer()
                    if adj.hasAdjustments {
                        Button("重設") { state.resetActiveAdjustment() }
                            .font(.caption)
                    }
                }

                Group {
                    sliderRow("亮度", value: binding(\.brightness))
                    sliderRow("對比", value: binding(\.contrast))
                    sliderRow("亮部", value: binding(\.highlights))
                    sliderRow("陰影", value: binding(\.shadows))
                }

                HStack(spacing: 8) {
                    Button { state.rotateActive(by: -90) } label: {
                        Label("左轉 90°", systemImage: "rotate.left")
                            .frame(maxWidth: .infinity)
                    }
                    Button { state.rotateActive(by: 90) } label: {
                        Label("右轉 90°", systemImage: "rotate.right")
                            .frame(maxWidth: .infinity)
                    }
                }
                .controlSize(.small)

                if adj.hasAdjustments {
                    Button {
                        exportAdjusted()
                    } label: {
                        Label("另存調整後圖片…", systemImage: "square.and.arrow.down")
                            .frame(maxWidth: .infinity)
                    }
                    .buttonStyle(.borderedProminent)
                }

                Divider()

                VStack(alignment: .leading, spacing: 6) {
                    Text("檔案資訊").font(.subheadline.bold())
                    infoRow("檔名", item.fileName)
                    infoRow("格式", item.fileExtension.uppercased())
                    infoRow("大小", item.formattedSize)
                    infoRow("修改日期", DateFormatter.localizedString(from: item.modifiedDate, dateStyle: .medium, timeStyle: .short))
                }
                .font(.caption)
            }
            .padding(14)
        }
    }

    private func binding(_ kp: WritableKeyPath<PhotoAdjustment, Double>) -> Binding<Double> {
        Binding(
            get: { (state.adjustments[item.url] ?? PhotoAdjustment())[keyPath: kp] },
            set: { val in
                state.updateAdjustment(for: item.url) { $0[keyPath: kp] = val }
            }
        )
    }

    private func sliderRow(_ title: String, value: Binding<Double>) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            HStack {
                Text(title).font(.caption.bold())
                Spacer()
                Text("\(Int(value.wrappedValue))").font(.caption.monospacedDigit()).foregroundColor(palette.textSecondary)
            }
            Slider(value: value, in: -100...100, step: 1)
        }
    }

    private func infoRow(_ k: String, _ v: String) -> some View {
        HStack(alignment: .top) {
            Text(k).foregroundColor(palette.textSecondary).frame(width: 56, alignment: .leading)
            Text(v).foregroundColor(palette.textPrimary).textSelection(.enabled)
        }
    }

    private func exportAdjusted() {
        let panel = NSSavePanel()
        let base = item.url.deletingPathExtension().lastPathComponent
        panel.nameFieldStringValue = "\(base)_edited.jpg"
        if panel.runModal() == .OK, let dest = panel.url {
            do {
                try ThumbnailService.shared.convertImage(
                    sourceURL: item.url,
                    to: dest,
                    format: dest.pathExtension.lowercased() == "png" ? .png : .jpg,
                    quality: 0.92,
                    adjustment: adj
                )
                state.setStatus("已另存：\(dest.lastPathComponent)")
                state.reloadCurrentFolder()
            } catch {
                state.setStatus("儲存失敗：\(error.localizedDescription)", isError: true)
            }
        }
    }
}

// MARK: - Media Player (Video / Audio)

struct MediaPlayerView: View {
    @EnvironmentObject var state: AppState
    @Environment(\.palette) var palette
    let item: MediaItem

    @State private var player: AVPlayer?
    @State private var rotationDegrees: Double = 0

    private var isLikelyNative: Bool {
        item.isAudio || MediaTypeRegistry.nativeVideoExtensions.contains(item.fileExtension)
    }

    var body: some View {
        VStack(spacing: 0) {
            if isLikelyNative, let p = player {
                if item.isAudio {
                    VStack(spacing: 20) {
                        Spacer()
                        Image(systemName: "music.note.circle.fill")
                            .font(.system(size: 110))
                            .foregroundColor(ApplePalette.accentGreen)
                        Text(item.fileName)
                            .font(.title3.bold())
                            .foregroundColor(palette.textPrimary)
                        AVPlayerViewRepresentable(player: p)
                            .frame(maxWidth: 560, maxHeight: 70)
                            .cornerRadius(12)
                        Spacer()
                    }
                    .padding()
                } else {
                    AVPlayerViewRepresentable(player: p)
                        .rotationEffect(.degrees(rotationDegrees))
                        .clipped()
                }
            } else {
                VStack(spacing: 14) {
                    Image(systemName: "film.stack")
                        .font(.system(size: 56))
                        .foregroundColor(palette.textSecondary)
                    Text("macOS 原生播放器可能不支援 .\(item.fileExtension.uppercased())")
                        .font(.headline)
                    HStack(spacing: 10) {
                        Button("轉成 MP4 (使用 FFmpeg)") {
                            state.activeItem = item
                            state.selectedIDs = [item.url]
                            state.activeSheet = .converter
                        }
                        .buttonStyle(.borderedProminent)
                        Button("以系統預設 / 外部播放器開啟") {
                            state.openWithDefaultApp(item.url)
                        }
                        .buttonStyle(.bordered)
                    }
                }
            }

            if item.isVideo && isLikelyNative {
                HStack(spacing: 12) {
                    Button { rotationDegrees -= 90 } label: { Label("左轉 90°", systemImage: "rotate.left") }
                    Button { rotationDegrees += 90 } label: { Label("右轉 90°", systemImage: "rotate.right") }
                    Button("重設角度") { rotationDegrees = 0 }
                    Spacer()
                    Button("外部程式開啟") { state.openWithDefaultApp(item.url) }
                }
                .font(.caption)
                .padding(.horizontal, 16)
                .padding(.vertical, 8)
                .background(palette.bgHeader)
            }
        }
        .onAppear { setupPlayer() }
        .onChange(of: item.url) { _ in setupPlayer() }
        .onDisappear {
            player?.pause()
            player = nil
        }
    }

    private func setupPlayer() {
        player?.pause()
        rotationDegrees = 0
        guard isLikelyNative else { player = nil; return }
        let p = AVPlayer(url: item.url)
        player = p
        p.play()
    }
}

struct AVPlayerViewRepresentable: NSViewRepresentable {
    let player: AVPlayer

    func makeNSView(context: Context) -> AVPlayerView {
        let v = AVPlayerView()
        v.controlsStyle = .inline
        v.player = player
        return v
    }

    func updateNSView(_ nsView: AVPlayerView, context: Context) {
        if nsView.player !== player {
            nsView.player = player
        }
    }
}

// MARK: - Document Viewer (PDFKit & QuickLookUI)

struct DocumentViewerView: View {
    @EnvironmentObject var state: AppState
    @Environment(\.palette) var palette
    let item: MediaItem

    var body: some View {
        VStack(spacing: 0) {
            HStack {
                Image(systemName: "doc.text.fill")
                    .foregroundColor(ApplePalette.accentOrange)
                Text(item.fileName)
                    .font(.subheadline.bold())
                    .lineLimit(1)
                Spacer()
                if item.isPresentation {
                    if let appName = state.installedPresentationAppName {
                        Button {
                            state.playPresentationInNativeApp(item.url)
                        } label: {
                            Label(appName == "Microsoft PowerPoint" ? "用 PowerPoint 播放" : "用 Keynote 播放", systemImage: "play.fill")
                        }
                        .buttonStyle(.borderedProminent)
                        .controlSize(.small)
                    }
                    Button {
                        state.startPresentation(for: item)
                    } label: {
                        Label("全螢幕預覽", systemImage: "arrow.up.left.and.arrow.down.right")
                    }
                    .controlSize(.small)
                } else if item.isPDF {
                    Button {
                        state.startPresentation(for: item)
                    } label: {
                        Label("播放簡報", systemImage: "play.rectangle.fill")
                    }
                    .buttonStyle(.borderedProminent)
                    .controlSize(.small)
                }
                Button {
                    state.activeSheet = .printStudio
                } label: {
                    Label("列印此文件", systemImage: "printer")
                }
                .controlSize(.small)
                Button("以原生程式開啟") {
                    state.openWithDefaultApp(item.url)
                }
                .controlSize(.small)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
            .background(palette.bgHeader)

            Divider().background(palette.borderSubtle)

            if item.isPDF {
                PDFKitRepresentable(url: item.url)
            } else {
                QuickLookPreviewRepresentable(url: item.url)
            }
        }
    }
}

struct PDFKitRepresentable: NSViewRepresentable {
    let url: URL

    func makeNSView(context: Context) -> PDFView {
        let view = PDFView()
        view.autoScales = true
        view.displayMode = .singlePageContinuous
        view.displayDirection = .vertical
        view.document = PDFDocument(url: url)
        return view
    }

    func updateNSView(_ nsView: PDFView, context: Context) {
        if nsView.document?.documentURL != url {
            nsView.document = PDFDocument(url: url)
        }
    }
}

struct QuickLookPreviewRepresentable: NSViewRepresentable {
    let url: URL

    func makeNSView(context: Context) -> QLPreviewView {
        let view = QLPreviewView(frame: .zero, style: .normal) ?? QLPreviewView()
        view.autostarts = true
        view.previewItem = url as NSURL
        return view
    }

    func updateNSView(_ nsView: QLPreviewView, context: Context) {
        if (nsView.previewItem as? URL) != url {
            nsView.previewItem = url as NSURL
        }
    }
}
