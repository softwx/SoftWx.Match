// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    // Joins two neighboring words of one name when the other name has them as one word, such as "mary ann" and "maryann".
    // NameScorer does this before it pairs the words.
    internal static class JoinedWords {
        // Returns the words of 'source' with neighbors in the same field joined, wherever the joined word equals a word in
        // 'other' or has the same simplified key, and neither half equals a different word in 'other'. Initials and generation
        // suffixes are never joined, the same as in Stage 1. Returns 'source' itself if nothing was joined.
        public static List<ScoredToken> JoinNeighbors(
            List<ScoredToken> source,
            List<ScoredToken> other,
            IReadOnlyDictionary<string, NameWord>? knownWords) {
            if (source.Count < 2 || other.Count == 0) return source;

            List<ScoredToken>? collapsed = null;
            int i = 0;
            while (i < source.Count) {
                if (i + 1 < source.Count
                    && source[i].NameType == source[i + 1].NameType
                    && WordMatchingRules.CanBeJoined(source[i].Word)
                    && WordMatchingRules.CanBeJoined(source[i + 1].Word)) {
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
                            new NameWord(fusedWord, fusedSimp, phonetic, dbWeight, fusedKnown?.Frequency ?? 0),
                            new JoinedPair(left.Info, right.Info)));
                        i += 2;
                        continue;
                    }
                }
                collapsed?.Add(source[i]);
                i++;
            }

            if (collapsed == null) return source;
            RenumberPositions(collapsed);
            return collapsed;
        }

        // Renumbers the words of each field from 1, so that the words after a joined pair don't look out of place.
        private static void RenumberPositions(List<ScoredToken> words) {
            int givenPos = 0, familyPos = 0;
            for (int k = 0; k < words.Count; k++) {
                int position = words[k].NameType == NameType.Given ? ++givenPos : ++familyPos;
                words[k] = words[k] with { Position = position };
            }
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
    }
}
