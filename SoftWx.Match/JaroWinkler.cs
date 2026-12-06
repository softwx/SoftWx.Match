// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match {
    /// <summary>Computes Jaro-Winkler similarity between two strings or character spans.</summary>
    /// <remarks>
    /// <para>Jaro-Winkler similarity, designed for short strings such as person names, counts the characters
    /// two strings have in common within a matching window (half the longer length, minus one), discounts
    /// those that appear in a different order, and gives extra weight to a common prefix of up to 4
    /// characters. The result ranges from <c>0</c> (nothing in common) to <c>1.0</c> (equivalent inputs).
    /// This is William Winkler's comparator as published by the U.S. Census Bureau (strcmp95): the prefix
    /// boost applies only when the Jaro similarity is above <c>0.7</c>, and digits don't count toward the
    /// prefix. The comparator's optional adjustments for similar characters and long strings are not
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
        internal const double DefaultPrefixScale = 0.1;
        private readonly double prefixScale;

        /// <summary>Initializes a new instance of <see cref="JaroWinkler"/> with the standard prefix scale
        /// of <c>0.1</c>.</summary>
        public JaroWinkler() : this(DefaultPrefixScale) { }

        /// <summary>Initializes a new instance of <see cref="JaroWinkler"/> with the specified prefix
        /// scale.</summary>
        /// <param name="prefixScale">How much each common prefix character (up to 4) raises the similarity,
        /// in the range <c>0</c> to <c>0.25</c>. The standard value is <c>0.1</c>; <c>0</c> gives the plain
        /// Jaro similarity.</param>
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

        internal static double SimilarityStatic(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, double prefixScale, double minSimilarity) {
            Helpers.ValidateMinSimilarity(minSimilarity);
            double similarity = SimilarityStatic(s1, s2, prefixScale);
            return (similarity >= minSimilarity) ? similarity : -1;
        }

        internal static double SimilarityStatic(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, double prefixScale) {
            if (s1.Length == 0 || s2.Length == 0) return (s1.Length == s2.Length) ? 1.0 : 0.0;

            int range = Math.Max(0, Math.Max(s1.Length, s2.Length) / 2 - 1);
            var matched1 = new bool[s1.Length];
            var matched2 = new bool[s2.Length];
            int matches = 0;
            for (int i = 0; i < s1.Length; i++) {
                int end = Math.Min(i + range, s2.Length - 1);
                for (int j = Math.Max(0, i - range); j <= end; j++) {
                    if (!matched2[j] && s1[i] == s2[j]) {
                        matched1[i] = matched2[j] = true;
                        matches++;
                        break;
                    }
                }
            }
            if (matches == 0) return 0.0;

            int outOfOrder = 0;
            for (int i = 0, j = 0; i < s1.Length; i++) {
                if (!matched1[i]) continue;
                while (!matched2[j]) j++;
                if (s1[i] != s2[j++]) outOfOrder++;
            }
            int transpositions = outOfOrder / 2;

            double jaro = (matches / (double)s1.Length + matches / (double)s2.Length
                + (matches - transpositions) / (double)matches) / 3.0;
            if (!IsAboveBoostThreshold(matches, transpositions, s1.Length, s2.Length)) return jaro;

            int maxPrefix = Math.Min(4, Math.Min(s1.Length, s2.Length));
            int prefix = 0;
            while (prefix < maxPrefix && s1[prefix] == s2[prefix] && !char.IsAsciiDigit(s1[prefix])) prefix++;
            return jaro + prefix * prefixScale * (1.0 - jaro);
        }

        // Exact test of jaro > 0.7, where jaro = (m/len1 + m/len2 + (m - t)/m) / 3, after multiplying both
        // sides by 30 * len1 * len2 * m, so the decision doesn't depend on floating-point rounding.
        private static bool IsAboveBoostThreshold(int matches, int transpositions, int len1, int len2) {
            Int128 m = matches;
            return 10 * (m * m * len2 + m * m * len1 + (m - transpositions) * len1 * len2) > 21 * m * len1 * len2;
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
