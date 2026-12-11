// Licensed to Kethily Daniel & NDXCode under one or more agreements.
// Kethily Daniel & NDXCode licenses this file to you under the Business Source License 1.1.
// See the LICENSE file in the project root for more information.

/*
 * Copyright (c) 2026 Kethily Daniel & NDXCode. All rights reserved.
 * 
 * Use of this software is governed by the Business Source License included 
 * in the LICENSE file and at www.mariadb.com/bsl11.
 * 
 * Change Date: Four years from the date each version of the Licensed Work 
 * is first publicly distributed.
 * 
 * On the Change Date, in accordance with the Business Source License, 
 * use of this software will be governed by the GNU General Public License v3.0 
 * or later (GPL-3.0-or-later).
 * 
 * Contact Information: https://kirintool.cfd
 */

using Kirin_Tool.Models;
using Kirin_Tool.Services.Diagnostics;
using Kirin_Tool.Services.Verdict;
using Kirin_Tool.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace Kirin_Tool.Services
{
    public class FastbootFlasherService
    {
        private readonly FastbootClient _fastbootClient;

        public FastbootFlasherService(FastbootClient fastbootClient)
        {
            _fastbootClient = fastbootClient;
        }

        public async Task<List<FastbootPartition>> GetPartitionTableAsync()
        {
            var result = await _fastbootClient.QueryVariableAsync("ptable");
            return FastbootReadResponses.Partitions(result)
                .Select(name => new FastbootPartition(name)).ToList();
        }

        /// <summary>
        /// Dump one partition. When <paramref name="scope"/> is supplied (the pre-op backup does
        /// that) the steps land in the caller's op; otherwise this call opens its own
        /// <c>backup.dump</c> op so a standalone dump is still in the audit trail.
        /// Return values are unchanged: the op only records how the verdict was reached.
        /// </summary>
        public async Task<(bool IsSuccess, string Message)> DumpPartitionAsync(string partitionName, string savePath, OperationScope? scope = null)
        {
            using var own = scope == null
                ? OpLog.Begin(OpNames.BackupDump, new[] { partitionName, savePath }, "standalone partition dump")
                : null;
            OperationScope op = (scope ?? own)!;
            op.Step("dump target: " + partitionName + " -> " + savePath);
            try
            {
                // A stale file from an earlier run would otherwise make the
                // file-exists success check pass without a real dump.
                try { if (File.Exists(savePath)) File.Delete(savePath); }
                catch (Exception ex)
                {
                    op.Step(OpLog.DegradedPrefix + "stale dump file could not be deleted: " + savePath + " (" + ex.Message + ")");
                }

                // D-09 / audit F09+S22: the declared partition size is the only host-side bound
                // a dump can be checked against. When the loader cannot answer, the size half is
                // recorded as unchecked instead of being silently skipped.
                long? declaredBytes = await DeclaredPartitionSizeAsync(partitionName, op);

                var result = await _fastbootClient.OemCommandAsync($"dump-emmc {partitionName} \"{savePath}\"", timeoutMinutes: 300);
                var emmcVerdict = JudgeDump(savePath, declaredBytes, result);
                op.Step("verb dump-emmc: " + DescribeDump(emmcVerdict));

                if (emmcVerdict.Ok)
                {
                    op.Result(true, null, null, result, null, emmcVerdict.Verdict, emmcVerdict.Reason);
                    return (true, result ?? "Dump completed");
                }

                var storageResult = await _fastbootClient.OemCommandAsync($"dump-storage {partitionName} \"{savePath}\"", timeoutMinutes: 300);
                var storageVerdict = JudgeDump(savePath, declaredBytes, storageResult);
                op.Step("verb dump-storage fallback: " + DescribeDump(storageVerdict));
                if (!storageVerdict.Ok)
                {
                    string verdict = storageVerdict.Verdict;
                    if (!string.IsNullOrEmpty(storageResult) &&
                        (storageResult.ToLower().Contains("invalid command") || storageResult.ToLower().Contains("not support")))
                        verdict = "loader-capability:invalid-command";
                    op.Result(false, null, null, null, storageResult, verdict,
                        "neither dump-emmc nor dump-storage produced a usable file; " + storageVerdict.Reason);
                    return (false, string.IsNullOrEmpty(storageResult) || storageResult.ToLower().Contains("fail") || storageResult.ToLower().Contains("error")
                        ? $"Dump failed. The Huawei fastboot client normally writes '{savePath}' on the host; the system fastboot cannot save uploaded partition data."
                        : storageResult);
                }
                op.Result(true, null, null, storageResult, null, storageVerdict.Verdict, storageVerdict.Reason);
                return (true, storageResult ?? "Dump completed");
            }
            catch (TimeoutException ex)
            {
                op.Result(false, null, null, null, ex.Message, "timeout", "dump did not finish inside the client timeout");
                return (false, "Dump operation timed out - partition may be too large");
            }
            catch (OperationCanceledException)
            {
                // R2: a window close cancels the operation, and the child process tree is killed by
                // ProcessRunner. That is a cancellation, not a dump failure: it must propagate so the
                // caller's "cancelled" path runs instead of reporting a device error.
                op.Result(false, null, null, null, "operation cancelled", "cancelled",
                    "dump cancelled by the host; the fastboot child tree was killed");
                TryDeleteCancelledDump(savePath);
                throw;
            }
            catch (Exception ex)
            {
                op.Result(false, null, null, null, ex.Message, OpLog.ExceptionVerdict(ex));
                return (false, $"Dump failed: {ex.Message}");
            }
        }

        /// <summary>R2: a cancelled dump leaves no half-written image behind in the backup directory.</summary>
        private static void TryDeleteCancelledDump(string savePath)
        {
            try { if (File.Exists(savePath)) File.Delete(savePath); }
            catch (Exception) { /* best effort, the cancellation verdict is what matters */ }
        }

        // Stock fastboot passes "oem dump-*" through without saving the uploaded data,
        // so a "successful" response can still leave no file behind.
        private static bool DumpFileWasWritten(string savePath)
        {
            try
            {
                var info = new FileInfo(savePath);
                return info.Exists && info.Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static long DumpFileBytes(string savePath)
        {
            try
            {
                var info = new FileInfo(savePath);
                return info.Exists ? info.Length : 0;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// D-09: one dump verdict for both verbs. Kept static so the harness can call the same
        /// rule the service uses (tests/VcomPromptUi).
        /// </summary>
        private static DumpVerdictResult JudgeDump(string savePath, long? declaredBytes, string? output) =>
            DumpVerdict.Evaluate(DumpFileBytes(savePath), declaredBytes, output, null);

        private static string DescribeDump(DumpVerdictResult verdict) =>
            verdict.Ok
                ? "file written " + verdict.FileBytes + " byte(s), verdict=" + verdict.Verdict
                : "no usable file, verdict=" + verdict.Verdict + " (" + verdict.Reason + ")";

        /// <summary>
        /// D-09: ask the loader how large the partition is. Any failure (verb unsupported, empty
        /// reply, timeout) yields null - "unknown" is an honest answer, the size half is then
        /// reported as unchecked by <see cref="DumpVerdict"/>.
        /// </summary>
        private async Task<long?> DeclaredPartitionSizeAsync(string partitionName, OperationScope op)
        {
            try
            {
                var reply = await _fastbootClient.QueryVariableAsync("partition-size:" + partitionName);
                long? size = DumpVerdict.ParseDeclaredSize(reply?.Output);
                op.Step(size.HasValue
                    ? "declared partition size: " + size.Value + " byte(s)"
                    : OpLog.DegradedPrefix + "declared partition size unknown; the dump size cannot be bounded");
                return size;
            }
            catch (Exception ex)
            {
                op.Step(OpLog.DegradedPrefix + "declare-size query failed: " + ex.Message);
                return null;
            }
        }


        /// <summary>
        /// Write one image. With an enclosing plan scope the per-image line becomes a
        /// <c>step</c> of that plan (CLI flash-xml); without one this call is its own
        /// <c>flash.image</c> op (the GUI loops call the flasher image by image).
        /// The verdict rule is the flasher's existing one: <see cref="ProcessResult.IsSuccess"/>.
        /// </summary>
        public async Task<(bool IsSuccess, string Message)> FlashPartitionAsync(string partitionName, string imagePath, OperationScope? scope = null)
        {
            using var own = scope == null
                ? OpLog.Begin(OpNames.FlashImage, OpLog.FlashTool, new[] { partitionName, imagePath }, "single image write")
                : null;
            OperationScope op = (scope ?? own)!;
            op.Step("flash " + partitionName + " <- " + OpLog.FileStep(imagePath)
                + (FlashPolicy.IsRedline(partitionName) ? " [redline partition]" : ""));
            try
            {
                var result = await _fastbootClient.FlashPartition(partitionName, imagePath);
                op.Step(OpLog.ResultStep(partitionName, result, result.IsSuccess));
                if (own != null)
                    op.Result(result.IsSuccess, result.ExitCode, null, result.Output, null,
                        OpLog.ExitVerdict(result), "verdict rule: fastboot exit code (GUI per-image path)");

                return (result.IsSuccess, result.Output);
            }
            catch (OperationCanceledException)
            {
                // R2: same rule as the dump path - a close cancels, it does not "fail" the device write.
                op.Result(false, null, null, null, "operation cancelled", "cancelled",
                    "flash cancelled by the host; the fastboot child tree was killed");
                throw;
            }
            catch (Exception ex)
            {
                // Surface the real failure to the caller; swallowing it made every
                // exception look like a generic "Failed" with no diagnostic value.
                op.Step(OpLog.FailedPrefix + partitionName + ": " + OpLog.ExceptionVerdict(ex) + ": " + ex.Message);
                if (own != null)
                    op.Result(false, null, null, null, ex.Message, OpLog.ExceptionVerdict(ex));
                return (false, $"Flash failed: {ex.Message}");
            }
        }

        public void GenerateFlashingXml(List<FastbootPartition> partitions, string outputPath)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var doc = new XDocument(
                new XDeclaration("1.0", "gb2312", "yes"),
                new XElement("configurations",
                    new XElement("configuration",
                        new XElement("fastbootimage",
                            partitions.Select(p =>
                                new XElement("image",
                                    new XAttribute("name", p.Name.ToUpperInvariant()),
                                    new XAttribute("identifier", p.Identifier),
                                    $"fastbootimage/{p.ImageFileName}")
                            )
                        )
                    )
                )
            );

            doc.Save(outputPath);
        }

        public List<FastbootPartition> ParseFlashingXml(string xmlPath)
        {
            var partitions = new List<FastbootPartition>();

            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            var settings = new XmlReaderSettings
            {
                IgnoreWhitespace = true,
                IgnoreComments = true,
                // XML defaults already prohibit DTDs on .NET 5+, but a flashing xml comes from
                // wherever the user got it, so state it instead of relying on a default: no DTD,
                // no resolver, and a bounded document (a multi-GB xml would be loaded whole).
                // (audit 2026-11-15 round3 §1.3)
                DtdProcessing = System.Xml.DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 16L * 1024 * 1024,
                MaxCharactersFromEntities = 0,
            };

            XDocument doc;
            using (var reader = XmlReader.Create(xmlPath, settings))
            {
                doc = XDocument.Load(reader);
            }

            var fastbootImageSection = doc.Descendants("fastbootimage").FirstOrDefault();
            if (fastbootImageSection == null)
                return partitions;

            var images = fastbootImageSection.Elements("image");

            foreach (var image in images)
            {
                var name = image.Attribute("name")?.Value;
                var identifier = image.Attribute("identifier")?.Value;
                var fileName = image.Value?.Trim().Replace('\\', '/');

                if (string.IsNullOrEmpty(fileName))
                    continue;

                if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(identifier))
                {
                    if (identifier.Equals("huawei_crc_check", StringComparison.OrdinalIgnoreCase))
                        continue;
                    var partition = new FastbootPartition(identifier)
                    {
                        Name = name,
                        IsSelected = true
                    };

                    // Path.Combine handles forward slashes correctly on both Windows and Linux in modern .NET

                    var xmlDirectory = Path.GetFullPath(Path.GetDirectoryName(xmlPath) ?? ".");
                    var parentDirectory = Path.GetDirectoryName(xmlDirectory);

                    // The <image> text is a path from the package, i.e. untrusted input: it used to
                    // be taken verbatim (absolute) or combined with the xml directory without any
                    // check, so a crafted flashing xml could hand /etc/shadow to 'fastboot flash'
                    // (audit 2026-11-15 round3 §1.3). Only the xml directory and its parent — the
                    // two places the old lookup could already resolve to — are allowed.
                    string candidatePath;
                    if (Path.IsPathRooted(fileName))
                    {
                        candidatePath = Path.GetFullPath(fileName);
                    }
                    else
                    {
                        candidatePath = Path.GetFullPath(Path.Combine(xmlDirectory, fileName));

                        if (!File.Exists(candidatePath) && !string.IsNullOrEmpty(parentDirectory))
                        {
                            string parentCandidate = Path.GetFullPath(Path.Combine(parentDirectory, fileName));
                            if (File.Exists(parentCandidate))
                            {
                                candidatePath = parentCandidate;
                            }
                        }
                    }

                    if (!IsWithinDirectory(xmlDirectory, candidatePath) &&
                        (string.IsNullOrEmpty(parentDirectory) || !IsWithinDirectory(parentDirectory, candidatePath)))
                    {
                        throw new InvalidDataException(
                            "flashing xml entry '" + name + "' resolves to '" + candidatePath
                            + "', which is outside the package directory '" + xmlDirectory + "'");
                    }

                    partition.DumpPath = candidatePath;

                    partitions.Add(partition);
                }
            }

            return partitions;
        }

        /// <summary>True when <paramref name="candidate"/> is strictly inside <paramref name="directory"/>.</summary>
        private static bool IsWithinDirectory(string directory, string candidate)
        {
            string root = Path.GetFullPath(directory);
            string prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
            StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return candidate.StartsWith(prefix, comparison);
        }

    }
}
