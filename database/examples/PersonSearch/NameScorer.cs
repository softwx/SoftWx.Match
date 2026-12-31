// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Computes how well two full names match, word by word, without needing a database.</summary>
    /// <remarks>
    /// <para>Each query word is paired with at most one candidate word so that the total similarity is as high as
    /// possible. A pair loses some similarity when its words are in different fields (given vs. family), in a different
    /// order, or when the first given name moves. The score is the paired similarity divided by a total that grows
    /// with unpaired words, minus a penalty for each unpaired full word or initial that conflicts with one on the
    /// other side. Low-weight words such as <c>"de"</c> count little and never conflict.</para>
    /// <para>When <see cref="SearchParameters.UseSpacedFusedMatching"/> is on, two adjacent words on one side may be
    /// joined to match one word on the other (<c>"mary ann"</c> and <c>"maryann"</c>).</para>
    /// </remarks>
    public static class NameScorer {
        /// <summary>Computes how well a candidate name matches a query name.</summary>
        /// <param name="queryGiven">The query's given-name words, in order.</param>
        /// <param name="queryFamily">The query's family-name words, in order.</param>
        /// <param name="candidateGiven">The candidate's given-name words, in order.</param>
        /// <param name="candidateFamily">The candidate's family-name words, in order.</param>
        /// <param name="wordScorer">The scorer used to compare single words.</param>
        /// <param name="parameters">The penalties and weights to apply. They are not validated here; call
        /// <see cref="SearchParameters.EnsureValid"/> first.</param>
        /// <param name="knownWords">Stored words looked up by word, used to give a joined spaced/fused word its stored
        /// weight and keys, or <see langword="null"/> to use the matched word's weight instead.</param>
        /// <param name="rarity">Computes <see cref="NameComparison.RarityAdjustment"/> from how common the words are in the
        /// database, or <see langword="null"/> to leave it 0. It doesn't change the name score.</param>
        /// <param name="includeWordDetails"><see langword="true"/> to also return the matched word pairs and unmatched
        /// words in <see cref="NameComparison.Details"/>; otherwise it is <see langword="null"/>.</param>
        /// <returns>The name score from 0 to 1 and the totals it was computed from.</returns>
        /// <exception cref="ArgumentNullException">Any argument other than <paramref name="knownWords"/> and
        /// <paramref name="rarity"/> is <see langword="null"/>.</exception>
        public static NameComparison Score(
            IReadOnlyList<NameWord> queryGiven,
            IReadOnlyList<NameWord> queryFamily,
            IReadOnlyList<NameWord> candidateGiven,
            IReadOnlyList<NameWord> candidateFamily,
            WordSimilarityScorer wordScorer,
            SearchParameters parameters,
            IReadOnlyDictionary<string, NameWord>? knownWords = null,
            NameRarity? rarity = null,
            bool includeWordDetails = false) {
            ArgumentNullException.ThrowIfNull(queryGiven);
            ArgumentNullException.ThrowIfNull(queryFamily);
            ArgumentNullException.ThrowIfNull(candidateGiven);
            ArgumentNullException.ThrowIfNull(candidateFamily);
            ArgumentNullException.ThrowIfNull(wordScorer);
            ArgumentNullException.ThrowIfNull(parameters);
            return Compare(
                ToTokens(queryGiven, queryFamily, parameters.InitialWeight),
                ToTokens(candidateGiven, candidateFamily, parameters.InitialWeight),
                wordScorer,
                parameters,
                knownWords,
                rarity,
                includeWordDetails);
        }

        private static List<ScoredToken> ToTokens(IReadOnlyList<NameWord> given, IReadOnlyList<NameWord> family, double initialWeight) {
            var tokens = new List<ScoredToken>(given.Count + family.Count);
            AddFieldTokens(given, NameType.Given);
            AddFieldTokens(family, NameType.Family);
            return tokens;

            void AddFieldTokens(IReadOnlyList<NameWord> words, NameType nameType) {
                for (int i = 0; i < words.Count; i++) {
                    NameWord word = words[i];
                    double effectiveWeight = word.Word.Length == 1 ? initialWeight : word.Weight;
                    tokens.Add(new ScoredToken(nameType, i + 1, effectiveWeight, word));
                }
            }
        }

        private static NameComparison Compare(
            List<ScoredToken> baseQueryTokens,
            List<ScoredToken> baseCandTokens,
            WordSimilarityScorer wordScorer,
            SearchParameters parameters,
            IReadOnlyDictionary<string, NameWord>? knownWords,
            NameRarity? rarity,
            bool includeWordDetails) {
            if (baseQueryTokens.Count == 0 || baseCandTokens.Count == 0) {
                NameMatchDetails? noDetails = includeWordDetails
                    ? new NameMatchDetails([], ExtractWords(baseQueryTokens), ExtractWords(baseCandTokens))
                    : null;
                return new NameComparison(0.0, 0.0, 0.0, 0, 0.0, 0.0, false, 0.0, noDetails);
            }

            List<ScoredToken> qTokens = baseQueryTokens;
            List<ScoredToken> cTokens = baseCandTokens;
            if (parameters.UseSpacedFusedMatching) {
                qTokens = JoinedWords.JoinNeighbors(
                    baseQueryTokens, baseCandTokens, knownWords, (joined, word) => wordScorer.InSameNameGroup(joined, word));
                cTokens = JoinedWords.JoinNeighbors(
                    baseCandTokens, qTokens, knownWords, (joined, word) => wordScorer.InSameNameGroup(word, joined));
            }

            int qCount = qTokens.Count;
            int cCount = cTokens.Count;
            double typeFactor = Math.Max(0.0, 1.0 - parameters.MismatchedNameTypePenalty);
            double posFactor = Math.Max(0.0, 1.0 - parameters.MismatchedPositionPenalty);
            double firstFactor = Math.Max(0.0, 1.0 - parameters.MismatchedFirstNamePenalty);

            PairCandidate[,] matrix = BuildAlignmentMatrix(qTokens, cTokens, wordScorer, parameters.SpacedFusedPenalty, typeFactor, posFactor);
            List<(int QIdx, int CIdx)> chosen = WordPairing.FindBest(matrix, qCount, cCount);
            if (!HasFamilyNameMatch(chosen, qTokens, cTokens, matrix) && RemoveCrossFieldInitials(matrix, qTokens, cTokens)) {
                chosen = WordPairing.FindBest(matrix, qCount, cCount);
            }
            bool isFullTranspose = IsFullFieldTranspose(chosen, qTokens, cTokens);
            int firstNamePenaltyIdx = PickFirstNamePenaltyIndex(chosen, qTokens, cTokens, matrix, isFullTranspose);

            var matchedQ = new bool[qCount];
            var matchedC = new bool[cCount];
            List<WordAlignmentDetail>? matches = includeWordDetails ? new List<WordAlignmentDetail>(chosen.Count) : null;
            double matchedScore = 0.0, pairRarityTotal = 0.0;
            bool initialForGivenName = false, fullGivenNameMatched = false;

            for (int k = 0; k < chosen.Count; k++) {
                (int qi, int ci) = chosen[k];
                matchedQ[qi] = true;
                matchedC[ci] = true;
                ScoredToken qt = qTokens[qi];
                ScoredToken ct = cTokens[ci];
                PairCandidate pc = matrix[qi, ci];

                if (pc.Method == WordMatchMethod.Initial) {
                    ScoredToken fullWord = qt.Word.Length > 1 ? qt : ct;
                    initialForGivenName |= fullWord.NameType == NameType.Given && fullWord.IsFullName;
                } else {
                    fullGivenNameMatched |= qt.NameType == NameType.Given && qt.IsFullName
                        && ct.NameType == NameType.Given && ct.IsFullName;
                }

                bool applyFirstPenalty = k == firstNamePenaltyIdx;
                bool applyPosPenalty = !applyFirstPenalty
                    && (qt.NameType == ct.NameType || isFullTranspose)
                    && IsOutOfOrder(k, chosen, qTokens, cTokens, isFullTranspose);
                double finalFactor = (qt.NameType != ct.NameType ? typeFactor : 1.0)
                    * (applyFirstPenalty ? firstFactor : applyPosPenalty ? posFactor : 1.0);

                double finalAlignedSim = Math.Round(pc.BaseSimilarity * finalFactor, SearchConstants.ScoreRoundingDecimals);
                matchedScore += finalAlignedSim * pc.EffectiveWeight;
                // A name is just as rare in the wrong place, so the penalties for that don't apply here.
                double rarityAdjustment = rarity?.ForPair(qt, ct, pc.BaseSimilarity) ?? 0.0;
                pairRarityTotal += rarityAdjustment;
                matches?.Add(new WordAlignmentDetail(
                    qt.Word,
                    qt.NameType,
                    qt.Position,
                    ct.Word,
                    ct.NameType,
                    ct.Position,
                    pc.BaseSimilarity,
                    finalAlignedSim,
                    pc.EffectiveWeight,
                    pc.Method,
                    pc.GroupReason,
                    pc.IsSpacedFused,
                    UsedFirstNamePenalty: applyFirstPenalty,
                    UsedPositionPenalty: applyPosPenalty,
                    RarityAdjustment: rarityAdjustment));
            }

            // Each name's total is the weight of all its words, however they were matched. A full word matched only by an
            // initial still counts in full, so the part of it that isn't confirmed lowers the score a little.
            double queryWeight = TotalWeight(qTokens);
            double candidateWeight = TotalWeight(cTokens);
            double denom = ComputeBlendedDenominator(Math.Min(queryWeight, candidateWeight), Math.Max(queryWeight, candidateWeight));

            // Unmatched words on both sides of the same field pair off as conflicts. The rest are only missing from the
            // other name, and cost less the more words matched. An initial counts as much as a full word here, because A
            // can't stand for Robert.
            UnmatchedCounts unmatchedQ = CountUnmatched(qTokens, matchedQ);
            UnmatchedCounts unmatchedC = CountUnmatched(cTokens, matchedC);
            int conflictCount = Math.Min(unmatchedQ.Given, unmatchedC.Given) + Math.Min(unmatchedQ.Family, unmatchedC.Family);
            int missingWords = Math.Abs(unmatchedQ.Given - unmatchedC.Given) + Math.Abs(unmatchedQ.Family - unmatchedC.Family);
            double mismatchedPenalty = conflictCount * parameters.MismatchedWordPenalty;
            double unmatchedPenalty = missingWords * parameters.UnmatchedWordPenalty / Math.Max(1, chosen.Count);

            double baseNameScore = denom > 0.0 ? Math.Min(1.0, matchedScore / denom) : 0.0;
            double finalScore = Math.Clamp(
                Math.Round(baseNameScore - mismatchedPenalty - unmatchedPenalty, SearchConstants.ScoreRoundingDecimals),
                0.0,
                1.0);

            NameMatchDetails? details = matches == null
                ? null
                : new NameMatchDetails(matches, UnmatchedWords(qTokens, matchedQ), UnmatchedWords(cTokens, matchedC));
            return new NameComparison(
                finalScore,
                matchedScore,
                denom,
                conflictCount,
                mismatchedPenalty,
                unmatchedPenalty,
                GivenNameUnconfirmed: initialForGivenName && !fullGivenNameMatched,
                NameRarity.ForName(pairRarityTotal),
                details);
        }

        // Whether a full family name on either side is matched, and not just by an initial.
        private static bool HasFamilyNameMatch(
            List<(int QIdx, int CIdx)> chosen,
            List<ScoredToken> qTokens,
            List<ScoredToken> cTokens,
            PairCandidate[,] matrix) {
            foreach ((int qi, int ci) in chosen) {
                if (matrix[qi, ci].Method == WordMatchMethod.Initial) continue;
                if (IsFamilyName(qTokens[qi]) || IsFamilyName(cTokens[ci])) return true;
            }
            return false;

            static bool IsFamilyName(ScoredToken token) => token.NameType == NameType.Family && token.IsFullName;
        }

        // Takes out the matches of an initial with a name in the other field, and returns whether there were any. The G in
        // Maria G Lopez can stand for the family name in Maria Garcia Lopez, because Lopez matches too. But in Michael R Spencer
        // and Michael Resto, matching the R would hide that the family names are different.
        private static bool RemoveCrossFieldInitials(PairCandidate[,] matrix, List<ScoredToken> qTokens, List<ScoredToken> cTokens) {
            bool removed = false;
            for (int i = 0; i < qTokens.Count; i++) {
                for (int j = 0; j < cTokens.Count; j++) {
                    if (matrix[i, j].Method != WordMatchMethod.Initial || qTokens[i].NameType == cTokens[j].NameType) continue;
                    matrix[i, j] = default;
                    removed = true;
                }
            }
            return removed;
        }

        // Whether a matched pair comes before another one in one name but after it in the other. A word isn't out of order
        // just because one before it is missing, or is in the other field (Maria Garcia | Lopez, Maria | Garcia Lopez).
        // Low-weight words don't count as the other pair, because a suffix is often put after either the given or family names.
        private static bool IsOutOfOrder(
            int pairIdx,
            List<(int QIdx, int CIdx)> chosen,
            List<ScoredToken> qTokens,
            List<ScoredToken> cTokens,
            bool isFullTranspose) {
            (int qi, int ci) = chosen[pairIdx];
            for (int k = 0; k < chosen.Count; k++) {
                (int otherQ, int otherC) = chosen[k];
                if ((otherQ < qi) == (otherC < ci)) continue;
                // When the two fields are swapped, only the order inside each one means anything.
                if (isFullTranspose && qTokens[otherQ].NameType != qTokens[qi].NameType) continue;
                if (qTokens[otherQ].IsPenalizedWhenUnmatched && cTokens[otherC].IsPenalizedWhenUnmatched) return true;
            }
            return false;
        }

        // Detects a full Given <-> Family transpose: every matched word crossed fields and both directions are present.
        private static bool IsFullFieldTranspose(
            List<(int QIdx, int CIdx)> chosen,
            List<ScoredToken> qTokens,
            List<ScoredToken> cTokens) {
            if (chosen.Count == 0) return false;
            bool hasGivenToFamily = false;
            bool hasFamilyToGiven = false;
            foreach ((int qi, int ci) in chosen) {
                ScoredToken qt = qTokens[qi];
                ScoredToken ct = cTokens[ci];
                if (qt.NameType == ct.NameType) return false;
                if (qt.NameType == NameType.Given) hasGivenToFamily = true;
                else hasFamilyToGiven = true;
            }
            return hasGivenToFamily && hasFamilyToGiven;
        }

        private static double TotalWeight(List<ScoredToken> tokens) {
            double total = 0.0;
            foreach (ScoredToken token in tokens) total += token.EffectiveWeight;
            return total;
        }

        // Keeps the denominator close to the smaller weight, because extra words in the longer name are usually just
        // missing from the other one, not wrong.
        private static double ComputeBlendedDenominator(double minW, double maxW) {
            if (minW <= 0.0 || maxW <= 0.0) return 0.0;
            double cMin = Math.Max(1.0, minW);
            double cMax = Math.Max(1.0, maxW);
            return minW + (cMax - cMin) / (cMin * cMax);
        }

        private static PairCandidate[,] BuildAlignmentMatrix(
            List<ScoredToken> qTokens,
            List<ScoredToken> cTokens,
            WordSimilarityScorer wordScorer,
            double spacedFusedPenalty,
            double typeFactor,
            double posFactor) {
            int qCount = qTokens.Count;
            int cCount = cTokens.Count;
            var matrix = new PairCandidate[qCount, cCount];

            for (int i = 0; i < qCount; i++) {
                ScoredToken qt = qTokens[i];
                for (int j = 0; j < cCount; j++) {
                    ScoredToken ct = cTokens[j];
                    WordPairScore raw = wordScorer.Score(qt.Info, ct.Info);
                    if (raw.Similarity <= 0.0) continue;

                    bool isSpacedFused = qt.IsVirtualFused || ct.IsVirtualFused;
                    double baseSim = isSpacedFused
                        ? SearchParameters.ApplyPenalty(raw.Similarity, spacedFusedPenalty)
                        : raw.Similarity;
                    if (baseSim <= 0.0) continue;

                    // This is only for choosing the pairs, so that words in the same position are preferred. The penalty itself
                    // depends on the order of the pairs chosen (see IsOutOfOrder).
                    bool sameType = qt.NameType == ct.NameType;
                    int posDelta = sameType ? Math.Abs(qt.Position - ct.Position) : 0;
                    double alignFactor = !sameType
                        ? typeFactor
                        : (posDelta == 0 ? 1.0 : posFactor);

                    double alignedSim = Math.Round(baseSim * alignFactor, SearchConstants.ScoreRoundingDecimals);
                    if (alignedSim <= 0.0) continue;

                    double pairWeight = Math.Min(qt.EffectiveWeight, ct.EffectiveWeight);
                    double contribution = alignedSim * pairWeight;
                    if (contribution <= 0.0) continue;

                    matrix[i, j] = new PairCandidate(
                        baseSim,
                        pairWeight,
                        contribution,
                        sameType,
                        posDelta,
                        raw.Method,
                        raw.GroupReason,
                        isSpacedFused);
                }
            }
            return matrix;
        }

        // Picks at most ONE matched pair to receive MismatchedFirstNamePenalty so F M <-> M F isn't penalized twice
        // and Score(A, B) == Score(B, A) stays strictly symmetric (highest baseSim*weight, then symmetric word pair).
        private static int PickFirstNamePenaltyIndex(
            List<(int QIdx, int CIdx)> chosen,
            List<ScoredToken> qTokens,
            List<ScoredToken> cTokens,
            PairCandidate[,] matrix,
            bool isFullTranspose) {
            int firstNamePenaltyIdx = -1;
            double bestFirstKey = -1.0;
            string bestWordMin = "";
            string bestWordMax = "";
            for (int k = 0; k < chosen.Count; k++) {
                (int qi, int ci) = chosen[k];
                ScoredToken qt = qTokens[qi];
                ScoredToken ct = cTokens[ci];
                if (qt.Position == ct.Position) continue;
                bool isFirstNameMove = isFullTranspose
                    ? (qt.Position == 1 || ct.Position == 1)
                    : (qt.NameType == NameType.Given
                        && ct.NameType == NameType.Given
                        && (qt.Position == 1 || ct.Position == 1));
                if (!isFirstNameMove) continue;

                PairCandidate pc = matrix[qi, ci];
                double key = pc.BaseSimilarity * pc.EffectiveWeight;
                (string wMin, string wMax) = string.CompareOrdinal(qt.Word, ct.Word) <= 0
                    ? (qt.Word, ct.Word)
                    : (ct.Word, qt.Word);
                if (firstNamePenaltyIdx < 0 || IsBetterFirstNameTieBreak(key, wMin, wMax, bestFirstKey, bestWordMin, bestWordMax)) {
                    firstNamePenaltyIdx = k;
                    bestFirstKey = key;
                    bestWordMin = wMin;
                    bestWordMax = wMax;
                }
            }
            return firstNamePenaltyIdx;
        }

        // Higher baseSim*weight wins (within WordPairing.ScoreTieTolerance); ties broken by ordinal (min, max) word pair for symmetry.
        private static bool IsBetterFirstNameTieBreak(
            double key,
            string wordMin,
            string wordMax,
            double bestKey,
            string bestWordMin,
            string bestWordMax) {
            if (key > bestKey + WordPairing.ScoreTieTolerance) return true;
            if (Math.Abs(key - bestKey) > WordPairing.ScoreTieTolerance) return false;
            int minCmp = string.CompareOrdinal(wordMin, bestWordMin);
            return minCmp < 0 || (minCmp == 0 && string.CompareOrdinal(wordMax, bestWordMax) < 0);
        }

        // Counts the unmatched words that are penalized (full words and initials, not low-weight particles) in each field.
        private static UnmatchedCounts CountUnmatched(List<ScoredToken> tokens, bool[] matched) {
            int given = 0, family = 0;
            for (int i = 0; i < tokens.Count; i++) {
                if (matched[i]) continue;
                ScoredToken tok = tokens[i];
                if (!tok.IsPenalizedWhenUnmatched) continue;
                if (tok.NameType == NameType.Given) given++;
                else family++;
            }
            return new UnmatchedCounts(given, family);
        }

        private static List<string> UnmatchedWords(List<ScoredToken> tokens, bool[] matched) {
            var words = new List<string>();
            for (int i = 0; i < tokens.Count; i++) {
                if (!matched[i]) words.Add(tokens[i].Word);
            }
            return words;
        }

        private static List<string> ExtractWords(List<ScoredToken> tokens) {
            var list = new List<string>(tokens.Count);
            foreach (ScoredToken t in tokens) list.Add(t.Word);
            return list;
        }

        private readonly record struct UnmatchedCounts(int Given, int Family);
    }
}
