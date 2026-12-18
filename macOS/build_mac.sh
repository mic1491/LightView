#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
BUILD_DIR="$SCRIPT_DIR/.build"
DIST_DIR="$SCRIPT_DIR/dist"
RES_DIR="$SCRIPT_DIR/Resources"
CACHE_DIR="${SWIFT_MODULE_CACHE:-$BUILD_DIR/module-cache}"
APP_NAME="LightView"
SDK_PATH="$(xcrun --show-sdk-path)"
OPT_FLAG="${1:--O}"

mkdir -p "$BUILD_DIR" "$DIST_DIR" "$CACHE_DIR"

FRAMEWORKS=(
    -framework AppKit
    -framework SwiftUI
    -framework AVFoundation
    -framework AVKit
    -framework CoreImage
    -framework ImageIO
    -framework PDFKit
    -framework QuickLookThumbnailing
    -framework QuickLookUI
    -framework UniformTypeIdentifiers
)

SOURCES=("$SCRIPT_DIR"/Sources/LightView/*.swift)

compile_arch() {
    local ARCH="$1"
    local OUT_BIN="$BUILD_DIR/${APP_NAME}-${ARCH}"
    echo "==> Building ${APP_NAME} (${ARCH}, ${OPT_FLAG})..."
    swiftc \
        -swift-version 5 \
        "$OPT_FLAG" \
        -whole-module-optimization \
        -num-threads 4 \
        -parse-as-library \
        -target "${ARCH}-apple-macosx13.0" \
        -sdk "$SDK_PATH" \
        -module-cache-path "$CACHE_DIR" \
        "${FRAMEWORKS[@]}" \
        "${SOURCES[@]}" \
        -o "$OUT_BIN"
    echo "    Built $OUT_BIN ($(du -h "$OUT_BIN" | awk '{print $1}'))"
}

compile_arch "x86_64"
compile_arch "arm64"

echo "==> Creating Universal binary..."
BIN_UNI="$BUILD_DIR/${APP_NAME}-universal"
lipo -create -output "$BIN_UNI" "$BUILD_DIR/${APP_NAME}-x86_64" "$BUILD_DIR/${APP_NAME}-arm64"

make_app_bundle() {
    local LABEL="$1"
    local BIN_PATH="$2"
    local OUT_DIR="$DIST_DIR/$LABEL"
    local APP_PATH="$OUT_DIR/${APP_NAME}.app"
    local ZIP_PATH="$DIST_DIR/${APP_NAME}-macOS-${LABEL}.zip"

    rm -rf "$OUT_DIR" "$ZIP_PATH"
    mkdir -p "$APP_PATH/Contents/MacOS" "$APP_PATH/Contents/Resources"

    cp "$BIN_PATH" "$APP_PATH/Contents/MacOS/$APP_NAME"
    chmod +x "$APP_PATH/Contents/MacOS/$APP_NAME"
    cp "$RES_DIR/Info.plist" "$APP_PATH/Contents/Info.plist"
    if [ -f "$RES_DIR/AppIcon.icns" ]; then
        cp "$RES_DIR/AppIcon.icns" "$APP_PATH/Contents/Resources/AppIcon.icns"
    fi

    if command -v codesign >/dev/null 2>&1; then
        codesign --force --deep --sign - "$APP_PATH" >/dev/null 2>&1 || true
    fi

    (cd "$OUT_DIR" && ditto -c -k --sequesterRsrc --keepParent "${APP_NAME}.app" "$ZIP_PATH")
    echo "    Packaged $ZIP_PATH ($(du -h "$ZIP_PATH" | awk '{print $1}'))"

    # Create DMG installer with Applications symlink
    local DMG_PATH="$DIST_DIR/${APP_NAME}-macOS-${LABEL}.dmg"
    local DMG_STAGE="$BUILD_DIR/dmg-stage-${LABEL}"
    rm -rf "$DMG_STAGE" "$DMG_PATH"
    mkdir -p "$DMG_STAGE"
    cp -R "$APP_PATH" "$DMG_STAGE/"
    ln -s /Applications "$DMG_STAGE/Applications"
    hdiutil create -volname "${APP_NAME} (${LABEL})" -srcfolder "$DMG_STAGE" -ov -format UDZO "$DMG_PATH" >/dev/null
    rm -rf "$DMG_STAGE"
    echo "    Packaged $DMG_PATH ($(du -h "$DMG_PATH" | awk '{print $1}'))"
}

echo "==> Packaging .app bundles and .zip archives..."
make_app_bundle "x86_64" "$BUILD_DIR/${APP_NAME}-x86_64"
make_app_bundle "arm64" "$BUILD_DIR/${APP_NAME}-arm64"
make_app_bundle "Universal" "$BIN_UNI"

echo "==> Running self-test on host architecture..."
HOST_ARCH="$(uname -m)"
if [ "$HOST_ARCH" = "arm64" ]; then
    "$DIST_DIR/arm64/${APP_NAME}.app/Contents/MacOS/$APP_NAME" --self-test
else
    "$DIST_DIR/x86_64/${APP_NAME}.app/Contents/MacOS/$APP_NAME" --self-test
fi

echo "==> Verifying binary architectures:"
lipo -info "$DIST_DIR/x86_64/${APP_NAME}.app/Contents/MacOS/$APP_NAME"
lipo -info "$DIST_DIR/arm64/${APP_NAME}.app/Contents/MacOS/$APP_NAME"
lipo -info "$DIST_DIR/Universal/${APP_NAME}.app/Contents/MacOS/$APP_NAME"

echo "==> Done! Output in $DIST_DIR"
