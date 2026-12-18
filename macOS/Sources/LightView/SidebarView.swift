import SwiftUI

struct SidebarView: View {
    @EnvironmentObject var state: AppState
    @Environment(\.palette) var palette

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            ScrollView {
                VStack(alignment: .leading, spacing: 14) {
                    sectionHeader("常用位置")
                    VStack(spacing: 2) {
                        ForEach(state.favorites) { fav in
                            sidebarRow(
                                title: fav.name,
                                symbol: fav.symbol,
                                isSelected: state.currentFolder == fav.url
                            ) {
                                state.openFolder(fav.url)
                            }
                        }
                    }

                    Divider().background(palette.borderSubtle).padding(.horizontal, 8)

                    sectionHeader("目前資料夾子目錄")
                    if let cur = state.currentFolder {
                        if state.folderTree.isEmpty {
                            Text("（無子資料夾）")
                                .font(.caption)
                                .foregroundColor(palette.textSecondary)
                                .padding(.horizontal, 12)
                        } else {
                            VStack(spacing: 2) {
                                ForEach(state.folderTree) { node in
                                    FolderTreeRow(node: node)
                                }
                            }
                        }

                        if cur.path != "/" {
                            Button {
                                state.openFolder(cur.deletingLastPathComponent())
                            } label: {
                                Label("回到上一層", systemImage: "arrow.up.left")
                                    .font(.caption)
                                    .foregroundColor(ApplePalette.accentBlue)
                            }
                            .buttonStyle(.plain)
                            .padding(.horizontal, 12)
                            .padding(.top, 4)
                        }
                    }

                    Divider().background(palette.borderSubtle).padding(.horizontal, 8)

                    Toggle(isOn: $state.includeSubfolders) {
                        Text("包含子資料夾")
                            .font(.system(size: 12, weight: .medium))
                            .foregroundColor(palette.textPrimary)
                    }
                    .toggleStyle(.switch)
                    .controlSize(.small)
                    .padding(.horizontal, 12)

                    VStack(alignment: .leading, spacing: 6) {
                        sectionHeader("分類篩選")
                        ForEach(FilterKind.allCases) { kind in
                            let count = countFor(kind)
                            Button {
                                state.filterKind = kind
                            } label: {
                                HStack {
                                    Text(kind.rawValue)
                                        .font(.system(size: 12, weight: state.filterKind == kind ? .semibold : .regular))
                                    Spacer()
                                    Text("\(count)")
                                        .font(.caption2)
                                        .padding(.horizontal, 6)
                                        .padding(.vertical, 2)
                                        .background(state.filterKind == kind ? ApplePalette.accentBlue.opacity(0.2) : palette.bgPill)
                                        .cornerRadius(6)
                                }
                                .foregroundColor(state.filterKind == kind ? ApplePalette.accentBlue : palette.textPrimary)
                                .padding(.horizontal, 10)
                                .padding(.vertical, 5)
                                .background(state.filterKind == kind ? ApplePalette.accentBlue.opacity(0.1) : Color.clear)
                                .cornerRadius(7)
                            }
                            .buttonStyle(.plain)
                        }
                    }
                }
                .padding(.vertical, 12)
                .padding(.horizontal, 6)
            }

            Divider().background(palette.borderSubtle)
            Button {
                state.chooseFolderPanel()
            } label: {
                HStack {
                    Image(systemName: "folder.badge.plus")
                    Text("開啟資料夾 / 檔案…")
                        .font(.system(size: 12, weight: .medium))
                    Spacer()
                }
                .foregroundColor(palette.textPrimary)
                .padding(.horizontal, 12)
                .padding(.vertical, 9)
            }
            .buttonStyle(.plain)
        }
        .background(palette.bgSidebar)
    }

    private func sectionHeader(_ title: String) -> some View {
        Text(title)
            .font(.system(size: 11, weight: .semibold))
            .foregroundColor(palette.textSecondary)
            .padding(.horizontal, 12)
    }

    private func sidebarRow(title: String, symbol: String, isSelected: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: 8) {
                Image(systemName: symbol)
                    .font(.system(size: 13))
                    .foregroundColor(isSelected ? .white : ApplePalette.accentBlue)
                    .frame(width: 18)
                Text(title)
                    .font(.system(size: 13, weight: isSelected ? .semibold : .regular))
                    .lineLimit(1)
                    .foregroundColor(isSelected ? .white : palette.textPrimary)
                Spacer()
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 6)
            .background(isSelected ? ApplePalette.accentBlue : Color.clear)
            .cornerRadius(8)
        }
        .buttonStyle(.plain)
    }

    private func countFor(_ kind: FilterKind) -> Int {
        switch kind {
        case .all: return state.allItems.count
        case .image: return state.allItems.filter(\.isImage).count
        case .video: return state.allItems.filter(\.isVideo).count
        case .audio: return state.allItems.filter(\.isAudio).count
        case .document: return state.allItems.filter(\.isDocument).count
        }
    }
}

private struct FolderTreeRow: View {
    @EnvironmentObject var state: AppState
    @Environment(\.palette) var palette
    let node: FolderNode

    var body: some View {
        Button {
            state.openFolder(node.url)
        } label: {
            HStack(spacing: 6) {
                Image(systemName: "folder.fill")
                    .font(.system(size: 12))
                    .foregroundColor(ApplePalette.accentTeal)
                Text(node.name)
                    .font(.system(size: 12))
                    .lineLimit(1)
                    .foregroundColor(palette.textPrimary)
                Spacer()
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 5)
            .background(state.currentFolder == node.url ? ApplePalette.accentBlue.opacity(0.15) : Color.clear)
            .cornerRadius(6)
        }
        .buttonStyle(.plain)
    }
}
