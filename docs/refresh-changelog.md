# Refresh 变更记录 / Refresh line changelog

本文件记录 **refresh 线**（本仓库）相对接手基线的改动与原因。基线与上游关系见
[FORK-NOTICE.md](FORK-NOTICE.md)；面向使用的介绍见 [README](../README.md)。

Baseline: the inherited Avalonia port of upstream Kirin-Tool v2.4.2 (repo
`Redminote11tech/kirin-tool-linux`, released there as v2.4.8). The *original* WPF project
(`kethily-daniel/Kirin-Tool`) relicensed to a view-only license on **2026-09-11**, and nothing from it
after `818aa1a` is used here ([FORK-NOTICE.md](FORK-NOTICE.md)) — that stop is in force and unrelated to
the paragraph below.

**Sync from the BSL-1.1 Linux port, 2026-12-11 (`1a59bdd`).** The port this line forks from is itself
BSL-1.1 (the `LICENSE` in this repo), whose grant covers copying/modifying/redistributing, so its
commits are merged rather than re-implemented: `git merge upstream/main` at `1a59bdd` (`2a35aab`, plus
`9ce801a` for an audit document that had only lived in the worktree). Where the two lines disagreed the
better version won and the note says which (e.g. the port's `ResolveWritableDloadDirectory()` was
*not* taken: this line already had the private `PrivateWorkDirectory` scratch dir, D-14). Everything
below that is not labelled as a port sync is written here, not pulled.

| Version | Theme | One-line result |
| :--- | :--- | :--- |
| v3.3.0 | **ARM64 support + GUI deep-dialog fixes** — see [release-notes/v3.3.0.md](release-notes/v3.3.0.md) | the build/packaging pipeline is architecture-aware (`packaging/arch.sh`: .NET RID, dpkg arch, baseline ISA, AppImage tool, glibc floor); the release workflow builds x86_64 on `ubuntu-24.04` and aarch64 on `ubuntu-24.04-arm` inside `ubuntu:20.04`, publishing the arm64 `.deb` + `.tar.gz` + single-file CLI with `check-portable-elf.py --arch aarch64` (single-arch tree, ARMv8-A baseline, glibc 2.31). GUI: windows clamp to the screen working area and pin their exit row below a scrollable body (`WindowFit`), so small screens no longer lose the Close/Cancel row; the OTA Edit partition dialog lists every UPDATE.APP entry (including `modemnvm_update` / `modemnvm_cust`), adds a search box (hidden selections preserved), REDLINE marks and a one-click `Deselect redline partitions` button. No fastboot/VCOM command, timing, retry or write gate changed; no device contacted |
| v3.2.1 | **device detection** — see [release-notes/v3.2.1.md](release-notes/v3.2.1.md) | `ConnectionProbe.ParseDevices` no longer compares the second `fastboot devices` column to the literal `fastboot`: the bundled android-tools client prints the USB interface description there (`serial<TAB> CDC Abstract Control Model (ACM)`), so a connected phone read as `not-connected` and every CLI device command plus the GUI's "Device Not Found" checks went blind. The strictness moved to the serial column (one bare token, which the `no permissions …` sentence cannot satisfy), and the long-listing shapes are covered too; `tests/CommandOutcomes` 73 → 86 checks with two negative controls. No command, timing, retry or write gate changed; no device contacted |
| v3.2.0 | **upstream catch-up + verdict correctness** — see [release-notes/v3.2.0.md](release-notes/v3.2.0.md) | merges the port's `1a59bdd`, recovers the two regressions this line introduced (UPDATE.APP header 4 KiB ceiling, `"none"` denied everything), deletes the mis-submitted Windows CI template, takes back upstream's UltraFlash fallback exemption and `SelectCpuNotice`, and aligns the unselected-CPU matrix with upstream: the nine loader-independent actions are allowed, every loader-dependent write stays denied. No fastboot/VCOM command, timing or retry changed; no device contacted |
| reverse sync `14f7633` (no version bump) | **take back the two non-policy fixes upstream did while merging PR #5/#7** (2026-12-13) | `CommandOutput.HasFailure` again exempts the bundled Huawei fastboot's `... using standard flashing` fallback notice, so an UltraFlash refusal that falls back and succeeds is no longer rendered as `Failed` (upstream PR #7); an unselected CPU dropdown now asks for a CPU model (`ChipCapabilities.SelectCpuNotice`) instead of claiming "Unsupported for kirin 9000" (upstream PR #5 review). The `"none"` capability matrix itself was **not** widened: it still allows only `flash-xml`/`reboot` — that stays a product decision. `tests/CommandOutcomes` +3 checks (73) with a negative control (a real `FAILED` line under the same notice still fails), `tests/Kirin9000` +1 check (149); `boundary.json` untouched (none of the three files is frozen) |
| sync `1a59bdd` (no version bump) | **catch up with the BSL Linux port's v2.4.9** (2026-12-11) | merged the port's 16 audited C# fixes and its VCOM/udev additions: `RefreshAllPartitionSelections` no longer throws out of the whole refresh on a corrupt package, each operation's dialog settle loop runs in `finally` (an exception cannot leave a dialog unsettled), `RequestClose`/`Close` tolerate a disposed CTS, `FlashPartitionItem` reuses one `DispatcherTimer`, the extracted `XLOADER` is looked up case-insensitively, and both udev rules carry `ID_MM_DEVICE_IGNORE="1"` so ModemManager stops claiming the 12d1 tty/USB nodes (still one text for GUI/CLI/package, D-22). This line's supersets kept: CLI/MCP entry, `ModemLinePolicy`, private dload directory, `SuperMerger`/`OemInfoEditor` hardening, `boundary.json` history. `tests/suites.txt` 34/34 PASS, `dotnet build` 0 error; frozen hashes of the three files that changed were re-frozen with the sync noted in their `reference` string |
| main 回收 PR #5 两处修复 (no version bump) | **upstream review #5 fixes land on `main`** (2026-12-11) | UPDATE.APP 的声明头长度不再有 4 KiB 上限（华为格式每 4 KiB 带一张 CRC16 表，真实 VOG-L29 10.0.0.190 的 KERNEL 12,386 / ERECOVERY_RAMDISK 16,482 / PREAS 343,244 / SUPER 1,953,612 字节），改为「不超过包内剩余字节 + 16 MiB 绝对上限」；CPU 下拉框未选（`"none"`）恢复为显式未选态，只放行不查 loader 条目的 `flash-xml` 与 `reboot`，其余写路径照旧拒绝、未知芯片仍全拒、`NoticeFor("none")` 为 null。`tests/UsbTransport` 用四个真实尺寸头 + 四个越界反例钉住上限，`tests/Kirin9000` 钉住 `"none"` 的两面；`boundary.json` 只追加，协议/时序未变 |
| v3.1.0 | **implicit GUI steps become explicit conclusions + deduplicated UPDATE.APP/OEMINFO knowledge** — see [release-notes/v3.1.0.md](release-notes/v3.1.0.md) and the `v3.1.0 变更` section of [debt-register.md](debt-register.md) | D-21 MCP `initialize` negotiates `protocolVersion` (echo when supported, explicit fallback + stderr + `protocolNegotiation` in the result, one version literal in `Cli/Mcp/McpProtocol.cs`); D-27 the UPDATE.APP entry marker, the entry-name alias table and the OEMINFO `OEM_INFO`/0x400 probe are stated once (`Utils/UpdateAppFormat.cs`, `OemInfoEditor.DetectVersion`) with the old semantics frozen in `tests/KnowledgeDedup`; D-23 the write-before backup became a visible option with an unchanged safe default, every GUI write conclusion is recorded in the existing `sessions/` log, and a timed-out redline re-confirmation now says "cancelled by timeout" instead of looking like a refusal. Wire commands, timings and retries unchanged |
| v3.0.0 | **the security-audit line closes** (round3/round4/round5 + r6/r7 debt) — see [release-notes/v3.0.0.md](release-notes/v3.0.0.md) | every write and read carries a judged verdict (identity gate on write **and** read, `-s <SN>` pinned, battery floor, `WriteReport` without a default `true`); the approval channel is kernel-authenticated on both ends and a redline phrase is never cached; untrusted package input is whitelisted/contained/bounded (UPDATE.APP names, sparse geometry + `TotalBlocks`, oeminfo fields, gzip expansion, flashing XML); GUI Convert OEM can no longer write around the gate, and its `oeminfoerase-disablewp` answer is now graded (S19: no OKAY ⇒ nothing written, `Write Failed`); `doctor` tells Huawei lineage from Google platform-tools and exits 6 when it is not known. Wire commands, frame layouts, timings and retries unchanged; remaining open debt (D-18…D-27) is listed in `docs/debt-register.md` |
| v2.4.26 | r7 debt batch: provenance, rescue platform, battery gate, pwn table, USB-Update CLI face, dload sentinel, sparse `TotalBlocks` | D-07 fastboot lineage is observable and `doctor.ok` is false unless it is Huawei's; D-08 `connected` vs “asked something” split with exit 6; D-15 rescue targets from `getvar chipset`; D-16 <50% battery refuses every write (GUI/CLI/MCP, `flash-ota`/`flash-xml`); D-06 pwn jump table for 8 SoCs; D-12 `usb-update-flash` CLI/MCP face; D-14 private dload + `DloadSentinel`; round5-M2 `TotalBlocks` checked against the chunks; `oem dump-emmc` argv list |
| v2.4.25 | r6 debt batch: honest verdicts (skipped ≠ success, dump size, line-anchored tokens, oeminfo 0-hit, unknown SoC) | D-05 `FlashTally` (skipped reported separately); D-09 `DumpVerdict` (declared partition size, truncation fails); D-10 `CommandOutput` (line-anchored tokens, failure wins — the success anchor was **corrected in `808e737` / v3.1.x**: a real `fastboot` prints `OKAY` on stderr and at the *end* of `Erasing/Writing ...` lines, so success is line-final and valid on either stream); D-11 a conversion that rewrote nothing fails; D-17 unknown SoC is denied instead of allowed |
| v2.4.24 | approval socket hotfix (CI) | `GuiApprovalServer.Start()` only chmods a directory it created; an existing parent (e.g. `/tmp` when `TMPDIR` is unset) is left untouched, so the bind no longer fails with EPERM on CI; socket stays 0600 and `SO_PEERCRED` uid verification is unchanged |
| v2.4.23 | third audit round: untrusted input, approval channel, oeminfo direct writes (audit 2026-11-15 round3) | UPDATE.APP partition names go through one shared whitelist + resolved-path containment (`utils/PartitionNames.cs`) and are written `CreateNew`/0600; approval IPC moves to a private 0700 per-uid directory with `SO_PEERCRED` uid verification on both ends and fail-closed behaviour, peer-supplied `TypedConfirm` is no longer trusted; GUI Convert OEM takes an `oeminfo-flash` approval ticket and goes through `DeviceWriteOps` (identity gate) with unchanged command order/progress/OKAY classification; secrets and staging use random 0700 `PrivateWorkDirectory`; SuperMerger validates geometry with `checked` arithmetic; OemInfoEditor bounds model/vendor; gzip decompression is capped; flashing XML forbids DTD and confines image paths |
| v2.4.22 | read-path identity + close-cancel + Windows ports + fallback in the result (audit 2026-11-15) | `oem dump-emmc`/`dump-storage`/`fetch` refuse an invalid `getvar product` (verdict `device-identity-read`; unreadable still allowed) and `PreOpBackup` refuses before creating a directory; `MainWindow.Closing` cancels the operation and `ProcessRunner` kills the child tree (3 s grace, dialog says cancelled); Windows COM ports grouped per physical USB device with the K7 ambiguity exception; `degraded:["system-fastboot-fallback"]` + `fastboot.fallback` in every CLI/MCP JSON result; frozen hashes refreshed for `MainWindow.axaml.cs` and `Services/VcomFlasher.cs`, device commands/timings/retries unchanged |
| v2.4.21 | pre-op backup hermeticity (audit 2026-11-15) | `MainWindow.RunPreOpBackupAsync` builds `FastbootFlasherService` from the current `_xmlFastbootClient` instead of the constructor-captured instance, so replaced clients (tests/diagnostics) are honoured; StableParity `MainWindow.axaml.cs` hash refreshed, device handlers and wire behaviour unchanged |
| v2.4.20 | multi-device write safety (audit 2026-11-15) | pre-write identity gate (`getvar product` that answers `OKAY` refuses the write, verdict `device-identity`), VCOM ports grouped per physical USB device (two devices → refuse, one device with ttyUSB0..3 unchanged), explicit `-s <SN>` on the spawned command line; no chip whitelist, no wire/timing change |
| v2.4.9 | first self-published release | deb + AppImage + tar.gz + single-file CLI, all from one commit, with install-level smoke checks |
| v2.4.10 | GUI quality of life | remembers last CPU model / files / folders, light + dark theme |
| v2.4.11 | .NET 10 migration, packaging fix, unlock/redline behaviour | packages install on modern Ubuntu again |
| v2.4.12 | redline policy pushed down to services, GUI false-success removal | device refusal can no longer render as success |
| v2.4.13 | audit + fix batch | MCP contract matches reality; pre-op backup; honest gates |
| v2.4.14 | three-surface parity, approval gate, honest verdicts | GUI, CLI and MCP share one registry, one service call and one approval gate; nothing writable is GUI-only |
| v2.4.16 | version metadata fix | `doctor`/`info` report the real version again (2.4.13–2.4.15 all claimed 2.4.13); `tests/VersionMetadata` guards it |
| v2.4.19 | warning cleanup (batch B+) | the four windows with hand-rolled `INotifyPropertyChanged` no longer shadow `AvaloniaObject.PropertyChanged` (explicit interface impl + private field); a headless assertion now proves the rendered control still updates; no behaviour or device change |
| v2.4.18 | warning cleanup (batch B) | nullable-reference leftovers cleared: 76 unique sites → 0 (app project), one real NRE fixed on the way, nullable codes now gated; no wire/behaviour change |
| v2.4.17 | warning/CI cleanup (batch A) | CI quiet: 130 unique compiler warnings → 82, platform deprecation notices gone, `WarningsAsErrors` guards the cleared codes; no device command touched |
| v2.4.15 | log merge, per-entry ACK policy, device-taken verdicts | one operation = one session directory = one `session.jsonl` (VCOM frames, approval decisions and fastboot commands on one timeline, `logs` reads new sessions and old files); CLI/MCP fail on silence; every write reports what the device actually said |

---

## v2.4.9 — own release pipeline

- **Why:** the inherited repo's releases did not match Linux runtime reality, and waiting on upstream is
  not an option after the licence change. A tool that people cannot install is a tool nobody runs.
- `.deb`, `.AppImage`, `.tar.gz` and a single-file CLI built from one commit, smoke-tested before upload
  (`--help` contains `flash-ota`, `version` runs, the bundled fastboot reports the Huawei-parity build,
  loaders and the USB Update shared object are present).
- Container build pinned to `ubuntu:20.04` so the AppImage stays within **glibc 2.31**. Two CI details
  worth remembering: container jobs default to `sh` (no `pipefail` — set `shell: bash`), and android-tools
  on 20.04 needs `CC/CXX=gcc-10` because the default `g++-9` lacks C++20 `<span>`.

## v2.4.10 — GUI QoL

- Remember the last selected CPU model, firmware files and folders; light/dark theme with dark-safe
  palettes. Purely ergonomic, but the theme change touched the frozen `MainWindow.axaml.cs` surface, so
  the `StableParity` hash was refreshed with a note that protocol/timing did not change.

## v2.4.11 — .NET 10 and packaging reality

- `net10.0` migration for both projects and the CI smoke paths.
- deb `Depends` fix: ICU sonames grow with every distribution and `libssl3` became `libssl3t64` on 24.04+;
  dpkg alternatives have no wildcard support, so the list is newest-first and validated by
  `apt-get -s` on three Ubuntu generations (see [fork-release.md](fork-release.md)).
- Unlock / redline behaviour corrections: a loader that answers "already fastboot unlocked" is reported
  as *no write* instead of a success.

## v2.4.12 — redline policy in one place, no false success

- Redline partition policy moved down into the service layer, so GUI, CLI and MCP share one decision
  instead of three copies.
- GUI fastboot writes require exit 0 **and** a device `OKAY`; USB Update redline gate covered by an
  offline end-to-end harness driven by a synthetic `UPDATE.APP`.
- Test harnesses stopped writing into the real user config / machine-specific paths (that is what made
  them CI-safe).

## v2.4.13 — audit batch (current)

Full notes: [release-notes/v2.4.13.md](release-notes/v2.4.13.md). Summary of intent:

- **Contracts cannot drift.** `CliWriteKind` (`ReadOnly` / `PlanOnly` / `RealWrite`) generates the MCP
  `initialize.instructions`, every tool's `confirm` description and the CLI wording. The earlier
  "gate-only in this build" text described a command that really wrote — that class of bug is now
  structurally impossible.
- **Machine-readable gate** on every write command and MCP call: `plan-only` / `refused` (with
  `reason`) / `confirmed` / `applied`; `refused` is `isError=true` over MCP; the refusal path emits
  exactly one JSON document (it used to emit two and break clients).
- **No AI self-override:** `allow-redline` over MCP returns `-32602`. GUI dialogs list the exact
  redline partitions; SN (NVE) rewrite and FRP erase show old vs new values first.
- **Pre-op backup** (`Services/PreOpBackup.cs`): redline partitions of the plan + `ptable` into a
  timestamped directory with a SHA256 `manifest.json`; `--backup-dir` / `--no-backup` /
  `--require-backup`; read-only `backup` command; per-partition 10 s timeout, stops after two
  consecutive failures, never overwrites an existing directory, and one dump per partition per process.
- **Battery banner** (warning only) from a best-effort `battery-soc` / `battery-capacity` read.
- **`flash-xml` name honesty:** identifiers the loader does not expose are skipped with a warning;
  `--strict-names` refuses (exit 3).
- **Robustness:** truncated sparse headers rejected instead of dereferencing a short buffer;
  `ProcessRunner` kills the whole process tree on timeout; per-instance temp files in `OemInfoService`;
  no `SerialPort` leak on VCOM retry; CLI staging directory cleaned even on exception/cancel.
- **Tests / CI:** four new harnesses (`WriteGates`, `McpProtocol`, `OtaPlan`, `PreOpBackup`),
  `tests/suites.txt` as the single source of truth for both pipelines, `FlashPolicy` fails hard when the
  CLI binary is missing, USTC GitLab pipeline added next to GitHub Actions.
- **Docs:** screenshots captured from the real v2.4.13 controls (headless), README restructured,
  Chinese README added.

## v2.4.15 — log merge, per-entry ACK policy, device-taken verdicts

- **Why:** v2.4.14 made the three surfaces agree, but left three holes the debt register named: two
  logs that had to be stitched by hand, an ACK default that let a silent device exit 0, and write
  paths that could still speak success without device evidence (USB Update, `applied: true`,
  CLI `write-sn`, GUI OEMINFO/downgrade writes bypassing the approval gate).
- **Log merge:** one operation owns one session directory (`session.jsonl`, optional
  `vcom-trace.txt`, `summary.json`), with `sessionId`/`seq`/`parentId`/`capabilityId`/`approvalId`
  correlating frames, approvals and commands. `logs list|show|path` reads it back; every remaining
  write path logs `ok:`/`failed:`/`degraded:`/`skipped:` steps.
- **ACK policy:** CLI and MCP default to `strict` (silent device → exit 3, `verified=false`,
  `failureKind=device-rejected`); the GUI keeps `lenient` with an amber unverified verdict.
- **Verdicts:** `WriteReport` replaces the unconditional `applied: true`; `write-sn` reads the value
  back; `oeminfo-flash` and `downgrade-erase` split the redline writes out of their plan-only
  siblings and pass the shared approval gate; USB Update returns verified/partial/failed with
  explicit events instead of silent `continue`s.
- **Numbers at release time:** 24 hardware-free suites, 413 surface-parity checks, 25 capabilities
  (24 CLI, 24 MCP, 35 GUI handlers, 0 GUI-only), mutation-checked in three directions.
- **Debt:** D-01/02/03/04/13 fixed; see [debt-register.md](debt-register.md) for what stays open.

## v2.4.14 — three-surface parity, approval gate, honest verdicts

Full notes: [release-notes/v2.4.14.md](release-notes/v2.4.14.md). One paragraph of intent:
GUI, CLI and MCP now share one capability registry (22 capabilities, 21 CLI commands, 21 MCP tools)
and one approval gate; the six former GUI-only writes gained CLI/MCP faces; `vcom-unlock` really
uploads loaders instead of printing a plan; every operation writes a JSONL log; and the verdicts that
used to say "success" off a bare exit code (loader upload, SN write, `--require-backup`, unknown CLI
options) now say what was actually verified.

**债务登记见 [debt-register.md](debt-register.md)。** That file is the status side of the two audit
reports: which finding this release closed (with `file:line` / gate evidence) and which is still open,
sorted by "can it make a user or an AI believe a write succeeded".

---

## Known gaps (as of v2.4.14)

Status of every audit item, including the ones below: [debt-register.md](debt-register.md).

- GUI-side gzip SUPER handling is missing (the CLI detects the `0x1f8b` magic in
  `Cli/Commands/OtaFlashRunner.cs`); BD packages can therefore end in a 45/46 half-flash from the GUI.
- The battery level cannot be read reliably on temporary loaders, so the 50 % rule stays a human
  convention rather than a gate.
- `VcomOpenProbe`, `UsbUpdateProbe` and `VisualParity` are excluded from CI (real USB hardware /
  font-dependent pixel diff).
- Only the ELS-AN00 has a full-OTA run; Kirin 990 4G remains unsupported by policy (do not substitute
  5G loaders).

## Repository-level lessons worth keeping

- **`.gitignore` can silently eat new directories.** The Visual Studio `Backup*/` rule swallowed
  `tests/BackupPlan/` and the `[Rr]eleases/` rule swallowed `docs/releases/`; both only surfaced as
  "path does not exist" in CI. Renamed to `tests/PreOpBackup/` and `docs/release-notes/`, and any new
  path containing *Backup*/*Release* should be checked with `git check-ignore -v <path>` first.
- **A test that one pipeline runs is a test that will rot.** Hence `tests/suites.txt`.
