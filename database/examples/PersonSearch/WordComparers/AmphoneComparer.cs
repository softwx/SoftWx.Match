// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Matches words that sound alike and are spelled alike, such as Stephen and Steven: they have the same
    /// <c>Amphone</c> code, and their <c>DamerauOSA</c> similarity is high enough. Without the second check, Dawn would match
    /// Tony. The more alike the spellings, the higher the similarity. Words too short for this method, and generation
    /// suffixes, never match (see <see cref="WordMatchingRules.CanUseAmphone"/>).</summary>
    /// <param name="penalty">The amount subtracted from every match.</param>
    /// <param name="minDamerau">The lowest <c>DamerauOSA</c> similarity (0..1) that counts as spelled alike.</param>
    public sealed class AmphoneComparer(double penalty, double minDamerau) : IWordComparer {
        /// <inheritdoc/>
        public WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat) {
            if (string.IsNullOrEmpty(query.PhoneticCode)
                || !string.Equals(query.PhoneticCode, candidate.PhoneticCode, StringComparison.Ordinal)
                || !WordMatchingRules.CanUseAmphone(query.Word)
                || !WordMatchingRules.CanUseAmphone(candidate.Word)) {
                return WordPairScore.None;
            }
            // Even words spelled the same couldn't score more than this, so there may be no need to compare the spellings.
            if (SearchParameters.ApplyPenalty(1.0, penalty) <= mustBeat) return WordPairScore.None;

            double damerau = Similarity.DamerauOSA(query.Word, candidate.Word);
            return damerau >= minDamerau
                ? new WordPairScore(SearchParameters.ApplyPenalty(SameCodeSimilarity(damerau), penalty), WordMatchMethod.Amphone)
                : WordPairScore.None;
        }

        // Purpose: many words that share a code are different names, such as Paul and Paula, or Michelle and Mitchell. This makes
        // a shared code count for more when the spellings are close, and ranks closer spellings first.
        //
        // Why it works: editRatio is the number of edits divided by the length of the longer word. As a Damerau match, a pair
        // would lose all of it. Squaring it makes it smaller, so words that also sound alike lose less for the same spelling
        // difference. That is why Amphone nearly always scores higher than Damerau, even though its penalty is larger.
        private static double SameCodeSimilarity(double damerau) {
            double editRatio = 1.0 - damerau;
            return 1.0 - (editRatio * editRatio);
        }
    }
}
