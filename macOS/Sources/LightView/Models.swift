import Foundation
import SwiftUI

enum MediaItemKind: String, CaseIterable, Codable {
    case image
    case video
    case audio
    case document

    var label: String {
        switch self {
        case .image: return "照片"
        case .video: return "影片"
        case .audio: return "音樂"
        case .document: return "文件"
        }
    }

    var symbol: String {
        switch self {
        case .image: return "photo"
        case .video: return "film"
        case .audio: return "music.note"
        case .document: return "doc.text"
        }
    }

    var badgeColor: Color {
        switch self {
        case .image: return ApplePalette.accentBlue
        case .video: return ApplePalette.accentPink
        case .audio: return ApplePalette.accentGreen
        case .document: return ApplePalette.accentOrange
        }
    }
}

enum FilterKind: String, CaseIterable, Identifiable {
    case all = "全部"
    case image = "照片"
    case video = "影片"
    case audio = "音樂"
    case document = "文件"

    var id: String { rawValue }
}

enum SortOption: String, CaseIterable, Identifiable {
    case nameAsc = "名稱 A→Z"
    case nameDesc = "名稱 Z→A"
    case dateDesc = "最新修改"
    case dateAsc = "最舊修改"
    case sizeDesc = "檔案由大到小"

    var id: String { rawValue }
}

struct PhotoAdjustment: Equatable, Codable {
    var brightness: Double = 0   // -100...100
    var contrast: Double = 0     // -100...100
    var highlights: Double = 0   // -100...100
    var shadows: Double = 0      // -100...100
    var rotation: Int = 0        // 0, 90, 180, 270

    var hasAdjustments: Bool {
        brightness != 0 || contrast != 0 || highlights != 0 || shadows != 0 || (rotation % 360) != 0
    }

    mutating func reset() {
        brightness = 0
        contrast = 0
        highlights = 0
        shadows = 0
        rotation = 0
    }
}

struct MediaItem: Identifiable, Hashable {
    let id: URL
    let url: URL
    let fileName: String
    let fileExtension: String
    let fileSize: Int64
    let modifiedDate: Date
    let kind: MediaItemKind
    var durationSeconds: Double?

    var isImage: Bool { kind == .image }
    var isVideo: Bool { kind == .video }
    var isAudio: Bool { kind == .audio }
    var isDocument: Bool { kind == .document }
    var isMedia: Bool { isVideo || isAudio }
    var isPDF: Bool { fileExtension == "pdf" }
    var isPresentation: Bool { fileExtension == "pptx" || fileExtension == "ppt" }
    var isSlideDocument: Bool { isPDF || isPresentation }

    var formattedSize: String {
        ByteCountFormatter.string(fromByteCount: fileSize, countStyle: .file)
    }

    var formattedDuration: String? {
        guard let d = durationSeconds, d.isFinite, d > 0 else { return nil }
        let total = Int(d.rounded())
        let h = total / 3600
        let m = (total % 3600) / 60
        let s = total % 60
        return h > 0 ? String(format: "%d:%02d:%02d", h, m, s) : String(format: "%d:%02d", m, s)
    }

    static func == (lhs: MediaItem, rhs: MediaItem) -> Bool {
        lhs.url == rhs.url
    }

    func hash(into hasher: inout Hasher) {
        hasher.combine(url)
    }
}

struct FolderFavorite: Identifiable, Hashable {
    let id: URL
    let name: String
    let symbol: String
    let url: URL
}

struct FolderNode: Identifiable, Hashable {
    let id: URL
    let name: String
    let url: URL
    var children: [FolderNode]?

    static func loadChildren(of url: URL) -> [FolderNode] {
        let fm = FileManager.default
        guard let entries = try? fm.contentsOfDirectory(
            at: url,
            includingPropertiesForKeys: [.isDirectoryKey, .isHiddenKey],
            options: [.skipsHiddenFiles, .skipsPackageDescendants]
        ) else { return [] }

        return entries.compactMap { entry in
            guard let vals = try? entry.resourceValues(forKeys: [.isDirectoryKey]),
                  vals.isDirectory == true else { return nil }
            return FolderNode(id: entry, name: entry.lastPathComponent, url: entry, children: nil)
        }
        .sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
    }
}

enum ExportFormat: String, CaseIterable, Identifiable {
    case jpg = "JPG"
    case png = "PNG"
    case heic = "HEIC"
    case tiff = "TIFF"
    case bmp = "BMP"
    case pdfMerged = "合併 PDF"

    var id: String { rawValue }
    var ext: String {
        switch self {
        case .jpg: return "jpg"
        case .png: return "png"
        case .heic: return "heic"
        case .tiff: return "tiff"
        case .bmp: return "bmp"
        case .pdfMerged: return "pdf"
        }
    }
}

enum WallpaperBgMode: String, CaseIterable, Identifiable {
    case blurredGlass = "毛玻璃模糊"
    case solidColor = "純色背景"

    var id: String { rawValue }
}

struct WallpaperConfig {
    var isPhoneMode: Bool = false
    var targetWidth: Int = 2560
    var targetHeight: Int = 1440
    var scale: Double = 1.0
    var offsetX: Double = 0
    var offsetY: Double = 0
    var bgMode: WallpaperBgMode = .blurredGlass
    var blurStrength: Double = 32
    var bgDarken: Double = 0.08
    var customColor: Color = Color(hex: 0xF0F4F8)
    var drawDropShadow: Bool = true
    var showSafeZone: Bool = true
    var isPhoneHomeScreen: Bool = true
}

enum SlideshowTransition: String, CaseIterable, Identifiable {
    case fade = "淡入淡出"
    case slide = "左右滑動"
    case zoom = "微縮放"

    var id: String { rawValue }
}

enum MediaTypeRegistry {
    static let imageExtensions: Set<String> = [
        "jpg", "jpeg", "jfif", "png", "bmp", "gif", "tif", "tiff",
        "webp", "heic", "heif", "hif", "avif", "jxl", "ico",
        "arw", "cr2", "cr3", "nef", "dng", "orf", "rw2", "raf", "pef", "srw"
    ]

    static let videoExtensions: Set<String> = [
        "mp4", "mkv", "mov", "qt", "avi", "wmv", "flv", "webm",
        "mpg", "mpeg", "m4v", "3gp", "ts", "m2ts", "mts", "vob"
    ]

    static let nativeVideoExtensions: Set<String> = [
        "mp4", "mov", "qt", "m4v", "3gp", "ts"
    ]

    static let nativeAudioExtensions: Set<String> = [
        "mp3", "wav", "flac", "m4a", "aac", "aiff", "caf"
    ]

    static let audioExtensions: Set<String> = [
        "mp3", "wav", "flac", "m4a", "aac", "wma", "ogg", "ac3", "ape", "opus"
    ]

    static let documentExtensions: Set<String> = [
        "pdf", "doc", "docx", "xls", "xlsx", "csv", "ppt", "pptx"
    ]

    static let supportedExtensions: Set<String> =
        imageExtensions.union(videoExtensions).union(audioExtensions).union(documentExtensions)

    static func kind(for url: URL) -> MediaItemKind? {
        let ext = url.pathExtension.lowercased()
        if imageExtensions.contains(ext) { return .image }
        if videoExtensions.contains(ext) { return .video }
        if audioExtensions.contains(ext) { return .audio }
        if documentExtensions.contains(ext) { return .document }
        return nil
    }

    static func isSupported(_ url: URL) -> Bool {
        kind(for: url) != nil
    }
}

enum ActiveSheet: Identifiable {
    case converter
    case wallpaper
    case annotate
    case capture
    case batchTools
    case printStudio

    var id: Int { hashValue }
}
