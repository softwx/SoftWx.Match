// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Data.Sqlite;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Executes Stage-2 candidate scoring in C# against Stage-1 <see cref="CandidateBlocker"/> results,
    /// combining birthdate and word-aligned name similarity into a ranked composite score and <see cref="MatchTier"/>.</summary>
    public static class CandidateScorer {
        // Exact bitmask-DP bipartite matching threshold (<= 8 rows x 12 cols = <= 4,096 masks worst-case).
        private const int ExactAssignMaxSmaller = 8;
        private const int ExactAssignMaxLarger = 12;

        /// <summary>Opens a single non-pooled read-only SQLite connection, validates <c>DatabaseInfo</c>, runs
        /// Stage-1 blocking (<see cref="CandidateBlocker"/>), and scores + sorts every candidate.</summary>
        /// <param name="dbPath">Path to the SQLite person-matching database.</param>
        /// <param name="query">User-entered search criteria.</param>
        /// <param name="parameters">Active blocking and scoring levers.</param>
        /// <returns>The scored, sorted search result with tier counts and timing.</returns>
        public static ScoredSearchResult SearchAndScore(string dbPath, SearchQuery query, SearchParameters parameters) {
            ArgumentNullException.ThrowIfNull(query);
            ArgumentNullException.ThrowIfNull(parameters);
            using SqliteConnection conn = CandidateBlocker.OpenReadOnly(dbPath);
            PersonNameDatabase.ValidateDatabaseInfo(conn);
            BlockingResult blocked = CandidateBlocker.Block(conn, query, parameters);
            return Score(conn, query, blocked, parameters);
        }

        /// <summary>Scores a Stage-1 <see cref="BlockingResult"/> on an already-open, validated SQLite connection
        /// using batch SQL lookups (zero per-candidate queries).</summary>
        internal static ScoredSearchResult Score(
            SqliteConnection conn,
            SearchQuery query,
            BlockingResult blocked,
            SearchParameters parameters) {
            ArgumentNullException.ThrowIfNull(conn);
            ArgumentNullException.ThrowIfNull(query);
            ArgumentNullException.ThrowIfNull(blocked);
            ArgumentNullException.ThrowIfNull(parameters);
            parameters.EnsureValid();

            var watch = Stopwatch.StartNew();
            if (blocked.Candidates.Count == 0) {
                return new ScoredSearchResult(blocked, [], watch.Elapsed, 0, 0, 0);
            }

            SearchSql.EnsureViewsAvailable(conn);

            bool hasDob = query.Birthdate.HasValue;
            bool hasName = blocked.StandardizedGiven.Length > 0 || blocked.StandardizedFamily.Length > 0;

            List<ScoredToken> baseQueryTokens = [];
            Dictionary<string, CandidateBlocker.NameWordRow> queryExactRows = new(StringComparer.Ordinal);
            Dictionary<int, List<ScoredToken>> candidateWordsByNameId = [];
            WordSimilarityScorer? wordScorer = null;

            if (hasName) {
                string[] givenWords = PersonNameDatabase.SplitWords(blocked.StandardizedGiven);
                string[] familyWords = PersonNameDatabase.SplitWords(blocked.StandardizedFamily);

                // Query 1: exact NameWord metadata for all query words (and adjacent fused pairs when enabled).
                var probeWords = new HashSet<string>(StringComparer.Ordinal);
                AddProbeWords(givenWords, parameters.UseSpacedFusedBlocking, probeWords);
                AddProbeWords(familyWords, parameters.UseSpacedFusedBlocking, probeWords);
                queryExactRows = CandidateBlocker.FetchWordsByExact(conn, probeWords);

                baseQueryTokens = BuildQueryTokens(givenWords, familyWords, queryExactRows, parameters.InitialWeight);

                // Query 2: authoritative candidate words directly from PersonNameToNameWord JOIN NameWord.
                var personNameIds = new List<int>(blocked.Candidates.Count);
                foreach (CandidatePerson person in blocked.Candidates) {
                    foreach (CandidateName name in person.AllNames) {
                        personNameIds.Add(name.PersonNameId);
                    }
                }
                candidateWordsByNameId = FetchCandidateWords(conn, personNameIds, parameters.InitialWeight);

                // Query 3: reviewed 1-hop & 2-hop group links for query simplified keys.
                var querySimpKeys = new HashSet<string>(StringComparer.Ordinal);
                foreach (ScoredToken tok in baseQueryTokens) {
                    if (tok.Word.Length >= 2 && tok.Simplified.Length > 0) {
                        querySimpKeys.Add(tok.Simplified);
                    }
                }
                List<string> enabledReasons = parameters.GetEnabledGroupReasons();
                Dictionary<(string QueryKey, string TargetKey), GroupLinkInfo>? groupLinks =
                    (querySimpKeys.Count > 0 && enabledReasons.Count > 0)
                        ? FetchGroupLinks(conn, querySimpKeys, enabledReasons)
                        : null;

                wordScorer = new WordSimilarityScorer(parameters, groupLinks);
            }

            var scored = new List<ScoredCandidate>(blocked.Candidates.Count);
            int solidCount = 0, possibleCount = 0, noMatchCount = 0;

            foreach (CandidatePerson person in blocked.Candidates) {
                double? dobScore = hasDob ? (person.BirthdateMatch?.Score ?? 0.0) : null;
                ScoredNameResult? bestName = null;
                double? nameScore = null;

                if (hasName) {
                    foreach (CandidateName candName in person.AllNames) {
                        candidateWordsByNameId.TryGetValue(candName.PersonNameId, out List<ScoredToken>? candTokens);
                        ScoredNameResult current = ScoreName(
                            baseQueryTokens,
                            candName,
                            candTokens ?? [],
                            queryExactRows,
                            wordScorer!,
                            parameters);
                        if (bestName == null
                            || current.NameScore > bestName.NameScore
                            || (current.NameScore == bestName.NameScore && candName.PersonNameId < bestName.Name.PersonNameId)) {
                            bestName = current;
                        }
                    }
                    nameScore = bestName?.NameScore ?? 0.0;
                }

                double rawComposite = (dobScore, nameScore) switch {
                    (double d, double n) => parameters.BirthdateWeight * d + parameters.NameWeight * n,
                    (double d, null) => d,
                    (null, double n) => n,
                    _ => 0.0
                };
                double composite = Math.Clamp(Math.Round(rawComposite, 12), 0.0, 1.0);

                MatchTier tier;
                if (composite >= parameters.SolidMatchThreshold) {
                    tier = MatchTier.Solid;
                    solidCount++;
                } else if (composite >= parameters.PossibleMatchThreshold) {
                    tier = MatchTier.Possible;
                    possibleCount++;
                } else {
                    tier = MatchTier.NoMatch;
                    noMatchCount++;
                }

                scored.Add(new ScoredCandidate(person, bestName, dobScore, nameScore, composite, tier));
            }

            scored.Sort(static (a, b) => {
                int cmp = b.CompositeScore.CompareTo(a.CompositeScore);
                if (cmp != 0) return cmp;
                cmp = (b.NameScore ?? -1.0).CompareTo(a.NameScore ?? -1.0);
                if (cmp != 0) return cmp;
                cmp = (b.BirthdateScore ?? -1.0).CompareTo(a.BirthdateScore ?? -1.0);
                if (cmp != 0) return cmp;
                return a.Candidate.PersonId.CompareTo(b.Candidate.PersonId);
            });

            return new ScoredSearchResult(blocked, scored, watch.Elapsed, solidCount, possibleCount, noMatchCount);
        }

        // Aligns query tokens against one CandidateName, applying spaced/fused collapsing, alignment penalties,
        // non-magic denominator blending, and per-field conflicting-word penalties.
        private static ScoredNameResult ScoreName(
            List<ScoredToken> baseQueryTokens,
            CandidateName candName,
            List<ScoredToken> baseCandTokens,
            Dictionary<string, CandidateBlocker.NameWordRow> queryExactRows,
            WordSimilarityScorer wordScorer,
            SearchParameters parameters) {
            if (baseQueryTokens.Count == 0 || baseCandTokens.Count == 0) {
                return new ScoredNameResult(candName, 0.0, 0.0, 0.0, 0.0, [], ExtractWords(baseQueryTokens), ExtractWords(baseCandTokens));
            }

            // Collapse adjacent spaced pairs only on per-candidate copies when spaced/fused mode is enabled.
            List<ScoredToken> qTokens = baseQueryTokens;
            List<ScoredToken> cTokens = baseCandTokens;
            if (parameters.UseSpacedFusedBlocking) {
                qTokens = TryCollapseAdjacentPairs(baseQueryTokens, baseCandTokens, queryExactRows);
                cTokens = TryCollapseAdjacentPairs(baseCandTokens, qTokens, queryExactRows);
            }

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
                        ? SearchParameters.ApplyPenalty(raw.Similarity, parameters.SpacedFusedPenalty)
                        : raw.Similarity;
                    if (baseSim <= 0.0) continue;

                    bool sameType = qt.NameType == ct.NameType;
                    int posDelta = sameType ? Math.Abs(qt.Position - ct.Position) : 0;
                    double alignFactor = !sameType
                        ? Math.Max(0.0, 1.0 - parameters.MismatchedNameTypePenalty)
                        : (posDelta == 0 ? 1.0 : Math.Max(0.0, 1.0 - parameters.MismatchedPositionPenalty));

                    double alignedSim = Math.Round(baseSim * alignFactor, 12);
                    if (alignedSim <= 0.0) continue;

                    double pairWeight = Math.Min(qt.EffectiveWeight, ct.EffectiveWeight);
                    double contribution = alignedSim * pairWeight;
                    if (contribution <= 0.0) continue;

                    matrix[i, j] = new PairCandidate(
                        baseSim,
                        alignedSim,
                        pairWeight,
                        contribution,
                        sameType,
                        posDelta,
                        raw.Method,
                        raw.GroupReason,
                        isSpacedFused);
                }
            }

            List<(int QIdx, int CIdx)> chosen = FindBestAssignment(matrix, qCount, cCount);

            // Detect a full Given <-> Family transpose: every matched word crossed fields and both directions are present.
            bool allCrossField = chosen.Count > 0;
            bool hasGivenToFamily = false;
            bool hasFamilyToGiven = false;
            foreach ((int qi, int ci) in chosen) {
                ScoredToken qt = qTokens[qi];
                ScoredToken ct = cTokens[ci];
                if (qt.NameType == ct.NameType) {
                    allCrossField = false;
                    break;
                }
                if (qt.NameType == CandidateBlocker.GivenNameType) hasGivenToFamily = true;
                else hasFamilyToGiven = true;
            }
            bool isFullTranspose = allCrossField && hasGivenToFamily && hasFamilyToGiven;

            // Pick at most ONE matched pair to receive MismatchedFirstNamePenalty so F M <-> M F isn't penalized twice
            // and Score(A, B) == Score(B, A) stays strictly symmetric (highest baseSim*weight, then symmetric word pair).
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
                    : (qt.NameType == CandidateBlocker.GivenNameType
                        && ct.NameType == CandidateBlocker.GivenNameType
                        && (qt.Position == 1 || ct.Position == 1));
                if (!isFirstNameMove) continue;

                PairCandidate pc = matrix[qi, ci];
                double key = pc.BaseSimilarity * pc.EffectiveWeight;
                (string wMin, string wMax) = string.CompareOrdinal(qt.Word, ct.Word) <= 0
                    ? (qt.Word, ct.Word)
                    : (ct.Word, qt.Word);
                if (firstNamePenaltyIdx < 0
                    || key > bestFirstKey + 1e-12
                    || (Math.Abs(key - bestFirstKey) <= 1e-12
                        && (string.CompareOrdinal(wMin, bestWordMin) < 0
                            || (string.Equals(wMin, bestWordMin, StringComparison.Ordinal)
                                && string.CompareOrdinal(wMax, bestWordMax) < 0)))) {
                    firstNamePenaltyIdx = k;
                    bestFirstKey = key;
                    bestWordMin = wMin;
                    bestWordMax = wMax;
                }
            }

            var matchedQ = new bool[qCount];
            var matchedC = new bool[cCount];
            var details = new List<WordAlignmentDetail>(chosen.Count);
            double matchedScore = 0.0;
            double matchedPairWeightSum = 0.0;

            double typeFactor = Math.Max(0.0, 1.0 - parameters.MismatchedNameTypePenalty);
            double posFactor = Math.Max(0.0, 1.0 - parameters.MismatchedPositionPenalty);
            double firstFactor = Math.Max(0.0, 1.0 - parameters.MismatchedFirstNamePenalty);

            for (int k = 0; k < chosen.Count; k++) {
                (int qi, int ci) = chosen[k];
                matchedQ[qi] = true;
                matchedC[ci] = true;
                ScoredToken qt = qTokens[qi];
                ScoredToken ct = cTokens[ci];
                PairCandidate pc = matrix[qi, ci];

                bool applyFirstPenalty = k == firstNamePenaltyIdx;
                bool applyPosPenalty = !applyFirstPenalty && qt.Position != ct.Position && (qt.NameType == ct.NameType || isFullTranspose);
                double finalFactor;
                if (qt.NameType != ct.NameType) {
                    finalFactor = applyFirstPenalty
                        ? typeFactor * firstFactor
                        : (applyPosPenalty ? typeFactor * posFactor : typeFactor);
                } else {
                    finalFactor = applyFirstPenalty ? firstFactor : (applyPosPenalty ? posFactor : 1.0);
                }

                double finalAlignedSim = Math.Round(pc.BaseSimilarity * finalFactor, 12);
                matchedScore += finalAlignedSim * pc.EffectiveWeight;
                matchedPairWeightSum += pc.EffectiveWeight;
                details.Add(new WordAlignmentDetail(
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

            // Effective total weights use matched pair weights + unmatched weights so initial-to-word matches
            // do not inflate the denominator with phantom extra weight.
            double unmatchedQTotal = 0.0, unmatchedCTotal = 0.0;
            double unmatchedQGivenConflict = 0.0, unmatchedQFamilyConflict = 0.0;
            double unmatchedCGivenConflict = 0.0, unmatchedCFamilyConflict = 0.0;
            var unmatchedQueryWords = new List<string>();
            var unmatchedCandidateWords = new List<string>();

            for (int i = 0; i < qCount; i++) {
                if (matchedQ[i]) continue;
                ScoredToken qt = qTokens[i];
                unmatchedQTotal += qt.EffectiveWeight;
                unmatchedQueryWords.Add(qt.Word);
                // Multi-letter low-weight particles (e.g. de, van, jr) never trigger conflicting-word penalties;
                // full words (1.0) and single-letter initials (InitialWeight) do.
                if (qt.CountsForConflict) {
                    if (qt.NameType == CandidateBlocker.GivenNameType) unmatchedQGivenConflict += qt.EffectiveWeight;
                    else unmatchedQFamilyConflict += qt.EffectiveWeight;
                }
            }

            for (int j = 0; j < cCount; j++) {
                if (matchedC[j]) continue;
                ScoredToken ct = cTokens[j];
                unmatchedCTotal += ct.EffectiveWeight;
                unmatchedCandidateWords.Add(ct.Word);
                if (ct.CountsForConflict) {
                    if (ct.NameType == CandidateBlocker.GivenNameType) unmatchedCGivenConflict += ct.EffectiveWeight;
                    else unmatchedCFamilyConflict += ct.EffectiveWeight;
                }
            }

            double effQueryWeight = matchedPairWeightSum + unmatchedQTotal;
            double effCandWeight = matchedPairWeightSum + unmatchedCTotal;
            double minW = Math.Min(effQueryWeight, effCandWeight);
            double maxW = Math.Max(effQueryWeight, effCandWeight);

            // Denominator stays close to minW without magic constants:
            // min + (max(1, max) - max(1, min)) / (max(1, min) * max(1, max))
            double denom = 0.0;
            if (minW > 0.0 && maxW > 0.0) {
                double cMin = Math.Max(1.0, minW);
                double cMax = Math.Max(1.0, maxW);
                denom = minW + (cMax - cMin) / (cMin * cMax);
            }

            double baseNameScore = denom > 0.0 ? Math.Min(1.0, matchedScore / denom) : 0.0;
            double conflictWeight = Math.Min(unmatchedQGivenConflict, unmatchedCGivenConflict)
                + Math.Min(unmatchedQFamilyConflict, unmatchedCFamilyConflict);

            double finalScore = Math.Clamp(
                Math.Round(baseNameScore - conflictWeight * parameters.MismatchedWordPenalty, 12),
                0.0,
                1.0);

            return new ScoredNameResult(
                candName,
                finalScore,
                matchedScore,
                denom,
                conflictWeight,
                details,
                unmatchedQueryWords,
                unmatchedCandidateWords);
        }

        // Collapses non-overlapping adjacent multi-letter pairs (a[i], a[i+1]) within the same field into a virtual
        // fused token when the fused word matches a token in 'other' via Exact or SimplifiedName and neither half has
        // an exact match to a different token in 'other'. Single-letter initials are never fused (matching Stage 1).
        private static List<ScoredToken> TryCollapseAdjacentPairs(
            List<ScoredToken> source,
            List<ScoredToken> other,
            Dictionary<string, CandidateBlocker.NameWordRow> exactRows) {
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
                    string fusedSimp = exactRows.TryGetValue(fusedWord, out CandidateBlocker.NameWordRow? fusedRow)
                        ? fusedRow.Simplified
                        : PersonNameDatabase.SimplifiedKey(fusedWord);

                    int matchIdx = FindFusedTargetIndex(other, fusedWord, fusedSimp);
                    if (matchIdx >= 0
                        && !HasOtherExactMatch(other, left.Word, matchIdx)
                        && !HasOtherExactMatch(other, right.Word, matchIdx)) {
                        if (collapsed == null) {
                            collapsed = new List<ScoredToken>(source.Count - 1);
                            for (int k = 0; k < i; k++) collapsed.Add(source[k]);
                        }
                        // Prefer the fused word's real DB weight (from NameWord lookup or matched target, e.g. delos = 0.3).
                        ScoredToken target = other[matchIdx];
                        double dbWeight = fusedRow?.Weight ?? target.DbWeight;
                        string? phonetic = fusedRow?.PhoneticCode ?? PersonNameDatabase.PhoneticCode(fusedWord);
                        collapsed.Add(ScoredToken.Create(
                            fusedWord,
                            left.NameType,
                            left.Position,
                            dbWeight,
                            dbWeight,
                            fusedSimp,
                            phonetic,
                            isVirtualFused: true));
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
                int newPos = t.NameType == CandidateBlocker.GivenNameType ? ++givenPos : ++familyPos;
                if (newPos != t.Position) {
                    collapsed[k] = t with { Position = newPos };
                }
            }
            return collapsed;
        }

        // Returns the index of an Exact or SimplifiedName match for a fused token in 'other', preferring Exact.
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

        // Checks whether 'word' already has an exact match in 'other' at some index other than excludedIdx.
        private static bool HasOtherExactMatch(List<ScoredToken> other, string word, int excludedIdx) {
            for (int j = 0; j < other.Count; j++) {
                if (j != excludedIdx && string.Equals(other[j].Word, word, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        // Finds the optimal 1-to-1 word assignment: exact branch-and-bound for normal names (<= 8x12), greedy fallback above.
        private static List<(int QIdx, int CIdx)> FindBestAssignment(PairCandidate[,] matrix, int qCount, int cCount) {
            int smaller = Math.Min(qCount, cCount);
            int larger = Math.Max(qCount, cCount);
            if (smaller <= ExactAssignMaxSmaller && larger <= ExactAssignMaxLarger) {
                return FindExactAssignment(matrix, qCount, cCount);
            }
            return FindGreedyAssignment(matrix, qCount, cCount);
        }

        // Exact max-weight bipartite matching via bitmask DP over (row, usedColsMask): guaranteed O(rows * cols * 2^cols)
        // with <= 4,096 masks for rows <= 8, cols <= 12 (never hangs on all-ties inputs) and deterministic tie-breaking.
        private static List<(int QIdx, int CIdx)> FindExactAssignment(PairCandidate[,] matrix, int qCount, int cCount) {
            bool transpose = qCount > cCount;
            int rows = transpose ? cCount : qCount;
            int cols = transpose ? qCount : cCount;

            PairCandidate Get(int r, int c) => transpose ? matrix[c, r] : matrix[r, c];

            int maskCount = 1 << cols;
            var cur = new DpState[maskCount];
            var next = new DpState[maskCount];
            var choice = new sbyte[rows, maskCount];

            // Initialize unreachable states with Score = -1; only mask 0 is reachable at row 0.
            var empty = new DpState(-1.0, 0, 0);
            Array.Fill(cur, empty);
            cur[0] = new DpState(0.0, 0, 0);

            for (int r = 0; r < rows; r++) {
                Array.Fill(next, empty);
                for (int mask = 0; mask < maskCount; mask++) {
                    DpState prev = cur[mask];
                    if (prev.Score < 0.0) continue;

                    // Option A: leave row r unmatched.
                    if (IsBetter(prev, next[mask])) {
                        next[mask] = prev;
                        choice[r, mask] = -1;
                    }

                    // Option B: match row r to an unused column with positive contribution.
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

        // Compares two DP assignment states: higher Score, then more same-NameType matches, then smaller total PosDelta.
        private static bool IsBetter(DpState a, DpState b) {
            if (b.Score < 0.0) return a.Score >= 0.0;
            if (a.Score > b.Score + 1e-12) return true;
            if (a.Score < b.Score - 1e-12) return false;
            if (a.SameType != b.SameType) return a.SameType > b.SameType;
            return a.PosDelta < b.PosDelta;
        }

        // Greedy highest-contribution-first assignment fallback for unusually long names (> 8x12).
        private static List<(int QIdx, int CIdx)> FindGreedyAssignment(PairCandidate[,] matrix, int qCount, int cCount) {
            var candidates = new List<(int QIdx, int CIdx, PairCandidate Pc)>();
            for (int i = 0; i < qCount; i++) {
                for (int j = 0; j < cCount; j++) {
                    if (matrix[i, j].Contribution > 0.0) {
                        candidates.Add((i, j, matrix[i, j]));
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

        // Collects all query words and adjacent multi-letter 2-word concatenations for a single NameWord exact lookup.
        private static void AddProbeWords(string[] words, bool includeFused, HashSet<string> target) {
            for (int i = 0; i < words.Length; i++) {
                target.Add(words[i]);
                if (includeFused && i + 1 < words.Length && words[i].Length > 1 && words[i + 1].Length > 1) {
                    target.Add(words[i] + words[i + 1]);
                }
            }
        }

        // Extracts raw standardized words from a token list for empty-side unmatched reporting.
        private static List<string> ExtractWords(List<ScoredToken> tokens) {
            var list = new List<string>(tokens.Count);
            foreach (ScoredToken t in tokens) list.Add(t.Word);
            return list;
        }

        // Builds immutable query tokens preserving exact 1-based positions and duplicate words.
        private static List<ScoredToken> BuildQueryTokens(
            string[] givenWords,
            string[] familyWords,
            Dictionary<string, CandidateBlocker.NameWordRow> exactRows,
            double initialWeight) {
            var list = new List<ScoredToken>(givenWords.Length + familyWords.Length);
            AddQueryFieldTokens(givenWords, CandidateBlocker.GivenNameType, exactRows, initialWeight, list);
            AddQueryFieldTokens(familyWords, CandidateBlocker.FamilyNameType, exactRows, initialWeight, list);
            return list;
        }

        // Appends query tokens for one field, computing Simplified/PhoneticCode on the fly for unseen words.
        private static void AddQueryFieldTokens(
            string[] words,
            int nameType,
            Dictionary<string, CandidateBlocker.NameWordRow> exactRows,
            double initialWeight,
            List<ScoredToken> target) {
            for (int i = 0; i < words.Length; i++) {
                string word = words[i];
                double dbWeight;
                string simplified;
                string? phonetic;
                if (exactRows.TryGetValue(word, out CandidateBlocker.NameWordRow? row)) {
                    dbWeight = row.Weight;
                    simplified = row.Simplified;
                    phonetic = row.PhoneticCode;
                } else {
                    dbWeight = 1.0;
                    simplified = PersonNameDatabase.SimplifiedKey(word);
                    // Compute Amphone (default length 5, matching PersonNameDatabase.cs) for any multi-char word.
                    phonetic = word.Length >= 2 ? PersonNameDatabase.PhoneticCode(word) : null;
                }
                double effWeight = word.Length == 1 ? initialWeight : dbWeight;
                target.Add(ScoredToken.Create(word, nameType, i + 1, dbWeight, effWeight, simplified, phonetic));
            }
        }

        // Batch-fetches authoritative tokenized NameWord rows for all candidate PersonNameIds in one SQL query.
        private static Dictionary<int, List<ScoredToken>> FetchCandidateWords(
            SqliteConnection conn,
            List<int> personNameIds,
            double initialWeight) {
            var map = new Dictionary<int, List<ScoredToken>>(personNameIds.Count);
            if (personNameIds.Count == 0) return map;

            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = SearchSql.FetchCandidateWordsSql;
            cmd.Parameters.AddWithValue("@PersonNameIdsJson", CandidateBlocker.SerializeIntArray(personNameIds));
            using SqliteDataReader reader = cmd.ExecuteReader();
            while (reader.Read()) {
                int personNameId = reader.GetInt32(0);
                int nameType = reader.GetInt32(1);
                int position = reader.GetInt32(2);
                string word = reader.GetString(3);
                string simplified = reader.GetString(4);
                string? phonetic = reader.IsDBNull(5) ? null : reader.GetString(5);
                double dbWeight = reader.GetDouble(6);
                double effWeight = word.Length == 1 ? initialWeight : dbWeight;

                if (!map.TryGetValue(personNameId, out List<ScoredToken>? list)) {
                    list = [];
                    map[personNameId] = list;
                }
                list.Add(ScoredToken.Create(word, nameType, position, dbWeight, effWeight, simplified, phonetic));
            }
            return map;
        }

        // Batch-fetches reviewed 1-hop & 2-hop SimplifiedNameGroup links for query keys with deterministic tie-breaking.
        private static Dictionary<(string QueryKey, string TargetKey), GroupLinkInfo> FetchGroupLinks(
            SqliteConnection conn,
            HashSet<string> queryKeys,
            List<string> enabledReasons) {
            var map = new Dictionary<(string QueryKey, string TargetKey), GroupLinkInfo>();
            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = SearchSql.FetchGroupLinksSql;
            cmd.Parameters.AddWithValue("@QueryKeysJson", CandidateBlocker.SerializeStringArray(queryKeys));
            cmd.Parameters.AddWithValue("@ReasonsJson", CandidateBlocker.SerializeStringArray(enabledReasons));
            using SqliteDataReader reader = cmd.ExecuteReader();
            while (reader.Read()) {
                string qKey = reader.GetString(0);
                string tKey = reader.GetString(1);
                double sim = reader.GetDouble(2);
                string reason = reader.GetString(3);
                map[(qKey, tKey)] = new GroupLinkInfo(sim, reason);
            }
            return map;
        }

        // Token representation used during name alignment and scoring (caches WordInfo once at construction).
        private sealed record ScoredToken(
            string Word,
            int NameType,
            int Position,
            double DbWeight,
            double EffectiveWeight,
            string Simplified,
            string? PhoneticCode,
            WordInfo Info,
            bool IsVirtualFused = false) {
            // Multi-letter low-weight particles (e.g. de, van, jr) are excluded from conflict penalties.
            public bool CountsForConflict => Word.Length == 1 || DbWeight >= 1.0;

            public static ScoredToken Create(
                string word,
                int nameType,
                int position,
                double dbWeight,
                double effectiveWeight,
                string simplified,
                string? phoneticCode,
                bool isVirtualFused = false) =>
                new(word, nameType, position, dbWeight, effectiveWeight, simplified, phoneticCode,
                    new WordInfo(word, simplified, phoneticCode), isVirtualFused);
        }

        // Bitmask DP state storing total contribution and tie-break metrics.
        private readonly record struct DpState(double Score, int SameType, int PosDelta);

        // Pre-scored edge in the query-to-candidate bipartite alignment matrix.
        private readonly record struct PairCandidate(
            double BaseSimilarity,
            double AlignedSimilarity,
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

