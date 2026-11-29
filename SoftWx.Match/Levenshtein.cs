// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Buffers;
using System.Runtime.CompilerServices;

namespace SoftWx.Match {
    /// <summary>
    /// Class providing optimized methods for computing Levenshtein comparisons between two strings.
    /// </summary>
    /// <remarks>
    /// Copyright © 2015-2026 Steve Hatchett
    /// The inspiration for creating highly optimized edit distance functions was
    /// from Sten Hjelmqvist's "Fast, memory efficient" algorithm, described at
    /// https://www.codeproject.com/Articles/13525/Fast-memory-efficient-Levenshtein-algorithm
    /// The Levenshtein algorithm computes the edit distance metric between two strings, i.e.
    /// the number of insertion, deletion, and substitution edits required to transform one
    /// string to the other. This value will be >= 0, where 0 indicates identical strings.
    /// Comparisons are case sensitive, so for example, "Fred" and "fred" will have a
    /// distance of 1. The optimized algorithm was described in detail in my post at
    /// https://blog.softwx.net/2014/12/optimizing-levenshtein-algorithm-in-c.html
    /// Also see https://en.wikipedia.org/wiki/Levenshtein_distance for general information.
    /// The methods in this class are threadsafe: instances hold no state, so a single instance
    /// can be shared across threads (for example, registered as a singleton).</remarks>
    public class Levenshtein : IDistance, ISimilarity {
        /// <summary>Create a new instance of Levenshtein.</summary>
        public Levenshtein() { }

        /// <summary>Create a new instance of Levenshtein using the specified expected
        /// maximum string length that will be encountered.</summary>
        /// <remarks>The value no longer affects behavior or memory use (instances share the
        /// static methods' scratch buffers); this constructor is retained for compatibility.</remarks>
        /// <param name="expectedMaxStringLength">The expected maximum length of strings that will
        /// be passed to the Levenshtein methods.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when expectedMaxStringLength is negative.</exception>
        public Levenshtein(int expectedMaxStringLength) {
            if (expectedMaxStringLength < 0) {
                throw new ArgumentOutOfRangeException(nameof(expectedMaxStringLength), expectedMaxStringLength, "expectedMaxStringLength must be non-negative.");
            }
        }

        /// <summary>Compute and return the Levenshtein edit distance between two strings.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns>0 if the strings are equivalent, otherwise a positive number whose
        /// magnitude increases as difference between the strings increases.</returns>
        public double Distance(string? string1, string? string2) =>
            DistanceStatic(string1.AsSpan(), string2.AsSpan());

        /// <summary>Compute and return the Levenshtein edit distance between two strings.</summary>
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

        /// <summary>Return Levenshtein similarity between two strings
        /// (1 - (levenshtein distance / len of longer string)).</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns>The degree of similarity 0 to 1.0, where 0 represents a lack of any
        /// notable similarity, and 1 represents equivalent strings.</returns>
        public double Similarity(string? string1, string? string2) {
            if (Helpers.ExactlyOneNull(string1, string2)) return 0;
            ReadOnlySpan<char> s1 = string1.AsSpan(), s2 = string2.AsSpan();
            return DistanceStatic(s1, s2).ToSimilarity(Math.Max(s1.Length, s2.Length));
        }

        /// <summary>Return Levenshtein similarity between two strings
        /// (1 - (levenshtein distance / len of longer string)).</summary>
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
            ReadOnlySpan<char> s1 = string1.AsSpan(), s2 = string2.AsSpan();
            int maxLen = Math.Max(s1.Length, s2.Length);
            return DistanceStatic(s1, s2, minSimilarity.ToDistance(maxLen)).ToSimilarity(maxLen);
        }

        /// <summary>Compute and return the Levenshtein edit distance between two character spans.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns>0 if the spans are equivalent, otherwise a positive number whose
        /// magnitude increases as difference between the spans increases.</returns>
        public double Distance(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            DistanceStatic(string1, string2);

        /// <summary>Compute and return the Levenshtein edit distance between two character spans.</summary>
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

        /// <summary>Return Levenshtein similarity between two character spans
        /// (1 - (levenshtein distance / len of longer span)).</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns>The degree of similarity 0 to 1.0, where 0 represents a lack of any
        /// notable similarity, and 1 represents equivalent spans.</returns>
        public double Similarity(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            DistanceStatic(string1, string2).ToSimilarity(Math.Max(string1.Length, string2.Length));

        /// <summary>Return Levenshtein similarity between two character spans
        /// (1 - (levenshtein distance / len of longer span)).</summary>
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

        // Shared by the instance and static methods. Unbounded callers omit maxDistance (int.MaxValue).
        // After the fast paths, maxDistance is capped at s2.Length, where the banded DP covers every cell
        // and computes the exact unbounded distance.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static int DistanceStatic(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, int maxDistance = int.MaxValue) {
            if (Helpers.TryFastDistance(ref s1, ref s2, maxDistance, allowTransposition: false, out int distance)) return distance;
            return DistanceCore(s1, s2, Math.Min(maxDistance, s2.Length));
        }

        private const int ThreadCacheMinLength = 512;
        private const int ThreadCacheMaxLength = 4096;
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
            int[] rented = ArrayPool<int>.Shared.Rent(len2);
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
                ReadOnlySpan<char> s2Band = s2.Slice(jStart, jEnd - jStart);
                Span<int> costBand = char1Costs.Slice(jStart, jEnd - jStart);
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

    public static partial class Distance {
        /// <summary>Compute and return the Levenshtein edit distance between two strings.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns>0 if the strings are equivalent, otherwise a positive number whose
        /// magnitude increases as difference between the strings increases.</returns>
        public static int Levenshtein(this string? string1, string? string2) =>
            Match.Levenshtein.DistanceStatic(string1.AsSpan(), string2.AsSpan());

        /// <summary>Compute and return the Levenshtein edit distance between two strings.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest.</param>
        /// <returns>-1 if the distance is greater than the maxDistance, 0 if the strings
        /// are equivalent, otherwise a positive number whose magnitude increases as
        /// difference between the strings increases.</returns>
        public static int Levenshtein(this string? string1, string? string2, int maxDistance) {
            // Preserves v3 behavior: with a negative maxDistance, null vs "" returns -1 (but null vs null and "" vs "" return 0).
            if (maxDistance < 0 && Helpers.ExactlyOneNull(string1, string2)) return -1;
            return Match.Levenshtein.DistanceStatic(string1.AsSpan(), string2.AsSpan(), maxDistance);
        }

        /// <summary>Compute and return the Levenshtein edit distance between two character spans.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns>0 if the spans are equivalent, otherwise a positive number whose
        /// magnitude increases as difference between the spans increases.</returns>
        public static int Levenshtein(this ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Match.Levenshtein.DistanceStatic(string1, string2);

        /// <summary>Compute and return the Levenshtein edit distance between two character spans.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest.</param>
        /// <returns>-1 if the distance is greater than the maxDistance, 0 if the spans
        /// are equivalent, otherwise a positive number whose magnitude increases as
        /// difference between the spans increases.</returns>
        public static int Levenshtein(this ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, int maxDistance) =>
            Match.Levenshtein.DistanceStatic(string1, string2, maxDistance);
    }

    public static partial class Similarity {
        /// <summary>Return Levenshtein similarity between two strings (1 - (levenshtein distance / len of longer string)).</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns>The degree of similarity 0 to 1.0, where 0 represents a lack of any
        /// notable similarity, and 1 represents equivalent strings.</returns>
        public static double Levenshtein(string? string1, string? string2) {
            if (Helpers.ExactlyOneNull(string1, string2)) return 0;
            ReadOnlySpan<char> s1 = string1.AsSpan(), s2 = string2.AsSpan();
            return Match.Levenshtein.DistanceStatic(s1, s2).ToSimilarity(Math.Max(s1.Length, s2.Length));
        }

        /// <summary>Return Levenshtein similarity between two strings (1 - (levenshtein distance / len of longer string)).</summary>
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
        public static double Levenshtein(string? string1, string? string2, double minSimilarity) {
            Helpers.ValidateMinSimilarity(minSimilarity);
            if (Helpers.ExactlyOneNull(string1, string2)) return (minSimilarity == 0) ? 0 : -1;
            ReadOnlySpan<char> s1 = string1.AsSpan(), s2 = string2.AsSpan();
            int maxLen = Math.Max(s1.Length, s2.Length);
            return Match.Levenshtein.DistanceStatic(s1, s2, minSimilarity.ToDistance(maxLen)).ToSimilarity(maxLen);
        }

        /// <summary>Return Levenshtein similarity between two character spans (1 - (levenshtein distance / len of longer span)).</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method is threadsafe.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns>The degree of similarity 0 to 1.0, where 0 represents a lack of any
        /// notable similarity, and 1 represents equivalent spans.</returns>
        public static double Levenshtein(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Match.Levenshtein.DistanceStatic(string1, string2)
                .ToSimilarity(Math.Max(string1.Length, string2.Length));

        /// <summary>Return Levenshtein similarity between two character spans (1 - (levenshtein distance / len of longer span)).</summary>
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
