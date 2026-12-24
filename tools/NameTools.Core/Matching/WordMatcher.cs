// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Diagnostics;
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

    /// <summary>Finds the name words that best match a search word, comparing it with each word by every
    /// <see cref="MatchMethod"/> and keeping the highest similarity after each method's penalty.</summary>
    /// <remarks>Instances are immutable, so a search can run on a background thread.</remarks>
    /// <param name="counts">The words to search.</param>
    /// <param name="groups">The name groups.</param>
    /// <param name="adjustments">The confidence penalties (copied, so later changes do not affect this matcher).</param>
    /// <param name="codes">The words' phonetic codes, or <see langword="null"/> to work them out now with
    /// the default code length.</param>
    /// <param name="excluded">Methods left out of searches (they are still worked out by <see cref="MatchExplainer"/>), or
    /// <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentException"><paramref name="codes"/> are for other word counts.</exception>
    public sealed class WordMatcher(WordCounts counts, NameGroupIndex groups, MatchAdjustments adjustments, PhoneticCodes? codes = null,
        IEnumerable<MatchMethod>? excluded = null) {
        // How many words are searched between checks for cancellation.
        private const int CancellationCheckInterval = 4096;

        // Bigram similarity with each pair's letters sorted.
        internal static readonly BigramDice SortedBigrams = new(sortPairs: true);

        private readonly double[] _penalty = [.. Enum.GetValues<MatchMethod>().Select(m => adjustments[m])];
        private readonly bool[] _included = Included(excluded);
        private readonly double[] _shortKey = [.. Enumerable.Range(0, MatchAdjustments.MaxShortKeyLength + 1).Select(adjustments.ShortKey)];

        // The short-key penalty for a simplified key (0 for one longer than MaxShortKeyLength).
        internal double ShortKey(string key) => key.Length < _shortKey.Length ? _shortKey[key.Length] : 0;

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

        // The method's own penalty, whether or not it is included.
        internal double Penalty(MatchMethod method) => _penalty[(int)method];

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
                if (i % CancellationCheckInterval == 0) cancellationToken.ThrowIfCancellationRequested();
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
    }
}
