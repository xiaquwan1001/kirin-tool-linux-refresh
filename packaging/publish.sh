#!/usr/bin/env bash
# One fresh app/native publish path for Arch and AppImage. No USB operations.
# Architecture comes from packaging/arch.sh (host by default, KIRIN_ARCH to override).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
# shellcheck source=packaging/arch.sh
. "$ROOT/packaging/arch.sh"
OUT="$(realpath -m "${1:-$ROOT/publish-out}")"
if [[ -e "$OUT" ]]; then echo "Publish destination must be new: $OUT" >&2; exit 1; fi
cd "$ROOT"
COMMIT="${KIRIN_BUILD_COMMIT:-}"
if [[ -z "$COMMIT" && -f BUILD-COMMIT ]]; then COMMIT="$(cat BUILD-COMMIT)"; fi
if [[ -z "$COMMIT" ]]; then COMMIT="$(git rev-parse HEAD)"; fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
# Avoid makepkg host-specific CPU flags; both formats use the same native inputs.
# KIRIN_NATIVE_CFLAGS is the portable-AppImage override; the default keeps the
# baseline ISA of $KIRIN_ARCH and nothing more.
export CFLAGS="${KIRIN_NATIVE_CFLAGS:--O2 -Wall $KIRIN_NATIVE_MARCH}" LDFLAGS="${KIRIN_NATIVE_LDFLAGS:-}"
# Offline / mirror builds: KIRIN_NUGET_SOURCE replaces the default nuget.org source
# (a local folder feed of .nupkg files, or a comma-separated source list). Needed
# where api.nuget.org is unreachable; CI keeps the default.
RESTORE_ARGS=()
if [[ -n "${KIRIN_NUGET_SOURCE:-}" ]]; then RESTORE_ARGS=(-p:RestoreSources="$KIRIN_NUGET_SOURCE"); fi
dotnet publish Kirin-Tool.csproj -c Release -r "$KIRIN_RID" --self-contained true \
  "${RESTORE_ARGS[@]}" \
  -p:PublishTrimmed=false -p:DebugType=none -p:DebugSymbols=false -p:NuGetAudit=false \
  -p:SourceRevisionId="$COMMIT" -o "$OUT"
"$ROOT/fastboot-modern/build.sh" "$OUT"
for probe in UsbUpdateProbe VcomOpenProbe; do
  TEMP="$(mktemp -d)"
  dotnet publish "tests/$probe/$probe.csproj" -c Release -r "$KIRIN_RID" --self-contained false \
    "${RESTORE_ARGS[@]}" \
    -p:NuGetAudit=false -p:SourceRevisionId="$COMMIT" -o "$TEMP"
  for suffix in '' .dll .deps.json .runtimeconfig.json; do cp "$TEMP/$probe$suffix" "$OUT/"; done
  rm -rf "$TEMP"
done
# ---- VCOM loader set (D-20) ----
# The csproj Content glob (loaders/**/*, CopyToPublishDirectory) is what puts loaders/ into the
# tree; this call proves it happened. Without the check a publish tree can silently ship without
# loaders/, and only a VCOM unlock on the packaged build notices - as "Loader directory for <cpu>
# not found", which reads like a host permission problem instead of a packaging bug.
"$ROOT/packaging/check-loaders.sh" "$OUT"
mkdir -p "$OUT/licenses" "$OUT/docs"
cp LICENSE "$OUT/licenses/LICENSE"
cp Assets/Fonts/LICENSE.txt "$OUT/licenses/LICENSE.fluent-system-icons"
cp native/usb-update/LICENSE "$OUT/licenses/LICENSE.usb-bridge"
cp fastboot-src/NOTICE "$OUT/licenses/NOTICE.fastboot-src"
cp docs/{stable-release,testing-checklist,usb-update-userspace,partition-extractor,native-windows-port,windows-ui-parity,portable-appimage,windows-fastboot-audit-v2.4.3,native-fastboot-parity-v2.4.5,mate40-bootloader-analysis}.md "$OUT/docs/"
cp docs/usb-transfer-diagnostics.md "$OUT/docs/"
cp packaging/51-kirin-tool-fastboot.rules "$OUT/docs/"
printf '%s\n' "$COMMIT" > "$OUT/BUILD-COMMIT"
printf '%s (%s)\n' "$KIRIN_ARCH" "$KIRIN_RID" > "$OUT/BUILD-ARCH"
