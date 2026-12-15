#!/usr/bin/env bash
# Pinned native AOSP engine plus independently reconstructed Huawei extensions.
# Build/help tests only; this script never opens a device.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
OUT="$(realpath -m "${1:?Usage: build.sh OUTPUT-DIRECTORY}")"
# Baseline ISA flags for the target architecture (packaging/arch.sh is the single
# source of truth; the inline fallback keeps this script usable standalone).
if [[ -f "$HERE/../packaging/arch.sh" ]]; then
    # shellcheck source=../packaging/arch.sh
    . "$HERE/../packaging/arch.sh"
else
    case "$(uname -m)" in
        aarch64|arm64) KIRIN_NATIVE_MARCH='-march=armv8-a -mtune=generic' ;;
        *)             KIRIN_NATIVE_MARCH='-march=x86-64 -mtune=generic' ;;
    esac
fi
NATIVE_FLAGS="-O2 ${KIRIN_NATIVE_MARCH:-}"
WORK="${KIRIN_FASTBOOT_BUILD_DIR:-$HERE/.build}"
ARCHIVE="${KIRIN_FASTBOOT_SOURCE_ARCHIVE:-$WORK/android-tools-35.0.2.tar.xz}"
SHA=d2c3222280315f36d8bfa5c02d7632b47e365bfe2e77e99a3564fb6576f04097
# Provenance pin for the reconstructed-source fallback: the commit the 35.0.2 tag
# points at. A tarball rebuilt from it is the same code as the release archive.
TAG_COMMIT=e925c4c7cededcd725fb390806610bea63366c14
SOURCE_KIND="official release tarball, SHA256 $SHA"

tarball_sha() { sha256sum "$1" | cut -d' ' -f1; }

# Where GitHub is unreachable (some campus networks), rebuild the release archive
# from the pinned tag of a repository that mirrors github.com/nmeum/android-tools.
# Submodules keep their upstream android.googlesource.com URLs, which are usually
# reachable where github.com is not. The result is the same source tree, and the
# tag commit is verified instead of the archive checksum.
reconstruct_archive() {
    local mirror="$1" stage="$WORK/source/.rebuild/android-tools-35.0.2" commit
    rm -rf "$WORK/source/.rebuild"
    mkdir -p "$(dirname "$stage")"
    git clone --quiet --depth 1 --branch "${KIRIN_FASTBOOT_SOURCE_TAG:-35.0.2}" "$mirror" "$stage"
    commit="$(git -C "$stage" rev-parse HEAD)"
    if [[ "$commit" != "$TAG_COMMIT" ]]; then
        echo "✗ $mirror tag ${KIRIN_FASTBOOT_SOURCE_TAG:-35.0.2} is $commit, expected $TAG_COMMIT" >&2
        return 1
    fi
    # shellcheck disable=SC2046 # one path per submodule, no spaces in these paths
    git -C "$stage" submodule update --init --depth 1 --jobs "${KIRIN_BUILD_JOBS:-4}" \
        $(git -C "$stage" submodule status | awk '{print $2}')
    tar --format=pax --sort=name --exclude=.git --no-same-owner \
        -cJf "$ARCHIVE" -C "$WORK/source/.rebuild" android-tools-35.0.2
    rm -rf "$WORK/source/.rebuild"
    SOURCE_KIND="reconstructed from git tag ${KIRIN_FASTBOOT_SOURCE_TAG:-35.0.2} @ $TAG_COMMIT of $mirror (archive SHA256 $(tarball_sha "$ARCHIVE")) — github.com was unreachable"
}

mkdir -p "$WORK" "$(dirname "$ARCHIVE")"
if [[ ! -f "$ARCHIVE" ]]; then
    if [[ -n "${KIRIN_FASTBOOT_SOURCE_GIT:-}" ]]; then
        reconstruct_archive "$KIRIN_FASTBOOT_SOURCE_GIT"
    else
        curl -fL --retry 3 -o "$ARCHIVE" https://github.com/nmeum/android-tools/releases/download/35.0.2/android-tools-35.0.2.tar.xz
    fi
fi
if [[ "$(tarball_sha "$ARCHIVE")" == "$SHA" ]]; then
    :   # official archive: nothing more to check
elif [[ -n "${KIRIN_FASTBOOT_SOURCE_GIT:-}" && -f "$ARCHIVE" ]]; then
    # A previously reconstructed archive (cache hit): re-derive the marker so the
    # provenance line does not silently claim the upstream checksum.
    SOURCE_KIND="reconstructed archive $(basename "$ARCHIVE") (SHA256 $(tarball_sha "$ARCHIVE")) from git tag ${KIRIN_FASTBOOT_SOURCE_TAG:-35.0.2} @ $TAG_COMMIT of $KIRIN_FASTBOOT_SOURCE_GIT — github.com was unreachable"
else
    printf '%s  %s\n' "$SHA" "$ARCHIVE" | sha256sum -c -
fi
SOURCE="$WORK/source/android-tools-35.0.2"
PATCH_SHA="$(cd "$HERE" && sha256sum prepare.py huawei_vendor.cpp atomic_output.h | sha256sum | cut -d' ' -f1)"
if [[ ! -f "$SOURCE/CMakeLists.txt" || ! -f "$SOURCE/.kirin-patch-sha" || "$(cat "$SOURCE/.kirin-patch-sha")" != "$PATCH_SHA" ]]; then
    mkdir -p "$WORK/source"
    # Restore pristine files before applying a changed patch version.
    tar --no-same-owner -xJf "$ARCHIVE" -C "$WORK/source"
fi
python3 "$HERE/prepare.py" "$SOURCE"
printf '%s\n' "$PATCH_SHA" > "$SOURCE/.kirin-patch-sha"
cmake -S "$SOURCE" -B "$WORK/build" -G Ninja \
    -DANDROID_TOOLS_PATCH_VENDOR=OFF -DANDROID_TOOLS_USE_BUNDLED_FMT=ON \
    -DCMAKE_BUILD_TYPE=Release -DCMAKE_C_FLAGS="$NATIVE_FLAGS" \
    -DCMAKE_CXX_FLAGS="$NATIVE_FLAGS" \
    -DCMAKE_EXE_LINKER_FLAGS='-static-libstdc++ -static-libgcc' \
    -DKIRIN_PARITY_TEST_SOURCE= \
    ${KIRIN_FASTBOOT_CMAKE_ARGS:-}
cmake --build "$WORK/build" --target fastboot mke2fs.android make_f2fs -j "${KIRIN_BUILD_JOBS:-4}"
mkdir -p "$OUT/fastboot" "$OUT/licenses" "$OUT/sources/fastboot-modern"
for name in fastboot mke2fs.android make_f2fs; do
    install -m755 "$WORK/build/vendor/$name" "$OUT/fastboot/$name"
done
install -m644 "$SOURCE/vendor/extras/ext4_utils/mke2fs.conf" "$OUT/fastboot/mke2fs.conf"
# Ship corresponding source, exact modifications and reproducible instructions
# with the GPL filesystem helpers, instead of relying on a future download.
cp "$ARCHIVE" "$OUT/sources/android-tools-35.0.2.tar.xz"
cp "$HERE/"{build.sh,test.sh,prepare.py,huawei_vendor.cpp,atomic_output.h,README.md,tests.cmake,huawei_vendor_test.cpp,cli_mock_transport.cpp,cli_tests.py} "$OUT/sources/fastboot-modern/"
python3 - "$SOURCE" "$OUT/licenses/NOTICE.fastboot-modern" <<'PY'
import pathlib, sys
root=pathlib.Path(sys.argv[1]);output=pathlib.Path(sys.argv[2])
with output.open('w') as stream:
    # Retain the complete vendored notice catalog: mixed AOSP/dependency licenses.
    for path in sorted(root.rglob('*')):
        if path.is_file() and path.name.upper().startswith(('LICENSE','NOTICE','COPYING')):
            stream.write('\n===== '+str(path.relative_to(root))+' =====\n')
            stream.write(path.read_text(errors='replace')+'\n')
PY
for notice in /usr/share/doc/gcc-*-base/copyright /usr/share/licenses/gcc*/COPYING.RUNTIME /usr/share/licenses/gcc*/RUNTIME.LIBRARY.EXCEPTION; do
    if [[ -f "$notice" ]]; then
        key="$(printf '%s' "$notice" | tr '/' '_')"
        cp "$notice" "$OUT/licenses/NOTICE.$key"
    fi
done
printf 'Patch SHA256: %s\n' "$PATCH_SHA" > "$OUT/fastboot/PATCH-PROVENANCE"
printf 'android-tools 35.0.2\nArchive SHA256: %s\nSource: %s\nHuawei extensions: shipped in sources/fastboot-modern\n' "$SHA" "$SOURCE_KIND" > "$OUT/fastboot/SOURCE-PROVENANCE"
"$OUT/fastboot/fastboot" --version
