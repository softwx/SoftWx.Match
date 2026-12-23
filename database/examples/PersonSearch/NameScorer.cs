// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Computes how well two full names match, word by word, without needing a database.</summary>
    /// <remarks>
    /// <para>Each query word is paired with at most one candidate word so that the total similarity is as high as
    /// possible. A pair loses some similarity when its words are in different fields (given vs. family), in different
    /// positions, or when the first given name moves. The score is the paired similarity divided by a total that grows
    /// with unpaired words, minus a penalty for each unpaired full word or initial that conflicts with one on the
    /// other side. Low-weight words such as <c>"de"</c> count little and never conflict.</para>
    /// <para>When <see cref="SearchParameters.UseSpacedFusedBlocking"/> is on, two adjacent words on one side may be
    /// joined to match one word on the other (<c>"mary ann"</c> and <c>"maryann"</c>).</para>
    /// </remarks>
    public static class NameScorer {
        // The longest name, in words (given and family together), that gets the best possible pairing of its words.
        // Finding it takes twice as long for each added word, so longer names use a faster way that can miss the best.
        private const int MaxWordsForBestPairing = 12;

        // Scores this close count as equal. Adding the same numbers in a different order can change the last digits, and
        // that must not decide which words are paired.
        private const double ScoreTieTolerance = 1e-12;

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
        /// <param name="includeWordDetails"><see langword="true"/> to also return the matched word pairs and unmatched
        /// words in <see cref="NameComparison.Details"/>; otherwise it is <see langword="null"/>.</param>
        /// <returns>The name score from 0 to 1 and the totals it was computed from.</returns>
        /// <exception cref="ArgumentNullException">Any argument other than <paramref name="knownWords"/> is
        /// <see langword="null"/>.</exception>
        public static NameComparison Score(
            IReadOnlyList<NameWord> queryGiven,
            IReadOnlyList<NameWord> queryFamily,
            IReadOnlyList<NameWord> candidateGiven,
            IReadOnlyList<NameWord> candidateFamily,
            WordSimilarityScorer wordScorer,
            SearchParameters parameters,
            IReadOnlyDictionary<string, NameWord>? knownWords = null,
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

        // Aligns the query tokens against the candidate tokens, applying spaced/fused collapsing, alignment penalties,
        // denominator blending, and per-field conflicting-word penalties.
        private static NameComparison Compare(
            List<ScoredToken> baseQueryTokens,
            List<ScoredToken> baseCandTokens,
            WordSimilarityScorer wordScorer,
            SearchParameters parameters,
            IReadOnlyDictionary<string, NameWord>? knownWords,
            bool includeWordDetails) {
            if (baseQueryTokens.Count == 0 || baseCandTokens.Count == 0) {
                NameMatchDetails? noDetails = includeWordDetails
                    ? new NameMatchDetails([], ExtractWords(baseQueryTokens), ExtractWords(baseCandTokens))
                    : null;
                return new NameComparison(0.0, 0.0, 0.0, 0.0, 0.0, 0.0, false, noDetails);
            }

            List<ScoredToken> qTokens = baseQueryTokens;
            List<ScoredToken> cTokens = baseCandTokens;
            if (parameters.UseSpacedFusedBlocking) {
                qTokens = TryCollapseAdjacentPairs(baseQueryTokens, baseCandTokens, knownWords);
                cTokens = TryCollapseAdjacentPairs(baseCandTokens, qTokens, knownWords);
            }

            int qCount = qTokens.Count;
            int cCount = cTokens.Count;
            double typeFactor = Math.Max(0.0, 1.0 - parameters.MismatchedNameTypePenalty);
            double posFactor = Math.Max(0.0, 1.0 - parameters.MismatchedPositionPenalty);
            double firstFactor = Math.Max(0.0, 1.0 - parameters.MismatchedFirstNamePenalty);

            PairCandidate[,] matrix = BuildAlignmentMatrix(qTokens, cTokens, wordScorer, parameters.SpacedFusedPenalty, typeFactor, posFactor);
            List<(int QIdx, int CIdx)> chosen = FindBestAssignment(matrix, qCount, cCount);
            bool isFullTranspose = IsFullFieldTranspose(chosen, qTokens, cTokens);
            int firstNamePenaltyIdx = PickFirstNamePenaltyIndex(chosen, qTokens, cTokens, matrix, isFullTranspose);

            var matchedQ = new bool[qCount];
            var matchedC = new bool[cCount];
            List<WordAlignmentDetail>? matches = includeWordDetails ? new List<WordAlignmentDetail>(chosen.Count) : null;
            double matchedScore = 0.0;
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
                bool applyPosPenalty = !applyFirstPenalty && qt.Position != ct.Position && (qt.NameType == ct.NameType || isFullTranspose);
                double finalFactor = (qt.NameType != ct.NameType ? typeFactor : 1.0)
                    * (applyFirstPenalty ? firstFactor : applyPosPenalty ? posFactor : 1.0);

                double finalAlignedSim = Math.Round(pc.BaseSimilarity * finalFactor, SearchConstants.ScoreRoundingDecimals);
                matchedScore += finalAlignedSim * pc.EffectiveWeight;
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
                    UsedPositionPenalty: applyPosPenalty));
            }

            // Each name's total is the weight of all its words, however they were matched. A full word matched only by an
            // initial still counts in full, so the part of it that isn't confirmed lowers the score a little.
            double queryWeight = TotalWeight(qTokens);
            double candidateWeight = TotalWeight(cTokens);
            double denom = ComputeBlendedDenominator(Math.Min(queryWeight, candidateWeight), Math.Max(queryWeight, candidateWeight));

            // Unmatched words on both sides of the same field pair off as conflicts. The rest are only missing from the
            // other name, and cost less the more words matched.
            UnmatchedTotals unmatchedQ = SumUnmatched(qTokens, matchedQ);
            UnmatchedTotals unmatchedC = SumUnmatched(cTokens, matchedC);
            double conflictWeight = Math.Min(unmatchedQ.GivenWeight, unmatchedC.GivenWeight)
                + Math.Min(unmatchedQ.FamilyWeight, unmatchedC.FamilyWeight);
            int missingWords = Math.Abs(unmatchedQ.GivenCount - unmatchedC.GivenCount)
                + Math.Abs(unmatchedQ.FamilyCount - unmatchedC.FamilyCount);
            double mismatchedPenalty = conflictWeight * parameters.MismatchedWordPenalty;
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
                conflictWeight,
                mismatchedPenalty,
                unmatchedPenalty,
                GivenNameUnconfirmed: initialForGivenName && !fullGivenNameMatched,
                details);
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
        // missing from the other one, not wrong: min + (max(1, max) - max(1, min)) / (max(1, min) * max(1, max)).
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

        // Higher baseSim*weight wins (within ScoreTieTolerance); ties broken by ordinal (min, max) word pair for symmetry.
        private static bool IsBetterFirstNameTieBreak(
            double key,
            string wordMin,
            string wordMax,
            double bestKey,
            string bestWordMin,
            string bestWordMax) {
            if (key > bestKey + ScoreTieTolerance) return true;
            if (Math.Abs(key - bestKey) > ScoreTieTolerance) return false;
            int minCmp = string.CompareOrdinal(wordMin, bestWordMin);
            return minCmp < 0 || (minCmp == 0 && string.CompareOrdinal(wordMax, bestWordMax) < 0);
        }

        // Totals the unmatched words that are penalized (full words and initials, not low-weight particles) in each field.
        private static UnmatchedTotals SumUnmatched(
            List<ScoredToken> tokens,
            bool[] matched) {
            double givenWeight = 0.0, familyWeight = 0.0;
            int givenCount = 0, familyCount = 0;
            for (int i = 0; i < tokens.Count; i++) {
                if (matched[i]) continue;
                ScoredToken tok = tokens[i];
                if (!tok.IsPenalizedWhenUnmatched) continue;
                if (tok.NameType == NameType.Given) {
                    givenWeight += tok.EffectiveWeight;
                    givenCount++;
                } else {
                    familyWeight += tok.EffectiveWeight;
                    familyCount++;
                }
            }
            return new UnmatchedTotals(givenWeight, givenCount, familyWeight, familyCount);
        }

        private static List<string> UnmatchedWords(List<ScoredToken> tokens, bool[] matched) {
            var words = new List<string>();
            for (int i = 0; i < tokens.Count; i++) {
                if (!matched[i]) words.Add(tokens[i].Word);
            }
            return words;
        }

        // Collapses non-overlapping adjacent multi-letter pairs (a[i], a[i+1]) within the same field into a virtual
        // fused token when the fused word matches a token in 'other' via Exact or SimplifiedName and neither half has
        // an exact match to a different token in 'other'. Single-letter initials are never fused (matching Stage 1).
        private static List<ScoredToken> TryCollapseAdjacentPairs(
            List<ScoredToken> source,
            List<ScoredToken> other,
            IReadOnlyDictionary<string, NameWord>? knownWords) {
            if (source.Count < 2 || other.Count == 0) return source;

            List<ScoredToken>? collapsed = null;
            int i = 0;
            while (i < source.Count) {
                if (i + 1 < source.Count
                    && source[i].NameType == source[i + 1].NameType
                    && source[i].Word.Length > 1
                    && source[i + 1].Word.Length > 1) {
                    ScoredToken left = source[i];
                    ScoredToken right = source[i + 1];

                    string fusedWord = left.Word + right.Word;
                    NameWord? fusedKnown = knownWords != null && knownWords.TryGetValue(fusedWord, out NameWord known) ? known : null;
                    string fusedSimp = fusedKnown?.Simplified ?? PersonNameDatabase.SimplifiedKey(fusedWord);

                    int matchIdx = FindFusedTargetIndex(other, fusedWord, fusedSimp);
                    if (matchIdx >= 0
                        && !HasOtherExactMatch(other, left.Word, matchIdx)
                        && !HasOtherExactMatch(other, right.Word, matchIdx)) {
                        if (collapsed == null) {
                            collapsed = new List<ScoredToken>(source.Count - 1);
                            for (int k = 0; k < i; k++) collapsed.Add(source[k]);
                        }
                        // Prefer the fused word's stored weight (from knownWords, else the matched target's, e.g. delos = 0.3).
                        ScoredToken target = other[matchIdx];
                        double dbWeight = fusedKnown?.Weight ?? target.DbWeight;
                        string? phonetic = fusedKnown?.PhoneticCode ?? PersonNameDatabase.PhoneticCode(fusedWord);
                        collapsed.Add(new ScoredToken(
                            left.NameType,
                            left.Position,
                            dbWeight,
                            new NameWord(fusedWord, fusedSimp, phonetic, dbWeight),
                            IsVirtualFused: true));
                        i += 2;
                        continue;
                    }
                }
                collapsed?.Add(source[i]);
                i++;
            }

            if (collapsed == null) return source;

            // Renumber 1-based positions within each NameType so subsequent tokens don't incur artificial position offsets.
            int givenPos = 0, familyPos = 0;
            for (int k = 0; k < collapsed.Count; k++) {
                ScoredToken t = collapsed[k];
                int newPos = t.NameType == NameType.Given ? ++givenPos : ++familyPos;
                if (newPos != t.Position) {
                    collapsed[k] = t with { Position = newPos };
                }
            }
            return collapsed;
        }

        private static int FindFusedTargetIndex(List<ScoredToken> other, string fusedWord, string fusedSimp) {
            int simpIdx = -1;
            for (int j = 0; j < other.Count; j++) {
                if (string.Equals(other[j].Word, fusedWord, StringComparison.Ordinal)) return j;
                if (simpIdx < 0 && fusedSimp.Length > 0 && string.Equals(other[j].Simplified, fusedSimp, StringComparison.Ordinal)) {
                    simpIdx = j;
                }
            }
            return simpIdx;
        }

        private static bool HasOtherExactMatch(List<ScoredToken> other, string word, int excludedIdx) {
            for (int j = 0; j < other.Count; j++) {
                if (j != excludedIdx && string.Equals(other[j].Word, word, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        // Pairs each word with at most one on the other side: the best possible pairing unless a name is unusually long.
        private static List<(int QIdx, int CIdx)> FindBestAssignment(
            PairCandidate[,] matrix,
            int qCount,
            int cCount) {
            return Math.Max(qCount, cCount) <= MaxWordsForBestPairing
                ? FindExactAssignment(matrix, qCount, cCount)
                : FindGreedyAssignment(matrix, qCount, cCount);
        }

        // Finds the pairing with the highest total, using a bitmask DP. It goes through the shorter name's words (rows) and
        // keeps the best total for each set of the longer name's words (cols) used so far, one bit per word. That is
        // O(rows * cols * 2^cols), with at most 4,096 sets at MaxWordsForBestPairing.
        private static List<(int QIdx, int CIdx)> FindExactAssignment(
            PairCandidate[,] matrix,
            int qCount,
            int cCount) {
            bool transpose = qCount > cCount;
            int rows = transpose ? cCount : qCount;
            int cols = transpose ? qCount : cCount;

            PairCandidate Get(int r, int c) => transpose ? matrix[c, r] : matrix[r, c];

            int maskCount = 1 << cols;
            var cur = new DpState[maskCount];
            var next = new DpState[maskCount];
            var choice = new sbyte[rows, maskCount];

            var empty = new DpState(-1.0, 0, 0);
            Array.Fill(cur, empty);
            cur[0] = new DpState(0.0, 0, 0);

            for (int r = 0; r < rows; r++) {
                Array.Fill(next, empty);
                for (int mask = 0; mask < maskCount; mask++) {
                    DpState prev = cur[mask];
                    if (prev.Score < 0.0) continue;

                    if (IsBetter(prev, next[mask])) {
                        next[mask] = prev;
                        choice[r, mask] = -1;
                    }

                    for (int c = 0; c < cols; c++) {
                        int bit = 1 << c;
                        if ((mask & bit) != 0) continue;
                        PairCandidate pc = Get(r, c);
                        if (pc.Contribution <= 0.0) continue;

                        int newMask = mask | bit;
                        var cand = new DpState(
                            prev.Score + pc.Contribution,
                            prev.SameType + (pc.SameNameType ? 1 : 0),
                            prev.PosDelta + pc.PosDelta);
                        if (IsBetter(cand, next[newMask])) {
                            next[newMask] = cand;
                            choice[r, newMask] = (sbyte)c;
                        }
                    }
                }
                (cur, next) = (next, cur);
            }

            int bestMask = 0;
            DpState bestState = cur[0];
            for (int mask = 1; mask < maskCount; mask++) {
                if (IsBetter(cur[mask], bestState)) {
                    bestState = cur[mask];
                    bestMask = mask;
                }
            }

            var result = new List<(int QIdx, int CIdx)>(rows);
            int traceMask = bestMask;
            for (int r = rows - 1; r >= 0; r--) {
                int c = choice[r, traceMask];
                if (c >= 0) {
                    result.Add(transpose ? (c, r) : (r, c));
                    traceMask &= ~(1 << c);
                }
            }
            result.Sort(static (a, b) => a.QIdx.CompareTo(b.QIdx));
            return result;
        }

        // Deterministic DP tie-breaker: higher score (outside ScoreTieTolerance), more same-field matches, smaller total position delta.
        private static bool IsBetter(DpState a, DpState b) {
            if (b.Score < 0.0) return a.Score >= 0.0;
            if (a.Score > b.Score + ScoreTieTolerance) return true;
            if (a.Score < b.Score - ScoreTieTolerance) return false;
            if (a.SameType != b.SameType) return a.SameType > b.SameType;
            return a.PosDelta < b.PosDelta;
        }

        // Pairs the words of names longer than MaxWordsForBestPairing by repeatedly taking the best pair left. That is fast,
        // but the total can be lower than the best possible.
        private static List<(int QIdx, int CIdx)> FindGreedyAssignment(
            PairCandidate[,] matrix,
            int qCount,
            int cCount) {
            var candidates = new List<(int QIdx, int CIdx, PairCandidate Pc)>();
            for (int i = 0; i < qCount; i++) {
                for (int j = 0; j < cCount; j++) {
                    PairCandidate pc = matrix[i, j];
                    if (pc.Contribution > 0.0) {
                        candidates.Add((i, j, pc));
                    }
                }
            }
            candidates.Sort(static (a, b) => {
                int cmp = b.Pc.Contribution.CompareTo(a.Pc.Contribution);
                if (cmp != 0) return cmp;
                cmp = b.Pc.SameNameType.CompareTo(a.Pc.SameNameType);
                if (cmp != 0) return cmp;
                cmp = a.Pc.PosDelta.CompareTo(b.Pc.PosDelta);
                if (cmp != 0) return cmp;
                cmp = a.QIdx.CompareTo(b.QIdx);
                return cmp != 0 ? cmp : a.CIdx.CompareTo(b.CIdx);
            });

            var usedQ = new bool[qCount];
            var usedC = new bool[cCount];
            var result = new List<(int QIdx, int CIdx)>(Math.Min(qCount, cCount));
            foreach (var (qi, ci, _) in candidates) {
                if (usedQ[qi] || usedC[ci]) continue;
                usedQ[qi] = true;
                usedC[ci] = true;
                result.Add((qi, ci));
            }
            result.Sort(static (a, b) => a.QIdx.CompareTo(b.QIdx));
            return result;
        }

        private static List<string> ExtractWords(List<ScoredToken> tokens) {
            var list = new List<string>(tokens.Count);
            foreach (ScoredToken t in tokens) list.Add(t.Word);
            return list;
        }

        // One word of a name being scored, with its field, 1-based position, and the weight it counts with
        // (InitialWeight for single letters, else the stored weight). IsVirtualFused marks two adjacent words joined
        // into one to match a fused word on the other side.
        private readonly record struct ScoredToken(
            NameType NameType,
            int Position,
            double EffectiveWeight,
            NameWord Info,
            bool IsVirtualFused = false) {
            public string Word => Info.Word;
            public string Simplified => Info.Simplified;
            public double DbWeight => Info.Weight;
            // False for initials and low-weight particles.
            public bool IsFullName => Word.Length > 1 && DbWeight >= 1.0;
            // Low-weight particles (e.g. de, van, jr) are never penalized; full words and initials are.
            public bool IsPenalizedWhenUnmatched => Word.Length == 1 || DbWeight >= 1.0;
        }

        private readonly record struct UnmatchedTotals(double GivenWeight, int GivenCount, double FamilyWeight, int FamilyCount);

        private readonly record struct DpState(double Score, int SameType, int PosDelta);

        private readonly record struct PairCandidate(
            double BaseSimilarity,
            double EffectiveWeight,
            double Contribution,
            bool SameNameType,
            int PosDelta,
            WordMatchMethod Method,
            string? GroupReason,
            bool IsSpacedFused);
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

