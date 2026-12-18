import SwiftUI
import AppKit

// MARK: - Smart Wallpaper Studio

struct WallpaperSheet: View {
    @EnvironmentObject var state: AppState
    @Environment(\.dismiss) var dismiss

    @State private var config = WallpaperConfig()
    @State private var sourceCG: CGImage?
    @State private var previewImage: NSImage?
    @State private var message: String = ""

    private var item: MediaItem? {
        if let a = state.activeItem, a.isImage { return a }
        return state.selectedItems.first(where: \.isImage)
    }

    var body: some View {
        VStack(spacing: 0) {
            HStack {
                Label("智慧桌布排版工作室", systemImage: "desktopcomputer")
                    .font(.title3.bold())
                    .foregroundColor(ApplePalette.accentBlue)
                Spacer()
                Picker("模式", selection: $config.isPhoneMode) {
                    Text("Mac 電腦桌布").tag(false)
                    Text("iPhone 手機桌布").tag(true)
                }
                .pickerStyle(.segmented)
                .frame(width: 260)
                .onChange(of: config.isPhoneMode) { isPhone in
                    if isPhone {
                        config.targetWidth = 1290
                        config.targetHeight = 2796
                    } else if let screen = NSScreen.main {
                        let scale = screen.backingScaleFactor
                        config.targetWidth = Int(screen.frame.width * scale)
                        config.targetHeight = Int(screen.frame.height * scale)
                    } else {
                        config.targetWidth = 2560
                        config.targetHeight = 1440
                    }
                    rerender()
                }
            }
            .padding(16)

            Divider()

            HStack(spacing: 0) {
                ZStack {
                    Color(hex: 0x1A1A1E)
                    if let img = previewImage {
                        ZStack {
                            Image(nsImage: img)
                                .resizable()
                                .aspectRatio(contentMode: .fit)
                                .cornerRadius(config.isPhoneMode ? 28 : 8)
                                .shadow(radius: 16)

                            if config.showSafeZone {
                                if config.isPhoneMode {
                                    VStack {
                                        Capsule().fill(Color.black).frame(width: 66, height: 18).padding(.top, 10)
                                        Text("09:41")
                                            .font(.system(size: 38, weight: .semibold, design: .rounded))
                                            .foregroundColor(.white.opacity(0.9))
                                            .shadow(radius: 4)
                                            .padding(.top, 8)
                                        Spacer()
                                        Capsule().fill(Color.white.opacity(0.8)).frame(width: 76, height: 4).padding(.bottom, 8)
                                    }
                                } else {
                                    VStack {
                                        Rectangle().fill(Color.white.opacity(0.25)).frame(height: 12)
                                        Spacer()
                                        RoundedRectangle(cornerRadius: 8)
                                            .fill(Color.white.opacity(0.32))
                                            .frame(width: 240, height: 22)
                                            .padding(.bottom, 6)
                                    }
                                }
                            }
                        }
                        .padding(24)
                    } else {
                        ProgressView()
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)

                Divider()

                Form {
                    Picker("背景模式", selection: $config.bgMode) {
                        ForEach(WallpaperBgMode.allCases) { m in
                            Text(m.rawValue).tag(m)
                        }
                    }
                    if config.bgMode == .blurredGlass {
                        Slider(value: $config.blurStrength, in: 4...64) { Text("模糊強度") }
                        Slider(value: $config.bgDarken, in: 0...0.6) { Text("背景壓暗") }
                    } else {
                        ColorPicker("背景顏色", selection: $config.customColor)
                    }
                    Slider(value: $config.scale, in: 0.4...1.8) { Text("縮放 \(Int(config.scale * 100))%") }
                    Slider(value: $config.offsetX, in: -0.5...0.5) { Text("水平位移") }
                    Slider(value: $config.offsetY, in: -0.5...0.5) { Text("垂直位移") }
                    Toggle("主體陰影", isOn: $config.drawDropShadow)
                    Toggle("顯示安全區 / 預覽疊層", isOn: $config.showSafeZone)
                    Button("置中重設") {
                        config.scale = 1.0; config.offsetX = 0; config.offsetY = 0
                        rerender()
                    }
                }
                .formStyle(.grouped)
                .frame(width: 270)
                .onChange(of: config.bgMode) { _ in rerender() }
                .onChange(of: config.blurStrength) { _ in rerender() }
                .onChange(of: config.bgDarken) { _ in rerender() }
                .onChange(of: config.customColor) { _ in rerender() }
                .onChange(of: config.scale) { _ in rerender() }
                .onChange(of: config.offsetX) { _ in rerender() }
                .onChange(of: config.offsetY) { _ in rerender() }
                .onChange(of: config.drawDropShadow) { _ in rerender() }
            }

            Divider()

            HStack {
                Text(message).font(.caption).foregroundColor(.secondary)
                Spacer()
                Button("關閉") { dismiss() }
                Button("另存圖片…") { saveWallpaper(setAsDesktop: false) }
                if !config.isPhoneMode {
                    Button("一鍵設為 Mac 桌布") { saveWallpaper(setAsDesktop: true) }
                        .buttonStyle(.borderedProminent)
                }
            }
            .padding(14)
        }
        .frame(width: 860, height: 580)
        .onAppear {
            if let screen = NSScreen.main {
                let s = screen.backingScaleFactor
                config.targetWidth = Int(screen.frame.width * s)
                config.targetHeight = Int(screen.frame.height * s)
            }
            guard let url = item?.url else { return }
            sourceCG = ThumbnailService.shared.loadFullCGImage(url: url)
            rerender()
        }
    }

    private func rerender() {
        guard let cg = sourceCG else { return }
        var previewCfg = config
        let scaleDown = 900.0 / Double(max(config.targetWidth, config.targetHeight))
        if scaleDown < 1 {
            previewCfg.targetWidth = max(100, Int(Double(config.targetWidth) * scaleDown))
            previewCfg.targetHeight = max(100, Int(Double(config.targetHeight) * scaleDown))
        }
        if let out = ThumbnailService.shared.renderWallpaper(source: cg, config: previewCfg) {
            previewImage = NSImage(cgImage: out, size: NSSize(width: out.width, height: out.height))
        }
    }

    private func saveWallpaper(setAsDesktop: Bool) {
        guard let cg = sourceCG, let full = ThumbnailService.shared.renderWallpaper(source: cg, config: config) else { return }
        let dest: URL
        if setAsDesktop {
            let dir = FileManager.default.urls(for: .picturesDirectory, in: .userDomainMask).first ?? FileManager.default.temporaryDirectory
            dest = dir.appendingPathComponent("LightView_Wallpaper_\(Int(Date().timeIntervalSince1970)).png")
        } else {
            let panel = NSSavePanel()
            panel.nameFieldStringValue = "LightView_Wallpaper.png"
            guard panel.runModal() == .OK, let u = panel.url else { return }
            dest = u
        }

        let rep = NSBitmapImageRep(cgImage: full)
        guard let data = rep.representation(using: .png, properties: [:]) else { return }
        do {
            try data.write(to: dest)
            if setAsDesktop, let screen = NSScreen.main {
                try NSWorkspace.shared.setDesktopImageURL(dest, for: screen, options: [:])
                message = "✅ 已套用為目前螢幕桌布！"
                state.setStatus(message)
            } else {
                message = "✅ 已儲存：\(dest.lastPathComponent)"
                state.revealInFinder([dest])
            }
        } catch {
            message = "❌ 失敗：\(error.localizedDescription)"
        }
    }
}

// MARK: - Annotate & Mosaic Studio

enum AnnotateTool: String, CaseIterable, Identifiable {
    case pen = "畫筆"
    case rect = "紅框"
    case arrow = "箭頭"
    case mosaic = "馬賽克"

    var id: String { rawValue }
    var symbol: String {
        switch self {
        case .pen: return "pencil.tip"
        case .rect: return "rectangle"
        case .arrow: return "arrow.up.right"
        case .mosaic: return "square.grid.3x3.fill"
        }
    }
}

struct AnnotationStroke: Identifiable {
    let id = UUID()
    let tool: AnnotateTool
    let color: Color
    let lineWidth: CGFloat
    var points: [CGPoint] // normalized 0...1 relative to image display rect
}

struct AnnotateSheet: View {
    @EnvironmentObject var state: AppState
    @Environment(\.dismiss) var dismiss

    @State private var baseImage: NSImage?
    @State private var baseCG: CGImage?
    @State private var tool: AnnotateTool = .rect
    @State private var color: Color = .red
    @State private var lineWidth: CGFloat = 4
    @State private var strokes: [AnnotationStroke] = []
    @State private var currentStroke: AnnotationStroke?
    @State private var statusText: String = "在圖片上拖曳以標註或打馬賽克"

    private var item: MediaItem? {
        if let a = state.activeItem, a.isImage { return a }
        return state.selectedItems.first(where: \.isImage)
    }

    var body: some View {
        VStack(spacing: 0) {
            annotateToolbar
            Divider()
            annotateCanvas
            Divider()
            annotateFooter
        }
        .frame(width: 860, height: 600)
        .onAppear {
            guard let url = item?.url else { return }
            if let cg = ThumbnailService.shared.loadFullCGImage(url: url) {
                baseCG = cg
                baseImage = NSImage(cgImage: cg, size: NSSize(width: cg.width, height: cg.height))
            }
        }
    }

    private var annotateToolbar: some View {
        HStack(spacing: 10) {
            Label("標註與馬賽克工作室", systemImage: "pencil.and.outline")
                .font(.headline)
                .foregroundColor(ApplePalette.accentBlue)
            Spacer()
            ForEach(AnnotateTool.allCases) { t in
                toolButton(for: t)
            }
            ColorPicker("", selection: $color).labelsHidden()
            Slider(value: $lineWidth, in: 2...14, step: 1).frame(width: 80)
            Button("復原") { _ = strokes.popLast() }.disabled(strokes.isEmpty)
            Button("清除") { strokes.removeAll() }.disabled(strokes.isEmpty)
        }
        .padding(12)
    }

    @ViewBuilder
    private func toolButton(for t: AnnotateTool) -> some View {
        if tool == t {
            Button { tool = t } label: { Label(t.rawValue, systemImage: t.symbol).font(.caption) }
                .buttonStyle(.borderedProminent)
        } else {
            Button { tool = t } label: { Label(t.rawValue, systemImage: t.symbol).font(.caption) }
                .buttonStyle(.bordered)
        }
    }

    private var annotateCanvas: some View {
        GeometryReader { geo in
            ZStack {
                Color(hex: 0x1E1E22)
                if let img = baseImage {
                    let fitRect = aspectFitRect(imageSize: img.size, container: geo.size)
                    ZStack {
                        Image(nsImage: img)
                            .resizable()
                            .frame(width: fitRect.width, height: fitRect.height)

                        Canvas { ctx, size in
                            let allStrokes: [AnnotationStroke] = currentStroke.map { strokes + [$0] } ?? strokes
                            for s in allStrokes {
                                draw(stroke: s, in: &ctx, size: size)
                            }
                        }
                        .frame(width: fitRect.width, height: fitRect.height)
                        .gesture(
                            DragGesture(minimumDistance: 0)
                                .onChanged { val in
                                    let pt = CGPoint(
                                        x: max(0, min(1, val.location.x / fitRect.width)),
                                        y: max(0, min(1, val.location.y / fitRect.height))
                                    )
                                    if currentStroke == nil {
                                        currentStroke = AnnotationStroke(tool: tool, color: color, lineWidth: lineWidth, points: [pt, pt])
                                    } else if tool == .pen {
                                        currentStroke?.points.append(pt)
                                    } else {
                                        currentStroke?.points[1] = pt
                                    }
                                }
                                .onEnded { _ in
                                    if let s = currentStroke {
                                        strokes.append(s)
                                    }
                                    currentStroke = nil
                                }
                        )
                    }
                } else {
                    ProgressView()
                }
            }
        }
    }

    private var annotateFooter: some View {
        HStack {
            Text(statusText).font(.caption).foregroundColor(.secondary)
            Spacer()
            Button("取消") { dismiss() }
            Button("另存標註圖片…") { saveAnnotated() }
                .buttonStyle(.borderedProminent)
        }
        .padding(12)
    }

    private func aspectFitRect(imageSize: CGSize, container: CGSize) -> CGRect {
        let pad: CGFloat = 24
        let cw = max(10, container.width - pad * 2)
        let ch = max(10, container.height - pad * 2)
        let scale = min(cw / imageSize.width, ch / imageSize.height)
        let w = imageSize.width * scale
        let h = imageSize.height * scale
        return CGRect(x: (container.width - w) / 2, y: (container.height - h) / 2, width: w, height: h)
    }

    private func draw(stroke: AnnotationStroke, in ctx: inout GraphicsContext, size: CGSize) {
        let pts = stroke.points.map { CGPoint(x: $0.x * size.width, y: $0.y * size.height) }
        guard let first = pts.first, let last = pts.last else { return }

        switch stroke.tool {
        case .pen:
            var p = Path()
            p.move(to: first)
            for pt in pts.dropFirst() { p.addLine(to: pt) }
            ctx.stroke(p, with: .color(stroke.color), style: StrokeStyle(lineWidth: stroke.lineWidth, lineCap: .round, lineJoin: .round))
        case .rect:
            let r = CGRect(x: min(first.x, last.x), y: min(first.y, last.y), width: abs(last.x - first.x), height: abs(last.y - first.y))
            ctx.stroke(Path(r), with: .color(stroke.color), lineWidth: stroke.lineWidth)
        case .arrow:
            var p = Path()
            p.move(to: first)
            p.addLine(to: last)
            let angle = atan2(last.y - first.y, last.x - first.x)
            let headLen: CGFloat = max(12, stroke.lineWidth * 3.5)
            p.move(to: last)
            p.addLine(to: CGPoint(x: last.x - headLen * cos(angle - .pi / 6), y: last.y - headLen * sin(angle - .pi / 6)))
            p.move(to: last)
            p.addLine(to: CGPoint(x: last.x - headLen * cos(angle + .pi / 6), y: last.y - headLen * sin(angle + .pi / 6)))
            ctx.stroke(p, with: .color(stroke.color), style: StrokeStyle(lineWidth: stroke.lineWidth, lineCap: .round, lineJoin: .round))
        case .mosaic:
            let r = CGRect(x: min(first.x, last.x), y: min(first.y, last.y), width: abs(last.x - first.x), height: abs(last.y - first.y))
            let cell: CGFloat = max(8, stroke.lineWidth * 2.5)
            var y = r.minY
            var row = 0
            while y < r.maxY {
                var x = r.minX
                var col = 0
                while x < r.maxX {
                    let tone = ((row + col) % 2 == 0) ? 0.25 : 0.45
                    let cellRect = CGRect(x: x, y: y, width: min(cell, r.maxX - x), height: min(cell, r.maxY - y))
                    ctx.fill(Path(cellRect), with: .color(Color(white: tone).opacity(0.92)))
                    x += cell
                    col += 1
                }
                y += cell
                row += 1
            }
        }
    }

    private func saveAnnotated() {
        guard let cg = baseCG, let url = item?.url else { return }
        let panel = NSSavePanel()
        panel.nameFieldStringValue = "\(url.deletingPathExtension().lastPathComponent)_annotated.png"
        guard panel.runModal() == .OK, let dest = panel.url else { return }

        let w = CGFloat(cg.width)
        let h = CGFloat(cg.height)
        let scaleFactor = max(1, min(w, h) / 600.0)
        let img = NSImage(size: NSSize(width: w, height: h))
        img.lockFocus()
        defer { img.unlockFocus() }
        NSImage(cgImage: cg, size: NSSize(width: w, height: h)).draw(in: NSRect(x: 0, y: 0, width: w, height: h))

        if let g = NSGraphicsContext.current?.cgContext {
            for s in strokes {
                let pts = s.points.map { CGPoint(x: $0.x * w, y: (1.0 - $0.y) * h) }
                guard let first = pts.first, let last = pts.last else { continue }
                let lw = s.lineWidth * scaleFactor
                g.setStrokeColor(s.color.nsColor.cgColor)
                g.setLineWidth(lw)
                g.setLineCap(.round)
                g.setLineJoin(.round)
                switch s.tool {
                case .pen:
                    g.beginPath()
                    g.move(to: first)
                    for pt in pts.dropFirst() { g.addLine(to: pt) }
                    g.strokePath()
                case .rect:
                    let r = CGRect(x: min(first.x, last.x), y: min(first.y, last.y), width: abs(last.x - first.x), height: abs(last.y - first.y))
                    g.stroke(r)
                case .arrow:
                    g.beginPath()
                    g.move(to: first)
                    g.addLine(to: last)
                    let angle = atan2(last.y - first.y, last.x - first.x)
                    let head = max(14, lw * 3.5)
                    g.move(to: last)
                    g.addLine(to: CGPoint(x: last.x - head * cos(angle - .pi / 6), y: last.y - head * sin(angle - .pi / 6)))
                    g.move(to: last)
                    g.addLine(to: CGPoint(x: last.x - head * cos(angle + .pi / 6), y: last.y - head * sin(angle + .pi / 6)))
                    g.strokePath()
                case .mosaic:
                    let r = CGRect(x: min(first.x, last.x), y: min(first.y, last.y), width: abs(last.x - first.x), height: abs(last.y - first.y))
                    let cell = max(12, lw * 2.5)
                    var y = r.minY; var row = 0
                    while y < r.maxY {
                        var x = r.minX; var col = 0
                        while x < r.maxX {
                            let tone: CGFloat = ((row + col) % 2 == 0) ? 0.25 : 0.45
                            g.setFillColor(NSColor(white: tone, alpha: 0.95).cgColor)
                            g.fill(CGRect(x: x, y: y, width: min(cell, r.maxX - x), height: min(cell, r.maxY - y)))
                            x += cell; col += 1
                        }
                        y += cell; row += 1
                    }
                }
            }
        }

        guard let tiff = img.tiffRepresentation,
              let rep = NSBitmapImageRep(data: tiff),
              let png = rep.representation(using: .png, properties: [:]) else { return }
        do {
            try png.write(to: dest)
            state.setStatus("✅ 已儲存標註圖片：\(dest.lastPathComponent)")
            state.reloadCurrentFolder()
            dismiss()
        } catch {
            statusText = "❌ 儲存失敗：\(error.localizedDescription)"
        }
    }
}
