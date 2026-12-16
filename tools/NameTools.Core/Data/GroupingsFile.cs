// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SoftWx.Match {
    /// <summary>A groupings file row that could not be read.</summary>
    /// <param name="LineNumber">The 1-based line where the row starts (the header is line 1).</param>
    /// <param name="Error">What is wrong with the row.</param>
    /// <param name="RawText">The row's text exactly as it appears in the file.</param>
    public sealed record GroupingRowError(int LineNumber, string Error, string RawText);

    /// <summary>Thrown when a groupings file has invalid rows or lacks a required column.</summary>
    public sealed class GroupingsFileException : Exception {
        /// <summary>Creates the exception.</summary>
        public GroupingsFileException() : this("The groupings file is invalid.") { }

        /// <summary>Creates the exception for a problem with the whole file.</summary>
        /// <param name="message">What is wrong with the file.</param>
        public GroupingsFileException(string message) : this(message, []) { }

        /// <summary>Creates the exception.</summary>
        /// <param name="message">What is wrong with the file.</param>
        /// <param name="innerException">The exception that caused this one.</param>
        public GroupingsFileException(string message, Exception innerException) : base(message, innerException) {
            RowErrors = [];
        }

        /// <summary>Creates the exception for invalid rows.</summary>
        /// <param name="message">What is wrong with the file.</param>
        /// <param name="rowErrors">The invalid rows.</param>
        public GroupingsFileException(string message, IReadOnlyList<GroupingRowError> rowErrors) : base(message) {
            RowErrors = rowErrors;
        }

        /// <summary>The invalid rows, in file order. Empty when the problem is with the whole file.</summary>
        public IReadOnlyList<GroupingRowError> RowErrors { get; }
    }

    /// <summary>Reads, validates and writes groupings files.</summary>
    /// <remarks>Files are UTF-8 with CRLF line endings, a header row and RFC 4180 quoting. A BOM is read but not written.
    /// Columns are found by name. The <c>reviewed</c> column (a <c>yyyy-MM-dd</c> date, or empty) is optional.
    /// A <c>strength</c> column, the old name of <c>similarity</c>, is read too, and written as <c>similarity</c>.
    /// Unknown columns (such as the old <c>bucket_people</c> and <c>bucket_words</c>) are ignored on reading
    /// and left out on writing.</remarks>
    public static class GroupingsFile {
        /// <summary>The file name of the groupings copy the apps work on.</summary>
        public const string DefaultFileName = "namegroups.csv";

        /// <summary>The columns written, in order.</summary>
        public static IReadOnlyList<string> Header { get; } =
            ["main", "simplified", "similarity", "reason", "main_example", "example", "note", "reviewed"];

        private static readonly string[] RequiredColumns = ["main", "simplified", "similarity", "reason"];

        // The similarity column's name before v5.
        private const string OldSimilarityColumn = "strength";

        // Column indexes aligned with Header.
        private const int MainCol = 0;
        private const int SimplifiedCol = 1;
        private const int SimilarityCol = 2;
        private const int ReasonCol = 3;
        private const int MainExampleCol = 4;
        private const int ExampleCol = 5;
        private const int NoteCol = 6;
        private const int ReviewedCol = 7;

        // Formats a count of invalid rows for file errors and dialog messages.
        internal static string InvalidRows(int count) => count == 1 ? "an invalid row" : $"{count} invalid rows";

        /// <summary>Reads and validates a groupings file.</summary>
        /// <param name="path">The file to read.</param>
        /// <returns>The rows in file order. A file that is empty or has only a header has no rows.</returns>
        /// <exception cref="FileNotFoundException">The file does not exist.</exception>
        /// <exception cref="GroupingsFileException">A required column is missing or a row is invalid.</exception>
        public static List<GroupingRow> Read(string path) => Parse(CsvCodec.ReadFile(path));

        /// <summary>Validates parsed CSV records as groupings.</summary>
        /// <param name="records">The records, the header first.</param>
        /// <returns>The rows in order.</returns>
        /// <exception cref="GroupingsFileException">A required column is missing or a row is invalid.</exception>
        public static List<GroupingRow> Parse(IReadOnlyList<CsvRecord> records) {
            var rows = new List<GroupingRow>();
            if (records.Count == 0) return rows;

            var header = records[0].Fields;
            var missing = RequiredColumns.Where(c => FindColumn(header, c) < 0).ToList();
            if (missing.Count > 0) {
                throw new GroupingsFileException(
                    $"The groupings file has no {string.Join(", ", missing.Select(c => $"'{c}'"))} column "
                    + "in its header (line 1).");
            }
            int[] cols = Header.Select(c => FindColumn(header, c)).ToArray();

            var errors = new List<GroupingRowError>();
            var lineByKeys = new Dictionary<(string, string), int>();
            foreach (var record in records.Skip(1)) {
                if (string.IsNullOrWhiteSpace(record.RawText)) continue;
                string Field(int index) => cols[index] >= 0 && cols[index] < record.Fields.Count
                    ? record.Fields[cols[index]].Trim() : "";

                var problems = new List<string>();
                string main = Field(MainCol);
                string simplified = Field(SimplifiedCol);
                string similarityText = Field(SimilarityCol);
                string reasonText = Field(ReasonCol);
                if (main.Length == 0) problems.Add("The main key is empty.");
                if (simplified.Length == 0) problems.Add("The simplified key is empty.");
                if (main.Length > 0 && main == simplified) problems.Add("The main and simplified keys are the same.");
                if (!GroupingRow.TryParseSimilarity(similarityText, out decimal similarity)) {
                    problems.Add($"The similarity '{similarityText}' is not a number above 0 and up to 1 with at most two decimals.");
                }
                if (!GroupingRow.TryParseReason(reasonText, out var reason)) {
                    problems.Add($"The reason '{reasonText}' is not one of {string.Join(", ", GroupingRow.Reasons)}.");
                }
                string reviewedText = Field(ReviewedCol);
                if (!GroupingRow.TryParseReviewed(reviewedText, out var reviewed)) {
                    problems.Add($"The reviewed date '{reviewedText}' is not a date written as {GroupingRow.ReviewedFormat}, such as 2026-12-10.");
                }
                if (main.Length > 0 && simplified.Length > 0 && !lineByKeys.TryAdd((main, simplified), record.LineNumber)) {
                    problems.Add($"Line {lineByKeys[(main, simplified)]} already groups {simplified} to {main}.");
                }

                if (problems.Count > 0) {
                    errors.Add(new GroupingRowError(record.LineNumber, string.Join(" ", problems), record.RawText));
                } else {
                    rows.Add(new GroupingRow(main, simplified, similarity, reason, Field(MainExampleCol), Field(ExampleCol), Field(NoteCol), reviewed));
                }
            }

            if (errors.Count > 0) {
                throw new GroupingsFileException($"The groupings file has {InvalidRows(errors.Count)}.", errors);
            }
            return rows;
        }

        // Finds a column by name, or the similarity column by its old name.
        private static int FindColumn(IReadOnlyList<string> header, string name) {
            int index = WordCounts.FindColumn(header, name);
            return index < 0 && name == Header[SimilarityCol] ? WordCounts.FindColumn(header, OldSimilarityColumn) : index;
        }

        /// <summary>Writes rows to a groupings file, first copying any existing file to
        /// <c>&lt;file&gt;.bak</c>. The rows are written to a temporary file that then replaces the
        /// file, so a failed write leaves the file unchanged.</summary>
        /// <param name="path">The file to create or overwrite.</param>
        /// <param name="rows">The rows, in the order to write them.</param>
        public static void Write(string path, IEnumerable<GroupingRow> rows) {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            string tempPath = path + ".tmp";
            try {
                CsvCodec.WriteFile(tempPath, rows.Select(r => (IReadOnlyList<string>)[r.Main, r.Simplified,
                    GroupingRow.FormatSimilarity(r.Similarity), r.Reason.ToString(), r.MainExample, r.Example, r.Note,
                    GroupingRow.FormatReviewed(r.Reviewed)])
                    .Prepend(Header));
                if (File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true);
                File.Move(tempPath, path, overwrite: true);
            } catch {
                try { File.Delete(tempPath); } catch { /* Best-effort cleanup of temp file. */ }
                throw;
            }
        }
    }
}
/*
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
*/
