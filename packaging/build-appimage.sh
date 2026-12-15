#!/usr/bin/env bash
# Portable AppImage: run in Ubuntu 20.04 (glibc 2.31) or an older supported build image.
# Usage: packaging/build-appimage.sh NEW-PUBLISH-DIR [VERSION]
# See docs/portable-appimage.md. Never copy optimized host libraries into the image.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
# shellcheck source=packaging/arch.sh
. "$ROOT/packaging/arch.sh"
VERSION="${2:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$ROOT/Kirin-Tool.csproj" | head -n1)}"
PUBLISH_DIR="$(realpath -m "${1:-$ROOT/publish-out}")"
HOST_GLIBC="$(getconf GNU_LIBC_VERSION | awk '{print $2}')"
# Opt-out for host-native images that are not meant to be portable (e.g. a quick
# local arm64 smoke build): KIRIN_PORTABLE=0. Releases keep the default.
PORTABLE="${KIRIN_PORTABLE:-1}"
if [ "$PORTABLE" != 0 ] && [[ "$(printf '%s\n' "$HOST_GLIBC" "$KIRIN_PORTABLE_GLIBC" | sort -V | tail -n1)" != "$KIRIN_PORTABLE_GLIBC" ]]; then
    echo "Portable AppImage must be built with glibc <= $KIRIN_PORTABLE_GLIBC; host is $HOST_GLIBC. See docs/portable-appimage.md (KIRIN_PORTABLE=0 for a host-native image)." >&2
    exit 1
fi
export KIRIN_NATIVE_CFLAGS="-O2 -Wall $KIRIN_NATIVE_MARCH"
export KIRIN_NATIVE_LDFLAGS=''
export CC="${CC:-gcc-10}" CXX="${CXX:-g++-10}"
# gcc-10/g++-10 only exist on the Ubuntu 20.04 build images; a host-native arm64
# build (KIRIN_PORTABLE=0) uses the distro compiler instead of failing on CC.
if ! command -v "$CC" >/dev/null 2>&1 && [ "$PORTABLE" = 0 ]; then
    export CC=gcc CXX=g++
fi
make -C "$ROOT/native/usb-update" clean
"$ROOT/packaging/publish.sh" "$PUBLISH_DIR"
# Optional: carry the headless CLI (single self-contained file) inside the AppImage.
# The release pipeline publishes it beforehand and passes the path in.
if [[ -n "${KIRIN_CLI_BINARY:-}" ]]; then
    [[ -x "$KIRIN_CLI_BINARY" ]] || { echo "KIRIN_CLI_BINARY is not executable: $KIRIN_CLI_BINARY" >&2; exit 1; }
    install -m755 "$KIRIN_CLI_BINARY" "$PUBLISH_DIR/KirinTool.Cli"
fi
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
LIBUSB_SOURCE="${KIRIN_LIBUSB_SOURCE:-$STAGE/libusb-1.0.30.tar.bz2}"
if [[ ! -f "$LIBUSB_SOURCE" ]]; then
    curl -fsSLo "$LIBUSB_SOURCE" https://github.com/libusb/libusb/releases/download/v1.0.30/libusb-1.0.30.tar.bz2
fi
printf '%s  %s\n' fea36f34f9156400209595e300840767ab1a385ede1dc7ee893015aea9c6dbaf "$LIBUSB_SOURCE" | sha256sum -c -
tar --no-same-owner -xf "$LIBUSB_SOURCE" -C "$STAGE"
# Netlink backend avoids carrying libudev/systemd ABI requirements into the bundle.
(cd "$STAGE/libusb-1.0.30" && CFLAGS="$KIRIN_NATIVE_CFLAGS" LDFLAGS='' ./configure --disable-static --disable-udev && make -j2)
cp -L "$STAGE/libusb-1.0.30/libusb/.libs/libusb-1.0.so.0" "$PUBLISH_DIR/libusb-1.0.so.0"
cp "$ROOT/native/usb-update/LICENSE.libusb" "$PUBLISH_DIR/licenses/LICENSE.libusb"
printf 'libusb 1.0.30; %s; netlink backend; corresponding source: https://github.com/libusb/libusb/releases/tag/v1.0.30\n' "$KIRIN_CPU_BASELINE" > "$PUBLISH_DIR/licenses/libusb-source.txt"
cp "$ROOT/docs/portable-appimage.md" "$PUBLISH_DIR/docs/"
python3 "$ROOT/packaging/check-portable-elf.py" "$PUBLISH_DIR" --arch "$KIRIN_ARCH"
printf 'Build glibc: %s\nCPU: %s\nlibusb: 1.0.30, netlink, no libudev dependency\nSDK: %s\nCompiler: %s\n' \
 "$HOST_GLIBC" "$KIRIN_CPU_BASELINE" "$(dotnet --version)" "$($CC -dumpfullversion)" > "$PUBLISH_DIR/PORTABLE-BUILD"
APPDIR="$STAGE/AppDir"
mkdir -p "$APPDIR/usr/bin"
cp -a "$PUBLISH_DIR/." "$APPDIR/usr/bin/"
install -m755 "$ROOT/packaging/AppRun" "$APPDIR/AppRun"
install -m644 "$ROOT/packaging/kirin-tool-appimage.desktop" "$APPDIR/kirin-tool.desktop"
install -m644 "$ROOT/packaging/kirin-tool.png" "$APPDIR/kirin-tool.png"
TOOL="$(realpath -m "${APPIMAGETOOL:-$ROOT/$KIRIN_APPIMAGETOOL}")"
if [[ ! -f "$TOOL" ]]; then
    curl -fsSLo "$TOOL" "https://github.com/AppImage/appimagetool/releases/download/continuous/$KIRIN_APPIMAGETOOL"
fi
if [[ ! -x "$TOOL" ]]; then chmod +x "$TOOL"; fi
OUT="${KIRIN_APPIMAGE_OUT:-$ROOT/kirin-tool-linux-$VERSION-$KIRIN_ARCH.AppImage}"
RUNTIME_ARGS=()
if [[ -n "${APPIMAGE_RUNTIME:-}" ]]; then RUNTIME_ARGS=(--runtime-file "$APPIMAGE_RUNTIME"); fi
ARCH="$KIRIN_APPIMAGE_ARCH" "$TOOL" --appimage-extract-and-run "${RUNTIME_ARGS[@]}" "$APPDIR" "$OUT"
chmod +x "$OUT"
echo "AppImage: $OUT"
