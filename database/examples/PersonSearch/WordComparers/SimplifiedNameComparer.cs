// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Matches words that have the same simplified key, such as Catherine and Katherine. The similarity is a little
    /// lower for words that are spelled differently, most of all for short ones. Words too short for this method, and
    /// generation suffixes, never match (see <see cref="WordMatchingRules.CanUseSimplified"/>).</summary>
    /// <param name="penalty">The amount subtracted from every match.</param>
    public sealed class SimplifiedNameComparer(double penalty) : IWordComparer {
        /// <inheritdoc/>
        public WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat) {
            return query.Simplified.Length > 0
                && string.Equals(query.Simplified, candidate.Simplified, StringComparison.Ordinal)
                && WordMatchingRules.CanUseSimplified(query.Word)
                && WordMatchingRules.CanUseSimplified(candidate.Word)
                ? new WordPairScore(
                    SearchParameters.ApplyPenalty(SameKeySimilarity(query.Word, candidate.Word), penalty),
                    WordMatchMethod.SimplifiedName)
                : WordPairScore.None;
        }

        // Purpose: some words that share a simplified key are different names, such as Kay and Kai, or Cruz and Kraus. This
        // lowers the similarity of the pairs most likely to be different names, and ranks closer spellings first. The
        // reduction is small, because the key's value is that it finds variants whose spellings are far apart, such as Casey
        // and Kacie.
        //
        // Why it works: it combines two signs that a shared key is less reliable.
        // - The spellings differ a lot. editRatio is the number of edits divided by the length of the longer word. Squaring it
        //   makes a few edits cost little (Allen and Alan), and many cost much more (Cruz and Kraus).
        // - The words are short. Words that share a key are more reliably the same name when they are longer, because more
        //   letters had to agree. In a hand-checked sample of common names, about half of the 3-letter pairs that shared a key
        //   were different names, a tenth of the 5-letter pairs, and none of those with 8 or more letters. Dividing by the
        //   length makes the same editRatio cost a short pair more than a long one.
        //
        // Neither part needs a tuned number, and the reduction can never be more than 1 / length.
        private static double SameKeySimilarity(string word1, string word2) {
            double editRatio = 1.0 - Similarity.DamerauOSA(word1, word2);
            int longerLength = Math.Max(word1.Length, word2.Length);
            return 1.0 - (editRatio * editRatio / longerLength);
        }
    }
}
