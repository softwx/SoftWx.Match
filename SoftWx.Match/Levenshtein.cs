// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Buffers;
using System.Runtime.CompilerServices;

namespace SoftWx.Match {
    /// <summary>Computes Levenshtein edit distance and similarity between two strings or character
    /// spans.</summary>
    /// <remarks>
    /// <para>The Levenshtein algorithm computes the edit distance between two strings or character spans—the
    /// minimum number of single-character insertion, deletion, and substitution edits required to transform
    /// one into the other. This value is greater than or equal to <c>0</c>, where <c>0</c> indicates
    /// identical inputs. Comparisons are ordinal over UTF-16 code units and case-sensitive (for example,
    /// <c>"Fred"</c> and <c>"fred"</c> have a distance of <c>1</c>), and <see langword="null"/> strings are
    /// treated the same as <c>""</c>.</para>
    /// <para>The inspiration for creating highly optimized edit distance functions came from Sten Hjelmqvist's
    /// "Fast, memory efficient" algorithm, described at
    /// <see href="https://www.codeproject.com/Articles/13525/Fast-memory-efficient-Levenshtein-algorithm"/>.
    /// The optimized algorithm is described in detail at
    /// <see href="https://blog.softwx.net/2014/12/optimizing-levenshtein-algorithm-in-c.html"/>.
    /// Also see <see href="https://en.wikipedia.org/wiki/Levenshtein_distance"/> for general information.</para>
    /// <para>All methods in this class are thread-safe: instances hold no mutable state, so a single instance
    /// can be shared across threads (for example, registered as a singleton).</para>
    /// <para>Source: <see href="https://github.com/softwx/SoftWx.Match"/>.</para>
    /// </remarks>
    public class Levenshtein : IDistance, ISimilarity {
        /// <summary>Initializes a new instance of <see cref="Levenshtein"/>.</summary>
        public Levenshtein() { }

        /// <summary>Initializes a new instance of <see cref="Levenshtein"/> with the specified expected
        /// maximum string length.</summary>
        /// <remarks>The value no longer affects behavior or memory use (instances share the
        /// static methods' scratch buffers); this constructor is retained for compatibility.</remarks>
        /// <param name="expectedMaxStringLength">The expected maximum length of strings that will
        /// be passed to the Levenshtein methods.</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="expectedMaxStringLength"/> is
        /// negative.</exception>
        public Levenshtein(int expectedMaxStringLength) {
            if (expectedMaxStringLength < 0) {
                throw new ArgumentOutOfRangeException(nameof(expectedMaxStringLength), expectedMaxStringLength, "expectedMaxStringLength must be non-negative.");
            }
        }

        /// <summary>Computes the Levenshtein edit distance between two strings.</summary>
        /// <remarks>A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns><c>0</c> if the strings are equivalent; otherwise a positive number whose
        /// magnitude increases as the difference between the strings increases.</returns>
        public double Distance(string? string1, string? string2) =>
            DistanceStatic(string1.AsSpan(), string2.AsSpan());

        /// <summary>Computes the Levenshtein edit distance between two strings within a maximum distance
        /// threshold.</summary>
        /// <remarks>A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest. Values less than <c>1</c>
        /// are treated as <c>0</c> (returns <c>0</c> if the strings are equal; otherwise <c>-1</c>),
        /// and <see cref="double.NaN"/> returns <c>-1</c>.</param>
        /// <returns><c>-1</c> if the distance is greater than <paramref name="maxDistance"/> or
        /// <paramref name="maxDistance"/> is <see cref="double.NaN"/>, <c>0</c> if the strings are
        /// equivalent, or a positive number whose magnitude increases as the difference between the
        /// strings increases.</returns>
        public double Distance(string? string1, string? string2, double maxDistance) =>
            Distance(string1.AsSpan(), string2.AsSpan(), maxDistance);

        /// <summary>Computes the Levenshtein similarity between two strings.</summary>
        /// <remarks>Computed as <c>1 - (distance / max(len1, len2))</c> (<c>1.0</c> when both are empty).
        /// A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns>The degree of similarity from <c>0</c> to <c>1.0</c>, where <c>0</c> represents
        /// a lack of any notable similarity and <c>1.0</c> represents equivalent strings.</returns>
        public double Similarity(string? string1, string? string2) =>
            Match.Similarity.Levenshtein(string1.AsSpan(), string2.AsSpan());

        /// <summary>Computes the Levenshtein similarity between two strings, if it meets a minimum similarity
        /// threshold.</summary>
        /// <remarks>Computed as <c>1 - (distance / max(len1, len2))</c> (<c>1.0</c> when both are empty).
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
            Match.Similarity.Levenshtein(string1.AsSpan(), string2.AsSpan(), minSimilarity);

        /// <summary>Computes the Levenshtein edit distance between two character spans.</summary>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns><c>0</c> if the spans are equivalent; otherwise a positive number whose
        /// magnitude increases as the difference between the spans increases.</returns>
        public double Distance(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            DistanceStatic(string1, string2);

        /// <summary>Computes the Levenshtein edit distance between two character spans within a maximum
        /// distance threshold.</summary>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest. Values less than <c>1</c>
        /// are treated as <c>0</c> (returns <c>0</c> if the spans are equal; otherwise <c>-1</c>),
        /// and <see cref="double.NaN"/> returns <c>-1</c>.</param>
        /// <returns><c>-1</c> if the distance is greater than <paramref name="maxDistance"/> or
        /// <paramref name="maxDistance"/> is <see cref="double.NaN"/>, <c>0</c> if the spans are
        /// equivalent, or a positive number whose magnitude increases as the difference between the
        /// spans increases.</returns>
        public double Distance(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, double maxDistance) {
            if (double.IsNaN(maxDistance)) return -1;
            return DistanceStatic(string1, string2, Helpers.ClampMaxDistance(maxDistance));
        }

        /// <summary>Computes the Levenshtein similarity between two character spans.</summary>
        /// <remarks>Computed as <c>1 - (distance / max(len1, len2))</c> (<c>1.0</c> when both are
        /// empty).</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns>The degree of similarity from <c>0</c> to <c>1.0</c>, where <c>0</c> represents
        /// a lack of any notable similarity and <c>1.0</c> represents equivalent spans.</returns>
        public double Similarity(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Match.Similarity.Levenshtein(string1, string2);

        /// <summary>Computes the Levenshtein similarity between two character spans, if it meets a minimum
        /// similarity threshold.</summary>
        /// <remarks>Computed as <c>1 - (distance / max(len1, len2))</c> (<c>1.0</c> when both are
        /// empty).</remarks>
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
            Match.Similarity.Levenshtein(string1, string2, minSimilarity);

        // Shared by the instance and static methods. Unbounded callers omit maxDistance (int.MaxValue).
        // After the fast paths, maxDistance is capped at s2.Length, where the banded DP covers every cell
        // and computes the exact unbounded distance.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static int DistanceStatic(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, int maxDistance = int.MaxValue) {
            if (Helpers.TryFastDistance(ref s1, ref s2, maxDistance, allowTransposition: false, out int distance)) return distance;
            return DistanceCore(s1, s2, Math.Min(maxDistance, s2.Length));
        }

        // Per-thread row buffer size in ints: allocated at the min, doubled up to the max; longer strings use ArrayPool.
        private const int ThreadCacheMinLength = 512;
        private const int ThreadCacheMaxLength = 4096;
        // Per-thread DP row: the edit cost of each s2 prefix against the s1 chars processed so far.
        [ThreadStatic]
        private static int[]? tlsChar1Costs;

        // Threadsafe buffer acquisition: a per-thread scratch buffer allocated on first use at 512 ints
        // (2 KB), doubling as needed up to 4096 ints (16 KB). Longer strings rent from ArrayPool.
        private static int DistanceCore(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, int maxDistance) {
            int len2 = s2.Length;
            if (len2 <= ThreadCacheMaxLength) {
                int[]? cached = tlsChar1Costs;
                if (cached == null || cached.Length < len2) {
                    int size = ThreadCacheMinLength;
                    while (size < len2) size *= 2;
                    tlsChar1Costs = cached = new int[size];
                }
                return Distance(s1, s2, maxDistance, cached);
            }
            int[] rented = ArrayPool<int>.Shared.Rent(s2.Length);
            try {
                return Distance(s1, s2, maxDistance, rented);
            } finally {
                ArrayPool<int>.Shared.Return(rented);
            }
        }

        // Core Levenshtein DP algorithm (expects s1.Length <= s2.Length, s2.Length >= maxDistance,
        // s2.Length - s1.Length <= maxDistance, and char1Costs.Length >= s2.Length).
        // Passing maxDistance == s2.Length computes the exact unbounded distance: the band then spans
        // the whole row, every cell is initialized upfront, and the early exit can never trigger.
        // Uses a single 1D row buffer (O(len2) space) instead of a full 2D matrix; leftCharCost/aboveCharCost
        // carry the diagonal and previous-column values in registers.
        private static int Distance(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, int maxDistance, Span<int> char1Costs) {
            int len1 = s1.Length;
            int len2 = s2.Length;
#if DEBUG
            if (len2 < maxDistance) throw new ArgumentException("len2 must be >= maxDistance", nameof(maxDistance));
            if (len2 - len1 > maxDistance) throw new ArgumentException("len2 - len1 must be <= maxDistance", nameof(maxDistance));
#endif
            // Slice buffer to exact len2 so bounds align with s2.
            char1Costs = char1Costs.Slice(0, len2);

            // Initialize only the first maxDistance cells upfront; remaining cells entering the band are
            // lazily initialized one per row below, keeping early-exit rejection O(maxDistance^2) instead of O(len2).
            for (int j = 0; j < maxDistance;) char1Costs[j] = ++j;
            int lenDiff = len2 - len1;
            int jStartOffset = maxDistance - lenDiff;
            int jStart = 0;
            int jEnd = maxDistance;
            int currentCost = 0;
            for (int i = 0; i < len1; ++i) {
                char char1 = s1[i];
                int leftCharCost = i;
                int aboveCharCost = i;
                // Only compute cells within the diagonal band [jStart, jEnd) that can still yield distance <= maxDistance.
                jStart += (i > jStartOffset) ? 1 : 0;
                if (jEnd < len2) char1Costs[jEnd++] = maxDistance + 1;
                // Slicing the band so j runs from 0 lets RyuJIT widen j and strength-reduce the loop
                // (one shared offset, count down to zero), matching a plain 0..Length loop.
                int bandLen = jEnd - jStart;
                ReadOnlySpan<char> s2Band = s2.Slice(jStart, bandLen);
                Span<int> costBand = char1Costs.Slice(jStart, bandLen);
                for (int j = 0; j < s2Band.Length; ++j) {
                    currentCost = leftCharCost; // cost on diagonal (substitution)
                    leftCharCost = costBand[j];
                    if (s2Band[j] != char1) {
                        // substitution if neither of two conditions below
                        if (aboveCharCost < currentCost) currentCost = aboveCharCost; // deletion
                        if (leftCharCost < currentCost) currentCost = leftCharCost; // insertion
                        ++currentCost;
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

    // Levenshtein members of the static Distance class, kept here so this file can be copied on its own.
    public static partial class Distance {
        /// <inheritdoc cref="Match.Levenshtein.Distance(string?, string?)"/>
        public static int Levenshtein(this string? string1, string? string2) =>
            Match.Levenshtein.DistanceStatic(string1.AsSpan(), string2.AsSpan());

        /// <summary>Computes the Levenshtein edit distance between two strings within a maximum distance
        /// threshold.</summary>
        /// <remarks>A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest. Values less than <c>1</c>
        /// are treated as <c>0</c> (returns <c>0</c> if the strings are equal; otherwise <c>-1</c>).</param>
        /// <returns><c>-1</c> if the distance is greater than <paramref name="maxDistance"/>, <c>0</c>
        /// if the strings are equivalent, or a positive integer whose magnitude increases as the
        /// difference between the strings increases.</returns>
        public static int Levenshtein(this string? string1, string? string2, int maxDistance) =>
            Match.Levenshtein.DistanceStatic(string1.AsSpan(), string2.AsSpan(), maxDistance);

        /// <inheritdoc cref="Match.Levenshtein.Distance(ReadOnlySpan{char}, ReadOnlySpan{char})"/>
        public static int Levenshtein(this ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Match.Levenshtein.DistanceStatic(string1, string2);

        /// <summary>Computes the Levenshtein edit distance between two character spans within a maximum
        /// distance threshold.</summary>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest. Values less than <c>1</c>
        /// are treated as <c>0</c> (returns <c>0</c> if the spans are equal; otherwise <c>-1</c>).</param>
        /// <returns><c>-1</c> if the distance is greater than <paramref name="maxDistance"/>, <c>0</c>
        /// if the spans are equivalent, or a positive integer whose magnitude increases as the
        /// difference between the spans increases.</returns>
        public static int Levenshtein(this ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, int maxDistance) =>
            Match.Levenshtein.DistanceStatic(string1, string2, maxDistance);
    }

    // Levenshtein members of the static Similarity class, kept here so this file can be copied on its own.
    public static partial class Similarity {
        /// <inheritdoc cref="Match.Levenshtein.Similarity(string?, string?)"/>
        public static double Levenshtein(string? string1, string? string2) =>
            Levenshtein(string1.AsSpan(), string2.AsSpan());

        /// <inheritdoc cref="Match.Levenshtein.Similarity(string?, string?, double)"/>
        public static double Levenshtein(string? string1, string? string2, double minSimilarity) =>
            Levenshtein(string1.AsSpan(), string2.AsSpan(), minSimilarity);

        /// <inheritdoc cref="Match.Levenshtein.Similarity(ReadOnlySpan{char}, ReadOnlySpan{char})"/>
        public static double Levenshtein(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Match.Levenshtein.DistanceStatic(string1, string2)
                .ToSimilarity(Math.Max(string1.Length, string2.Length));

        /// <inheritdoc cref="Match.Levenshtein.Similarity(ReadOnlySpan{char}, ReadOnlySpan{char}, double)"/>
        public static double Levenshtein(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, double minSimilarity) {
            Helpers.ValidateMinSimilarity(minSimilarity);
            int maxLen = Math.Max(string1.Length, string2.Length);
            return Match.Levenshtein.DistanceStatic(string1, string2, minSimilarity.ToDistance(maxLen))
                .ToSimilarity(maxLen);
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
