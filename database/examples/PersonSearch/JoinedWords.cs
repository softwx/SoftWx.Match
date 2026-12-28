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
        // 'other', has the same simplified key, or is linked to it by a name group ("jo ann" and "joanne"). They aren't joined
        // if 'other' has a word that one of the halves should match instead (see IsNeededSeparately). Initials and generation
        // suffixes are never joined, the same as in Stage 1. Returns 'source' itself if nothing was joined.
        // The other ways to match, such as sounding alike, aren't used here. In a long joined word, they can hide that one of
        // the two names is different ("mondock lopez" and "montaguelopez").
        public static List<ScoredToken> JoinNeighbors(
            List<ScoredToken> source,
            List<ScoredToken> other,
            IReadOnlyDictionary<string, NameWord>? knownWords,
            Func<NameWord, NameWord, bool> inSameNameGroup) {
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
                    NameWord fused = default;
                    bool isKnown = knownWords != null && knownWords.TryGetValue(fusedWord, out fused);
                    if (!isKnown) fused = NameWord.Create(fusedWord);

                    int matchIdx = FindFusedTargetIndex(other, fused, inSameNameGroup);
                    if (matchIdx >= 0
                        && !IsNeededSeparately(left.Word, source, i, other, matchIdx)
                        && !IsNeededSeparately(right.Word, source, i, other, matchIdx)) {
                        if (collapsed == null) {
                            collapsed = new List<ScoredToken>(source.Count - 1);
                            for (int k = 0; k < i; k++) collapsed.Add(source[k]);
                        }
                        // Prefer the fused word's stored weight (from knownWords, else the matched target's, e.g. delos = 0.3).
                        ScoredToken target = other[matchIdx];
                        double dbWeight = isKnown ? fused.Weight : target.DbWeight;
                        collapsed.Add(new ScoredToken(
                            left.NameType,
                            left.Position,
                            dbWeight,
                            fused with { Weight = dbWeight },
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

        // Prefers the same word, then one with the same simplified key, then one linked by a name group.
        private static int FindFusedTargetIndex(
            List<ScoredToken> other, NameWord fused, Func<NameWord, NameWord, bool> inSameNameGroup) {
            int simpIdx = -1, groupIdx = -1;
            for (int j = 0; j < other.Count; j++) {
                if (string.Equals(other[j].Word, fused.Word, StringComparison.Ordinal)) return j;
                if (simpIdx < 0 && fused.Simplified.Length > 0
                    && string.Equals(other[j].Simplified, fused.Simplified, StringComparison.Ordinal)) {
                    simpIdx = j;
                }
                if (groupIdx < 0 && inSameNameGroup(fused, other[j].Info)) groupIdx = j;
            }
            return simpIdx >= 0 ? simpIdx : groupIdx;
        }

        // Whether 'other' has more copies of a half, besides the matched word, than 'source' has besides the two halves. Then
        // the half matches better on its own, as Ann does in Mary Ann and Maryann Ann. But in Dela Rosa Dela Torre and
        // Delarosa Dela Torre, the second Dela of each name matches the other, so the first one is free to be joined.
        // Only the field of the matched word counts. In Lewis Clemens | Lewis and Lewisclemens | Lewis, the family name is
        // no reason to keep the given names apart.
        private static bool IsNeededSeparately(
            string half, List<ScoredToken> source, int leftIdx, List<ScoredToken> other, int matchIdx) {
            int otherCopies = 0, sourceCopies = 0;
            for (int j = 0; j < other.Count; j++) {
                if (j != matchIdx && IsCopy(other[j], other[matchIdx].NameType)) otherCopies++;
            }
            for (int j = 0; j < source.Count; j++) {
                if (j != leftIdx && j != leftIdx + 1 && IsCopy(source[j], source[leftIdx].NameType)) sourceCopies++;
            }
            return otherCopies > sourceCopies;

            bool IsCopy(ScoredToken token, NameType nameType) =>
                token.NameType == nameType && string.Equals(token.Word, half, StringComparison.Ordinal);
        }
    }
}
