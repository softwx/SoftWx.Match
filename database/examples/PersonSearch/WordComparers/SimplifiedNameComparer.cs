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
        // reduction is small, because even the different names in a bucket (the words that share a key) are usually close, and
        // because the key's value is that it finds variants whose spellings are far apart, such as Casey and Kacie.
        //
        // Why it works: it combines two signs that a shared key is less reliable.
        // - The spellings differ a lot. editRatio is the number of edits divided by the length of the longer word. Squaring it
        //   makes a few edits cost little (Allen and Alan), and many cost much more (Cruz and Kraus).
        // - The words are short. Buckets of longer words are more reliable, because more letters had to agree. In 13 buckets
        //   with popular names, the spellings of 3-letter names belonged to 2 or 3 different name clusters per bucket, those
        //   of 5-letter names had 1 to 3 clusters, and those of 8-letter names nearly always had just 1, even though those
        //   had the most spellings on average. Dividing by the length makes the same editRatio cost a short pair more than a
        //   long one.
        //
        // Neither part needs a tuned number, and the reduction can never be more than 1 / length.
        //
        // NameGroupComparer uses this too, for keys joined by a spelling link.
        internal static double SameKeySimilarity(string word1, string word2) {
            double editRatio = 1.0 - Similarity.DamerauOSA(word1, word2);
            int longerLength = Math.Max(word1.Length, word2.Length);
            return 1.0 - (editRatio * editRatio / longerLength);
        }
    }
}
