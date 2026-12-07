// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Buffers;

namespace SoftWx.Match {
    /// <summary>Computes Jaro-Winkler similarity between two strings or character spans.</summary>
    /// <remarks>
    /// <para>Jaro-Winkler similarity, designed for short strings such as person names, counts the characters
    /// two strings have in common within a matching window (half the longer length, minus one), discounts
    /// those that appear in a different order, and gives extra weight to a common prefix of up to 4
    /// characters. The result ranges from <c>0</c> (nothing in common) to <c>1.0</c> (equivalent inputs).
    /// This is William Winkler's comparator as published by the U.S. Census Bureau (strcmp95): the prefix
    /// boost applies only when the Jaro similarity is above <c>0.7</c>, and the counted prefix ends at the
    /// first digit. As in strcmp95, transpositions are half the number of matched characters that are out of
    /// order, rounded down, and the threshold test is a floating-point comparison, so a pair whose Jaro
    /// similarity is exactly <c>0.7</c> in theory may still be boosted when the computed value rounds just
    /// above it. The comparator's optional adjustments for similar characters and long strings are not
    /// applied.</para>
    /// <para>Comparisons are ordinal over UTF-16 code units and case-sensitive, and
    /// <see langword="null"/> strings are treated the same as <c>""</c>. Two empty strings have a
    /// similarity of <c>1.0</c>; an empty and a non-empty string have a similarity of <c>0</c>.</para>
    /// <para>Also see <see href="https://en.wikipedia.org/wiki/Jaro%E2%80%93Winkler_distance"/> for general
    /// information.</para>
    /// <para>All methods in this class are thread-safe: instances hold no mutable state, so a single instance
    /// can be shared across threads (for example, registered as a singleton).</para>
    /// <para>Source: <see href="https://github.com/softwx/SoftWx.Match"/>.</para>
    /// </remarks>
    public class JaroWinkler : ISimilarity {
        // Winkler's standard prefix scaling factor, used by the parameterless constructor and static Similarity.JaroWinkler methods.
        internal const double DefaultPrefixScale = 0.1;
        private readonly double prefixScale;

        /// <summary>Initializes a new instance of <see cref="JaroWinkler"/> with the standard prefix scale
        /// of <c>0.1</c>.</summary>
        public JaroWinkler() : this(DefaultPrefixScale) { }

        /// <summary>Initializes a new instance of <see cref="JaroWinkler"/> with the specified prefix
        /// scale.</summary>
        /// <param name="prefixScale">The fraction of the remaining difference (1 - Jaro similarity) added to
        /// the similarity for each common prefix character (up to 4, ending at the first digit), in the range
        /// <c>0</c> to <c>0.25</c>. The standard value is <c>0.1</c>; <c>0</c> gives the plain
        /// Jaro similarity, and at <c>0.25</c> any pair above the <c>0.7</c> Jaro threshold sharing 4 leading
        /// non-digit characters scores <c>1.0</c> even when the strings are not identical.</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="prefixScale"/> is
        /// <see cref="double.NaN"/> or outside the range <c>0</c> to <c>0.25</c>.</exception>
        public JaroWinkler(double prefixScale) {
            if (double.IsNaN(prefixScale) || prefixScale < 0 || prefixScale > 0.25) {
                throw new ArgumentOutOfRangeException(nameof(prefixScale), prefixScale, "prefixScale must be in range 0 to 0.25");
            }
            this.prefixScale = prefixScale;
        }

        /// <summary>Computes the Jaro-Winkler similarity between two strings.</summary>
        /// <remarks>A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns>The degree of similarity from <c>0</c> to <c>1.0</c>, where <c>0</c> represents
        /// a lack of any notable similarity and <c>1.0</c> represents equivalent strings.</returns>
        public double Similarity(string? string1, string? string2) =>
            SimilarityStatic(string1.AsSpan(), string2.AsSpan(), prefixScale);

        /// <summary>Computes the Jaro-Winkler similarity between two strings, if it meets a minimum similarity
        /// threshold.</summary>
        /// <remarks>A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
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
            SimilarityStatic(string1.AsSpan(), string2.AsSpan(), prefixScale, minSimilarity);

        /// <summary>Computes the Jaro-Winkler similarity between two character spans.</summary>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns>The degree of similarity from <c>0</c> to <c>1.0</c>, where <c>0</c> represents
        /// a lack of any notable similarity and <c>1.0</c> represents equivalent spans.</returns>
        public double Similarity(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            SimilarityStatic(string1, string2, prefixScale);

        /// <summary>Computes the Jaro-Winkler similarity between two character spans, if it meets a minimum
        /// similarity threshold.</summary>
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
            SimilarityStatic(string1, string2, prefixScale, minSimilarity);

        // Validates minSimilarity, then returns the similarity or -1 if it falls below the threshold.
        internal static double SimilarityStatic(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, double prefixScale, double minSimilarity) {
            Helpers.ValidateMinSimilarity(minSimilarity);
            double similarity = SimilarityStatic(s1, s2, prefixScale);
            return (similarity >= minSimilarity) ? similarity : -1;
        }

        // Maximum combined match-flag buffer length kept in the per-thread cache; larger inputs rent from ArrayPool.
        private const int ThreadCacheLength = 512;
        // Per-thread match flags, allocated on first use; never reentered on the same thread because SimilarityCore invokes no user code.
        [ThreadStatic]
        private static bool[]? tlsMatched;

        // Handles empty inputs, orders spans shorter-first, and supplies a zeroed match-flag buffer.
        internal static double SimilarityStatic(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, double prefixScale) {
            if (s1.Length == 0 || s2.Length == 0) return (s1.Length == s2.Length) ? 1.0 : 0.0;

            // Ensure s1 is the shorter span so the outer loop runs fewer iterations. Swapping is bit-exact:
            // for each character, greedy matching within ±range is a symmetric two-pointer merge picking the
            // same matched pairs; out-of-order counts, IEEE-754 addition (m/len1 + m/len2), boost threshold,
            // and common prefix are all symmetric.
            if (s1.Length > s2.Length) {
                ReadOnlySpan<char> t = s1;
                s1 = s2;
                s2 = t;
            }

            int totalLen = checked(s1.Length + s2.Length);
            if (totalLen <= ThreadCacheLength) {
                Span<bool> matched = (tlsMatched ??= new bool[ThreadCacheLength]).AsSpan(0, totalLen);
                matched.Clear();
                return SimilarityCore(s1, s2, prefixScale, matched);
            }
            bool[] rented = ArrayPool<bool>.Shared.Rent(totalLen);
            try {
                Span<bool> matched = rented.AsSpan(0, totalLen);
                matched.Clear();
                return SimilarityCore(s1, s2, prefixScale, matched);
            } finally {
                ArrayPool<bool>.Shared.Return(rented);
            }
        }

        // Core strcmp95 Jaro-Winkler similarity (expects s1.Length <= s2.Length) using a pre-zeroed scratch
        // buffer of length s1.Length + s2.Length. Counts the common prefix as matched without scanning it,
        // greedily matches the remaining characters within half the longer length minus one, counts
        // transpositions only if matches go out of order, and applies the prefix boost (up to 4 leading
        // characters, stopping at a digit) when prefixScale > 0 and jaro > 0.7.
        private static double SimilarityCore(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, double prefixScale, Span<bool> matched) {
            int len1 = s1.Length;
            int len2 = s2.Length;
            int range = Math.Max(0, len2 / 2 - 1);
            Span<bool> matched1 = matched.Slice(0, len1);
            Span<bool> matched2 = matched.Slice(len1, len2);
            // Greedy matching always pairs a common prefix with itself, so skip past it without setting flags
            // below common (neither the matching loop nor the transposition loop reads indices < common).
            int common = 0;
            while (common < len1 && s1[common] == s2[common]) common++;
            int matches = common;
            // Invariant: every index j < firstUnmatched in s2 is already matched, so the inner loop can start
            // at Max(firstUnmatched, i - range) instead of re-scanning matched prefixes.
            int firstUnmatched = common;
            // Track whether matched s2 indices stay strictly increasing; if so, transpositions are guaranteed 0.
            bool inOrder = true;
            int lastMatched = common - 1;
            for (int i = common; i < len1; i++) {
                char c1 = s1[i];
                int start = Math.Max(firstUnmatched, i - range);
                int end = Math.Min(i + range, len2 - 1);
                for (int j = start; j <= end; j++) {
                    if (s2[j] == c1 && !matched2[j]) {
                        matched1[i] = matched2[j] = true;
                        matches++;
                        if (j < lastMatched) inOrder = false;
                        lastMatched = j;
                        if (j == firstUnmatched) {
                            firstUnmatched++;
                            while (firstUnmatched < len2 && matched2[firstUnmatched]) {
                                firstUnmatched++;
                            }
                        }
                        break;
                    }
                }
            }
            if (matches == 0) return 0.0;

            // Matches made in increasing s2 order pair up identically, so there are no transpositions.
            double orderTerm = 1.0;
            if (!inOrder) {
                int outOfOrder = 0;
                for (int i = common, j = common; i < len1; i++) {
                    if (!matched1[i]) continue;
                    while (!matched2[j]) j++;
                    if (s1[i] != s2[j++]) outOfOrder++;
                }
                int transpositions = outOfOrder / 2;
                orderTerm = (matches - transpositions) / (double)matches;
            }

            double jaro = (matches / (double)len1 + matches / (double)len2 + orderTerm) / 3.0;
            if (prefixScale == 0.0 || jaro <= 0.7) return jaro;

            int maxPrefix = Math.Min(4, common);
            int prefix = 0;
            while (prefix < maxPrefix && !char.IsAsciiDigit(s1[prefix])) prefix++;
            return jaro + prefix * prefixScale * (1.0 - jaro);
        }
    }

    // Jaro-Winkler members of the static Similarity class, kept here so this file can be copied on its own.
    public static partial class Similarity {
        /// <inheritdoc cref="Match.JaroWinkler.Similarity(string?, string?)"/>
        public static double JaroWinkler(string? string1, string? string2) =>
            Match.JaroWinkler.SimilarityStatic(string1.AsSpan(), string2.AsSpan(), Match.JaroWinkler.DefaultPrefixScale);

        /// <inheritdoc cref="Match.JaroWinkler.Similarity(string?, string?, double)"/>
        public static double JaroWinkler(string? string1, string? string2, double minSimilarity) =>
            Match.JaroWinkler.SimilarityStatic(string1.AsSpan(), string2.AsSpan(), Match.JaroWinkler.DefaultPrefixScale, minSimilarity);

        /// <inheritdoc cref="Match.JaroWinkler.Similarity(ReadOnlySpan{char}, ReadOnlySpan{char})"/>
        public static double JaroWinkler(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Match.JaroWinkler.SimilarityStatic(string1, string2, Match.JaroWinkler.DefaultPrefixScale);

        /// <inheritdoc cref="Match.JaroWinkler.Similarity(ReadOnlySpan{char}, ReadOnlySpan{char}, double)"/>
        public static double JaroWinkler(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, double minSimilarity) =>
            Match.JaroWinkler.SimilarityStatic(string1, string2, Match.JaroWinkler.DefaultPrefixScale, minSimilarity);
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
