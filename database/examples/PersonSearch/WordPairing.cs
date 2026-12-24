// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;

namespace SoftWx.Match.PersonSearch {
    // Decides which word of one name goes with which word of the other, so that the pairs add up to the highest total.
    internal static class WordPairing {
        // The longest name, in words (given and family together), that gets the best possible pairing of its words.
        // Finding it takes twice as long for each added word, so longer names use a faster way that can miss the best.
        private const int MaxWordsForBestPairing = 12;

        // Scores this close count as equal. Adding the same numbers in a different order can change the last digits, and
        // that must not decide which words are paired.
        public const double ScoreTieTolerance = 1e-12;

        // Pairs each word with at most one on the other side: the best possible pairing unless a name is unusually long.
        public static List<(int QIdx, int CIdx)> FindBest(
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

        private readonly record struct DpState(double Score, int SameType, int PosDelta);
    }

    // How well one query word and one candidate word go together. WordPairing uses Contribution, then SameNameType and
    // PosDelta to break ties. NameScorer uses the rest.
    internal readonly record struct PairCandidate(
        double BaseSimilarity,
        double EffectiveWeight,
        double Contribution,
        bool SameNameType,
        int PosDelta,
        WordMatchMethod Method,
        string? GroupReason,
        bool IsSpacedFused);
}
