// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SoftWx.Match {
    /// <summary>Builds the lines of the Grouper's lists: a key's bucket words, the groups it heads, and the groups
    /// it is a member of.</summary>
    /// <param name="counts">The word counts (possibly <see cref="WordCounts.Empty"/>).</param>
    /// <param name="groupings">The open groupings, or <see langword="null"/> if none is open.</param>
    public sealed class GroupingLines(WordCounts counts, Groupings? groupings) {
        // How many zero-count words to list per bucket before summarizing the rest.
        private const int MaxZeroCountWordsShown = 25;

        /// <summary>The primary name's lines: its bucket's words, then each group its key heads with that group's
        /// words.</summary>
        /// <param name="primaryInput">The primary name, as typed.</param>
        /// <param name="secondaryInput">The name to group, as typed.</param>
        /// <returns>The lines, none if the primary name has no key.</returns>
        public IReadOnlyList<ListLine> ForPrimary(string primaryInput, string secondaryInput) {
            string key = counts.GetKey(primaryInput);
            if (key.Length == 0) return [];
            var lines = new List<ListLine> { BucketTitleLine(key) };
            AddBucketWords(lines, key, WordCounts.NormalizeInput(primaryInput), pickable: false);
            var groupRows = (groupings?.WithMain(key) ?? [])
                .OrderBy(r => r.Reason)
                .ThenByDescending(r => r.Similarity)
                .ThenByDescending(r => counts.GetTotals(r.Simplified).Total)
                .ThenBy(r => r.Simplified, StringComparer.Ordinal)
                .ToList();
            // If the name to group's key is a member of this group, it matches every other member
            // through the main key: show that similarity under each of them.
            string secondaryKey = counts.GetKey(secondaryInput);
            var secondaryRow = groupRows.Find(r => r.Simplified == secondaryKey);
            foreach (var row in groupRows) {
                lines.Add(ListLine.Plain(""));
                lines.Add(HeadedGroupLine(row));
                if (secondaryRow != null && row != secondaryRow) lines.Add(SharedGroupLine(secondaryRow, row));
                AddBucketWords(lines, row.Simplified, row.Example, pickable: true);
            }
            return lines;
        }

        /// <summary>The name to group's lines: its bucket's words.</summary>
        /// <param name="secondaryInput">The name to group, as typed.</param>
        /// <returns>The lines, none if the name has no key.</returns>
        public IReadOnlyList<ListLine> ForSecondary(string secondaryInput) {
            string key = counts.GetKey(secondaryInput);
            if (key.Length == 0) return [];
            var lines = new List<ListLine> { BucketTitleLine(key) };
            AddBucketWords(lines, key, WordCounts.NormalizeInput(secondaryInput), pickable: false);
            return lines;
        }

        /// <summary>The groups a key is a member of. Clicking one puts both of its names in the name boxes.</summary>
        /// <param name="key">The key.</param>
        /// <returns>The lines, none if the key is empty or in no group.</returns>
        public IReadOnlyList<ListLine> MemberOf(string key) {
            if (key.Length == 0 || groupings == null) return [];
            return [.. groupings.WithMember(key).Select(row => new ListLine("", Describe(row.Main, row.MainExample),
                $" → {row.Simplified}  ({row.Reason}, {GroupingRow.FormatSimilarity(row.Similarity)}){NotePart(row)}",
                TextEmphasis.Italic, new NamePick(counts.NameFor(row.Main, row.MainExample), counts.NameFor(row.Simplified, row.Example))))];
        }

        /// <summary>A key followed by its example word in parentheses, such as <c>viktoria (victoria)</c>.</summary>
        /// <param name="key">The key.</param>
        /// <param name="example">The example word; if empty, only the key is given.</param>
        /// <returns>The text.</returns>
        public static string Describe(string key, string example) =>
            string.IsNullOrWhiteSpace(example) ? key : $"{key} ({example})";

        private ListLine BucketTitleLine(string key) {
            var totals = counts.GetTotals(key);
            string suffix = !counts.IsLoaded ? ""
                : totals.Total == 0 ? "  (no count)"
                : $"  ({totals.Total:N0} total: {totals.Given:N0} given, {totals.Family:N0} family)";
            return new ListLine("", key, suffix, TextEmphasis.Italic);
        }

        // Adds a bucket's words, the canonical (most popular) one in bold, then at most
        // MaxZeroCountWordsShown words with no count. Without counts, shows only fallbackWord.
        // Pickable words fill in the Name to Group box when clicked.
        private void AddBucketWords(List<ListLine> lines, string key, string fallbackWord, bool pickable) {
            NamePick? Pick(string word) => pickable ? new NamePick(null, word) : null;
            if (!counts.IsLoaded) {
                if (!string.IsNullOrWhiteSpace(fallbackWord)) lines.Add(new ListLine("  " + fallbackWord, "", "", Pick: Pick(fallbackWord)));
                return;
            }
            var words = counts.GetBucket(key);
            if (words.Count == 0) {
                lines.Add(string.IsNullOrWhiteSpace(fallbackWord) ? ListLine.Plain("  (no count)")
                    : new ListLine($"  {fallbackWord}  (no count)", "", "", Pick: Pick(fallbackWord)));
                return;
            }
            int withCount = 0, zeroShown = 0, zeroSkipped = 0;
            foreach (var word in words) {
                if (word.Popularity > 0) {
                    string suffix = $"  ({word.Popularity:N0} | g: {word.Given:N0}, f: {word.Family:N0})";
                    lines.Add(withCount++ == 0
                        ? new ListLine("  ", word.Word, suffix, TextEmphasis.Bold, Pick(word.Word))
                        : new ListLine("  " + word.Word + suffix, "", "", Pick: Pick(word.Word)));
                } else if (zeroShown < MaxZeroCountWordsShown) {
                    zeroShown++;
                    lines.Add(new ListLine($"  {word.Word}  (0)", "", "", Pick: Pick(word.Word)));
                } else {
                    zeroSkipped++;
                }
            }
            if (zeroSkipped > 0) lines.Add(ListLine.Plain($"  ... (+{zeroSkipped:N0} more with 0 count)"));
        }

        // A group the primary key heads: the member key in italic, then the row's details. Clicking it
        // puts the member key's example word in the Name to Group box.
        private ListLine HeadedGroupLine(GroupingRow row) {
            string example = string.IsNullOrWhiteSpace(row.Example) ? "" : $", ex={row.Example}";
            string population = "";
            if (counts.IsLoaded) {
                var totals = counts.GetTotals(row.Simplified);
                population = totals.Total > 0 ? $", {totals.Total:N0} ({totals.Given:N0}g / {totals.Family:N0}f)" : ", no count";
            }
            string suffix = $"  ({row.Reason}, {GroupingRow.FormatSimilarity(row.Similarity)}{example}{population}){NotePart(row)}";
            return new ListLine("", row.Simplified, suffix, TextEmphasis.Italic, new NamePick(null, counts.NameFor(row.Simplified, row.Example)));
        }

        // The similarity between two members of the same group: the product of their similarities to the
        // main key. The listed member comes first, then the name to group's member, such as
        // "bil ↔ wilaim = 0.931  (0.95 × 0.98)".
        private static ListLine SharedGroupLine(GroupingRow from, GroupingRow to) {
            static string Format(decimal value) => value.ToString("0.00##", CultureInfo.InvariantCulture);
            return new ListLine($"  {to.Simplified} ↔ {from.Simplified} = {Format(to.Similarity * from.Similarity)}"
                + $"  ({Format(to.Similarity)} × {Format(from.Similarity)})", "", "", IsDerived: true);
        }

        private static string NotePart(GroupingRow row) => string.IsNullOrWhiteSpace(row.Note) ? "" : " — " + row.Note;
    }
}
