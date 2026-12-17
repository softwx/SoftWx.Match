// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace SoftWx.Match {
    /// <summary>One word found by a search.</summary>
    /// <param name="Word">The matching word.</param>
    /// <param name="Similarity">The best similarity after penalties.</param>
    /// <param name="Method">The method that gave <paramref name="Similarity"/>.</param>
    /// <param name="GroupReason">When <paramref name="Method"/> is <see cref="MatchMethod.NameGroup"/>, the
    /// link's reason if a single reason describes it; otherwise <see langword="null"/>.</param>
    public sealed record WordMatch(NameWord Word, double Similarity, MatchMethod Method, GroupingReason? GroupReason = null);

    /// <summary>The result of a search.</summary>
    /// <param name="Input">The normalized search word.</param>
    /// <param name="Key">The search word's simplified key.</param>
    /// <param name="Matches">The best matches, highest similarity first (ties: most popular first).</param>
    /// <param name="WordsSearched">How many words were compared.</param>
    /// <param name="Elapsed">How long the search took.</param>
    public sealed record WordSearchResult(string Input, string Key, IReadOnlyList<WordMatch> Matches,
        int WordsSearched, TimeSpan Elapsed) {
        /// <summary>The result of searching for nothing.</summary>
        public static WordSearchResult Empty { get; } = new("", "", [], 0, TimeSpan.Zero);
    }

    /// <summary>How similar one method finds a pair of words.</summary>
    /// <param name="Method">The method.</param>
    /// <param name="RawSimilarity">The method's own similarity, 0 to 1, before its penalty.</param>
    /// <param name="Penalty">The method's confidence penalty.</param>
    /// <param name="Explanation">How the raw similarity was reached.</param>
    /// <param name="Included">Whether the method is included in searches; an excluded method is still worked out
    /// here, to show what it would give, but cannot be <see cref="MatchDetail.Best"/>.</param>
    public sealed record MethodSimilarity(MatchMethod Method, double RawSimilarity, double Penalty, string Explanation, bool Included = true) {
        /// <summary>The similarity after the penalty: <see cref="RawSimilarity"/> − <see cref="Penalty"/>, or 0 if that is below 0.</summary>
        public double Similarity => MatchAdjustments.Apply(RawSimilarity, Penalty);
    }

    /// <summary>How similar every method finds a pair of words.</summary>
    /// <param name="Input">The normalized search word.</param>
    /// <param name="InputKey">The search word's simplified key.</param>
    /// <param name="Candidate">The word it was compared with.</param>
    /// <param name="Methods">Each method's similarity, in <see cref="MatchMethod"/> order.</param>
    /// <param name="Best">The included method with the highest similarity after penalties, or <see langword="null"/>
    /// if every method is excluded.</param>
    public sealed record MatchDetail(string Input, string InputKey, NameWord Candidate,
        IReadOnlyList<MethodSimilarity> Methods, MethodSimilarity? Best);

    /// <summary>Finds the name words that best match a search word, comparing it with each word by every
    /// <see cref="MatchMethod"/> and keeping the highest similarity after each method's penalty.</summary>
    /// <remarks>Instances are immutable, so a search can run on a background thread.</remarks>
    /// <param name="counts">The words to search.</param>
    /// <param name="groups">The name groups.</param>
    /// <param name="adjustments">The confidence penalties (copied, so later changes do not affect this matcher).</param>
    /// <param name="codes">The words' phonetic codes, or <see langword="null"/> to work them out now with
    /// the default code length.</param>
    /// <param name="excluded">Methods left out of searches (they are still worked out by <see cref="Explain"/>), or
    /// <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentException"><paramref name="codes"/> are for other word counts.</exception>
    public sealed class WordMatcher(WordCounts counts, NameGroupIndex groups, MatchAdjustments adjustments, PhoneticCodes? codes = null,
        IEnumerable<MatchMethod>? excluded = null) {
        private static readonly BigramDice SortedBigrams = new(sortPairs: true);
        private readonly double[] _penalty = [.. Enum.GetValues<MatchMethod>().Select(m => adjustments[m])];
        private readonly bool[] _included = Included(excluded);
        private readonly double[] _shortKey = [.. Enumerable.Range(0, MatchAdjustments.MaxShortKeyLength + 1).Select(adjustments.ShortKey)];

        // The short-key penalty for a simplified key (0 for one longer than MaxShortKeyLength).
        private double ShortKey(string key) => key.Length < _shortKey.Length ? _shortKey[key.Length] : 0;

        private static bool[] Included(IEnumerable<MatchMethod>? excluded) {
            var included = Enum.GetValues<MatchMethod>().Select(_ => true).ToArray();
            foreach (var m in excluded ?? []) included[(int)m] = false;
            return included;
        }

        /// <summary>Whether a method is included in searches.</summary>
        /// <param name="method">The method.</param>
        /// <returns><see langword="true"/> if it is not excluded.</returns>
        public bool IsIncluded(MatchMethod method) => _included[(int)method];

        /// <summary>The words searched.</summary>
        public WordCounts Counts { get; } = counts;

        /// <summary>The name groups.</summary>
        public NameGroupIndex Groups { get; } = groups;

        /// <summary>The words' Double Metaphone and Amphone codes.</summary>
        public PhoneticCodes Codes { get; } = codes == null ? PhoneticCodes.Create(counts)
            : codes.Counts == counts ? codes
            : throw new ArgumentException("The codes are for other word counts.", nameof(codes));

        private double Penalty(MatchMethod method) => _penalty[(int)method];

        // The penalty a search uses: an excluded method gets 1, so it can never match and is skipped.
        private double SearchPenalty(MatchMethod method) => _included[(int)method] ? _penalty[(int)method] : 1;

        /// <summary>Finds the best matches for a word. The word itself is not listed.</summary>
        /// <param name="input">The text typed; it is normalized as the counts file was.</param>
        /// <param name="maxResults">The most matches to return.</param>
        /// <param name="cancellationToken">Cancels the search.</param>
        /// <returns>The matches.</returns>
        /// <exception cref="OperationCanceledException">The search was canceled.</exception>
        public WordSearchResult Search(string? input, int maxResults, CancellationToken cancellationToken = default) {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxResults);
            var watch = Stopwatch.StartNew();
            string word = WordCounts.NormalizeInput(input);
            if (word.Length == 0) return WordSearchResult.Empty;
            string key = Counts.GetKey(word);
            // A method's similarity is its raw similarity minus its penalty, so it can be at most 1 − penalty. A method
            // that cannot get above 0 (a penalty of 1, or excluded) is not tried at all.
            double penSame = SearchPenalty(MatchMethod.SimplifiedName);
            double penGroup = SearchPenalty(MatchMethod.NameGroup);
            double penDamerau = SearchPenalty(MatchMethod.Damerau);
            double penBigram = SearchPenalty(MatchMethod.Bigram);
            double penSorted = SearchPenalty(MatchMethod.SortedBigram);
            double penJaro = SearchPenalty(MatchMethod.JaroWinkler);
            double penEditex = SearchPenalty(MatchMethod.Editex);
            double penAmphone = SearchPenalty(MatchMethod.Amphone);
            double penPhonetic = SearchPenalty(MatchMethod.DoubleMetaphone);
            // A short key adds its penalty: once to a same-key match, and to a name group link once for each
            // short key it joins (the search word's here, the candidate's below).
            double keyPen = ShortKey(key);
            double sameSimilarity = MatchAdjustments.Apply(NameGroupIndex.SameKeySimilarity, penSame + keyPen);
            bool useSame = sameSimilarity > 0 && key.Length > 0;
            var links = penGroup < 1 ? Groups.LinksFrom(key) : null;
            double maxGroup = MatchAdjustments.Apply(1.0, penGroup + keyPen);
            bool useGroup = maxGroup > 0 && links is { Count: > 0 };
            double maxPhonetic = MatchAdjustments.Apply(1.0, penPhonetic);
            (string Primary, string Alternate) inPhonetic = maxPhonetic > 0 ? DoubleMetaphone.Encode(word, Codes.CodeLength) : ("", "");
            bool usePhonetic = inPhonetic.Primary.Length > 0 || inPhonetic.Alternate.Length > 0;
            double amphoneSimilarity = MatchAdjustments.Apply(1.0, penAmphone);
            string inAmphone = amphoneSimilarity > 0 ? Amphone.Encode(word, Codes.AmphoneLength) : "";
            bool useAmphone = inAmphone.Length > 0;

            // A min-heap of the best so far, ordered by similarity and then position in Counts.Words (which is most
            // popular first). Because every index is unique, evictions are deterministic and a later word with an
            // equal similarity can never displace an earlier one.
            var best = new PriorityQueue<WordMatch, (double Similarity, int NegIndex)>(maxResults + 1);
            double cutoff = 0;
            var words = Counts.Words;
            for (int i = 0; i < words.Count; i++) {
                if ((i & 0xFFF) == 0) cancellationToken.ThrowIfCancellationRequested();
                var candidate = words[i];
                if (candidate.Word == word) continue;
                double similarity = 0;
                var method = MatchMethod.SimplifiedName;
                GroupingReason? groupReason = null;
                void Offer(MatchMethod m, double s, GroupingReason? reason = null) {
                    if (s > similarity) { similarity = s; method = m; groupReason = reason; }
                }
                if (useSame && sameSimilarity > cutoff && candidate.Key == key) Offer(MatchMethod.SimplifiedName, sameSimilarity);
                if (useGroup && maxGroup > cutoff && links!.TryGetValue(candidate.Key, out var link)) {
                    Offer(MatchMethod.NameGroup, MatchAdjustments.Apply(link.Similarity, penGroup + keyPen + ShortKey(candidate.Key)), link.Reason);
                }
                // The phonetic codes are last in MatchMethod order but cost almost nothing, so they are compared
                // now to raise the floor, and offered last so that a tie goes to an earlier method.
                double amphone = useAmphone && amphoneSimilarity > cutoff && Codes.AmphoneCode(i) == inAmphone ? amphoneSimilarity : 0;
                double phonetic = usePhonetic && maxPhonetic > cutoff
                    ? MatchAdjustments.Apply(PhoneticCodes.RawSimilarity(DoubleMetaphone.Match(inPhonetic, Codes.DoubleMetaphoneCodes(i))), penPhonetic) : 0;
                // Methods are tried in MatchMethod order, so a tie goes to the earlier method. Each only
                // needs to beat the floor (the best so far and the list's cutoff), so its raw similarity must
                // beat floor + penalty, which lets it stop early. A method whose best possible similarity
                // (1 − penalty) cannot beat the floor is skipped; the floor is never below 0, so that
                // includes a penalty of 1. That check also means floor + penalty can never round to more than 1,
                // which the similarity methods would reject.
                double Floor() => Math.Max(Math.Max(cutoff, similarity), Math.Max(amphone, phonetic));
                double floor = Floor();
                if (1 - penBigram > floor) {
                    double sim = Similarity.BigramDice(word, candidate.Word, floor + penBigram);
                    if (sim > 0) Offer(MatchMethod.Bigram, MatchAdjustments.Apply(sim, penBigram));
                    floor = Floor();
                }
                if (1 - penSorted > floor) {
                    double sim = SortedBigrams.Similarity(word, candidate.Word, floor + penSorted);
                    if (sim > 0) Offer(MatchMethod.SortedBigram, MatchAdjustments.Apply(sim, penSorted));
                    floor = Floor();
                }
                if (1 - penEditex > floor) {
                    double sim = Similarity.Editex(word, candidate.Word, floor + penEditex);
                    if (sim > 0) Offer(MatchMethod.Editex, MatchAdjustments.Apply(sim, penEditex));
                    floor = Floor();
                }
                if (1 - penDamerau > floor) {
                    double sim = Similarity.DamerauOSA(word, candidate.Word, floor + penDamerau);
                    if (sim > 0) Offer(MatchMethod.Damerau, MatchAdjustments.Apply(sim, penDamerau));
                    floor = Floor();
                }
                if (1 - penJaro > floor) {
                    double sim = Similarity.JaroWinkler(word, candidate.Word, floor + penJaro);
                    if (sim > 0) Offer(MatchMethod.JaroWinkler, MatchAdjustments.Apply(sim, penJaro));
                }
                Offer(MatchMethod.Amphone, amphone);
                Offer(MatchMethod.DoubleMetaphone, phonetic);
                if (similarity <= cutoff || similarity <= 0) continue;
                best.Enqueue(new WordMatch(candidate, similarity, method, groupReason), (similarity, -i));
                if (best.Count > maxResults) best.Dequeue();
                if (best.Count == maxResults) cutoff = best.Peek().Similarity;
            }
            var matches = best.UnorderedItems
                .OrderByDescending(x => x.Priority)
                .Select(x => x.Element)
                .ToList();
            return new WordSearchResult(word, key, matches, words.Count, watch.Elapsed);
        }

        /// <summary>Compares a pair of words by every method, excluded ones too, and explains each similarity.</summary>
        /// <param name="input">The text typed; it is normalized as the counts file was.</param>
        /// <param name="candidate">The word to compare it with.</param>
        /// <returns>The similarities.</returns>
        public MatchDetail Explain(string? input, NameWord candidate) {
            ArgumentNullException.ThrowIfNull(candidate);
            string word = WordCounts.NormalizeInput(input);
            string key = Counts.GetKey(word);
            string other = candidate.Word, otherKey = candidate.Key;
            var methods = new List<MethodSimilarity>();
            void Add(MatchMethod m, double raw, string explanation, params string[] shortKeys) {
                // A short key adds its penalty to the method's (once per key); the explanation shows the sum.
                double penalty = Penalty(m);
                var parts = shortKeys.Where(k => ShortKey(k) > 0).ToList();
                if (parts.Count > 0) {
                    penalty = Math.Round(penalty + parts.Sum(ShortKey), 12);
                    // A link's description has no closing full stop.
                    if (!explanation.EndsWith('.')) explanation += ".";
                    explanation += $" Penalty {MatchAdjustments.Format(Penalty(m))} + "
                        + string.Join(" + ", parts.Select(k => $"{MatchAdjustments.Format(ShortKey(k))} for the {k.Length}-letter key {k}"))
                        + $" = {MatchAdjustments.Format(penalty)}.";
                }
                methods.Add(new MethodSimilarity(m, raw, penalty, explanation, IsIncluded(m)));
            }

            bool sameKey = key.Length > 0 && key == otherKey;
            if (sameKey) Add(MatchMethod.SimplifiedName, NameGroupIndex.SameKeySimilarity, $"Both simplify to {key}.", key);
            else Add(MatchMethod.SimplifiedName, 0, $"{word} simplifies to {Show(key)}; {other} simplifies to {Show(otherKey)}.");

            var link = sameKey ? null : Groups.Link(key, otherKey);
            if (link != null) Add(MatchMethod.NameGroup, link.Similarity, link.Description, key, otherKey);
            else Add(MatchMethod.NameGroup, 0, sameKey ? "Same key, so compared as a simplified name match."
                : $"No name group links {Show(key)} and {Show(otherKey)}.");

            bool sameAmphone = Amphone.Match(word, other, Codes.AmphoneLength);
            Add(MatchMethod.Amphone, sameAmphone ? 1.0 : 0, ExplainAmphone(word, other, Codes.AmphoneLength, sameAmphone));

            var level = DoubleMetaphone.Match(word, other, Codes.CodeLength);
            Add(MatchMethod.DoubleMetaphone, PhoneticCodes.RawSimilarity(level), ExplainPhonetic(word, other, Codes.CodeLength, level));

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
            Add(MatchMethod.SortedBigram, SortedBigrams.Similarity(word, other), ExplainBigrams(word, other, sortPairs: true));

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

        // Explains the library's Jaro-Winkler (strcmp95, prefix scale 0.1) step by step.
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
            while (prefix < Math.Min(4, s1.Length) && word1[prefix] == word2[prefix] && !char.IsAsciiDigit(word1[prefix])) prefix++;
            if (jaro <= 0.7) return text + " No prefix boost (Jaro is not above 0.7).";
            if (prefix == 0) return text + " No common prefix to boost.";
            double boosted = jaro + prefix * 0.1 * (1 - jaro);
            return text + $" Prefix of {prefix}: {F(jaro)} + {prefix} × 0.1 × (1 − {F(jaro)}) = {F(boosted)}.";
        }

        // Explains Bigram or Sorted Bigram Dice similarity by listing shared bigrams.
        private static string ExplainBigrams(string word1, string word2, bool sortPairs) {
            double similarity = sortPairs ? SortedBigrams.Similarity(word1, word2) : Similarity.BigramDice(word1, word2);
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
