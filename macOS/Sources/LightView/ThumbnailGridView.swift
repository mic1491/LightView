import SwiftUI
import AppKit
import AVFoundation

struct ThumbnailGridView: View {
    @EnvironmentObject var state: AppState
    @Environment(\.palette) var palette

    private var columns: [GridItem] {
        [GridItem(.adaptive(minimum: state.thumbnailSize, maximum: state.thumbnailSize + 36), spacing: 14)]
    }

    var body: some View {
        VStack(spacing: 0) {
            filterBar
            Divider().background(palette.borderSubtle)

            ZStack {
                palette.bgCanvas.ignoresSafeArea()

                if state.isLoadingFolder {
                    VStack(spacing: 12) {
                        ProgressView()
                        Text("正在掃描檔案…")
                            .font(.subheadline)
                            .foregroundColor(palette.textSecondary)
                    }
                } else if state.filteredItems.isEmpty {
                    VStack(spacing: 14) {
                        Image(systemName: "photo.on.rectangle.angled")
                            .font(.system(size: 48))
                            .foregroundColor(palette.textSecondary.opacity(0.6))
                        Text(state.filterKind == .all ? "此資料夾沒有符合的檔案" : "此資料夾沒有「\(state.filterKind.rawValue)」檔案")
                            .font(.headline)
                            .foregroundColor(palette.textPrimary)
                        Text("支援照片、HEIC/WebP/RAW、影片、音樂、PDF 與 Office 文件")
                            .font(.caption)
                            .foregroundColor(palette.textSecondary)
                        HStack(spacing: 10) {
                            if state.filterKind != .all {
                                Button("顯示全部檔案") {
                                    state.filterKind = .all
                                }
                                .buttonStyle(.bordered)
                            }
                            Button("開啟其他資料夾…") {
                                state.chooseFolderPanel()
                            }
                            .buttonStyle(.borderedProminent)
                        }
                    }
                    .padding()
                } else {
                    ScrollView {
                        LazyVGrid(columns: columns, spacing: 14) {
                            ForEach(state.filteredItems) { item in
                                ThumbnailCardView(
                                    item: item,
                                    cardSize: state.thumbnailSize,
                                    isSelected: state.selectedIDs.contains(item.url),
                                    isMiniPlaying: state.miniPlayerItem?.url == item.url && state.miniPlayerIsPlaying
                                )
                                .onTapGesture(count: 2) {
                                    state.openItem(item)
                                }
                                .onTapGesture(count: 1) {
                                    let mods = NSApp.currentEvent?.modifierFlags ?? []
                                    state.handleClick(on: item, modifiers: mods)
                                }
                                .contextMenu {
                                    Button("開啟檢視") { state.openItem(item) }
                                    if item.isMedia {
                                        Button("直接播放 / 暫停") { state.startMiniPlayer(for: item) }
                                        Button("影片 / 音訊轉檔…") {
                                            state.activeItem = item
                                            state.selectedIDs.insert(item.url)
                                            state.activeSheet = .converter
                                        }
                                    }
                                    if item.isPresentation {
                                        if let appName = state.installedPresentationAppName {
                                            Button(appName == "Microsoft PowerPoint" ? "用 PowerPoint 播放簡報" : "用 Keynote 播放簡報") {
                                                state.playPresentationInNativeApp(item.url)
                                            }
                                        }
                                        Button("全螢幕原版預覽…") { state.startPresentation(for: item) }
                                    } else if item.isPDF {
                                        Button("播放簡報…") { state.startPresentation(for: item) }
                                    }
                                    Divider()
                                    if item.isImage {
                                        Button("萬用轉檔中心…") {
                                            state.selectedIDs.insert(item.url)
                                            state.activeSheet = .converter
                                        }
                                        Button("智慧桌布工作室…") {
                                            state.activeItem = item
                                            state.activeSheet = .wallpaper
                                        }
                                        Button("標註 / 馬賽克 / 裁切…") {
                                            state.activeItem = item
                                            state.activeSheet = .annotate
                                        }
                                    }
                                    Button("列印…") {
                                        state.activeItem = item
                                        state.activeSheet = .printStudio
                                    }
                                    Divider()
                                    Button("複製檔案") {
                                        state.selectedIDs = [item.url]
                                        state.copySelectedFiles()
                                    }
                                    Button("在 Finder 中顯示") {
                                        state.revealInFinder([item.url])
                                    }
                                    Button("以系統預設程式開啟") {
                                        state.openWithDefaultApp(item.url)
                                    }
                                    Divider()
                                    Button("移至垃圾桶", role: .destructive) {
                                        state.selectedIDs = [item.url]
                                        state.trashSelectedFiles()
                                    }
                                }
                            }
                        }
                        .padding(16)
                    }
                }
            }
        }
    }

    private var filterBar: some View {
        let imageCount = state.filteredItems.filter(\.isImage).count
        let selectedImageCount = state.selectedItems.filter(\.isImage).count
        let mediaCount = state.filteredItems.filter(\.isMedia).count
        let selectedMediaCount = state.selectedItems.filter(\.isMedia).count

        return HStack(spacing: 6) {
            ForEach(FilterKind.allCases) { kind in
                let isSelected = (state.filterKind == kind)
                let count = countFor(kind)
                Button {
                    state.filterKind = kind
                    state.selectedIDs.removeAll()
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: symbolFor(kind))
                            .font(.system(size: 11, weight: .semibold))
                        Text(kind.rawValue)
                            .font(.system(size: 12, weight: isSelected ? .semibold : .medium))
                        Text("\(count)")
                            .font(.system(size: 10, weight: .semibold, design: .monospaced))
                            .padding(.horizontal, 5)
                            .padding(.vertical, 1)
                            .background(isSelected ? Color.white.opacity(0.24) : palette.borderSubtle.opacity(0.6))
                            .cornerRadius(5)
                    }
                    .foregroundColor(isSelected ? .white : palette.textPrimary)
                    .padding(.horizontal, 10)
                    .padding(.vertical, 5)
                    .background(isSelected ? ApplePalette.accentBlue : palette.bgPill)
                    .cornerRadius(8)
                }
                .buttonStyle(.plain)
            }

            Spacer()

            if !state.filteredItems.isEmpty {
                Button {
                    if state.selectedIDs.count == state.filteredItems.count {
                        state.selectedIDs.removeAll()
                    } else {
                        state.selectAll()
                    }
                } label: {
                    Text(state.selectedIDs.count == state.filteredItems.count ? "取消全選" : "全選 (\(state.filteredItems.count))")
                        .font(.system(size: 11, weight: .medium))
                        .foregroundColor(palette.textPrimary)
                        .padding(.horizontal, 9)
                        .padding(.vertical, 5)
                        .background(palette.bgPill)
                        .cornerRadius(7)
                }
                .buttonStyle(.plain)
            }

            if imageCount > 0 && state.filterKind != .video && state.filterKind != .audio {
                Button {
                    if selectedImageCount == 0 {
                        state.selectedIDs = Set(state.filteredItems.filter(\.isImage).map(\.url))
                    }
                    state.activeSheet = .converter
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: "arrow.triangle.2.circlepath")
                            .font(.system(size: 11, weight: .semibold))
                        Text(selectedImageCount > 0 ? "批次轉檔 / 改大小 (\(selectedImageCount) 張)" : "批次轉檔 / 改大小 (全部 \(imageCount) 張)")
                            .font(.system(size: 11, weight: .semibold))
                    }
                    .foregroundColor(.white)
                    .padding(.horizontal, 10)
                    .padding(.vertical, 5)
                    .background(ApplePalette.accentGreen)
                    .cornerRadius(7)
                }
                .buttonStyle(.plain)
            } else if mediaCount > 0 && (state.filterKind == .video || state.filterKind == .audio || selectedMediaCount > 0) {
                Button {
                    if selectedMediaCount == 0 {
                        state.selectedIDs = Set(state.filteredItems.filter(\.isMedia).map(\.url))
                    }
                    state.activeSheet = .converter
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: "film")
                            .font(.system(size: 11, weight: .semibold))
                        Text(selectedMediaCount > 0 ? "批次影音轉檔 (\(selectedMediaCount) 個)" : "批次影音轉檔 (全部 \(mediaCount) 個)")
                            .font(.system(size: 11, weight: .semibold))
                    }
                    .foregroundColor(.white)
                    .padding(.horizontal, 10)
                    .padding(.vertical, 5)
                    .background(ApplePalette.accentPink)
                    .cornerRadius(7)
                }
                .buttonStyle(.plain)
            }
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 7)
        .background(palette.bgHeader)
    }

    private func countFor(_ kind: FilterKind) -> Int {
        switch kind {
        case .all: return state.allItems.count
        case .image: return state.allItems.filter(\.isImage).count
        case .video: return state.allItems.filter(\.isVideo).count
        case .audio: return state.allItems.filter(\.isAudio).count
        case .document: return state.allItems.filter(\.isDocument).count
        }
    }

    private func symbolFor(_ kind: FilterKind) -> String {
        switch kind {
        case .all: return "square.grid.2x2"
        case .image: return "photo"
        case .video: return "film"
        case .audio: return "music.note"
        case .document: return "doc.text"
        }
    }
}

private struct ThumbnailCardView: View {
    @EnvironmentObject var state: AppState
    @Environment(\.palette) var palette
    let item: MediaItem
    let cardSize: Double
    let isSelected: Bool
    let isMiniPlaying: Bool

    @State private var thumbnail: NSImage?
    @State private var isHovered: Bool = false
    @State private var hoverPlayer: AVPlayer?
    @State private var hoverAudioPlaying: Bool = false
    @State private var hoverSlideImage: NSImage?
    @State private var hoverSlideLabel: String?
    @State private var hoverTask: Task<Void, Never>?

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            ZStack {
                RoundedRectangle(cornerRadius: 10)
                    .fill(palette.bgPill)

                if item.isVideo, state.miniPlayerItem?.url == item.url, let miniPlayer = state.miniPlayer {
                    InlineVideoPlayerView(player: miniPlayer)
                        .frame(width: cardSize - 16, height: cardSize - 38)
                        .clipped()
                        .cornerRadius(8)
                        .allowsHitTesting(false)
                } else if item.isVideo, let hp = hoverPlayer {
                    InlineVideoPlayerView(player: hp)
                        .frame(width: cardSize - 16, height: cardSize - 38)
                        .clipped()
                        .cornerRadius(8)
                        .allowsHitTesting(false)
                } else if let slideImg = hoverSlideImage {
                    Image(nsImage: slideImg)
                        .resizable()
                        .aspectRatio(contentMode: .fit)
                        .frame(width: cardSize - 16, height: cardSize - 38)
                        .clipped()
                        .cornerRadius(8)
                } else if let img = thumbnail {
                    Image(nsImage: img)
                        .resizable()
                        .aspectRatio(contentMode: item.isDocument ? .fit : .fill)
                        .frame(width: cardSize - 16, height: cardSize - 38)
                        .clipped()
                        .cornerRadius(8)
                } else {
                    VStack(spacing: 6) {
                        Image(systemName: item.kind.symbol)
                            .font(.system(size: 30))
                            .foregroundColor(item.kind.badgeColor.opacity(0.85))
                        Text(item.fileExtension.uppercased())
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(palette.textSecondary)
                    }
                }

                // Top-left format pill for non-JPEG or docs/media
                VStack {
                    HStack {
                        if item.isDocument || item.isMedia || ["heic", "webp", "avif", "raw", "dng", "cr2", "arw", "nef"].contains(item.fileExtension) {
                            Text(item.fileExtension.uppercased())
                                .font(.system(size: 9, weight: .bold))
                                .foregroundColor(.white)
                                .padding(.horizontal, 5)
                                .padding(.vertical, 2)
                                .background(item.kind.badgeColor.opacity(0.9))
                                .cornerRadius(4)
                        }
                        Spacer()
                        if isSelected {
                            Image(systemName: "checkmark.circle.fill")
                                .font(.system(size: 16))
                                .foregroundColor(ApplePalette.accentBlue)
                                .background(Circle().fill(Color.white).padding(2))
                        }
                    }
                    Spacer()
                    if hoverPlayer != nil || hoverAudioPlaying || hoverSlideLabel != nil || item.formattedDuration != nil {
                        HStack {
                            if hoverPlayer != nil && item.isVideo {
                                HStack(spacing: 3) {
                                    Image(systemName: "speaker.slash.fill")
                                    Text("預覽")
                                }
                                .font(.system(size: 9, weight: .semibold))
                                .foregroundColor(.white)
                                .padding(.horizontal, 5)
                                .padding(.vertical, 2)
                                .background(Color.black.opacity(0.65))
                                .cornerRadius(4)
                            } else if hoverAudioPlaying {
                                HStack(spacing: 3) {
                                    Image(systemName: "waveform")
                                    Text("試聽中")
                                }
                                .font(.system(size: 9, weight: .semibold))
                                .foregroundColor(.white)
                                .padding(.horizontal, 5)
                                .padding(.vertical, 2)
                                .background(ApplePalette.accentGreen.opacity(0.9))
                                .cornerRadius(4)
                            } else if let label = hoverSlideLabel {
                                Text(label)
                                    .font(.system(size: 9, weight: .semibold))
                                    .foregroundColor(.white)
                                    .padding(.horizontal, 5)
                                    .padding(.vertical, 2)
                                    .background(ApplePalette.accentOrange.opacity(0.9))
                                    .cornerRadius(4)
                            }
                            Spacer()
                            if let dur = item.formattedDuration {
                                Text(dur)
                                    .font(.system(size: 10, weight: .semibold, design: .monospaced))
                                    .foregroundColor(.white)
                                    .padding(.horizontal, 5)
                                    .padding(.vertical, 2)
                                    .background(Color.black.opacity(0.7))
                                    .cornerRadius(4)
                            }
                        }
                    }
                }
                .padding(6)

                if item.isMedia && hoverPlayer == nil && !hoverAudioPlaying && (isHovered || (isMiniPlaying && item.isAudio)) {
                    Image(systemName: isMiniPlaying ? "pause.circle.fill" : "play.circle.fill")
                        .font(.system(size: 36))
                        .foregroundColor(.white)
                        .shadow(color: .black.opacity(0.45), radius: 6)
                }
            }
            .frame(width: cardSize - 16, height: cardSize - 38)

            HStack(spacing: 4) {
                Text(item.fileName)
                    .font(.system(size: 11, weight: .medium))
                    .foregroundColor(palette.textPrimary)
                    .lineLimit(1)
                    .truncationMode(.middle)
                Spacer()
                Text(item.formattedSize)
                    .font(.system(size: 9))
                    .foregroundColor(palette.textSecondary)
            }
            .padding(.horizontal, 2)
        }
        .padding(8)
        .frame(width: cardSize)
        .background(palette.bgCard)
        .cornerRadius(14)
        .overlay(
            RoundedRectangle(cornerRadius: 14)
                .stroke(isSelected ? ApplePalette.accentBlue : (isHovered ? palette.borderSubtle.opacity(1.5) : palette.borderSubtle), lineWidth: isSelected ? 2.5 : 1)
        )
        .shadow(color: Color.black.opacity(palette.isDark ? 0.25 : 0.05), radius: isHovered ? 8 : 3, y: 2)
        .onHover { hovering in
            isHovered = hovering
            handleHoverPreview(hovering)
        }
        .onChange(of: state.miniPlayerItem?.url) { activeURL in
            if activeURL == item.url {
                stopHoverPreview()
            }
        }
        .onDisappear {
            stopHoverPreview()
        }
        .task(id: item.url) {
            if let cached = ThumbnailService.shared.cachedThumbnail(for: item.url, size: 360) {
                thumbnail = cached
            } else {
                thumbnail = await ThumbnailService.shared.loadThumbnail(for: item, maxPixelSize: 360)
            }
            if item.isMedia && item.durationSeconds == nil {
                if let dur = await ThumbnailService.shared.loadDuration(for: item.url) {
                    state.updateDuration(for: item.url, seconds: dur)
                }
            }
        }
    }

    private func handleHoverPreview(_ hovering: Bool) {
        if !hovering {
            stopHoverPreview()
            return
        }
        guard state.miniPlayerItem?.url != item.url else { return }
        hoverTask?.cancel()
        let url = item.url

        // 1. Video hover preview (muted, loops 8s)
        if item.isVideo && MediaTypeRegistry.nativeVideoExtensions.contains(item.fileExtension) {
            hoverTask = Task { @MainActor in
                try? await Task.sleep(nanoseconds: 200_000_000)
                guard !Task.isCancelled, isHovered, state.miniPlayerItem?.url != url else { return }
                let p = AVPlayer(url: url)
                p.isMuted = true
                p.actionAtItemEnd = .none
                hoverPlayer = p
                p.play()
                while !Task.isCancelled {
                    try? await Task.sleep(nanoseconds: 8_000_000_000)
                    guard !Task.isCancelled, hoverPlayer === p else { break }
                    await p.seek(to: .zero)
                    p.play()
                }
            }
            return
        }

        // 2. Audio (MP3 / M4A / WAV / FLAC / AAC) hover preview (audible, loops 15s)
        if item.isAudio && MediaTypeRegistry.nativeAudioExtensions.contains(item.fileExtension) {
            hoverTask = Task { @MainActor in
                try? await Task.sleep(nanoseconds: 250_000_000)
                guard !Task.isCancelled, isHovered, state.miniPlayerItem?.url != url else { return }
                let p = AVPlayer(url: url)
                p.isMuted = false
                p.actionAtItemEnd = .none
                hoverPlayer = p
                hoverAudioPlaying = true
                p.play()
                while !Task.isCancelled {
                    try? await Task.sleep(nanoseconds: 15_000_000_000)
                    guard !Task.isCancelled, hoverPlayer === p else { break }
                    await p.seek(to: .zero)
                    p.play()
                }
            }
            return
        }

        // 3. PDF hover auto-flip preview (100% real PDFKit page rendering; PPTX keeps its real QuickLook cover)
        if item.isPDF {
            hoverTask = Task { @MainActor in
                try? await Task.sleep(nanoseconds: 250_000_000)
                guard !Task.isCancelled, isHovered else { return }
                let deck = await SlideDeckService.shared.loadSlides(for: url, maxPages: 6, targetWidth: 360)
                guard !Task.isCancelled, isHovered, deck.pages.count > 1 else { return }
                var idx = 0
                while !Task.isCancelled && isHovered {
                    hoverSlideImage = deck.pages[idx]
                    hoverSlideLabel = "第 \(idx + 1)/\(deck.totalCount) 頁"
                    try? await Task.sleep(nanoseconds: 1_400_000_000)
                    idx = (idx + 1) % deck.pages.count
                }
            }
        }
    }

    private func stopHoverPreview() {
        hoverTask?.cancel()
        hoverTask = nil
        hoverPlayer?.pause()
        hoverPlayer = nil
        hoverAudioPlaying = false
        hoverSlideImage = nil
        hoverSlideLabel = nil
    }
}

private struct InlineVideoPlayerView: NSViewRepresentable {
    let player: AVPlayer

    func makeNSView(context: Context) -> PlayerLayerHostView {
        let view = PlayerLayerHostView()
        view.playerLayer.player = player
        return view
    }

    func updateNSView(_ nsView: PlayerLayerHostView, context: Context) {
        if nsView.playerLayer.player !== player {
            nsView.playerLayer.player = player
        }
    }
}

private final class PlayerLayerHostView: NSView {
    let playerLayer = AVPlayerLayer()

    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        playerLayer.videoGravity = .resizeAspectFill
        layer = playerLayer
        wantsLayer = true
    }

    required init?(coder: NSCoder) { fatalError() }

    override func layout() {
        super.layout()
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        playerLayer.frame = bounds
        CATransaction.commit()
    }
}
