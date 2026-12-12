// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SoftWx.Match {
    /// <summary>One record read from a CSV file.</summary>
    /// <param name="LineNumber">The 1-based line in the file where the record starts (the header is line 1).</param>
    /// <param name="Fields">The record's unquoted field values.</param>
    /// <param name="RawText">The record's text exactly as it appears in the file, without its line ending.</param>
    public sealed record CsvRecord(int LineNumber, IReadOnlyList<string> Fields, string RawText);

    /// <summary>Reads and writes RFC 4180 CSV. Writes UTF-8 with a BOM and CRLF line endings.</summary>
    public static class CsvCodec {
        private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);
        private static readonly char[] CharsNeedingQuotes = [',', '"', '\r', '\n'];

        /// <summary>Reads every record in a CSV file. Blank lines are skipped.</summary>
        /// <param name="path">The file to read. A UTF-8 or UTF-16 byte order mark is detected and removed.</param>
        /// <returns>The records in file order, the header record included.</returns>
        public static List<CsvRecord> ReadFile(string path) {
            using var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return Parse(reader.ReadToEnd());
        }

        /// <summary>Parses CSV text into records. Blank lines are skipped.</summary>
        /// <param name="text">The CSV text.</param>
        /// <returns>The records in order, the header record included.</returns>
        public static List<CsvRecord> Parse(string text) {
            var records = new List<CsvRecord>();
            var fields = new List<string>();
            var field = new StringBuilder();
            int line = 1;
            int i = 0;
            while (i < text.Length) {
                int recordStart = i;
                int recordLine = line;
                fields.Clear();
                field.Clear();
                bool inQuotes = false;
                bool endOfRecord = false;
                int recordEnd = text.Length;
                while (i < text.Length && !endOfRecord) {
                    char c = text[i++];
                    if (inQuotes) {
                        if (c == '"') {
                            if (i < text.Length && text[i] == '"') {
                                field.Append('"');
                                i++;
                            } else {
                                inQuotes = false;
                            }
                        } else {
                            if (c == '\n') line++;
                            field.Append(c);
                        }
                    } else if (c == '"' && field.Length == 0) {
                        inQuotes = true;
                    } else if (c == ',') {
                        fields.Add(field.ToString());
                        field.Clear();
                    } else if (c == '\r' || c == '\n') {
                        recordEnd = i - 1;
                        if (c == '\r' && i < text.Length && text[i] == '\n') i++;
                        line++;
                        endOfRecord = true;
                    } else {
                        field.Append(c);
                    }
                }
                fields.Add(field.ToString());
                string raw = text[recordStart..recordEnd];
                if (raw.Length > 0) {
                    records.Add(new CsvRecord(recordLine, fields.ToArray(), raw));
                }
            }
            return records;
        }

        /// <summary>Writes rows to a CSV file as UTF-8 with a BOM and CRLF line endings, quoting fields
        /// only where needed.</summary>
        /// <param name="path">The file to create or overwrite.</param>
        /// <param name="rows">The rows to write, the header row included.</param>
        public static void WriteFile(string path, IEnumerable<IReadOnlyList<string>> rows) {
            using var writer = new StreamWriter(path, append: false, Utf8WithBom);
            writer.NewLine = "\r\n";
            foreach (var row in rows) {
                for (int i = 0; i < row.Count; i++) {
                    if (i > 0) writer.Write(',');
                    writer.Write(EscapeField(row[i]));
                }
                writer.WriteLine();
            }
        }

        /// <summary>Quotes a field value if it contains a comma, quote, or line break.</summary>
        /// <param name="value">The field value.</param>
        /// <returns>The value as it should appear in the file.</returns>
        public static string EscapeField(string? value) {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.IndexOfAny(CharsNeedingQuotes) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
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
