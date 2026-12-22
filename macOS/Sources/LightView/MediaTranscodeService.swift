import Foundation
import AVFoundation

enum VideoExportFormat: String, CaseIterable, Identifiable {
    case mp4H264 = "MP4 (H.264)"
    case mp4HEVC = "MP4 (HEVC)"
    case mov = "MOV"
    case m4a = "純音訊 M4A"
    case mp3 = "純音訊 MP3"
    case gif = "動態 GIF"
    case webm = "WebM"

    var id: String { rawValue }

    var ext: String {
        switch self {
        case .mp4H264, .mp4HEVC: return "mp4"
        case .mov: return "mov"
        case .m4a: return "m4a"
        case .mp3: return "mp3"
        case .gif: return "gif"
        case .webm: return "webm"
        }
    }

    var requiresFFmpeg: Bool {
        switch self {
        case .mp3, .gif, .webm: return true
        default: return false
        }
    }

    var isAudioOnly: Bool {
        self == .m4a || self == .mp3
    }
}

enum VideoResolutionPreset: String, CaseIterable, Identifiable {
    case original = "原尺寸"
    case p480 = "480p"
    case p720 = "720p"
    case p1080 = "1080p"
    case p4k = "4K"

    var id: String { rawValue }

    var maxHeight: Int? {
        switch self {
        case .original: return nil
        case .p480: return 480
        case .p720: return 720
        case .p1080: return 1080
        case .p4k: return 2160
        }
    }

    var hint: String {
        switch self {
        case .original: return "維持原始解析度"
        case .p480: return "高度 480px（最省空間 / LINE 傳檔）"
        case .p720: return "高度 720px（HD 1280×720 常用）"
        case .p1080: return "高度 1080px（Full HD 1920×1080）"
        case .p4k: return "高度 2160px（4K UHD）"
        }
    }
}

final class MediaTranscodeService: @unchecked Sendable {
    static let shared = MediaTranscodeService()

    private init() {}

    var appSupportBinDir: URL {
        let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
            ?? FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Application Support")
        return base.appendingPathComponent("LightView/bin", isDirectory: true)
    }

    var installedFFmpegURL: URL? {
        let candidates = [
            appSupportBinDir.appendingPathComponent("ffmpeg"),
            URL(fileURLWithPath: "/opt/homebrew/bin/ffmpeg"),
            URL(fileURLWithPath: "/usr/local/bin/ffmpeg")
        ]
        for url in candidates {
            if FileManager.default.isExecutableFile(atPath: url.path) {
                return url
            }
        }
        return nil
    }

    var isFFmpegAvailable: Bool {
        installedFFmpegURL != nil
    }

    // MARK: - Auto-Download Static macOS FFmpeg

    func downloadAndInstallFFmpeg(statusHandler: @escaping @Sendable (String) -> Void) async throws -> URL {
        #if arch(arm64)
        let downloadURLs = [
            URL(string: "https://ffmpeg.martin-riedl.de/redirect/latest/macos/arm64/release/ffmpeg.zip")!
        ]
        let archLabel = "Apple Silicon (arm64)"
        #else
        let downloadURLs = [
            URL(string: "https://ffmpeg.martin-riedl.de/redirect/latest/macos/amd64/release/ffmpeg.zip")!,
            URL(string: "https://evermeet.cx/ffmpeg/getrelease/zip")!
        ]
        let archLabel = "Intel (x86_64)"
        #endif

        statusHandler("正在下載 macOS \(archLabel) FFmpeg 靜態引擎…")

        var downloadedZip: URL?
        var lastError: Error?

        for url in downloadURLs {
            do {
                let (tempFile, response) = try await URLSession.shared.download(from: url)
                if let http = response as? HTTPURLResponse, !(200...299).contains(http.statusCode) {
                    throw NSError(domain: "LightView", code: http.statusCode, userInfo: [NSLocalizedDescriptionKey: "下載回應碼 \(http.statusCode)"])
                }
                let stableZip = URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("lv_ffmpeg_\(UUID().uuidString).zip")
                try? FileManager.default.removeItem(at: stableZip)
                try FileManager.default.moveItem(at: tempFile, to: stableZip)
                downloadedZip = stableZip
                break
            } catch {
                lastError = error
            }
        }

        guard let zipURL = downloadedZip else {
            throw lastError ?? NSError(domain: "LightView", code: 10, userInfo: [NSLocalizedDescriptionKey: "FFmpeg 下載失敗，請確認網路連線"])
        }
        defer { try? FileManager.default.removeItem(at: zipURL) }

        statusHandler("正在解壓縮並安裝到 LightView 專屬目錄…")

        let stageDir = URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("lv_ffmpeg_stage_\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: stageDir, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: stageDir) }

        let unzip = Process()
        unzip.executableURL = URL(fileURLWithPath: "/usr/bin/unzip")
        unzip.arguments = ["-qq", "-o", zipURL.path, "-d", stageDir.path]
        try unzip.run()
        unzip.waitUntilExit()

        guard unzip.terminationStatus == 0 else {
            throw NSError(domain: "LightView", code: 11, userInfo: [NSLocalizedDescriptionKey: "解壓 FFmpeg 失敗"])
        }

        // Locate extracted ffmpeg binary
        guard let extracted = findBinary(named: "ffmpeg", in: stageDir) else {
            throw NSError(domain: "LightView", code: 12, userInfo: [NSLocalizedDescriptionKey: "壓縮檔內找不到 ffmpeg 執行檔"])
        }

        try FileManager.default.createDirectory(at: appSupportBinDir, withIntermediateDirectories: true)
        let dest = appSupportBinDir.appendingPathComponent("ffmpeg")
        try? FileManager.default.removeItem(at: dest)
        try FileManager.default.moveItem(at: extracted, to: dest)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: dest.path)

        // Remove quarantine attribute so Gatekeeper does not block execution
        let xattr = Process()
        xattr.executableURL = URL(fileURLWithPath: "/usr/bin/xattr")
        xattr.arguments = ["-dr", "com.apple.quarantine", dest.path]
        xattr.standardOutput = FileHandle.nullDevice
        xattr.standardError = FileHandle.nullDevice
        try? xattr.run()
        xattr.waitUntilExit()

        // Verify executable works
        statusHandler("正在驗證 FFmpeg 引擎…")
        let verify = Process()
        verify.executableURL = dest
        verify.arguments = ["-version"]
        verify.standardOutput = FileHandle.nullDevice
        verify.standardError = FileHandle.nullDevice
        try verify.run()
        verify.waitUntilExit()

        guard verify.terminationStatus == 0 else {
            throw NSError(domain: "LightView", code: 13, userInfo: [NSLocalizedDescriptionKey: "FFmpeg 驗證失敗"])
        }

        statusHandler("✅ FFmpeg 引擎安裝完成！")
        return dest
    }

    private func findBinary(named name: String, in directory: URL) -> URL? {
        guard let en = FileManager.default.enumerator(at: directory, includingPropertiesForKeys: [.isRegularFileKey]) else {
            return nil
        }
        for case let file as URL in en {
            if file.lastPathComponent == name {
                return file
            }
        }
        return nil
    }

    // MARK: - Transcode Entry Point

    func transcode(
        sourceURL: URL,
        destinationURL: URL,
        format: VideoExportFormat,
        resolution: VideoResolutionPreset
    ) async throws {
        try? FileManager.default.removeItem(at: destinationURL)

        let ext = sourceURL.pathExtension.lowercased()
        let isNativeInput = MediaTypeRegistry.nativeVideoExtensions.contains(ext) || MediaTypeRegistry.nativeAudioExtensions.contains(ext)

        if let ffmpeg = installedFFmpegURL {
            try await transcodeWithFFmpeg(
                ffmpegURL: ffmpeg,
                sourceURL: sourceURL,
                destinationURL: destinationURL,
                format: format,
                resolution: resolution
            )
            return
        }

        if format.requiresFFmpeg || !isNativeInput {
            throw NSError(
                domain: "LightView",
                code: 20,
                userInfo: [NSLocalizedDescriptionKey: "此格式需要 FFmpeg 引擎，請先點擊上方「一鍵下載 FFmpeg 引擎」。"]
            )
        }

        try await transcodeNativeAVFoundation(
            sourceURL: sourceURL,
            destinationURL: destinationURL,
            format: format,
            resolution: resolution
        )
    }

    // MARK: - Native AVFoundation Exporter (Zero Downloads)

    private func transcodeNativeAVFoundation(
        sourceURL: URL,
        destinationURL: URL,
        format: VideoExportFormat,
        resolution: VideoResolutionPreset
    ) async throws {
        let asset = AVURLAsset(url: sourceURL)

        let preset: String
        let fileType: AVFileType
        switch format {
        case .m4a:
            preset = AVAssetExportPresetAppleM4A
            fileType = .m4a
        case .mp4HEVC:
            switch resolution {
            case .p1080: preset = AVAssetExportPresetHEVC1920x1080
            case .p4k: preset = AVAssetExportPresetHEVC3840x2160
            default: preset = AVAssetExportPresetHEVCHighestQuality
            }
            fileType = .mp4
        case .mov:
            preset = avPresetForResolution(resolution)
            fileType = .mov
        case .mp4H264:
            preset = avPresetForResolution(resolution)
            fileType = .mp4
        default:
            preset = AVAssetExportPresetHighestQuality
            fileType = .mp4
        }

        guard let exporter = AVAssetExportSession(asset: asset, presetName: preset)
                ?? AVAssetExportSession(asset: asset, presetName: AVAssetExportPresetHighestQuality) else {
            throw NSError(domain: "LightView", code: 21, userInfo: [NSLocalizedDescriptionKey: "無法建立原生轉檔工作階段"])
        }

        exporter.outputURL = destinationURL
        exporter.outputFileType = fileType
        exporter.shouldOptimizeForNetworkUse = true

        await withCheckedContinuation { (cont: CheckedContinuation<Void, Never>) in
            exporter.exportAsynchronously {
                cont.resume()
            }
        }

        if exporter.status != .completed {
            throw exporter.error ?? NSError(domain: "LightView", code: 22, userInfo: [NSLocalizedDescriptionKey: "原生轉檔失敗"])
        }
    }

    private func avPresetForResolution(_ res: VideoResolutionPreset) -> String {
        switch res {
        case .original: return AVAssetExportPresetHighestQuality
        case .p480: return AVAssetExportPreset640x480
        case .p720: return AVAssetExportPreset1280x720
        case .p1080: return AVAssetExportPreset1920x1080
        case .p4k: return AVAssetExportPreset3840x2160
        }
    }

    // MARK: - FFmpeg Exporter (All Formats + GIF + MP3 + WebM)

    private func transcodeWithFFmpeg(
        ffmpegURL: URL,
        sourceURL: URL,
        destinationURL: URL,
        format: VideoExportFormat,
        resolution: VideoResolutionPreset
    ) async throws {
        try await Task.detached(priority: .userInitiated) {
            var args = ["-y", "-hide_banner", "-loglevel", "error", "-i", sourceURL.path]

            let scaleFilter: String? = resolution.maxHeight.map { h in
                "scale=-2:'min(\(h),ih)'"
            }

            switch format {
            case .mp4H264:
                if let vf = scaleFilter { args.append(contentsOf: ["-vf", vf]) }
                args.append(contentsOf: ["-c:v", "libx264", "-preset", "medium", "-crf", "22", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart"])
            case .mp4HEVC:
                if let vf = scaleFilter { args.append(contentsOf: ["-vf", vf]) }
                args.append(contentsOf: ["-c:v", "libx265", "-tag:v", "hvc1", "-crf", "26", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart"])
            case .mov:
                if let vf = scaleFilter { args.append(contentsOf: ["-vf", vf]) }
                args.append(contentsOf: ["-c:v", "libx264", "-crf", "20", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k"])
            case .m4a:
                args.append(contentsOf: ["-vn", "-c:a", "aac", "-b:a", "192k"])
            case .mp3:
                args.append(contentsOf: ["-vn", "-c:a", "libmp3lame", "-q:a", "2"])
            case .gif:
                let gifWidth = min(resolution.maxHeight.map { $0 >= 720 ? 720 : 480 } ?? 540, 720)
                let vf = "fps=12,scale=\(gifWidth):-1:flags=lanczos,split[s0][s1];[s0]palettegen[p];[s1][p]paletteuse"
                args.append(contentsOf: ["-vf", vf, "-loop", "0"])
            case .webm:
                if let vf = scaleFilter { args.append(contentsOf: ["-vf", vf]) }
                args.append(contentsOf: ["-c:v", "libvpx-vp9", "-crf", "32", "-b:v", "0", "-c:a", "libopus"])
            }

            args.append(destinationURL.path)

            let proc = Process()
            proc.executableURL = ffmpegURL
            proc.arguments = args
            let errPipe = Pipe()
            proc.standardError = errPipe
            proc.standardOutput = FileHandle.nullDevice
            try proc.run()
            proc.waitUntilExit()

            if proc.terminationStatus != 0 {
                let errData = errPipe.fileHandleForReading.readDataToEndOfFile()
                let msg = String(data: errData, encoding: .utf8)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? "FFmpeg 轉檔失敗"
                throw NSError(domain: "LightView", code: Int(proc.terminationStatus), userInfo: [NSLocalizedDescriptionKey: msg])
            }
        }.value
    }
}
