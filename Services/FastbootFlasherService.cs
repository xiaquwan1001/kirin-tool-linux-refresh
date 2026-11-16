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
using Kirin_Tool.Services.Verdict;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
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

        public async Task<(bool IsSuccess, string Message)> DumpPartitionAsync(string partitionName, string savePath)
        {
            try
            {
                // A stale file from an earlier run would otherwise make the
                // file-exists success check pass without a real dump.
                try { if (File.Exists(savePath)) File.Delete(savePath); } catch { }

                // D-09 / audit F09+S22: the declared partition size is the only host-side bound
                // a dump can be checked against. When the loader cannot answer, the size half is
                // reported as unchecked instead of being silently skipped.
                long? declaredBytes = await DeclaredPartitionSizeAsync(partitionName);

                var result = await _fastbootClient.OemCommandAsync($"dump-emmc {partitionName} \"{savePath}\"", timeoutMinutes: 300);
                var emmcVerdict = JudgeDump(savePath, declaredBytes, result);

                if (emmcVerdict.Ok)
                {
                    return (true, result ?? "Dump completed");
                }

                var storageResult = await _fastbootClient.OemCommandAsync($"dump-storage {partitionName} \"{savePath}\"", timeoutMinutes: 300);
                var storageVerdict = JudgeDump(savePath, declaredBytes, storageResult);
                if (!storageVerdict.Ok)
                {
                    return (false, string.IsNullOrEmpty(storageResult) || storageResult.ToLower().Contains("fail") || storageResult.ToLower().Contains("error")
                        ? $"Dump failed. The Huawei fastboot client normally writes '{savePath}' on the host; the system fastboot cannot save uploaded partition data."
                        : storageResult);
                }
                return (true, storageResult ?? "Dump completed");
            }
            catch (TimeoutException)
            {
                return (false, "Dump operation timed out - partition may be too large");
            }
            catch (Exception ex)
            {
                return (false, $"Dump failed: {ex.Message}");
            }
        }

        /// <summary>
        /// D-09: one dump verdict for both verbs. Kept static so the harness can call the same
        /// rule the service uses (tests/VcomPromptUi).
        /// </summary>
        private static DumpVerdictResult JudgeDump(string savePath, long? declaredBytes, string? output) =>
            DumpVerdict.Evaluate(DumpFileBytes(savePath), declaredBytes, output, null);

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
        /// D-09: ask the loader how large the partition is. Any failure (verb unsupported, empty
        /// reply, timeout) yields null - "unknown" is an honest answer, the size half is then
        /// reported as unchecked by <see cref="DumpVerdict"/>.
        /// </summary>
        private async Task<long?> DeclaredPartitionSizeAsync(string partitionName)
        {
            try
            {
                var reply = await _fastbootClient.QueryVariableAsync("partition-size:" + partitionName);
                return DumpVerdict.ParseDeclaredSize(reply?.Output);
            }
            catch (Exception)
            {
                return null;
            }
        }


        public async Task<(bool IsSuccess, string Message)> FlashPartitionAsync(string partitionName, string imagePath)
        {
            try
            {
                var result = await _fastbootClient.FlashPartition(partitionName, imagePath);

                return (result.IsSuccess, result.Output);
            }
            catch (Exception ex)
            {
                // return (false, $"Flash failed: {ex.Message}");
                return (false, $"Failed");
            }
        }

        public void GenerateFlashingXml(List<FastbootPartition> partitions, string outputPath)
        {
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
                IgnoreComments = true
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

                    var xmlDirectory = Path.GetDirectoryName(xmlPath) ?? ".";
                    var parentDirectory = Path.GetDirectoryName(xmlDirectory);

                    if (Path.IsPathRooted(fileName))
                    {
                        partition.DumpPath = fileName;
                    }
                    else
                    {
                        var candidatePath = Path.Combine(xmlDirectory, fileName);

                        if (!File.Exists(candidatePath) && !string.IsNullOrEmpty(parentDirectory))
                        {
                            var parentCandidate = Path.Combine(parentDirectory, fileName);
                            if (File.Exists(parentCandidate))
                            {
                                candidatePath = parentCandidate;
                            }
                        }

                        partition.DumpPath = candidatePath;
                    }

                    partitions.Add(partition);
                }
            }

            return partitions;
        }

    }
}
