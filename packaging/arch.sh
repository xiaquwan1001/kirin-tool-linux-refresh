#!/usr/bin/env bash
# Single source of truth for "which Linux CPU architecture is this build for".
#
# Every build/packaging entry point (publish.sh, build-deb.sh, build-appimage.sh,
# fastboot-modern/build.sh) sources this file instead of spelling x86-64 details
# inline, so aarch64 support cannot rot in one script while working in another.
#
# Sourced, never executed: `source packaging/arch.sh`.
#
# Exports
#   KIRIN_ARCH            x86_64 | aarch64           (package / AppImage naming)
#   KIRIN_RID             linux-x64 | linux-arm64    (.NET runtime identifier)
#   KIRIN_DEB_ARCH        amd64 | arm64              (dpkg Control: Architecture)
#   KIRIN_NATIVE_MARCH    baseline cc/c++ ISA flags  (no host-specific tuning)
#   KIRIN_ELF_MACHINE     EM_X86_64 | EM_AARCH64     (readelf/ELF check)
#   KIRIN_APPIMAGE_ARCH   x86_64 | aarch64           (appimagetool ARCH=)
#   KIRIN_APPIMAGETOOL    appimagetool file name     (continuous release asset)
#   KIRIN_PORTABLE_GLIBC  glibc floor of the portable AppImage (2.31 both arches)
#
# Overrides: KIRIN_ARCH (cross-builds), plus any of the individual KIRIN_* values.
# The default is the host architecture; an unknown host is a hard error rather
# than a silent fallback to x86-64, because that silently produces the wrong
# architecture in a package name.

KIRIN_ARCH="${KIRIN_ARCH:-}"
if [ -z "$KIRIN_ARCH" ]; then
  case "$(uname -m)" in
    x86_64|amd64)  KIRIN_ARCH=x86_64 ;;
    aarch64|arm64) KIRIN_ARCH=aarch64 ;;
    *)
      echo "arch.sh: unsupported host architecture '$(uname -m)' (supported: x86_64, aarch64)." >&2
      echo "arch.sh: cross-building a supported target? set KIRIN_ARCH=x86_64|aarch64 explicitly." >&2
      return 1 2>/dev/null || exit 1
      ;;
  esac
fi

case "$KIRIN_ARCH" in
  x86_64)
    KIRIN_RID="${KIRIN_RID:-linux-x64}"
    KIRIN_DEB_ARCH="${KIRIN_DEB_ARCH:-amd64}"
    # Baseline of the x86-64 ABI (SSE2, no AVX): runs on every x86-64 CPU, which is
    # what a portable AppImage promises.
    KIRIN_NATIVE_MARCH="${KIRIN_NATIVE_MARCH:--march=x86-64 -mtune=generic}"
    KIRIN_ELF_MACHINE="${KIRIN_ELF_MACHINE:-EM_X86_64}"
    KIRIN_APPIMAGE_ARCH="${KIRIN_APPIMAGE_ARCH:-x86_64}"
    KIRIN_APPIMAGETOOL="${KIRIN_APPIMAGETOOL:-appimagetool-x86_64.AppImage}"
    KIRIN_CPU_BASELINE="${KIRIN_CPU_BASELINE:-baseline x86-64}"
    ;;
  aarch64)
    KIRIN_RID="${KIRIN_RID:-linux-arm64}"
    KIRIN_DEB_ARCH="${KIRIN_DEB_ARCH:-arm64}"
    # ARMv8-A is the AArch64 baseline: no LSE atomics, no SVE, no i8mm/bf16. Tuning
    # stays generic because arm64 machines in the field range from Cortex-A53
    # (Kirin 620/65x) to Oryon; anything newer is an opt-in KIRIN_NATIVE_MARCH.
    KIRIN_NATIVE_MARCH="${KIRIN_NATIVE_MARCH:--march=armv8-a -mtune=generic}"
    KIRIN_ELF_MACHINE="${KIRIN_ELF_MACHINE:-EM_AARCH64}"
    KIRIN_APPIMAGE_ARCH="${KIRIN_APPIMAGE_ARCH:-aarch64}"
    KIRIN_APPIMAGETOOL="${KIRIN_APPIMAGETOOL:-appimagetool-aarch64.AppImage}"
    KIRIN_CPU_BASELINE="${KIRIN_CPU_BASELINE:-baseline armv8-a}"
    ;;
  *)
    echo "arch.sh: KIRIN_ARCH='$KIRIN_ARCH' is not supported (x86_64 | aarch64)." >&2
    return 1 2>/dev/null || exit 1
    ;;
esac

# Portable AppImage glibc floor: Ubuntu 20.04 is the oldest archive that still
# builds the vendored libziparchive (C++20, GCC 10) on both architectures, and
# both of its images ship glibc 2.31.
KIRIN_PORTABLE_GLIBC="${KIRIN_PORTABLE_GLIBC:-2.31}"

export KIRIN_ARCH KIRIN_RID KIRIN_DEB_ARCH KIRIN_NATIVE_MARCH KIRIN_ELF_MACHINE \
       KIRIN_APPIMAGE_ARCH KIRIN_APPIMAGETOOL KIRIN_CPU_BASELINE KIRIN_PORTABLE_GLIBC
