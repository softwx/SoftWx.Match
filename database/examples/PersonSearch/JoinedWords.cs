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
        // if 'other' has a word that one of the halves should match instead (see IsNeededSeparately). A word of 'other' joins
        // only one pair, the one that fits it best, so in Dela Cruz Dela Cruz and Delacruz Dela Cruz, the second Dela Cruz
        // stays as it is. Initials and generation suffixes are never joined, the same as in Stage 1. Returns 'source' itself
        // if nothing was joined.
        // The other ways to match, such as sounding alike, aren't used here. In a long joined word, they can hide that one of
        // the two names is different ("mondock lopez" and "montaguelopez").
        public static List<ScoredToken> JoinNeighbors(
            List<ScoredToken> source,
            List<ScoredToken> other,
            IReadOnlyDictionary<string, NameWord>? knownWords,
            Func<NameWord, NameWord, bool> inSameNameGroup) {
            if (source.Count < 2 || other.Count == 0) return source;
            List<PossibleJoin>? possibleJoins = FindPossibleJoins(source, other, knownWords, inSameNameGroup);
            if (possibleJoins == null) return source;

            possibleJoins.Sort((a, b) => a.CompareFit(b));
            var joinAt = new PossibleJoin?[source.Count]; // By the index of the left word.
            var isSourceUsed = new bool[source.Count];
            var isOtherUsed = new bool[other.Count];
            int joinCount = 0;
            foreach (PossibleJoin join in possibleJoins) {
                int left = join.LeftIdx, right = left + 1;
                if (isOtherUsed[join.OtherIdx] || isSourceUsed[left] || isSourceUsed[right]) continue;
                if (IsNeededSeparately(source[left].Word, source, left, other, join.OtherIdx)
                    || IsNeededSeparately(source[right].Word, source, left, other, join.OtherIdx)) continue;
                isOtherUsed[join.OtherIdx] = isSourceUsed[left] = isSourceUsed[right] = true;
                joinAt[left] = join;
                joinCount++;
            }
            if (joinCount == 0) return source;

            var collapsed = new List<ScoredToken>(source.Count - joinCount);
            for (int i = 0; i < source.Count; i++) {
                if (joinAt[i] is PossibleJoin join) {
                    ScoredToken left = source[i], right = source[++i];
                    collapsed.Add(new ScoredToken(
                        left.NameType, left.Position, join.Fused.Weight, join.Fused, new JoinedPair(left.Info, right.Info)));
                } else {
                    collapsed.Add(source[i]);
                }
            }
            RenumberPositions(collapsed);
            return collapsed;
        }

        // Finds every pair of neighbors that would match a word of 'other' if joined, or null if there are none.
        private static List<PossibleJoin>? FindPossibleJoins(
            List<ScoredToken> source,
            List<ScoredToken> other,
            IReadOnlyDictionary<string, NameWord>? knownWords,
            Func<NameWord, NameWord, bool> inSameNameGroup) {
            List<PossibleJoin>? possibleJoins = null;
            for (int i = 0; i + 1 < source.Count; i++) {
                ScoredToken left = source[i], right = source[i + 1];
                if (left.NameType != right.NameType
                    || !WordMatchingRules.CanBeJoined(left.Word)
                    || !WordMatchingRules.CanBeJoined(right.Word)) continue;

                string fusedWord = left.Word + right.Word;
                NameWord fused = default;
                bool isKnown = knownWords != null && knownWords.TryGetValue(fusedWord, out fused);
                if (!isKnown) fused = NameWord.Create(fusedWord);

                for (int j = 0; j < other.Count; j++) {
                    ScoredToken target = other[j];
                    // A word made by joining two of the other name's words isn't one that it has.
                    if (target.IsVirtualFused || GetMatchKind(fused, target.Info, inSameNameGroup) is not MatchKind kind) continue;
                    possibleJoins ??= [];
                    possibleJoins.Add(new PossibleJoin(
                        IsOtherField: target.NameType != left.NameType,
                        kind,
                        Distance: Math.Abs(target.Position - left.Position),
                        LeftIdx: i,
                        OtherIdx: j,
                        // Prefer the fused word's stored weight (from knownWords, else the matched target's, e.g. delos = 0.3).
                        isKnown ? fused : fused with { Weight = target.DbWeight }));
                }
            }
            return possibleJoins;
        }

        private static MatchKind? GetMatchKind(NameWord fused, NameWord target, Func<NameWord, NameWord, bool> inSameNameGroup) {
            if (string.Equals(target.Word, fused.Word, StringComparison.Ordinal)) return MatchKind.SameWord;
            if (fused.Simplified.Length > 0 && string.Equals(target.Simplified, fused.Simplified, StringComparison.Ordinal)) {
                return MatchKind.SameSimplified;
            }
            return inSameNameGroup(fused, target) ? MatchKind.NameGroup : null;
        }

        // Renumbers the words of each field from 1, so that the words after a joined pair don't look out of place.
        private static void RenumberPositions(List<ScoredToken> words) {
            int givenPos = 0, familyPos = 0;
            for (int k = 0; k < words.Count; k++) {
                int position = words[k].NameType == NameType.Given ? ++givenPos : ++familyPos;
                words[k] = words[k] with { Position = position };
            }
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

        // Best first.
        private enum MatchKind { SameWord, SameSimplified, NameGroup }

        // Two neighbors, at LeftIdx and the index after it, that match the word at OtherIdx of the other name when joined.
        private readonly record struct PossibleJoin(
            bool IsOtherField, MatchKind Kind, int Distance, int LeftIdx, int OtherIdx, NameWord Fused) {
            // Sorts the best fit first: the same field, then the best kind of match, then the nearest position.
            public int CompareFit(PossibleJoin other) =>
                (IsOtherField, Kind, Distance, LeftIdx, OtherIdx)
                    .CompareTo((other.IsOtherField, other.Kind, other.Distance, other.LeftIdx, other.OtherIdx));
        }
    }
}
