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

    /// <summary>Computes how similar two standardized name words are. It handles exact matches and initials itself, and
    /// for two full words keeps the best result of its <see cref="IWordComparison"/> list.</summary>
    /// <remarks>
    /// <para>Results below <see cref="SearchParameters.MinWordMatchSimilarity"/> count as no match.</para>
    /// <para>An instance remembers the pairs it has scored, so use one per search (or per batch of comparisons with
    /// the same settings). It is not thread-safe.</para>
    /// </remarks>
    public sealed class WordSimilarityScorer {
        private readonly IReadOnlyList<IWordComparison> comparisons;
        private readonly double initialSimilarity;
        private readonly double minSimilarity;
        private readonly Dictionary<(string QueryWord, string CandidateWord), WordPairScore> pairCache = new();

        /// <summary>Initializes a scorer that uses the given comparisons.</summary>
        /// <param name="parameters">The settings that give the similarity of an initial and the minimum similarity.</param>
        /// <param name="comparisons">The ways to compare two full words. The best result wins, and the earlier comparison
        /// wins a tie. Put the fastest first, so that slower ones can stop early.</param>
        /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
        public WordSimilarityScorer(SearchParameters parameters, IReadOnlyList<IWordComparison> comparisons) {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentNullException.ThrowIfNull(comparisons);
            this.comparisons = comparisons;
            initialSimilarity = SearchParameters.ApplyPenalty(1.0, parameters.ShortKey1Penalty);
            minSimilarity = parameters.MinWordMatchSimilarity;
        }

        /// <summary>Creates a scorer with the comparisons this example uses. To add, replace, or drop one, change the list
        /// here.</summary>
        /// <param name="parameters">The settings that give each comparison's penalty.</param>
        /// <param name="groupLinks">Reviewed name-group links keyed by the query word's and candidate word's simplified
        /// keys (see <see cref="ISearchDatabase.GetGroupLinks"/>), or <see langword="null"/> to skip name groups.</param>
        /// <returns>The scorer.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
        public static WordSimilarityScorer CreateDefault(
            SearchParameters parameters,
            IReadOnlyDictionary<(string QuerySimplified, string CandidateSimplified), GroupLink>? groupLinks) {
            ArgumentNullException.ThrowIfNull(parameters);
            return new WordSimilarityScorer(parameters, [
                new SimplifiedNameComparison(parameters.SimplifiedNamePenalty, parameters.ShortKeyPenalty),
                new NameGroupComparison(groupLinks, parameters.NameGroupPenalty, parameters.ShortKeyPenalty),
                new AmphoneComparison(parameters.AmphonePenalty),
                new SpellingComparison(WordMatchMethod.Damerau, Similarity.DamerauOSA, parameters.DamerauPenalty)
            ]);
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
            if (!pairCache.TryGetValue(cacheKey, out WordPairScore score)) {
                bool hasInitial = query.Word.Length == 1 || candidate.Word.Length == 1;
                score = hasInitial ? CompareInitial(query.Word, candidate.Word) : CompareFullWords(query, candidate);
                if (score.Similarity < minSimilarity) score = WordPairScore.None;
                pairCache[cacheKey] = score;
            }
            return score;
        }

        // An initial matches only a word that starts with it, never a letter inside the word.
        private WordPairScore CompareInitial(string query, string candidate) =>
            initialSimilarity > 0.0 && char.IsLetter(query[0]) && query[0] == candidate[0]
                ? new WordPairScore(initialSimilarity, WordMatchMethod.Initial)
                : WordPairScore.None;

        private WordPairScore CompareFullWords(NameWord query, NameWord candidate) {
            WordPairScore best = WordPairScore.None;
            foreach (IWordComparison comparison in comparisons) {
                WordPairScore score = comparison.Compare(query, candidate, best.Similarity);
                if (score.Similarity > best.Similarity) best = score;
            }
            return best;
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

