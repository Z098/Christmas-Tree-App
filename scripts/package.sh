#!/usr/bin/env bash
# Builds and zips the app for one platform.
#   scripts/package.sh <rid> [version]
#   rid: win-x64 | linux-x64 | linux-arm64 | osx-arm64 | osx-x64   (osx-* must run on a Mac)
# Output: dist/ChristmasTree-v<version>-<platform>.zip
set -euo pipefail
RID="$1"; VERSION="${2:-2.0.0}"; VERSION="${VERSION#v}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/out/$RID"; DIST="$ROOT/dist"
rm -rf "$OUT"; mkdir -p "$OUT" "$DIST"

case "$RID" in
  win-*)   PLATFORM="windows-${RID#win-}" ;;
  linux-*) PLATFORM="linux-${RID#linux-}" ;;
  osx-*)   PLATFORM="macos-${RID#osx-}"; PLATFORM="${PLATFORM/arm64/apple-silicon}"; PLATFORM="${PLATFORM/x64/intel}" ;;
  *) echo "unknown rid $RID"; exit 1 ;;
esac
ZIP="$DIST/ChristmasTree-v$VERSION-$PLATFORM.zip"
rm -f "$ZIP"

common=(-c Release -r "$RID" --self-contained true -p:Version="$VERSION")

if [[ "$RID" == osx-* ]]; then
  # macOS: a proper .app bundle
  APP="$OUT/Christmas Tree.app"
  dotnet publish "$ROOT/src/ChristmasTree.csproj" "${common[@]}" -o "$APP/Contents/MacOS"
  mkdir -p "$APP/Contents/Resources"
  sed "s/__VERSION__/$VERSION/g" "$ROOT/packaging/macos/Info.plist" > "$APP/Contents/Info.plist"
  ICONSET="$OUT/tree.iconset"; mkdir -p "$ICONSET"
  for s in 16 32 128 256 512; do
    sips -z $s $s "$ROOT/src/Assets/icon-1024.png" --out "$ICONSET/icon_${s}x${s}.png" >/dev/null
    sips -z $((s*2)) $((s*2)) "$ROOT/src/Assets/icon-1024.png" --out "$ICONSET/icon_${s}x${s}@2x.png" >/dev/null
  done
  iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/tree.icns"
  rm -rf "$ICONSET"
  codesign --force --deep --sign - "$APP"     # ad-hoc signature (required to run on Apple Silicon)
  cp "$ROOT/LICENSE" "$OUT/LICENSE"
  (cd "$OUT" && ditto -c -k --sequesterRsrc --keepParent "Christmas Tree.app" "$ZIP" && zip -q "$ZIP" LICENSE)
else
  # Windows / Linux: one self-contained executable
  dotnet publish "$ROOT/src/ChristmasTree.csproj" "${common[@]}" \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o "$OUT/bin"
  STAGE="$OUT/ChristmasTree"; mkdir -p "$STAGE"
  if [[ "$RID" == win-* ]]; then
    cp "$OUT/bin/ChristmasTree.exe" "$STAGE/"
  else
    cp "$OUT/bin/ChristmasTree" "$STAGE/"; chmod +x "$STAGE/ChristmasTree"
    cp "$ROOT/packaging/linux/christmas-tree.desktop" "$STAGE/"
    cp "$ROOT/src/Assets/tree.png" "$STAGE/christmas-tree.png"
  fi
  cp "$ROOT/LICENSE" "$STAGE/"
  (cd "$OUT" && if command -v zip >/dev/null; then zip -qr "$ZIP" ChristmasTree; else powershell -NoProfile -Command "Compress-Archive -Path ChristmasTree -DestinationPath '$(cygpath -w "$ZIP")'"; fi)
fi
ls -l "$ZIP"
