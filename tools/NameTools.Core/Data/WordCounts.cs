// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace SoftWx.Match {
    /// <summary>A name word with its census counts and simplified key.</summary>
    /// <param name="Word">The normalized lowercase word.</param>
    /// <param name="Key">The word's <see cref="Transform.SimplifiedWord(string)"/> key.</param>
    /// <param name="Given">How many people have the word as a given name.</param>
    /// <param name="Family">How many people have the word as a family name.</param>
    public sealed record NameWord(string Word, string Key, long Given, long Family) {
        /// <summary>The word's popularity: <see cref="Given"/> plus <see cref="Family"/>.</summary>
        public long Popularity => Given + Family;
    }

    /// <summary>The summed counts of every word in a simplified key's bucket.</summary>
    /// <param name="Given">The bucket's total given name count.</param>
    /// <param name="Family">The bucket's total family name count.</param>
    public readonly record struct BucketTotals(long Given, long Family) {
        /// <summary>The bucket's total popularity: <see cref="Given"/> plus <see cref="Family"/>.</summary>
        public long Total => Given + Family;
    }

    /// <summary>Read-only word counts (a file such as <c>NCnamewordcounts.csv</c>), grouped into buckets by
    /// simplified key. Instances are immutable, so a new one can be loaded on a background thread.</summary>
    public sealed class WordCounts {
        /// <summary>The file name of the default word counts, built from North Carolina voter names.</summary>
        public const string DefaultFileName = "NCnamewordcounts.csv";

        /// <summary>The file name of the word counts built from US Census names, which also ship with the apps.</summary>
        public const string CensusFileName = "USCENSUSnamewordcounts.csv";

        private readonly Dictionary<string, NameWord> _byWord;
        private readonly List<NameWord> _words;
        private readonly Dictionary<string, List<NameWord>> _buckets;
        private readonly Dictionary<string, BucketTotals> _totals;

        /// <summary>No word counts: the apps keep working without them.</summary>
        public static WordCounts Empty { get; } = new("", [], [], [], []);

        private WordCounts(string path, List<NameWord> words, Dictionary<string, NameWord> byWord,
                Dictionary<string, List<NameWord>> buckets, Dictionary<string, BucketTotals> totals) {
            FilePath = path;
            _words = words;
            _byWord = byWord;
            _buckets = buckets;
            _totals = totals;
        }

        /// <summary>Finds the default word counts: <c>Data/NCnamewordcounts.csv</c> in the nearest folder
        /// at or above the app's folder (see <see cref="DataFolder"/>).</summary>
        /// <returns>The file path, or <see langword="null"/> if there is no such file.</returns>
        public static string? FindDefaultPath() => DataFolder.Find(DefaultFileName);

        /// <summary>The file these counts were loaded from, or empty for <see cref="Empty"/>.</summary>
        public string FilePath { get; }

        /// <summary>Whether any counts are loaded.</summary>
        public bool IsLoaded => _byWord.Count > 0;

        /// <summary>The number of words.</summary>
        public int WordCount => _byWord.Count;

        /// <summary>Every word, most popular first (ties in file order).</summary>
        public IReadOnlyList<NameWord> Words => _words;

        /// <summary>Loads word counts from a CSV file with <c>word</c>, <c>given</c> and <c>family</c>
        /// columns, computing each word's key with <see cref="Transform.SimplifiedWord(string)"/>.</summary>
        /// <param name="path">The CSV file.</param>
        /// <returns>The loaded counts.</returns>
        /// <exception cref="FileNotFoundException">The file does not exist.</exception>
        /// <exception cref="InvalidDataException">The file lacks a required column.</exception>
        public static WordCounts Load(string path) {
            var lines = new List<string>(200_000);
            string[] headers;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true)) {
                headers = (reader.ReadLine() ?? "").Split(',');
                for (string? line; (line = reader.ReadLine()) != null;) lines.Add(line);
            }
            int wordCol = FindColumn(headers, "word");
            int givenCol = FindColumn(headers, "given");
            int familyCol = FindColumn(headers, "family");
            if (wordCol < 0 || givenCol < 0 || familyCol < 0) {
                throw new InvalidDataException("A word counts file must have 'word', 'given' and 'family' columns.");
            }
            int minColumns = Math.Max(wordCol, Math.Max(givenCol, familyCol)) + 1;

            // Parsing and computing keys is most of the work, and each line is independent, so the
            // lines are parsed in parallel. Results keep their line positions, so file order is kept.
            var parsed = new NameWord?[lines.Count];
            Parallel.For(0, lines.Count, i => {
                string[] parts = lines[i].Split(',');
                if (parts.Length < minColumns) return;
                string word = parts[wordCol].Trim();
                if (word.Length == 0) return;
                long.TryParse(parts[givenCol], NumberStyles.Integer, CultureInfo.InvariantCulture, out long given);
                long.TryParse(parts[familyCol], NumberStyles.Integer, CultureInfo.InvariantCulture, out long family);
                parsed[i] = new NameWord(word, Transform.SimplifiedWord(word) ?? "", given, family);
            });

            var words = new List<NameWord>(parsed.Length);
            var byWord = new Dictionary<string, NameWord>(parsed.Length, StringComparer.Ordinal);
            var buckets = new Dictionary<string, List<NameWord>>(parsed.Length, StringComparer.Ordinal);
            var totals = new Dictionary<string, BucketTotals>(parsed.Length, StringComparer.Ordinal);
            foreach (var nameWord in parsed) {
                if (nameWord == null || !byWord.TryAdd(nameWord.Word, nameWord)) continue;
                words.Add(nameWord);
                (CollectionsMarshal.GetValueRefOrAddDefault(buckets, nameWord.Key, out _) ??= []).Add(nameWord);
                ref var sum = ref CollectionsMarshal.GetValueRefOrAddDefault(totals, nameWord.Key, out _);
                sum = new BucketTotals(sum.Given + nameWord.Given, sum.Family + nameWord.Family);
            }

            foreach (var bucket in buckets.Values) {
                if (bucket.Count > 1) bucket.Sort(ByPopularityThenWord);
            }
            // Stable sort: the file is normally already in this order.
            var sorted = words.OrderByDescending(w => w.Popularity).ToList();
            return new WordCounts(path, sorted, byWord, buckets, totals);
        }

        private static int ByPopularityThenWord(NameWord a, NameWord b) {
            int cmp = b.Popularity.CompareTo(a.Popularity);
            return cmp != 0 ? cmp : string.CompareOrdinal(a.Word, b.Word);
        }

        /// <summary>Normalizes typed input the way the word counts file was normalized.</summary>
        /// <param name="input">The text the user typed.</param>
        /// <returns>The normalized word, or empty if there is none.</returns>
        public static string NormalizeInput(string? input) {
            if (string.IsNullOrWhiteSpace(input)) return "";
            string trimmed = input.Trim();
            string normalized = trimmed.NormalizeString().StandardizeName();
            return normalized.Length > 0 ? normalized : trimmed.ToLowerInvariant();
        }

        /// <summary>Gets the simplified key for typed input, using the word's stored key when the word
        /// is in the counts.</summary>
        /// <param name="input">The text the user typed.</param>
        /// <returns>The simplified key, or empty if the input has no word.</returns>
        public string GetKey(string? input) {
            string normalized = NormalizeInput(input);
            if (normalized.Length == 0) return "";
            // Also try the text as typed (lowercased), in case the counts file holds a word that normalizing or
            // standardizing would change.
            if (_byWord.TryGetValue(normalized, out var word)
                || _byWord.TryGetValue(input!.Trim().ToLowerInvariant(), out word)) {
                return word.Key;
            }
            return Transform.SimplifiedWord(normalized) ?? "";
        }

        /// <summary>Looks up a normalized word.</summary>
        /// <param name="word">The normalized word.</param>
        /// <returns>The word with its counts, or <see langword="null"/> if it is not in the counts.</returns>
        public NameWord? Find(string? word) =>
            word != null && _byWord.TryGetValue(word, out var nameWord) ? nameWord : null;

        /// <summary>Gets the words in a key's bucket, most popular first.</summary>
        /// <param name="key">The simplified key.</param>
        /// <returns>The bucket's words, or an empty list.</returns>
        public IReadOnlyList<NameWord> GetBucket(string? key) =>
            key != null && _buckets.TryGetValue(key, out var bucket) ? bucket : [];

        /// <summary>Gets the summed counts of a key's bucket.</summary>
        /// <param name="key">The simplified key.</param>
        /// <returns>The bucket's totals, or zeros if the key has no words.</returns>
        public BucketTotals GetTotals(string? key) =>
            key != null && _totals.TryGetValue(key, out var totals) ? totals : default;

        // Finds a header column by name, ignoring case and surrounding spaces; -1 if absent.
        internal static int FindColumn(IReadOnlyList<string> headers, string name) {
            for (int i = 0; i < headers.Count; i++) {
                if (string.Equals(headers[i].Trim(), name, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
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
