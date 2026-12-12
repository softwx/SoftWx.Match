// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Buffers;
using System.Runtime.CompilerServices;

namespace SoftWx.Match {
    /// <summary>Computes Editex phonetic edit distance and similarity between two strings or character
    /// spans.</summary>
    /// <remarks>
    /// <para>Editex (Zobel and Dart, "Phonetic String Matching: Lessons from Information Retrieval", SIGIR
    /// 1996) is an edit distance in which changing a letter to one that can sound like it costs less than
    /// changing it to an unrelated letter. Letters are placed in these groups, which may overlap:
    /// <c>aeiouy</c>, <c>bp</c>, <c>ckq</c>, <c>dt</c>, <c>lr</c>, <c>mn</c>, <c>gj</c>, <c>fpv</c>,
    /// <c>sxz</c>, and <c>csz</c>. Replacing a letter costs <c>0</c> if the letters are the same, <c>1</c> if
    /// they share a group, and <c>2</c> otherwise. Inserting or deleting a letter costs the same as replacing
    /// the letter before it in its own string with it, except that the cost is <c>1</c> after a different
    /// <c>h</c> or <c>w</c>, which are often silent. So a doubled letter can be inserted or deleted for free.
    /// The paper leaves the cost of the first letter, which has no letter before it, undefined; as in other
    /// implementations, it costs <c>2</c> to insert or delete.</para>
    /// <para>Unlike a plain edit distance, Editex gives a graded score for spellings that sound alike, rather
    /// than placing words in phonetic buckets: <c>"smith"</c> and <c>"smyth"</c> have a distance of
    /// <c>1</c>, and <c>"zantac"</c> and <c>"xanax"</c> a distance of <c>5</c>. Because doubled letters are
    /// free, strings that differ only in doubled letters, such as <c>"allan"</c> and <c>"alan"</c>, have a
    /// distance of <c>0</c> and a similarity of <c>1.0</c>.</para>
    /// <para>Letters are compared without regard to case (<c>A</c>–<c>Z</c> are the same as
    /// <c>a</c>–<c>z</c>). Other characters are equal only to themselves and are in no group, so give it
    /// words normalized with <c>Transform.NormalizeString</c> or similar. <see langword="null"/> strings are
    /// treated the same as <c>""</c>. The distance is symmetric and is at most twice the length of the longer
    /// string. Similarity is <c>1 - (distance / (2 * max(len1, len2)))</c>, where the lengths count each run
    /// of the same letter once (<c>"llamma"</c> counts as 4): repeats are free to insert or delete, so counting
    /// them would raise the similarity of unrelated words, such as <c>"dddddd"</c> and <c>"sim"</c>, above
    /// <c>0</c>. Other implementations count every letter, so their similarities are higher for words with
    /// repeated letters; the distances are the same.</para>
    /// <para>All methods in this class are thread-safe: instances hold no mutable state, so a single instance
    /// can be shared across threads (for example, registered as a singleton). They have no steady-state heap
    /// allocations.</para>
    /// <para>Source: <see href="https://github.com/softwx/SoftWx.Match"/>.</para>
    /// </remarks>
    public class Editex : IDistance, ISimilarity {
        /// <summary>Initializes a new instance of <see cref="Editex"/>.</summary>
        public Editex() { }

        /// <summary>Computes the Editex distance between two strings.</summary>
        /// <remarks>A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns><c>0</c> if the strings are equivalent (ignoring case and doubled letters); otherwise a
        /// positive number whose magnitude increases as the difference between the strings increases.</returns>
        public double Distance(string? string1, string? string2) =>
            DistanceStatic(string1.AsSpan(), string2.AsSpan());

        /// <summary>Computes the Editex distance between two strings within a maximum distance
        /// threshold.</summary>
        /// <remarks>A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest. Fractional values are rounded
        /// down, values less than <c>0</c> are treated as <c>0</c>, and <see cref="double.NaN"/> returns
        /// <c>-1</c>.</param>
        /// <returns><c>-1</c> if the distance is greater than <paramref name="maxDistance"/> or
        /// <paramref name="maxDistance"/> is <see cref="double.NaN"/>; otherwise the distance, which is
        /// <c>0</c> if the strings are equivalent.</returns>
        public double Distance(string? string1, string? string2, double maxDistance) =>
            Distance(string1.AsSpan(), string2.AsSpan(), maxDistance);

        /// <summary>Computes the Editex similarity between two strings.</summary>
        /// <remarks>Computed as <c>1 - (distance / (2 * max(len1, len2)))</c>, with each run of the same letter
        /// counted once in the lengths (<c>1.0</c> when both are empty).
        /// A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns>The degree of similarity from <c>0</c> to <c>1.0</c>, where <c>0</c> represents
        /// a lack of any notable similarity and <c>1.0</c> represents equivalent strings.</returns>
        public double Similarity(string? string1, string? string2) =>
            Match.Similarity.Editex(string1.AsSpan(), string2.AsSpan());

        /// <summary>Computes the Editex similarity between two strings, if it meets a minimum similarity
        /// threshold.</summary>
        /// <remarks>Computed as <c>1 - (distance / (2 * max(len1, len2)))</c>, with each run of the same letter
        /// counted once in the lengths (<c>1.0</c> when both are empty).
        /// A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <param name="minSimilarity">The minimum similarity that is of interest, in the range <c>0</c> to
        /// <c>1.0</c>.</param>
        /// <returns><c>-1</c> if the similarity is lower than <paramref name="minSimilarity"/>; otherwise
        /// a number between <c>0</c> and <c>1.0</c>, where <c>0</c> represents a lack of any notable
        /// similarity and <c>1.0</c> represents equivalent strings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="minSimilarity"/> is
        /// <see cref="double.NaN"/> or outside the range <c>0</c> to <c>1.0</c>.</exception>
        public double Similarity(string? string1, string? string2, double minSimilarity) =>
            Match.Similarity.Editex(string1.AsSpan(), string2.AsSpan(), minSimilarity);

        /// <summary>Computes the Editex distance between two character spans.</summary>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns><c>0</c> if the spans are equivalent (ignoring case and doubled letters); otherwise a
        /// positive number whose magnitude increases as the difference between the spans increases.</returns>
        public double Distance(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            DistanceStatic(string1, string2);

        /// <summary>Computes the Editex distance between two character spans within a maximum distance
        /// threshold.</summary>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest. Fractional values are rounded
        /// down, values less than <c>0</c> are treated as <c>0</c>, and <see cref="double.NaN"/> returns
        /// <c>-1</c>.</param>
        /// <returns><c>-1</c> if the distance is greater than <paramref name="maxDistance"/> or
        /// <paramref name="maxDistance"/> is <see cref="double.NaN"/>; otherwise the distance, which is
        /// <c>0</c> if the spans are equivalent.</returns>
        public double Distance(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, double maxDistance) {
            if (double.IsNaN(maxDistance)) return -1;
            return DistanceStatic(string1, string2, Helpers.ClampMaxDistance(maxDistance));
        }

        /// <summary>Computes the Editex similarity between two character spans.</summary>
        /// <remarks>Computed as <c>1 - (distance / (2 * max(len1, len2)))</c>, with each run of the same letter
        /// counted once in the lengths (<c>1.0</c> when both are empty).</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns>The degree of similarity from <c>0</c> to <c>1.0</c>, where <c>0</c> represents
        /// a lack of any notable similarity and <c>1.0</c> represents equivalent spans.</returns>
        public double Similarity(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Match.Similarity.Editex(string1, string2);

        /// <summary>Computes the Editex similarity between two character spans, if it meets a minimum
        /// similarity threshold.</summary>
        /// <remarks>Computed as <c>1 - (distance / (2 * max(len1, len2)))</c>, with each run of the same letter
        /// counted once in the lengths (<c>1.0</c> when both are empty).</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <param name="minSimilarity">The minimum similarity that is of interest, in the range <c>0</c> to
        /// <c>1.0</c>.</param>
        /// <returns><c>-1</c> if the similarity is lower than <paramref name="minSimilarity"/>; otherwise
        /// a number between <c>0</c> and <c>1.0</c>, where <c>0</c> represents a lack of any notable
        /// similarity and <c>1.0</c> represents equivalent spans.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="minSimilarity"/> is
        /// <see cref="double.NaN"/> or outside the range <c>0</c> to <c>1.0</c>.</exception>
        public double Similarity(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, double minSimilarity) =>
            Match.Similarity.Editex(string1, string2, minSimilarity);

        // The group bits of each letter a-z: bit 0 aeiouy, 1 bp, 2 ckq, 3 dt, 4 lr, 5 mn, 6 gj, 7 fpv, 8 sxz,
        // 9 csz. h and w are in no group. Two different letters share a group when their bits overlap.
        private static ReadOnlySpan<ushort> LetterGroups => [
            0x001, 0x002, 0x204, 0x008, 0x001, 0x080, 0x040, 0x000, 0x001, 0x040, 0x004, 0x010, 0x020, // a-m
            0x020, 0x001, 0x082, 0x004, 0x010, 0x300, 0x008, 0x001, 0x080, 0x000, 0x100, 0x001, 0x300  // n-z
        ];

        // A character with its group bits, packed as (group bits << 16) | character, with A-Z folded to a-z.
        // Packing lets the DP compare characters and groups with one load per cell.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int Pack(char c) {
            uint letter = (uint)((c | 0x20) - 'a');
            if (letter >= 26) return c;
            return (LetterGroups[(int)letter] << 16) | (int)('a' + letter);
        }

        // The cost of replacing one packed character with another: 0 if the same, 1 if they share a group,
        // otherwise 2.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int ReplaceCost(int packed1, int packed2) =>
            packed1 == packed2 ? 0 : ((packed1 & packed2) >> 16) != 0 ? 1 : 2;

        // The cost of inserting or deleting a packed character that follows another in its own string: the
        // cost of replacing the previous character with it, but at most 1 after an h or w.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int InsertDeleteCost(int previous, int packed) {
            int cost = ReplaceCost(previous, packed);
            return (cost == 2 && (previous == 'h' || previous == 'w')) ? 1 : cost;
        }

        // An upper bound on the distance, used to normalize similarity: 2 for each run of the same character
        // (ignoring the case of A-Z) in whichever string has more runs. Repeats are free to insert or delete,
        // so counting them would let them inflate the similarity.
        internal static int MaxCost(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2) =>
            2 * Math.Max(CollapsedLength(s1), CollapsedLength(s2));

        // The number of characters in a string, counting each run of the same character (with A-Z folded to
        // a-z) once.
        internal static int CollapsedLength(ReadOnlySpan<char> s) {
            int length = 0, previous = -1;
            foreach (char c in s) {
                int folded = (uint)((c | 0x20) - 'a') < 26 ? c | 0x20 : c;
                if (folded != previous) length++;
                previous = folded;
            }
            return length;
        }

        // Per-thread buffer sizes in ints: allocated at the min, doubled up to the max; longer strings use ArrayPool.
        private const int ThreadCacheMinLength = 64;
        private const int ThreadCacheMaxLength = 4096;
        // Per-thread DP row and packed characters of s2, allocated on first use; never reentered on the
        // same thread because Distance invokes no user code.
        [ThreadStatic]
        private static int[]? tlsCosts;
        [ThreadStatic]
        private static int[]? tlsPacked;

        // Shared by the instance and static methods. Unbounded callers omit maxDistance (int.MaxValue).
        // Puts the shorter span in s2, so the DP row (one cell per character of s2) is as short as
        // possible; Editex is symmetric, so the order does not change the result.
        internal static int DistanceStatic(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, int maxDistance = int.MaxValue) {
            if (maxDistance < 0) maxDistance = 0;
            if (s1.SequenceEqual(s2)) return 0;
            if (s1.Length < s2.Length) {
                ReadOnlySpan<char> t = s1;
                s1 = s2;
                s2 = t;
            }
            int rowLength = s2.Length;
            if (rowLength <= ThreadCacheMaxLength) {
                int[]? costs = tlsCosts;
                int[]? packed = tlsPacked;
                if (costs == null || packed == null || costs.Length < rowLength) {
                    int size = ThreadCacheMinLength;
                    while (size < rowLength) size *= 2;
                    tlsCosts = costs = new int[size];
                    tlsPacked = packed = new int[size];
                }
                return Distance(s1, s2, maxDistance, costs, packed);
            }
            int[] rentedCosts = ArrayPool<int>.Shared.Rent(rowLength);
            int[] rentedPacked = ArrayPool<int>.Shared.Rent(rowLength);
            try {
                return Distance(s1, s2, maxDistance, rentedCosts, rentedPacked);
            } finally {
                ArrayPool<int>.Shared.Return(rentedPacked);
                ArrayPool<int>.Shared.Return(rentedCosts);
            }
        }

        // Zobel and Dart's recurrence, one row of the DP table at a time:
        //   edit(i, j) = min(edit(i-1, j) + d(s1[i-1], s1[i]), edit(i, j-1) + d(s2[j-1], s2[j]),
        //                    edit(i-1, j-1) + r(s1[i], s2[j]))
        // (the paper's Figure 5), where r is ReplaceCost and d is InsertDeleteCost. The paper leaves
        // d(s[0], s[1]) undefined; here the character before the first one matches nothing, so the first
        // character costs 2 to insert or delete, as in other implementations. Costs are never negative, so the
        // smallest value in a row never decreases from one row to the next: once it exceeds maxDistance, so
        // will the result. costs holds the row without column 0 (one cell per character of s2); packed holds
        // s2's packed characters, with each one's insertion cost in the bits above its group bits.
        private static int Distance(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, int maxDistance, Span<int> costs, Span<int> packed) {
            int len2 = s2.Length;
            costs = costs.Slice(0, len2);
            packed = packed.Slice(0, len2);
            int previous = -1; // matches nothing, so the first insertion costs 2
            int cost = 0;
            for (int j = 0; j < len2; j++) {
                int c2 = Pack(s2[j]);
                int insertCost = previous < 0 ? 2 : InsertDeleteCost(previous, c2);
                packed[j] = (insertCost << 26) | c2;
                costs[j] = cost += insertCost;
                previous = c2;
            }
            const int CharAndGroups = (1 << 26) - 1; // masks off the insertion cost
            previous = -1;
            // firstCost is column 0 of the current row (the cost of deleting s1's prefix). left ends as the last
            // cell of the final row, or as firstCost when s2 is empty.
            int firstCost = 0;
            int left = 0;
            for (int i = 0; i < s1.Length; i++) {
                int c1 = Pack(s1[i]);
                int deleteCost = previous < 0 ? 2 : InsertDeleteCost(previous, c1);
                previous = c1;
                int diagonal = firstCost;
                left = firstCost += deleteCost;
                int rowMin = left;
                for (int j = 0; j < packed.Length; j++) {
                    int p2 = packed[j];
                    int above = costs[j];
                    cost = diagonal + ReplaceCost(c1, p2 & CharAndGroups);
                    if (above + deleteCost < cost) cost = above + deleteCost;
                    if (left + (p2 >> 26) < cost) cost = left + (p2 >> 26);
                    costs[j] = left = cost;
                    if (cost < rowMin) rowMin = cost;
                    diagonal = above;
                }
                if (rowMin > maxDistance) return -1;
            }
            return left <= maxDistance ? left : -1;
        }
    }

    // Editex members of the static Distance class, kept here so this file can be copied on its own.
    public static partial class Distance {
        /// <inheritdoc cref="Match.Editex.Distance(string?, string?)"/>
        public static int Editex(this string? string1, string? string2) =>
            Match.Editex.DistanceStatic(string1.AsSpan(), string2.AsSpan());

        /// <summary>Computes the Editex distance between two strings within a maximum distance
        /// threshold.</summary>
        /// <remarks>A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest. Values less than <c>0</c> are
        /// treated as <c>0</c>.</param>
        /// <returns><c>-1</c> if the distance is greater than <paramref name="maxDistance"/>; otherwise the
        /// distance, which is <c>0</c> if the strings are equivalent.</returns>
        public static int Editex(this string? string1, string? string2, int maxDistance) =>
            Match.Editex.DistanceStatic(string1.AsSpan(), string2.AsSpan(), maxDistance);

        /// <inheritdoc cref="Match.Editex.Distance(ReadOnlySpan{char}, ReadOnlySpan{char})"/>
        public static int Editex(this ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Match.Editex.DistanceStatic(string1, string2);

        /// <summary>Computes the Editex distance between two character spans within a maximum distance
        /// threshold.</summary>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest. Values less than <c>0</c> are
        /// treated as <c>0</c>.</param>
        /// <returns><c>-1</c> if the distance is greater than <paramref name="maxDistance"/>; otherwise the
        /// distance, which is <c>0</c> if the spans are equivalent.</returns>
        public static int Editex(this ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, int maxDistance) =>
            Match.Editex.DistanceStatic(string1, string2, maxDistance);
    }

    // Editex members of the static Similarity class, kept here so this file can be copied on its own.
    public static partial class Similarity {
        /// <inheritdoc cref="Match.Editex.Similarity(string?, string?)"/>
        public static double Editex(string? string1, string? string2) =>
            Editex(string1.AsSpan(), string2.AsSpan());

        /// <inheritdoc cref="Match.Editex.Similarity(string?, string?, double)"/>
        public static double Editex(string? string1, string? string2, double minSimilarity) =>
            Editex(string1.AsSpan(), string2.AsSpan(), minSimilarity);

        /// <inheritdoc cref="Match.Editex.Similarity(ReadOnlySpan{char}, ReadOnlySpan{char})"/>
        public static double Editex(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Match.Editex.DistanceStatic(string1, string2).ToSimilarity(Match.Editex.MaxCost(string1, string2));

        /// <inheritdoc cref="Match.Editex.Similarity(ReadOnlySpan{char}, ReadOnlySpan{char}, double)"/>
        public static double Editex(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, double minSimilarity) {
            Helpers.ValidateMinSimilarity(minSimilarity);
            int col1 = Match.Editex.CollapsedLength(string1);
            int col2 = Match.Editex.CollapsedLength(string2);
            int maxCost = 2 * Math.Max(col1, col2);
            int maxDistance = minSimilarity.ToDistance(maxCost);
            // At most string2.Length characters of string1 can be matched or replaced, so at least
            // col1 - string2.Length runs of string1 are deleted entirely. Deleting the first character of a run
            // costs at least 1 (even after an h or w), so the distance is at least that; likewise for string2.
            if (col1 - string2.Length > maxDistance || col2 - string1.Length > maxDistance) return -1;
            return Match.Editex.DistanceStatic(string1, string2, maxDistance)
                .ToSimilarity(maxCost);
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
