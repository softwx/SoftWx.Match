// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace SoftWx.Match {
    /// <summary>Ingests a groupings file's new-mappings file (see <see cref="NewMappingsFile"/>), asking the user
    /// about each row that would change an existing mapping.</summary>
    /// <param name="dialogs">Shows the questions and errors.</param>
    public sealed class NewMappingsIngester(IDialogService dialogs) {
        /// <summary>Ingests the new-mappings file, if it has rows: new rows are added, unchanged ones dropped, and
        /// a row that would change an existing one replaces it only if the user agrees. Then the file is renamed
        /// to <c>.bak</c>.</summary>
        /// <param name="groupings">The open groupings to add the rows to.</param>
        /// <returns>The status to show, or <see langword="null"/> if there was nothing to ingest.</returns>
        public async Task<StatusMessage?> IngestAsync(Groupings groupings) {
            ArgumentNullException.ThrowIfNull(groupings);
            string path = NewMappingsFile.PathFor(groupings.FilePath);
            if (!NewMappingsFile.HasRows(path)) return null;
            string name = Path.GetFileName(path);
            List<GroupingRow> rows;
            try {
                rows = NewMappingsFile.Read(path);
            } catch (GroupingsFileException ex) {
                string message = $"{name} was not ingested. {ex.Message}";
                if (ex.RowErrors.Count > 0) {
                    await dialogs.ShowRowErrorsAsync("Invalid New Mappings File",
                        $"{path} was not ingested because it has {GroupingsFile.InvalidRows(ex.RowErrors.Count)}. "
                        + "Fix the file in a text editor, then use File > Ingest New Mappings.", ex.RowErrors);
                } else {
                    await dialogs.ShowErrorAsync("Invalid New Mappings File", message);
                }
                return new StatusMessage(message, StatusKind.Error);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                string message = $"Could not read {name}: {ex.Message}";
                await dialogs.ShowErrorAsync("Error Reading New Mappings", message);
                return new StatusMessage(message, StatusKind.Error);
            }

            var plan = groupings.PlanIngest(rows);
            var replacements = new List<GroupingRow>();
            foreach (var conflict in plan.Conflicts) {
                if (await dialogs.ConfirmAsync("Replace Mapping?", ConflictQuestion(name, conflict), "Replace", "Keep Existing")) {
                    replacements.Add(conflict.Incoming);
                }
            }
            int kept = plan.Conflicts.Count - replacements.Count;
            try {
                groupings.Merge(plan.Added, replacements);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) {
                string message = $"Could not ingest {name}, so nothing was added: {ex.Message}";
                await dialogs.ShowErrorAsync("Error Ingesting New Mappings", message);
                return new StatusMessage(message, StatusKind.Error);
            }

            string text = FormatIngestSummary(name, plan, replacements.Count, kept);
            try {
                NewMappingsFile.MarkIngested(path);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                return new StatusMessage(text + $" But {name} could not be renamed to {name}.bak, so it will be ingested again "
                    + $"(rows already present are skipped): {ex.Message}", StatusKind.Warning);
            }
            return new StatusMessage(text + $" It is kept as {name}.bak.", StatusKind.Success);
        }

        // The status summary after the rows are merged.
        private static string FormatIngestSummary(string fileName, IngestPlan plan, int replaced, int kept) {
            var parts = new List<string>();
            if (plan.Added.Count > 0) parts.Add($"{plan.Added.Count:N0} added");
            if (replaced > 0) parts.Add($"{replaced:N0} replaced");
            if (plan.Unchanged.Count > 0) parts.Add($"{plan.Unchanged.Count:N0} already present");
            if (kept > 0) parts.Add($"{kept:N0} not applied (existing kept)");
            return $"Ingested {fileName}: {string.Join(", ", parts)}"
                + (plan.Added.Count + replaced > 0 ? " (.bak saved)." : ".");
        }

        // The question that compares an existing mapping with the new one that would replace it.
        private static string ConflictQuestion(string fileName, IngestConflict conflict) {
            static string Describe(GroupingRow r) =>
                $"{r.Reason}, {GroupingRow.FormatSimilarity(r.Similarity)}, examples {Show(r.MainExample)} → {Show(r.Example)}"
                + (r.Note.Length > 0 ? $", note \"{r.Note}\"" : "")
                + (r.Reviewed is { } d ? $", reviewed {GroupingRow.FormatReviewed(d)}" : ", not reviewed");
            static string Show(string s) => s.Length > 0 ? s : "(none)";
            var e = conflict.Existing;
            return $"{fileName} changes the existing mapping {e.Main} → {e.Simplified}.{Environment.NewLine}{Environment.NewLine}"
                + $"Existing: {Describe(e)}{Environment.NewLine}"
                + $"New:      {Describe(conflict.Incoming with { Reviewed = null })}{Environment.NewLine}{Environment.NewLine}"
                + "Replace the existing mapping with the new one? It will then need review. "
                + "Keep Existing leaves the mapping as it is and drops the new one.";
        }
    }
}
