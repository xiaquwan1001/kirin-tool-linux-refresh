# 架构 / 文档 / 脚本 审计（kirin-tool-linux fork，2026-11-26）

范围：`/home/xuqianhui/src/kirin-tool-linux`（工作树 `cdf59bb`，`v3.1.0-8-gcdf59bb`）。
方法：只读源码 + csproj + `tests/suites.txt` + `git tag/log`；**未执行** `dotnet build` / 测试 / adb / fastboot / publish。
冻结面（`loaders/`、`fastboot/payload`、硬件 blob、串口时序）本轮不动，只评估不修改。

---

## 1. 架构评估

**分层现状**（`git ls-files '*.cs'` = 162 个文件，其中 tests/ 外 125 个；行数：`Services/` 13621、`Cli/` 5567、`MainWindow*` 3937）：

| 层 | 位置 | 判断 |
| :--- | :--- | :--- |
| 业务服务 | `Services/`（含 `Approval/ Capabilities/ Diagnostics/ USBUpdate/ Verdict/ WriteOperations/`） | 清晰；`Verdict/` 把"结论判定"抽成纯函数（`BatteryGate`/`DumpVerdict`/`NveWriteVerdict`/`RedlineDeltaVerdict`），可断言、无设备依赖 |
| 协议/格式 | `Utils/UpdateAppFormat.cs`、`Utils/FlashPolicy.cs`、`Services/LoaderDirectory.cs`、`Services/FastbootClient.cs` | **没有独立 Protocol 层**：fastboot 命令、UPDATE.APP 头、VCOM 帧分别落在 `Services/FastbootClient`、`Utils/UpdateApp*`、`Services/VcomFlasher` + `native/usb-update/bridge.c`。可接受（历史上就是三处），但"协议"没有单一入口 |
| CLI + MCP | `Cli/`（`Cli/Commands/*`、`Cli/Mcp/*`），薄壳工程 `KirinTool.Cli/` | 命令表/参数/退出码集中（`CliRunner.Commands` 25 条，`ExitCodes` 7 档），MCP 由同一命令表生成工具 |
| GUI | `MainWindow*.cs`（1 主文件 + 4 partial）+ `UI/`（8 个 axaml 控件/对话框 + 4 个 `Windows*` 视觉辅助类） | **god class**（见下） |
| 测试 | `tests/<Suite>/Program.cs`（37 个目录 / 34 个入 `suites.txt`） | 无 xunit，自写 `Check()` harness；单一事实源是文件而不是 csproj |

- **God class**：`MainWindow.axaml.cs` 3419 行 / 89 个方法，`MainWindow.axaml` 83 KB；已用 4 个 partial 拆出
  ChipCapabilities / Extractor / Settings / UdevNotice，但 25 个 `*_Click` 处理（主文件 16 个）与四条写路径的 UI 收尾仍在一处。
  写结论已通过 `CompleteGuiOperation(...)` 收口，行为可读性尚可；风险是**合并冲突面**而非正确性。
- **依赖方向的小破口**：`Cli/` 里没有任何 `using Avalonia`（好），但 CLI 代码编译进 GUI 程序集，且
  `Services/UserSettings.cs`、`Services/DialogService.cs`、`Services/Approval/AvaloniaApprovalPrompt.cs`
  引用 Avalonia；`KirinTool.Cli.csproj` 又 `ProjectReference` 整个 `Kirin-Tool.csproj`，所以 CLI 产物里必然带
  Skia/Avalonia 运行库（CI 里靠 rsync 只留 `runtimes/linux-x64` 来瘦身）。建议：主题映射抽到 `UI/`，让
  `UserSettings` 只存字符串键。
- **重复实现**（真实但可控）：
  1. UPDATE.APP 解析两份：`Utils/UpdateApp.cs`(318) 与 `Services/USBUpdate/USBUpdateApp.cs`(453)——D-27 只统一了
     magic/别名表，**读头循环仍各一份**；
  2. VCOM 帧层两份：`Services/VcomFlasher.cs`(C#) 与 `native/usb-update/bridge.c`（status=8 变体）；
  3. 串口端口发现两份（Windows WMI / Linux sysfs）——这是平台差异，合理；`ModemLinePolicy` 已统一 termios 策略。
- **死代码**：全树无 `TODO/FIXME`；按类型名采样未发现"仅声明无引用"的类型（`WindowsButton`/`WindowCaption` 等由
  axaml 引用，`*Result` record 在同文件使用）。唯一的结构噪声是仓库根的 `evidence-smoke-2.4.15/`（8 个 txt，
  已入库）——建议迁到 `docs/audit/` 并在此文件引用。
- **docs 与真实现状**：`Kirin-Tool.csproj` / `KirinTool.Cli.csproj` 的 `<Version>3.1.0</Version>` 与 tag `v3.1.0`
  一致（`tests/VersionMetadata` 守，避免 2.4.13 那种钉死 `FileVersion` 的复发）；`tests/suites.txt` 34 条与
  `tests/` 37 个目录一致（3 个排除项在文件头写清理由）。两点口径差异：`Kirin-Tool.sln` 只含 2 个工程，**tests/
  不在 sln**（本地 `dotnet build` 不编译 harness，`Directory.Build.props` 的 `WarningsAsErrors` 只在 CI 生效）；
  本地 `bin/`、`obj/`、`fastboot-modern/.build/` 已 gitignore（`git status` 干净）。

---

## 2. 文档漂移（`文件:行` → 现表述 → 实际 → 建议）

| # | 位置 | 现表述 | 实际 | 建议 |
| :--- | :--- | :--- | :--- | :--- |
| 1 | `docs/features.md:31` | "17 hardware-free test suites" | `tests/suites.txt` = **34** 条（README 中英均已改 34，此文件漏改） | 改 34，并去掉硬编码数字改指 `tests/suites.txt` |
| 2 | `docs/features.md:21` | "exit codes 0–5" | `Cli/ExitCodes.cs` 有 **7 档 0–6**（exit 6 = degraded，D-07/D-08） | 改 0–6 并指向 `docs/cli-mcp.md §退出码` |
| 3 | `docs/features.md:24-25` | VCOM 日志 = `~/.local/state/kirin-tool/vcom-<UTC>-<cpu>.log` | 自 v2.4.15 起是 `sessions/<ts>-<pid>-<op>/{session.jsonl,vcom-trace.txt,summary.json}`；`vcom-*.log` 只读兼容 | 改成会话目录口径（同 4/5/6） |
| 4 | `README.md:160` | 同上（"every VCOM attempt writes `.../vcom-<UTC>-<cpu>.log`"） | 同上（`README.zh-CN.md:320` 已写对） | 同步英文 README |
| 5 | `docs/cli-mcp.md:148` | `vcom-<UTC yyyyMMddTHHmmssZ>-<cpu>.log`，追加写 | `Services/VcomSessionLogger` 写 `vcom-trace.txt`（旧属性名保留，文件名仅 legacy 路径用） | 改会话目录 + `vcom-trace.txt` |
| 6 | `docs/cli-vcom-unlock-parity.md:176` | 同上文件名 + "追加写" | 同上 | 同上 |
| 7 | `docs/cli-mcp.md:43-48` | 写命令表只列 8 条（flash-ota/xml、vcom-unlock、usb-update-flash、oeminfo、downgrade-*） | 实际 RealWrite 还有 `write-sn`、`frp-remove`、`unlock-bootloader`、`usb-testpoint`、`reboot`、`reboot-usb-update`（`DeviceWriteCommands.cs:101`、`WriteCommands.cs:93,354`） | 补 6 行（含手输确认串），否则读文档的人以为那 6 条只读 |
| 8 | `docs/parity-design.md:194` | "22 capabilities, 15 CLI commands, 15 MCP tools, 34 GUI handlers (16 CLI+MCP, 6 GUI-only)" | `CapabilityRegistry.All` = **27** 行；`CliRunner.Commands` = **25**；MCP 工具 = 25；GUI-only capability = **1** | 改成按注册表实测值；建议写"以 `tests/SurfaceParity` 计数为准" |
| 9 | `docs/parity-design.md:240` | "tests/SurfaceParity 268 条 + 全量 18 个 suite" | suite 数 = 34；`SurfaceParity/Program.cs` 静态 `Check(` 站 36 处（循环内展开，268 无法从源码确认） | suite 数改 34；条数改为"运行 `tests/SurfaceParity` 打印的实际计数" |
| 10 | `README.md:302` | "[v2.4.24 release notes] … This release" | 当前发布是 **v3.1.0**（`docs/release-notes/v3.1.0.md`），且 `HEAD` 比 tag 多 8 个提交 | 指向 v3.1.0 notes |
| 11 | `docs/release-notes/`（缺文件） | 目录止于 `v2.4.24.md` + v3.0.0/v3.1.0 | `git tag` 有 **v2.4.25 / v2.4.26**，内容只在 `docs/refresh-changelog.md:15-16` 一行摘要 | 补两份 notes（或把 changelog 行标为"无独立 notes"） |
| 12 | tag 与代码 | README 承诺"v3.1.x 逐帧 `gapMs/elapsedMs`"（`:163`） | `gapMs/elapsedMs` 来自 `5163923`（2026-11-25），**在 v3.1.0 tag 之后**；`docs/release-notes/v3.1.0.md` 未提 | 发 `v3.1.1`（含该 feature）或把该 feature 写进 3.1.0 notes 并重打 tag（二选一，需维护者裁决） |
| 13 | `docs/portable-appimage.md:14,26` | "Version 2.4.8 retains the portable.1 baseline"、示例 `build-appimage.sh … 2.4.8` | 当前 3.1.0；版本号可省略（脚本默认从 csproj 读） | 去掉写死版本，示例用 `<ver>` |
| 14 | `docs/beta-potential-features.md:61` | "`kirin-tool-cli flash --xml ...`" | 无 `flash` 子命令；真实命令是 `flash-xml`（`CliRunner.Commands`） | 改成 `flash-xml`，并注明这是"已有命令的 beta 用法" |
| 15 | `packaging/PKGBUILD:3,10,31-38` | `pkgver=2.4.13`、`url=github.com/Redminote11tech/...`、`package()` 只建 GUI+2 个 probe 软链 | 当前 3.1.0；Arch 包**没有 `kirin-tool-cli` 软链**（deb 有，`build-deb.sh:79`） | 由 CI 注入 `VERSION`（`build.yml` 现在从 PKGBUILD 反读 pkgver，会把 2.4.13 打进 3.1.0 的 pacman 产物）；补 CLI 软链 |
| 16 | `packaging/PKGBUILD:5` | `pkgdesc='… experimental Kirin 9000 …'` | 主线验证的是 Kirin 990 5G（P40 Pro），9000 救援写入设备侧拒绝 | 改描述，避免与 README 的真机表冲突 |
| 17 | `docs/INDEX.md` 表体内 | `verdict-honesty.md` / `op-logging.md` / `fork-release.md` / `debt-register.md` **各出现 2 次**；`lane-r7-b2/b3/b4.md`、`op-scope-map.md` **未收录** | 链接本身无死链（已全量 `ls` 校验） | 去重 + 把 4 个孤儿文件放进"审计/工作记录"，并标注基线日期 |
| 18 | `docs/debt-register.md:370`（P01） | "WMI `Caption LIKE '%(COM%'` + `Substring` 解析" | `Utils/WindowsSerialPortFinder.cs:137-145` 查 `DeviceID LIKE '%VID_xxxx&PID_xxxx%'`，用 `PortFromName`（`:114`，`LastIndexOf('(')`）取 `(COMx)`；**"静默 null" 结论仍成立**（`:145` 直接 `continue`，无原因上报） | 机制描述更正，结论保留 `open` |
| 19 | `docs/debt-register.md:376`（P04） | "Linux 与 Windows 是同一协议的两套传输实现" | 传输层只有一份 `System.IO.Ports`（`Services/VcomFlasher.cs:133-149`）；差异在端口发现（WMI vs sysfs）与 Linux modem-line 策略 | 改写为"同一传输、两套端口发现 + Linux termios 策略；无跨平台对照测试 ⇒ 维持 open" |
| 20 | `docs/debt-register.md:249`（D-26 证据） | `MainWindow.axaml.cs:2702` 为 oeminfo 写保护判据；D-02 引 `DeviceWriteCommands.cs:261-296` 为解锁命令 | 行锚已漂移（`2702` 现为解锁等待的 `TrySetResult`；`261-296` 现为 `reboot` 收尾）；**符号名仍对**（`SocWriteRequirements`、`UnlockBootloaderCommand`） | 证据列改成"符号 + 简短上下文"，行号仅在标注基线 `2ade54b` 时保留 |
| 21 | `.pi/memory/notes-audit.md:12,19,31-32,38` | "16 套 harness"、"电量闸门 TODO(battery-gate)"、"udev 规则 `adbusers` + deb sed 成 plugdev"、发布 v2.4.13 | 34 套；`Services/Verdict/BatteryGate.cs` 已落地（D-16，v2.4.26）；规则统一 `GROUP="uucp"` 且 deb 不再 sed（D-22，v3.1.0）；发布 v3.1.0 | 该文件是 AGENTS.md 指向的记忆索引，**优先级最高**：先改这四处，否则后续 agent 会按旧口径判断 |
| 22 | `docs/audit/*`（`audit-gui-blackbox.md`、`audit-hardcoded-and-hidden-steps.md`、`2026-11-15/round*`） | 大量 `文件:行` | INDEX/debt-register 已声明"快照，不是状态"；抽样行号已偏移 | 保持只读，但建议在这三份文件顶部再加一行"行号 = 采集时基线；现状看 debt-register" |

**P 组核对结论**（问的就是 P01/P05/P06/P14/P04）：五组**都还是真债，状态标注正确**；只有 P01、P04 的**机制描述**过时（上表 18/19）。
`P05/P06`：`Utils/LinuxSerialPortFinder.cs:105-117` 仍只认 `bInterfaceClass/SubClass/Protocol = ff/13/23` 与
`/dev/ttyUSB*|ttyACM*|ttyGS*` 前缀，与描述一致。`P14`：`fastboot-modern/build.sh:12-14` 现取现下载
android-tools-35.0.2（SHA256 钉死），仓库内 `fastboot/payload` 是 32768 B 的 CRC 修正块而非客户端——描述正确。

---

## 3. 脚本整理（仓库内 15 个 shell/py，`git ls-files` 口径）

| 脚本 | 用途 | 用法 / 退出码契约 | 判断 |
| :--- | :--- | :--- | :--- |
| `packaging/publish.sh` | 生成 publish 树 | **无 usage 头**；目标已存在 → exit 1；其余靠 `set -e` | 契约缺一半（被 4 个入口调用，最该写清） |
| `packaging/build-deb.sh` | deb 打包 | 有 usage；exit 1（前置检查/dpkg 失败/内容校验）+ 显式 `exit 0` | 完整 |
| `packaging/build-appimage.sh` | AppImage | 有 usage + glibc 硬闸（exit 1） | 完整 |
| `packaging/check-loaders.sh` | 发布树 loader 断言 | 有 usage + **0/1/2 三档**（D-20 的标准写法） | 完整，可作模板 |
| `packaging/check-depends.sh` | deb 依赖模拟 | 有 usage；参数非文件 exit 2、不可解 exit 1 | 完整 |
| `packaging/check-portable-elf.py` | ELF glibc/ISA 检查 | **无 usage、无退出码契约**；靠 `assert` → traceback（exit 1） | 缺契约：`argv[1]` 缺失即 IndexError |
| `packaging/AppRun` | AppImage 入口 | 无参数契约 | 合理 |
| `fastboot-modern/build.sh` | 原生 fastboot 构建 | 有 usage（`${1:?…}`）；失败靠 `set -e` | 可 |
| `fastboot-modern/test.sh` | 原生 parity 测试 | 无 usage；缺构建树 exit 1 | 可，但**只在 `build.yml`（手动）跑**，两套 CI 都不跑 |
| `fastboot-modern/prepare.py` | 打补丁 | argparse；`ValueError`（exit 1） | 可 |
| `fastboot-modern/cli_tests.py` | CLI 桩测试 | `sys.argv[1]` 必填，无 usage | 缺契约（同 check-portable-elf） |
| `fastboot-src/tests/cli_dispatch_test.py`、`vendor_features_test.py` | 老引擎 CLI 测试 | 由 `fastboot-src/Makefile` 的 `test-cli` 调 | **孤儿**：`suites.txt` 与两套 CI 均未调用 |
| `tools/serial-probe/serial_probe.py` | 串口 listen/AT | docstring 有用法（3 个位置参数）；无退出码 | 可（人工工具） |
| `tools/serial-probe/at_sweep.py` | AT 扫描 | **无 shebang、无 docstring、硬编码 `/dev/ttyUSB1`** | **重复**：`serial_probe.py … at` 已覆盖；建议删或合并 |
| `tools/serial-probe/sweep2.py` | 权限闸门扫描 | **无 shebang、无 usage**，30 行片段 | **孤儿/半成品**：README 只一句"permission-gate sweeps"，无契约 |

其它契约缺口：
- **CI 覆盖面**：`tests/suites.txt`（34 套 .NET）两套 CI 都跑；原生侧 `fastboot-modern/test.sh`（含 `cli_tests.py`）
  只在 `.github/workflows/build.yml`（`workflow_dispatch`）跑，`fastboot-src` 的 `make test`/`test-cli` 无人跑。
  README「双 CI 同跑」只对 .NET 套件成立——建议在 `suites.txt` 头部注明这条边界。
- `packaging/*.sh` 的 `KIRIN_ALLOW_MISSING_LOADERS=1` 只出现在 CI 合成树 smoke（`5c6cbd0`），未写进
  `check-loaders.sh` 的 usage——建议补一行"该变量只给合成树用，发版路径 fail-closed"。
- 仓库外无与本仓耦合的脚本需要同步（`~/P40pro/scripts/*` 是主仓资产，见 §4）。

---

## 4. 冲突面（本仓 vs 主仓 `/home/xuqianhui/P40pro/docs/`，只列不改）

| # | 主仓位置 | 主仓口径 | 本仓实际 | 影响 |
| :--- | :--- | :--- | :--- | :--- |
| C1 | `REPRODUCE.md:39` | 除 `--loader-dir` 外"也可用 `KIRIN_STAGE_DIR` 代替" | CLI 只认 `--loader-dir` > `KIRIN_LOADERS_DIR` > `<program>/loaders`（`Services/LoaderDirectory.cs`）；`KIRIN_STAGE_DIR` 只存在于主仓脚本 `scripts/route-d/cli-loader-stage.sh:27` | 按主仓写法在裸 CLI 上换 stage 会**回落到包内 loaders**（计划里 `loaderDirectorySource` 能看出，但很容易漏看 ⇒ 拿错镜像上传） |
| C2 | `ROADMAP.md:107` / `RUNBOOK-路线E-短接窗口.md:159,166` | 在 `kirin-tool-cli vcom-unlock` 语境里谈 `--no-replug` 的坑 | 本仓 CLI 无 `--no-replug`；等价物是 `--replug skip`（`VcomUnlockCommand.cs:41` 附近）。`--no-replug` 是主仓 `scripts/route-d/xload-bringup.py:357` 的参数 | 术语混用，查错时容易把两套参数当成一套 |
| C3 | `STATUS.md:144,150` | 最新 tag v3.1.0，`main` 其后"4 个提交，均未改产品代码" | tag `v3.1.0` 的 peeled commit = `1930709`（主仓写的 `6437c59` 是 annotated tag 对象），其后 `main` 已有 **8 个提交**，其中 `5163923` 是产品代码（VCOM 逐帧 `gapMs/elapsedMs`），`2d67543` 改了 README 口径 | 主仓"当前发布 = 该代码"的判断过期；真机排查会按旧二进制预期 |
| C4 | `ROADMAP.md:193` | "结构化日志…**缺的只有逐帧耗时**（`elapsedMs`/`gapMs`）" | `HEAD` 已有 `Services/VcomSessionLogger.cs:126,148`；但**已发布 deb（v3.1.0 tag）确实没有** | 两边都对但指的不是同一个二进制；需在两边都注明"tag vs HEAD" |
| C5 | `REPRODUCE.md:22,30,34` | deb `3.1.0`、`fastboot 35.0.2-…-huawei-parity`、`loaders 18 chip/56`、`--help` 20+ 子命令 | 全部核对一致（tag 树 `<Version>3.1.0`；`loaders/` 18/56；CLI 25 条命令） | 无冲突（记录为已核对） |
| C6 | `REPRODUCE.md:83,96`、`RUNBOOK-路线E:273` | `--dry-run` → exit 4；红线跳过 `MODEMNVM_UPDATE/CUST`；`KPATCH` 因 loader 不暴露跳过 | 与 `Cli/ExitCodes.Gated=4`、`Utils/FlashPolicy.RedlineContains`（含 `modemnvm`）一致 | 无冲突 |
| C7 | `INDEX.md:4,115` | "工具链口径只有一处 = REPRODUCE §0.1"；D 范围 open=0 | 与本仓 `docs/debt-register.md` 统计一致（D open=0，剩 P 组 + 3 条取舍） | 无冲突，但该行同时声称"只剩 P14/P01/P05·P06/P04"，与本仓 §2 的机制描述过时叠加后需一起刷新 |

分区规则（红线段、跳过段、46/46 分区数、17 分区 BD 最小集）两边**没有发现互相否定的表述**；差异只在
主仓讲"脚本侧 17 分区"，本仓讲"工具侧 46/46"，属不同动作范围。工具链版本号亦一致（3.1.0）。

---

## 5. 不建议动的部分（本轮确认的边界）

`loaders/**`（18 chip / 56 `.ktl`）、`fastboot/payload`（32768 B）、`Services/VcomFlasher` 的帧时序、
`Services/USBUpdate/{UsbDownloadService,XloaderPatcher,USBUpdateApp}.cs` 的传输路径、`tests/StableParity/boundary.json`
的冻结哈希——以上只读。本文件相对它们的全部建议都是**文档/元数据**级别，不触碰 wire 行为。

---

## 建议优先执行的 5 件事

1. **刷 `.pi/memory/notes-audit.md`**（16→34 套、电量闸门已落地、udev=`uucp` 无 sed、发布 v3.1.0）。它是
   `AGENTS.md` 指向的记忆索引，错了会持续误导后续 agent；改动量最小、收益最大。
2. **统一"日志在哪"口径**：改 `README.md:160`、`docs/cli-mcp.md:148`、`docs/cli-vcom-unlock-parity.md:176`、
   `docs/features.md:24-25` 为 `sessions/<id>/{session.jsonl,vcom-trace.txt,summary.json}`。这是唯一一处
   四处文档同错、且直接影响真机排障路径的漂移。
3. **补 `docs/cli-mcp.md:43-48` 的 6 条写命令**（`write-sn`/`frp-remove`/`unlock-bootloader`/`usb-testpoint`/
   `reboot`/`reboot-usb-update`）与 `docs/features.md:21,31` 的 exit 码/suite 数。当前文档会让读者低估
   RealWrite 面（安全审计口径的直接来源）。
4. **修 `packaging/PKGBUILD`**：版本/URL/描述跟 tag 走、补 `kirin-tool-cli` 软链、`build.yml` 改为把 `VERSION`
   注入 PKGBUILD（而不是从 `pkgver=2.4.13` 反读）。否则下次手动触发 pacman 任务会产出"3.1.0 仓库里的 2.4.13 包"。
5. **裁一个版本动作**：`gapMs/elapsedMs` 已在 `main` 但不在 `v3.1.0`，README 写"v3.1.x"、主仓 `ROADMAP.md:193`
   写"缺"——需要维护者决定"发 v3.1.1"还是"并入 3.1.0 notes 重打 tag"；顺手补 `v2.4.25/v2.4.26` notes 缺口与
   `docs/INDEX.md` 的重复/孤儿条目（`lane-r7-b2/b3/b4`、`op-scope-map`）。
