// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SoftWx.Match {
    /// <summary>What <see cref="WordCountsBuilder.BuildFile"/> did.</summary>
    /// <param name="People">The data rows read (one per person).</param>
    /// <param name="Words">The distinct words counted.</param>
    /// <param name="WordsWritten">The words written: those whose total met the minimum.</param>
    /// <param name="NoGivenWords">People whose given names left no words.</param>
    /// <param name="NoFamilyWords">People whose family names left no words.</param>
    /// <param name="PlaceholdersSkipped">NMN and NMI placeholders skipped.</param>
    public sealed record WordCountsBuildSummary(long People, int Words, int WordsWritten,
        long NoGivenWords, long NoFamilyWords, long PlaceholdersSkipped);

    /// <summary>Builds a word counts file (<c>word,given,family</c>, like <c>USCENSUSnamewordcounts.csv</c>) from
    /// a file of person names, one person per row.</summary>
    /// <remarks>
    /// <para>Each name is normalized with <see cref="Transform.NormalizeString(string?, DigitHandling)"/>,
    /// standardized with <see cref="Transform.StandardizeName(string?, bool)"/> (family names with
    /// <c>isFamilyName: true</c>, which joins particles such as <c>de la cruz</c>), then split on spaces.</para>
    /// <para>A word counts once per person per field, so <c>JAMES JAMES</c> adds one to james's given
    /// count. The "no middle name" placeholders NMN and NMI are skipped. Suffixes such as JR and III are
    /// kept as words.</para>
    /// <para>The output is UTF-8 without a BOM, with LF line endings, sorted by total count (most
    /// popular first) and then by word.</para>
    /// </remarks>
    public sealed class WordCountsBuilder {
        /// <summary>The input column holding given names (first and middle names).</summary>
        public const string GivenColumn = "givenNames";

        /// <summary>The input column holding family names.</summary>
        public const string FamilyColumn = "familyNames";

        private static readonly HashSet<string> Placeholders = new(StringComparer.Ordinal) { "nmn", "nmi" };

        private readonly Dictionary<string, long[]> _counts = new(StringComparer.Ordinal);
        private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

        /// <summary>The people added.</summary>
        public long People { get; private set; }

        /// <summary>People whose given names left no words.</summary>
        public long NoGivenWords { get; private set; }

        /// <summary>People whose family names left no words.</summary>
        public long NoFamilyWords { get; private set; }

        /// <summary>NMN and NMI placeholders skipped.</summary>
        public long PlaceholdersSkipped { get; private set; }

        /// <summary>The distinct words counted so far.</summary>
        public int WordCount => _counts.Count;

        /// <summary>Counts one person's words.</summary>
        /// <param name="givenNames">The person's given names, as entered.</param>
        /// <param name="familyNames">The person's family names, as entered.</param>
        public void Add(string? givenNames, string? familyNames) {
            People++;
            if (AddField(givenNames, family: false) == 0) NoGivenWords++;
            if (AddField(familyNames, family: true) == 0) NoFamilyWords++;
        }

        /// <summary>Gets a word's counts.</summary>
        /// <param name="word">The normalized word.</param>
        /// <returns>The given and family counts, both zero if the word was not seen.</returns>
        public (long Given, long Family) GetCounts(string word) =>
            _counts.TryGetValue(word, out long[]? c) ? (c[0], c[1]) : (0, 0);

        /// <summary>Writes the counts as a word counts file.</summary>
        /// <param name="writer">Where to write. Its line ending is used.</param>
        /// <param name="minTotal">Leave out words whose given plus family count is below this.</param>
        /// <returns>The words written.</returns>
        public int Write(TextWriter writer, long minTotal = 1) {
            ArgumentNullException.ThrowIfNull(writer);
            writer.WriteLine("word,given,family");
            int written = 0;
            foreach (var (word, c) in _counts
                    .Where(kv => kv.Value[0] + kv.Value[1] >= minTotal)
                    .OrderByDescending(kv => kv.Value[0] + kv.Value[1])
                    .ThenBy(kv => kv.Key, StringComparer.Ordinal)) {
                writer.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{word},{c[0]},{c[1]}"));
                written++;
            }
            return written;
        }

        /// <summary>Reads a names file and writes its word counts file.</summary>
        /// <param name="inputPath">A CSV file with a header row that has <see cref="GivenColumn"/> and
        /// <see cref="FamilyColumn"/> columns (found by name, ignoring case); other columns are ignored.
        /// Fields may be quoted, but not span lines.</param>
        /// <param name="outputPath">The word counts file to create or overwrite.</param>
        /// <param name="minTotal">Leave out words whose given plus family count is below this.</param>
        /// <returns>What was done.</returns>
        /// <exception cref="InvalidDataException">The header lacks a column, or a row lacks a field.</exception>
        public static WordCountsBuildSummary BuildFile(string inputPath, string outputPath, long minTotal = 1) {
            var builder = new WordCountsBuilder();
            using (var reader = new StreamReader(inputPath, Encoding.UTF8, detectEncodingFromByteOrderMarks: true)) {
                string header = reader.ReadLine() ?? throw new InvalidDataException($"{inputPath} is empty.");
                var columns = SplitLine(header, 1);
                int given = FindColumn(columns, GivenColumn), family = FindColumn(columns, FamilyColumn);
                int needed = Math.Max(given, family) + 1;
                int lineNumber = 1;
                for (string? line; (line = reader.ReadLine()) != null;) {
                    lineNumber++;
                    if (line.Length == 0) continue;
                    var fields = SplitLine(line, lineNumber);
                    if (fields.Count < needed) {
                        throw new InvalidDataException($"Line {lineNumber} has {fields.Count} fields; expected at least {needed}: {line}");
                    }
                    builder.Add(fields[given], fields[family]);
                }
            }
            int written;
            using (var writer = new StreamWriter(outputPath, append: false, new UTF8Encoding(false)) { NewLine = "\n" }) {
                written = builder.Write(writer, minTotal);
            }
            return new WordCountsBuildSummary(builder.People, builder.WordCount, written,
                builder.NoGivenWords, builder.NoFamilyWords, builder.PlaceholdersSkipped);
        }

        // Counts a field's words, each once; returns how many distinct words it had.
        private int AddField(string? text, bool family) {
            if (string.IsNullOrWhiteSpace(text)) return 0;
            string standardized = Transform.NormalizeString(text).StandardizeName(isFamilyName: family);
            _seen.Clear();
            foreach (string word in standardized.Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
                if (Placeholders.Contains(word)) {
                    PlaceholdersSkipped++;
                    continue;
                }
                if (!_seen.Add(word)) continue;
                if (!_counts.TryGetValue(word, out long[]? c)) _counts[word] = c = new long[2];
                c[family ? 1 : 0]++;
            }
            return _seen.Count;
        }

        // Finds a required header column index by name (case-insensitive) or throws if missing.
        private static int FindColumn(IReadOnlyList<string> columns, string name) {
            for (int i = 0; i < columns.Count; i++) {
                if (string.Equals(columns[i].Trim(), name, StringComparison.OrdinalIgnoreCase)) return i;
            }
            throw new InvalidDataException($"The header has no {name} column. It needs {GivenColumn} and {FamilyColumn}.");
        }

        // Splits one CSV line; a quoted field may hold commas and doubled quotes.
        private static IReadOnlyList<string> SplitLine(string line, int lineNumber) {
            if (!line.Contains('"', StringComparison.Ordinal)) return line.Split(',');
            var records = CsvCodec.Parse(line);
            if (records.Count != 1) throw new InvalidDataException($"Line {lineNumber} is not a single CSV row: {line}");
            return records[0].Fields;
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
