import SwiftUI
import AppKit

struct MainContentView: View {
    @EnvironmentObject var state: AppState
    @Environment(\.palette) var palette

    var body: some View {
        ZStack {
            VStack(spacing: 0) {
                topToolbar
                Divider().background(palette.borderSubtle)

                HStack(spacing: 0) {
                    if state.showSidebar {
                        SidebarView()
                            .frame(width: 228)
                        Divider().background(palette.borderSubtle)
                    }

                    VStack(spacing: 0) {
                        if state.isGridMode {
                            ThumbnailGridView()
                        } else if let item = state.activeItem {
                            DetailViewerContainer(item: item)
                        } else {
                            ThumbnailGridView()
                        }

                        if let mini = state.miniPlayerItem, state.isGridMode {
                            miniPlayerBar(item: mini)
                        }
                    }
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                }

                Divider().background(palette.borderSubtle)
                bottomStatusBar
            }
            .background(palette.bgWindow)

            if state.isSlideshowPresented {
                SlideshowView(initialShowClock: state.slideshowShowClock)
                    .transition(.opacity)
                    .zIndex(100)
            }

            if let presItem = state.presentationItem {
                PresentationView(item: presItem)
                    .transition(.opacity)
                    .zIndex(110)
            }
        }
        .sheet(item: $state.activeSheet) { sheet in
            switch sheet {
            case .converter:
                ConverterSheet().environmentObject(state)
            case .wallpaper:
                WallpaperSheet().environmentObject(state)
            case .annotate:
                AnnotateSheet().environmentObject(state)
            case .capture:
                CaptureSheet().environmentObject(state)
            case .batchTools:
                BatchToolsSheet().environmentObject(state)
            case .printStudio:
                PrintStudioSheet().environmentObject(state)
            }
        }
        .onDrop(of: [.fileURL], isTargeted: nil) { providers in
            guard let first = providers.first else { return false }
            first.loadItem(forTypeIdentifier: "public.file-url", options: nil) { item, _ in
                if let data = item as? Data, let url = URL(dataRepresentation: data, relativeTo: nil) {
                    DispatchQueue.main.async {
                        state.openExternalURL(url)
                    }
                }
            }
            return true
        }
        // Hidden keyboard shortcuts
        .background(
            Group {
                Button("") {
                    if state.presentationItem != nil { state.presentationItem = nil }
                    else if state.isSlideshowPresented { state.isSlideshowPresented = false }
                    else if !state.isGridMode { state.returnToGrid() }
                }.keyboardShortcut(.escape, modifiers: [])

                Button("") { state.navigate(delta: -1) }.keyboardShortcut(.leftArrow, modifiers: [])
                Button("") { state.navigate(delta: 1) }.keyboardShortcut(.rightArrow, modifiers: [])
                Button("") {
                    if state.isGridMode, let item = state.primarySelectedItem { state.openItem(item) }
                }.keyboardShortcut(.return, modifiers: [])
                Button("") { state.isDarkMode.toggle() }.keyboardShortcut("d", modifiers: [])
                Button("") { state.showInspector.toggle() }.keyboardShortcut("i", modifiers: [])
                Button("") { state.rotateActive(by: -90) }.keyboardShortcut("[", modifiers: [])
                Button("") { state.rotateActive(by: 90) }.keyboardShortcut("]", modifiers: [])
                Button("") { state.showSidebar.toggle() }.keyboardShortcut(.tab, modifiers: [])
            }
            .frame(width: 0, height: 0)
            .opacity(0)
        )
    }

    // MARK: - Top 54px Single-Row Toolbar

    private var topToolbar: some View {
        HStack(spacing: 6) {
            pillButton(icon: "sidebar.left", help: "切換側邊欄 (Tab)") {
                withAnimation(.easeInOut(duration: 0.15)) { state.showSidebar.toggle() }
            }

            if !state.isGridMode {
                pillButton(icon: "square.grid.2x2", title: "縮圖牆", accent: true, help: "返回縮圖牆 (Esc)") {
                    state.returnToGrid()
                }
            }

            pillButton(icon: "folder", title: "開啟", help: "開啟資料夾或檔案 (⌘O)") {
                state.chooseFolderPanel()
            }

            Divider().frame(height: 22).padding(.horizontal, 2)

            if !state.isGridMode, let item = state.activeItem, item.isImage {
                pillButton(icon: "rotate.left", help: "左轉 90° ([)") { state.rotateActive(by: -90) }
                pillButton(icon: "rotate.right", help: "右轉 90° (])") { state.rotateActive(by: 90) }
                pillButton(icon: "slider.horizontal.3", title: "調色", accent: state.showInspector, help: "影像調色與資訊 (I)") {
                    state.showInspector.toggle()
                }
                Divider().frame(height: 22).padding(.horizontal, 2)
            }

            pillButton(icon: "arrow.triangle.2.circlepath", title: "轉檔", help: "萬用圖片轉檔中心 (⌘⇧C)") {
                state.activeSheet = .converter
            }
            pillButton(icon: "desktopcomputer", title: "桌布", help: "智慧桌布工作室") {
                state.activeSheet = .wallpaper
            }
            pillButton(icon: "pencil.and.outline", title: "標註", help: "標註與馬賽克") {
                state.activeSheet = .annotate
            }
            pillButton(icon: "play.rectangle", title: "輪播", help: "開始投影片輪播") {
                state.startSlideshow(showClock: false)
            }
            pillButton(icon: "clock", help: "時鐘螢幕保護輪播") {
                state.startSlideshow(showClock: true)
            }
            pillButton(icon: "camera.viewfinder", title: "截圖", help: "螢幕截圖與錄影 (⌘⇧S)") {
                state.activeSheet = .capture
            }
            pillButton(icon: "wrench.and.screwdriver", help: "批次改名 / 浮水印 / 清 EXIF") {
                state.activeSheet = .batchTools
            }
            pillButton(icon: "printer", help: "列印 (⌘P)") {
                state.activeSheet = .printStudio
            }

            Spacer()

            if state.isGridMode {
                HStack(spacing: 4) {
                    Image(systemName: "magnifyingglass")
                        .font(.caption)
                        .foregroundColor(palette.textSecondary)
                    TextField("搜尋檔名…", text: $state.searchText)
                        .textFieldStyle(.plain)
                        .font(.system(size: 12))
                        .frame(width: 120)
                }
                .padding(.horizontal, 8)
                .padding(.vertical, 5)
                .background(palette.bgPill)
                .cornerRadius(8)

                Menu {
                    ForEach(SortOption.allCases) { opt in
                        Button {
                            state.sortOption = opt
                        } label: {
                            HStack {
                                Text(opt.rawValue)
                                if state.sortOption == opt { Image(systemName: "checkmark") }
                            }
                        }
                    }
                } label: {
                    Image(systemName: "arrow.up.arrow.down")
                        .font(.system(size: 12, weight: .medium))
                        .foregroundColor(palette.textPrimary)
                        .padding(6)
                        .background(palette.bgPill)
                        .cornerRadius(8)
                }
                .menuStyle(.borderlessButton)
                .fixedSize()
                .help("排序方式")
            }

            pillButton(icon: state.isDarkMode ? "sun.max.fill" : "moon.fill", help: "切換白晝 / 暗夜主題 (D)") {
                state.isDarkMode.toggle()
            }
        }
        .padding(.horizontal, 12)
        .frame(height: 54)
        .background(palette.bgHeader)
    }

    private func pillButton(icon: String, title: String? = nil, accent: Bool = false, help: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: 4) {
                Image(systemName: icon)
                    .font(.system(size: 12, weight: .semibold))
                if let t = title {
                    Text(t)
                        .font(.system(size: 12, weight: .medium))
                }
            }
            .foregroundColor(accent ? .white : palette.textPrimary)
            .padding(.horizontal, title == nil ? 8 : 10)
            .padding(.vertical, 6)
            .background(accent ? ApplePalette.accentBlue : palette.bgPill)
            .cornerRadius(8)
        }
        .buttonStyle(.plain)
        .help(help)
    }

    // MARK: - Inline Mini Player Bar

    private func miniPlayerBar(item: MediaItem) -> some View {
        HStack(spacing: 12) {
            Image(systemName: item.isVideo ? "film.fill" : "music.note")
                .foregroundColor(item.kind.badgeColor)
            Text(item.fileName)
                .font(.system(size: 12, weight: .medium))
                .lineLimit(1)
            Spacer()
            Button { state.toggleMiniPlayer() } label: {
                Image(systemName: state.miniPlayerIsPlaying ? "pause.fill" : "play.fill")
            }
            Button("放大檢視") { state.openItem(item) }
                .font(.caption)
            Button { state.stopMiniPlayer() } label: {
                Image(systemName: "xmark")
            }
        }
        .buttonStyle(.plain)
        .padding(.horizontal, 14)
        .padding(.vertical, 8)
        .background(palette.bgHeader)
        .overlay(Divider(), alignment: .top)
    }

    // MARK: - Bottom Status Bar

    private var bottomStatusBar: some View {
        HStack(spacing: 12) {
            Text(state.statusMessage)
                .font(.caption)
                .foregroundColor(state.statusIsError ? .red : palette.textSecondary)
                .lineLimit(1)

            if !state.selectedIDs.isEmpty {
                Text("· 已選取 \(state.selectedIDs.count) 項")
                    .font(.caption)
                    .foregroundColor(ApplePalette.accentBlue)
            }

            Spacer()

            if state.isGridMode {
                HStack(spacing: 6) {
                    Image(systemName: "photo").font(.caption2).foregroundColor(palette.textSecondary)
                    Slider(value: $state.thumbnailSize, in: 110...300, step: 10)
                        .frame(width: 100)
                        .controlSize(.mini)
                    Image(systemName: "photo").font(.caption).foregroundColor(palette.textSecondary)
                }
            }

            Text("v\(AppInfo.version) · macOS")
                .font(.caption2)
                .foregroundColor(palette.textSecondary)
        }
        .padding(.horizontal, 14)
        .frame(height: 28)
        .background(palette.bgHeader)
    }
}
