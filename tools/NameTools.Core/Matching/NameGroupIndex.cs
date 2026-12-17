// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;

namespace SoftWx.Match {
    /// <summary>How a name group links two simplified keys.</summary>
    /// <param name="Similarity">The link's similarity.</param>
    /// <param name="Description">How the similarity was worked out, such as
    /// <c>wiliam → bil (Nickname 0.95)</c> or <c>bil ↔ wilaim = 0.931 (0.95 × 0.98), both in wiliam</c>.</param>
    /// <param name="Reason">Why the two keys are linked, or <see langword="null"/> when they are two members of
    /// the same group with different non-spelling reasons.</param>
    public sealed record GroupLink(double Similarity, string Description, GroupingReason? Reason = null);

    /// <summary>Gives the similarity of simplified keys linked by name groups, from a groupings file's rows.</summary>
    /// <remarks>
    /// <para>Two keys have the highest similarity of these, and links are not chained further:</para>
    /// <list type="bullet">
    /// <item>The same key: <see cref="SameKeySimilarity"/>.</item>
    /// <item>One key heads a group and the other is a member: the member's similarity.</item>
    /// <item>Both keys are members of the same group: the product of their similarities.</item>
    /// </list>
    /// </remarks>
    public sealed class NameGroupIndex {
        /// <summary>The similarity of two words with the same simplified key.</summary>
        public const double SameKeySimilarity = 1.0;

        private readonly Dictionary<string, List<GroupingRow>> _byMain = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<GroupingRow>> _byMember = new(StringComparer.Ordinal);

        /// <summary>Creates the index.</summary>
        /// <param name="rows">The groupings rows.</param>
        public NameGroupIndex(IEnumerable<GroupingRow> rows) {
            foreach (var row in rows) {
                Add(_byMain, row.Main, row);
                Add(_byMember, row.Simplified, row);
            }
        }

        /// <summary>An index with no groups.</summary>
        public static NameGroupIndex Empty { get; } = new([]);

        /// <summary>Gets every key a name group links to <paramref name="key"/> (not <paramref name="key"/>
        /// itself), with the strongest link to each.</summary>
        /// <param name="key">The simplified key.</param>
        /// <returns>The linked keys and their links.</returns>
        public Dictionary<string, GroupLink> LinksFrom(string key) {
            var links = new Dictionary<string, GroupLink>(StringComparer.Ordinal);
            void Offer(string other, double similarity, GroupingReason? reason, Func<string> describe) {
                if (other == key) return;
                if (!links.TryGetValue(other, out var existing) || similarity > existing.Similarity) {
                    links[other] = new GroupLink(similarity, describe(), reason);
                }
            }
            // The key heads groups: each member at its similarity.
            foreach (var row in Rows(_byMain, key)) {
                Offer(row.Simplified, (double)row.Similarity, row.Reason,
                    () => $"{row.Main} → {row.Simplified} ({row.Reason} {Format(row.Similarity)})");
            }
            // The key is a member: its main at its similarity, and the other members at the product.
            foreach (var mine in Rows(_byMember, key)) {
                Offer(mine.Main, (double)mine.Similarity, mine.Reason,
                    () => $"{mine.Main} → {mine.Simplified} ({mine.Reason} {Format(mine.Similarity)})");
                foreach (var other in Rows(_byMain, mine.Main)) {
                    if (other.Simplified == key) continue;
                    Offer(other.Simplified, (double)(other.Similarity * mine.Similarity),
                        CombineReasons(mine.Reason, other.Reason),
                        () => $"{other.Simplified} ↔ {key} = {Format(other.Similarity * mine.Similarity)} "
                            + $"({Format(other.Similarity)} × {Format(mine.Similarity)}), both in {mine.Main}");
                }
            }
            return links;
        }

        // Returns the single reason that describes a member-to-member link, or null when the two sides have
        // different non-spelling reasons (such as a nickname and a cultural form).
        private static GroupingReason? CombineReasons(GroupingReason a, GroupingReason b) =>
            a == b ? a
            : a == GroupingReason.Spelling ? b
            : b == GroupingReason.Spelling ? a
            : null;

        /// <summary>Gets how a name group links two keys.</summary>
        /// <param name="key1">One simplified key.</param>
        /// <param name="key2">The other simplified key.</param>
        /// <returns>The strongest link, or <see langword="null"/> if no group links them (or they are the same key).</returns>
        public GroupLink? Link(string key1, string key2) => LinksFrom(key1).GetValueOrDefault(key2);

        private static List<GroupingRow> Rows(Dictionary<string, List<GroupingRow>> index, string key) =>
            index.TryGetValue(key, out var rows) ? rows : [];

        private static void Add(Dictionary<string, List<GroupingRow>> index, string key, GroupingRow row) {
            if (!index.TryGetValue(key, out var rows)) index[key] = rows = [];
            rows.Add(row);
        }

        private static string Format(decimal value) => value.ToString("0.00##", CultureInfo.InvariantCulture);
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
