import SwiftUI
import AppKit

enum AppInfo {
    static let name = "LightView"
    static let displayName = "LightView 全能影音工作室"
    static let version = "3.6.0"
    static let author = "Matt"
}

struct ApplePalette {
    let isDark: Bool

    var bgWindow: Color { isDark ? Color(hex: 0x1C1C1E) : Color(hex: 0xF5F5F7) }
    var bgHeader: Color { isDark ? Color(hex: 0x242428) : Color(hex: 0xFFFFFF) }
    var bgSidebar: Color { isDark ? Color(hex: 0x1E1E22) : Color(hex: 0xFAFBFD) }
    var bgCanvas: Color { isDark ? Color(hex: 0x121215) : Color(hex: 0xF0F4F8) }
    var bgCard: Color { isDark ? Color(hex: 0x2C2C30) : Color(hex: 0xFFFFFF) }
    var bgPill: Color { isDark ? Color(hex: 0x34343A) : Color(hex: 0xEEF2F6) }
    var bgPillHover: Color { isDark ? Color(hex: 0x44444C) : Color(hex: 0xE0E8F2) }
    var borderSubtle: Color { isDark ? Color(hex: 0x3E3E46) : Color(hex: 0xE2E8F0) }
    var textPrimary: Color { isDark ? Color(hex: 0xF5F5F7) : Color(hex: 0x1D1D1F) }
    var textSecondary: Color { isDark ? Color(hex: 0xA1A1AA) : Color(hex: 0x86868B) }

    static let accentBlue = Color(hex: 0x007AFF)
    static let accentGreen = Color(hex: 0x28C76F)
    static let accentTeal = Color(hex: 0x30B0C7)
    static let accentOrange = Color(hex: 0xFF9500)
    static let accentPink = Color(hex: 0xFF375F)
}

extension Color {
    init(hex: UInt32, alpha: Double = 1.0) {
        let r = Double((hex >> 16) & 0xFF) / 255.0
        let g = Double((hex >> 8) & 0xFF) / 255.0
        let b = Double(hex & 0xFF) / 255.0
        self.init(.sRGB, red: r, green: g, blue: b, opacity: alpha)
    }

    var nsColor: NSColor {
        NSColor(self)
    }
}

private struct PaletteKey: EnvironmentKey {
    static let defaultValue = ApplePalette(isDark: false)
}

extension EnvironmentValues {
    var palette: ApplePalette {
        get { self[PaletteKey.self] }
        set { self[PaletteKey.self] = newValue }
    }
}
