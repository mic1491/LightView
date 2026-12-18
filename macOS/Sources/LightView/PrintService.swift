import SwiftUI
import AppKit
import PDFKit

enum PrintLayout: String, CaseIterable, Identifiable {
    case full = "全頁 (1 張)"
    case twoUp = "2 格 / 頁"
    case fourUp = "4 格 / 頁"
    case sixUp = "6 格 / 頁"
    case nineUp = "9 格 / 頁"

    var id: String { rawValue }
    var grid: (cols: Int, rows: Int) {
        switch self {
        case .full: return (1, 1)
        case .twoUp: return (1, 2)
        case .fourUp: return (2, 2)
        case .sixUp: return (2, 3)
        case .nineUp: return (3, 3)
        }
    }
}

struct PrintStudioSheet: View {
    @EnvironmentObject var state: AppState
    @Environment(\.dismiss) var dismiss

    @State private var layout: PrintLayout = .full
    @State private var message: String = ""

    private var active: MediaItem? {
        state.activeItem ?? state.primarySelectedItem
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Label("列印工作室", systemImage: "printer.fill")
                .font(.title3.bold())
                .foregroundColor(ApplePalette.accentBlue)

            if let item = active, item.isDocument {
                Text("文件：\(item.fileName)")
                    .font(.subheadline.bold())
                if item.isPDF {
                    Text("將使用 macOS 原生 PDFKit 列印對話框（支援頁碼範圍、份數、直/橫式與存成 PDF）。")
                        .font(.caption).foregroundColor(.secondary)
                    Button("開啟 PDF 列印對話框") {
                        printPDF(url: item.url)
                    }
                    .buttonStyle(.borderedProminent)
                } else {
                    Text("Office 文件建議使用原生應用程式（Pages / Numbers / Keynote / Microsoft Office）開啟列印，以完整保留排版。")
                        .font(.caption).foregroundColor(.secondary)
                    Button("以原生程式開啟列印") {
                        state.openWithDefaultApp(item.url)
                        dismiss()
                    }
                    .buttonStyle(.borderedProminent)
                }
            } else {
                let imgs = state.selectedImageURLs
                Text("已選取 \(imgs.count) 張圖片")
                    .font(.subheadline.bold())
                Picker("相片版面", selection: $layout) {
                    ForEach(PrintLayout.allCases) { l in
                        Text(l.rawValue).tag(l)
                    }
                }
                .pickerStyle(.radioGroup)

                Button("開啟列印對話框") {
                    printImages(urls: imgs, layout: layout)
                }
                .buttonStyle(.borderedProminent)
                .disabled(imgs.isEmpty)
            }

            if !message.isEmpty {
                Text(message).font(.caption).foregroundColor(.secondary)
            }

            HStack {
                Spacer()
                Button("關閉") { dismiss() }
            }
        }
        .padding(20)
        .frame(width: 420)
    }

    private func printPDF(url: URL) {
        guard let doc = PDFDocument(url: url) else {
            message = "無法載入 PDF"
            return
        }
        let info = NSPrintInfo.shared
        info.horizontalPagination = .fit
        info.verticalPagination = .fit
        if let op = doc.printOperation(for: info, scalingMode: .pageScaleToFit, autoRotate: true) {
            op.showsPrintPanel = true
            op.showsProgressPanel = true
            dismiss()
            op.run()
        }
    }

    private func printImages(urls: [URL], layout: PrintLayout) {
        let info = NSPrintInfo.shared
        info.topMargin = 24; info.bottomMargin = 24; info.leftMargin = 24; info.rightMargin = 24
        let pageSize = info.imageablePageBounds.size
        let view = ContactSheetPrintView(urls: urls, pageSize: pageSize, layout: layout)
        let op = NSPrintOperation(view: view, printInfo: info)
        op.showsPrintPanel = true
        op.showsProgressPanel = true
        dismiss()
        op.run()
    }
}

private final class ContactSheetPrintView: NSView {
    let urls: [URL]
    let pageSize: NSSize
    let layout: PrintLayout

    init(urls: [URL], pageSize: NSSize, layout: PrintLayout) {
        self.urls = urls
        self.pageSize = pageSize
        self.layout = layout
        let perPage = layout.grid.cols * layout.grid.rows
        let pages = max(1, Int(ceil(Double(urls.count) / Double(perPage))))
        super.init(frame: NSRect(x: 0, y: 0, width: pageSize.width, height: pageSize.height * CGFloat(pages)))
    }

    required init?(coder: NSCoder) { fatalError() }

    override var isFlipped: Bool { true }

    override func knowsPageRange(_ range: NSRangePointer) -> Bool {
        let perPage = layout.grid.cols * layout.grid.rows
        let pages = max(1, Int(ceil(Double(urls.count) / Double(perPage))))
        range.pointee = NSRange(location: 1, length: pages)
        return true
    }

    override func rectForPage(_ page: Int) -> NSRect {
        NSRect(x: 0, y: CGFloat(page - 1) * pageSize.height, width: pageSize.width, height: pageSize.height)
    }

    override func draw(_ dirtyRect: NSRect) {
        NSColor.white.setFill()
        dirtyRect.fill()

        let (cols, rows) = layout.grid
        let perPage = cols * rows
        let gap: CGFloat = 12
        let cellW = (pageSize.width - gap * CGFloat(cols - 1)) / CGFloat(cols)
        let cellH = (pageSize.height - gap * CGFloat(rows - 1)) / CGFloat(rows)

        for (i, url) in urls.enumerated() {
            let page = i / perPage
            let inPage = i % perPage
            let r = inPage / cols
            let c = inPage % cols
            let cell = NSRect(
                x: CGFloat(c) * (cellW + gap),
                y: CGFloat(page) * pageSize.height + CGFloat(r) * (cellH + gap),
                width: cellW,
                height: cellH
            )
            guard cell.intersects(dirtyRect),
                  let cg = ThumbnailService.shared.loadFullCGImage(url: url) else { continue }
            let img = NSImage(cgImage: cg, size: NSSize(width: cg.width, height: cg.height))
            let scale = min(cell.width / img.size.width, cell.height / img.size.height)
            let dw = img.size.width * scale
            let dh = img.size.height * scale
            let drawRect = NSRect(x: cell.midX - dw / 2, y: cell.midY - dh / 2, width: dw, height: dh)
            img.draw(in: drawRect)
        }
    }
}
