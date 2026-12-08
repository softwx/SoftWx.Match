// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Buffers;

namespace SoftWx.Match {
    /// <summary>Computes bigram similarity between two strings or character spans, using the Sørensen-Dice
    /// coefficient.</summary>
    /// <remarks>
    /// <para>A bigram is a pair of adjacent characters: <c>"smith"</c> has <c>sm</c>, <c>mi</c>, <c>it</c>, and
    /// <c>th</c>. The similarity is twice the number of bigrams the two strings share, divided by the total
    /// number of bigrams in both, and ranges from <c>0</c> (no bigrams in common) to <c>1.0</c>. A bigram that
    /// is repeated counts each time it can be paired with one in the other string. Where a bigram appears in
    /// the string doesn't matter, so different strings made of the same bigrams, such as <c>"abaca"</c> and
    /// <c>"acaba"</c>, have a similarity of <c>1.0</c>.</para>
    /// <para>The <c>sortPairs</c> constructor option is more forgiving of swapped letters. It ignores the order
    /// of the two characters in each bigram, so <c>th</c> matches <c>ht</c>, and also counts each string's first
    /// character as a bigram of its own, so that a word and its reverse are not scored as equivalent unless
    /// they start with the same character.</para>
    /// <para>Comparisons are ordinal over UTF-16 code units and case-sensitive, and
    /// <see langword="null"/> strings are treated the same as <c>""</c>. Two empty strings have a
    /// similarity of <c>1.0</c>; an empty and a non-empty string have a similarity of <c>0</c>. Without
    /// <c>sortPairs</c>, a single character has no bigrams, so its similarity is <c>1.0</c> to the same single
    /// character and <c>0</c> to anything else.</para>
    /// <para>Also see <see href="https://en.wikipedia.org/wiki/Dice-S%C3%B8rensen_coefficient"/> for general
    /// information.</para>
    /// <para>All methods in this class are thread-safe: instances hold no mutable state, so a single instance
    /// can be shared across threads (for example, registered as a singleton).</para>
    /// <para>Source: <see href="https://github.com/softwx/SoftWx.Match"/>.</para>
    /// </remarks>
    public class BigramDice : ISimilarity {
        private readonly bool sortPairs;

        /// <summary>Initializes a new instance of <see cref="BigramDice"/> that computes the standard
        /// Sørensen-Dice coefficient.</summary>
        public BigramDice() : this(false) { }

        /// <summary>Initializes a new instance of <see cref="BigramDice"/>, optionally ignoring the order of
        /// the characters in each bigram.</summary>
        /// <param name="sortPairs"><see langword="true"/> to ignore the order of the two characters in each
        /// bigram and count each string's first character as a bigram of its own; <see langword="false"/> for
        /// the standard Sørensen-Dice coefficient.</param>
        public BigramDice(bool sortPairs) {
            this.sortPairs = sortPairs;
        }

        /// <summary>Computes the bigram similarity between two strings.</summary>
        /// <remarks>A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns>The degree of similarity from <c>0</c> to <c>1.0</c>, where <c>0</c> represents
        /// a lack of any notable similarity and <c>1.0</c> represents equivalent strings.</returns>
        public double Similarity(string? string1, string? string2) =>
            SimilarityStatic(string1.AsSpan(), string2.AsSpan(), sortPairs);

        /// <summary>Computes the bigram similarity between two strings, if it meets a minimum similarity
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
            SimilarityStatic(string1.AsSpan(), string2.AsSpan(), sortPairs, minSimilarity);

        /// <summary>Computes the bigram similarity between two character spans.</summary>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns>The degree of similarity from <c>0</c> to <c>1.0</c>, where <c>0</c> represents
        /// a lack of any notable similarity and <c>1.0</c> represents equivalent spans.</returns>
        public double Similarity(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            SimilarityStatic(string1, string2, sortPairs);

        /// <summary>Computes the bigram similarity between two character spans, if it meets a minimum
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
            SimilarityStatic(string1, string2, sortPairs, minSimilarity);

        // Validates minSimilarity, rejects pairs whose lengths alone rule out the threshold, then computes similarity.
        internal static double SimilarityStatic(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, bool sortPairs, double minSimilarity) {
            Helpers.ValidateMinSimilarity(minSimilarity);
            // Even if every bigram of the shorter span is shared, a large length difference can rule out a match.
            // Spans shorter than 2 skip this check: they are already fast, and an empty span could make maxShared negative.
            int shorter = Math.Min(s1.Length, s2.Length);
            if (shorter > 1) {
                int maxShared = sortPairs ? shorter : shorter - 1;
                if (DiceSimilarity(maxShared, s1.Length, s2.Length, sortPairs) < minSimilarity) return -1;
            }
            double similarity = SimilarityStatic(s1, s2, sortPairs);
            return (similarity >= minSimilarity) ? similarity : -1;
        }

        // Maximum bigram buffer length kept in the per-thread cache; larger inputs rent from ArrayPool.
        private const int ThreadCacheLength = 512;
        // Per-thread bigrams, allocated on first use; never reentered on the same thread because CountShared invokes no user code.
        [ThreadStatic]
        private static uint[]? tlsBigrams;

        // Computes the Sørensen-Dice coefficient: 2 * shared bigrams / total bigrams.
        internal static double SimilarityStatic(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, bool sortPairs) {
            if (s1.Length > s2.Length) {
                ReadOnlySpan<char> t = s1;
                s1 = s2;
                s2 = t;
            }
            if (s1.Length == 0) return (s2.Length == 0) ? 1.0 : 0.0;
            // Both are single characters, so they are either equal or have nothing in common.
            if (s2.Length == 1) return (s1[0] == s2[0]) ? 1.0 : 0.0;

            int shared = CountShared(s1, s2, sortPairs);
            // With sortPairs, the first characters are one extra bigram each, which can only match each other.
            if (sortPairs && s1[0] == s2[0]) shared++;
            return DiceSimilarity(shared, s1.Length, s2.Length, sortPairs);
        }

        // Computes 2 * shared / total bigrams for two spans with at least one bigram between them.
        private static double DiceSimilarity(int shared, int len1, int len2, bool sortPairs) {
            long total = (long)len1 + len2;
            if (!sortPairs) total -= 2;
            return 2.0 * shared / total;
        }

        // Counts the bigrams two non-empty spans have in common (expects s1.Length <= s2.Length).
        private static int CountShared(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, bool sortPairs) {
            int prefix = 0;
            while (prefix < s1.Length && s1[prefix] == s2[prefix]) prefix++;
            int suffix = 0;
            while (suffix < s1.Length - prefix && s1[^(suffix + 1)] == s2[^(suffix + 1)]) suffix++;

            // Bigrams inside the common prefix and suffix pair up with themselves. Trim them, keeping the
            // characters at the edges because those are also part of the first and last remaining bigrams.
            int start = Math.Max(0, prefix - 1);
            int end = Math.Max(0, suffix - 1);
            int shared = start + end;
            s1 = s1[start..^end];
            s2 = s2[start..^end];
            if (s1.Length < 2) return shared;

            int count2 = s2.Length - 1;
            if (count2 <= ThreadCacheLength) {
                return shared + CountShared(s1, s2, sortPairs, (tlsBigrams ??= new uint[ThreadCacheLength]).AsSpan(0, count2));
            }
            uint[] rented = ArrayPool<uint>.Shared.Rent(count2);
            try {
                return shared + CountShared(s1, s2, sortPairs, rented.AsSpan(0, count2));
            } finally {
                ArrayPool<uint>.Shared.Return(rented);
            }
        }

        // Counts shared bigrams using a scratch buffer with room for exactly the bigrams of s2. Each one that is
        // matched is removed, by moving the first into its place and slicing off the front, so that it can't be
        // matched again. That leaves the bigram that followed it at the same index, which is checked first because
        // matches tend to come in runs. This is only a hint: the count is the same whichever equal bigram is removed.
        private static int CountShared(ReadOnlySpan<char> s1, ReadOnlySpan<char> s2, bool sortPairs, Span<uint> unmatched) {
            for (int i = 0; i < unmatched.Length; i++) unmatched[i] = Bigram(s2[i], s2[i + 1], sortPairs);
            int shared = 0;
            int next = 0;
            for (int i = 1; i < s1.Length; i++) {
                uint bigram = Bigram(s1[i - 1], s1[i], sortPairs);
                int index = (next < unmatched.Length && unmatched[next] == bigram)
                    ? next
                    : unmatched.IndexOf(bigram);
                if (index < 0) continue;
                shared++;
                unmatched[index] = unmatched[0];
                unmatched = unmatched[1..];
                next = index;
            }
            return shared;
        }

        // Packs two characters into one value, smaller character first if sortPairs is true.
        private static uint Bigram(char c1, char c2, bool sortPairs) =>
            (sortPairs && c1 > c2) ? ((uint)c2 << 16) | c1 : ((uint)c1 << 16) | c2;
    }

    // Bigram members of the static Similarity class, kept here so this file can be copied on its own.
    public static partial class Similarity {
        /// <inheritdoc cref="Match.BigramDice.Similarity(string?, string?)"/>
        public static double BigramDice(string? string1, string? string2) =>
            Match.BigramDice.SimilarityStatic(string1.AsSpan(), string2.AsSpan(), sortPairs: false);

        /// <inheritdoc cref="Match.BigramDice.Similarity(string?, string?, double)"/>
        public static double BigramDice(string? string1, string? string2, double minSimilarity) =>
            Match.BigramDice.SimilarityStatic(string1.AsSpan(), string2.AsSpan(), sortPairs: false, minSimilarity);

        /// <inheritdoc cref="Match.BigramDice.Similarity(ReadOnlySpan{char}, ReadOnlySpan{char})"/>
        public static double BigramDice(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Match.BigramDice.SimilarityStatic(string1, string2, sortPairs: false);

        /// <inheritdoc cref="Match.BigramDice.Similarity(ReadOnlySpan{char}, ReadOnlySpan{char}, double)"/>
        public static double BigramDice(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, double minSimilarity) =>
            Match.BigramDice.SimilarityStatic(string1, string2, sortPairs: false, minSimilarity);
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
