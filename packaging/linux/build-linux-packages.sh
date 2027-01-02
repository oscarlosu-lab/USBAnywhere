#!/usr/bin/env bash
set -euo pipefail

RID="linux-x64"
VERSION="4.0.1"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --rid)
      RID="${2:-}"
      shift 2
      ;;
    --version)
      VERSION="${2:-}"
      shift 2
      ;;
    -h|--help)
      echo "Usage: $0 [--rid linux-x64|linux-arm64] [--version 3.7.0]"
      exit 0
      ;;
    *)
      echo "Unknown option: $1" >&2
      exit 1
      ;;
  esac
done

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
PROJECT_PATH="$REPO_ROOT/linux/src/USBAnywhere.Linux/USBAnywhere.Linux.csproj"
OUT_ROOT="$REPO_ROOT/dist/linux/$RID"
PUBLISH_DIR="$OUT_ROOT/publish"
STAGE_DIR="$OUT_ROOT/stage"

rm -rf "$OUT_ROOT"
mkdir -p "$PUBLISH_DIR" "$STAGE_DIR"

dotnet publish "$PROJECT_PATH" \
  -c Release \
  -r "$RID" \
  --self-contained true \
  -p:Version="$VERSION" \
  -o "$PUBLISH_DIR"

# The .deb and AppImage copy from here, so the program must already be executable
chmod 755 "$PUBLISH_DIR/USBAnywhere.Linux"

cp -a "$PUBLISH_DIR"/. "$STAGE_DIR/"
cp "$REPO_ROOT/scripts/usbanywhere-ctl" "$STAGE_DIR/usbanywhere-ctl"
cp "$SCRIPT_DIR/usbanywhere.desktop" "$STAGE_DIR/usbanywhere.desktop"
cp "$SCRIPT_DIR/usbanywhere.png" "$STAGE_DIR/usbanywhere.png"
cp "$SCRIPT_DIR/com.oscarlosu.usbanywhere.policy" "$STAGE_DIR/com.oscarlosu.usbanywhere.policy"
chmod 755 "$STAGE_DIR/USBAnywhere.Linux" "$STAGE_DIR/usbanywhere-ctl"

cat > "$STAGE_DIR/install-desktop.sh" << 'EOF'
#!/usr/bin/env bash
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
install -d /opt/usbanywhere /usr/local/bin /usr/share/applications /usr/share/polkit-1/actions /usr/share/icons/hicolor/256x256/apps
cp -a "$HERE"/. /opt/usbanywhere/
ln -sf /opt/usbanywhere/USBAnywhere.Linux /usr/bin/usbanywhere
install -m 755 "$HERE/usbanywhere-ctl" /usr/local/bin/usbanywhere-ctl
install -m 644 "$HERE/usbanywhere.desktop" /usr/share/applications/usbanywhere.desktop
install -m 644 "$HERE/usbanywhere.png" /usr/share/icons/hicolor/256x256/apps/usbanywhere.png
install -m 644 "$HERE/com.oscarlosu.usbanywhere.policy" /usr/share/polkit-1/actions/com.oscarlosu.usbanywhere.policy
echo "USBAnywhere Linux desktop integration installed."
EOF
chmod 755 "$STAGE_DIR/install-desktop.sh"

TAR_NAME="USBAnywhere-Linux-${RID}-v${VERSION}.tar.gz"
tar -C "$STAGE_DIR" -czf "$OUT_ROOT/$TAR_NAME" .
echo "Built tarball: $OUT_ROOT/$TAR_NAME"

if command -v dpkg-deb >/dev/null 2>&1; then
  DEB_ARCH="amd64"
  if [[ "$RID" == "linux-arm64" ]]; then
    DEB_ARCH="arm64"
  fi
  DEB_ROOT="$OUT_ROOT/deb"
  mkdir -p "$DEB_ROOT/DEBIAN" \
           "$DEB_ROOT/opt/usbanywhere" \
           "$DEB_ROOT/usr/bin" \
           "$DEB_ROOT/usr/local/bin" \
           "$DEB_ROOT/usr/share/applications" \
           "$DEB_ROOT/usr/share/polkit-1/actions" \
           "$DEB_ROOT/usr/share/icons/hicolor/256x256/apps"
  cp -a "$PUBLISH_DIR"/. "$DEB_ROOT/opt/usbanywhere/"
  install -m 755 "$REPO_ROOT/scripts/usbanywhere-ctl" "$DEB_ROOT/usr/local/bin/usbanywhere-ctl"
  install -m 644 "$SCRIPT_DIR/usbanywhere.desktop" "$DEB_ROOT/usr/share/applications/usbanywhere.desktop"
  install -m 644 "$SCRIPT_DIR/usbanywhere.png" "$DEB_ROOT/usr/share/icons/hicolor/256x256/apps/usbanywhere.png"
  install -m 644 "$SCRIPT_DIR/com.oscarlosu.usbanywhere.policy" "$DEB_ROOT/usr/share/polkit-1/actions/com.oscarlosu.usbanywhere.policy"
  ln -sf /opt/usbanywhere/USBAnywhere.Linux "$DEB_ROOT/usr/bin/usbanywhere"

  # ICU is only recommended because its package name changes with every version: one missing here must not block the installation.
  cat > "$DEB_ROOT/DEBIAN/control" << EOF
Package: usbanywhere
Version: $VERSION
Section: net
Priority: optional
Architecture: $DEB_ARCH
Depends: libc6, libgcc-s1, libstdc++6, libssl3t64 | libssl3 | libssl1.1, libfontconfig1, libx11-6, libice6, libsm6, policykit-1 | pkexec, python3, kmod
Recommends: libicu78 | libicu76 | libicu74 | libicu72 | libicu70 | libicu67 | libicu66, usbip | linux-tools-generic
Maintainer: oscarlosu-lab <https://github.com/oscarlosu-lab/USBAnywhere>
Description: Free, open-source USB-over-IP client and server GUI for Linux
EOF
  # Without this, the files would belong to the account that built the package, also once installed.
  dpkg-deb --root-owner-group --build "$DEB_ROOT" "$OUT_ROOT/usbanywhere_${VERSION}_${DEB_ARCH}.deb"
  echo "Built deb: $OUT_ROOT/usbanywhere_${VERSION}_${DEB_ARCH}.deb"
else
  echo "dpkg-deb not found; skipped .deb build."
fi

if command -v appimagetool >/dev/null 2>&1; then
  APPDIR="$OUT_ROOT/USBAnywhere.AppDir"
  mkdir -p "$APPDIR/usr/bin" "$APPDIR/usr/share/applications"
  cp -a "$PUBLISH_DIR"/. "$APPDIR/usr/bin/"
  cp "$SCRIPT_DIR/usbanywhere.desktop" "$APPDIR/usbanywhere.desktop"
  cp "$SCRIPT_DIR/usbanywhere.png" "$APPDIR/usbanywhere.png"
  cat > "$APPDIR/AppRun" << 'EOF'
#!/usr/bin/env bash
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec "$HERE/usr/bin/USBAnywhere.Linux" "$@"
EOF
  chmod 755 "$APPDIR/AppRun"
  appimagetool "$APPDIR" "$OUT_ROOT/USBAnywhere-${RID}-v${VERSION}.AppImage"
  echo "Built AppImage: $OUT_ROOT/USBAnywhere-${RID}-v${VERSION}.AppImage"
else
  echo "appimagetool not found; skipped AppImage build."
fi
