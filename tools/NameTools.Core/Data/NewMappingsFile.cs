// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SoftWx.Match {
    /// <summary>The new-mappings file beside a groupings file: rows proposed for it, which
    /// only the Grouper ingests into the groupings file.</summary>
    /// <remarks>
    /// <para>For <c>namegroups.csv</c> it is <c>namegroups.new.csv</c> in the same folder. It has the same
    /// format and columns as a groupings file; a <c>reviewed</c> column is allowed but ignored, since an
    /// ingested row always needs review. A row for keys already in the groupings file proposes a change to
    /// that row.</para>
    /// <para>Once ingested, the file is renamed to <c>&lt;file&gt;.bak</c> (replacing any earlier one), so the
    /// next batch starts a new file and the last batch is kept for reference.</para>
    /// </remarks>
    public static class NewMappingsFile {
        /// <summary>Gets the new-mappings file for a groupings file: <c>&lt;name&gt;.new.csv</c> beside it.</summary>
        /// <param name="groupingsPath">The groupings file.</param>
        /// <returns>The new-mappings file path (which may not exist).</returns>
        public static string PathFor(string groupingsPath) {
            ArgumentException.ThrowIfNullOrWhiteSpace(groupingsPath);
            return Path.Combine(Path.GetDirectoryName(groupingsPath) ?? "",
                Path.GetFileNameWithoutExtension(groupingsPath) + ".new.csv");
        }

        /// <summary>Whether a new-mappings file exists and has at least one row after its header (valid
        /// or not: invalid rows are reported when ingesting).</summary>
        /// <param name="path">The new-mappings file.</param>
        /// <returns><see langword="true"/> if there is something to ingest.</returns>
        public static bool HasRows(string path) {
            try {
                return File.Exists(path) && CsvCodec.ReadFile(path).Skip(1).Any(r => !string.IsNullOrWhiteSpace(r.RawText));
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                return false;
            }
        }

        /// <summary>Reads and validates a new-mappings file, as a groupings file. Review dates are dropped.</summary>
        /// <param name="path">The new-mappings file.</param>
        /// <returns>The rows, in file order.</returns>
        /// <exception cref="FileNotFoundException">The file does not exist.</exception>
        /// <exception cref="GroupingsFileException">A required column is missing or a row is invalid.</exception>
        public static List<GroupingRow> Read(string path) =>
            [.. GroupingsFile.Read(path).Select(r => r with { Reviewed = null })];

        /// <summary>Renames an ingested new-mappings file to <c>&lt;file&gt;.bak</c>, replacing any earlier one.</summary>
        /// <param name="path">The new-mappings file.</param>
        public static void MarkIngested(string path) => File.Move(path, path + ".bak", overwrite: true);
    }
}
