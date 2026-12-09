#!/usr/bin/env bash
# Builds and zips the app for one platform.
#   scripts/package.sh <rid> [version]
#   rid: win-x64 | linux-x64 | linux-arm64 | osx-arm64 | osx-x64   (osx-* must run on a Mac)
# Output in dist/: ChristmasTree-v<version>-<platform>.zip plus an installer
#   (Windows -setup.exe, macOS .dmg, Linux .deb)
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

  # Installer: a disk image with the app and a shortcut to /Applications to drag it onto
  DMG="$DIST/ChristmasTree-v$VERSION-$PLATFORM.dmg"
  DMGSTAGE="$OUT/dmg"; rm -rf "$DMGSTAGE"; mkdir -p "$DMGSTAGE"
  cp -R "$APP" "$DMGSTAGE/"
  ln -s /Applications "$DMGSTAGE/Applications"
  cp "$ROOT/LICENSE" "$DMGSTAGE/LICENSE.txt"
  rm -f "$DMG"
  hdiutil create -volname "Christmas Tree" -srcfolder "$DMGSTAGE" -ov -format UDZO "$DMG" >/dev/null
  ls -l "$DMG"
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

  if [[ "$RID" == win-* ]]; then
    # Installer: Inno Setup (preinstalled on GitHub's Windows runners; otherwise install it from jrsoftware.org)
    ISCC="${ISCC:-/c/Program Files (x86)/Inno Setup 6/ISCC.exe}"
    if [[ ! -x "$ISCC" ]] && command -v choco >/dev/null; then choco install innosetup -y --no-progress >/dev/null; fi
    MSYS2_ARG_CONV_EXCL='*' "$ISCC" /Q "/DMyVersion=$VERSION" "/DSourceExe=$(cygpath -w "$STAGE/ChristmasTree.exe")" \
      "/DOutputDir=$(cygpath -w "$DIST")" "$(cygpath -w "$ROOT/packaging/windows/ChristmasTree.iss")"
    ls -l "$DIST/ChristmasTree-v$VERSION-windows-x64-setup.exe"
  else
    # Installer: a .deb package (Ubuntu, Debian, Mint, Pop!_OS ...)
    case "$RID" in linux-x64) DEBARCH=amd64 ;; linux-arm64) DEBARCH=arm64 ;; *) DEBARCH="${RID#linux-}" ;; esac
    PKG="$OUT/deb"; rm -rf "$PKG"
    mkdir -p "$PKG/DEBIAN" "$PKG/opt/christmas-tree" "$PKG/usr/bin" "$PKG/usr/share/applications" \
             "$PKG/usr/share/icons/hicolor/256x256/apps" "$PKG/usr/share/doc/christmas-tree"
    install -m 755 "$STAGE/ChristmasTree" "$PKG/opt/christmas-tree/ChristmasTree"
    ln -s /opt/christmas-tree/ChristmasTree "$PKG/usr/bin/christmas-tree"
    sed 's|^Exec=.*|Exec=/opt/christmas-tree/ChristmasTree|' "$ROOT/packaging/linux/christmas-tree.desktop" > "$PKG/usr/share/applications/christmas-tree.desktop"
    install -m 644 "$ROOT/src/Assets/tree.png" "$PKG/usr/share/icons/hicolor/256x256/apps/christmas-tree.png"
    install -m 644 "$ROOT/LICENSE" "$PKG/usr/share/doc/christmas-tree/copyright"
    SIZE_KB=$(du -sk "$PKG" | cut -f1)
    cat > "$PKG/DEBIAN/control" <<CONTROL
Package: christmas-tree
Version: $VERSION
Architecture: $DEBARCH
Maintainer: Z098 <https://github.com/Z098/Christmas-Tree-App>
Installed-Size: $SIZE_KB
Depends: libx11-6, libice6, libsm6, libfontconfig1
Recommends: libayatana-appindicator3-1 | libappindicator3-1, pipewire-bin | pulseaudio-utils | alsa-utils
Section: games
Priority: optional
Homepage: https://github.com/Z098/Christmas-Tree-App
Description: Spinning 3D Christmas tree for your desktop
 A realistic or low-poly 3D Christmas tree that sits on the desktop behind
 your windows, with twinkling lights, falling snow and a tray icon for settings.
CONTROL
    DEB="$DIST/christmas-tree_${VERSION}_${DEBARCH}.deb"
    dpkg-deb --build --root-owner-group "$PKG" "$DEB" >/dev/null
    ls -l "$DEB"
  fi
fi
ls -l "$ZIP"
