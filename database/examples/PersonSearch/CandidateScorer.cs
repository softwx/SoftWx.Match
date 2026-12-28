// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Diagnostics;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Scores the candidates found by <see cref="CandidateBlocker"/> (Stage 2), combining birthdate and name
    /// similarity into one score and a <see cref="MatchTier"/>, and sorts them best first.</summary>
    public static class CandidateScorer {
        /// <summary>Scores and sorts the candidates of a Stage 1 result.</summary>
        /// <remarks>Each candidate is scored by its best-matching name (see <see cref="NameScorer"/>), and its
        /// birthdate score comes from the birthdate variant that found it. A name matched only by an initial standing in
        /// for a full given name is never Solid, whatever its score. In a database with enough people, matches on rare
        /// names score a little higher and matches on common ones a little lower (see <see cref="NameRarity"/>).
        /// Candidates are sorted by tier, then score; ties are broken by name score, then birthdate score, then lowest
        /// <c>PersonId</c>.</remarks>
        /// <param name="database">The database the candidates came from.</param>
        /// <param name="query">The search that produced <paramref name="blocked"/>.</param>
        /// <param name="blocked">The Stage 1 result to score.</param>
        /// <param name="parameters">The scoring settings.</param>
        /// <param name="output">What to return beyond the Solid and Possible candidates and their scores.</param>
        /// <returns>The scored candidates, best first, with tier counts and timing.</returns>
        /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="parameters"/> are not valid.</exception>
        public static ScoredSearchResult Score(
            ISearchDatabase database,
            SearchQuery query,
            BlockingResult blocked,
            SearchParameters parameters,
            SearchOutput output = SearchOutput.MatchesOnly) {
            ArgumentNullException.ThrowIfNull(database);
            ArgumentNullException.ThrowIfNull(query);
            ArgumentNullException.ThrowIfNull(blocked);
            ArgumentNullException.ThrowIfNull(parameters);
            parameters.EnsureValid();

            var watch = Stopwatch.StartNew();
            if (blocked.Candidates.Count == 0) {
                return new ScoredSearchResult(blocked, [], watch.Elapsed, 0, 0, 0);
            }

            bool hasDob = query.Birthdate.HasValue;
            bool hasName = blocked.StandardizedGiven.Length > 0 || blocked.StandardizedFamily.Length > 0;

            List<NameWord> queryGiven = [];
            List<NameWord> queryFamily = [];
            Dictionary<string, NameWord> knownWords = new(StringComparer.Ordinal);
            Dictionary<int, (List<NameWord> Given, List<NameWord> Family)> candidateWordsByNameId = [];
            WordSimilarityScorer? wordScorer = null;
            NameRarity? rarity = null;

            if (hasName) {
                string[] givenWords = PersonNameDatabase.SplitWords(blocked.StandardizedGiven);
                string[] familyWords = PersonNameDatabase.SplitWords(blocked.StandardizedFamily);

                var probeWords = new HashSet<string>(StringComparer.Ordinal);
                AddProbeWords(givenWords, parameters.UseSpacedFusedBlocking, probeWords);
                AddProbeWords(familyWords, parameters.UseSpacedFusedBlocking, probeWords);
                foreach (NameWordRow row in database.FindWords(probeWords).Values) {
                    knownWords[row.Word] = new NameWord(row.Word, row.Simplified, row.PhoneticCode, row.Weight, row.Frequency);
                }

                queryGiven = ToNameWords(givenWords, knownWords);
                queryFamily = ToNameWords(familyWords, knownWords);

                var personNameIds = new List<int>(blocked.Candidates.Count);
                foreach (CandidatePerson person in blocked.Candidates) {
                    foreach (CandidateName name in person.AllNames) {
                        personNameIds.Add(name.PersonNameId);
                    }
                }
                candidateWordsByNameId = database.GetNameWords(personNameIds);

                // The words looked up include neighbors joined, which can match through a name group too.
                var querySimplifiedKeys = new HashSet<string>(StringComparer.Ordinal);
                foreach (string word in probeWords) {
                    if (!WordMatchingRules.CanUseNameGroup(word)) continue;
                    querySimplifiedKeys.Add(knownWords.TryGetValue(word, out NameWord known)
                        ? known.Simplified
                        : PersonNameDatabase.SimplifiedKey(word));
                }
                Dictionary<(string QuerySimplified, string CandidateSimplified), GroupLink> groupLinks =
                    database.GetGroupLinks(querySimplifiedKeys, parameters.GetEnabledGroupReasons());

                wordScorer = WordSimilarityScorer.CreateDefault(parameters, groupLinks.Count > 0 ? groupLinks : null);
                rarity = NameRarity.Create(database.CountPeople(), parameters);
            }

            bool includeNonMatches = output.HasFlag(SearchOutput.NonMatches);
            bool includeWordDetails = output.HasFlag(SearchOutput.WordDetails);
            var scored = new List<ScoredCandidate>(blocked.Candidates.Count);
            int solidCount = 0, possibleCount = 0, noMatchCount = 0;

            foreach (CandidatePerson person in blocked.Candidates) {
                double? dobScore = hasDob ? (person.BirthdateMatch?.Score ?? 0.0) : null;
                CandidateName? bestName = null;
                NameComparison? bestComparison = null;
                (double composite, MatchTier tier) = CombineScores(dobScore, hasName ? 0.0 : null, parameters);

                if (hasName) {
                    foreach (CandidateName candName in person.AllNames) {
                        (List<NameWord> Given, List<NameWord> Family) candWords =
                            candidateWordsByNameId.TryGetValue(candName.PersonNameId, out var words) ? words : ([], []);
                        NameComparison current = NameScorer.Score(
                            queryGiven, queryFamily, candWords.Given, candWords.Family, wordScorer!, parameters, knownWords, rarity);
                        (double currentComposite, MatchTier currentTier) = CombineScores(
                            dobScore, current.Score, parameters, current.RarityAdjustment);
                        if (currentTier == MatchTier.Solid && current.GivenNameUnconfirmed) currentTier = MatchTier.Possible;
                        // Within a tier the higher score wins, then the higher name score, then the lower PersonNameId.
                        if (bestComparison == null
                            || currentTier < tier
                            || (currentTier == tier && (currentComposite, current.Score, -candName.PersonNameId)
                                .CompareTo((composite, bestComparison.Score, -bestName!.PersonNameId)) > 0)) {
                            bestName = candName;
                            bestComparison = current;
                            composite = currentComposite;
                            tier = currentTier;
                        }
                    }
                }
                double? nameScore = hasName ? bestComparison?.Score ?? 0.0 : null;
                double rarityAdjustment = Math.Round(
                    composite - CombineScores(dobScore, nameScore, parameters).Score, SearchConstants.ScoreRoundingDecimals);

                switch (tier) {
                    case MatchTier.Solid: solidCount++; break;
                    case MatchTier.Possible: possibleCount++; break;
                    default: noMatchCount++; break;
                }
                if (tier == MatchTier.NoMatch && !includeNonMatches) continue;

                // The best name was chosen without word details; only its breakdown is built, and only when asked for.
                // Rescoring is cheap because the word scorer remembers the word pairs it has already scored.
                if (includeWordDetails && bestName != null) {
                    (List<NameWord> Given, List<NameWord> Family) bestWords =
                        candidateWordsByNameId.TryGetValue(bestName.PersonNameId, out var w) ? w : ([], []);
                    bestComparison = NameScorer.Score(
                        queryGiven, queryFamily, bestWords.Given, bestWords.Family, wordScorer!, parameters, knownWords, rarity,
                        includeWordDetails: true);
                }
                scored.Add(new ScoredCandidate(person, bestName, bestComparison, dobScore, nameScore, composite, rarityAdjustment, tier));
            }

            scored.Sort(static (a, b) => {
                int cmp = a.Tier.CompareTo(b.Tier);
                if (cmp != 0) return cmp;
                cmp = b.CompositeScore.CompareTo(a.CompositeScore);
                if (cmp != 0) return cmp;
                cmp = (b.NameScore ?? -1.0).CompareTo(a.NameScore ?? -1.0);
                if (cmp != 0) return cmp;
                cmp = (b.BirthdateScore ?? -1.0).CompareTo(a.BirthdateScore ?? -1.0);
                if (cmp != 0) return cmp;
                return a.Candidate.PersonId.CompareTo(b.Candidate.PersonId);
            });

            return new ScoredSearchResult(blocked, scored, watch.Elapsed, solidCount, possibleCount, noMatchCount);
        }

        /// <summary>Combines a birthdate score and a name score into one score and its tier.</summary>
        /// <remarks>When both scores are given they are weighted by <see cref="SearchParameters.BirthdateWeight"/>
        /// and <see cref="SearchParameters.NameWeight"/>; when only one is given it is used alone. If everything given
        /// matched perfectly, the score stays 1 whatever <paramref name="rarityAdjustment"/> is. Otherwise the adjustment
        /// raises it by at most half of the gap to 1, so that only a perfect match scores 1.
        /// The tier comes from the score alone, without the check <see cref="Score"/> makes on given names.</remarks>
        /// <param name="birthdateScore">The birthdate score from 0 to 1, or <see langword="null"/> if the search had no
        /// birthdate.</param>
        /// <param name="nameScore">The name score from 0 to 1, or <see langword="null"/> if the search had no name.</param>
        /// <param name="parameters">The weights and tier thresholds.</param>
        /// <param name="rarityAdjustment">The name's <see cref="NameComparison.RarityAdjustment"/>, added to the combined
        /// score.</param>
        /// <returns>The combined score from 0 to 1 and its tier.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
        public static (double Score, MatchTier Tier) CombineScores(
            double? birthdateScore,
            double? nameScore,
            SearchParameters parameters,
            double rarityAdjustment = 0.0) {
            ArgumentNullException.ThrowIfNull(parameters);
            double raw = (birthdateScore, nameScore) switch {
                (double d, double n) => parameters.BirthdateWeight * d + parameters.NameWeight * n,
                (double d, null) => d,
                (null, double n) => n,
                _ => 0.0
            };
            double score = Math.Clamp(Math.Round(raw, SearchConstants.ScoreRoundingDecimals), 0.0, 1.0);
            score = NameRarity.AdjustScore(score, rarityAdjustment);
            MatchTier tier = score >= parameters.SolidMatchThreshold ? MatchTier.Solid
                : score >= parameters.PossibleMatchThreshold ? MatchTier.Possible
                : MatchTier.NoMatch;
            return (score, tier);
        }

        // Adds each word, plus each adjacent pair joined (when spaced/fused matching is on), to the exact-lookup set.
        private static void AddProbeWords(string[] words, bool includeFused, HashSet<string> target) {
            for (int i = 0; i < words.Length; i++) {
                target.Add(words[i]);
                if (includeFused && i + 1 < words.Length && WordMatchingRules.CanBeJoined(words[i]) && WordMatchingRules.CanBeJoined(words[i + 1])) {
                    target.Add(words[i] + words[i + 1]);
                }
            }
        }

        // Uses the stored word when the database has it, else computes its keys with weight 1.
        private static List<NameWord> ToNameWords(string[] words, Dictionary<string, NameWord> knownWords) {
            var list = new List<NameWord>(words.Length);
            foreach (string word in words) {
                list.Add(knownWords.TryGetValue(word, out NameWord known) ? known : NameWord.Create(word));
            }
            return list;
        }
    }
}
