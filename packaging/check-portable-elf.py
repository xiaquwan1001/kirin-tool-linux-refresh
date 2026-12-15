#!/usr/bin/env python3
"""Fail a portable build on a wrong CPU, newer glibc, a higher x86 ISA or a system libudev.

Usage: packaging/check-portable-elf.py PUBLISH_DIR [--arch x86_64|aarch64]

The tree must be internally consistent (one CPU architecture, nothing above the
baseline ISA), otherwise the package installs and then dies with SIGILL on the
target device. run for both architectures.

Per ELF file in the tree:
  * ELF machine matches --arch (a stray x86-64 blob in an arm64 tree is the
    classic regression of a build script that keeps one hardcoded RID);
  * required glibc symbols are <= the portable floor (KIRIN_PORTABLE_GLIBC, 2.31);
  * x86-64 only: no x86-64-v2/v3/v4 ISA requirement note;
  * aarch64 only: the shipped native helpers carry no SVE/SVE2 operand, i.e.
    nothing above the ARMv8-A baseline the build scripts request;
  * the bundled libusb has no host libudev dependency.

readelf/objdump run with LC_ALL=C: with a translated locale their output is
localized ("系统架构:"), which made the ISA grep match nothing - a green gate
that never looked at anything.
"""
import os
import re
import subprocess
import sys
from pathlib import Path

ENV = {**os.environ, "LC_ALL": "C"}
MACHINE = {"x86_64": "X86-64", "aarch64": "AArch64"}

def run(*args):
    return subprocess.check_output(list(args), text=True, env=ENV)

def machine_of(path):
    header = run("readelf", "-h", str(path))
    match = re.search(r"^\s*Machine:\s*(.+?)\s*$", header, re.M)
    assert match, f"{path}: cannot read the ELF machine field"
    return match.group(1)

def elfs(root):
    for path in sorted(root.rglob("*")):
        if not path.is_file() or path.is_symlink():
            continue
        with path.open("rb") as stream:
            if stream.read(4) == b"\x7fELF":
                yield path

def main():
    args = sys.argv[1:]
    if not args:
        raise SystemExit(__doc__)
    root = Path(args[0])
    arch = args[args.index("--arch") + 1] if "--arch" in args else (
        "aarch64" if os.uname().machine in ("aarch64", "arm64") else "x86_64")
    assert arch in MACHINE, f"unsupported --arch {arch}"
    expected = MACHINE[arch]
    floor = tuple(int(part) for part in os.environ.get("KIRIN_PORTABLE_GLIBC", "2.31").split("."))

    count = 0
    machines = set()
    for path in elfs(root):
        count += 1
        machine = machine_of(path)
        machines.add(machine)
        assert expected in machine, (
            f"{path}: ELF machine is {machine!r}, expected {expected!r} "
            f"(wrong-architecture artifact in a {arch} tree)")
        versions = run("readelf", "--version-info", str(path))
        required = [tuple(int(part) for part in m.split("."))
                    for m in re.findall(r"Name: GLIBC_(\d+\.\d+(?:\.\d+)?)", versions)]
        too_new = [v for v in required if v > floor]
        assert not too_new, f"{path}: glibc {too_new[0]} > {'.'.join(map(str, floor))}"
        if path.name == "libusb-1.0.so.0":
            assert "libudev" not in run("readelf", "--dynamic", str(path)), \
                f"{path}: host libudev dependency"
    assert count > 0, "No ELF files checked"

    if arch == "x86_64":
        for path in elfs(root):
            notes = run("readelf", "--notes", str(path))
            assert not re.search(r"x86 ISA (?:needed|used):[^\n]*x86-64-v[234]", notes), \
                f"{path}: higher x86 ISA note"
        isa = "no higher x86 ISA notes"
    else:
        # Our native helpers (fastboot/mke2fs/make_f2fs, the libusb bridge and the
        # libusb we bundle) must stay on the ARMv8-A baseline; SVE/SVE2 show up as
        # vector operands (z<n>.<size>). The .NET runtime is Microsoft's own arm64
        # build and is out of scope here.
        helpers = [path for path in elfs(root)
                   if path.name.startswith(("fastboot", "mke2fs", "make_f2fs", "libkirin", "libusb"))]
        for path in helpers:
            assert not re.search(r"\bz[0-9]{1,2}\.(?:b|h|s|d)\b", run("objdump", "-d", str(path))), \
                f"{path}: SVE/ARMv9 vector instruction (above the armv8-a baseline)"
        isa = f"{len(helpers)} native helpers on the armv8-a baseline"

    print(f"PASS {count} ELF files ({arch}: {', '.join(sorted(machines))}): "
          f"glibc <= {'.'.join(map(str, floor))}, {isa}; libusb needs no libudev")

if __name__ == "__main__":
    main()
