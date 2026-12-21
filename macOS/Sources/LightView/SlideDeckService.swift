import Foundation
import AppKit
import PDFKit
import QuickLookThumbnailing

struct SlideDeck {
    let url: URL
    let pages: [NSImage]
    let totalCount: Int
    let isFallback: Bool
}

final class SlideDeckService: @unchecked Sendable {
    static let shared = SlideDeckService()

    private let lock = NSLock()
    private var cache: [String: SlideDeck] = [:]

    private init() {}

    func loadSlides(for url: URL, maxPages: Int = 60, targetWidth: CGFloat = 1280) async -> SlideDeck {
        let key = "\(url.path)#\(maxPages)#\(Int(targetWidth))"
        if let cached = getCached(key) {
            return cached
        }

        let ext = url.pathExtension.lowercased()
        let deck: SlideDeck

        if ext == "pdf" {
            deck = await Task.detached(priority: .userInitiated) {
                Self.renderPDFSlides(url: url, maxPages: maxPages, targetWidth: targetWidth)
            }.value
        } else if ext == "pptx" {
            let parsed = await Task.detached(priority: .userInitiated) {
                Self.renderPPTXSlides(url: url, maxPages: maxPages, targetWidth: targetWidth)
            }.value
            if !parsed.pages.isEmpty {
                deck = parsed
            } else {
                deck = await Self.fallbackQuickLookDeck(url: url, targetWidth: targetWidth)
            }
        } else {
            // Legacy .ppt or other office docs: QuickLook thumbnail fallback
            deck = await Self.fallbackQuickLookDeck(url: url, targetWidth: targetWidth)
        }

        if !deck.pages.isEmpty {
            setCached(key, deck: deck)
        }
        return deck
    }

    private func getCached(_ key: String) -> SlideDeck? {
        lock.lock()
        defer { lock.unlock() }
        return cache[key]
    }

    private func setCached(_ key: String, deck: SlideDeck) {
        lock.lock()
        defer { lock.unlock() }
        if cache.count > 24 {
            cache.removeAll()
        }
        cache[key] = deck
    }

    // MARK: - PDF Rendering

    private static func renderPDFSlides(url: URL, maxPages: Int, targetWidth: CGFloat) -> SlideDeck {
        guard let doc = PDFDocument(url: url) else {
            return SlideDeck(url: url, pages: [], totalCount: 0, isFallback: true)
        }
        let total = doc.pageCount
        let limit = min(total, maxPages)
        var images: [NSImage] = []
        images.reserveCapacity(limit)

        for i in 0..<limit {
            guard let page = doc.page(at: i) else { continue }
            let bounds = page.bounds(for: .mediaBox)
            let aspect = bounds.width > 0 ? (bounds.height / bounds.width) : 0.75
            let size = NSSize(width: targetWidth, height: max(120, targetWidth * aspect))
            let img = page.thumbnail(of: size, for: .mediaBox)
            images.append(img)
        }
        return SlideDeck(url: url, pages: images, totalCount: total, isFallback: false)
    }

    // MARK: - Native PPTX Parser & Renderer

    private struct ParsedSlide {
        let index: Int
        var title: String
        var lines: [String]
        var imageURLs: [URL]
    }

    private static func renderPPTXSlides(url: URL, maxPages: Int, targetWidth: CGFloat) -> SlideDeck {
        let tmp = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("lv_pptx_\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: tmp) }

        do {
            try FileManager.default.createDirectory(at: tmp, withIntermediateDirectories: true)
            let proc = Process()
            proc.executableURL = URL(fileURLWithPath: "/usr/bin/unzip")
            proc.arguments = ["-qq", "-o", url.path, "ppt/slides/*", "ppt/media/*", "-d", tmp.path]
            proc.standardOutput = FileHandle.nullDevice
            proc.standardError = FileHandle.nullDevice
            try proc.run()
            proc.waitUntilExit()
        } catch {
            return SlideDeck(url: url, pages: [], totalCount: 0, isFallback: true)
        }

        let slidesDir = tmp.appendingPathComponent("ppt/slides")
        guard let entries = try? FileManager.default.contentsOfDirectory(at: slidesDir, includingPropertiesForKeys: nil) else {
            return SlideDeck(url: url, pages: [], totalCount: 0, isFallback: true)
        }

        let slideFiles: [(Int, URL)] = entries.compactMap { file in
            let name = file.lastPathComponent
            guard name.hasPrefix("slide"), name.hasSuffix(".xml") else { return nil }
            let numStr = name.dropFirst(5).dropLast(4)
            guard let num = Int(numStr) else { return nil }
            return (num, file)
        }
        .sorted { $0.0 < $1.0 }

        let total = slideFiles.count
        guard total > 0 else {
            return SlideDeck(url: url, pages: [], totalCount: 0, isFallback: true)
        }

        let limit = min(total, maxPages)
        let size = NSSize(width: targetWidth, height: (targetWidth * 9.0 / 16.0).rounded())
        var rendered: [NSImage] = []
        rendered.reserveCapacity(limit)

        for (num, slideURL) in slideFiles.prefix(limit) {
            let relsURL = slidesDir.appendingPathComponent("_rels/slide\(num).xml.rels")
            let relMap = parseRelationships(relsURL: relsURL, slidesDir: slidesDir)
            let parsed = parseSlideXML(slideURL: slideURL, index: num, relMap: relMap)
            let img = drawSlideImage(slide: parsed, total: total, size: size)
            rendered.append(img)
        }

        return SlideDeck(url: url, pages: rendered, totalCount: total, isFallback: false)
    }

    private static func parseRelationships(relsURL: URL, slidesDir: URL) -> [String: URL] {
        guard let data = try? Data(contentsOf: relsURL) else { return [:] }
        let delegate = RelsXMLDelegate(baseDir: slidesDir)
        let parser = XMLParser(data: data)
        parser.delegate = delegate
        parser.parse()
        return delegate.map
    }

    private static func parseSlideXML(slideURL: URL, index: Int, relMap: [String: URL]) -> ParsedSlide {
        guard let data = try? Data(contentsOf: slideURL) else {
            return ParsedSlide(index: index, title: "投影片 \(index)", lines: [], imageURLs: [])
        }
        let delegate = SlideXMLDelegate(relMap: relMap)
        let parser = XMLParser(data: data)
        parser.delegate = delegate
        parser.parse()

        var paragraphs = delegate.paragraphs
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter { !$0.isEmpty }

        let title: String
        if let first = paragraphs.first {
            title = first
            paragraphs.removeFirst()
        } else {
            title = "投影片 \(index)"
        }

        return ParsedSlide(index: index, title: title, lines: paragraphs, imageURLs: delegate.imageURLs)
    }

    private static func drawSlideImage(slide: ParsedSlide, total: Int, size: NSSize) -> NSImage {
        let img = NSImage(size: size)
        img.lockFocus()
        defer { img.unlockFocus() }

        let w = size.width
        let h = size.height
        let scale = w / 1280.0

        // Clean light slide background with subtle gradient
        let bg = NSGradient(
            starting: NSColor(calibratedRed: 0.99, green: 0.995, blue: 1.0, alpha: 1.0),
            ending: NSColor(calibratedRed: 0.94, green: 0.96, blue: 0.99, alpha: 1.0)
        )
        bg?.draw(in: NSRect(x: 0, y: 0, width: w, height: h), angle: -90)

        // Top accent strip
        NSColor(calibratedRed: 0.0, green: 0.48, blue: 1.0, alpha: 1.0).setFill()
        NSRect(x: 0, y: h - 10 * scale, width: w, height: 10 * scale).fill()

        let padX = 64 * scale
        let titleTop = h - 42 * scale
        let hasImages = !slide.imageURLs.isEmpty

        // Title
        let titleFont = NSFont.systemFont(ofSize: max(12, 42 * scale), weight: .bold)
        let titlePara = NSMutableParagraphStyle()
        titlePara.lineBreakMode = .byTruncatingTail
        let titleAttrs: [NSAttributedString.Key: Any] = [
            .font: titleFont,
            .foregroundColor: NSColor(calibratedRed: 0.11, green: 0.11, blue: 0.13, alpha: 1.0),
            .paragraphStyle: titlePara
        ]
        let titleRect = NSRect(x: padX, y: titleTop - 110 * scale, width: w - padX * 2, height: 106 * scale)
        NSString(string: slide.title).draw(in: titleRect, withAttributes: titleAttrs)

        // Divider under title
        NSColor(calibratedRed: 0.85, green: 0.89, blue: 0.94, alpha: 1.0).setFill()
        NSRect(x: padX, y: titleTop - 118 * scale, width: w - padX * 2, height: max(1, 2 * scale)).fill()

        let contentTop = titleTop - 140 * scale
        let contentBottom = 56 * scale
        let contentHeight = max(20, contentTop - contentBottom)

        // Body text area
        let textWidth = hasImages ? (w - padX * 2) * 0.54 : (w - padX * 2)
        if !slide.lines.isEmpty {
            let bodyFont = NSFont.systemFont(ofSize: max(9, 25 * scale), weight: .regular)
            let bodyPara = NSMutableParagraphStyle()
            bodyPara.lineSpacing = max(2, 10 * scale)
            bodyPara.paragraphSpacing = max(3, 12 * scale)
            let bodyAttrs: [NSAttributedString.Key: Any] = [
                .font: bodyFont,
                .foregroundColor: NSColor(calibratedRed: 0.22, green: 0.24, blue: 0.28, alpha: 1.0),
                .paragraphStyle: bodyPara
            ]
            let joined = slide.lines.prefix(12).map { "•  \($0)" }.joined(separator: "\n")
            let bodyRect = NSRect(x: padX, y: contentBottom, width: textWidth, height: contentHeight)
            NSString(string: joined).draw(in: bodyRect, withAttributes: bodyAttrs)
        }

        // Embedded images (up to 2)
        if hasImages {
            let imgAreaX = slide.lines.isEmpty ? padX : (padX + textWidth + 28 * scale)
            let imgAreaW = w - imgAreaX - padX
            let imgs = slide.imageURLs.prefix(2).compactMap { NSImage(contentsOf: $0) }
            if imgs.count == 1, let pic = imgs.first {
                drawAspectFit(image: pic, in: NSRect(x: imgAreaX, y: contentBottom, width: imgAreaW, height: contentHeight))
            } else if imgs.count == 2 {
                let halfH = (contentHeight - 16 * scale) / 2
                drawAspectFit(image: imgs[0], in: NSRect(x: imgAreaX, y: contentBottom + halfH + 16 * scale, width: imgAreaW, height: halfH))
                drawAspectFit(image: imgs[1], in: NSRect(x: imgAreaX, y: contentBottom, width: imgAreaW, height: halfH))
            }
        }

        // Footer page number
        let footFont = NSFont.monospacedDigitSystemFont(ofSize: max(8, 18 * scale), weight: .medium)
        let footAttrs: [NSAttributedString.Key: Any] = [
            .font: footFont,
            .foregroundColor: NSColor(calibratedRed: 0.52, green: 0.54, blue: 0.58, alpha: 1.0)
        ]
        let footStr = NSString(string: "\(slide.index) / \(total)")
        let footSize = footStr.size(withAttributes: footAttrs)
        footStr.draw(at: NSPoint(x: w - padX - footSize.width, y: 18 * scale), withAttributes: footAttrs)

        return img
    }

    private static func drawAspectFit(image: NSImage, in rect: NSRect) {
        guard image.size.width > 0, image.size.height > 0 else { return }
        let ratio = min(rect.width / image.size.width, rect.height / image.size.height)
        let dw = image.size.width * ratio
        let dh = image.size.height * ratio
        let drawRect = NSRect(x: rect.midX - dw / 2, y: rect.midY - dh / 2, width: dw, height: dh)
        image.draw(in: drawRect)
    }

    private static func fallbackQuickLookDeck(url: URL, targetWidth: CGFloat) async -> SlideDeck {
        let req = QLThumbnailGenerator.Request(
            fileAt: url,
            size: CGSize(width: targetWidth, height: targetWidth * 0.75),
            scale: 2.0,
            representationTypes: .thumbnail
        )
        let img: NSImage? = await withCheckedContinuation { cont in
            QLThumbnailGenerator.shared.generateBestRepresentation(for: req) { rep, _ in
                cont.resume(returning: rep?.nsImage)
            }
        }
        if let i = img {
            return SlideDeck(url: url, pages: [i], totalCount: 1, isFallback: true)
        }
        return SlideDeck(url: url, pages: [], totalCount: 0, isFallback: true)
    }
}

private final class RelsXMLDelegate: NSObject, XMLParserDelegate {
    let baseDir: URL
    var map: [String: URL] = [:]

    init(baseDir: URL) { self.baseDir = baseDir }

    func parser(_ parser: XMLParser, didStartElement elementName: String, namespaceURI: String?, qualifiedName qName: String?, attributes attributeDict: [String: String]) {
        guard elementName.hasSuffix("Relationship"),
              let id = attributeDict["Id"],
              let target = attributeDict["Target"],
              let type = attributeDict["Type"],
              type.contains("/image") else { return }
        let resolved = baseDir.appendingPathComponent(target).standardizedFileURL
        map[id] = resolved
    }
}

private final class SlideXMLDelegate: NSObject, XMLParserDelegate {
    let relMap: [String: URL]
    var paragraphs: [String] = []
    var imageURLs: [URL] = []

    private var currentParagraph = ""
    private var inTextElement = false

    init(relMap: [String: URL]) { self.relMap = relMap }

    func parser(_ parser: XMLParser, didStartElement elementName: String, namespaceURI: String?, qualifiedName qName: String?, attributes attributeDict: [String: String]) {
        if elementName == "a:p" || elementName == "p" {
            currentParagraph = ""
        } else if elementName == "a:t" || elementName == "t" {
            inTextElement = true
        } else if elementName == "a:blip" || elementName == "blip" {
            if let rId = attributeDict["r:embed"] ?? attributeDict["embed"],
               let imgURL = relMap[rId],
               !imageURLs.contains(imgURL) {
                imageURLs.append(imgURL)
            }
        }
    }

    func parser(_ parser: XMLParser, foundCharacters string: String) {
        if inTextElement {
            currentParagraph += string
        }
    }

    func parser(_ parser: XMLParser, didEndElement elementName: String, namespaceURI: String?, qualifiedName qName: String?) {
        if elementName == "a:t" || elementName == "t" {
            inTextElement = false
        } else if elementName == "a:p" || elementName == "p" {
            let trimmed = currentParagraph.trimmingCharacters(in: .whitespacesAndNewlines)
            if !trimmed.isEmpty {
                paragraphs.append(trimmed)
            }
            currentParagraph = ""
        }
    }
}
