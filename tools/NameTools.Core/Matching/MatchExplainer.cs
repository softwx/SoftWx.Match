// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SoftWx.Match {
    /// <summary>Explains how similar each <see cref="MatchMethod"/> finds a pair of words, and why, for the
    /// Visualizer's detail pane. <see cref="WordMatcher"/> does the searching.</summary>
    public static class MatchExplainer {
        // The library's Jaro-Winkler constants, repeated here to show its steps: a Jaro similarity above the
        // threshold gets a boost of the scale for each letter of the common prefix, up to the most letters.
        private const double PrefixBoostThreshold = 0.7;
        private const double PrefixScale = 0.1;
        private const int MaxPrefix = 4;

        /// <summary>Compares a pair of words by every method, excluded ones too, and explains each similarity.</summary>
        /// <param name="matcher">The matcher, for its words, groups, codes and penalties.</param>
        /// <param name="input">The text typed; it is normalized as the counts file was.</param>
        /// <param name="candidate">The word to compare it with.</param>
        /// <returns>The similarities.</returns>
        public static MatchDetail Explain(this WordMatcher matcher, string? input, NameWord candidate) {
            ArgumentNullException.ThrowIfNull(matcher);
            ArgumentNullException.ThrowIfNull(candidate);
            string word = WordCounts.NormalizeInput(input);
            string key = matcher.Counts.GetKey(word);
            string other = candidate.Word, otherKey = candidate.Key;
            var methods = new List<MethodSimilarity>();
            void Add(MatchMethod m, double raw, string explanation, params string[] shortKeys) {
                // A short key adds its penalty to the method's (once per key); the explanation shows the sum.
                double penalty = matcher.Penalty(m);
                var parts = shortKeys.Where(k => matcher.ShortKey(k) > 0).ToList();
                if (parts.Count > 0) {
                    penalty = Math.Round(penalty + parts.Sum(matcher.ShortKey), MatchAdjustments.SimilarityDecimals);
                    // A link's description has no closing full stop.
                    if (!explanation.EndsWith('.')) explanation += ".";
                    explanation += $" Penalty {MatchAdjustments.Format(matcher.Penalty(m))} + "
                        + string.Join(" + ", parts.Select(k => $"{MatchAdjustments.Format(matcher.ShortKey(k))} for the {k.Length}-letter key {k}"))
                        + $" = {MatchAdjustments.Format(penalty)}.";
                }
                methods.Add(new MethodSimilarity(m, raw, penalty, explanation, matcher.IsIncluded(m)));
            }

            bool sameKey = key.Length > 0 && key == otherKey;
            if (sameKey) Add(MatchMethod.SimplifiedName, NameGroupIndex.SameKeySimilarity, $"Both simplify to {key}.", key);
            else Add(MatchMethod.SimplifiedName, 0, $"{word} simplifies to {Show(key)}; {other} simplifies to {Show(otherKey)}.");

            var link = sameKey ? null : matcher.Groups.Link(key, otherKey);
            if (link != null) Add(MatchMethod.NameGroup, link.Similarity, link.Description, key, otherKey);
            else Add(MatchMethod.NameGroup, 0, sameKey ? "Same key, so compared as a simplified name match."
                : $"No name group links {Show(key)} and {Show(otherKey)}.");

            bool sameAmphone = Amphone.Match(word, other, matcher.Codes.AmphoneLength);
            Add(MatchMethod.Amphone, sameAmphone ? 1.0 : 0, ExplainAmphone(word, other, matcher.Codes.AmphoneLength, sameAmphone));

            var level = DoubleMetaphone.Match(word, other, matcher.Codes.CodeLength);
            Add(MatchMethod.DoubleMetaphone, PhoneticCodes.RawSimilarity(level), ExplainPhonetic(word, other, matcher.Codes.CodeLength, level));

            int edits = word.DamerauOSA(other);
            int maxLen = Math.Max(word.Length, other.Length);
            double damerau = Similarity.DamerauOSA(word, other);
            Add(MatchMethod.Damerau, damerau,
                $"{edits} edit{(edits == 1 ? "" : "s")} over {maxLen} letters: 1 − {edits}/{maxLen} = {F(damerau)}.");

            int cost = word.Editex(other);
            double editex = Similarity.Editex(word, other);
            // The library counts a run of the same letter once in the length it divides by (repeats are free).
            int runLen = Math.Max(RunLength(word), RunLength(other));
            Add(MatchMethod.Editex, editex,
                $"Cost {cost} (letters in the same sound group cost 1 to swap, others 2; doubled letters are free) "
                + $"over {runLen} letters{(runLen != maxLen ? " (a repeated letter counted once)" : "")}: "
                + $"1 − {cost}/(2 × {runLen}) = {F(editex)}.");

            Add(MatchMethod.Bigram, Similarity.BigramDice(word, other), ExplainBigrams(word, other, sortPairs: false));
            Add(MatchMethod.SortedBigram, WordMatcher.SortedBigrams.Similarity(word, other), ExplainBigrams(word, other, sortPairs: true));

            Add(MatchMethod.JaroWinkler, Similarity.JaroWinkler(word, other), ExplainJaroWinkler(word, other));

            methods.Sort((a, b) => a.Method.CompareTo(b.Method));
            MethodSimilarity? bestMethod = null;
            foreach (var s in methods) if (s.Included && (bestMethod == null || s.Similarity > bestMethod.Similarity)) bestMethod = s;
            return new MatchDetail(word, key, candidate, methods, bestMethod);
        }

        // Shows both words' Amphone codes and whether they are equal.
        internal static string ExplainAmphone(string word1, string word2, int codeLength, bool match) {
            string Code(string word) => Amphone.Encode(word, codeLength) is { Length: > 0 } code ? code : "(no code)";
            return $"{word1}: {Code(word1)}; {word2}: {Code(word2)}. The codes are {(match ? "equal" : "not equal")}. "
                + $"Codes are up to {codeLength} long.";
        }

        // Shows both words' codes and which of them are equal.
        internal static string ExplainPhonetic(string word1, string word2, int codeLength, DoubleMetaphoneMatch level) {
            static string Codes((string Primary, string Alternate) c) =>
                c.Primary.Length == 0 && c.Alternate.Length == 0 ? "(no code)"
                : c.Primary == c.Alternate ? c.Primary
                : $"{Show(c.Primary)}, alternate {Show(c.Alternate)}";
            string codes = $"{word1}: {Codes(DoubleMetaphone.Encode(word1, codeLength))}; "
                + $"{word2}: {Codes(DoubleMetaphone.Encode(word2, codeLength))}";
            string similarity = F(PhoneticCodes.RawSimilarity(level));
            return codes + level switch {
                DoubleMetaphoneMatch.Strong => $". The primary codes are equal: strong = {similarity}.",
                DoubleMetaphoneMatch.Normal => $". A primary code equals the other's alternate: normal = {similarity}.",
                DoubleMetaphoneMatch.Minimal => $". Only the alternate codes are equal: minimal = {similarity}.",
                _ => ". No codes are equal.",
            } + $" Codes are up to {codeLength} long.";
        }

        // Explains the library's Jaro-Winkler (strcmp95) step by step.
        internal static string ExplainJaroWinkler(string word1, string word2) {
            if (word1.Length == 0 || word2.Length == 0) return "An empty word matches nothing.";
            (string s1, string s2) = word1.Length <= word2.Length ? (word1, word2) : (word2, word1);
            int range = Math.Max(0, s2.Length / 2 - 1);
            var matched1 = new bool[s1.Length];
            var matched2 = new bool[s2.Length];
            int matches = 0;
            for (int i = 0; i < s1.Length; i++) {
                for (int j = Math.Max(0, i - range); j <= Math.Min(i + range, s2.Length - 1); j++) {
                    if (matched2[j] || s1[i] != s2[j]) continue;
                    matched1[i] = matched2[j] = true;
                    matches++;
                    break;
                }
            }
            if (matches == 0) return $"No letters match within {range} places of each other.";
            int outOfOrder = 0;
            for (int i = 0, j = 0; i < s1.Length; i++) {
                if (!matched1[i]) continue;
                while (!matched2[j]) j++;
                if (s1[i] != s2[j++]) outOfOrder++;
            }
            int transpositions = outOfOrder / 2;
            double jaro = (matches / (double)word1.Length + matches / (double)word2.Length
                + (matches - transpositions) / (double)matches) / 3.0;
            string text = $"{matches} matching letter{(matches == 1 ? "" : "s")} (within {range} places), "
                + $"{transpositions} transposition{(transpositions == 1 ? "" : "s")}: Jaro = "
                + $"({matches}/{word1.Length} + {matches}/{word2.Length} + {matches - transpositions}/{matches}) / 3 = {F(jaro)}.";
            int prefix = 0;
            while (prefix < Math.Min(MaxPrefix, s1.Length) && word1[prefix] == word2[prefix] && !char.IsAsciiDigit(word1[prefix])) prefix++;
            if (jaro <= PrefixBoostThreshold) return text + $" No prefix boost (Jaro is not above {F(PrefixBoostThreshold)}).";
            if (prefix == 0) return text + " No common prefix to boost.";
            double boosted = jaro + prefix * PrefixScale * (1 - jaro);
            return text + $" Prefix of {prefix}: {F(jaro)} + {prefix} × {F(PrefixScale)} × (1 − {F(jaro)}) = {F(boosted)}.";
        }

        // Explains Bigram or Sorted Bigram Dice similarity by listing shared bigrams.
        private static string ExplainBigrams(string word1, string word2, bool sortPairs) {
            double similarity = sortPairs ? WordMatcher.SortedBigrams.Similarity(word1, word2) : Similarity.BigramDice(word1, word2);
            if (word1.Length == 0 || word2.Length == 0) return "An empty word has no bigrams.";
            if (word1.Length == 1 && word2.Length == 1) return word1 == word2 ? "The same single letter." : "Different single letters.";
            var (shared, count1, count2) = SharedBigrams(word1, word2, sortPairs);
            return $"{shared.Count} shared of {count1} + {count2}"
                + (shared.Count > 0 ? $" ({string.Join(" ", shared)})" : "")
                + $": 2 × {shared.Count} / {count1 + count2} = {F(similarity)}."
                + (sortPairs ? " Each pair's letters are sorted; ^ marks the first letter, counted on its own." : "");
        }

        // The bigrams two words share (each counted at most as often as it occurs in both), and each word's
        // bigram count. With sortPairs, each pair's letters are sorted and the first letter is an extra
        // bigram, shown as ^ and the letter.
        internal static (List<string> Shared, int Count1, int Count2) SharedBigrams(string word1, string word2, bool sortPairs = false) {
            var pairs1 = Bigrams(word1, sortPairs);
            var pairs2 = Bigrams(word2, sortPairs);
            var unmatched = new List<string>(pairs2);
            var shared = new List<string>();
            foreach (string pair in pairs1) {
                if (unmatched.Remove(pair)) shared.Add(pair);
            }
            return (shared, pairs1.Count, pairs2.Count);
        }

        // Returns a word's bigrams in order, sorting each pair and adding ^first when sortPairs is set.
        private static List<string> Bigrams(string word, bool sortPairs) {
            var pairs = new List<string>();
            if (sortPairs && word.Length > 0) pairs.Add("^" + word[0]);
            for (int i = 0; i + 1 < word.Length; i++) {
                char a = word[i], b = word[i + 1];
                pairs.Add(sortPairs && a > b ? $"{b}{a}" : $"{a}{b}");
            }
            return pairs;
        }

        // A word's length counting each run of the same letter once (ignoring case), as Editex similarity does.
        internal static int RunLength(string word) {
            int length = 0;
            for (int i = 0; i < word.Length; i++) {
                if (i == 0 || char.ToLowerInvariant(word[i]) != char.ToLowerInvariant(word[i - 1])) length++;
            }
            return length;
        }

        private static string Show(string key) => key.Length > 0 ? key : "(nothing)";

        private static string F(double value) => value.ToString("0.0###", CultureInfo.InvariantCulture);
    }
}
