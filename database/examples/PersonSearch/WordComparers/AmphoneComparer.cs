// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Matches words that have the same <c>Amphone</c> code, such as Stephen and Steven. The more alike the spellings,
    /// the higher the similarity. Words that are spelled very differently, such as Dean and Tina, get less than
    /// <see cref="SearchParameters.MinWordMatchSimilarity"/>, so they don't count as a match. Words too short for this method,
    /// and generation suffixes, never match (see <see cref="WordMatchingRules.CanUseAmphone"/>).</summary>
    /// <param name="penalty">The amount subtracted from every match.</param>
    public sealed class AmphoneComparer(double penalty) : IWordComparer {
        /// <inheritdoc/>
        public WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat) {
            if (string.IsNullOrEmpty(query.PhoneticCode)
                || !string.Equals(query.PhoneticCode, candidate.PhoneticCode, StringComparison.Ordinal)
                || !WordMatchingRules.CanUseAmphone(query.Word)
                || !WordMatchingRules.CanUseAmphone(candidate.Word)) {
                return WordPairScore.None;
            }
            // Even words spelled the same couldn't score more than this, so there may be no need to compare the spellings.
            return SearchParameters.ApplyPenalty(1.0, penalty) > mustBeat
                ? new WordPairScore(SameCodeSimilarity(query.Word, candidate.Word, penalty), WordMatchMethod.Amphone)
                : WordPairScore.None;
        }

        // Purpose: many words that share a code are different names, such as Paul and Paula, or Michelle and Mitchell. This makes
        // a shared code count for more when the spellings are close, and ranks closer spellings first.
        //
        // Why it works: editRatio is the number of edits divided by the length of the longer word. As a Damerau match, a pair
        // would lose all of it. Squaring it makes it smaller, so words that also sound alike lose less for the same spelling
        // difference. That is why Amphone nearly always scores higher than Damerau, even though its penalty is larger.
        //
        // Finding candidates uses this too, so that it leaves out only words that scoring wouldn't match by sound.
        internal static double SameCodeSimilarity(string word1, string word2, double penalty) {
            double editRatio = 1.0 - Similarity.DamerauOSA(word1, word2);
            return SearchParameters.ApplyPenalty(1.0 - (editRatio * editRatio), penalty);
        }
    }
}
