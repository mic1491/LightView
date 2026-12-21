import SwiftUI
import AppKit

struct PresentationView: View {
    @EnvironmentObject var state: AppState
    let item: MediaItem

    @State private var deck: SlideDeck?
    @State private var isLoading: Bool = true
    @State private var currentPage: Int = 0
    @State private var autoPlay: Bool = false
    @State private var interval: Double = 4.0
    @State private var showControls: Bool = true

    var body: some View {
        ZStack {
            Color.black.ignoresSafeArea()

            if item.isPresentation {
                // Use macOS native QuickLook renderer to preserve 100% original PowerPoint theme, charts, tables & fonts
                QuickLookPreviewRepresentable(url: item.url)
                    .padding(.top, 48)
                    .padding(.bottom, 12)
                    .padding(.horizontal, 16)
            } else if isLoading {
                VStack(spacing: 12) {
                    ProgressView()
                        .controlSize(.large)
                        .colorScheme(.dark)
                    Text("正在載入簡報頁面…")
                        .foregroundColor(.white.opacity(0.85))
                }
            } else if let deck = deck, !deck.pages.isEmpty {
                GeometryReader { geo in
                    let idx = min(max(0, currentPage), deck.pages.count - 1)
                    Image(nsImage: deck.pages[idx])
                        .resizable()
                        .aspectRatio(contentMode: .fit)
                        .frame(width: geo.size.width, height: geo.size.height)
                        .id(idx)
                        .transition(.opacity)
                        .animation(.easeInOut(duration: 0.25), value: idx)
                        .contentShape(Rectangle())
                        .gesture(
                            SpatialTapGesture()
                                .onEnded { val in
                                    if val.location.x < geo.size.width * 0.3 {
                                        step(-1)
                                    } else {
                                        step(1)
                                    }
                                }
                        )
                }
            } else {
                VStack(spacing: 14) {
                    Image(systemName: "doc.richtext")
                        .font(.system(size: 52))
                        .foregroundColor(.white.opacity(0.6))
                    Text("無法載入頁面")
                        .font(.headline)
                        .foregroundColor(.white)
                    Button("以原生程式開啟") {
                        state.openWithDefaultApp(item.url)
                        state.presentationItem = nil
                    }
                    .buttonStyle(.borderedProminent)
                }
            }

            if showControls || item.isPresentation {
                VStack {
                    HStack(spacing: 10) {
                        Text(item.fileName)
                            .font(.caption.bold())
                            .foregroundColor(.white)
                            .lineLimit(1)

                        if !item.isPresentation, let deck = deck, !deck.pages.isEmpty {
                            Text("\(currentPage + 1) / \(deck.pages.count)")
                                .font(.caption.monospacedDigit())
                                .foregroundColor(.white.opacity(0.85))
                                .padding(.horizontal, 8)
                                .padding(.vertical, 3)
                                .background(Color.white.opacity(0.16))
                                .cornerRadius(6)
                        }

                        Spacer()

                        if item.isPresentation {
                            let appLabel = state.installedPresentationAppName == "Microsoft PowerPoint"
                                ? "用 PowerPoint 播放（含動畫）"
                                : (state.installedPresentationAppName == "Keynote" ? "用 Keynote 播放（含動畫）" : "以原生程式播放")
                            Button {
                                state.playPresentationInNativeApp(item.url)
                            } label: {
                                Label(appLabel, systemImage: "play.fill")
                                    .font(.caption.bold())
                                    .foregroundColor(.white)
                                    .padding(.horizontal, 12)
                                    .padding(.vertical, 6)
                                    .background(ApplePalette.accentBlue)
                                    .cornerRadius(8)
                            }
                            .buttonStyle(.plain)
                        } else {
                            Button("以原生程式開啟") {
                                state.openWithDefaultApp(item.url)
                            }
                            .font(.caption)
                            .foregroundColor(.white)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 5)
                            .background(Color.white.opacity(0.16))
                            .cornerRadius(8)
                            .buttonStyle(.plain)
                        }

                        Button {
                            state.presentationItem = nil
                        } label: {
                            Label("結束 (Esc)", systemImage: "xmark.circle.fill")
                                .font(.caption)
                                .foregroundColor(.white)
                                .padding(.horizontal, 10)
                                .padding(.vertical, 5)
                                .background(Color.white.opacity(0.16))
                                .cornerRadius(8)
                        }
                        .buttonStyle(.plain)
                        .keyboardShortcut(.escape, modifiers: [])
                    }
                    .padding(.horizontal, 16)
                    .padding(.vertical, 10)
                    .background(Color.black.opacity(0.75))

                    Spacer()

                    if !item.isPresentation, let deck = deck, deck.pages.count > 1 {
                        HStack(spacing: 12) {
                            Button { step(-1) } label: { Image(systemName: "chevron.left") }
                                .keyboardShortcut(.leftArrow, modifiers: [])
                            Button { autoPlay.toggle() } label: {
                                Image(systemName: autoPlay ? "pause.fill" : "play.fill")
                            }
                            .keyboardShortcut(.space, modifiers: [])
                            Button { step(1) } label: { Image(systemName: "chevron.right") }
                                .keyboardShortcut(.rightArrow, modifiers: [])

                            Slider(
                                value: Binding(
                                    get: { Double(currentPage) },
                                    set: { currentPage = Int($0.rounded()) }
                                ),
                                in: 0...Double(max(1, deck.pages.count - 1)),
                                step: 1
                            )
                            .frame(width: 180)

                            if autoPlay {
                                Text("\(String(format: "%.0fs", interval))")
                                    .font(.caption.monospacedDigit())
                                Slider(value: $interval, in: 2...15, step: 1)
                                    .frame(width: 70)
                            }
                        }
                        .buttonStyle(.plain)
                        .foregroundColor(.white)
                        .padding(.horizontal, 16)
                        .padding(.vertical, 8)
                        .background(Color.black.opacity(0.68))
                        .cornerRadius(22)
                        .padding(.bottom, 22)
                    }
                }
            }
        }
        .onHover { showControls = $0 }
        .task(id: item.url) {
            guard !item.isPresentation else {
                isLoading = false
                return
            }
            isLoading = true
            currentPage = 0
            deck = await SlideDeckService.shared.loadSlides(for: item.url, maxPages: 80, targetWidth: 1440)
            isLoading = false
        }
        .task(id: "\(currentPage)-\(autoPlay)-\(interval)") {
            guard !item.isPresentation, autoPlay, let count = deck?.pages.count, count > 1 else { return }
            try? await Task.sleep(nanoseconds: UInt64(interval * 1_000_000_000))
            if !Task.isCancelled && autoPlay {
                step(1)
            }
        }
    }

    private func step(_ delta: Int) {
        guard let count = deck?.pages.count, count > 0 else { return }
        currentPage = (currentPage + delta + count) % count
    }
}
