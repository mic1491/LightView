import Foundation
import SwiftUI
import AppKit
import AVFoundation

@MainActor
final class AppState: ObservableObject {
    @Published var isDarkMode: Bool = false {
        didSet { UserDefaults.standard.set(isDarkMode, forKey: "lv_dark_mode") }
    }
    @Published var currentFolder: URL?
    @Published var favorites: [FolderFavorite] = []
    @Published var folderTree: [FolderNode] = []
    @Published var includeSubfolders: Bool = false {
        didSet { reloadCurrentFolder() }
    }

    @Published var allItems: [MediaItem] = []
    @Published var filteredItems: [MediaItem] = []
    @Published var selectedIDs: Set<URL> = []
    @Published var activeItem: MediaItem?
    @Published var isGridMode: Bool = true
    @Published var isLoadingFolder: Bool = false

    @Published var searchText: String = "" { didSet { applyFilterAndSort() } }
    @Published var filterKind: FilterKind = .all { didSet { applyFilterAndSort() } }
    @Published var sortOption: SortOption = .nameAsc { didSet { applyFilterAndSort() } }
    @Published var thumbnailSize: Double = 180

    @Published var adjustments: [URL: PhotoAdjustment] = [:]
    @Published var showInspector: Bool = false
    @Published var showSidebar: Bool = true
    @Published var activeSheet: ActiveSheet?
    @Published var isSlideshowPresented: Bool = false
    @Published var slideshowShowClock: Bool = false
    @Published var presentationItem: MediaItem?
    @Published var statusMessage: String = "就緒"
    @Published var statusIsError: Bool = false

    // Inline mini player for grid mode
    @Published var miniPlayerItem: MediaItem?
    @Published var miniPlayer: AVPlayer?
    @Published var miniPlayerIsPlaying: Bool = false

    private var scanTask: Task<Void, Never>?

    var palette: ApplePalette { ApplePalette(isDark: isDarkMode) }

    var currentAdjustment: PhotoAdjustment {
        guard let item = activeItem ?? primarySelectedItem else { return PhotoAdjustment() }
        return adjustments[item.url] ?? PhotoAdjustment()
    }

    var primarySelectedItem: MediaItem? {
        if let active = activeItem { return active }
        if let first = selectedIDs.first {
            return filteredItems.first(where: { $0.url == first })
        }
        return nil
    }

    var selectedItems: [MediaItem] {
        filteredItems.filter { selectedIDs.contains($0.url) }
    }

    var selectedImageURLs: [URL] {
        let sel = selectedItems.filter(\.isImage).map(\.url)
        if !sel.isEmpty { return sel }
        if let act = activeItem, act.isImage { return [act.url] }
        return filteredItems.filter(\.isImage).map(\.url)
    }

    var selectedMediaURLs: [URL] {
        let sel = selectedItems.filter(\.isMedia).map(\.url)
        if !sel.isEmpty { return sel }
        if let act = activeItem, act.isMedia { return [act.url] }
        return filteredItems.filter(\.isMedia).map(\.url)
    }

    var prefersVideoConverterTab: Bool {
        if let act = activeItem, act.isMedia { return true }
        if !selectedItems.isEmpty && selectedItems.allSatisfy(\.isMedia) { return true }
        if filterKind == .video || filterKind == .audio { return true }
        return false
    }

    init() {
        isDarkMode = UserDefaults.standard.bool(forKey: "lv_dark_mode")
        setupFavorites()
        if let lastPath = UserDefaults.standard.string(forKey: "lv_last_folder"),
           FileManager.default.fileExists(atPath: lastPath) {
            openFolder(URL(fileURLWithPath: lastPath))
        } else if let pics = FileManager.default.urls(for: .picturesDirectory, in: .userDomainMask).first {
            openFolder(pics)
        }
    }

    private func setupFavorites() {
        let fm = FileManager.default
        let home = fm.homeDirectoryForCurrentUser
        let candidates: [(String, String, URL?)] = [
            ("圖片", "photo.on.rectangle.angled", fm.urls(for: .picturesDirectory, in: .userDomainMask).first),
            ("桌面", "menubar.dock.rectangle", fm.urls(for: .desktopDirectory, in: .userDomainMask).first),
            ("下載項目", "arrow.down.circle", fm.urls(for: .downloadsDirectory, in: .userDomainMask).first),
            ("文件", "doc.text", fm.urls(for: .documentDirectory, in: .userDomainMask).first),
            ("影片", "film", fm.urls(for: .moviesDirectory, in: .userDomainMask).first),
            ("音樂", "music.note", fm.urls(for: .musicDirectory, in: .userDomainMask).first),
            ("個人目錄", "house", home)
        ]
        favorites = candidates.compactMap { name, sym, url in
            guard let u = url else { return nil }
            return FolderFavorite(id: u, name: name, symbol: sym, url: u)
        }
    }

    func setStatus(_ message: String, isError: Bool = false) {
        statusMessage = message
        statusIsError = isError
    }

    func chooseFolderPanel() {
        let panel = NSOpenPanel()
        panel.canChooseFiles = true
        panel.canChooseDirectories = true
        panel.allowsMultipleSelection = false
        panel.prompt = "開啟"
        panel.message = "選擇要瀏覽的資料夾或檔案"
        if panel.runModal() == .OK, let url = panel.url {
            openExternalURL(url)
        }
    }

    func openExternalURL(_ url: URL) {
        var isDir: ObjCBool = false
        guard FileManager.default.fileExists(atPath: url.path, isDirectory: &isDir) else { return }
        if isDir.boolValue {
            openFolder(url)
        } else {
            let folder = url.deletingLastPathComponent()
            openFolder(folder, selectAndOpen: url)
        }
    }

    func openFolder(_ url: URL, selectAndOpen targetFile: URL? = nil) {
        stopMiniPlayer()
        currentFolder = url
        UserDefaults.standard.set(url.path, forKey: "lv_last_folder")
        folderTree = FolderNode.loadChildren(of: url)
        selectedIDs.removeAll()
        if targetFile == nil {
            activeItem = nil
            isGridMode = true
        }
        reloadCurrentFolder(selectAndOpen: targetFile)
    }

    func reloadCurrentFolder(selectAndOpen targetFile: URL? = nil) {
        guard let folder = currentFolder else { return }
        scanTask?.cancel()
        isLoadingFolder = true
        let recursive = includeSubfolders

        scanTask = Task.detached(priority: .userInitiated) {
            let scanned = Self.scanDirectory(folder: folder, recursive: recursive)
            if Task.isCancelled { return }

            await MainActor.run { [weak self] in
                guard let self else { return }
                self.allItems = scanned
                self.isLoadingFolder = false
                self.applyFilterAndSort()
                self.setStatus("已載入 \(scanned.count) 個檔案 · \(folder.lastPathComponent)")

                if let target = targetFile, let matched = self.filteredItems.first(where: { $0.url == target }) {
                    self.selectedIDs = [matched.url]
                    self.activeItem = matched
                    self.isGridMode = false
                }
            }
        }
    }

    nonisolated private static func scanDirectory(folder: URL, recursive: Bool) -> [MediaItem] {
        let fm = FileManager.default
        let keys: [URLResourceKey] = [.fileSizeKey, .contentModificationDateKey, .isRegularFileKey, .isHiddenKey]
        var results: [MediaItem] = []

        if recursive {
            if let enumerator = fm.enumerator(at: folder, includingPropertiesForKeys: keys, options: [.skipsHiddenFiles, .skipsPackageDescendants]) {
                for case let fileURL as URL in enumerator {
                    if let item = Self.makeItem(from: fileURL) {
                        results.append(item)
                    }
                }
            }
        } else if let entries = try? fm.contentsOfDirectory(at: folder, includingPropertiesForKeys: keys, options: [.skipsHiddenFiles]) {
            for fileURL in entries {
                if let item = Self.makeItem(from: fileURL) {
                    results.append(item)
                }
            }
        }
        return results
    }

    nonisolated private static func makeItem(from url: URL) -> MediaItem? {
        guard let kind = MediaTypeRegistry.kind(for: url) else { return nil }
        guard let vals = try? url.resourceValues(forKeys: [.isRegularFileKey, .fileSizeKey, .contentModificationDateKey]),
              vals.isRegularFile == true else { return nil }
        return MediaItem(
            id: url,
            url: url,
            fileName: url.lastPathComponent,
            fileExtension: url.pathExtension.lowercased(),
            fileSize: Int64(vals.fileSize ?? 0),
            modifiedDate: vals.contentModificationDate ?? .distantPast,
            kind: kind,
            durationSeconds: nil
        )
    }

    func applyFilterAndSort() {
        let query = searchText.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        var list = allItems.filter { item in
            switch filterKind {
            case .all: break
            case .image: if !item.isImage { return false }
            case .video: if !item.isVideo { return false }
            case .audio: if !item.isAudio { return false }
            case .document: if !item.isDocument { return false }
            }
            if !query.isEmpty && !item.fileName.lowercased().contains(query) {
                return false
            }
            return true
        }

        switch sortOption {
        case .nameAsc:
            list.sort { $0.fileName.localizedStandardCompare($1.fileName) == .orderedAscending }
        case .nameDesc:
            list.sort { $0.fileName.localizedStandardCompare($1.fileName) == .orderedDescending }
        case .dateDesc:
            list.sort { $0.modifiedDate > $1.modifiedDate }
        case .dateAsc:
            list.sort { $0.modifiedDate < $1.modifiedDate }
        case .sizeDesc:
            list.sort { $0.fileSize > $1.fileSize }
        }
        filteredItems = list
    }

    // MARK: - Selection & Navigation

    func handleClick(on item: MediaItem, modifiers: NSEvent.ModifierFlags) {
        if modifiers.contains(.command) {
            if selectedIDs.contains(item.url) {
                selectedIDs.remove(item.url)
            } else {
                selectedIDs.insert(item.url)
            }
        } else if modifiers.contains(.shift),
                  let lastURL = activeItem?.url ?? selectedIDs.first,
                  let i1 = filteredItems.firstIndex(where: { $0.url == lastURL }),
                  let i2 = filteredItems.firstIndex(where: { $0.url == item.url }) {
            let range = min(i1, i2)...max(i1, i2)
            selectedIDs = Set(filteredItems[range].map(\.url))
        } else {
            selectedIDs = [item.url]
        }
        activeItem = item
        if isGridMode && item.isMedia {
            startMiniPlayer(for: item)
        }
    }

    func openItem(_ item: MediaItem) {
        stopMiniPlayer()
        activeItem = item
        selectedIDs = [item.url]
        isGridMode = false
    }

    func returnToGrid() {
        isGridMode = true
    }

    func navigate(delta: Int) {
        guard !filteredItems.isEmpty else { return }
        guard let current = activeItem ?? primarySelectedItem,
              let idx = filteredItems.firstIndex(where: { $0.url == current.url }) else {
            let first = filteredItems[0]
            activeItem = first
            selectedIDs = [first.url]
            return
        }
        let nextIdx = (idx + delta + filteredItems.count) % filteredItems.count
        let next = filteredItems[nextIdx]
        activeItem = next
        selectedIDs = [next.url]
    }

    func selectAll() {
        selectedIDs = Set(filteredItems.map(\.url))
    }

    // MARK: - Mini Player (Inline Grid Preview)

    func startMiniPlayer(for item: MediaItem) {
        if miniPlayerItem?.url == item.url {
            toggleMiniPlayer()
            return
        }
        stopMiniPlayer()
        let player = AVPlayer(url: item.url)
        miniPlayerItem = item
        miniPlayer = player
        miniPlayerIsPlaying = true
        player.play()
    }

    func toggleMiniPlayer() {
        guard let player = miniPlayer else { return }
        if miniPlayerIsPlaying {
            player.pause()
            miniPlayerIsPlaying = false
        } else {
            player.play()
            miniPlayerIsPlaying = true
        }
    }

    func stopMiniPlayer() {
        miniPlayer?.pause()
        miniPlayer = nil
        miniPlayerItem = nil
        miniPlayerIsPlaying = false
    }

    // MARK: - Adjustments

    func updateAdjustment(for url: URL, _ transform: (inout PhotoAdjustment) -> Void) {
        var adj = adjustments[url] ?? PhotoAdjustment()
        transform(&adj)
        adjustments[url] = adj
    }

    func rotateActive(by degrees: Int) {
        guard let item = activeItem ?? primarySelectedItem else { return }
        updateAdjustment(for: item.url) { adj in
            adj.rotation = (adj.rotation + degrees + 360) % 360
        }
    }

    func resetActiveAdjustment() {
        guard let item = activeItem ?? primarySelectedItem else { return }
        adjustments[item.url] = PhotoAdjustment()
    }

    // MARK: - File Operations

    func revealInFinder(_ urls: [URL]) {
        guard !urls.isEmpty else { return }
        NSWorkspace.shared.activateFileViewerSelecting(urls)
    }

    func openWithDefaultApp(_ url: URL) {
        NSWorkspace.shared.open(url)
    }

    func copySelectedFiles() {
        let urls = selectedItems.isEmpty ? (activeItem.map { [$0.url] } ?? []) : selectedItems.map(\.url)
        guard !urls.isEmpty else { return }
        let pb = NSPasteboard.general
        pb.clearContents()
        pb.writeObjects(urls as [NSURL])
        setStatus("已複製 \(urls.count) 個項目")
    }

    func trashSelectedFiles() {
        let targets = selectedItems.isEmpty ? (activeItem.map { [$0] } ?? []) : selectedItems
        guard !targets.isEmpty else { return }
        var trashed = 0
        for item in targets {
            do {
                try FileManager.default.trashItem(at: item.url, resultingItemURL: nil)
                trashed += 1
            } catch {
                setStatus("刪除失敗：\(error.localizedDescription)", isError: true)
            }
        }
        if trashed > 0 {
            if let act = activeItem, targets.contains(where: { $0.url == act.url }) {
                activeItem = nil
                isGridMode = true
            }
            selectedIDs.removeAll()
            reloadCurrentFolder()
            setStatus("已將 \(trashed) 個項目移至垃圾桶")
        }
    }

    func startSlideshow(showClock: Bool = false) {
        // If a PDF / PPT / PPTX is active or selected, launch slide presentation mode!
        if !showClock, let doc = (activeItem ?? primarySelectedItem), doc.isSlideDocument {
            startPresentation(for: doc)
            return
        }
        guard filteredItems.contains(where: \.isImage) else {
            if let firstDoc = filteredItems.first(where: \.isSlideDocument) {
                startPresentation(for: firstDoc)
                return
            }
            setStatus("目前資料夾沒有可播放的照片或簡報", isError: true)
            return
        }
        stopMiniPlayer()
        slideshowShowClock = showClock
        isSlideshowPresented = true
    }

    func startPresentation(for item: MediaItem) {
        stopMiniPlayer()
        presentationItem = item
    }

    var installedPresentationAppName: String? {
        if FileManager.default.fileExists(atPath: "/Applications/Microsoft PowerPoint.app") {
            return "Microsoft PowerPoint"
        }
        if FileManager.default.fileExists(atPath: "/Applications/Keynote.app") {
            return "Keynote"
        }
        return nil
    }

    func playPresentationInNativeApp(_ url: URL) {
        let escapedPath = url.path
            .replacingOccurrences(of: "\\", with: "\\\\")
            .replacingOccurrences(of: "\"", with: "\\\"")

        if FileManager.default.fileExists(atPath: "/Applications/Microsoft PowerPoint.app") {
            let script = """
            tell application "Microsoft PowerPoint"
                activate
                open POSIX file "\(escapedPath)"
                delay 0.6
                try
                    run slide show (slide show settings of active presentation)
                end try
            end tell
            """
            runAppleScriptOrFallback(script, fallbackURL: url)
            setStatus("已呼叫 Microsoft PowerPoint 播放簡報")
            return
        }

        if FileManager.default.fileExists(atPath: "/Applications/Keynote.app") {
            let script = """
            tell application "Keynote"
                activate
                set doc to open POSIX file "\(escapedPath)"
                delay 0.5
                try
                    start doc
                end try
            end tell
            """
            runAppleScriptOrFallback(script, fallbackURL: url)
            setStatus("已呼叫 Keynote 播放簡報")
            return
        }

        NSWorkspace.shared.open(url)
    }

    private func runAppleScriptOrFallback(_ source: String, fallbackURL: URL) {
        DispatchQueue.global(qos: .userInitiated).async {
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
            p.arguments = ["-e", source]
            p.standardOutput = FileHandle.nullDevice
            p.standardError = FileHandle.nullDevice
            do {
                try p.run()
                p.waitUntilExit()
                if p.terminationStatus != 0 {
                    DispatchQueue.main.async {
                        NSWorkspace.shared.open(fallbackURL)
                    }
                }
            } catch {
                DispatchQueue.main.async {
                    NSWorkspace.shared.open(fallbackURL)
                }
            }
        }
    }

    func updateDuration(for url: URL, seconds: Double) {
        if let idx = allItems.firstIndex(where: { $0.url == url }) {
            allItems[idx].durationSeconds = seconds
        }
        if let idx = filteredItems.firstIndex(where: { $0.url == url }) {
            filteredItems[idx].durationSeconds = seconds
        }
    }
}
