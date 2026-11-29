// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Runtime.CompilerServices;
#if NET8_0_OR_GREATER
using CharSpan = System.ReadOnlySpan<char>;
using IntSpan = System.Span<int>;
#endif

namespace SoftWx.Match {
    /// <summary>
    /// Class providing optimized methods for computing Damerau-Levenshtein Optimal String
    /// Alignment (OSA) comparisons between two strings.
    /// </summary>
    /// <remarks>
    /// Copyright © 2015-2026 Steve Hatchett
    /// The inspiration for creating highly optimized edit distance functions was
    /// from Sten Hjelmqvist's "Fast, memory efficient" algorithm, described at
    /// https://www.codeproject.com/Articles/13525/Fast-memory-efficient-Levenshtein-algorithm
    /// The Damerau-Levenshtein algorithm is basically the Levenshtein algorithm with a
    /// modification that considers transposition of two adjacent characters as a single edit.
    /// The optimized algorithm was described in detail in my post at
    /// https://blog.softwx.net/2015/01/optimizing-damerau-levenshtein_15.html
    /// Also see https://en.wikipedia.org/wiki/Damerau%E2%80%93Levenshtein_distance
    /// Note that this implementation of Damerau-Levenshtein is the simpler and faster optimal
    /// string alignment (aka restricted edit) distance that differs slightly from the classic
    /// algorithm by imposing the restriction that no substring is edited more than once. So,
    /// for example, "CA" to "ABC" has an edit distance of 2 by a complete application of
    /// Damerau-Levenshtein (transpose CA to AC, then insert B), but has a distance of 3 by the
    /// method implemented here, which uses the optimal string alignment algorithm. This means
    /// that this algorithm is not a true metric since it does not uphold the triangle inequality.
    /// In real use though, this OSA version is often desired since it is faster and the cases
    /// where it differs from unrestricted Damerau-Levenshtein are rare in practice.
    /// The methods in this class are threadsafe: instances hold no state, so a single instance
    /// can be shared across threads (for example, registered as a singleton).</remarks>
    public class DamerauOSA : IDistance, ISimilarity {
        /// <summary>Create a new instance of DamerauOSA.</summary>
        public DamerauOSA() { }

        /// <summary>Create a new instance of DamerauOSA using the specified expected
        /// maximum string length that will be encountered.</summary>
        /// <remarks>The value no longer affects behavior or memory use (instances share the
        /// static methods' scratch buffers); this constructor is retained for compatibility.</remarks>
        /// <param name="expectedMaxStringLength">The expected maximum length of strings that will
        /// be passed to the edit distance functions.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when expectedMaxStringLength is negative.</exception>
        public DamerauOSA(int expectedMaxStringLength) {
            if (expectedMaxStringLength < 0) {
                throw new ArgumentOutOfRangeException(nameof(expectedMaxStringLength), expectedMaxStringLength, "expectedMaxStringLength must be non-negative.");
            }
        }

        /// <summary>Compute and return the Damerau-Levenshtein optimal string
        /// alignment edit distance between two strings.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns>0 if the strings are equivalent, otherwise a positive number whose
        /// magnitude increases as difference between the strings increases.</returns>
        public double Distance(string? string1, string? string2) =>
            DistanceStatic(string1.AsSpan(), string2.AsSpan());

        /// <summary>Compute and return the Damerau-Levenshtein optimal string
        /// alignment edit distance between two strings.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest.</param>
        /// <returns>-1 if the distance is greater than the maxDistance, 0 if the strings
        /// are equivalent, otherwise a positive number whose magnitude increases as
        /// difference between the strings increases.</returns>
        public double Distance(string? string1, string? string2, double maxDistance) {
            if (double.IsNaN(maxDistance)) return -1;
            // Preserves v3 behavior: with a negative maxDistance, null vs "" returns -1 (but null vs null and "" vs "" return 0).
            if (maxDistance < 0 && Helpers.ExactlyOneNull(string1, string2)) return -1;
            return DistanceStatic(string1.AsSpan(), string2.AsSpan(), Helpers.ClampMaxDistance(maxDistance));
        }

        /// <summary>Return Damerau-Levenshtein optimal string alignment similarity
        /// between two strings (1 - (damerau distance / len of longer string)).</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns>The degree of similarity 0 to 1.0, where 0 represents a lack of any
        /// notable similarity, and 1 represents equivalent strings.</returns>
        public double Similarity(string? string1, string? string2) {
            if (Helpers.ExactlyOneNull(string1, string2)) return 0;
            CharSpan s1 = string1.AsSpan(), s2 = string2.AsSpan();
            return DistanceStatic(s1, s2).ToSimilarity(Math.Max(s1.Length, s2.Length));
        }

        /// <summary>Return Damerau-Levenshtein optimal string alignment similarity
        /// between two strings (1 - (damerau distance / len of longer string)).</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <param name="minSimilarity">The minimum similarity that is of interest.</param>
        /// <returns>The degree of similarity 0 to 1.0, where -1 represents a similarity
        /// lower than minSimilarity, otherwise, a number between 0 and 1.0 where 0
        /// represents a lack of any notable similarity, and 1 represents equivalent
        /// strings.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when minSimilarity is NaN or outside the range 0 to 1.0.</exception>
        public double Similarity(string? string1, string? string2, double minSimilarity) {
            Helpers.ValidateMinSimilarity(minSimilarity);
            if (Helpers.ExactlyOneNull(string1, string2)) return (minSimilarity == 0) ? 0 : -1;
            CharSpan s1 = string1.AsSpan(), s2 = string2.AsSpan();
            int maxLen = Math.Max(s1.Length, s2.Length);
            return DistanceStatic(s1, s2, minSimilarity.ToDistance(maxLen)).ToSimilarity(maxLen);
        }

#if NET8_0_OR_GREATER
        /// <summary>Compute and return the Damerau-Levenshtein optimal string
        /// alignment edit distance between two character spans.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns>0 if the spans are equivalent, otherwise a positive number whose
        /// magnitude increases as difference between the spans increases.</returns>
        public double Distance(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            DistanceStatic(string1, string2);

        /// <summary>Compute and return the Damerau-Levenshtein optimal string
        /// alignment edit distance between two character spans.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest.</param>
        /// <returns>-1 if the distance is greater than the maxDistance, 0 if the spans
        /// are equivalent, otherwise a positive number whose magnitude increases as
        /// difference between the spans increases.</returns>
        public double Distance(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, double maxDistance) {
            if (double.IsNaN(maxDistance)) return -1;
            return DistanceStatic(string1, string2, Helpers.ClampMaxDistance(maxDistance));
        }

        /// <summary>Return Damerau-Levenshtein optimal string alignment similarity
        /// between two character spans (1 - (damerau distance / len of longer span)).</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns>The degree of similarity 0 to 1.0, where 0 represents a lack of any
        /// notable similarity, and 1 represents equivalent spans.</returns>
        public double Similarity(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            DistanceStatic(string1, string2).ToSimilarity(Math.Max(string1.Length, string2.Length));

        /// <summary>Return Damerau-Levenshtein optimal string alignment similarity
        /// between two character spans (1 - (damerau distance / len of longer span)).</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <param name="minSimilarity">The minimum similarity that is of interest.</param>
        /// <returns>The degree of similarity 0 to 1.0, where -1 represents a similarity
        /// lower than minSimilarity, otherwise, a number between 0 and 1.0 where 0
        /// represents a lack of any notable similarity, and 1 represents equivalent
        /// spans.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when minSimilarity is NaN or outside the range 0 to 1.0.</exception>
        public double Similarity(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, double minSimilarity) {
            Helpers.ValidateMinSimilarity(minSimilarity);
            int maxLen = Math.Max(string1.Length, string2.Length);
            return DistanceStatic(string1, string2, minSimilarity.ToDistance(maxLen))
                .ToSimilarity(maxLen);
        }
#endif

        // CharSpan / IntSpan resolve to System.ReadOnlySpan<char> / System.Span<int> on .NET 8+
        // and to lightweight internal shims on netstandard2.0 (see SpanShim.cs).

        // Shared by the instance and static methods. Unbounded callers omit maxDistance (int.MaxValue).
        // After the fast paths, maxDistance is capped at s2.Length, where the banded DP covers every cell
        // and computes the exact unbounded distance.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static int DistanceStatic(CharSpan s1, CharSpan s2, int maxDistance = int.MaxValue) {
            if (Helpers.TryFastDistance(ref s1, ref s2, maxDistance, allowTransposition: true, out int distance)) return distance;
            return DistanceCore(s1, s2, Math.Min(maxDistance, s2.Length));
        }

        private const int ThreadCacheMinLength = 512;
        private const int ThreadCacheMaxLength = 4096;
        [ThreadStatic]
        private static int[]? tlsCosts;
        [ThreadStatic]
        private static int[]? tlsPrevCosts;

        // Threadsafe buffer acquisition: two per-thread row buffers, allocated on first use at 512 ints
        // each (4 KB total), doubling as needed up to 4096 ints each (32 KB total). Longer strings rent
        // from ArrayPool on .NET 8+, or use transient arrays on netstandard2.0. The rows are separate
        // arrays, never adjacent slices of one: rows exactly a multiple of 4 KB apart (e.g. back-to-back
        // 1024-int rows) can cause CPU store-to-load aliasing stalls, and each array's object header
        // keeps separately allocated rows off that spacing.
        private static int DistanceCore(CharSpan s1, CharSpan s2, int maxDistance) {
            int len2 = s2.Length;
            if (len2 <= ThreadCacheMaxLength) {
                int[]? cached = tlsCosts;
                int[]? prevCached = tlsPrevCosts;
                if (cached == null || prevCached == null || cached.Length < len2) {
                    int size = ThreadCacheMinLength;
                    while (size < len2) size *= 2;
                    tlsCosts = cached = new int[size];
                    tlsPrevCosts = prevCached = new int[size];
                }
                return Distance(s1, s2, maxDistance, cached, prevCached);
            }
#if NET8_0_OR_GREATER
            int[] rented = System.Buffers.ArrayPool<int>.Shared.Rent(len2);
            int[] prevRented = System.Buffers.ArrayPool<int>.Shared.Rent(len2);
            try {
                return Distance(s1, s2, maxDistance, rented, prevRented);
            } finally {
                System.Buffers.ArrayPool<int>.Shared.Return(prevRented);
                System.Buffers.ArrayPool<int>.Shared.Return(rented);
            }
#else
            return Distance(s1, s2, maxDistance, new int[len2], new int[len2]);
#endif
        }

        // Core Damerau-Levenshtein OSA DP algorithm (expects s1.Length <= s2.Length, s2.Length >= maxDistance,
        // s2.Length - s1.Length <= maxDistance, and both scratch buffers of length at least s2.Length).
        // Passing maxDistance == s2.Length computes the exact unbounded distance: the band then spans
        // the whole row, every cell is initialized upfront, and the early exit can never trigger.
        // Uses two rolling 1D row buffers (O(len2) space) instead of a full 2D matrix; prevChar1Costs
        // holds the prior row's diagonals needed for adjacent-character transposition checks.
        private static int Distance(CharSpan s1, CharSpan s2, int maxDistance, IntSpan char1Costs, IntSpan prevChar1Costs) {
            int len1 = s1.Length;
            int len2 = s2.Length;
#if DEBUG
            if (len2 < maxDistance) throw new ArgumentException("len2 must be >= maxDistance", nameof(maxDistance));
            if (len2 - len1 > maxDistance) throw new ArgumentException("len2 - len1 must be <= maxDistance", nameof(maxDistance));
#endif
            // Slice both row buffers to exact len2 so bounds align with s2.
            char1Costs = char1Costs.Slice(0, len2);
            prevChar1Costs = prevChar1Costs.Slice(0, len2);

            // Initialize only the first maxDistance cells upfront; each newly entering cell at jEnd is
            // lazily initialized per row below, keeping early-exit rejection O(maxDistance^2) instead of O(len2).
            // prevChar1Costs[jEnd - 1] is written on this row before being read as thisTransCost on the next row.
            for (int j = 0; j < maxDistance;) char1Costs[j] = ++j;
            int lenDiff = len2 - len1;
            int jStartOffset = maxDistance - lenDiff;
            int jStart = 0;
            int jEnd = maxDistance;
            char char1 = default;
            int currentCost = 0;
            for (int i = 0; i < len1; ++i) {
                char prevChar1 = char1;
                char1 = s1[i];
                char char2 = default;
                int leftCharCost = i;
                int aboveCharCost = i;
                int nextTransCost = 0;
                // Only compute cells within the diagonal band [jStart, jEnd) that can still yield distance <= maxDistance.
                jStart += (i > jStartOffset) ? 1 : 0;
                if (jEnd < len2) char1Costs[jEnd++] = maxDistance + 1;
                // Slicing the band so j runs from 0 lets RyuJIT widen j and strength-reduce the loop
                // (one shared offset, count down to zero), matching a plain 0..Length loop.
                // (j != jFirst) skips transposition at the band's first cell even when jStart > 0. That cell's prevChar2 and thisTransCost are not real values there, and any
                // path through the band's left edge needs maxDistance more edits, so it cannot affect a result.
                // The .NET Framework JIT is faster indexing the unsliced rows with absolute j.
#if NET8_0_OR_GREATER
                CharSpan s2Band = s2.Slice(jStart, jEnd - jStart);
                IntSpan costBand = char1Costs.Slice(jStart, jEnd - jStart);
                IntSpan prevCostBand = prevChar1Costs.Slice(jStart, jEnd - jStart);
                const int jFirst = 0;
                for (int j = 0; j < s2Band.Length; ++j) {
#else
                CharSpan s2Band = s2;
                IntSpan costBand = char1Costs;
                IntSpan prevCostBand = prevChar1Costs;
                int jFirst = jStart;
                for (int j = jStart; j < jEnd; ++j) {
#endif
                    int thisTransCost = nextTransCost;
                    nextTransCost = prevCostBand[j];
                    prevCostBand[j] = currentCost = leftCharCost; // cost on diagonal (substitution)
                    leftCharCost = costBand[j]; // left now equals current cost (which will be diagonal at next iteration)
                    char prevChar2 = char2;
                    char2 = s2Band[j];
                    if (char1 != char2) {
                        // substitution if neither of two conditions below
                        if (aboveCharCost < currentCost) currentCost = aboveCharCost; // deletion
                        if (leftCharCost < currentCost) currentCost = leftCharCost;   // insertion
                        ++currentCost;
                        if ((i != 0) && (j != jFirst)
                            && (char1 == prevChar2)
                            && (prevChar1 == char2)
                            && (thisTransCost + 1 < currentCost)) {
                            currentCost = thisTransCost + 1; // transposition
                        }
                    }
                    costBand[j] = aboveCharCost = currentCost;
                }
                // Values along any diagonal are monotonically non-decreasing; if the target diagonal
                // cell already exceeds maxDistance, the final distance must also exceed maxDistance.
                if (char1Costs[i + lenDiff] > maxDistance) return -1;
            }
            return currentCost;
        }
    }

    public static partial class Distance {
        /// <summary>Compute and return the Damerau-Levenshtein optimal string
        /// alignment edit distance between two strings.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns>0 if the strings are equivalent, otherwise a positive number whose
        /// magnitude increases as difference between the strings increases.</returns>
        public static int DamerauOSA(this string? string1, string? string2) =>
            Match.DamerauOSA.DistanceStatic(string1.AsSpan(), string2.AsSpan());

        /// <summary>Compute and return the Damerau-Levenshtein optimal string
        /// alignment edit distance between two strings.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest.</param>
        /// <returns>-1 if the distance is greater than the maxDistance, 0 if the strings
        /// are equivalent, otherwise a positive number whose magnitude increases as
        /// difference between the strings increases.</returns>
        public static int DamerauOSA(this string? string1, string? string2, int maxDistance) {
            // Preserves v3 behavior: with a negative maxDistance, null vs "" returns -1 (but null vs null and "" vs "" return 0).
            if (maxDistance < 0 && Helpers.ExactlyOneNull(string1, string2)) return -1;
            return Match.DamerauOSA.DistanceStatic(string1.AsSpan(), string2.AsSpan(), maxDistance);
        }

#if NET8_0_OR_GREATER
        /// <summary>Compute and return the Damerau-Levenshtein optimal string
        /// alignment edit distance between two character spans.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns>0 if the spans are equivalent, otherwise a positive number whose
        /// magnitude increases as difference between the spans increases.</returns>
        public static int DamerauOSA(this ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Match.DamerauOSA.DistanceStatic(string1, string2);

        /// <summary>Compute and return the Damerau-Levenshtein optimal string
        /// alignment edit distance between two character spans.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest.</param>
        /// <returns>-1 if the distance is greater than the maxDistance, 0 if the spans
        /// are equivalent, otherwise a positive number whose magnitude increases as
        /// difference between the spans increases.</returns>
        public static int DamerauOSA(this ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, int maxDistance) =>
            Match.DamerauOSA.DistanceStatic(string1, string2, maxDistance);
#endif
    }

    public static partial class Similarity {
        /// <summary>Return Damerau-Levenshtein optimal string alignment similarity
        /// between two strings (1 - (damerau distance / len of longer string)).</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns>The degree of similarity 0 to 1.0, where 0 represents a lack of any
        /// notable similarity, and 1 represents equivalent strings.</returns>
        public static double DamerauOSA(string? string1, string? string2) {
            if (Helpers.ExactlyOneNull(string1, string2)) return 0;
            CharSpan s1 = string1.AsSpan(), s2 = string2.AsSpan();
            return Match.DamerauOSA.DistanceStatic(s1, s2).ToSimilarity(Math.Max(s1.Length, s2.Length));
        }

        /// <summary>Return Damerau-Levenshtein optimal string alignment similarity
        /// between two strings (1 - (damerau distance / len of longer string)).</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <param name="minSimilarity">The minimum similarity that is of interest.</param>
        /// <returns>The degree of similarity 0 to 1.0, where -1 represents a similarity
        /// lower than minSimilarity, otherwise, a number between 0 and 1.0 where 0
        /// represents a lack of any notable similarity, and 1 represents equivalent
        /// strings.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when minSimilarity is NaN or outside the range 0 to 1.0.</exception>
        public static double DamerauOSA(string? string1, string? string2, double minSimilarity) {
            Helpers.ValidateMinSimilarity(minSimilarity);
            if (Helpers.ExactlyOneNull(string1, string2)) return (minSimilarity == 0) ? 0 : -1;
            CharSpan s1 = string1.AsSpan(), s2 = string2.AsSpan();
            int maxLen = Math.Max(s1.Length, s2.Length);
            return Match.DamerauOSA.DistanceStatic(s1, s2, minSimilarity.ToDistance(maxLen)).ToSimilarity(maxLen);
        }

#if NET8_0_OR_GREATER
        /// <summary>Return Damerau-Levenshtein optimal string alignment similarity
        /// between two character spans (1 - (damerau distance / len of longer span)).</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns>The degree of similarity 0 to 1.0, where 0 represents a lack of any
        /// notable similarity, and 1 represents equivalent spans.</returns>
        public static double DamerauOSA(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Match.DamerauOSA.DistanceStatic(string1, string2)
                .ToSimilarity(Math.Max(string1.Length, string2.Length));

        /// <summary>Return Damerau-Levenshtein optimal string alignment similarity
        /// between two character spans (1 - (damerau distance / len of longer span)).</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <param name="minSimilarity">The minimum similarity that is of interest.</param>
        /// <returns>The degree of similarity 0 to 1.0, where -1 represents a similarity
        /// lower than minSimilarity, otherwise, a number between 0 and 1.0 where 0
        /// represents a lack of any notable similarity, and 1 represents equivalent
        /// spans.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when minSimilarity is NaN or outside the range 0 to 1.0.</exception>
        public static double DamerauOSA(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, double minSimilarity) {
            Helpers.ValidateMinSimilarity(minSimilarity);
            int maxLen = Math.Max(string1.Length, string2.Length);
            return Match.DamerauOSA.DistanceStatic(string1, string2, minSimilarity.ToDistance(maxLen))
                .ToSimilarity(maxLen);
        }
#endif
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
