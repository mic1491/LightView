import Foundation
import AppKit
import AVFoundation
import CoreImage
import ImageIO
import PDFKit
import QuickLookThumbnailing
import UniformTypeIdentifiers

final class ThumbnailService: @unchecked Sendable {
    static let shared = ThumbnailService()

    private let cache = NSCache<NSString, NSImage>()
    private let ciContext = CIContext(options: [.useSoftwareRenderer: false])
    private let queue = DispatchQueue(label: "com.matt.lightview.thumbs", qos: .userInitiated, attributes: .concurrent)

    private init() {
        cache.countLimit = 400
        cache.totalCostLimit = 256 * 1024 * 1024
    }

    func clearCache() {
        cache.removeAllObjects()
    }

    func cachedThumbnail(for url: URL, size: Int) -> NSImage? {
        let key = "\(url.path)#\(size)" as NSString
        return cache.object(forKey: key)
    }

    func loadThumbnail(for item: MediaItem, maxPixelSize: Int = 360) async -> NSImage? {
        let key = "\(item.url.path)#\(maxPixelSize)" as NSString
        if let existing = cache.object(forKey: key) {
            return existing
        }

        let image: NSImage?
        switch item.kind {
        case .image:
            image = await loadImageThumbnail(url: item.url, maxPixelSize: maxPixelSize)
        case .video:
            if let frame = await loadVideoThumbnail(url: item.url, maxPixelSize: maxPixelSize) {
                image = frame
            } else {
                image = await loadQuickLookThumbnail(url: item.url, maxPixelSize: maxPixelSize)
            }
        case .document:
            if item.isPDF, let pdfThumb = await loadPDFThumbnail(url: item.url, maxPixelSize: maxPixelSize) {
                image = pdfThumb
            } else {
                image = await loadQuickLookThumbnail(url: item.url, maxPixelSize: maxPixelSize)
            }
        case .audio:
            image = await loadAudioArtwork(url: item.url, maxPixelSize: maxPixelSize)
        }

        if let img = image {
            cache.setObject(img, forKey: key)
        }
        return image
    }

    private func loadImageThumbnail(url: URL, maxPixelSize: Int) async -> NSImage? {
        await withCheckedContinuation { cont in
            queue.async {
                let opts: [CFString: Any] = [
                    kCGImageSourceCreateThumbnailFromImageAlways: true,
                    kCGImageSourceCreateThumbnailWithTransform: true,
                    kCGImageSourceShouldCacheImmediately: true,
                    kCGImageSourceThumbnailMaxPixelSize: maxPixelSize
                ]
                if let src = CGImageSourceCreateWithURL(url as CFURL, nil),
                   let cg = CGImageSourceCreateThumbnailAtIndex(src, 0, opts as CFDictionary) {
                    cont.resume(returning: NSImage(cgImage: cg, size: NSSize(width: cg.width, height: cg.height)))
                } else {
                    cont.resume(returning: nil)
                }
            }
        }
    }

    private func loadPDFThumbnail(url: URL, maxPixelSize: Int) async -> NSImage? {
        await withCheckedContinuation { cont in
            queue.async {
                guard let doc = PDFDocument(url: url), let page = doc.page(at: 0) else {
                    cont.resume(returning: nil)
                    return
                }
                let thumb = page.thumbnail(of: NSSize(width: maxPixelSize, height: maxPixelSize), for: .mediaBox)
                cont.resume(returning: thumb)
            }
        }
    }

    private func loadVideoThumbnail(url: URL, maxPixelSize: Int) async -> NSImage? {
        let asset = AVURLAsset(url: url)
        let gen = AVAssetImageGenerator(asset: asset)
        gen.appliesPreferredTrackTransform = true
        gen.maximumSize = CGSize(width: maxPixelSize, height: maxPixelSize)
        let time = CMTime(seconds: 0.5, preferredTimescale: 600)
        return await withCheckedContinuation { cont in
            gen.generateCGImagesAsynchronously(forTimes: [NSValue(time: time)]) { _, cg, _, _, _ in
                if let cg = cg {
                    cont.resume(returning: NSImage(cgImage: cg, size: NSSize(width: cg.width, height: cg.height)))
                } else {
                    cont.resume(returning: nil)
                }
            }
        }
    }

    private func loadAudioArtwork(url: URL, maxPixelSize: Int) async -> NSImage? {
        let asset = AVURLAsset(url: url)
        guard let items = try? await asset.load(.commonMetadata) else { return nil }
        for meta in items where meta.commonKey == .commonKeyArtwork {
            if let data = try? await meta.load(.dataValue), let img = NSImage(data: data) {
                return img
            }
        }
        return nil
    }

    private func loadQuickLookThumbnail(url: URL, maxPixelSize: Int) async -> NSImage? {
        let request = QLThumbnailGenerator.Request(
            fileAt: url,
            size: CGSize(width: maxPixelSize, height: maxPixelSize),
            scale: 2.0,
            representationTypes: .thumbnail
        )
        return await withCheckedContinuation { cont in
            QLThumbnailGenerator.shared.generateBestRepresentation(for: request) { rep, _ in
                cont.resume(returning: rep?.nsImage)
            }
        }
    }

    func loadDuration(for url: URL) async -> Double? {
        let asset = AVURLAsset(url: url)
        guard let duration = try? await asset.load(.duration) else { return nil }
        let sec = CMTimeGetSeconds(duration)
        return sec.isFinite && sec > 0 ? sec : nil
    }

    // MARK: - Full Image Loading & CoreImage Adjustments

    func loadFullCGImage(url: URL) -> CGImage? {
        guard let src = CGImageSourceCreateWithURL(url as CFURL, nil) else { return nil }
        let opts: [CFString: Any] = [
            kCGImageSourceCreateThumbnailFromImageAlways: false,
            kCGImageSourceShouldCacheImmediately: true
        ]
        guard let raw = CGImageSourceCreateImageAtIndex(src, 0, opts as CFDictionary) else { return nil }
        let props = CGImageSourceCopyPropertiesAtIndex(src, 0, nil) as? [CFString: Any]
        let orientation = (props?[kCGImagePropertyOrientation] as? UInt32).flatMap(CGImagePropertyOrientation.init(rawValue:)) ?? .up
        guard orientation != .up else { return raw }
        let ci = CIImage(cgImage: raw).oriented(orientation)
        return ciContext.createCGImage(ci, from: ci.extent) ?? raw
    }

    func applyAdjustments(to cgImage: CGImage, adjustment: PhotoAdjustment) -> CGImage {
        guard adjustment.hasAdjustments else { return cgImage }
        var ci = CIImage(cgImage: cgImage)

        if adjustment.brightness != 0 || adjustment.contrast != 0 {
            if let f = CIFilter(name: "CIColorControls") {
                f.setValue(ci, forKey: kCIInputImageKey)
                f.setValue(adjustment.brightness / 250.0, forKey: kCIInputBrightnessKey)
                f.setValue(1.0 + (adjustment.contrast / 100.0) * 0.85, forKey: kCIInputContrastKey)
                if let out = f.outputImage { ci = out }
            }
        }

        if adjustment.highlights != 0 || adjustment.shadows != 0 {
            if let f = CIFilter(name: "CIHighlightShadowAdjust") {
                f.setValue(ci, forKey: kCIInputImageKey)
                f.setValue(1.0 + (adjustment.highlights / 100.0) * 0.6, forKey: "inputHighlightAmount")
                f.setValue((adjustment.shadows / 100.0) * 0.8, forKey: "inputShadowAmount")
                if let out = f.outputImage { ci = out }
            }
        }

        let rot = ((adjustment.rotation % 360) + 360) % 360
        switch rot {
        case 90: ci = ci.oriented(.right)
        case 180: ci = ci.oriented(.down)
        case 270: ci = ci.oriented(.left)
        default: break
        }

        return ciContext.createCGImage(ci, from: ci.extent) ?? cgImage
    }

    // MARK: - Image Export / Batch Conversion

    func convertImage(
        sourceURL: URL,
        to destinationURL: URL,
        format: ExportFormat,
        quality: Double = 0.9,
        maxDimension: Int? = nil,
        stripMetadata: Bool = false,
        adjustment: PhotoAdjustment? = nil,
        watermarkText: String? = nil
    ) throws {
        guard var cg = loadFullCGImage(url: sourceURL) else {
            throw NSError(domain: "LightView", code: 1, userInfo: [NSLocalizedDescriptionKey: "無法讀取圖片：\(sourceURL.lastPathComponent)"])
        }

        if let adj = adjustment, adj.hasAdjustments {
            cg = applyAdjustments(to: cg, adjustment: adj)
        }

        if let maxDim = maxDimension, maxDim > 0 {
            let w = cg.width
            let h = cg.height
            let longest = max(w, h)
            if longest > maxDim {
                let ratio = Double(maxDim) / Double(longest)
                let nw = max(1, Int(Double(w) * ratio))
                let nh = max(1, Int(Double(h) * ratio))
                if let resized = resize(cgImage: cg, width: nw, height: nh, fillWhite: format == .jpg) {
                    cg = resized
                }
            } else if format == .jpg {
                cg = flattenToWhite(cgImage: cg) ?? cg
            }
        } else if format == .jpg {
            cg = flattenToWhite(cgImage: cg) ?? cg
        }

        if let wm = watermarkText, !wm.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            cg = drawWatermark(cgImage: cg, text: wm) ?? cg
        }

        let utType: UTType
        switch format {
        case .jpg: utType = .jpeg
        case .png: utType = .png
        case .heic: utType = .heic
        case .tiff: utType = .tiff
        case .bmp: utType = .bmp
        case .pdfMerged: utType = .jpeg
        }

        guard let dest = CGImageDestinationCreateWithURL(destinationURL as CFURL, utType.identifier as CFString, 1, nil) else {
            throw NSError(domain: "LightView", code: 2, userInfo: [NSLocalizedDescriptionKey: "無法建立輸出檔案"])
        }

        var props: [CFString: Any] = [
            kCGImageDestinationLossyCompressionQuality: quality
        ]
        if !stripMetadata, let src = CGImageSourceCreateWithURL(sourceURL as CFURL, nil),
           let meta = CGImageSourceCopyPropertiesAtIndex(src, 0, nil) as? [CFString: Any] {
            for (k, v) in meta where k != kCGImagePropertyOrientation {
                props[k] = v
            }
        }

        CGImageDestinationAddImage(dest, cg, props as CFDictionary)
        if !CGImageDestinationFinalize(dest) {
            throw NSError(domain: "LightView", code: 3, userInfo: [NSLocalizedDescriptionKey: "寫入圖片失敗"])
        }
    }

    func mergeImagesToPDF(urls: [URL], outputURL: URL) throws {
        let doc = PDFDocument()
        var idx = 0
        for url in urls {
            guard let cg = loadFullCGImage(url: url) else { continue }
            let nsImg = NSImage(cgImage: cg, size: NSSize(width: cg.width, height: cg.height))
            if let page = PDFPage(image: nsImg) {
                doc.insert(page, at: idx)
                idx += 1
            }
        }
        guard idx > 0 else {
            throw NSError(domain: "LightView", code: 4, userInfo: [NSLocalizedDescriptionKey: "沒有可合併的圖片"])
        }
        guard doc.write(to: outputURL) else {
            throw NSError(domain: "LightView", code: 5, userInfo: [NSLocalizedDescriptionKey: "PDF 儲存失敗"])
        }
    }

    private func resize(cgImage: CGImage, width: Int, height: Int, fillWhite: Bool) -> CGImage? {
        let cs = CGColorSpaceCreateDeviceRGB()
        let alpha: CGImageAlphaInfo = fillWhite ? .noneSkipLast : .premultipliedLast
        guard let ctx = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0, space: cs, bitmapInfo: alpha.rawValue) else {
            return nil
        }
        if fillWhite {
            ctx.setFillColor(NSColor.white.cgColor)
            ctx.fill(CGRect(x: 0, y: 0, width: width, height: height))
        }
        ctx.interpolationQuality = .high
        ctx.draw(cgImage, in: CGRect(x: 0, y: 0, width: width, height: height))
        return ctx.makeImage()
    }

    private func flattenToWhite(cgImage: CGImage) -> CGImage? {
        resize(cgImage: cgImage, width: cgImage.width, height: cgImage.height, fillWhite: true)
    }

    private func drawWatermark(cgImage: CGImage, text: String) -> CGImage? {
        let w = CGFloat(cgImage.width)
        let h = CGFloat(cgImage.height)
        let img = NSImage(size: NSSize(width: w, height: h))
        img.lockFocus()
        defer { img.unlockFocus() }
        NSImage(cgImage: cgImage, size: NSSize(width: w, height: h)).draw(in: NSRect(x: 0, y: 0, width: w, height: h))
        let fontSize = max(18, min(w, h) * 0.038)
        let font = NSFont.systemFont(ofSize: fontSize, weight: .semibold)
        let attrs: [NSAttributedString.Key: Any] = [
            .font: font,
            .foregroundColor: NSColor.white.withAlphaComponent(0.75)
        ]
        let shadowAttrs: [NSAttributedString.Key: Any] = [
            .font: font,
            .foregroundColor: NSColor.black.withAlphaComponent(0.45)
        ]
        let str = NSString(string: text)
        let sz = str.size(withAttributes: attrs)
        let margin = max(16, fontSize * 0.8)
        let pt = NSPoint(x: w - sz.width - margin, y: margin)
        str.draw(at: NSPoint(x: pt.x + 2, y: pt.y - 2), withAttributes: shadowAttrs)
        str.draw(at: pt, withAttributes: attrs)
        return img.cgImage(forProposedRect: nil, context: nil, hints: nil)
    }

    // MARK: - Wallpaper Rendering

    func renderWallpaper(source: CGImage, config: WallpaperConfig) -> CGImage? {
        let w = CGFloat(config.targetWidth)
        let h = CGFloat(config.targetHeight)
        let canvasRect = CGRect(x: 0, y: 0, width: w, height: h)
        let cs = CGColorSpaceCreateDeviceRGB()
        guard let ctx = CGContext(data: nil, width: config.targetWidth, height: config.targetHeight, bitsPerComponent: 8, bytesPerRow: 0, space: cs, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else {
            return nil
        }

        if config.bgMode == .blurredGlass {
            let ci = CIImage(cgImage: source)
            let sx = w / ci.extent.width
            let sy = h / ci.extent.height
            let fillScale = max(sx, sy) * 1.1
            let scaled = ci.transformed(by: CGAffineTransform(scaleX: fillScale, y: fillScale))
            let cx = (scaled.extent.width - w) / 2
            let cy = (scaled.extent.height - h) / 2
            let cropped = scaled.cropped(to: CGRect(x: scaled.extent.minX + cx, y: scaled.extent.minY + cy, width: w, height: h))
            let blurred = cropped.clampedToExtent().applyingGaussianBlur(sigma: config.blurStrength).cropped(to: cropped.extent)
            if let bgCG = ciContext.createCGImage(blurred, from: cropped.extent) {
                ctx.draw(bgCG, in: canvasRect)
            }
            if config.bgDarken > 0 {
                ctx.setFillColor(NSColor.black.withAlphaComponent(config.bgDarken).cgColor)
                ctx.fill(canvasRect)
            }
        } else {
            ctx.setFillColor(config.customColor.nsColor.cgColor)
            ctx.fill(canvasRect)
        }

        let iw = CGFloat(source.width)
        let ih = CGFloat(source.height)
        let fit = min(w / iw, h / ih) * CGFloat(config.scale)
        let dw = iw * fit
        let dh = ih * fit
        let dx = (w - dw) / 2 + CGFloat(config.offsetX) * w * 0.5
        let dy = (h - dh) / 2 - CGFloat(config.offsetY) * h * 0.5
        let drawRect = CGRect(x: dx, y: dy, width: dw, height: dh)

        if config.drawDropShadow {
            ctx.saveGState()
            ctx.setShadow(offset: CGSize(width: 0, height: -12), blur: 36, color: NSColor.black.withAlphaComponent(0.35).cgColor)
            ctx.draw(source, in: drawRect)
            ctx.restoreGState()
        } else {
            ctx.draw(source, in: drawRect)
        }
        return ctx.makeImage()
    }
}
