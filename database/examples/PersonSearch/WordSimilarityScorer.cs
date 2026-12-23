// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    /// <summary>One standardized name word with the values stored for it in the <c>NameWord</c> table.</summary>
    /// <param name="Word">The standardized word, such as <c>"maria"</c>.</param>
    /// <param name="Simplified">The word's simplified key (<see cref="PersonNameDatabase.SimplifiedKey"/>).</param>
    /// <param name="PhoneticCode">The word's phonetic code (<see cref="PersonNameDatabase.PhoneticCode"/>), or
    /// <see langword="null"/> if it has none.</param>
    /// <param name="Weight">How much the word counts in a name, more than 0 and at most 1; low for particles such as
    /// <c>"de"</c>.</param>
    public readonly record struct NameWord(string Word, string Simplified, string? PhoneticCode, double Weight) {
        /// <summary>Creates a name word for a standardized word that is not in the database, computing its simplified
        /// key and phonetic code the same way the database does.</summary>
        /// <param name="word">The standardized word.</param>
        /// <param name="weight">The word's weight; 1 for an ordinary word.</param>
        /// <returns>The name word.</returns>
        public static NameWord Create(string word, double weight = 1.0) {
            ArgumentNullException.ThrowIfNull(word);
            return new(word, PersonNameDatabase.SimplifiedKey(word), PersonNameDatabase.PhoneticCode(word), weight);
        }
    }

    /// <summary>A reviewed name-group link between two simplified keys, such as <c>bill</c> to <c>wiliam</c>.</summary>
    /// <param name="Similarity">The group's similarity, or the product of both links for a member-to-member link
    /// through a shared main name.</param>
    /// <param name="Reason">The group's reason, such as <c>Nickname</c>.</param>
    public readonly record struct GroupLink(double Similarity, string Reason);

    /// <summary>The best similarity found between two words and the method that found it.</summary>
    /// <param name="Similarity">The similarity after penalties, from 0 (no match) to 1.</param>
    /// <param name="Method">The method that gave the best similarity.</param>
    /// <param name="GroupReason">The group's reason when <paramref name="Method"/> is <see cref="WordMatchMethod.NameGroup"/>.</param>
    public readonly record struct WordPairScore(double Similarity, WordMatchMethod Method, string? GroupReason = null) {
        /// <summary>A score meaning the words don't match.</summary>
        public static WordPairScore None => new(0.0, WordMatchMethod.None);
    }

    /// <summary>Computes how similar two standardized name words are, trying an exact match, initials, and the
    /// <c>SoftWx.Match</c> methods in turn and keeping the best result after each method's penalty.</summary>
    /// <remarks>
    /// <para>Methods and penalties match the Word Match Visualizer tool, except that Double Metaphone is left out: it
    /// matches too many unrelated names, such as Ann and John. Results below <see cref="SearchParameters.MinWordMatchSimilarity"/> count as no match.</para>
    /// <para>An instance remembers the pairs it has scored, so use one per search (or per batch of comparisons with
    /// the same settings). It is not thread-safe.</para>
    /// </remarks>
    public sealed class WordSimilarityScorer {
        private static readonly BigramDice SortedBigrams = new(sortPairs: true);

        private readonly SearchParameters parameters;
        private readonly IReadOnlyDictionary<(string QuerySimplified, string CandidateSimplified), GroupLink>? groupLinks;
        private readonly Dictionary<(string QueryWord, string CandidateWord), WordPairScore> pairCache = new();

        /// <summary>Initializes a scorer using the given settings and name-group links.</summary>
        /// <param name="parameters">The settings that give each method's penalty and the minimum similarity.</param>
        /// <param name="groupLinks">Reviewed name-group links keyed by the query word's and candidate word's simplified
        /// keys (see <see cref="ISearchDatabase.GetGroupLinks"/>), or <see langword="null"/> to skip name groups.</param>
        /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
        public WordSimilarityScorer(
            SearchParameters parameters,
            IReadOnlyDictionary<(string QuerySimplified, string CandidateSimplified), GroupLink>? groupLinks) {
            this.parameters = parameters ?? throw new ArgumentNullException(nameof(parameters));
            this.groupLinks = groupLinks;
        }

        /// <summary>Computes the best similarity between a query word and a candidate word.</summary>
        /// <param name="query">The word from the search.</param>
        /// <param name="candidate">The word from the stored name.</param>
        /// <returns>The best similarity and its method, or <see cref="WordPairScore.None"/> if the words don't match.</returns>
        public WordPairScore Score(NameWord query, NameWord candidate) {
            if (query.Word.Length == 0 || candidate.Word.Length == 0) return WordPairScore.None;
            if (string.Equals(query.Word, candidate.Word, StringComparison.Ordinal)) {
                return new WordPairScore(1.0, WordMatchMethod.Exact);
            }

            var cacheKey = (query.Word, candidate.Word);
            if (pairCache.TryGetValue(cacheKey, out WordPairScore cached)) return cached;

            WordPairScore computed = ComputeNonExact(query, candidate);
            pairCache[cacheKey] = computed;
            return computed;
        }

        // Evaluates non-exact word pairs, handling single-letter initials separately to prevent false Jaro-Winkler hits.
        private WordPairScore ComputeNonExact(NameWord query, NameWord candidate) {
            // Single-character initials only match words sharing the same leading letter (never interior letters).
            if (query.Word.Length == 1 || candidate.Word.Length == 1) {
                if (char.IsLetter(query.Word[0]) && query.Word[0] == candidate.Word[0]) {
                    double initSim = SearchParameters.ApplyPenalty(1.0, parameters.ShortKey1Penalty);
                    if (initSim > 0.0 && initSim >= parameters.MinWordMatchSimilarity) {
                        return new WordPairScore(initSim, WordMatchMethod.Initial);
                    }
                }
                return WordPairScore.None;
            }

            double best = 0.0;
            WordMatchMethod bestMethod = WordMatchMethod.None;
            string? bestReason = null;

            void Offer(WordMatchMethod method, double sim, string? reason = null) {
                if (sim > best) {
                    best = sim;
                    bestMethod = method;
                    bestReason = reason;
                }
            }

            if (query.Simplified.Length > 0
                && string.Equals(query.Simplified, candidate.Simplified, StringComparison.Ordinal)) {
                double pen = parameters.SimplifiedNamePenalty + parameters.ShortKeyPenalty(query.Simplified.Length);
                Offer(WordMatchMethod.SimplifiedName, SearchParameters.ApplyPenalty(1.0, pen));
            }

            if (groupLinks != null
                && query.Simplified.Length > 0
                && candidate.Simplified.Length > 0
                && groupLinks.TryGetValue((query.Simplified, candidate.Simplified), out GroupLink link)) {
                double pen = parameters.NameGroupPenalty
                    + parameters.ShortKeyPenalty(query.Simplified.Length)
                    + parameters.ShortKeyPenalty(candidate.Simplified.Length);
                Offer(WordMatchMethod.NameGroup, SearchParameters.ApplyPenalty(link.Similarity, pen), link.Reason);
            }

            // Pre-check cheap Amphone match to tighten the early-exit floor, while offering it in method order
            // so ties still go to earlier methods.
            double penAmphone = parameters.AmphonePenalty;
            double amphoneSim = (1.0 - penAmphone > 0.0
                && !string.IsNullOrEmpty(query.PhoneticCode)
                && string.Equals(query.PhoneticCode, candidate.PhoneticCode, StringComparison.Ordinal))
                ? SearchParameters.ApplyPenalty(1.0, penAmphone)
                : 0.0;

            // Start floor at 0.0 (not MinWordMatchSimilarity) so IEEE-754 floor + penalty never drops exact boundary scores.
            double floor = Math.Max(best, amphoneSim);

            double penBigram = parameters.BigramPenalty;
            if (1.0 - penBigram > floor) {
                double raw = Similarity.BigramDice(query.Word, candidate.Word, Math.Min(1.0, floor + penBigram));
                if (raw > 0.0) Offer(WordMatchMethod.Bigram, SearchParameters.ApplyPenalty(raw, penBigram));
                floor = Math.Max(best, amphoneSim);
            }

            double penSorted = parameters.SortedBigramPenalty;
            if (1.0 - penSorted > floor) {
                double raw = SortedBigrams.Similarity(query.Word, candidate.Word, Math.Min(1.0, floor + penSorted));
                if (raw > 0.0) Offer(WordMatchMethod.SortedBigram, SearchParameters.ApplyPenalty(raw, penSorted));
                floor = Math.Max(best, amphoneSim);
            }

            double penEditex = parameters.EditexPenalty;
            if (1.0 - penEditex > floor) {
                double raw = Similarity.Editex(query.Word, candidate.Word, Math.Min(1.0, floor + penEditex));
                if (raw > 0.0) Offer(WordMatchMethod.Editex, SearchParameters.ApplyPenalty(raw, penEditex));
                floor = Math.Max(best, amphoneSim);
            }

            double penDamerau = parameters.DamerauPenalty;
            if (1.0 - penDamerau > floor) {
                double raw = Similarity.DamerauOSA(query.Word, candidate.Word, Math.Min(1.0, floor + penDamerau));
                if (raw > 0.0) Offer(WordMatchMethod.Damerau, SearchParameters.ApplyPenalty(raw, penDamerau));
                floor = Math.Max(best, amphoneSim);
            }

            double penJaro = parameters.JaroWinklerPenalty;
            if (1.0 - penJaro > floor) {
                double raw = Similarity.JaroWinkler(query.Word, candidate.Word, Math.Min(1.0, floor + penJaro));
                if (raw > 0.0) Offer(WordMatchMethod.JaroWinkler, SearchParameters.ApplyPenalty(raw, penJaro));
            }

            // Offered after Jaro-Winkler so ties break in MatchMethod order.
            Offer(WordMatchMethod.Amphone, amphoneSim);

            if (best <= 0.0 || best < parameters.MinWordMatchSimilarity) {
                return WordPairScore.None;
            }
            return new WordPairScore(best, bestMethod, bestReason);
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

