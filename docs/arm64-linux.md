# ARM64 / aarch64 Linux

Status: **built and smoke-tested on this tree; no Huawei device has been flashed from an
aarch64 host yet.** Everything below describes what the code does, not what has been
proven against hardware. Device-side behaviour (VCOM handshake, loader upload, fastboot
writes) is architecture-independent by construction — it is the same USB protocol driven
by the same bundled loader blobs — but "same protocol" is an argument, not a measurement.

## What used to be x86-64 only

The app, the CLI and the test harnesses were always architecture-neutral managed code; only
the build and packaging pipeline was pinned to x86-64, in six places that had to be found one
by one:

| Place | Before | Now |
| :--- | :--- | :--- |
| `packaging/publish.sh` | `dotnet publish -r linux-x64`, `-march=x86-64` | RID and ISA flags from `packaging/arch.sh` |
| `fastboot-modern/build.sh` | `-DCMAKE_CXX_FLAGS='-march=x86-64 -mtune=generic'` | same `KIRIN_NATIVE_MARCH` as the rest of the tree |
| `packaging/build-appimage.sh` | `appimagetool-x86_64.AppImage`, `ARCH=x86_64`, `-x86_64.AppImage` output | arch-aware tool/asset names, per-arch glibc floor |
| `packaging/build-deb.sh` | `ARCH=amd64` hardcoded | `arm64` on aarch64, plus a wrong-architecture guard |
| `packaging/check-portable-elf.py` | only "no higher x86 ISA" checks | ELF machine must match the target; aarch64 gets the SVE/baseline check |
| `packaging/PKGBUILD` | `arch=('x86_64')` | `arch=('x86_64' 'aarch64')` |

`packaging/arch.sh` is the single source of truth: it maps the host (`uname -m`) to the .NET
RID, the dpkg architecture, the baseline compiler flags, the AppImage tool name and the
portable glibc floor. Every entry point sources it, so a new architecture-specific detail
cannot rot in one script while working in another.

```sh
# host architecture (the normal case: build on the machine you will run on)
./packaging/publish.sh publish-out

# cross build: needs a matching toolchain (aarch64-linux-gnu-gcc) and native libraries
KIRIN_ARCH=aarch64 ./packaging/publish.sh publish-out-arm64
```

## Baseline ISA

Native components (`libkirin_usb_update.so`, the bundled `fastboot`, `mke2fs.android`,
`make_f2fs`) are built for **ARMv8-A** (`-march=armv8-a -mtune=generic`): no LSE atomics,
no SVE/SVE2, no i8mm/bf16. That covers every Kirin-era host from Cortex-A53 (Kirin 620/65x)
to Oryon, and it is what `packaging/check-portable-elf.py` re-checks after a build by
grepping the disassembly of the shipped helpers for SVE vector operands.

The .NET runtime is Microsoft's own `linux-arm64` build; it uses runtime CPU dispatch
internally and is not scanned by that check.

## Build prerequisites (aarch64)

Same as [fastboot-modern/README.md](../fastboot-modern/README.md), plus the .NET 10 SDK for
`linux-arm64`:

```sh
sudo apt install build-essential pkg-config libusb-1.0-0-dev cmake ninja-build \
     libprotobuf-dev protobuf-compiler libbrotli-dev liblz4-dev libpcre2-dev \
     libzstd-dev libgtest-dev libgmock-dev zlib1g-dev python3 curl
# .NET 10 SDK: builds.dotnet.microsoft.com/dotnet/Sdk/10.0.4xx/dotnet-sdk-10.0.4xx-linux-arm64.tar.gz
```

The `aarch64-linux-gnu-gcc` cross toolchain is only needed for `KIRIN_ARCH=x86_64` /
`KIRIN_ARCH=aarch64` cross builds, not for native ones.

## NuGet on a China-network host

`api.nuget.org` is unreachable from some campus networks; `globalcdn.nuget.org` (the CDN
serving the `.nupkg` files) often still is. Feed NuGet a local folder feed instead of the
default source:

```sh
mkdir -p ~/.nuget-local-feed
curl -x http://127.0.0.1:7890 -o ~/.nuget-local-feed/avalonia.11.3.23.nupkg \
  https://globalcdn.nuget.org/packages/avalonia.11.3.23.nupkg
# ... one .nupkg per package, transitively closed; then:
KIRIN_NUGET_SOURCE=$HOME/.nuget-local-feed ./packaging/publish.sh publish-out
```

`KIRIN_NUGET_SOURCE` is passed to both `dotnet publish` calls as `-p:RestoreSources=`, so the
offline feed replaces nuget.org rather than adding to it. A self-contained publish also needs
`Microsoft.NETCore.App.Runtime.linux-arm64` and `Microsoft.AspNetCore.App.Runtime.linux-arm64`
(the versions matching the SDK), which are ordinary packages on the same CDN.

## What the aarch64 build produces

Same four assets as x86-64, with `aarch64` / `arm64` in the names:

| Asset | Notes |
| :--- | :--- |
| `kirin-tool-linux-<ver>-aarch64.AppImage` | portable GUI; needs an `aarch64` AppImage runtime |
| `kirin-tool-linux_<ver>_arm64.deb` | `Architecture: arm64`, same layout and Depends lists |
| `kirin-tool-linux-<ver>-aarch64.tar.gz` | the deb tree for `~/opt` installs |
| `kirin-tool-cli-<ver>-linux-arm64` | single-file headless CLI / MCP stdio server |

`packaging/build-deb.sh` refuses to package a publish tree whose `BUILD-ARCH` (written by
`publish.sh`) or whose `libkirin_usb_update.so` ELF machine does not match the target: a
mixed-architecture tree installs cleanly and then dies at startup, which is the one failure
mode worth a hard stop.

## AppImage on aarch64

`packaging/build-appimage.sh` uses `appimagetool-aarch64.AppImage` and `ARCH=aarch64` and
keeps the same glibc floor (2.31, Ubuntu 20.04 arm64). Building a *portable* appimage still
requires an old-glibc arm64 rootfs; on a current distro use `KIRIN_PORTABLE=0`, which skips
the floor check (and the `gcc-10` pin) for a host-native image, e.g. a local smoke test.
Such an image runs only on hosts at least as new as the build host — do not ship it.

## Verification performed on this tree

- `packaging/publish.sh` runs to completion on aarch64 (Debian sid, .NET 10.0.405, GCC 14),
  producing the app tree, the bundled fastboot engine and both USB probes.
- `publish-out/fastboot/fastboot --version` reports the Huawei-parity build.
- `publish-out/KirinTool.Cli --help`, `version` and an `mcp` stdio `tools/list` round-trip.
- `packaging/build-deb.sh` produces `kirin-tool-linux_3.0.0_arm64.deb` and its own
  `depends`/layout self-checks pass.
- `packaging/check-portable-elf.py --arch aarch64` passes over the whole tree.

Not verified: any flashing, unlock or VCOM step from an aarch64 host, and the arm64
AppImage (built only as a host-native image, see above).
